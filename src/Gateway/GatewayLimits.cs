namespace HelloWorld.Gateway;

/// <summary>Read from the "Limits" configuration section.</summary>
public sealed record GatewayLimits
{
    /// <summary>How long a service may take to start answering.</summary>
    public TimeSpan ServiceTimeout { get; init; } = TimeSpan.FromSeconds(10);

    public TimeSpan CircuitBreakDuration { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Requests in progress for all users together, counted separately for reads and writes. More than the
    /// services can handle would only wait, use memory and finally time out.
    /// </summary>
    public int SimultaneousRequests { get; init; } = 100;

    /// <summary>Requests that one user can send at once. The allowance then refills steadily.</summary>
    public int ReadBurst { get; init; } = 100;

    public int ReadsPerSecond { get; init; } = 20;

    public int WriteBurst { get; init; } = 20;

    public int WritesPerSecond { get; init; } = 5;
}
