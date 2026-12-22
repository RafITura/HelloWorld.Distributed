using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace HelloWorld.Gateway;

internal static class RateLimiting
{
    /// <summary>Named by the routes in appsettings.json.</summary>
    private const string PolicyName = "per-user";

    /// <summary>
    /// Counts are kept in memory, so each gateway instance allows the full amount. Exact limits across
    /// instances would need a shared store on every request.
    /// </summary>
    public static IServiceCollection AddUserRateLimits(this IServiceCollection services, GatewayLimits limits) =>
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = (context, _) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var delay))
                {
                    var seconds = Math.Max(1, (int)Math.Ceiling(delay.TotalSeconds));
                    context.HttpContext.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
                }

                return ValueTask.CompletedTask;
            };

            options.AddPolicy(PolicyName, context =>
            {
                var isRead = HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method);

                // Without a valid token there is no user, so the network address has to do.
                var user = context.User.FindFirst("sub")?.Value;
                var caller = user is null ? $"address:{context.Connection.RemoteIpAddress}" : $"user:{user}";

                return RateLimitPartition.GetTokenBucketLimiter((caller, isRead), _ => new TokenBucketRateLimiterOptions
                {
                    TokenLimit = isRead ? limits.ReadBurst : limits.WriteBurst,
                    TokensPerPeriod = isRead ? limits.ReadsPerSecond : limits.WritesPerSecond,
                    ReplenishmentPeriod = TimeSpan.FromSeconds(1),
                });
            });
        });
}
