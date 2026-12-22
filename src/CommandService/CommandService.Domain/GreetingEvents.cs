namespace HelloWorld.CommandService.Domain;

/// <summary>Something that happened to a greeting. Internal to this service, unlike integration events.</summary>
public abstract record GreetingEvent(Guid GreetingId, string OwnerId, int Version, DateTimeOffset OccurredAtUtc);

public sealed record GreetingCreated(Guid GreetingId, string OwnerId, int Version, GreetingMessage Message, LanguageTag Language, DateTimeOffset OccurredAtUtc)
    : GreetingEvent(GreetingId, OwnerId, Version, OccurredAtUtc);

public sealed record GreetingUpdated(Guid GreetingId, string OwnerId, int Version, GreetingMessage Message, LanguageTag Language, DateTimeOffset CreatedAtUtc, DateTimeOffset OccurredAtUtc)
    : GreetingEvent(GreetingId, OwnerId, Version, OccurredAtUtc);

public sealed record GreetingDeleted(Guid GreetingId, string OwnerId, int Version, DateTimeOffset OccurredAtUtc)
    : GreetingEvent(GreetingId, OwnerId, Version, OccurredAtUtc);
