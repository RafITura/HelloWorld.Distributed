using HelloWorld.CommandService.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HelloWorld.CommandService.Infrastructure;

/// <summary>Deletes idempotency records after a day. Several instances can safely run this at once.</summary>
public sealed partial class IdempotencyCleanup(IServiceScopeFactory scopes, TimeProvider timeProvider, ILogger<IdempotencyCleanup> logger)
    : BackgroundService
{
    private static readonly TimeSpan _retention = TimeSpan.FromHours(24);
    private static readonly TimeSpan _interval = TimeSpan.FromHours(1);

    public async Task<int> DeleteExpiredAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<CommandDbContext>();
        var cutoff = timeProvider.GetUtcNow() - _retention;

        return await context.IdempotencyRecords
            .Where(record => record.CreatedAtUtc < cutoff)
            .ExecuteDeleteAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_interval, timeProvider);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                LogDeleted(await DeleteExpiredAsync(stoppingToken));
            }
            catch (Exception failure) when (failure is not OperationCanceledException)
            {
                // An unhandled exception here would stop the whole service. The next run retries.
                LogFailed(failure);
            }
        }
    }

    [LoggerMessage(LogLevel.Information, "Deleted {Count} expired idempotency records")]
    private partial void LogDeleted(int count);

    [LoggerMessage(LogLevel.Warning, "Could not delete expired idempotency records")]
    private partial void LogFailed(Exception exception);
}
