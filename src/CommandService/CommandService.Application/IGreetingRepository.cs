using HelloWorld.CommandService.Domain;

namespace HelloWorld.CommandService.Application;

/// <summary>Changes to loaded, added or removed greetings are saved by <see cref="IUnitOfWork"/>.</summary>
public interface IGreetingRepository
{
    Task<Greeting?> FindAsync(Guid id, CancellationToken cancellationToken);

    void Add(Greeting greeting);

    void Remove(Greeting greeting);
}
