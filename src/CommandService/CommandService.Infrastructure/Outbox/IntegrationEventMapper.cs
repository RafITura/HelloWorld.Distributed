using HelloWorld.CommandService.Application;
using HelloWorld.CommandService.Domain;
using HelloWorld.Contracts;

namespace HelloWorld.CommandService.Infrastructure.Outbox;

/// <summary>Translates internal events to the public contract, so the domain can change without breaking consumers.</summary>
internal static class IntegrationEventMapper
{
    public static IntegrationEvent Map(GreetingEvent greetingEvent, IRequestContext request)
    {
        var eventId = Guid.CreateVersion7(greetingEvent.OccurredAtUtc);

        return greetingEvent switch
        {
            GreetingCreated created => new GreetingCreatedIntegrationEvent
            {
                EventId = eventId,
                AggregateId = created.GreetingId,
                AggregateVersion = created.Version,
                OccurredAtUtc = created.OccurredAtUtc,
                CorrelationId = request.CorrelationId,
                CausationId = request.CausationId,
                Payload = Snapshot(created.OwnerId, created.Message, created.Language, created.OccurredAtUtc, created.OccurredAtUtc),
            },
            GreetingUpdated updated => new GreetingUpdatedIntegrationEvent
            {
                EventId = eventId,
                AggregateId = updated.GreetingId,
                AggregateVersion = updated.Version,
                OccurredAtUtc = updated.OccurredAtUtc,
                CorrelationId = request.CorrelationId,
                CausationId = request.CausationId,
                Payload = Snapshot(updated.OwnerId, updated.Message, updated.Language, updated.CreatedAtUtc, updated.OccurredAtUtc),
            },
            GreetingDeleted deleted => new GreetingDeletedIntegrationEvent
            {
                EventId = eventId,
                AggregateId = deleted.GreetingId,
                AggregateVersion = deleted.Version,
                OccurredAtUtc = deleted.OccurredAtUtc,
                CorrelationId = request.CorrelationId,
                CausationId = request.CausationId,
                Payload = new DeletedGreeting { OwnerId = deleted.OwnerId },
            },
            _ => throw new InvalidOperationException($"No integration event is defined for {greetingEvent.GetType().Name}."),
        };
    }

    private static GreetingSnapshot Snapshot(string ownerId, GreetingMessage message, LanguageTag language, DateTimeOffset createdAtUtc, DateTimeOffset updatedAtUtc) => new()
    {
        OwnerId = ownerId,
        Message = message.Value,
        Language = language.Value,
        CreatedAtUtc = createdAtUtc,
        UpdatedAtUtc = updatedAtUtc,
    };
}
