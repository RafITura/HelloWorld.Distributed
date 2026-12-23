using HelloWorld.Contracts;
using HelloWorld.Messaging;
using HelloWorld.ReadSide.Persistence;
using HelloWorld.ReadSide.Projector;
using HelloWorld.ServiceDefaults;
using Microsoft.EntityFrameworkCore;

if (await HealthProbe.HandleAsync(args))
{
    return;
}

var builder = WebApplication.CreateBuilder(args);
builder.AddTelemetry("projector");

// Only migrations use the account that may change tables. The running service never sees its password.
var isMigration = args is ["migrate"];
var database = isMigration ? "ConnectionStrings:Migrations" : "ConnectionStrings:ReadDb";

builder.Services.AddReadDatabase(builder.Configuration.GetRequired(database));
builder.Services.AddEventConsumer<GreetingProjection>(new ConsumerOptions
{
    BootstrapServers = builder.Configuration.GetRequired("Kafka:BootstrapServers"),
    Topic = GreetingTopics.Events,
    GroupId = "greetings-projector",
    IsTransient = DatabaseFailures.ShouldRetry,
});

var app = builder.Build();

// The projector owns the read model, so it also owns its migrations. The Query API cannot change it.
if (isMigration)
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<ReadDbContext>().Database.MigrateAsync();
    return;
}

app.MapHealthEndpoints();

await app.RunAsync();
