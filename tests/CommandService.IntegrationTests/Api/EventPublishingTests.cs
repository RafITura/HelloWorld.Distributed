using System.Net;
using System.Text;
using HelloWorld.Contracts;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace HelloWorld.CommandService.IntegrationTests.Api;

public sealed class EventPublishingTests(CommandApiFactory factory)
{
    private readonly HttpClient _client = factory.CreateUserClient();

    [Fact]
    public async Task Each_change_publishes_one_event_in_order()
    {
        _client.DefaultRequestHeaders.Add("X-Correlation-Id", "my-correlation-id");
        var greeting = await _client.CreateGreetingAsync();
        var updated = await (await _client.PutGreetingAsync(greeting.Id, "\"1\"")).ReadAsync<GreetingDto>();
        await _client.DeleteGreetingAsync(greeting.Id, "\"2\"");

        var events = ReadEvents(greeting.Id);

        Assert.Equal([1, 2, 3], events.Select(published => published.AggregateVersion));
        Assert.Equal(3, events.Select(published => published.EventId).Distinct().Count());
        Assert.All(events, published => Assert.Equal("my-correlation-id", published.CorrelationId));
        Assert.Equal(greeting.Message, Assert.IsType<GreetingCreatedIntegrationEvent>(events[0]).Payload.Message);
        var update = Assert.IsType<GreetingUpdatedIntegrationEvent>(events[1]).Payload;
        Assert.Equal((updated.Message, updated.CreatedAtUtc, updated.UpdatedAtUtc), (update.Message, update.CreatedAtUtc, update.UpdatedAtUtc));
        Assert.IsType<GreetingDeletedIntegrationEvent>(events[2]);
    }

    [Fact]
    public async Task Rejected_and_repeated_requests_publish_nothing()
    {
        var first = await (await _client.PostGreetingAsync(idempotencyKey: "key")).ReadAsync<GreetingDto>();
        await _client.PostGreetingAsync(idempotencyKey: "key");
        await _client.PutGreetingAsync(first.Id, "\"9\"");
        await _client.DeleteGreetingAsync(first.Id, "\"9\"");

        Assert.Single(ReadEvents(first.Id));
    }

    [Theory]
    [InlineData("safe-ID_1.0", true)]
    [InlineData("has spaces", false)]
    [InlineData("<script>", false)]
    public async Task Only_safe_correlation_ids_are_accepted(string supplied, bool accepted)
    {
        _client.DefaultRequestHeaders.Add("X-Correlation-Id", supplied);

        var response = await _client.PostGreetingAsync();

        Assert.Equal(accepted, response.Headers.GetValues("X-Correlation-Id").Single() == supplied);
    }

    // Documents the dual-write problem. The outbox in Phase 8 must turn this around.
    [Fact]
    public async Task An_event_is_lost_when_Kafka_is_unavailable()
    {
        await using var host = factory.WithWebHostBuilder(builder => builder.UseSetting("Kafka:BootstrapServers", "127.0.0.1:1"));

        var response = await factory.CreateUserClient(host: host).PostGreetingAsync();
        var greeting = await response.ReadAsync<GreetingDto>();

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Empty(ReadEvents(greeting.Id));
    }

    private List<IntegrationEvent> ReadEvents(Guid greetingId) =>
        [.. factory.Kafka.ReadAll(GreetingTopics.Events)
            .Where(result => Encoding.UTF8.GetString(result.Message.Key!) == greetingId.ToString())
            .Select(result => EventSerializer.Deserialize(result.Message.Value))];
}
