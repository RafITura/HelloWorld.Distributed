using HelloWorld.CommandService.Domain;

namespace HelloWorld.CommandService.Application;

/// <summary>The write use cases. Phase 5 splits these into one command handler each.</summary>
public sealed class GreetingService(IGreetingRepository repository, TimeProvider timeProvider)
{
    public async Task<Greeting> CreateAsync(string actorId, string? message, string? language, CancellationToken cancellationToken)
    {
        var greeting = Greeting.Create(
            actorId,
            GreetingMessage.Create(message),
            LanguageTag.Create(language),
            timeProvider.GetUtcNow());

        await repository.AddAsync(greeting, cancellationToken);

        return greeting;
    }

    public async Task<Greeting> UpdateAsync(Guid id, string actorId, int expectedVersion, string? message, string? language, CancellationToken cancellationToken)
    {
        var newMessage = GreetingMessage.Create(message);
        var newLanguage = LanguageTag.Create(language);
        var greeting = await LoadAsync(id, cancellationToken);

        greeting.Edit(actorId, expectedVersion, newMessage, newLanguage, timeProvider.GetUtcNow());
        await repository.UpdateAsync(greeting, expectedVersion, cancellationToken);

        return greeting;
    }

    public async Task DeleteAsync(Guid id, string actorId, int expectedVersion, CancellationToken cancellationToken)
    {
        var greeting = await LoadAsync(id, cancellationToken);

        greeting.EnsureCanBeChanged(actorId, expectedVersion);
        await repository.DeleteAsync(id, expectedVersion, cancellationToken);
    }

    private async Task<Greeting> LoadAsync(Guid id, CancellationToken cancellationToken) =>
        await repository.FindAsync(id, cancellationToken) ?? throw new GreetingNotFoundException(id);
}
