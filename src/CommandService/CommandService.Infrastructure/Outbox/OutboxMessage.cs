using System.Diagnostics;
using HelloWorld.Contracts;

namespace HelloWorld.CommandService.Infrastructure.Outbox;

/// <summary>An event saved in the same transaction as the change it describes.</summary>
public sealed class OutboxMessage
{
    /// <summary>
    /// Assigned on insert. Events of one greeting are always in this order, but a lower ID can commit
    /// after a higher one, so never use it to decide what has been read.
    /// </summary>
    public long Id { get; private set; }

    public required Guid EventId { get; init; }

    public required Guid AggregateId { get; init; }

    public required string EventType { get; init; }

    public required string Payload { get; init; }

    /// <summary>Connects the background publisher's work to the original request's trace.</summary>
    public string? TraceParent { get; init; }

    public required DateTimeOffset CreatedAtUtc { get; init; }

    public DateTimeOffset? PublishedAtUtc { get; init; }

    /// <summary>Set when Kafka will never accept this message. Later events of the same greeting wait.</summary>
    public DateTimeOffset? PoisonedAtUtc { get; init; }

    public string? Error { get; init; }

    public static OutboxMessage From(IntegrationEvent integrationEvent) => new()
    {
        EventId = integrationEvent.EventId,
        AggregateId = integrationEvent.AggregateId,
        EventType = integrationEvent.EventType,
        Payload = EventSerializer.Serialize(integrationEvent),
        TraceParent = Activity.Current?.Id,
        CreatedAtUtc = integrationEvent.OccurredAtUtc,
    };
}
