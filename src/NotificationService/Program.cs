using HelloWorld.Contracts;
using HelloWorld.Messaging;
using HelloWorld.NotificationService;
using HelloWorld.ServiceDefaults;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.AddTelemetry("notification-service");
var connectionString = builder.Configuration.GetRequired("ConnectionStrings:NotificationDb");

builder.Services.AddDbContext<NotificationDbContext>(options => options.UseNpgsql(connectionString));
builder.Services.AddHealthChecks().AddDbContextCheck<NotificationDbContext>("notification_db");
builder.Services.AddSingleton<INotificationSender, SimulatedNotificationSender>();
builder.Services.AddEventConsumer<GreetingNotifier>(new ConsumerOptions
{
    BootstrapServers = builder.Configuration.GetRequired("Kafka:BootstrapServers"),
    Topic = GreetingTopics.Events,
    GroupId = "greetings-notifications",
    IsTransient = DatabaseFailures.ShouldRetry,
});

var app = builder.Build();

if (args is ["migrate"])
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<NotificationDbContext>().Database.MigrateAsync();
    return;
}

app.MapHealthEndpoints();

await app.RunAsync();
