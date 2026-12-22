using System.Globalization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Net.Http.Headers;

namespace HelloWorld.CommandService.Api;

/// <summary>Converts between a greeting's version and the ETag and If-Match headers.</summary>
internal static class EntityVersion
{
    public static void WriteETag(HttpResponse response, int version) =>
        response.Headers.ETag = $"\"{version.ToString(CultureInfo.InvariantCulture)}\"";

    /// <summary>Returns a problem when the header is missing or is not exactly one version.</summary>
    public static ProblemHttpResult? ReadIfMatch(string? header, out int version)
    {
        version = 0;

        if (string.IsNullOrWhiteSpace(header))
        {
            return TypedResults.Problem(
                "Send the version you last read in the If-Match header.",
                statusCode: StatusCodes.Status428PreconditionRequired);
        }

        // "*" is valid HTTP but means "any version", which would allow lost updates.
        var isVersion = EntityTagHeaderValue.TryParse(header, out var tag)
            && !tag.IsWeak
            && int.TryParse(tag.Tag.AsSpan().Trim('"'), NumberStyles.None, CultureInfo.InvariantCulture, out version);

        return isVersion
            ? null
            : TypedResults.Problem(
                "If-Match must contain exactly one version, such as \"3\".",
                statusCode: StatusCodes.Status400BadRequest);
    }
}
