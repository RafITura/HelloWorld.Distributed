using System.Diagnostics;
using System.Net;
using HelloWorld.CommandService.Infrastructure;
using HelloWorld.CommandService.Infrastructure.Outbox;
using HelloWorld.CommandService.IntegrationTests.Api;
using HelloWorld.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HelloWorld.CommandService.IntegrationTests.Outbox;

public sealed class OutboxTests(CommandApiFactory factory)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Events_saved_during_a_Kafka_outage_are_published_after_a_restart()
    {
        await using var scenario = await OutboxScenario.CreateAsync(factory);
        var instance = scenario.StartInstance(kafkaIsAvailable: false);
        var client = scenario.CreateClient(instance);
        await client.CreateGreetingAsync("Warm-up");

        var clock = Stopwatch.StartNew();
        var response = await client.PostGreetingAsync("During the outage");
        var greeting = await response.ReadAsync<GreetingDto>();

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(2), "Requests must not wait for Kafka.");
        Assert.Empty(scenario.ReadKafka(greeting.Id));

        await instance.DisposeAsync();
        scenario.StartInstance();
        await scenario.WaitUntilPublishedAsync();

        Assert.Single(scenario.ReadKafka(greeting.Id));
    }

    [Fact]
    public async Task Many_changes_to_one_greeting_are_published_in_order()
    {
        await using var scenario = await OutboxScenario.CreateAsync(factory);
        var client = scenario.CreateClient(scenario.StartInstance());
        var greeting = await client.CreateGreetingAsync();

        for (var version = 1; version <= 30; version++)
        {
            await client.PutGreetingAsync(greeting.Id, $"\"{version}\"", $"Change {version}");
        }

        await scenario.WaitUntilPublishedAsync();

        Assert.Equal((await scenario.ReadOutboxAsync()).Select(message => message.EventId), scenario.ReadKafka(greeting.Id));
    }

    [Fact]
    public async Task Another_instance_takes_over_when_the_leader_loses_its_session()
    {
        await using var scenario = await OutboxScenario.CreateAsync(factory);
        var client = scenario.CreateClient(scenario.StartInstance());
        scenario.StartInstance();
        await Eventually.TrueAsync(async () => await CountLeadersAsync() == 1, "one instance leads");

        for (var round = 0; round < 3; round++)
        {
            await client.CreateGreetingAsync($"Before {round}");
            await scenario.Database.ExecuteAsync(
                "SELECT pg_terminate_backend(pid) FROM pg_locks WHERE locktype = 'advisory' AND database = (SELECT oid FROM pg_database WHERE datname = current_database())");
            await client.CreateGreetingAsync($"After {round}");
            await scenario.WaitUntilPublishedAsync();
            Assert.Equal(1, await CountLeadersAsync());
        }

        var messages = await scenario.ReadOutboxAsync();
        Assert.Equal(6, messages.Length);
        Assert.All(messages, message => Assert.Contains(message.EventId, scenario.ReadKafka(message.AggregateId)));

        async Task<int> CountLeadersAsync()
        {
            await using var context = scenario.CreateContext();

            return await context.Database
                .SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM pg_locks WHERE locktype = 'advisory' AND granted AND database = (SELECT oid FROM pg_database WHERE datname = current_database())")
                .SingleAsync(Cancellation);
        }
    }

    [Fact]
    public async Task An_event_that_commits_late_with_a_lower_id_is_not_skipped()
    {
        await using var scenario = await OutboxScenario.CreateAsync(factory);
        scenario.StartInstance();
        var slow = OutboxScenario.Message(Guid.NewGuid());
        var fast = OutboxScenario.Message(Guid.NewGuid());

        await using var context = scenario.CreateContext();
        await using var transaction = await context.Database.BeginTransactionAsync(Cancellation);
        context.OutboxMessages.Add(slow);
        await context.SaveChangesAsync(Cancellation);

        await scenario.AddToOutboxAsync(fast);
        Assert.True(slow.Id < fast.Id);
        await scenario.WaitUntilPublishedAsync();
        Assert.Empty(scenario.ReadKafka(slow.AggregateId));

        await transaction.CommitAsync(Cancellation);
        await scenario.WaitUntilPublishedAsync();
        Assert.Single(scenario.ReadKafka(slow.AggregateId));
    }

    // The state left behind by a crash after Kafka's confirmation but before the row was marked.
    [Fact]
    public async Task A_crash_before_marking_publishes_the_same_event_twice()
    {
        await using var scenario = await OutboxScenario.CreateAsync(factory);
        scenario.StartInstance();
        var message = OutboxScenario.Message(Guid.NewGuid());
        await scenario.AddToOutboxAsync(message);
        await scenario.WaitUntilPublishedAsync();

        await scenario.Database.ExecuteAsync("UPDATE outbox_messages SET published_at_utc = NULL");
        await scenario.WaitUntilPublishedAsync();

        Assert.Equal([message.EventId, message.EventId], scenario.ReadKafka(message.AggregateId));
    }

    [Fact]
    public async Task A_poisoned_event_holds_back_only_its_own_greeting()
    {
        await using var scenario = await OutboxScenario.CreateAsync(factory);
        var greeting = Guid.NewGuid();
        var tooLarge = OutboxScenario.Message(greeting, ownerId: new string('x', 2_000_000));
        var behindIt = OutboxScenario.Message(greeting);
        var unrelated = OutboxScenario.Message(Guid.NewGuid());
        await scenario.AddToOutboxAsync(tooLarge, behindIt);

        scenario.StartInstance();
        await Eventually.TrueAsync(async () => (await scenario.ReadOutboxAsync())[0].PoisonedAtUtc is not null, "the event is poisoned");
        var poisonedAt = (await scenario.ReadOutboxAsync())[0].PoisonedAtUtc;
        await scenario.AddToOutboxAsync(unrelated);
        await Eventually.TrueAsync(async () => (await scenario.ReadOutboxAsync())[2].PublishedAtUtc is not null, "other greetings continue");

        var messages = await scenario.ReadOutboxAsync();
        Assert.Equal("MsgSizeTooLarge", messages[0].Error);
        Assert.Equal(poisonedAt, messages[0].PoisonedAtUtc);
        Assert.Null(messages[1].PublishedAtUtc);
        Assert.Empty(scenario.ReadKafka(greeting));

        // The documented way to skip an event that cannot be repaired.
        await scenario.Database.ExecuteAsync("UPDATE outbox_messages SET published_at_utc = now(), poisoned_at_utc = NULL WHERE poisoned_at_utc IS NOT NULL");
        await scenario.WaitUntilPublishedAsync();
        Assert.Equal([behindIt.EventId], scenario.ReadKafka(greeting));
    }

    [Fact]
    public async Task Cleanup_deletes_old_published_events_but_never_pending_ones()
    {
        await using var scenario = await OutboxScenario.CreateAsync(factory);
        await scenario.AddToOutboxAsync([.. Enumerable.Range(0, 3).Select(_ => OutboxScenario.Message(Guid.NewGuid()))]);
        await scenario.Database.ExecuteAsync(
            """
            UPDATE outbox_messages SET created_at_utc = now() - interval '30 days';
            UPDATE outbox_messages SET published_at_utc = now() - interval '8 days' WHERE id = 1;
            UPDATE outbox_messages SET published_at_utc = now() - interval '6 days' WHERE id = 2;
            """);

        // Without Kafka the third event stays pending.
        var instance = scenario.StartInstance(kafkaIsAvailable: false);
        await instance.Services.GetRequiredService<DatabaseCleanup>().RunAsync(Cancellation);

        Assert.Equal([2, 3], (await scenario.ReadOutboxAsync()).Select(message => message.Id));
    }
}
