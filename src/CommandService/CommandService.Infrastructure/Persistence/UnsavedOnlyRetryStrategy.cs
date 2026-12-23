using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Npgsql.EntityFrameworkCore.PostgreSQL;

namespace HelloWorld.CommandService.Infrastructure.Persistence;

/// <summary>
/// Retries temporary failures, but only until the commit is sent. After that, a lost connection leaves
/// the outcome unknown. If the commit had succeeded, a retry would collide with its own row and tell the
/// user about a duplicate or a conflict that does not exist. Timeouts are never retried: the user has
/// waited long enough, and more work would not help a database that is already too slow.
/// </summary>
internal sealed class UnsavedOnlyRetryStrategy(ExecutionStrategyDependencies dependencies)
    : NpgsqlRetryingExecutionStrategy(dependencies, MaxRetries, _maxDelay, errorCodesToAdd: null)
{
    // The user is waiting, so give up quickly and answer 503.
    private const int MaxRetries = 2;

    private static readonly TimeSpan _maxDelay = TimeSpan.FromSeconds(1);

    protected override bool ShouldRetryOn(Exception? exception) =>
        Dependencies.CurrentContext.Context is CommandDbContext { CommitWasSent: false }
        && exception is not NpgsqlException { InnerException: TimeoutException }
        && base.ShouldRetryOn(exception);
}

/// <summary>Tells the retry strategy how far the current transaction got.</summary>
internal sealed class CommitTracker : DbTransactionInterceptor
{
    public override ValueTask<InterceptionResult<DbTransaction>> TransactionStartingAsync(
        DbConnection connection,
        TransactionStartingEventData eventData,
        InterceptionResult<DbTransaction> result,
        CancellationToken cancellationToken = default)
    {
        SetCommitWasSent(eventData, false);

        return ValueTask.FromResult(result);
    }

    public override ValueTask<InterceptionResult> TransactionCommittingAsync(
        DbTransaction transaction,
        TransactionEventData eventData,
        InterceptionResult result,
        CancellationToken cancellationToken = default)
    {
        SetCommitWasSent(eventData, true);

        return ValueTask.FromResult(result);
    }

    private static void SetCommitWasSent(DbContextEventData eventData, bool value)
    {
        if (eventData.Context is CommandDbContext context)
        {
            context.CommitWasSent = value;
        }
    }
}
