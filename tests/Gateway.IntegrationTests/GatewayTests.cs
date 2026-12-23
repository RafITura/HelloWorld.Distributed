using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using HelloWorld.TestSupport;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace HelloWorld.Gateway.IntegrationTests;

public sealed class GatewayTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Reads_and_writes_go_to_different_services()
    {
        await using var scenario = await GatewayScenario.CreateAsync();
        var client = scenario.CreateClient();
        client.DefaultRequestHeaders.Add("If-Match", "\"1\"");

        await client.GetAsync("greetings?pageSize=2", Cancellation);
        await client.GetAsync("greetings/statistics", Cancellation);
        await client.PostAsJsonAsync("greetings", new { }, Cancellation);
        await client.PutAsJsonAsync("greetings/1", new { }, Cancellation);
        await client.DeleteAsync("greetings/1", Cancellation);

        Assert.Equal(["GET /api/v1/greetings?pageSize=2", "GET /api/v1/greetings/statistics"], scenario.Queries.Requests);
        Assert.Equal(["POST /api/v1/greetings", "PUT /api/v1/greetings/1", "DELETE /api/v1/greetings/1"], scenario.Commands.Requests);

        // Services check the token again, and need the version to prevent lost updates.
        Assert.StartsWith("Bearer ", scenario.Commands.LastHeaders["Authorization"], StringComparison.Ordinal);
        Assert.Equal("\"1\"", scenario.Commands.LastHeaders["If-Match"]);
    }

    [Theory]
    [InlineData(null, "GET", HttpStatusCode.Unauthorized)]
    [InlineData("greetings:write", "GET", HttpStatusCode.Forbidden)]
    [InlineData("greetings:read", "POST", HttpStatusCode.Forbidden)]
    [InlineData("greetings:read", "PATCH", HttpStatusCode.MethodNotAllowed)]
    public async Task Rejected_requests_never_reach_a_service(string? scope, string method, HttpStatusCode expected)
    {
        await using var scenario = await GatewayScenario.CreateAsync();

        var response = await scenario.CreateClient(scope).SendAsync(new HttpRequestMessage(new HttpMethod(method), "greetings"), Cancellation);

        Assert.Equal(expected, response.StatusCode);
        Assert.Empty(scenario.Queries.Requests);
        Assert.Empty(scenario.Commands.Requests);
    }

    [Fact]
    public async Task Broken_connections_are_retried_for_reads_but_never_for_writes()
    {
        await using var scenario = await GatewayScenario.CreateAsync();
        var client = scenario.CreateClient();
        scenario.Queries.Respond = context => scenario.Queries.Requests.Count == 1 ? AbortAsync(context) : context.Response.WriteAsync("ok");
        scenario.Commands.Respond = AbortAsync;

        var read = await client.GetAsync("greetings", Cancellation);
        var create = await client.PostAsJsonAsync("greetings", new { }, Cancellation);

        // The dangerous one: without a body, nothing else prevents sending it twice.
        var delete = await client.DeleteAsync("greetings/1", Cancellation);

        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.Equal(2, scenario.Queries.Requests.Count);
        Assert.Equal(HttpStatusCode.BadGateway, create.StatusCode);
        Assert.Equal(HttpStatusCode.BadGateway, delete.StatusCode);
        Assert.Equal(["POST /api/v1/greetings", "DELETE /api/v1/greetings/1"], scenario.Commands.Requests);
    }

    [Fact]
    public async Task Error_responses_pass_through_without_a_retry()
    {
        await using var scenario = await GatewayScenario.CreateAsync();
        scenario.Queries.Respond = context =>
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            context.Response.Headers.RetryAfter = "7";
            return context.Response.WriteAsync("database down");
        };

        var response = await scenario.CreateClient().GetAsync("greetings", Cancellation);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(TimeSpan.FromSeconds(7), response.Headers.RetryAfter?.Delta);
        Assert.Equal("database down", await response.Content.ReadAsStringAsync(Cancellation));
        Assert.Single(scenario.Queries.Requests);
    }

    [Fact]
    public async Task A_slow_service_is_cut_off_and_then_left_alone_without_affecting_the_other()
    {
        await using var scenario = await GatewayScenario.CreateAsync(("Limits:ServiceTimeout", "00:00:00.300"), ("Limits:CircuitBreakDuration", "00:00:01"));
        var client = scenario.CreateClient();
        scenario.Commands.Respond = context => Task.Delay(Timeout.Infinite, context.RequestAborted).ContinueWith(_ => { }, TaskScheduler.Default);

        var slow = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => client.PostAsJsonAsync("greetings", new { }, Cancellation)));
        var reached = scenario.Commands.Requests.Count;
        var clock = Stopwatch.StartNew();
        var broken = await client.PostAsJsonAsync("greetings", new { }, Cancellation);

        Assert.All(slow, response => Assert.Equal(HttpStatusCode.GatewayTimeout, response.StatusCode));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, broken.StatusCode);
        Assert.NotNull(broken.Headers.RetryAfter);
        Assert.True(clock.Elapsed < TimeSpan.FromMilliseconds(250), "An open circuit must fail at once.");
        Assert.Equal(reached, scenario.Commands.Requests.Count);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("greetings", Cancellation)).StatusCode);

        scenario.Commands.Respond = context => context.Response.WriteAsync("ok");
        await Eventually.TrueAsync(
            async () => (await client.PostAsJsonAsync("greetings", new { }, Cancellation)).IsSuccessStatusCode,
            "the circuit closes after the service recovers");
    }

    [Fact]
    public async Task Each_user_has_a_separate_allowance_for_reads_and_writes()
    {
        await using var scenario = await GatewayScenario.CreateAsync(("Limits:WriteBurst", "3"), ("Limits:WritesPerSecond", "1"));
        var busy = scenario.CreateClient();

        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => busy.PostAsJsonAsync("greetings", new { }, Cancellation)));

        var rejected = responses.Where(response => response.StatusCode == HttpStatusCode.TooManyRequests).ToList();
        Assert.InRange(rejected.Count, 5, 7);
        Assert.All(rejected, response => Assert.NotNull(response.Headers.RetryAfter));
        Assert.Equal(HttpStatusCode.OK, (await busy.GetAsync("greetings", Cancellation)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await scenario.CreateClient().PostAsJsonAsync("greetings", new { }, Cancellation)).StatusCode);
    }

    [Fact]
    public async Task Requests_without_a_valid_token_are_limited_too()
    {
        await using var scenario = await GatewayScenario.CreateAsync(("Limits:ReadBurst", "2"), ("Limits:ReadsPerSecond", "1"));
        var anonymous = scenario.CreateClient(scope: null);

        var statuses = new List<HttpStatusCode>();

        for (var attempt = 0; attempt < 5; attempt++)
        {
            statuses.Add((await anonymous.GetAsync("greetings", Cancellation)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.Unauthorized, statuses[0]);
        Assert.Contains(HttpStatusCode.TooManyRequests, statuses);
    }

    // Many users can overload the system together while each stays within their own allowance.
    [Fact]
    public async Task Too_many_simultaneous_reads_are_refused_at_once_without_affecting_writes()
    {
        await using var scenario = await GatewayScenario.CreateAsync(("Limits:SimultaneousRequests", "2"));
        var release = new TaskCompletionSource();
        scenario.Queries.Respond = async context =>
        {
            await release.Task;
            await context.Response.WriteAsync("ok");
        };

        var accepted = Enumerable.Range(0, 2).Select(_ => scenario.CreateClient().GetAsync("greetings", Cancellation)).ToList();
        await Eventually.TrueAsync(() => Task.FromResult(scenario.Queries.Requests.Count == 2), "both reads reach the service");

        var client = scenario.CreateClient();
        var refused = client.GetAsync("greetings", Cancellation);
        var finishedFirst = await Task.WhenAny(refused, Task.Delay(TimeSpan.FromSeconds(3), Cancellation));
        var write = await client.PostAsJsonAsync("greetings", new { }, Cancellation);
        var health = await client.GetAsync("/health/live", Cancellation);
        release.SetResult();

        Assert.Same(refused, finishedFirst);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await refused).StatusCode);
        Assert.NotNull((await refused).Headers.RetryAfter);
        Assert.Equal(HttpStatusCode.OK, write.StatusCode);
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        Assert.All(await Task.WhenAll(accepted), response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("greetings", Cancellation)).StatusCode);
    }

    [Fact]
    public async Task Tokens_that_cannot_be_checked_are_not_called_invalid()
    {
        await using var normal = await GatewayScenario.CreateAsync();
        await using var withoutLoginServer = await GatewayScenario.CreateAsync(
            ("Authentication:Schemes:Bearer:Authority", "http://127.0.0.1:1"),
            ("Authentication:Schemes:Bearer:RequireHttpsMetadata", "false"));

        var invalid = await normal.CreateClientWithUntrustedSignature().GetAsync("greetings", Cancellation);
        var unknown = await withoutLoginServer.CreateClientWithUntrustedSignature().GetAsync("greetings", Cancellation);
        var missing = await withoutLoginServer.CreateClient(scope: null).GetAsync("greetings", Cancellation);

        Assert.Equal(HttpStatusCode.Unauthorized, invalid.StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, unknown.StatusCode);
        Assert.NotNull(unknown.Headers.RetryAfter);
        Assert.Equal(HttpStatusCode.Unauthorized, missing.StatusCode);
    }

    private static Task AbortAsync(HttpContext context)
    {
        context.Abort();
        return Task.CompletedTask;
    }
}
