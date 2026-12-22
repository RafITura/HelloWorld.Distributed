using HelloWorld.CommandService.Application;
using HelloWorld.CommandService.Domain;

namespace HelloWorld.CommandService.Infrastructure;

/// <summary>
/// Temporary storage until PostgreSQL arrives in Phase 6. Data is lost on restart and is not shared
/// between instances. The lock plays the part of the database's unique index and version check.
/// </summary>
public sealed class InMemoryGreetingRepository : IGreetingRepository
{
    private readonly Lock _lock = new();
    private readonly Dictionary<Guid, Greeting> _greetings = [];

    public Task<Greeting?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            return Task.FromResult(_greetings.GetValueOrDefault(id)?.Copy());
        }
    }

    public Task AddAsync(Greeting greeting, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            EnsureUnique(greeting);
            _greetings.Add(greeting.Id, greeting.Copy());
        }

        return Task.CompletedTask;
    }

    public Task UpdateAsync(Greeting greeting, int expectedVersion, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            EnsureVersion(greeting.Id, expectedVersion);
            EnsureUnique(greeting);
            _greetings[greeting.Id] = greeting.Copy();
        }

        return Task.CompletedTask;
    }

    public Task DeleteAsync(Guid id, int expectedVersion, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            EnsureVersion(id, expectedVersion);
            _greetings.Remove(id);
        }

        return Task.CompletedTask;
    }

    private void EnsureVersion(Guid id, int expectedVersion)
    {
        // A greeting deleted since it was loaded is also a conflict.
        if (_greetings.GetValueOrDefault(id)?.Version != expectedVersion)
        {
            throw new GreetingVersionConflictException(expectedVersion);
        }
    }

    private void EnsureUnique(Greeting greeting)
    {
        var isDuplicate = _greetings.Values.Any(other =>
            other.Id != greeting.Id &&
            other.OwnerId == greeting.OwnerId &&
            other.Message == greeting.Message &&
            other.Language == greeting.Language);

        if (isDuplicate)
        {
            throw new DuplicateGreetingException();
        }
    }
}
