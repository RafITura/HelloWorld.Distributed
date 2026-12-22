namespace HelloWorld.Messaging;

public sealed record ConsumerOptions
{
    public required string BootstrapServers { get; init; }

    public required string Topic { get; init; }

    public required string GroupId { get; init; }

    public string DeadLetterTopic => $"{Topic}.{GroupId}.dlt";

    /// <summary>How often an event may fail for an unknown reason before it is dead-lettered.</summary>
    public int MaxAttempts { get; init; } = 5;

    public TimeSpan FirstRetryDelay { get; init; } = TimeSpan.FromSeconds(1);

    public TimeSpan MaxRetryDelay { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>Must stay well below Kafka's five-minute poll limit, or the consumer is removed from its group.</summary>
    public TimeSpan HandlerTimeout { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Recognizes failures that will pass, such as an unavailable database. These are retried without limit.</summary>
    public Func<Exception, bool> IsTransient { get; init; } = _ => false;
}
