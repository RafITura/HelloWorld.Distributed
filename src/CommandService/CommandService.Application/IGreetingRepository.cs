using HelloWorld.CommandService.Domain;

namespace HelloWorld.CommandService.Application;

/// <summary>Each write must be atomic: its check and its change succeed or fail together.</summary>
public interface IGreetingRepository
{
    Task<Greeting?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <exception cref="DuplicateGreetingException">The owner already has this message in this language.</exception>
    Task AddAsync(Greeting greeting, CancellationToken cancellationToken);

    /// <exception cref="GreetingVersionConflictException">The stored version is not <paramref name="expectedVersion"/>.</exception>
    /// <exception cref="DuplicateGreetingException">The owner already has this message in this language.</exception>
    Task UpdateAsync(Greeting greeting, int expectedVersion, CancellationToken cancellationToken);

    /// <exception cref="GreetingVersionConflictException">The stored version is not <paramref name="expectedVersion"/>.</exception>
    Task DeleteAsync(Guid id, int expectedVersion, CancellationToken cancellationToken);
}
