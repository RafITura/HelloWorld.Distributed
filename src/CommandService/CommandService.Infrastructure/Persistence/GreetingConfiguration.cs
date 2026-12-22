using HelloWorld.CommandService.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HelloWorld.CommandService.Infrastructure.Persistence;

internal sealed class GreetingConfiguration : IEntityTypeConfiguration<Greeting>
{
    public const string UniqueContentIndex = "ux_greetings_owner_language_message";

    public void Configure(EntityTypeBuilder<Greeting> builder)
    {
        builder.ToTable("greetings");
        builder.HasKey(greeting => greeting.Id).HasName("pk_greetings");

        builder.Property(greeting => greeting.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(greeting => greeting.OwnerId).HasColumnName("owner_id").HasMaxLength(ColumnLengths.OwnerId);
        builder.Property(greeting => greeting.Message)
            .HasColumnName("message")
            .HasMaxLength(GreetingMessage.MaxLength)
            .HasConversion(message => message.Value, value => GreetingMessage.Create(value));
        builder.Property(greeting => greeting.Language)
            .HasColumnName("language")
            .HasMaxLength(ColumnLengths.Language)
            .HasConversion(language => language.Value, value => LanguageTag.Create(value));
        builder.Property(greeting => greeting.CreatedAtUtc).HasColumnName("created_at_utc");
        builder.Property(greeting => greeting.UpdatedAtUtc).HasColumnName("updated_at_utc");

        // Adds "AND version = <loaded version>" to every UPDATE and DELETE.
        builder.Property(greeting => greeting.Version).HasColumnName("version").IsConcurrencyToken();

        builder.Ignore(greeting => greeting.Events);

        builder.HasIndex(greeting => new { greeting.OwnerId, greeting.Language, greeting.Message })
            .IsUnique()
            .HasDatabaseName(UniqueContentIndex);
    }
}
