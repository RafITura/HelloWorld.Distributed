namespace HelloWorld.Contracts;

/// <summary>The complete greeting, so consumers never need to call back for more.</summary>
public sealed record GreetingSnapshot
{
    public required string OwnerId { get; init; }

    public required string Message { get; init; }

    public required string Language { get; init; }

    public required DateTimeOffset CreatedAtUtc { get; init; }

    public required DateTimeOffset UpdatedAtUtc { get; init; }
}

public sealed record DeletedGreeting
{
    public required string OwnerId { get; init; }
}

public sealed record GreetingCreatedIntegrationEvent : IntegrationEvent
{
    public const string Type = "greeting.created";
    public const int Version = 1;

    public override string EventType => Type;

    public override int EventVersion => Version;

    public required GreetingSnapshot Payload { get; init; }
}

public sealed record GreetingUpdatedIntegrationEvent : IntegrationEvent
{
    public const string Type = "greeting.updated";
    public const int Version = 1;

    public override string EventType => Type;

    public override int EventVersion => Version;

    public required GreetingSnapshot Payload { get; init; }
}

public sealed record GreetingDeletedIntegrationEvent : IntegrationEvent
{
    public const string Type = "greeting.deleted";
    public const int Version = 1;

    public override string EventType => Type;

    public override int EventVersion => Version;

    public required DeletedGreeting Payload { get; init; }
}
