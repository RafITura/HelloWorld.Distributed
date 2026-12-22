using HelloWorld.CommandService.Application;
using HelloWorld.CommandService.Domain;
using HelloWorld.CommandService.Infrastructure.Outbox;
using Microsoft.EntityFrameworkCore;

namespace HelloWorld.CommandService.Infrastructure.Persistence;

public sealed class CommandDbContext : DbContext
{
    public CommandDbContext(DbContextOptions<CommandDbContext> options)
        : base(options)
    {
        // By default a single statement commits without a transaction, which would hide the commit from
        // the retry strategy.
        Database.AutoTransactionBehavior = AutoTransactionBehavior.Always;
    }

    public DbSet<Greeting> Greetings => Set<Greeting>();

    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    /// <summary>True once the latest transaction may have been saved. See <see cref="UnsavedOnlyRetryStrategy"/>.</summary>
    internal bool CommitWasSent { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CommandDbContext).Assembly);
}
