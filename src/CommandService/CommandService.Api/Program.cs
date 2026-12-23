using HelloWorld.CommandService.Api;
using HelloWorld.CommandService.Application;
using HelloWorld.CommandService.Infrastructure;
using HelloWorld.ServiceDefaults;

if (await HealthProbe.HandleAsync(args))
{
    return;
}

var builder = WebApplication.CreateBuilder(args);
builder.AddTelemetry("command-service");

// Only migrations use the account that may change tables. The running service never sees its password.
var isMigration = args is ["migrate"];
var database = isMigration ? "ConnectionStrings:Migrations" : "ConnectionStrings:CommandDb";

// A valid request is well under 2 KB. Kestrel's default limit is about 30 MB.
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 16 * 1024);

builder.Services.AddTokenSecurity();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GreetingExceptionHandler>();
builder.Services.AddExceptionHandler<DatabaseOutageHandler>();
builder.Services.AddOpenApi();

// Return 400 for unreadable requests in every environment. Development would otherwise throw.
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IRequestContext, HttpRequestContext>();
builder.Services.AddApplication();
builder.Services.AddInfrastructure(
    builder.Configuration.GetRequired(database),
    builder.Configuration.GetRequired("Kafka:BootstrapServers"));

var app = builder.Build();

// A separate deployment step, so instances never race to change the schema.
if (isMigration)
{
    await app.Services.MigrateDatabaseAsync();
    return;
}

app.Use(HttpRequestContext.AssignCorrelationIdAsync);
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();

app.MapGreetingEndpoints();
app.MapHealthEndpoints();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
}

await app.RunAsync();
