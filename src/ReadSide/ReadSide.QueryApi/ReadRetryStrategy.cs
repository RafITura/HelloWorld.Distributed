using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Npgsql.EntityFrameworkCore.PostgreSQL;

namespace HelloWorld.ReadSide.QueryApi;

/// <summary>
/// Reads change nothing, so repeating them is always safe. Timeouts are still not retried: the user has
/// waited long enough, and more work would not help a database that is already too slow.
/// </summary>
internal sealed class ReadRetryStrategy(ExecutionStrategyDependencies dependencies)
    : NpgsqlRetryingExecutionStrategy(dependencies, MaxRetries, _maxDelay, errorCodesToAdd: null)
{
    private const int MaxRetries = 2;

    private static readonly TimeSpan _maxDelay = TimeSpan.FromSeconds(1);

    protected override bool ShouldRetryOn(Exception? exception) =>
        exception is not NpgsqlException { InnerException: TimeoutException } && base.ShouldRetryOn(exception);
}
