using System.Diagnostics.Metrics;
using HelloWorld.CommandService.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HelloWorld.CommandService.Infrastructure.Outbox;

/// <summary>
/// Measures the outbox separately from the publisher, so a stuck publisher cannot hide its own backlog.
/// Every instance reports the same numbers, so dashboards use the maximum and never the sum.
/// </summary>
internal sealed partial class OutboxMonitor : BackgroundService
{
    private static readonly TimeSpan _interval = TimeSpan.FromSeconds(5);

    private readonly IServiceScopeFactory _scopes;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<OutboxMonitor> _logger;

    // Null means unknown. Reporting the last known value would look healthy during a failure.
    private Measurements? _latest;

    public OutboxMonitor(IServiceScopeFactory scopes, IMeterFactory meters, TimeProvider timeProvider, ILogger<OutboxMonitor> logger)
    {
        _scopes = scopes;
        _timeProvider = timeProvider;
        _logger = logger;

        var meter = meters.Create("HelloWorld.Outbox");
        meter.CreateObservableGauge("greetings.outbox.pending", () => Report(latest => latest.Pending), "{event}", "Saved events that are not published yet.");
        meter.CreateObservableGauge("greetings.outbox.poisoned", () => Report(latest => latest.Poisoned), "{event}", "Events that Kafka will never accept.");
        meter.CreateObservableGauge("greetings.outbox.oldest_pending_age", () => Report(latest => latest.OldestAge.TotalSeconds), "s", "How long the oldest unpublished event has waited.");
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_interval, _timeProvider);

        do
        {
            try
            {
                _latest = await MeasureAsync(stoppingToken);
            }
            catch (Exception failure) when (failure is not OperationCanceledException)
            {
                _latest = null;
                LogFailed(failure.GetBaseException().Message);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task<Measurements> MeasureAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var pending = scope.ServiceProvider.GetRequiredService<CommandDbContext>().OutboxMessages.Where(message => message.PublishedAtUtc == null);

        var count = await pending.LongCountAsync(cancellationToken);
        var poisoned = await pending.LongCountAsync(message => message.PoisonedAtUtc != null, cancellationToken);
        var oldest = await pending.MinAsync(message => (DateTimeOffset?)message.CreatedAtUtc, cancellationToken);
        var age = oldest is { } created ? _timeProvider.GetUtcNow() - created : TimeSpan.Zero;

        return new Measurements(count, poisoned, age > TimeSpan.Zero ? age : TimeSpan.Zero);
    }

    private IEnumerable<Measurement<T>> Report<T>(Func<Measurements, T> select)
        where T : struct =>
        _latest is { } latest ? [new Measurement<T>(select(latest))] : [];

    [LoggerMessage(LogLevel.Warning, "The outbox could not be measured: {Reason}")]
    private partial void LogFailed(string reason);

    private sealed record Measurements(long Pending, long Poisoned, TimeSpan OldestAge);
}
