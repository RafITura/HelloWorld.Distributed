using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HelloWorld.ReadSide.Persistence;

public static class ReadDatabase
{
    public static IServiceCollection AddReadDatabase(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<ReadDbContext>(options => options.UseNpgsql(connectionString));
        services.AddHealthChecks().AddDbContextCheck<ReadDbContext>("read_db");

        return services;
    }
}
