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
                else
                {
                    // Only the limit for all users gives no delay. This caller did nothing wrong, so 429 would mislead.
                    context.HttpContext.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                    context.HttpContext.Response.Headers.RetryAfter = "1";
                }

                return ValueTask.CompletedTask;
            };

            // Health checks are exempt: restarting a gateway because it is busy would make things worse.
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                context.Request.Path.StartsWithSegments("/health")
                    ? RateLimitPartition.GetNoLimiter("health")
                    : RateLimitPartition.GetConcurrencyLimiter(IsRead(context) ? "reads" : "writes", _ => new ConcurrencyLimiterOptions
                    {
                        PermitLimit = limits.SimultaneousRequests,
                    }));

            options.AddPolicy(PolicyName, context =>
            {
                var isRead = IsRead(context);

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

    private static bool IsRead(HttpContext context) =>
        HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method);
}
