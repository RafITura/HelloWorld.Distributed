using System.Data.Common;
using System.Net;
using HelloWorld.CommandService.Infrastructure.Persistence;
using HelloWorld.CommandService.IntegrationTests.Outbox;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace HelloWorld.CommandService.IntegrationTests.Api;

public sealed class DatabaseOutageTests(CommandApiFactory factory)
{
    [Fact]
    public async Task Users_do_not_notice_a_database_restart()
    {
        await using var scenario = await OutboxScenario.CreateAsync(factory);
        var client = scenario.CreateClient(scenario.StartInstance());
        await client.CreateGreetingAsync("Before");

        await scenario.Database.DisconnectAllAsync();

        Assert.Equal(HttpStatusCode.Created, (await client.PostGreetingAsync("After")).StatusCode);
    }

    [Fact]
    public async Task An_unreachable_database_gives_503()
    {
        await using var host = factory.WithWebHostBuilder(builder => builder.UseSetting("ConnectionStrings:CommandDb", "Host=127.0.0.1;Port=1"));

        var response = await factory.CreateUserClient(host: host).PostGreetingAsync();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.NotNull(response.Headers.RetryAfter);
        Assert.Equal("database_unavailable", await response.ReadProblemCodeAsync());
    }

    [Fact]
    public async Task A_connection_lost_during_commit_is_reported_honestly_and_can_be_repeated()
    {
        var connection = new BreakAfterCommit();
        await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.ConfigureDbContext<CommandDbContext>(options => options.AddInterceptors(connection))));
        var client = factory.CreateUserClient(host: host);

        // The greeting is saved, but the service cannot know. "Duplicate" would be a lie.
        connection.BreakNext = true;
        var withoutKey = await client.PostGreetingAsync("Without a key");
        connection.BreakNext = true;
        var withKey = await client.PostGreetingAsync("With a key", idempotencyKey: "key");
        var repeated = await client.PostGreetingAsync("With a key", idempotencyKey: "key");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, withoutKey.StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, withKey.StatusCode);
        Assert.Equal(HttpStatusCode.Created, repeated.StatusCode);
        var greeting = await repeated.ReadAsync<GreetingDto>();
        Assert.Equal(1, await factory.QueryAsync(context => context.Greetings.CountAsync(saved => saved.Id == greeting.Id, TestContext.Current.CancellationToken)));
    }

    private sealed class BreakAfterCommit : DbTransactionInterceptor
    {
        public bool BreakNext { get; set; }

        public override Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
        {
            if (!BreakNext)
            {
                return Task.CompletedTask;
            }

            BreakNext = false;
            throw new NpgsqlException("Exception while reading from stream", new IOException("The connection was reset."));
        }
    }
}
