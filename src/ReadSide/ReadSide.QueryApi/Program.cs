using FluentValidation;
using HelloWorld.ReadSide.Persistence;
using HelloWorld.ReadSide.QueryApi;
using HelloWorld.ServiceDefaults;
using Npgsql;

if (await HealthProbe.HandleAsync(args))
{
    return;
}

var builder = WebApplication.CreateBuilder(args);
builder.AddTelemetry("query-api");

builder.Services.AddTokenSecurity();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ValidationExceptionHandler>();
builder.Services.AddExceptionHandler<DatabaseOutageHandler>();
builder.Services.AddOpenApi();

// Return 400 for unreadable requests in every environment. Development would otherwise throw.
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddValidatorsFromAssemblyContaining<Program>(includeInternalTypes: true);
builder.Services.AddMediatR(configuration => configuration
    .RegisterServicesFromAssemblyContaining<Program>()
    .AddOpenBehavior(typeof(ValidationBehavior<,>)));

// Short limits, so that the service answers before the gateway gives up after ten seconds. The default of
// 100 connections would let one service use all that PostgreSQL allows (ADR-0025).
var readDb = new NpgsqlConnectionStringBuilder(builder.Configuration.GetRequired("ConnectionStrings:ReadDb")) { Timeout = 2, CommandTimeout = 5, MaxPoolSize = 30 };
builder.Services.AddReadDatabase(readDb.ConnectionString, npgsql => npgsql.ExecutionStrategy(dependencies => new ReadRetryStrategy(dependencies)));

var app = builder.Build();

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
