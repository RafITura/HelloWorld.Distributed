using HelloWorld.Contracts;

namespace HelloWorld.TestSupport;

/// <summary>Valid events with only the interesting parts chosen by the test.</summary>
public static class TestEvents
{
    // Whole seconds survive the round trip through PostgreSQL unchanged.
    public static DateTimeOffset Now { get; } = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());

    public static GreetingCreatedIntegrationEvent Created(
        Guid greetingId,
        string message = "Hello",
        string language = "en-GB",
        DateTimeOffset? createdAt = null,
        DateTimeOffset? occurredAt = null) => new()
        {
            EventId = Guid.NewGuid(),
            AggregateId = greetingId,
            AggregateVersion = 1,
            OccurredAtUtc = occurredAt ?? Now,
            CorrelationId = "correlation",
            CausationId = "causation",
            Payload = Snapshot(message, language, createdAt ?? Now, createdAt ?? Now),
        };

    public static GreetingUpdatedIntegrationEvent Updated(Guid greetingId, int version, string message = "Changed", DateTimeOffset? updatedAt = null) => new()
    {
        EventId = Guid.NewGuid(),
        AggregateId = greetingId,
        AggregateVersion = version,
        OccurredAtUtc = updatedAt ?? Now,
        CorrelationId = "correlation",
        CausationId = "causation",
        Payload = Snapshot(message, "en-GB", Now, updatedAt ?? Now),
    };

    public static GreetingDeletedIntegrationEvent Deleted(Guid greetingId, int version) => new()
    {
        EventId = Guid.NewGuid(),
        AggregateId = greetingId,
        AggregateVersion = version,
        OccurredAtUtc = Now,
        CorrelationId = "correlation",
        CausationId = "causation",
        Payload = new DeletedGreeting { OwnerId = "alice" },
    };

    private static GreetingSnapshot Snapshot(string message, string language, DateTimeOffset createdAt, DateTimeOffset updatedAt) =>
        new() { OwnerId = "alice", Message = message, Language = language, CreatedAtUtc = createdAt, UpdatedAtUtc = updatedAt };
}
