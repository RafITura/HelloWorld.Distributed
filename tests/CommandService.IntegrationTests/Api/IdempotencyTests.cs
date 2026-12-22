using System.Net;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HelloWorld.CommandService.IntegrationTests.Api;

public sealed class IdempotencyTests(CommandApiFactory factory)
{
    private readonly HttpClient _client = factory.CreateUserClient();

    [Fact]
    public async Task A_retry_returns_the_original_result_even_after_the_greeting_changed()
    {
        var first = await (await _client.PostGreetingAsync(idempotencyKey: "key")).ReadAsync<GreetingDto>();
        await _client.PutGreetingAsync(first.Id, "\"1\"");

        var retry = await _client.PostGreetingAsync(idempotencyKey: "key");

        Assert.Equal(HttpStatusCode.Created, retry.StatusCode);
        Assert.Equal("\"1\"", retry.Headers.ETag?.Tag);
        Assert.Equal(first, await retry.ReadAsync<GreetingDto>());
    }

    [Fact]
    public async Task Simultaneous_requests_with_one_key_create_one_greeting()
    {
        var responses = await Task.WhenAll(Enumerable.Range(0, 50).Select(_ => Task.Run(() => _client.PostGreetingAsync(idempotencyKey: "key"))));
        var greetings = await Task.WhenAll(responses.Select(response => response.ReadAsync<GreetingDto>()));

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.Created, response.StatusCode));
        Assert.Single(greetings.Distinct());
    }

    [Fact]
    public async Task A_key_cannot_be_reused_for_different_content()
    {
        await _client.PostGreetingAsync("First", idempotencyKey: "key");

        var response = await _client.PostGreetingAsync("Second", idempotencyKey: "key");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("idempotency.key_reused", await response.ReadProblemCodeAsync());
    }

    [Fact]
    public async Task Keys_belong_to_one_user()
    {
        await _client.PostGreetingAsync("First", idempotencyKey: "key");

        var otherUser = await factory.CreateUserClient().PostGreetingAsync("Second", idempotencyKey: "key");

        Assert.Equal(HttpStatusCode.Created, otherUser.StatusCode);
    }

    [Fact]
    public async Task A_rejected_create_saves_neither_the_greeting_nor_the_key()
    {
        var existing = await _client.CreateGreetingAsync();
        var key = Guid.NewGuid().ToString();

        var rejected = await _client.PostGreetingAsync(idempotencyKey: key);

        Assert.Equal(HttpStatusCode.Conflict, rejected.StatusCode);
        Assert.False(await factory.QueryAsync(context => context.IdempotencyRecords.AnyAsync(record => record.Key == key, TestContext.Current.CancellationToken)));

        // The key is still usable once the conflict is gone.
        await _client.DeleteGreetingAsync(existing.Id, "\"1\"");
        Assert.Equal(HttpStatusCode.Created, (await _client.PostGreetingAsync(idempotencyKey: key)).StatusCode);
    }

    [Fact]
    public async Task Keys_have_a_maximum_length()
    {
        Assert.Equal(HttpStatusCode.Created, (await _client.PostGreetingAsync(idempotencyKey: new string('k', 100))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostGreetingAsync("Other", idempotencyKey: new string('k', 101))).StatusCode);
    }
}
