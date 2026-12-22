using HelloWorld.CommandService.Domain;
using MediatR;
using Microsoft.Extensions.Logging;

namespace HelloWorld.CommandService.Application.Behaviors;

/// <summary>
/// Logs the outcome and duration of every request. It never logs the request itself, which holds
/// user content. Unexpected exceptions are logged once, by the web host.
/// </summary>
internal sealed partial class LoggingBehavior<TRequest, TResponse>(ILogger<LoggingBehavior<TRequest, TResponse>> logger, TimeProvider timeProvider)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        var started = timeProvider.GetTimestamp();

        try
        {
            var response = await next(cancellationToken);
            LogSucceeded(typeof(TRequest).Name, timeProvider.GetElapsedTime(started).TotalMilliseconds);

            return response;
        }
        catch (GreetingException failure)
        {
            LogRejected(typeof(TRequest).Name, failure.Code, timeProvider.GetElapsedTime(started).TotalMilliseconds);
            throw;
        }
    }

    [LoggerMessage(LogLevel.Information, "{RequestName} succeeded in {ElapsedMilliseconds} ms")]
    private partial void LogSucceeded(string requestName, double elapsedMilliseconds);

    [LoggerMessage(LogLevel.Information, "{RequestName} rejected with {ErrorCode} in {ElapsedMilliseconds} ms")]
    private partial void LogRejected(string requestName, string errorCode, double elapsedMilliseconds);
}
