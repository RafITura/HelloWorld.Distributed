using System.Diagnostics;
using System.Text;
using Confluent.Kafka;
using HelloWorld.Contracts;

namespace HelloWorld.Messaging;

public interface IEventPublisher
{
    /// <summary>Completes when Kafka has stored the event.</summary>
    /// <exception cref="KafkaException">Kafka did not confirm the event. It may still have been stored.</exception>
    Task PublishAsync(string topic, IntegrationEvent integrationEvent);
}

internal sealed class EventPublisher(IProducer<byte[]?, byte[]?> producer) : IEventPublisher
{
    public Task PublishAsync(string topic, IntegrationEvent integrationEvent)
    {
        var message = new Message<byte[]?, byte[]?>
        {
            // One key per greeting puts all its events in one partition, which keeps them in order.
            Key = Encoding.UTF8.GetBytes(integrationEvent.AggregateId.ToString()),
            Value = EventSerializer.Serialize(integrationEvent),
            Headers = [],
        };

        if (Activity.Current?.Id is { } traceParent)
        {
            message.Headers.Add("traceparent", Encoding.UTF8.GetBytes(traceParent));
        }

        return producer.ProduceAsync(topic, message);
    }
}
