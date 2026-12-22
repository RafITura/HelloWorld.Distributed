using HelloWorld.CommandService.Domain;

namespace HelloWorld.CommandService.Application;

/// <summary>A greeting as returned to callers. The aggregate itself never leaves its handler.</summary>
public sealed record GreetingDetails(Guid Id, string Message, string Language, int Version, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc)
{
    internal static GreetingDetails From(Greeting greeting) => new(
        greeting.Id,
        greeting.Message.Value,
        greeting.Language.Value,
        greeting.Version,
        greeting.CreatedAtUtc,
        greeting.UpdatedAtUtc);
}
