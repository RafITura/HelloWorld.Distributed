using Npgsql;

namespace HelloWorld.CommandService.Infrastructure.Outbox;

internal sealed record PendingMessage(long Id, Guid EventId, Guid AggregateId, string Payload, string? TraceParent);

/// <summary>
/// One database session that holds the right to publish. Every query uses that same session, so losing
/// it also stops this instance from reading or marking messages. EF Core is avoided here because it can
/// silently reopen a broken connection, which would lose the lock without any error.
/// </summary>
internal sealed class OutboxStore : IAsyncDisposable
{
    // An arbitrary number that identifies this lock within the database.
    private const long LockId = 7_205_131_001;

    private readonly NpgsqlConnection _connection;

    private OutboxStore(NpgsqlConnection connection) => _connection = connection;

    /// <summary>Returns null when another instance is already publishing.</summary>
    public static async Task<OutboxStore?> TryAcquireAsync(string connectionString, CancellationToken cancellationToken)
    {
        var settings = new NpgsqlConnectionStringBuilder(connectionString)
        {
            ApplicationName = "outbox-publisher",

            // A pooled connection stays open after Dispose, and would keep the lock with it.
            Pooling = false,

            // If this machine disappears, PostgreSQL notices within a minute and frees the lock.
            Options = "-c tcp_keepalives_idle=30 -c tcp_keepalives_interval=10 -c tcp_keepalives_count=3",
        };

        var connection = new NpgsqlConnection(settings.ConnectionString);

        try
        {
            await connection.OpenAsync(cancellationToken);
            await using var command = new NpgsqlCommand("SELECT pg_try_advisory_lock($1)", connection)
            {
                Parameters = { new() { Value = LockId } },
            };

            if (await command.ExecuteScalarAsync(cancellationToken) is true)
            {
                return new OutboxStore(connection);
            }
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }

        await connection.DisposeAsync();
        return null;
    }

    public async Task<IReadOnlyList<PendingMessage>> ReadPendingAsync(int limit, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            """
            SELECT id, event_id, aggregate_id, payload, trace_parent
            FROM outbox_messages AS message
            WHERE published_at_utc IS NULL
              AND NOT EXISTS (
                SELECT 1 FROM outbox_messages AS poisoned
                WHERE poisoned.aggregate_id = message.aggregate_id AND poisoned.poisoned_at_utc IS NOT NULL)
            ORDER BY id
            LIMIT $1
            """,
            _connection)
        {
            Parameters = { new() { Value = limit } },
        };
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var messages = new List<PendingMessage>();

        while (await reader.ReadAsync(cancellationToken))
        {
            messages.Add(new PendingMessage(
                reader.GetInt64(0),
                reader.GetGuid(1),
                reader.GetGuid(2),
                reader.GetString(3),
                await reader.IsDBNullAsync(4, cancellationToken) ? null : reader.GetString(4)));
        }

        return messages;
    }

    public Task MarkPublishedAsync(long[] ids) =>
        ExecuteAsync("UPDATE outbox_messages SET published_at_utc = now() WHERE id = ANY($1)", ids);

    public Task MarkPoisonedAsync(long id, string error) =>
        ExecuteAsync("UPDATE outbox_messages SET poisoned_at_utc = now(), error = $2 WHERE id = $1", id, error);

    public ValueTask DisposeAsync() => _connection.DisposeAsync();

    // Not cancellable: skipping this after a successful send would publish the message again.
    private async Task ExecuteAsync(string sql, params object[] values)
    {
        await using var command = new NpgsqlCommand(sql, _connection);

        foreach (var value in values)
        {
            command.Parameters.Add(new() { Value = value });
        }

        await command.ExecuteNonQueryAsync(CancellationToken.None);
    }
}
