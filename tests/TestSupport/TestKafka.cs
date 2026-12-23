using System.Text;
using Confluent.Kafka;
using Confluent.Kafka.Admin;
using HelloWorld.Contracts;
using Testcontainers.Kafka;

namespace HelloWorld.TestSupport;

/// <summary>A Kafka broker in a container.</summary>
public sealed class TestKafka : IAsyncDisposable
{
    private readonly KafkaContainer _container = new KafkaBuilder(Repository.Image("apache/kafka"))
        // Kafka normally waits three seconds for more members before a new group starts.
        .WithEnvironment("KAFKA_GROUP_INITIAL_REBALANCE_DELAY_MS", "0")
        // As in deploy/compose.yaml, so a missing topic is an error here too.
        .WithEnvironment("KAFKA_AUTO_CREATE_TOPICS_ENABLE", "false")
        .Build();

    private TestKafka()
    {
    }

    public string BootstrapServers => _container.GetBootstrapAddress();

    public static async Task<TestKafka> StartAsync()
    {
        var kafka = new TestKafka();
        await kafka._container.StartAsync();

        return kafka;
    }

    public async Task CreateTopicsAsync(int partitions, params string[] names)
    {
        using var admin = new AdminClientBuilder(new AdminClientConfig { BootstrapServers = BootstrapServers }).Build();
        await admin.CreateTopicsAsync(names.Select(name => new TopicSpecification { Name = name, NumPartitions = partitions, ReplicationFactor = 1 }));
    }

    /// <summary>Sends events as the outbox publisher does: in order, with the greeting as the key.</summary>
    public async Task SendAsync(string topic, params IntegrationEvent[] events)
    {
        using var producer = new ProducerBuilder<string, byte[]>(new ProducerConfig { BootstrapServers = BootstrapServers }).Build();

        foreach (var integrationEvent in events)
        {
            await producer.ProduceAsync(topic, new Message<string, byte[]>
            {
                Key = integrationEvent.AggregateId.ToString(),
                Value = Encoding.UTF8.GetBytes(EventSerializer.Serialize(integrationEvent)),
            });
        }
    }

    /// <summary>Reads everything currently in a topic, in order within each partition.</summary>
    public IReadOnlyList<ConsumeResult<byte[]?, byte[]?>> ReadAll(string topic)
    {
        var timeout = TimeSpan.FromSeconds(10);
        using var admin = new AdminClientBuilder(new AdminClientConfig { BootstrapServers = BootstrapServers }).Build();
        using var consumer = new ConsumerBuilder<byte[]?, byte[]?>(new ConsumerConfig
        {
            BootstrapServers = BootstrapServers,
            GroupId = $"reader-{Guid.NewGuid()}",
            EnableAutoCommit = false,
        }).Build();

        var metadata = admin.GetMetadata(topic, timeout).Topics.Single();

        // A busy broker can answer that it does not know the topic. That is not the same as an empty topic.
        for (var attempt = 0; metadata.Error.IsError || metadata.Partitions.Count == 0; attempt++)
        {
            if (attempt == 50)
            {
                throw new InvalidOperationException($"Kafka does not describe {topic}: {metadata.Error}.");
            }

            Thread.Sleep(100);
            metadata = admin.GetMetadata(topic, timeout).Topics.Single();
        }

        var partitions = metadata.Partitions
            .Select(partition => new TopicPartition(topic, partition.PartitionId))
            .ToList();
        var expected = partitions.Sum(partition => consumer.QueryWatermarkOffsets(partition, timeout).High.Value);
        consumer.Assign(partitions.Select(partition => new TopicPartitionOffset(partition, Offset.Beginning)));

        var results = new List<ConsumeResult<byte[]?, byte[]?>>();

        while (results.Count < expected)
        {
            results.Add(consumer.Consume(timeout) ?? throw new TimeoutException($"Read {results.Count} of {expected} messages from {topic}."));
        }

        return results;
    }

    /// <summary>The offsets a group has committed, as a total across all partitions.</summary>
    public async Task<long> GetCommittedCountAsync(string groupId)
    {
        using var admin = new AdminClientBuilder(new AdminClientConfig { BootstrapServers = BootstrapServers }).Build();
        var groups = await admin.ListConsumerGroupOffsetsAsync([new ConsumerGroupTopicPartitions(groupId, null)]);

        return groups.Single().Partitions.Sum(partition => Math.Max(0, partition.Offset.Value));
    }

    public ValueTask DisposeAsync() => _container.DisposeAsync();
}
