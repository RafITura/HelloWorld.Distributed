using System.Collections.Concurrent;
using System.Text;
using Confluent.Kafka;
using HelloWorld.Contracts;
using HelloWorld.TestSupport;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Xunit;

[assembly: AssemblyFixture(typeof(HelloWorld.Messaging.IntegrationTests.KafkaFixture))]

namespace HelloWorld.Messaging.IntegrationTests;

public sealed class KafkaFixture : IAsyncLifetime
{
    private TestKafka? _kafka;

    public TestKafka Kafka => _kafka ?? throw new InvalidOperationException("Kafka has not started.");

    public async ValueTask InitializeAsync() => _kafka = await TestKafka.StartAsync();

    public async ValueTask DisposeAsync()
    {
        if (_kafka is not null)
        {
            await _kafka.DisposeAsync();
        }
    }
}

/// <summary>One test's own topic, consumer group and record of what its handlers did.</summary>
internal sealed class ConsumerScenario : IAsyncDisposable
{
    private readonly TestKafka _kafka;
    private readonly ConsumerOptions _options;
    private readonly List<IHost> _hosts = [];
    private readonly IProducer<byte[]?, byte[]?> _producer;

    private ConsumerScenario(TestKafka kafka)
    {
        var id = Guid.NewGuid().ToString("N");
        _kafka = kafka;
        _producer = new ProducerBuilder<byte[]?, byte[]?>(new ProducerConfig { BootstrapServers = kafka.BootstrapServers }).Build();
        _options = new ConsumerOptions
        {
            BootstrapServers = kafka.BootstrapServers,
            Topic = $"test.{id}",
            GroupId = $"group-{id}",
            FirstRetryDelay = TimeSpan.FromMilliseconds(20),
            MaxRetryDelay = TimeSpan.FromMilliseconds(200),
            IsTransient = exception => exception is IOException,
        };
    }

    /// <summary>Runs for every delivery. Throw to make the handler fail.</summary>
    public Func<IntegrationEvent, CancellationToken, Task> OnEvent { get; set; } = (_, _) => Task.CompletedTask;

    /// <summary>Every delivery to a handler, including failed ones.</summary>
    public ConcurrentQueue<IntegrationEvent> Deliveries { get; } = [];

    public ConcurrentQueue<IntegrationEvent> Handled { get; } = [];

    public ConcurrentQueue<LogLevel> LogLevels { get; } = [];

    public static async Task<ConsumerScenario> CreateAsync(TestKafka kafka, int partitions = 1, bool withDeadLetterTopic = true)
    {
        var scenario = new ConsumerScenario(kafka);
        await kafka.CreateTopicsAsync(partitions, scenario._options.Topic);

        if (withDeadLetterTopic)
        {
            await scenario.CreateDeadLetterTopicAsync();
        }

        return scenario;
    }

    public Task CreateDeadLetterTopicAsync() => _kafka.CreateTopicsAsync(1, _options.DeadLetterTopic);

    public async Task<IHost> StartConsumerAsync(TimeSpan? handlerTimeout = null)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders().AddProvider(new LevelRecorder(LogLevels));
        builder.Services.AddSingleton(this);
        builder.Services.AddEventConsumer<Handler>(_options with { HandlerTimeout = handlerTimeout ?? _options.HandlerTimeout });

        var host = builder.Build();
        _hosts.Add(host);
        await host.StartAsync();

        return host;
    }

    public Task SendAsync(IntegrationEvent integrationEvent, int partition = 0) =>
        SendAsync(Encoding.UTF8.GetBytes(EventSerializer.Serialize(integrationEvent)), partition);

    public Task SendAsync(string value) => SendAsync(Encoding.UTF8.GetBytes(value), partition: 0);

    public IReadOnlyList<ConsumeResult<byte[]?, byte[]?>> ReadDeadLetters() => _kafka.ReadAll(_options.DeadLetterTopic);

    public Task<long> GetCommittedCountAsync() => _kafka.GetCommittedCountAsync(_options.GroupId);

    public static GreetingDeletedIntegrationEvent Event(int version = 1) => new()
    {
        EventId = Guid.NewGuid(),
        AggregateId = Guid.NewGuid(),
        AggregateVersion = version,
        OccurredAtUtc = DateTimeOffset.UnixEpoch,
        CorrelationId = "correlation",
        CausationId = "causation",
        Payload = new DeletedGreeting { OwnerId = "alice" },
    };

    public async ValueTask DisposeAsync()
    {
        foreach (var host in _hosts)
        {
            await host.StopAsync();
            host.Dispose();
        }

        _producer.Dispose();
    }

    private async Task SendAsync(byte[] value, int partition) =>
        await _producer.ProduceAsync(new TopicPartition(_options.Topic, partition), new Message<byte[]?, byte[]?> { Key = "key"u8.ToArray(), Value = value });

    private sealed class Handler(ConsumerScenario scenario) : IMessageHandler
    {
        public async Task HandleAsync(IntegrationEvent integrationEvent, CancellationToken cancellationToken)
        {
            scenario.Deliveries.Enqueue(integrationEvent);
            await scenario.OnEvent(integrationEvent, cancellationToken);
            scenario.Handled.Enqueue(integrationEvent);
        }
    }

    private sealed class LevelRecorder(ConcurrentQueue<LogLevel> levels) : ILoggerProvider, ILogger
    {
        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            levels.Enqueue(logLevel);

        public void Dispose()
        {
        }
    }
}
