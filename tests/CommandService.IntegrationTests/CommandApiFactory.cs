using System.Net.Http.Headers;
using HelloWorld.CommandService.Infrastructure;
using HelloWorld.CommandService.Infrastructure.Persistence;
using HelloWorld.Contracts;
using HelloWorld.TestSupport;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

[assembly: AssemblyFixture(typeof(HelloWorld.CommandService.IntegrationTests.CommandApiFactory))]

namespace HelloWorld.CommandService.IntegrationTests;

/// <summary>
/// Runs the real service against real PostgreSQL and Kafka. One instance serves all tests, which stay
/// independent because each signs in as a new user.
/// </summary>
public sealed class CommandApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private const string WriteScope = "greetings:write";

    private readonly TestTokens _tokens = new();
    private TestDatabase? _database;
    private TestKafka? _kafka;

    public TestKafka Kafka => _kafka ?? throw new InvalidOperationException("Kafka has not started.");

    public async ValueTask InitializeAsync()
    {
        var kafka = TestKafka.StartAsync();
        _database = await TestDatabase.CreateAsync();
        _kafka = await kafka;
        await _kafka.CreateTopicsAsync(6, GreetingTopics.Events);
        await Services.MigrateDatabaseAsync();
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();

        if (_database is not null)
        {
            await _database.DisposeAsync();
        }

        if (_kafka is not null)
        {
            await _kafka.DisposeAsync();
        }
    }

    public async Task<T> QueryAsync<T>(Func<CommandDbContext, Task<T>> query)
    {
        await using var scope = Services.CreateAsyncScope();

        return await query(scope.ServiceProvider.GetRequiredService<CommandDbContext>());
    }

    /// <summary>A client signed in as a new user, so tests never share data.</summary>
    public HttpClient CreateUserClient(string scope = WriteScope, WebApplicationFactory<Program>? host = null) =>
        CreateTokenClient(_tokens.ForNewUser(scope), host);

    public HttpClient CreateClientWithUntrustedSignature() => CreateTokenClient(TestTokens.WithUntrustedSignature(WriteScope));

    public HttpClient CreateClientForAnotherAudience() => CreateTokenClient(_tokens.ForAnotherAudience(WriteScope));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        _tokens.ConfigureTrust(builder);
        builder.UseSetting("ConnectionStrings:CommandDb", _database?.ConnectionString);
        builder.UseSetting("Kafka:BootstrapServers", _kafka?.BootstrapServers);
    }

    private HttpClient CreateTokenClient(AuthenticationHeaderValue token, WebApplicationFactory<Program>? host = null)
    {
        var client = (host ?? this).CreateClient();
        client.DefaultRequestHeaders.Authorization = token;

        return client;
    }
}
