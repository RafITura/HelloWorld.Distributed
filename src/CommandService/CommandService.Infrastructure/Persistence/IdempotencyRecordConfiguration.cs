using System.Text.Json;
using HelloWorld.CommandService.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HelloWorld.CommandService.Infrastructure.Persistence;

internal sealed class IdempotencyRecordConfiguration : IEntityTypeConfiguration<IdempotencyRecord>
{
    public const string PrimaryKey = "pk_idempotency_records";

    public void Configure(EntityTypeBuilder<IdempotencyRecord> builder)
    {
        builder.ToTable("idempotency_records");
        builder.HasKey(record => new { record.OwnerId, record.Key }).HasName(PrimaryKey);

        builder.Property(record => record.OwnerId).HasColumnName("owner_id").HasMaxLength(ColumnLengths.OwnerId);
        builder.Property(record => record.Key).HasColumnName("key").HasMaxLength(ColumnLengths.IdempotencyKey);
        builder.Property(record => record.Response)
            .HasColumnName("response")
            .HasColumnType("jsonb")
            .HasConversion(
                response => JsonSerializer.Serialize(response, JsonSerializerOptions.Web),
                json => JsonSerializer.Deserialize<GreetingDetails>(json, JsonSerializerOptions.Web)!);
        builder.Property(record => record.CreatedAtUtc).HasColumnName("created_at_utc");

        builder.HasIndex(record => record.CreatedAtUtc).HasDatabaseName("ix_idempotency_records_created_at_utc");
    }
}
