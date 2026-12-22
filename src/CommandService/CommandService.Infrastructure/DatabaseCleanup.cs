using HelloWorld.CommandService.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HelloWorld.CommandService.Infrastructure;

/// <summary>
/// Deletes old idempotency records and published events. Unpublished events are never deleted, however
/// old. Several instances can safely run this at once.
/// </summary>
public sealed partial class DatabaseCleanup(IServiceScopeFactory scopes, TimeProvider timeProvider, ILogger<DatabaseCleanup> logger)
    : BackgroundService
{
    // Small batches keep transactions and locks short.
    private const int BatchSize = 1000;

    private static readonly TimeSpan _idempotencyRetention = TimeSpan.FromHours(24);
    private static readonly TimeSpan _outboxRetention = TimeSpan.FromDays(7);
    private static readonly TimeSpan _interval = TimeSpan.FromHours(1);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<CommandDbContext>();
        var now = timeProvider.GetUtcNow();
        var idempotencyCutoff = now - _idempotencyRetention;
        var outboxCutoff = now - _outboxRetention;

        var records = await DeleteAsync(context.IdempotencyRecords.Where(record => record.CreatedAtUtc < idempotencyCutoff), cancellationToken);
        var messages = await DeleteAsync(context.OutboxMessages.Where(message => message.PublishedAtUtc < outboxCutoff), cancellationToken);
        LogDeleted(records, messages);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_interval, timeProvider);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await RunAsync(stoppingToken);
            }
            catch (Exception failure) when (failure is not OperationCanceledException)
            {
                // An unhandled exception here would stop the whole service. The next run retries.
                LogFailed(failure);
            }
        }
    }

    private static async Task<int> DeleteAsync<T>(IQueryable<T> expired, CancellationToken cancellationToken)
        where T : class
    {
        var total = 0;
        int deleted;

        do
        {
            deleted = await expired.Take(BatchSize).ExecuteDeleteAsync(cancellationToken);
            total += deleted;
        }
        while (deleted == BatchSize);

        return total;
    }

    [LoggerMessage(LogLevel.Information, "Deleted {Records} idempotency records and {Messages} published events")]
    private partial void LogDeleted(int records, int messages);

    [LoggerMessage(LogLevel.Warning, "Database cleanup failed and will run again later")]
    private partial void LogFailed(Exception exception);
}
