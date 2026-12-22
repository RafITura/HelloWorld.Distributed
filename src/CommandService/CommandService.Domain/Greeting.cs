namespace HelloWorld.CommandService.Domain;

public sealed class Greeting
{
    private readonly List<GreetingEvent> _events = [];

    private Greeting(Guid id, string ownerId, GreetingMessage message, LanguageTag language, int version, DateTimeOffset createdAtUtc, DateTimeOffset updatedAtUtc)
    {
        Id = id;
        OwnerId = ownerId;
        Message = message;
        Language = language;
        Version = version;
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = updatedAtUtc;
    }

    public Guid Id { get; }

    public string OwnerId { get; }

    public GreetingMessage Message { get; private set; }

    public LanguageTag Language { get; private set; }

    /// <summary>Starts at 1 and increases by one with every change. Becomes <c>AggregateVersion</c> in events.</summary>
    public int Version { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    /// <summary>What happened since the greeting was created or loaded.</summary>
    public IReadOnlyList<GreetingEvent> Events => _events;

    public static Greeting Create(string ownerId, GreetingMessage message, LanguageTag language, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerId);

        // Version 7 IDs increase over time, which keeps inserts into a B-tree index efficient.
        var greeting = new Greeting(Guid.CreateVersion7(now), ownerId, message, language, version: 1, now, now);
        greeting._events.Add(new GreetingCreated(greeting.Id, ownerId, greeting.Version, message, language, now));

        return greeting;
    }

    public void Edit(string actorId, int expectedVersion, GreetingMessage message, LanguageTag language, DateTimeOffset now)
    {
        EnsureCanBeChanged(actorId, expectedVersion);

        Message = message;
        Language = language;
        Version++;
        UpdatedAtUtc = now;
        _events.Add(new GreetingUpdated(Id, OwnerId, Version, message, language, CreatedAtUtc, now));
    }

    /// <summary>Deletion is the last version, so consumers can tell it from an older update that arrives late.</summary>
    public void Delete(string actorId, int expectedVersion, DateTimeOffset now)
    {
        EnsureCanBeChanged(actorId, expectedVersion);

        Version++;
        _events.Add(new GreetingDeleted(Id, OwnerId, Version, now));
    }

    /// <summary>
    /// Checks the loaded copy only. Two requests can both pass, so the database compares the version
    /// again as part of the write.
    /// </summary>
    private void EnsureCanBeChanged(string actorId, int expectedVersion)
    {
        if (actorId != OwnerId)
        {
            throw new GreetingOwnershipException();
        }

        if (expectedVersion != Version)
        {
            throw new GreetingVersionConflictException(expectedVersion);
        }
    }
}
