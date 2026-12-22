using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace HelloWorld.ServiceDefaults;

/// <summary>
/// Answers 503 during a database outage, which tells clients to come back later. A 500 would mean that
/// the service itself is broken.
/// </summary>
public sealed partial class DatabaseOutageHandler(IProblemDetailsService problemDetails, ILogger<DatabaseOutageHandler> logger) : IExceptionHandler
{
    private const string RetryAfterSeconds = "5";

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (!DatabaseFailures.IsOutage(exception))
        {
            return false;
        }

        LogOutage(httpContext.Request.Method, exception.GetBaseException().Message);

        httpContext.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        httpContext.Response.Headers.RetryAfter = RetryAfterSeconds;

        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status503ServiceUnavailable,

            // If the connection broke during a commit, nobody can tell whether it succeeded.
            Detail = HttpMethods.IsGet(httpContext.Request.Method)
                ? "The database is temporarily unavailable."
                : "The database is temporarily unavailable. The change may or may not have been saved. Repeat the request with the same Idempotency-Key or If-Match header.",
        };
        problem.Extensions["code"] = "database_unavailable";

        return await problemDetails.TryWriteAsync(new ProblemDetailsContext { HttpContext = httpContext, ProblemDetails = problem });
    }

    [LoggerMessage(LogLevel.Warning, "The database was unavailable for a {Method} request: {Reason}")]
    private partial void LogOutage(string method, string reason);
}
