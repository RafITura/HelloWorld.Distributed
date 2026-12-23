using HelloWorld.Gateway;
using HelloWorld.ServiceDefaults;
using Yarp.ReverseProxy.Forwarder;

if (await HealthProbe.HandleAsync(args))
{
    return;
}

var builder = WebApplication.CreateBuilder(args);
builder.AddTelemetry("gateway");
var limits = builder.Configuration.GetSection("Limits").Get<GatewayLimits>() ?? new GatewayLimits();

// Larger requests are refused here, before they use any service's resources.
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 16 * 1024);

builder.Services.AddTokenSecurity();
builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks();
builder.Services.AddUserRateLimits(limits);
builder.Services.AddSingleton<IForwarderHttpClientFactory>(new ServiceResilience(limits));
builder.Services.AddReverseProxy().LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();

// After authentication, to count per user. Before authorization, so that rejected requests count too.
app.UseRateLimiter();
app.UseAuthorization();

app.MapReverseProxy(proxy => proxy.Use(ServiceResilience.ExplainFailureAsync));
app.MapHealthEndpoints();

await app.RunAsync();
