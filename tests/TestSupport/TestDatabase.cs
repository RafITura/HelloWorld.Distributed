using Npgsql;
using Testcontainers.PostgreSql;

namespace HelloWorld.TestSupport;

/// <summary>
/// A new, empty PostgreSQL database. All databases in a test run share one container. Set
/// GREETINGS_TEST_POSTGRES to an administrator connection string to use an existing server on a machine
/// without a container engine.
/// </summary>
public sealed class TestDatabase : IAsyncDisposable
{
    private const string ServerVariable = "GREETINGS_TEST_POSTGRES";

    // Keep this the same as deploy/compose.yaml.
    private const string Image = "postgres:17.12";

    // Testcontainers removes the container when the test process ends.
    private static readonly Lazy<Task<string>> _server = new(StartServerAsync);

    private readonly string _adminConnectionString;
    private readonly string _name = $"test_{Guid.NewGuid():N}";

    private TestDatabase(string adminConnectionString)
    {
        _adminConnectionString = adminConnectionString;
        ConnectionString = new NpgsqlConnectionStringBuilder(adminConnectionString) { Database = _name }.ConnectionString;
    }

    public string ConnectionString { get; }

    public static async Task<TestDatabase> CreateAsync()
    {
        var database = new TestDatabase(await _server.Value);
        await ExecuteAsync(database._adminConnectionString, $"CREATE DATABASE {database._name}");

        return database;
    }

    public Task ExecuteAsync(string sql) => ExecuteAsync(ConnectionString, sql);

    /// <summary>What services experience when PostgreSQL restarts.</summary>
    public async Task DisconnectAllAsync()
    {
        await ExecuteAsync(_adminConnectionString, $"SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = '{_name}'");

        // The test's own connections. Services use different settings, so they keep their broken ones.
        await using var connection = new NpgsqlConnection(ConnectionString);
        NpgsqlConnection.ClearPool(connection);
    }

    public async ValueTask DisposeAsync() =>
        await ExecuteAsync(_adminConnectionString, $"DROP DATABASE {_name} WITH (FORCE)");

    private static async Task<string> StartServerAsync()
    {
        if (Environment.GetEnvironmentVariable(ServerVariable) is { Length: > 0 } existing)
        {
            return existing;
        }

        var container = new PostgreSqlBuilder(Image).Build();
        await container.StartAsync();

        return container.GetConnectionString();
    }

    private static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
