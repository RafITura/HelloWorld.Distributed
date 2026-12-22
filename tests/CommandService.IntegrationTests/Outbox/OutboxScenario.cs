using System.Text;
using HelloWorld.CommandService.Infrastructure.Outbox;
using HelloWorld.CommandService.Infrastructure.Persistence;
using HelloWorld.Contracts;
using HelloWorld.TestSupport;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HelloWorld.CommandService.IntegrationTests.Outbox;

/// <summary>One test's own database, with service instances that the test starts and stops.</summary>
internal sealed class OutboxScenario : IAsyncDisposable
{
    private readonly CommandApiFactory _factory;
    private readonly List<WebApplicationFactory<Program>> _instances = [];

    private OutboxScenario(CommandApiFactory factory, TestDatabase database)
    {
        _factory = factory;
        Database = database;
    }

    public TestDatabase Database { get; }

    public static async Task<OutboxScenario> CreateAsync(CommandApiFactory factory)
    {
        var scenario = new OutboxScenario(factory, await TestDatabase.CreateAsync());
        await using var context = scenario.CreateContext();
        await context.Database.MigrateAsync();

        return scenario;
    }

    public WebApplicationFactory<Program> StartInstance(bool kafkaIsAvailable = true)
    {
        var instance = _factory.WithWebHostBuilder(builder => builder
            .UseSetting("ConnectionStrings:CommandDb", Database.ConnectionString)
            .UseSetting("Kafka:BootstrapServers", kafkaIsAvailable ? _factory.Kafka.BootstrapServers : "127.0.0.1:1"));
        _instances.Add(instance);
        _ = instance.Server;

        return instance;
    }

    public HttpClient CreateClient(WebApplicationFactory<Program> instance) => _factory.CreateUserClient(host: instance);

    public CommandDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<CommandDbContext>().UseNpgsql(Database.ConnectionString).Options);

    public async Task<OutboxMessage[]> ReadOutboxAsync()
    {
        await using var context = CreateContext();

        return await context.OutboxMessages.AsNoTracking().OrderBy(message => message.Id).ToArrayAsync();
    }

    public async Task AddToOutboxAsync(params OutboxMessage[] messages)
    {
        await using var context = CreateContext();

        foreach (var message in messages)
        {
            // Separate saves guarantee the order of the generated IDs.
            context.OutboxMessages.Add(message);
            await context.SaveChangesAsync();
        }
    }

    public Task WaitUntilPublishedAsync() => Eventually.TrueAsync(
        async () => (await ReadOutboxAsync()).All(message => message.PublishedAtUtc is not null),
        "every event is published",
        TimeSpan.FromSeconds(30));

    /// <summary>The IDs of all events that Kafka holds for one greeting, including duplicates.</summary>
    public Guid[] ReadKafka(Guid greetingId) =>
        [.. _factory.Kafka.ReadAll(GreetingTopics.Events)
            .Where(result => Encoding.UTF8.GetString(result.Message.Key!) == greetingId.ToString())
            .Select(result => EventSerializer.Deserialize(result.Message.Value).EventId)];

    public static OutboxMessage Message(Guid greetingId, string ownerId = "alice") => OutboxMessage.From(new GreetingDeletedIntegrationEvent
    {
        EventId = Guid.NewGuid(),
        AggregateId = greetingId,
        AggregateVersion = 1,
        OccurredAtUtc = DateTimeOffset.UtcNow,
        CorrelationId = "correlation",
        CausationId = "causation",
        Payload = new DeletedGreeting { OwnerId = ownerId },
    });

    public async ValueTask DisposeAsync()
    {
        foreach (var instance in _instances)
        {
            await instance.DisposeAsync();
        }

        await Database.DisposeAsync();
    }
}
