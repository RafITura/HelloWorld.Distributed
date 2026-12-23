using System.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;
using Serilog.Extensions.Logging;
using Serilog.Formatting.Compact;

namespace HelloWorld.ServiceDefaults;

public static class Telemetry
{
    /// <summary>Standard OpenTelemetry setting. Without it, nothing is sent.</summary>
    private const string EndpointSetting = "OTEL_EXPORTER_OTLP_ENDPOINT";

    private const string DevelopmentFormat = "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj} {TraceId}{NewLine}{Exception}";

    public static void AddTelemetry(this WebApplicationBuilder builder, string serviceName)
    {
        AddLogging(builder, serviceName);

        var telemetry = builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(serviceName))
            .WithTracing(tracing => tracing
                .SetSampler(new ParentBasedSampler(new MeaningfulRootSampler()))
                .AddAspNetCoreInstrumentation(options => options.Filter = context => !context.Request.Path.StartsWithSegments("/health"))
                .AddSource("HelloWorld.*", "Npgsql"))
            .WithMetrics(metrics => metrics
                .AddMeter("HelloWorld.*", "Microsoft.AspNetCore.*", "Npgsql", "System.Runtime"));

        if (builder.Configuration[EndpointSetting] is { Length: > 0 })
        {
            // Sent in the background. If the collector is down, telemetry is dropped and requests go on.
            telemetry.UseOtlpExporter();

            // The default is a minute. The collector forgets silent services after a minute, so graphs would have gaps.
            builder.Services.Configure<MetricReaderOptions>(options =>
                options.PeriodicExportingMetricReaderOptions.ExportIntervalMilliseconds = 10_000);
        }
    }

    private static void AddLogging(WebApplicationBuilder builder, string serviceName)
    {
        // Levels stay in the usual "Logging" section, so Serilog itself lets everything through.
        var configuration = new LoggerConfiguration()
            .MinimumLevel.Verbose()
            .Enrich.WithProperty("Service", serviceName);

        // Machines read the logs everywhere except on a developer's screen. Both include the trace ID.
        var logger = builder.Environment.IsDevelopment()
            ? configuration.WriteTo.Console(outputTemplate: DevelopmentFormat, formatProvider: null).CreateLogger()
            : configuration.WriteTo.Console(new RenderedCompactJsonFormatter()).CreateLogger();

        builder.Logging.ClearProviders();

        // Not AddSerilog, because it adds a rule that overrides every level in the "Logging" section.
        builder.Logging.AddProvider(new SerilogLoggerProvider(logger, dispose: true));
    }

    /// <summary>
    /// Starts traces only for requests and messages. A database command without a parent is background
    /// polling, and the outbox alone would add four traces a second that nobody reads.
    /// </summary>
    private sealed class MeaningfulRootSampler : Sampler
    {
        public override SamplingResult ShouldSample(in SamplingParameters samplingParameters) =>
            new(samplingParameters.Kind == ActivityKind.Client ? SamplingDecision.Drop : SamplingDecision.RecordAndSample);
    }
}
