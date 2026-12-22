using System.Net;
using Xunit;

namespace HelloWorld.CommandService.ApiTests;

/// <summary>These rules must hold for any storage, so they will also run against PostgreSQL.</summary>
public sealed class ConcurrencyTests(CommandApiFactory factory) : IClassFixture<CommandApiFactory>
{
    private const int Requests = 50;

    private readonly HttpClient _client = factory.CreateUserClient();

    [Fact]
    public async Task Only_one_of_many_simultaneous_updates_succeeds()
    {
        var greeting = await _client.CreateGreetingAsync();

        var statuses = await SendTogetherAsync(number => _client.PutGreetingAsync(greeting.Id, "\"1\"", $"Change {number}"));

        AssertOneWinner(statuses, HttpStatusCode.OK, HttpStatusCode.PreconditionFailed);
    }

    [Fact]
    public async Task Only_one_of_many_simultaneous_duplicates_is_created()
    {
        var statuses = await SendTogetherAsync(_ => _client.PostGreetingAsync());

        AssertOneWinner(statuses, HttpStatusCode.Created, HttpStatusCode.Conflict);
    }

    private static async Task<HttpStatusCode[]> SendTogetherAsync(Func<int, Task<HttpResponseMessage>> send)
    {
        var responses = await Task.WhenAll(Enumerable.Range(1, Requests).Select(number => Task.Run(() => send(number))));

        return [.. responses.Select(response => response.StatusCode)];
    }

    private static void AssertOneWinner(HttpStatusCode[] statuses, HttpStatusCode winner, HttpStatusCode loser)
    {
        Assert.Single(statuses, status => status == winner);
        Assert.Equal(Requests - 1, statuses.Count(status => status == loser));
    }
}
