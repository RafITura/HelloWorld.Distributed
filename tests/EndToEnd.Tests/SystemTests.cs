using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HelloWorld.TestSupport;
using Xunit;

namespace HelloWorld.EndToEnd.Tests;

/// <summary>
/// What users experience while parts of the system fail. Tests run one after another and repair what
/// they break.
/// </summary>
public sealed class SystemTests(GreetingSystem system)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_greeting_can_be_created_read_changed_and_deleted()
    {
        var alice = await system.LogInAsync("alice");
        var bob = await system.LogInAsync("bob");

        var id = await CreateAsync(alice, "Hello from Alice");
        await WaitUntilReadableAsync(bob, id, version: 1);

        // Change it with the version that the read side returned, as a real client does.
        var version = (await bob.GetAsync($"greetings/{id}", Cancellation)).Headers.ETag;
        Assert.Equal(HttpStatusCode.Forbidden, (await ChangeAsync(bob, HttpMethod.Put, id, version)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ChangeAsync(alice, HttpMethod.Put, id, version)).StatusCode);
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await ChangeAsync(alice, HttpMethod.Put, id, version)).StatusCode);
        await WaitUntilReadableAsync(bob, id, version: 2);

        Assert.Equal(HttpStatusCode.NoContent, (await ChangeAsync(alice, HttpMethod.Delete, id, new EntityTagHeaderValue("\"2\""))).StatusCode);
        await Eventually.TrueAsync(async () => await GetStatusAsync(bob, id) == HttpStatusCode.NotFound, "the greeting disappears");
        await system.AssertNothingWasLostAsync();
    }

    [Fact]
    public async Task One_trace_follows_a_change_through_every_step()
    {
        var alice = await system.LogInAsync("alice");
        var traceId = ActivityTraceId.CreateRandom().ToHexString();
        alice.DefaultRequestHeaders.Add("traceparent", $"00-{traceId}-00f067aa0ba902b7-01");

        await CreateAsync(alice, "Follow me");

        // Through the gateway, the request, the outbox, Kafka and a consumer.
        Assert.True(system.CommandService.HasLogged(traceId));
        await Eventually.TrueAsync(() => system.NotificationService.HasLogged(traceId), "the trace continues after Kafka");
    }

    [Fact]
    public async Task Log_levels_from_the_settings_apply()
    {
        using var alice = await system.LogInAsync("alice");
        await CreateAsync(alice, "Quiet, please");

        Assert.True(system.CommandService.HasLogged("CreateGreetingCommand"));
        Assert.False(system.CommandService.HasLogged("Request finished"));
    }

    [Fact]
    public async Task Writes_survive_a_Kafka_outage_and_a_crash()
    {
        var alice = await system.LogInAsync("alice");
        Guid id;

        // The first request after a start is slow for other reasons, which would spoil the timing below.
        await CreateAsync(alice, "Warm-up");
        await system.Kafka.PauseAsync(Cancellation);

        try
        {
            var clock = Stopwatch.StartNew();
            id = await CreateAsync(alice, "Kafka is down");
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(2), "Users must not wait for Kafka.");

            // Crash only after the publisher has tried, which is when a careless one would lose the event.
            await Eventually.TrueAsync(() => system.CommandService.HasLogged("Kafka is unavailable"), "the outage is noticed");
            await system.CommandService.KillAsync();
        }
        finally
        {
            await system.Kafka.UnpauseAsync(Cancellation);
        }

        await system.CommandService.StartAsync();

        await WaitUntilReadableAsync(alice, id, version: 1);
        await system.AssertNothingWasLostAsync();
    }

    [Fact]
    public async Task The_projector_catches_up_after_a_crash()
    {
        var alice = await system.LogInAsync("alice");
        await system.Projector.KillAsync();

        var id = await CreateAsync(alice, "The projector is down");
        Assert.Equal(HttpStatusCode.OK, (await alice.GetAsync("greetings", Cancellation)).StatusCode);

        var clock = Stopwatch.StartNew();
        await system.Projector.StartAsync();
        await WaitUntilReadableAsync(alice, id, version: 1);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(25), $"Readers saw stale data for {clock.Elapsed}.");
        await system.AssertNothingWasLostAsync();
    }

    [Fact]
    public async Task A_stopped_database_gives_503_and_then_everything_recovers()
    {
        var alice = await system.LogInAsync("alice");
        await CreateAsync(alice, "Before the outage");
        await system.Postgres.StopAsync(Cancellation);

        try
        {
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await PostAsync(alice, "During the outage")).StatusCode);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await alice.GetAsync("greetings", Cancellation)).StatusCode);
        }
        finally
        {
            await system.Postgres.StartAsync(Cancellation);
        }

        await CreateAsync(alice, "After the outage");
        await system.AssertNothingWasLostAsync();
    }

    [Fact]
    public async Task A_database_that_hangs_gives_a_clear_answer_in_time()
    {
        var alice = await system.LogInAsync("alice");
        await CreateAsync(alice, "Before it hangs");
        await alice.GetAsync("greetings", Cancellation);
        await system.Postgres.PauseAsync(Cancellation);

        try
        {
            // 504 would come from the gateway, which cannot say whether the change was saved.
            var write = await PostAsync(alice, "While it hangs");
            Assert.Equal(HttpStatusCode.ServiceUnavailable, write.StatusCode);
            Assert.Equal("database_unavailable", (await write.Content.ReadFromJsonAsync<JsonElement>(Cancellation)).GetProperty("code").GetString());
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await alice.GetAsync("greetings", Cancellation)).StatusCode);
        }
        finally
        {
            await system.Postgres.UnpauseAsync(Cancellation);
        }

        await CreateAsync(alice, "After it hung");
        await system.AssertNothingWasLostAsync();
    }

    [Fact]
    public async Task Users_who_are_logged_in_can_work_while_Keycloak_is_down()
    {
        var alice = await system.LogInAsync("alice");
        await CreateAsync(alice, "Keys are cached now");
        await alice.GetAsync("greetings", Cancellation);
        await system.Keycloak.PauseAsync(Cancellation);

        try
        {
            var id = await CreateAsync(alice, "Keycloak is down");
            await WaitUntilReadableAsync(alice, id, version: 1);
        }
        finally
        {
            await system.Keycloak.UnpauseAsync(Cancellation);
        }
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string message) =>
        client.PostAsJsonAsync("greetings", new { message, language = "en-GB" }, Cancellation);

    private static async Task<Guid> CreateAsync(HttpClient client, string message)
    {
        var response = await PostAsync(client, message);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        return (await response.Content.ReadFromJsonAsync<JsonElement>(Cancellation)).GetProperty("id").GetGuid();
    }

    private static Task<HttpResponseMessage> ChangeAsync(HttpClient client, HttpMethod method, Guid id, EntityTagHeaderValue? version)
    {
        var request = new HttpRequestMessage(method, $"greetings/{id}")
        {
            Content = method == HttpMethod.Put ? JsonContent.Create(new { message = "Changed", language = "en-GB" }) : null,
        };
        request.Headers.IfMatch.Add(version ?? throw new InvalidOperationException("The read side returned no version."));

        return client.SendAsync(request, Cancellation);
    }

    private static async Task<HttpStatusCode> GetStatusAsync(HttpClient client, Guid id) =>
        (await client.GetAsync($"greetings/{id}", Cancellation)).StatusCode;

    private static Task WaitUntilReadableAsync(HttpClient client, Guid id, int version) => Eventually.TrueAsync(
        async () => (await client.GetAsync($"greetings/{id}", Cancellation)).Headers.ETag?.Tag == $"\"{version}\"",
        $"version {version} is readable",
        TimeSpan.FromSeconds(60));
}
