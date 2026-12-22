using HelloWorld.CommandService.Application;
using HelloWorld.CommandService.Infrastructure.Persistence;
using HelloWorld.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace HelloWorld.CommandService.Infrastructure;

public static class InfrastructureServices
{
    public const string ReadyTag = "ready";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString, string kafkaServers)
    {
        services.AddDbContext<CommandDbContext>(options => options
            .UseNpgsql(connectionString)
            .ConfigureWarnings(warnings => warnings.Log(
                // Lost races are expected, and the web host already logs unexpected exceptions once.
                (CoreEventId.SaveChangesFailed, LogLevel.Debug),
                (RelationalEventId.CommandError, LogLevel.Debug))));

        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IGreetingRepository, GreetingRepository>();
        services.AddScoped<IIdempotencyStore, IdempotencyStore>();

        services.AddEventPublisher(kafkaServers);

        services.AddSingleton<IdempotencyCleanup>();
        services.AddHostedService(provider => provider.GetRequiredService<IdempotencyCleanup>());

        services.AddHealthChecks().AddDbContextCheck<CommandDbContext>("command_db", tags: [ReadyTag]);

        return services;
    }

    public static async Task MigrateDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<CommandDbContext>().Database.MigrateAsync(cancellationToken);
    }
}
