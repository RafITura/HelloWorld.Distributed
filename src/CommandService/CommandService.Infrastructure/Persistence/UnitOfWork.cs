using Confluent.Kafka;
using HelloWorld.CommandService.Application;
using HelloWorld.CommandService.Domain;
using HelloWorld.Contracts;
using HelloWorld.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace HelloWorld.CommandService.Infrastructure.Persistence;

internal sealed partial class UnitOfWork(CommandDbContext context, IEventPublisher publisher, IRequestContext request, ILogger<UnitOfWork> logger)
    : IUnitOfWork
{
    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        // Collect first: a deleted greeting is no longer tracked after saving.
        var events = context.ChangeTracker.Entries<Greeting>()
            .SelectMany(entry => entry.Entity.Events)
            .Select(greetingEvent => IntegrationEventMapper.Map(greetingEvent, request))
            .ToList();

        await SaveAsync(cancellationToken);

        // DUAL WRITE: the greeting is saved, but a crash or a Kafka failure from here on loses the
        // event. Phase 8 replaces this with the transactional outbox.
        foreach (var integrationEvent in events)
        {
            try
            {
                await publisher.PublishAsync(GreetingTopics.Events, integrationEvent);
            }
            catch (KafkaException exception)
            {
                LogEventLost(exception, integrationEvent.EventType, integrationEvent.EventId);
            }
        }
    }

    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            // EF Core wraps all changes from one call in a single transaction.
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

    [LoggerMessage(LogLevel.Error, "Lost {EventType} {EventId}: it was saved but could not be published")]
    private partial void LogEventLost(Exception exception, string eventType, Guid eventId);
}
