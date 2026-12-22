using Microsoft.Extensions.Http.Resilience;
using Polly;
using Polly.CircuitBreaker;
using Polly.Retry;
using Polly.Timeout;
using Yarp.ReverseProxy.Forwarder;

namespace HelloWorld.Gateway;

/// <summary>
/// Gives each service its own retry, circuit breaker and timeout, so a slow service cannot use up the
/// gateway and take the other one down with it.
/// </summary>
internal sealed class ServiceResilience(GatewayLimits limits) : ForwarderHttpClientFactory
{
    /// <summary>YARP answers 502 for every failure. These statuses tell the client more.</summary>
    public static async Task ExplainFailureAsync(HttpContext context, RequestDelegate next)
    {
        await next(context);

        if (context.Response.HasStarted)
        {
            return;
        }

        switch (context.Features.Get<IForwarderErrorFeature>()?.Exception)
        {
            case BrokenCircuitException:
                context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                context.Response.Headers.RetryAfter = "5";
                break;
            case TimeoutRejectedException:
                context.Response.StatusCode = StatusCodes.Status504GatewayTimeout;
                break;
        }
    }

    protected override HttpMessageHandler WrapHandler(ForwarderHttpClientContext context, HttpMessageHandler handler) =>
        new ResilienceHandler(BuildPipeline()) { InnerHandler = base.WrapHandler(context, handler) };

    // The first step is the outermost: a retry passes through the circuit breaker again.
    private ResiliencePipeline<HttpResponseMessage> BuildPipeline() => new ResiliencePipelineBuilder<HttpResponseMessage>()
        .AddRetry(new RetryStrategyOptions<HttpResponseMessage>
        {
            MaxRetryAttempts = 2,
            Delay = TimeSpan.FromMilliseconds(100),
            BackoffType = DelayBackoffType.Exponential,
            UseJitter = true,

            // Only reads, because a write may have succeeded before its connection broke. Only broken
            // connections, because repeating slow or overloaded requests makes the overload worse.
            ShouldHandle = arguments => ValueTask.FromResult(
                arguments.Outcome.Exception is HttpRequestException
                && arguments.Context.GetRequestMessage()?.Method is { } method
                && (method == HttpMethod.Get || method == HttpMethod.Head)),
        })
        .AddCircuitBreaker(new CircuitBreakerStrategyOptions<HttpResponseMessage>
        {
            FailureRatio = 0.5,
            MinimumThroughput = 10,
            SamplingDuration = TimeSpan.FromSeconds(10),
            BreakDuration = limits.CircuitBreakDuration,

            // An error response proves that the service is alive, so it does not count.
            ShouldHandle = arguments => ValueTask.FromResult(arguments.Outcome.Exception is HttpRequestException or TimeoutRejectedException),
        })
        .AddTimeout(limits.ServiceTimeout)
        .Build();
}
