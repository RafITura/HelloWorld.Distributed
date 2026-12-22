using HelloWorld.CommandService.Domain;

namespace HelloWorld.CommandService.Application;

public interface IUnitOfWork
{
    /// <summary>Saves every pending change in one database transaction, or none of them.</summary>
    /// <exception cref="GreetingVersionConflictException">Another request changed the greeting after it was loaded.</exception>
    /// <exception cref="DuplicateGreetingException">The owner already has this message in this language.</exception>
    /// <exception cref="DuplicateIdempotencyKeyException">Another request saved the same key first.</exception>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
