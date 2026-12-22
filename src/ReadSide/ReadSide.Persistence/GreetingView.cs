namespace HelloWorld.ReadSide.Persistence;

/// <summary>A greeting as readers see it. Only the projector writes it.</summary>
public sealed class GreetingView
{
    public Guid Id { get; init; }

    public required string Message { get; init; }

    public required string Language { get; init; }

    /// <summary>The revision this row was built from. Events with the same or a lower one are ignored.</summary>
    public int Version { get; init; }

    public DateTimeOffset CreatedAtUtc { get; init; }

    public DateTimeOffset UpdatedAtUtc { get; init; }

    /// <summary>
    /// Set on a tombstone: the content is gone, but the version stays so that a late event cannot bring
    /// the greeting back. Queries never see tombstones.
    /// </summary>
    public DateTimeOffset? DeletedAtUtc { get; init; }
}
