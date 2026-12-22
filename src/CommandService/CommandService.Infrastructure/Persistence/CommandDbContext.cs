using HelloWorld.CommandService.Application;
using HelloWorld.CommandService.Domain;
using HelloWorld.CommandService.Infrastructure.Outbox;
using Microsoft.EntityFrameworkCore;

namespace HelloWorld.CommandService.Infrastructure.Persistence;

public sealed class CommandDbContext(DbContextOptions<CommandDbContext> options) : DbContext(options)
{
    public DbSet<Greeting> Greetings => Set<Greeting>();

    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CommandDbContext).Assembly);
}
