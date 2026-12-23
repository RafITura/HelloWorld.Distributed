using System.Text;
using HelloWorld.Contracts;
using HelloWorld.TestSupport;
using Microsoft.Extensions.Logging;
using Xunit;

namespace HelloWorld.Messaging.IntegrationTests;

public sealed class EventConsumerTests(KafkaFixture fixture)
{
    [Fact]
    public async Task Handled_events_are_not_delivered_again_after_a_restart()
    {
        await using var scenario = await ConsumerScenario.CreateAsync(fixture.Kafka);
        IntegrationEvent[] events = [.. Enumerable.Range(1, 20).Select(ConsumerScenario.Event)];

        foreach (var integrationEvent in events)
        {
            await scenario.SendAsync(integrationEvent);
        }

        var first = await scenario.StartConsumerAsync();
        await Eventually.TrueAsync(() => scenario.Handled.Count == 20, "all events are handled");
        await first.StopAsync(TestContext.Current.CancellationToken);

        var last = ConsumerScenario.Event();
        await scenario.SendAsync(last);
        await scenario.StartConsumerAsync();
        await Eventually.TrueAsync(() => scenario.Handled.Contains(last), "the restarted consumer continues");

        Assert.Equal([.. events, last], scenario.Handled);
    }

    [Fact]
    public async Task An_event_interrupted_by_shutdown_is_delivered_again()
    {
        await using var scenario = await ConsumerScenario.CreateAsync(fixture.Kafka);
        scenario.OnEvent = (_, cancellationToken) => Task.Delay(Timeout.Infinite, cancellationToken);
        await scenario.SendAsync(ConsumerScenario.Event());

        var first = await scenario.StartConsumerAsync();
        await Eventually.TrueAsync(() => scenario.Deliveries.Count == 1, "the handler starts");
        await first.StopAsync(TestContext.Current.CancellationToken);
        Assert.Equal(0, await scenario.GetCommittedCountAsync());

        scenario.OnEvent = (_, _) => Task.CompletedTask;
        await scenario.StartConsumerAsync();
        await Eventually.TrueAsync(() => scenario.Handled.Count == 1, "the event is delivered again");
        Assert.Equal(scenario.Deliveries.First(), scenario.Handled.Single());
    }

    [Fact]
    public async Task A_temporary_failure_holds_back_only_its_own_partition()
    {
        await using var scenario = await ConsumerScenario.CreateAsync(fixture.Kafka, partitions: 2);
        var databaseIsDown = true;
        var blocked = ConsumerScenario.Event(1);
        var behindIt = ConsumerScenario.Event(2);
        var elsewhere = ConsumerScenario.Event(3);
        scenario.OnEvent = (integrationEvent, _) => databaseIsDown && integrationEvent == blocked
            ? throw new IOException("The database is down.")
            : Task.CompletedTask;

        await scenario.SendAsync(blocked, partition: 0);
        await scenario.SendAsync(behindIt, partition: 0);
        await scenario.SendAsync(elsewhere, partition: 1);
        await scenario.StartConsumerAsync();

        // More failures than an unknown error is allowed, to prove that waiting has no limit.
        await Eventually.TrueAsync(() => scenario.Deliveries.Count(delivery => delivery == blocked) > 7, "the event is retried");
        Assert.Equal([elsewhere], scenario.Handled);

        databaseIsDown = false;
        await Eventually.TrueAsync(() => scenario.Handled.Count == 3, "the partition recovers");
        Assert.Equal([elsewhere, blocked, behindIt], scenario.Handled);
        Assert.Empty(scenario.ReadDeadLetters());
    }

    [Fact]
    public async Task A_damaged_message_is_dead_lettered_unchanged_and_does_not_block()
    {
        await using var scenario = await ConsumerScenario.CreateAsync(fixture.Kafka);
        var next = ConsumerScenario.Event();
        await scenario.SendAsync("{ not json");
        await scenario.SendAsync(next);

        await scenario.StartConsumerAsync();
        await Eventually.TrueAsync(() => scenario.Handled.Contains(next), "the next event is handled");

        var letter = Assert.Single(scenario.ReadDeadLetters());
        Assert.Equal("key", Encoding.UTF8.GetString(letter.Message.Key!));
        Assert.Equal("{ not json", Encoding.UTF8.GetString(letter.Message.Value!));
        Assert.Equal(nameof(InvalidEventException), Header("dlt-reason"));
        Assert.Equal("0", Header("dlt-offset"));

        string Header(string name) => Encoding.UTF8.GetString(letter.Message.Headers.GetLastBytes(name));
    }

    [Fact]
    public async Task An_event_that_cannot_be_dead_lettered_is_not_skipped()
    {
        await using var scenario = await ConsumerScenario.CreateAsync(fixture.Kafka, withDeadLetterTopic: false);
        var behindIt = ConsumerScenario.Event();
        await scenario.SendAsync("damaged");
        await scenario.SendAsync(behindIt);

        await scenario.StartConsumerAsync();
        await Eventually.TrueAsync(() => scenario.LogLevels.Contains(LogLevel.Error), "dead-lettering fails");
        Assert.Empty(scenario.Deliveries);
        Assert.Equal(0, await scenario.GetCommittedCountAsync());

        await scenario.CreateDeadLetterTopicAsync();
        await Eventually.TrueAsync(() => scenario.Handled.Contains(behindIt), "the consumer continues after the repair");
        Assert.Single(scenario.ReadDeadLetters());
    }

    [Fact]
    public async Task An_unknown_failure_is_dead_lettered_after_five_attempts()
    {
        await using var scenario = await ConsumerScenario.CreateAsync(fixture.Kafka);
        var broken = ConsumerScenario.Event(1);
        var next = ConsumerScenario.Event(2);
        scenario.OnEvent = (integrationEvent, _) => integrationEvent == broken ? throw new InvalidOperationException("Bug") : Task.CompletedTask;
        await scenario.SendAsync(broken);
        await scenario.SendAsync(next);

        await scenario.StartConsumerAsync();
        await Eventually.TrueAsync(() => scenario.Handled.Contains(next), "the next event is handled");

        Assert.Equal(5, scenario.Deliveries.Count(delivery => delivery == broken));
        Assert.Single(scenario.ReadDeadLetters());
    }

    [Fact]
    public async Task An_unsupported_event_stops_its_partition_instead_of_being_dead_lettered()
    {
        await using var scenario = await ConsumerScenario.CreateAsync(fixture.Kafka);
        await scenario.SendAsync("""{ "eventType": "greeting.created", "eventVersion": 99 }""");
        await scenario.SendAsync(ConsumerScenario.Event());

        await scenario.StartConsumerAsync();
        await Eventually.TrueAsync(() => scenario.LogLevels.Count(level => level == LogLevel.Critical) > 5, "the consumer keeps raising the alarm");

        Assert.Empty(scenario.Deliveries);
        Assert.Empty(scenario.ReadDeadLetters());
        Assert.Equal(0, await scenario.GetCommittedCountAsync());
    }

    [Fact]
    public async Task A_handler_that_hangs_is_cancelled_and_retried()
    {
        await using var scenario = await ConsumerScenario.CreateAsync(fixture.Kafka);
        scenario.OnEvent = (_, cancellationToken) => scenario.Deliveries.Count == 1 ? Task.Delay(Timeout.Infinite, cancellationToken) : Task.CompletedTask;
        await scenario.SendAsync(ConsumerScenario.Event());

        await scenario.StartConsumerAsync(handlerTimeout: TimeSpan.FromMilliseconds(200));
        await Eventually.TrueAsync(() => scenario.Handled.Count == 1, "the second attempt succeeds");

        Assert.Equal(2, scenario.Deliveries.Count);
    }

    [Fact]
    public async Task Instances_share_the_work_and_take_over_from_each_other()
    {
        await using var scenario = await ConsumerScenario.CreateAsync(fixture.Kafka, partitions: 4);
        var first = await scenario.StartConsumerAsync();
        await SendToAllPartitionsAsync();
        await Eventually.TrueAsync(() => scenario.Handled.Count == 4, "one instance handles every partition");

        await scenario.StartConsumerAsync();
        await SendToAllPartitionsAsync();
        await first.StopAsync(TestContext.Current.CancellationToken);
        await SendToAllPartitionsAsync();

        await Eventually.TrueAsync(() => scenario.Handled.Distinct().Count() == 12, "the remaining instance takes over");

        async Task SendToAllPartitionsAsync()
        {
            for (var partition = 0; partition < 4; partition++)
            {
                await scenario.SendAsync(ConsumerScenario.Event(), partition);
            }
        }
    }
}
