using HelloWorld.CommandService.Infrastructure;
using HelloWorld.TestSupport;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace HelloWorld.CommandService.IntegrationTests.Persistence;

public sealed class DatabaseCleanupTests
{
    [Fact]
    public async Task A_failed_run_does_not_stop_later_ones()
    {
        var clock = new FakeTimeProvider();
        var log = new LogRecorder();
        using var logging = LoggerFactory.Create(builder => builder.AddProvider(log));
        using var cleanup = new DatabaseCleanup(new BrokenScopes(), clock, logging.CreateLogger<DatabaseCleanup>());
        await cleanup.StartAsync(TestContext.Current.CancellationToken);

        await Eventually.TrueAsync(
            () =>
            {
                clock.Advance(TimeSpan.FromHours(1));
                return log.Count("cleanup failed") >= 2;
            },
            "cleanup keeps running");

        await cleanup.StopAsync(TestContext.Current.CancellationToken);
    }

    private sealed class BrokenScopes : IServiceScopeFactory
    {
        public IServiceScope CreateScope() => throw new InvalidOperationException("The database is down.");
    }
}
