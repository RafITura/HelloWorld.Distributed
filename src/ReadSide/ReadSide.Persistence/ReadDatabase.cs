using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

namespace HelloWorld.ReadSide.Persistence;

public static class ReadDatabase
{
    public static IServiceCollection AddReadDatabase(this IServiceCollection services, string connectionString, Action<NpgsqlDbContextOptionsBuilder>? configure = null)
    {
        services.AddDbContext<ReadDbContext>(options => options.UseNpgsql(connectionString, configure));
        services.AddHealthChecks().AddDbContextCheck<ReadDbContext>("read_db");

        return services;
    }
}
