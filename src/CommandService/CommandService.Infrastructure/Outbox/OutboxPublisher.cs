using System.Collections.Concurrent;
using Confluent.Kafka;
using HelloWorld.Contracts;
using HelloWorld.Messaging;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HelloWorld.CommandService.Infrastructure.Outbox;

internal sealed record OutboxOptions(string ConnectionString)
{
    public int BatchSize { get; init; } = 100;

    public TimeSpan PollInterval { get; init; } = TimeSpan.FromMilliseconds(250);

    public TimeSpan StandbyInterval { get; init; } = TimeSpan.FromSeconds(2);

    public TimeSpan MaxBackoff { get; init; } = TimeSpan.FromSeconds(30);
}

/// <summary>
/// Moves saved events to Kafka. Every instance runs this, but a database lock lets only one publish at a
/// time, which keeps events in order. A crash between sending and marking sends an event twice: the
/// outbox prevents loss, and consumers must tolerate duplicates.
/// </summary>
internal sealed partial class OutboxPublisher(OutboxOptions options, IEventPublisher publisher, TimeProvider timeProvider, ILogger<OutboxPublisher> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await PublishWhileLeaderAsync(stoppingToken);
                await Task.Delay(options.StandbyInterval, timeProvider, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception) when (exception is not KafkaException { Error.IsFatal: true })
            {
                // Usually a lost database connection, which also gave up the lock. A fatal Kafka error
                // is different: that producer can never recover, so the process must restart.
                LogInterrupted(exception);
                await Task.Delay(options.StandbyInterval, timeProvider, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
    }

    private async Task PublishWhileLeaderAsync(CancellationToken stoppingToken)
    {
        await using var store = await OutboxStore.TryAcquireAsync(options.ConnectionString, stoppingToken);

        if (store is null)
        {
            return;
        }

        LogBecameLeader();
        var backoff = TimeSpan.Zero;

        while (!stoppingToken.IsCancellationRequested)
        {
            var messages = await store.ReadPendingAsync(options.BatchSize, stoppingToken);

            if (await PublishAsync(store, messages))
            {
                backoff = TimeSpan.Zero;

                // A full batch means more are probably waiting.
                if (messages.Count < options.BatchSize)
                {
                    await Task.Delay(options.PollInterval, timeProvider, stoppingToken);
                }
            }
            else
            {
                backoff = backoff == TimeSpan.Zero ? TimeSpan.FromSeconds(1) : backoff * 2;
                backoff = backoff < options.MaxBackoff ? backoff : options.MaxBackoff;
                LogKafkaUnavailable(messages.Count, backoff);
                await Task.Delay(backoff, timeProvider, stoppingToken);
            }
        }
    }

    /// <summary>Returns false when Kafka could not be reached and the batch should be retried later.</summary>
    private async Task<bool> PublishAsync(OutboxStore store, IReadOnlyList<PendingMessage> messages)
    {
        var published = new ConcurrentBag<long>();
        var poisoned = new ConcurrentBag<(PendingMessage Message, Error Error)>();

        // Greetings are sent in parallel, but each greeting's events go one after another. If one fails,
        // the later ones must not overtake it.
        var results = await Task.WhenAll(messages
            .GroupBy(message => message.AggregateId)
            .Select(group => PublishInOrderAsync(group, published, poisoned)));

        if (!published.IsEmpty)
        {
            await store.MarkPublishedAsync([.. published]);
        }

        foreach (var (message, error) in poisoned)
        {
            await store.MarkPoisonedAsync(message.Id, error.Code.ToString());
            LogPoisoned(message.EventId, message.AggregateId, error.Reason);
        }

        return results.All(reachedKafka => reachedKafka);
    }

    private async Task<bool> PublishInOrderAsync(
        IEnumerable<PendingMessage> messages,
        ConcurrentBag<long> published,
        ConcurrentBag<(PendingMessage Message, Error Error)> poisoned)
    {
        foreach (var message in messages)
        {
            try
            {
                await publisher.PublishAsync(
                    GreetingTopics.Events,
                    new OutgoingMessage(message.AggregateId.ToString(), message.Payload, message.TraceParent));
                published.Add(message.Id);
            }
            catch (KafkaException exception) when (IsPermanent(exception.Error.Code))
            {
                poisoned.Add((message, exception.Error));
                return true;
            }
            catch (KafkaException exception) when (!exception.Error.IsFatal)
            {
                return false;
            }
        }

        return true;
    }

    // Only errors about the message itself. Anything else may pass, and must never count against it.
    private static bool IsPermanent(ErrorCode code) => code is
        ErrorCode.MsgSizeTooLarge or
        ErrorCode.RecordListTooLarge or
        ErrorCode.InvalidMsg or
        ErrorCode.InvalidRecord or
        ErrorCode.PolicyViolation;

    [LoggerMessage(LogLevel.Information, "This instance now publishes the outbox")]
    private partial void LogBecameLeader();

    [LoggerMessage(LogLevel.Warning, "Kafka is unavailable. At least {Count} events wait in the outbox. Next attempt in {Delay}")]
    private partial void LogKafkaUnavailable(int count, TimeSpan delay);

    [LoggerMessage(LogLevel.Warning, "Outbox publishing was interrupted and will restart")]
    private partial void LogInterrupted(Exception exception);

    [LoggerMessage(LogLevel.Critical, "Kafka will never accept event {EventId}: {Reason}. Later events of greeting {GreetingId} wait for a manual fix")]
    private partial void LogPoisoned(Guid eventId, Guid greetingId, string reason);
}
