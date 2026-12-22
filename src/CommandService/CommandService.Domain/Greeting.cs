namespace HelloWorld.CommandService.Domain;

public sealed class Greeting
{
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

    public static Greeting Create(string ownerId, GreetingMessage message, LanguageTag language, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerId);

        // Version 7 IDs increase over time, which keeps inserts into a B-tree index efficient.
        return new Greeting(Guid.CreateVersion7(now), ownerId, message, language, version: 1, now, now);
    }

    public void Edit(string actorId, int expectedVersion, GreetingMessage message, LanguageTag language, DateTimeOffset now)
    {
        EnsureCanBeChanged(actorId, expectedVersion);

        Message = message;
        Language = language;
        Version++;
        UpdatedAtUtc = now;
    }

    /// <summary>
    /// Checks the loaded copy only. Two requests can both pass, so storage must compare the version
    /// again as part of the write.
    /// </summary>
    public void EnsureCanBeChanged(string actorId, int expectedVersion)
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

    /// <summary>An independent copy, so in-memory storage never shares a mutable instance.</summary>
    public Greeting Copy() => new(Id, OwnerId, Message, Language, Version, CreatedAtUtc, UpdatedAtUtc);
}
