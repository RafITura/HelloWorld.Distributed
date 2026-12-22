using Microsoft.EntityFrameworkCore;

namespace HelloWorld.ReadSide.Persistence;

public sealed class ReadDbContext(DbContextOptions<ReadDbContext> options) : DbContext(options)
{
    public DbSet<GreetingView> Greetings => Set<GreetingView>();

    /// <summary>The projector uses these names in SQL.</summary>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var greeting = modelBuilder.Entity<GreetingView>();
        greeting.ToTable("greetings");
        greeting.HasKey(view => view.Id).HasName("pk_greetings");
        greeting.HasQueryFilter(view => view.DeletedAtUtc == null);

        greeting.Property(view => view.Id).HasColumnName("id").ValueGeneratedNever();
        greeting.Property(view => view.Version).HasColumnName("version");
        greeting.Property(view => view.DeletedAtUtc).HasColumnName("deleted_at_utc");

        // Null only in tombstones, which the filter above hides. Lengths are the writer's rules, and
        // repeating them here would turn a relaxed rule into rejected events.
        greeting.Property(view => view.Message).HasColumnName("message").IsRequired(false);
        greeting.Property(view => view.Language).HasColumnName("language").IsRequired(false);
        greeting.Property(view => view.CreatedAtUtc).HasColumnName("created_at_utc").IsRequired();
        greeting.Property(view => view.UpdatedAtUtc).HasColumnName("updated_at_utc").IsRequired();

        // Each index ends with the ID, as paging does. PostgreSQL reads them in both directions.
        const string Visible = "deleted_at_utc IS NULL";
        greeting.HasIndex(view => new { view.CreatedAtUtc, view.Id }).HasFilter(Visible).HasDatabaseName("ix_greetings_created");
        greeting.HasIndex(view => new { view.UpdatedAtUtc, view.Id }).HasFilter(Visible).HasDatabaseName("ix_greetings_updated");
        greeting.HasIndex(view => new { view.Language, view.CreatedAtUtc, view.Id }).HasFilter(Visible).HasDatabaseName("ix_greetings_language_created");
    }
}
