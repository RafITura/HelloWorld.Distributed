namespace HelloWorld.CommandService.Application;

/// <summary>The original result of a create request, kept so a retry gets the same answer.</summary>
public sealed record IdempotencyRecord(string OwnerId, string Key, GreetingDetails Response, DateTimeOffset CreatedAtUtc);

public interface IIdempotencyStore
{
    Task<IdempotencyRecord?> FindAsync(string ownerId, string key, CancellationToken cancellationToken);

    void Add(IdempotencyRecord record);
}
