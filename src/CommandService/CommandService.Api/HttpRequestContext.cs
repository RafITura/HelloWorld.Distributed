using System.Text.RegularExpressions;
using HelloWorld.CommandService.Application;

namespace HelloWorld.CommandService.Api;

/// <summary>Takes the correlation ID from the caller when it is safe to use, and otherwise creates one.</summary>
internal sealed partial class HttpRequestContext(IHttpContextAccessor accessor) : IRequestContext
{
    private const string HeaderName = "X-Correlation-Id";

    public string CorrelationId => Context.Items[HeaderName] as string
        ?? throw new InvalidOperationException("The correlation middleware has not run.");

    public string CausationId => Context.TraceIdentifier;

    private HttpContext Context => accessor.HttpContext
        ?? throw new InvalidOperationException("There is no current HTTP request.");

    public static async Task AssignCorrelationIdAsync(HttpContext context, RequestDelegate next)
    {
        // The value reaches logs and events, so arbitrary text from callers is not accepted.
        var supplied = context.Request.Headers[HeaderName].ToString();
        var correlationId = SafeId().IsMatch(supplied) ? supplied : Guid.NewGuid().ToString();

        context.Items[HeaderName] = correlationId;
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = correlationId;
            return Task.CompletedTask;
        });

        var logger = context.RequestServices.GetRequiredService<ILogger<HttpRequestContext>>();
        using var logScope = logger.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = correlationId });
        await next(context);
    }

    [GeneratedRegex(@"\A[A-Za-z0-9._-]{1,64}\z")]
    private static partial Regex SafeId();
}
