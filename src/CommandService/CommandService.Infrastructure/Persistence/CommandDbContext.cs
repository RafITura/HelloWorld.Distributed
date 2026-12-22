using HelloWorld.CommandService.Application;
using HelloWorld.CommandService.Domain;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace HelloWorld.CommandService.Infrastructure.Persistence;

public sealed class CommandDbContext(DbContextOptions<CommandDbContext> options) : DbContext(options), IUnitOfWork
{
    public DbSet<Greeting> Greetings => Set<Greeting>();

    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();

    async Task IUnitOfWork.SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            // EF Core wraps all changes from one call in a single transaction.
            await SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception) when (exception.Entries is [{ Entity: Greeting } entry])
        {
            throw new GreetingVersionConflictException(entry.OriginalValues.GetValue<int>(nameof(Greeting.Version)));
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } violation)
        {
            throw violation.ConstraintName switch
            {
                GreetingConfiguration.UniqueContentIndex => new DuplicateGreetingException(),
                IdempotencyRecordConfiguration.PrimaryKey => new DuplicateIdempotencyKeyException(),
                _ => exception,
            };
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CommandDbContext).Assembly);
}
