using System.Net;
using System.Text;
using System.Text.Json;
using Xunit;

namespace HelloWorld.CommandService.ApiTests;

public sealed class GreetingEndpointTests(CommandApiFactory factory) : IClassFixture<CommandApiFactory>
{
    private readonly HttpClient _client = factory.CreateUserClient();

    [Fact]
    public async Task Create_returns_the_greeting_with_its_location_and_version()
    {
        var response = await _client.PostGreetingAsync("  Hello  ", "en-gb");
        var greeting = await response.ReadAsync<GreetingDto>();

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal($"{GreetingApi.Path}/{greeting.Id}", response.Headers.Location?.ToString());
        Assert.Equal("\"1\"", response.Headers.ETag?.Tag);
        Assert.Equal(("Hello", "en-GB", 1), (greeting.Message, greeting.Language, greeting.Version));
    }

    [Theory]
    [InlineData(null, "en", "message")]
    [InlineData("Hello", "english", "language")]
    public async Task Create_names_the_invalid_field(string? message, string? language, string field)
    {
        var response = await _client.PostGreetingAsync(message, language);
        var problem = await response.ReadAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.True(problem.GetProperty("errors").TryGetProperty(field, out _));
    }

    [Fact]
    public async Task Create_reports_all_invalid_fields_together()
    {
        var response = await _client.PostGreetingAsync("", "english");
        var errors = (await response.ReadAsync<JsonElement>()).GetProperty("errors");

        Assert.Equal(["language", "message"], errors.EnumerateObject().Select(error => error.Name).Order());
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("null")]
    [InlineData("""{ "message": "\ud800", "language": "en" }""")]
    public async Task Create_rejects_unreadable_json(string json)
    {
        using var content = new StringContent(json, Encoding.UTF8, "application/json");

        var response = await _client.PostAsync(GreetingApi.Path, content, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Create_rejects_a_duplicate_only_for_the_same_owner()
    {
        await _client.CreateGreetingAsync("Same");

        var duplicate = await _client.PostGreetingAsync("Same");
        var otherOwner = await factory.CreateUserClient().PostGreetingAsync("Same");

        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal("greeting.duplicate", await duplicate.ReadProblemCodeAsync());
        Assert.Equal(HttpStatusCode.Created, otherOwner.StatusCode);
    }

    [Fact]
    public async Task Update_returns_the_next_version()
    {
        var greeting = await _client.CreateGreetingAsync();

        var response = await _client.PutGreetingAsync(greeting.Id, "\"1\"");
        var updated = await response.ReadAsync<GreetingDto>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("\"2\"", response.Headers.ETag?.Tag);
        Assert.Equal(("Changed", 2), (updated.Message, updated.Version));
    }

    [Fact]
    public async Task Update_cannot_create_a_duplicate()
    {
        await _client.CreateGreetingAsync("First");
        var second = await _client.CreateGreetingAsync("Second");

        var response = await _client.PutGreetingAsync(second.Id, "\"1\"", "First");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Theory]
    [InlineData(null, HttpStatusCode.PreconditionRequired)]
    [InlineData("*", HttpStatusCode.BadRequest)]
    [InlineData("1", HttpStatusCode.BadRequest)]
    [InlineData("W/\"1\"", HttpStatusCode.BadRequest)]
    [InlineData("\"1\", \"2\"", HttpStatusCode.BadRequest)]
    [InlineData("\"2\"", HttpStatusCode.PreconditionFailed)]
    public async Task Changes_require_exactly_the_current_version(string? ifMatch, HttpStatusCode expected)
    {
        var greeting = await _client.CreateGreetingAsync();

        Assert.Equal(expected, (await _client.PutGreetingAsync(greeting.Id, ifMatch)).StatusCode);
        Assert.Equal(expected, (await _client.DeleteGreetingAsync(greeting.Id, ifMatch)).StatusCode);
    }

    [Fact]
    public async Task Changes_by_another_user_are_forbidden()
    {
        var greeting = await _client.CreateGreetingAsync();
        var otherUser = factory.CreateUserClient();

        Assert.Equal(HttpStatusCode.Forbidden, (await otherUser.PutGreetingAsync(greeting.Id, "\"1\"")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await otherUser.DeleteGreetingAsync(greeting.Id, "\"1\"")).StatusCode);
    }

    [Fact]
    public async Task Delete_removes_the_greeting()
    {
        var greeting = await _client.CreateGreetingAsync();

        var first = await _client.DeleteGreetingAsync(greeting.Id, "\"1\"");
        var second = await _client.DeleteGreetingAsync(greeting.Id, "\"1\"");

        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, second.StatusCode);
    }
}
