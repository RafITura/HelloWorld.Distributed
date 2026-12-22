namespace HelloWorld.Contracts;

/// <summary>The fields every event carries. See ADR-0005 for the compatibility rules.</summary>
public abstract record IntegrationEvent
{
    /// <summary>Identifies this event. A redelivered event keeps its ID.</summary>
    public required Guid EventId { get; init; }

    public abstract string EventType { get; }

    /// <summary>The version of this message's shape.</summary>
    public abstract int EventVersion { get; }

    public required Guid AggregateId { get; init; }

    /// <summary>The revision of the greeting. Consumers use it to ignore stale and duplicate events.</summary>
    public required int AggregateVersion { get; init; }

    public required DateTimeOffset OccurredAtUtc { get; init; }

    /// <summary>Shared by everything that results from one original request.</summary>
    public required string CorrelationId { get; init; }

    /// <summary>The request or event that directly caused this one.</summary>
    public required string CausationId { get; init; }
}
