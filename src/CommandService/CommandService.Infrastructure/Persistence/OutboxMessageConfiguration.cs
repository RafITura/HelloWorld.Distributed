using HelloWorld.CommandService.Infrastructure.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HelloWorld.CommandService.Infrastructure.Persistence;

/// <summary><see cref="OutboxStore"/> uses these names in SQL.</summary>
internal sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("outbox_messages");
        builder.HasKey(message => message.Id).HasName("pk_outbox_messages");

        builder.Property(message => message.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        builder.Property(message => message.EventId).HasColumnName("event_id");
        builder.Property(message => message.AggregateId).HasColumnName("aggregate_id");
        builder.Property(message => message.EventType).HasColumnName("event_type").HasMaxLength(100);
        builder.Property(message => message.Payload).HasColumnName("payload");
        builder.Property(message => message.TraceParent).HasColumnName("trace_parent").HasMaxLength(100);
        builder.Property(message => message.CreatedAtUtc).HasColumnName("created_at_utc");
        builder.Property(message => message.PublishedAtUtc).HasColumnName("published_at_utc");
        builder.Property(message => message.PoisonedAtUtc).HasColumnName("poisoned_at_utc");
        builder.Property(message => message.Error).HasColumnName("error").HasMaxLength(200);

        // Partial indexes stay tiny, because almost every row is published and healthy.
        builder.HasIndex(message => message.Id).HasFilter("published_at_utc IS NULL").HasDatabaseName("ix_outbox_messages_pending");
        builder.HasIndex(message => message.AggregateId).HasFilter("poisoned_at_utc IS NOT NULL").HasDatabaseName("ix_outbox_messages_poisoned");
        builder.HasIndex(message => message.PublishedAtUtc).HasFilter("published_at_utc IS NOT NULL").HasDatabaseName("ix_outbox_messages_published_at_utc");
    }
}
