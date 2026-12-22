using HelloWorld.Contracts;
using HelloWorld.ReadSide.Persistence;
using HelloWorld.ReadSide.Projector;
using HelloWorld.ReadSide.QueryApi.Queries;
using HelloWorld.TestSupport;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;
using Xunit.Sdk;
using Xunit.v3;

[assembly: AssemblyFixture(typeof(HelloWorld.ReadSide.IntegrationTests.ReadSideFixture))]

// Statistics count every greeting, so tests share one database but never run at the same time.
[assembly: Parallelization(Mode = ParallelMode.None)]

namespace HelloWorld.ReadSide.IntegrationTests;

/// <summary>The real projector and Query API, connected only by their database.</summary>
public sealed class ReadSideFixture : IAsyncLifetime
{
    private readonly TestTokens _tokens = new();
    private TestDatabase? _database;
    private TestKafka? _kafka;
    private WebApplicationFactory<GreetingProjection>? _projector;
    private WebApplicationFactory<GreetingResponse>? _queryApi;

    public LogRecorder ProjectorLog { get; } = new();

    public TestKafka Kafka => _kafka ?? throw NotStarted();

    public TestDatabase Database => _database ?? throw NotStarted();

    public async ValueTask InitializeAsync()
    {
        var kafka = TestKafka.StartAsync();
        _database = await TestDatabase.CreateAsync();
        _kafka = await kafka;
        await _kafka.CreateTopicsAsync(6, GreetingTopics.Events);

        await using (var context = CreateContext())
        {
            await context.Database.MigrateAsync();
        }

        _projector = new WebApplicationFactory<GreetingProjection>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Testing")
            .ConfigureLogging(logging => logging.AddProvider(ProjectorLog))
            .UseSetting("ConnectionStrings:ReadDb", _database.ConnectionString)
            .UseSetting("Kafka:BootstrapServers", _kafka.BootstrapServers));
        _ = _projector.Server;

        _queryApi = new WebApplicationFactory<GreetingResponse>().WithWebHostBuilder(builder =>
        {
            _tokens.ConfigureTrust(builder);
            builder.UseSetting("ConnectionStrings:ReadDb", _database.ConnectionString);
        });
    }

    /// <summary>The same API, but its database does not answer.</summary>
    public HttpClient CreateClientWithoutDatabase()
    {
        var client = (_queryApi ?? throw NotStarted())
            .WithWebHostBuilder(builder => builder.UseSetting("ConnectionStrings:ReadDb", "Host=127.0.0.1;Port=1"))
            .CreateClient();
        client.DefaultRequestHeaders.Authorization = _tokens.ForNewUser("greetings:read");

        return client;
    }

    public HttpClient CreateClient(string? scope = "greetings:read")
    {
        var client = (_queryApi ?? throw NotStarted()).CreateClient();
        client.DefaultRequestHeaders.Authorization = scope is null ? null : _tokens.ForNewUser(scope);

        return client;
    }

    /// <summary>Hands events to the projection directly, so a test controls their exact order.</summary>
    public async Task ProjectAsync(params IntegrationEvent[] events)
    {
        foreach (var integrationEvent in events)
        {
            await using var scope = (_projector ?? throw NotStarted()).Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<GreetingProjection>().HandleAsync(integrationEvent, TestContext.Current.CancellationToken);
        }
    }

    public ReadDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<ReadDbContext>().UseNpgsql(Database.ConnectionString).Options);

    public Task ClearAsync() => Database.ExecuteAsync("TRUNCATE greetings");

    public async ValueTask DisposeAsync()
    {
        foreach (var resource in new IAsyncDisposable?[] { _projector, _queryApi, _database, _kafka })
        {
            if (resource is not null)
            {
                await resource.DisposeAsync();
            }
        }
    }

    private static InvalidOperationException NotStarted() => new("The fixture has not started.");
}
