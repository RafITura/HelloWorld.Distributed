namespace HelloWorld.CommandService.Infrastructure.Persistence;

internal static class ColumnLengths
{
    /// <summary>The longest subject identifier that OpenID Connect allows.</summary>
    public const int OwnerId = 255;

    /// <summary>The longest supported tag, such as <c>gsw-Latn-419</c>.</summary>
    public const int Language = 12;

    public const int IdempotencyKey = 100;
}
