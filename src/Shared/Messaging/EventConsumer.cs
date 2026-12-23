using System.Diagnostics;
using System.Globalization;
using System.Text;
using Confluent.Kafka;
using HelloWorld.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HelloWorld.Messaging;

/// <summary>
/// Delivers events to a handler one at a time. An offset is stored only after its event was handled or
/// dead-lettered, so a crash repeats work but never skips it. See ADR-0007 for the failure rules.
/// </summary>
internal sealed partial class EventConsumer<THandler>(
    ConsumerOptions options,
    IProducer<byte[]?, byte[]?> producer,
    IServiceScopeFactory scopes,
    TimeProvider timeProvider,
    ILogger<EventConsumer<THandler>> logger) : BackgroundService
    where THandler : class, IMessageHandler
{
    private static readonly TimeSpan _pollInterval = TimeSpan.FromMilliseconds(100);

    // Only the consuming loop touches this. Kafka's callbacks also run inside its Consume call.
    private readonly Dictionary<TopicPartition, PartitionRetry> _retries = [];

    // Consume blocks its thread, so it must not run on the thread that starts the host.
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.Run(() => RunAsync(stoppingToken), CancellationToken.None);

    private async Task RunAsync(CancellationToken stoppingToken)
    {
        using var consumer = BuildConsumer();
        consumer.Subscribe(options.Topic);

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                ResumeDuePartitions(consumer);

                if (Poll(consumer) is { } result)
                {
                    await ProcessAsync(consumer, result, stoppingToken);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The interrupted event was not stored, so it will be delivered again.
        }
        finally
        {
            // Commits stored offsets and leaves the group, so others take over immediately.
            consumer.Close();
        }
    }

    private IConsumer<byte[]?, byte[]?> BuildConsumer()
    {
        var config = new ConsumerConfig
        {
            BootstrapServers = options.BootstrapServers,
            GroupId = options.GroupId,
            AutoOffsetReset = AutoOffsetReset.Earliest,

            // How long a crashed consumer keeps its partitions. The default of 45 seconds is a long time
            // to serve stale data. Heartbeats have their own thread, so slow handlers are not affected.
            SessionTimeoutMs = 10_000,

            // Kafka commits in the background, but only the offsets this class has stored.
            EnableAutoCommit = true,
            EnableAutoOffsetStore = false,

            // Only partitions that move are interrupted when an instance joins or leaves.
            PartitionAssignmentStrategy = PartitionAssignmentStrategy.CooperativeSticky,
        };

        return new ConsumerBuilder<byte[]?, byte[]?>(config)
            .SetErrorHandler((_, error) => LogKafkaError(error.Reason))
            .SetPartitionsRevokedHandler((_, partitions) => Forget(partitions))
            .SetPartitionsLostHandler((_, partitions) => Forget(partitions))
            .Build();
    }

    private ConsumeResult<byte[]?, byte[]?>? Poll(IConsumer<byte[]?, byte[]?> consumer)
    {
        try
        {
            return consumer.Consume(_pollInterval);
        }
        catch (ConsumeException exception) when (!exception.Error.IsFatal)
        {
            LogKafkaError(exception.Error.Reason);
            return null;
        }
    }

    private async Task ProcessAsync(IConsumer<byte[]?, byte[]?> consumer, ConsumeResult<byte[]?, byte[]?> result, CancellationToken stoppingToken)
    {
        using var activity = MessagingTelemetry.StartProcessing(result, options.GroupId);

        try
        {
            var integrationEvent = EventSerializer.Deserialize(result.Message.Value);
            activity?.SetTag("event.type", integrationEvent.EventType).SetTag("greeting.id", integrationEvent.AggregateId);

            await HandleAsync(integrationEvent, stoppingToken);
            Complete(consumer, result);
            MessagingTelemetry.RecordDelay(timeProvider.GetUtcNow() - integrationEvent.OccurredAtUtc, options.GroupId, integrationEvent.EventType);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            activity?.SetStatus(ActivityStatusCode.Error, exception.GetType().Name);
            await HandleFailureAsync(consumer, result, exception);
        }
    }

    private async Task HandleFailureAsync(IConsumer<byte[]?, byte[]?> consumer, ConsumeResult<byte[]?, byte[]?> result, Exception failure)
    {
        switch (failure)
        {
            case InvalidEventException:
                await DeadLetterAsync(consumer, result, failure);
                break;

            case UnsupportedEventException:
                // This consumer is outdated. Waiting keeps every event until a newer version is deployed.
                LogUnsupported(failure, result.TopicPartitionOffset);
                RetryLater(consumer, result);
                break;

            case var _ when failure is TimeoutException || options.IsTransient(failure):
                LogTransientFailure(failure, result.TopicPartitionOffset);
                RetryLater(consumer, result);
                break;

            default:
                var failures = ++GetRetry(result.TopicPartition).UnknownFailures;
                LogUnknownFailure(failure, result.TopicPartitionOffset, failures, options.MaxAttempts);

                if (failures >= options.MaxAttempts)
                {
                    await DeadLetterAsync(consumer, result, failure);
                }
                else
                {
                    RetryLater(consumer, result);
                }

                break;
        }
    }

    private async Task HandleAsync(IntegrationEvent integrationEvent, CancellationToken stoppingToken)
    {
        using var timeout = new CancellationTokenSource(options.HandlerTimeout, timeProvider);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, stoppingToken);
        await using var scope = scopes.CreateAsyncScope();
        using var logScope = logger.BeginScope(new Dictionary<string, object>
        {
            ["EventId"] = integrationEvent.EventId,
            ["CorrelationId"] = integrationEvent.CorrelationId,
        });

        try
        {
            await scope.ServiceProvider.GetRequiredService<THandler>().HandleAsync(integrationEvent, linked.Token);
        }
        catch (OperationCanceledException exception) when (timeout.IsCancellationRequested && !stoppingToken.IsCancellationRequested)
        {
            throw new TimeoutException($"The handler exceeded {options.HandlerTimeout}.", exception);
        }
    }

    private void Complete(IConsumer<byte[]?, byte[]?> consumer, ConsumeResult<byte[]?, byte[]?> result)
    {
        consumer.StoreOffset(result);
        _retries.Remove(result.TopicPartition);
    }

    private async Task DeadLetterAsync(IConsumer<byte[]?, byte[]?> consumer, ConsumeResult<byte[]?, byte[]?> result, Exception reason)
    {
        try
        {
            // The key and value stay byte-for-byte identical, so the event can be replayed after a fix.
            await producer.ProduceAsync(options.DeadLetterTopic, new Message<byte[]?, byte[]?>
            {
                Key = result.Message.Key,
                Value = result.Message.Value,
                Headers = DeadLetterHeaders(result, reason),
            });
        }
        catch (KafkaException exception)
        {
            // Moving on now would lose the event.
            LogDeadLetterFailed(exception, result.TopicPartitionOffset);
            RetryLater(consumer, result);
            return;
        }

        LogDeadLettered(reason, result.TopicPartitionOffset, options.DeadLetterTopic);
        Complete(consumer, result);
    }

    private Headers DeadLetterHeaders(ConsumeResult<byte[]?, byte[]?> result, Exception reason)
    {
        var headers = new Headers();

        foreach (var header in result.Message.Headers ?? [])
        {
            headers.Add(header);
        }

        // Only the type: exception messages can contain user data. The log has the details.
        Add("dlt-reason", reason.GetType().Name);
        Add("dlt-topic", result.Topic);
        Add("dlt-partition", result.Partition.Value.ToString(CultureInfo.InvariantCulture));
        Add("dlt-offset", result.Offset.Value.ToString(CultureInfo.InvariantCulture));
        Add("dlt-failed-at", timeProvider.GetUtcNow().ToString("O", CultureInfo.InvariantCulture));

        return headers;

        void Add(string name, string value) => headers.Add(name, Encoding.UTF8.GetBytes(value));
    }

    /// <summary>
    /// Pauses one partition and rewinds it to the failed event. Polling continues, so other partitions
    /// make progress and Kafka still sees this consumer as alive.
    /// </summary>
    private void RetryLater(IConsumer<byte[]?, byte[]?> consumer, ConsumeResult<byte[]?, byte[]?> result)
    {
        var retry = GetRetry(result.TopicPartition);
        var delay = options.FirstRetryDelay * Math.Pow(2, Math.Min(retry.Attempts++, 20));
        retry.DueAt = timeProvider.GetUtcNow() + (delay < options.MaxRetryDelay ? delay : options.MaxRetryDelay);

        consumer.Pause([result.TopicPartition]);
        consumer.Seek(result.TopicPartitionOffset);
    }

    private void ResumeDuePartitions(IConsumer<byte[]?, byte[]?> consumer)
    {
        foreach (var (partition, retry) in _retries)
        {
            if (retry.DueAt <= timeProvider.GetUtcNow())
            {
                retry.DueAt = null;
                consumer.Resume([partition]);
            }
        }
    }

    private PartitionRetry GetRetry(TopicPartition partition)
    {
        if (!_retries.TryGetValue(partition, out var retry))
        {
            _retries[partition] = retry = new PartitionRetry();
        }

        return retry;
    }

    // Another consumer owns these now and starts from the last committed offset.
    private void Forget(List<TopicPartitionOffset> partitions)
    {
        foreach (var partition in partitions)
        {
            _retries.Remove(partition.TopicPartition);
        }
    }

    [LoggerMessage(LogLevel.Warning, "Kafka consumer problem: {Reason}")]
    private partial void LogKafkaError(string reason);

    [LoggerMessage(LogLevel.Critical, "Consumer is outdated and waits at {Position}. Deploy a version that supports this event")]
    private partial void LogUnsupported(Exception exception, TopicPartitionOffset position);

    [LoggerMessage(LogLevel.Warning, "Temporary failure at {Position}. The partition waits and retries")]
    private partial void LogTransientFailure(Exception exception, TopicPartitionOffset position);

    [LoggerMessage(LogLevel.Error, "Failure {Attempt} of {MaxAttempts} at {Position}")]
    private partial void LogUnknownFailure(Exception exception, TopicPartitionOffset position, int attempt, int maxAttempts);

    [LoggerMessage(LogLevel.Error, "Moved the event at {Position} to {DeadLetterTopic}")]
    private partial void LogDeadLettered(Exception exception, TopicPartitionOffset position, string deadLetterTopic);

    [LoggerMessage(LogLevel.Error, "Could not dead-letter the event at {Position}. The partition waits and retries")]
    private partial void LogDeadLetterFailed(Exception exception, TopicPartitionOffset position);

    private sealed class PartitionRetry
    {
        public int Attempts { get; set; }

        public int UnknownFailures { get; set; }

        public DateTimeOffset? DueAt { get; set; }
    }
}
