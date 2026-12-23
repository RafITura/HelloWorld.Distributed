using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Text;
using Confluent.Kafka;

namespace HelloWorld.Messaging;

/// <summary>
/// Carries one trace through Kafka and measures delays. Names follow the OpenTelemetry conventions for
/// messaging.
/// </summary>
internal static class MessagingTelemetry
{
    public const string TraceParentHeader = "traceparent";

    private const string Name = "HelloWorld.Messaging";

    private static readonly ActivitySource _source = new(Name);
    private static readonly Meter _meter = new(Name);

    // From milliseconds to an hour, because after an outage events can be very late.
    private static readonly Histogram<double> _delay = _meter.CreateHistogram(
        "greetings.consumer.delay",
        "s",
        "Time from a change until a consumer has handled its event.",
        advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = [0.05, 0.1, 0.25, 0.5, 1, 2, 5, 10, 30, 60, 120, 300, 900, 3600] });

    public static Activity? StartPublishing(string topic, string? traceParent)
    {
        // The outbox publisher runs outside the original request, so the stored context is the parent.
        var activity = _source.StartActivity($"publish {topic}", ActivityKind.Producer, traceParent);

        return AddDestination(activity, topic, "publish");
    }

    public static Activity? StartProcessing(ConsumeResult<byte[]?, byte[]?> result, string groupId)
    {
        var traceParent = result.Message.Headers is { } headers && headers.TryGetLastBytes(TraceParentHeader, out var value)
            ? Encoding.UTF8.GetString(value)
            : null;
        var activity = _source.StartActivity($"process {result.Topic}", ActivityKind.Consumer, traceParent);

        return AddDestination(activity, result.Topic, "process")?
            .SetTag("messaging.consumer.group.name", groupId)
            .SetTag("messaging.destination.partition.id", result.Partition.Value)
            .SetTag("messaging.kafka.offset", result.Offset.Value);
    }

    // Labels stay few and predictable. One per greeting or user would overload Prometheus.
    public static void RecordDelay(TimeSpan delay, string groupId, string eventType) =>
        _delay.Record(delay.TotalSeconds, new("messaging.consumer.group.name", groupId), new("event.type", eventType));

    private static Activity? AddDestination(Activity? activity, string topic, string operation) => activity?
        .SetTag("messaging.system", "kafka")
        .SetTag("messaging.destination.name", topic)
        .SetTag("messaging.operation.name", operation);
}
