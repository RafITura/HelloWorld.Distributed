using System.Net;
using System.Net.Http.Json;
using HelloWorld.Contracts;
using HelloWorld.ServiceDefaults;
using HelloWorld.TestSupport;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace HelloWorld.ReadSide.IntegrationTests;

public sealed class ProjectionTests(ReadSideFixture fixture)
{
    private readonly HttpClient _client = fixture.CreateClient();
    private readonly Guid _id = Guid.NewGuid();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Events_from_Kafka_become_readable()
    {
        await fixture.Kafka.SendAsync(GreetingTopics.Events, TestEvents.Created(_id), TestEvents.Updated(_id, version: 2));
        await Eventually.TrueAsync(async () => (await ReadAsync())?.Version == 2, "the update is readable");

        await fixture.Kafka.SendAsync(GreetingTopics.Events, TestEvents.Deleted(_id, version: 3));
        await Eventually.TrueAsync(async () => await ReadAsync() is null, "the greeting is gone");
    }

    [Fact]
    public async Task Late_and_repeated_events_change_nothing()
    {
        var third = TestEvents.Updated(_id, version: 3, message: "Third");
        await fixture.ProjectAsync(third);

        // Check after each one, because a later event could hide the damage.
        foreach (var ignored in new IntegrationEvent[] { TestEvents.Updated(_id, version: 2, message: "Second"), TestEvents.Created(_id), third })
        {
            await fixture.ProjectAsync(ignored);
            var greeting = await ReadAsync();
            Assert.Equal((3, "Third"), (greeting?.Version, greeting?.Message));
        }
    }

    [Fact]
    public async Task Every_order_of_events_gives_the_same_result()
    {
        foreach (var order in Permutations([1, 2, 3, 4]))
        {
            var id = Guid.NewGuid();
            IntegrationEvent[] history = [TestEvents.Created(id), TestEvents.Updated(id, 2), TestEvents.Updated(id, 3), TestEvents.Deleted(id, 4)];

            await fixture.ProjectAsync([.. order.Select(version => history[version - 1])]);
            await AssertDeletedAsync(id);

            // A complete replay, as after an offset reset.
            await fixture.ProjectAsync(history);
            await AssertDeletedAsync(id);
        }

        async Task AssertDeletedAsync(Guid id)
        {
            await using var context = fixture.CreateContext();
            var row = await context.Greetings.IgnoreQueryFilters().SingleAsync(view => view.Id == id, Cancellation);
            Assert.Equal(4, row.Version);
            Assert.NotNull(row.DeletedAtUtc);
            Assert.Null(row.Message);
        }
    }

    [Fact]
    public async Task Events_wait_while_the_database_is_broken()
    {
        await fixture.Database.ExecuteAsync("ALTER TABLE greetings RENAME TO greetings_away");

        try
        {
            await fixture.Kafka.SendAsync(GreetingTopics.Events, TestEvents.Created(_id));
            await Eventually.TrueAsync(() => fixture.ProjectorLog.Contains("Temporary failure"), "the projector waits");
        }
        finally
        {
            await fixture.Database.ExecuteAsync("ALTER TABLE greetings_away RENAME TO greetings");
        }

        await Eventually.TrueAsync(async () => await ReadAsync() is not null, "the event is applied after the repair");
    }

    [Fact]
    public async Task Simultaneous_events_leave_the_highest_version()
    {
        await Task.WhenAll(Enumerable.Range(1, 20).Select(version =>
            fixture.ProjectAsync(TestEvents.Updated(_id, version, message: $"Version {version}"))));

        var greeting = await ReadAsync();

        Assert.Equal((20, "Version 20"), (greeting?.Version, greeting?.Message));
    }

    [Fact]
    public async Task A_broken_database_is_retried_but_bad_data_is_not()
    {
        await fixture.Database.ExecuteAsync("ALTER TABLE greetings RENAME TO greetings_away");
        var missingTable = await Record.ExceptionAsync(() => fixture.ProjectAsync(TestEvents.Created(_id)));
        await fixture.Database.ExecuteAsync("ALTER TABLE greetings_away RENAME TO greetings");

        // PostgreSQL text cannot hold this character.
        var badData = await Record.ExceptionAsync(() => fixture.ProjectAsync(TestEvents.Created(_id, message: "a\0b")));
        var unreachable = await Record.ExceptionAsync(() => new NpgsqlConnection("Host=127.0.0.1;Port=1;Timeout=5").OpenAsync(Cancellation));

        Assert.True(DatabaseFailures.ShouldRetry(Assert.IsType<PostgresException>(missingTable)));
        Assert.True(DatabaseFailures.ShouldRetry(Assert.IsType<NpgsqlException>(unreachable)));
        Assert.True(DatabaseFailures.ShouldRetry(new InvalidOperationException("wrapped by EF Core", unreachable)));
        Assert.False(DatabaseFailures.ShouldRetry(Assert.IsType<PostgresException>(badData)));
        Assert.False(DatabaseFailures.ShouldRetry(new InvalidOperationException("a bug")));
    }

    private async Task<GreetingDto?> ReadAsync()
    {
        var response = await _client.GetAsync($"/api/v1/greetings/{_id}", Cancellation);

        return response.StatusCode == HttpStatusCode.NotFound ? null : await response.Content.ReadFromJsonAsync<GreetingDto>(Cancellation);
    }

    private static IEnumerable<int[]> Permutations(int[] items) => items.Length <= 1
        ? [items]
        : items.SelectMany(first => Permutations([.. items.Where(item => item != first)]).Select(rest => (int[])[first, .. rest]));
}
