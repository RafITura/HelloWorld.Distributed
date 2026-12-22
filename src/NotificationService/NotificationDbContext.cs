using Microsoft.EntityFrameworkCore;

namespace HelloWorld.NotificationService;

/// <summary>
/// Remembers which events were already handled. Unlike the read model, a sent message cannot be
/// overwritten by a newer version, so this service must recognize each event.
/// </summary>
public sealed class SentNotification
{
    public Guid EventId { get; init; }

    public Guid GreetingId { get; init; }

    public required string EventType { get; init; }

    public DateTimeOffset SentAtUtc { get; init; }
}

public sealed class NotificationDbContext(DbContextOptions<NotificationDbContext> options) : DbContext(options)
{
    public DbSet<SentNotification> SentNotifications => Set<SentNotification>();

    /// <summary><see cref="GreetingNotifier"/> uses these names in SQL.</summary>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var notification = modelBuilder.Entity<SentNotification>();
        notification.ToTable("sent_notifications");
        notification.HasKey(sent => sent.EventId).HasName("pk_sent_notifications");
        notification.Property(sent => sent.EventId).HasColumnName("event_id").ValueGeneratedNever();
        notification.Property(sent => sent.GreetingId).HasColumnName("greeting_id");
        notification.Property(sent => sent.EventType).HasColumnName("event_type");
        notification.Property(sent => sent.SentAtUtc).HasColumnName("sent_at_utc");
    }
}
