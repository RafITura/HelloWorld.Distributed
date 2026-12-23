using HelloWorld.CommandService.Application;
using HelloWorld.CommandService.Infrastructure.Outbox;
using HelloWorld.CommandService.Infrastructure.Persistence;
using HelloWorld.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace HelloWorld.CommandService.Infrastructure;

public static class InfrastructureServices
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString, string kafkaServers)
    {
        // The defaults of 15 and 30 seconds would keep users waiting. Three attempts to connect must also
        // finish before the gateway gives up after ten seconds, or users never see the clearer 503.
        // The default of 100 connections would let one service use all that PostgreSQL allows (ADR-0025).
        var requestConnection = new NpgsqlConnectionStringBuilder(connectionString) { Timeout = 2, CommandTimeout = 5, MaxPoolSize = 30 };

        services.AddDbContext<CommandDbContext>(options => options
            .UseNpgsql(requestConnection.ConnectionString, npgsql => npgsql.ExecutionStrategy(dependencies => new UnsavedOnlyRetryStrategy(dependencies)))
            .AddInterceptors(new CommitTracker())
            .ConfigureWarnings(warnings => warnings.Log(
                // Lost races are expected, and the web host already logs unexpected exceptions once.
                (CoreEventId.SaveChangesFailed, LogLevel.Debug),
                (RelationalEventId.CommandError, LogLevel.Debug))));

        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IGreetingRepository, GreetingRepository>();
        services.AddScoped<IIdempotencyStore, IdempotencyStore>();

        services.AddEventPublisher(kafkaServers);
        services.AddSingleton(new OutboxOptions(connectionString));
        services.AddHostedService<OutboxPublisher>();
        services.AddHostedService<OutboxMonitor>();

        services.AddSingleton<DatabaseCleanup>();
        services.AddHostedService(provider => provider.GetRequiredService<DatabaseCleanup>());

        services.AddHealthChecks().AddDbContextCheck<CommandDbContext>("command_db");

        return services;
    }

    public static async Task MigrateDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<CommandDbContext>().Database;

        // Building an index on a large table takes much longer than a request may.
        database.SetCommandTimeout(TimeSpan.FromMinutes(10));
        await database.MigrateAsync(cancellationToken);
    }
}
