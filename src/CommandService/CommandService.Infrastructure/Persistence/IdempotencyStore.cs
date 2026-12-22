using HelloWorld.CommandService.Application;
using Microsoft.EntityFrameworkCore;

namespace HelloWorld.CommandService.Infrastructure.Persistence;

internal sealed class IdempotencyStore(CommandDbContext context) : IIdempotencyStore
{
    // No tracking: after a lost race this must return the winner's row, not our own unsaved one.
    public Task<IdempotencyRecord?> FindAsync(string ownerId, string key, CancellationToken cancellationToken) =>
        context.IdempotencyRecords
            .AsNoTracking()
            .SingleOrDefaultAsync(record => record.OwnerId == ownerId && record.Key == key, cancellationToken);

    public void Add(IdempotencyRecord record) => context.IdempotencyRecords.Add(record);
}
