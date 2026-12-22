using HelloWorld.CommandService.Application;
using HelloWorld.CommandService.Domain;
using HelloWorld.CommandService.Infrastructure.Outbox;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace HelloWorld.CommandService.Infrastructure.Persistence;

internal sealed class UnitOfWork(CommandDbContext context, IRequestContext request) : IUnitOfWork
{
    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        var messages = context.ChangeTracker.Entries<Greeting>()
            .SelectMany(entry => entry.Entity.Events)
            .Select(greetingEvent => OutboxMessage.From(IntegrationEventMapper.Map(greetingEvent, request)))
            .ToList();
        context.OutboxMessages.AddRange(messages);

        try
        {
            // One call is one transaction: the greeting and its events are saved together or not at all.
            await context.SaveChangesAsync(cancellationToken);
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
}
