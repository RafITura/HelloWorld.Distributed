using FluentValidation;
using HelloWorld.ReadSide.Persistence;
using HelloWorld.ReadSide.QueryApi;
using HelloWorld.ServiceDefaults;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);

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

// Reads change nothing, so any temporary failure may be retried. Short limits keep users from waiting.
var readDb = new NpgsqlConnectionStringBuilder(builder.Configuration.GetRequired("ConnectionStrings:ReadDb")) { Timeout = 3, CommandTimeout = 5 };
builder.Services.AddReadDatabase(readDb.ConnectionString, npgsql => npgsql.EnableRetryOnFailure(maxRetryCount: 2, maxRetryDelay: TimeSpan.FromSeconds(1), errorCodesToAdd: null));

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
