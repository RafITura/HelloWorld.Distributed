namespace HelloWorld.CommandService.Application;

internal static class StorageClock
{
    /// <summary>
    /// The current time in whole microseconds, which is all PostgreSQL keeps. Without this, a create
    /// response would show a slightly different time from every later read.
    /// </summary>
    public static DateTimeOffset GetStorableUtcNow(this TimeProvider timeProvider)
    {
        var now = timeProvider.GetUtcNow();

        return now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond));
    }
}
