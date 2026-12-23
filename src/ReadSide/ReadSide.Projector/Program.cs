using HelloWorld.Contracts;
using HelloWorld.Messaging;
using HelloWorld.ReadSide.Persistence;
using HelloWorld.ReadSide.Projector;
using HelloWorld.ServiceDefaults;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.AddTelemetry("projector");

builder.Services.AddReadDatabase(builder.Configuration.GetRequired("ConnectionStrings:ReadDb"));
builder.Services.AddEventConsumer<GreetingProjection>(new ConsumerOptions
{
    BootstrapServers = builder.Configuration.GetRequired("Kafka:BootstrapServers"),
    Topic = GreetingTopics.Events,
    GroupId = "greetings-projector",
    IsTransient = DatabaseFailures.ShouldRetry,
});

var app = builder.Build();

// The projector owns the read model, so it also owns its migrations. The Query API cannot change it.
if (args is ["migrate"])
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<ReadDbContext>().Database.MigrateAsync();
    return;
}

app.MapHealthEndpoints();

await app.RunAsync();
