using HelloWorld.CommandService.Api;
using HelloWorld.CommandService.Application;
using HelloWorld.CommandService.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

// A valid request is well under 2 KB. Kestrel's default limit is about 30 MB.
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 16 * 1024);

builder.Services.AddTokenSecurity();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GreetingExceptionHandler>();
builder.Services.AddHealthChecks();
builder.Services.AddOpenApi();

// Return 400 for unreadable requests in every environment. Development would otherwise throw.
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IGreetingRepository, InMemoryGreetingRepository>();
builder.Services.AddScoped<GreetingService>();

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();

app.MapGreetingEndpoints();
app.MapHealthChecks("/health/live").AllowAnonymous();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
}

app.Run();
