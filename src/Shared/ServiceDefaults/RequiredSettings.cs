using Microsoft.Extensions.Configuration;

namespace HelloWorld.ServiceDefaults;

public static class RequiredSettings
{
    /// <summary>Stops the service at startup when a setting is missing, instead of on first use.</summary>
    public static string GetRequired(this IConfiguration configuration, string key) =>
        configuration[key] is { Length: > 0 } value
            ? value
            : throw new InvalidOperationException($"The setting '{key}' is missing.");
}
