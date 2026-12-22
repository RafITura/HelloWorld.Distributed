using HelloWorld.Contracts;
using HelloWorld.Messaging;
using Microsoft.EntityFrameworkCore;

namespace HelloWorld.NotificationService;

/// <summary>
/// Notifies the owner about each change. A send and a database write cannot share a transaction, so a
/// crash between them sends again with the same idempotency key. Recording first would instead risk
/// never sending.
/// </summary>
public sealed partial class GreetingNotifier(
    NotificationDbContext context,
    INotificationSender sender,
    TimeProvider timeProvider,
    ILogger<GreetingNotifier> logger) : IMessageHandler
{
    /// <summary>
    /// The topic keeps the latest event of every greeting forever. Without this limit, a new or reset
    /// consumer group would notify people about all of history.
    /// </summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(7);

    public async Task HandleAsync(IntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();

        if (integrationEvent.OccurredAtUtc < now - MaxAge)
        {
            LogTooOld(integrationEvent.EventId);
            return;
        }

        if (await context.SentNotifications.AnyAsync(sent => sent.EventId == integrationEvent.EventId, cancellationToken))
        {
            LogDuplicate(integrationEvent.EventId);
            return;
        }

        await sender.SendAsync(CreateNotification(integrationEvent), cancellationToken);

        // During a rebalance another consumer may have handled the same event. That is not an error.
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO sent_notifications (event_id, greeting_id, event_type, sent_at_utc)
            VALUES ({integrationEvent.EventId}, {integrationEvent.AggregateId}, {integrationEvent.EventType}, {now})
            ON CONFLICT (event_id) DO NOTHING
            """,
            cancellationToken);
    }

    private static Notification CreateNotification(IntegrationEvent integrationEvent)
    {
        var (recipient, text) = integrationEvent switch
        {
            GreetingCreatedIntegrationEvent created => (created.Payload.OwnerId, $"You created the greeting \"{created.Payload.Message}\"."),
            GreetingUpdatedIntegrationEvent updated => (updated.Payload.OwnerId, $"You changed a greeting to \"{updated.Payload.Message}\"."),
            GreetingDeletedIntegrationEvent deleted => (deleted.Payload.OwnerId, "You deleted a greeting."),
            _ => throw new UnsupportedEventException(integrationEvent.EventType, integrationEvent.EventVersion),
        };

        return new Notification(integrationEvent.EventId, recipient, text);
    }

    [LoggerMessage(LogLevel.Information, "Skipped event {EventId}, which is too old to notify anyone about")]
    private partial void LogTooOld(Guid eventId);

    [LoggerMessage(LogLevel.Information, "Skipped event {EventId}, which was already handled")]
    private partial void LogDuplicate(Guid eventId);
}
