using System.Text;
using System.Text.Json.Nodes;
using Xunit;

namespace HelloWorld.Contracts.Tests;

/// <summary>
/// The sample files are messages that may already be stored in Kafka. If a change breaks one of these
/// tests, add a new event version instead of editing the sample.
/// </summary>
public sealed class EventContractTests
{
    private static readonly DateTimeOffset _created = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid _greetingId = Guid.Parse("0199d3a4-1111-7000-8000-000000000001");

    public static TheoryData<string, IntegrationEvent> Events => new()
    {
        { "greeting-created.v1.json", new GreetingCreatedIntegrationEvent { EventId = EventId(1), AggregateId = _greetingId, AggregateVersion = 1, OccurredAtUtc = Day(1), CorrelationId = "correlation-1", CausationId = "request-1", Payload = Snapshot("Hello 👋", _created) } },
        { "greeting-updated.v1.json", new GreetingUpdatedIntegrationEvent { EventId = EventId(2), AggregateId = _greetingId, AggregateVersion = 2, OccurredAtUtc = Day(2), CorrelationId = "correlation-2", CausationId = "request-2", Payload = Snapshot("Goodbye", Day(2)) } },
        { "greeting-deleted.v1.json", new GreetingDeletedIntegrationEvent { EventId = EventId(3), AggregateId = _greetingId, AggregateVersion = 3, OccurredAtUtc = Day(3), CorrelationId = "correlation-3", CausationId = "request-3", Payload = new DeletedGreeting { OwnerId = "alice" } } },
    };

    [Theory]
    [MemberData(nameof(Events), DisableDiscoveryEnumeration = true)]
    public void Stored_messages_can_still_be_read(string sample, IntegrationEvent expected) =>
        Assert.Equal(expected, EventSerializer.Deserialize(ReadSample(sample)));

    [Theory]
    [MemberData(nameof(Events), DisableDiscoveryEnumeration = true)]
    public void Produced_messages_keep_their_shape(string sample, IntegrationEvent integrationEvent)
    {
        var produced = JsonNode.Parse(EventSerializer.Serialize(integrationEvent));

        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(ReadSample(sample)), produced), produced?.ToJsonString());
    }

    [Fact]
    public void Added_fields_are_ignored()
    {
        var message = Sample();
        message["addedLater"] = "value";
        message["payload"]!["addedLater"] = 1;

        Assert.IsType<GreetingCreatedIntegrationEvent>(Deserialize(message));
    }

    [Theory]
    [InlineData("eventId")]
    [InlineData("eventType")]
    [InlineData("eventVersion")]
    [InlineData("aggregateId")]
    [InlineData("aggregateVersion")]
    [InlineData("occurredAtUtc")]
    [InlineData("correlationId")]
    [InlineData("causationId")]
    [InlineData("payload")]
    public void A_missing_or_null_field_is_invalid(string field)
    {
        var missing = Sample();
        missing.Remove(field);
        var isNull = Sample();
        isNull[field] = null;

        Assert.Throws<InvalidEventException>(() => Deserialize(missing));
        Assert.Throws<InvalidEventException>(() => Deserialize(isNull));
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{ not json")]
    public void Damaged_messages_are_invalid(string message) =>
        Assert.Throws<InvalidEventException>(() => EventSerializer.Deserialize(Encoding.UTF8.GetBytes(message)));

    [Fact]
    public void An_aggregate_version_below_one_is_invalid()
    {
        var message = Sample();
        message["aggregateVersion"] = 0;

        Assert.Throws<InvalidEventException>(() => Deserialize(message));
    }

    [Theory]
    [InlineData("eventVersion", 2)]
    [InlineData("eventType", "greeting.archived")]
    public void Newer_contracts_are_unsupported_rather_than_invalid(string field, object value)
    {
        var message = Sample();
        message[field] = JsonValue.Create(value);

        // A new version may have a completely different payload.
        message["payload"] = "new shape";

        Assert.Throws<UnsupportedEventException>(() => Deserialize(message));
    }

    private static JsonObject Sample() => JsonNode.Parse(ReadSample("greeting-created.v1.json"))!.AsObject();

    private static byte[] ReadSample(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Samples", name));

    private static IntegrationEvent Deserialize(JsonNode message) =>
        EventSerializer.Deserialize(Encoding.UTF8.GetBytes(message.ToJsonString()));

    private static GreetingSnapshot Snapshot(string message, DateTimeOffset updatedAtUtc) => new()
    {
        OwnerId = "alice",
        Message = message,
        Language = "en-GB",
        CreatedAtUtc = _created,
        UpdatedAtUtc = updatedAtUtc,
    };

    private static Guid EventId(int number) => Guid.Parse($"0199d3a4-0000-7000-8000-00000000000{number}");

    private static DateTimeOffset Day(int number) => _created.AddDays(number - 1);
}
