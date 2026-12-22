using System.Text;
using Confluent.Kafka;

namespace HelloWorld.Messaging;

/// <param name="Key">Messages with the same key stay in order.</param>
/// <param name="TraceParent">The W3C trace context of the request that caused the message.</param>
public sealed record OutgoingMessage(string Key, string Value, string? TraceParent);

public interface IEventPublisher
{
    /// <summary>Completes when Kafka has stored the message.</summary>
    /// <exception cref="KafkaException">Kafka did not confirm the message. It may still have been stored.</exception>
    Task PublishAsync(string topic, OutgoingMessage message);
}

internal sealed class EventPublisher(IProducer<byte[]?, byte[]?> producer) : IEventPublisher
{
    public Task PublishAsync(string topic, OutgoingMessage message)
    {
        var headers = new Headers();

        if (message.TraceParent is not null)
        {
            headers.Add("traceparent", Encoding.UTF8.GetBytes(message.TraceParent));
        }

        return producer.ProduceAsync(topic, new Message<byte[]?, byte[]?>
        {
            Key = Encoding.UTF8.GetBytes(message.Key),
            Value = Encoding.UTF8.GetBytes(message.Value),
            Headers = headers,
        });
    }
}
