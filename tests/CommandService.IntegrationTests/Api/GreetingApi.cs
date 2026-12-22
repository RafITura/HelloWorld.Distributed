using System.Net.Http.Json;
using System.Text.Json;

namespace HelloWorld.CommandService.IntegrationTests.Api;

/// <summary>The test's own view of the API, so an accidental contract change breaks a test.</summary>
internal sealed record GreetingDto(Guid Id, string Message, string Language, int Version, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc);

internal static class GreetingApi
{
    public const string Path = "/api/v1/greetings";

    private static CancellationToken Cancellation => Xunit.TestContext.Current.CancellationToken;

    public static Task<HttpResponseMessage> PostGreetingAsync(this HttpClient client, string? message = "Hello", string? language = "en-GB", string? idempotencyKey = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, Path) { Content = JsonContent.Create(new { message, language }) };

        if (idempotencyKey is not null)
        {
            request.Headers.Add("Idempotency-Key", idempotencyKey);
        }

        return client.SendAsync(request, Cancellation);
    }

    public static async Task<GreetingDto> CreateGreetingAsync(this HttpClient client, string message = "Hello")
    {
        var response = await client.PostGreetingAsync(message);
        response.EnsureSuccessStatusCode();

        return await response.ReadAsync<GreetingDto>();
    }

    public static Task<HttpResponseMessage> PutGreetingAsync(this HttpClient client, Guid id, string? ifMatch, string message = "Changed") =>
        client.SendWithVersionAsync(HttpMethod.Put, id, ifMatch, JsonContent.Create(new { message, language = "en-GB" }));

    public static Task<HttpResponseMessage> DeleteGreetingAsync(this HttpClient client, Guid id, string? ifMatch) =>
        client.SendWithVersionAsync(HttpMethod.Delete, id, ifMatch, content: null);

    public static async Task<T> ReadAsync<T>(this HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<T>(Cancellation)
        ?? throw new InvalidOperationException("The response body was empty.");

    public static async Task<string?> ReadProblemCodeAsync(this HttpResponseMessage response) =>
        (await response.ReadAsync<JsonElement>()).GetProperty("code").GetString();

    private static Task<HttpResponseMessage> SendWithVersionAsync(this HttpClient client, HttpMethod method, Guid id, string? ifMatch, HttpContent? content)
    {
        var request = new HttpRequestMessage(method, $"{Path}/{id}") { Content = content };

        if (ifMatch is not null)
        {
            // Skip client-side validation so malformed headers reach the server.
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        return client.SendAsync(request, Cancellation);
    }
}
