using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HelloWorld.TestSupport;
using Xunit;

namespace HelloWorld.ReadSide.IntegrationTests;

/// <summary>The test's own view of the API, so an accidental contract change breaks a test.</summary>
internal sealed record GreetingDto(Guid Id, string Message, string Language, int Version, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc);

internal sealed record PageDto(GreetingDto[] Items, string? NextCursor);

public sealed class QueryApiTests(ReadSideFixture fixture) : IAsyncLifetime
{
    private const string Path = "/api/v1/greetings";

    private readonly HttpClient _client = fixture.CreateClient();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await fixture.ClearAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task A_greeting_is_returned_with_the_version_needed_to_change_it()
    {
        var id = Guid.NewGuid();
        await fixture.ProjectAsync(TestEvents.Created(id), TestEvents.Updated(id, version: 2));

        var response = await _client.GetAsync($"{Path}/{id}", Cancellation);

        Assert.Equal("\"2\"", response.Headers.ETag?.Tag);
        Assert.Equal(
            new GreetingDto(id, "Changed", "en-GB", 2, TestEvents.Now, TestEvents.Now),
            await response.Content.ReadFromJsonAsync<GreetingDto>(Cancellation));
    }

    [Fact]
    public async Task Missing_and_deleted_greetings_are_not_found()
    {
        var id = Guid.NewGuid();
        await fixture.ProjectAsync(TestEvents.Created(id), TestEvents.Deleted(id, version: 2));

        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"{Path}/{id}", Cancellation)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"{Path}/{Guid.NewGuid()}", Cancellation)).StatusCode);
        Assert.Empty((await GetPageAsync(string.Empty)).Items);
    }

    [Theory]
    [InlineData("createdAt")]
    [InlineData("-createdAt")]
    [InlineData("updatedAt")]
    [InlineData("-updatedAt")]
    public async Task Paging_returns_every_greeting_once_and_in_order(string sort)
    {
        // Groups of three share a time, so the order depends on the ID as well.
        for (var index = 0; index < 11; index++)
        {
            await fixture.ProjectAsync(TestEvents.Created(Guid.NewGuid(), createdAt: TestEvents.Now.AddMinutes(-(index / 3))));
        }

        var seen = new List<GreetingDto>();
        string? cursor = null;

        do
        {
            var page = await GetPageAsync($"?sort={sort}&pageSize=2" + (cursor is null ? string.Empty : $"&cursor={cursor}"));
            seen.AddRange(page.Items);
            cursor = page.NextCursor;
        }
        while (cursor is not null);

        var times = seen.Select(greeting => sort.EndsWith("createdAt", StringComparison.Ordinal) ? greeting.CreatedAtUtc : greeting.UpdatedAtUtc).ToList();
        Assert.Equal(11, seen.Select(greeting => greeting.Id).Distinct().Count());
        Assert.Equal(11, seen.Count);
        Assert.Equal(sort.StartsWith('-') ? times.OrderDescending() : times.Order(), times);
    }

    [Fact]
    public async Task New_greetings_do_not_disturb_a_client_that_is_paging()
    {
        for (var index = 0; index < 4; index++)
        {
            await fixture.ProjectAsync(TestEvents.Created(Guid.NewGuid(), createdAt: TestEvents.Now.AddMinutes(-index)));
        }

        var first = await GetPageAsync("?pageSize=2");
        await fixture.ProjectAsync(TestEvents.Created(Guid.NewGuid(), createdAt: TestEvents.Now.AddMinutes(1)));
        var second = await GetPageAsync($"?pageSize=2&cursor={first.NextCursor}");

        Assert.Empty(first.Items.Select(greeting => greeting.Id).Intersect(second.Items.Select(greeting => greeting.Id)));
        Assert.Equal(2, second.Items.Length);
        Assert.Null(second.NextCursor);
    }

    [Theory]
    [InlineData("?language=en-GB", "english")]
    [InlineData("?language=EN-gb", "english")]
    [InlineData("?language=ZH-hant-tw", "chinese")]
    [InlineData("?language=fr", "")]
    [InlineData("?createdFrom=2026-01-02T00:00:00Z", "chinese")]
    [InlineData("?createdTo=2026-01-02T00:00:00Z", "english")]
    [InlineData("?createdFrom=2026-01-02", "chinese")]
    [InlineData("?createdFrom=2026-01-02T01:00:00%2B01:00", "chinese")]
    [InlineData("?createdFrom=2026-01-01T00:00:00Z&createdTo=2026-01-03T00:00:00Z", "chinese,english")]
    public async Task Lists_can_be_filtered(string query, string expected)
    {
        await fixture.ProjectAsync(
            TestEvents.Created(Guid.NewGuid(), "english", "en-GB", new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)),
            TestEvents.Created(Guid.NewGuid(), "chinese", "zh-Hant-TW", new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero)));

        var page = await GetPageAsync(query);

        Assert.Equal(expected, string.Join(',', page.Items.Select(greeting => greeting.Message)));
    }

    [Theory]
    [InlineData("?pageSize=0", "pageSize")]
    [InlineData("?pageSize=101", "pageSize")]
    [InlineData("?sort=message", "sort")]
    [InlineData("?language=%00", "language")]
    [InlineData("?cursor=nonsense", "cursor")]
    [InlineData("?cursor=!", "cursor")]
    [InlineData("?createdFrom=2026-01-02&createdTo=2026-01-01", "createdTo")]
    [InlineData("/statistics?days=0", "days")]
    [InlineData("/statistics?days=367", "days")]
    public async Task Invalid_queries_name_the_field(string query, string field)
    {
        var response = await _client.GetAsync(Path + query, Cancellation);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Cancellation);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(field, Assert.Single(problem.GetProperty("errors").EnumerateObject()).Name);
    }

    [Fact]
    public async Task A_cursor_only_works_with_its_own_sort()
    {
        await fixture.ProjectAsync(TestEvents.Created(Guid.NewGuid()), TestEvents.Created(Guid.NewGuid()));
        var page = await GetPageAsync("?pageSize=1&sort=createdAt");

        var response = await _client.GetAsync($"{Path}?sort=-createdAt&cursor={page.NextCursor}", Cancellation);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Statistics_count_existing_greetings()
    {
        var deleted = Guid.NewGuid();
        var midnight = new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero);
        await fixture.ProjectAsync(
            TestEvents.Created(Guid.NewGuid(), language: "en-GB", createdAt: midnight),
            TestEvents.Created(Guid.NewGuid(), language: "en-GB", createdAt: midnight.AddTicks(-10)),
            TestEvents.Created(Guid.NewGuid(), language: "pl", createdAt: midnight.AddDays(-40)),
            TestEvents.Created(deleted),
            TestEvents.Deleted(deleted, version: 2));

        var statistics = await _client.GetFromJsonAsync<JsonElement>($"{Path}/statistics?days=2", Cancellation);

        var today = DateOnly.FromDateTime(midnight.UtcDateTime);
        Assert.Equal(3, statistics.GetProperty("total").GetInt64());
        Assert.Equal(
            [("en-GB", 2L), ("pl", 1L)],
            statistics.GetProperty("byLanguage").EnumerateArray().Select(item => (item.GetProperty("language").GetString(), item.GetProperty("count").GetInt64())));
        Assert.Equal(
            [(today.AddDays(-1), 1L), (today, 1L)],
            statistics.GetProperty("byDay").EnumerateArray().Select(item => (DateOnly.Parse(item.GetProperty("day").GetString()!, null), item.GetProperty("count").GetInt64())));
    }

    [Theory]
    [InlineData(null, HttpStatusCode.Unauthorized)]
    [InlineData("greetings:write", HttpStatusCode.Forbidden)]
    [InlineData("greetings:write greetings:read", HttpStatusCode.OK)]
    public async Task Reading_requires_the_read_scope(string? scope, HttpStatusCode expected)
    {
        foreach (var path in new[] { Path, $"{Path}/statistics" })
        {
            Assert.Equal(expected, (await fixture.CreateClient(scope).GetAsync(path, Cancellation)).StatusCode);
        }
    }

    [Fact]
    public async Task Readers_do_not_notice_a_database_restart()
    {
        await GetPageAsync(string.Empty);
        await fixture.Database.DisconnectAllAsync();

        await GetPageAsync(string.Empty);
    }

    [Fact]
    public async Task An_unreachable_database_gives_503()
    {
        var response = await fixture.CreateClientWithoutDatabase().GetAsync(Path, Cancellation);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.NotNull(response.Headers.RetryAfter);
    }

    private async Task<PageDto> GetPageAsync(string query) =>
        await _client.GetFromJsonAsync<PageDto>(Path + query, Cancellation)
        ?? throw new InvalidOperationException("The response body was empty.");
}
