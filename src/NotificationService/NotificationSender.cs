namespace HelloWorld.NotificationService;

/// <param name="IdempotencyKey">Lets the provider recognize a repeat. It is the same on every attempt.</param>
public sealed record Notification(Guid IdempotencyKey, string RecipientId, string Text);

public interface INotificationSender
{
    Task SendAsync(Notification notification, CancellationToken cancellationToken);
}

/// <summary>Stands in for an email or push provider.</summary>
internal sealed partial class SimulatedNotificationSender(ILogger<SimulatedNotificationSender> logger) : INotificationSender
{
    public Task SendAsync(Notification notification, CancellationToken cancellationToken)
    {
        // The recipient and text are personal data, so they stay out of the log.
        LogSent(notification.IdempotencyKey);
        return Task.CompletedTask;
    }

    [LoggerMessage(LogLevel.Information, "Simulated sending notification {IdempotencyKey}")]
    private partial void LogSent(Guid idempotencyKey);
}
