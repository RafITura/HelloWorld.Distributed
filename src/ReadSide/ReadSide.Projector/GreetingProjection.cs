using HelloWorld.Contracts;
using HelloWorld.Messaging;
using HelloWorld.ReadSide.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HelloWorld.ReadSide.Projector;

/// <summary>
/// Applies events to the read model. Every event holds the full state, so the highest version wins and
/// everything else can be ignored: duplicates, late events and gaps need no special handling.
/// </summary>
public sealed partial class GreetingProjection(ReadDbContext context, ILogger<GreetingProjection> logger) : IMessageHandler
{
    public async Task HandleAsync(IntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        var changedRows = integrationEvent switch
        {
            GreetingCreatedIntegrationEvent created => await SaveAsync(created, created.Payload, cancellationToken),
            GreetingUpdatedIntegrationEvent updated => await SaveAsync(updated, updated.Payload, cancellationToken),
            GreetingDeletedIntegrationEvent deleted => await DeleteAsync(deleted, cancellationToken),
            _ => throw new UnsupportedEventException(integrationEvent.EventType, integrationEvent.EventVersion),
        };

        if (changedRows == 0)
        {
            LogIgnored(integrationEvent.EventId, integrationEvent.AggregateId, integrationEvent.AggregateVersion);
        }
    }

    // The database compares versions and writes in one atomic statement. Reading the version first would
    // let two consumers overwrite each other during a rebalance.
    private Task<int> SaveAsync(IntegrationEvent source, GreetingSnapshot greeting, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO greetings (id, version, message, language, created_at_utc, updated_at_utc)
            VALUES ({source.AggregateId}, {source.AggregateVersion}, {greeting.Message}, {greeting.Language},
                    {greeting.CreatedAtUtc.ToUniversalTime()}, {greeting.UpdatedAtUtc.ToUniversalTime()})
            ON CONFLICT (id) DO UPDATE SET
                version = excluded.version,
                message = excluded.message,
                language = excluded.language,
                created_at_utc = excluded.created_at_utc,
                updated_at_utc = excluded.updated_at_utc
            WHERE greetings.version < excluded.version
            """,
            cancellationToken);

    private Task<int> DeleteAsync(GreetingDeletedIntegrationEvent source, CancellationToken cancellationToken)
    {
        var deletedAt = source.OccurredAtUtc.ToUniversalTime();

        // Inserts a tombstone even when the greeting is unknown, because older events may still arrive.
        return context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO greetings (id, version, created_at_utc, updated_at_utc, deleted_at_utc)
            VALUES ({source.AggregateId}, {source.AggregateVersion}, {deletedAt}, {deletedAt}, {deletedAt})
            ON CONFLICT (id) DO UPDATE SET
                version = excluded.version,
                message = NULL,
                language = NULL,
                updated_at_utc = excluded.updated_at_utc,
                deleted_at_utc = excluded.deleted_at_utc
            WHERE greetings.version < excluded.version
            """,
            cancellationToken);
    }

    [LoggerMessage(LogLevel.Information, "Ignored event {EventId}: greeting {GreetingId} already has version {Version} or higher")]
    private partial void LogIgnored(Guid eventId, Guid greetingId, int version);
}
