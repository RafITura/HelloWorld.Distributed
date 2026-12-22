using Npgsql;
using Testcontainers.PostgreSql;

namespace HelloWorld.CommandService.IntegrationTests;

/// <summary>
/// A new, empty PostgreSQL database. It runs in a container by default. Set GREETINGS_TEST_POSTGRES to
/// an administrator connection string to use an existing server on a machine without a container engine.
/// </summary>
internal sealed class TestDatabase : IAsyncDisposable
{
    private const string ServerVariable = "GREETINGS_TEST_POSTGRES";

    // Keep this the same as deploy/compose.yaml.
    private const string Image = "postgres:17.12";

    private readonly string _adminConnectionString;
    private readonly string _name = $"test_{Guid.NewGuid():N}";
    private readonly PostgreSqlContainer? _container;

    private TestDatabase(string adminConnectionString, PostgreSqlContainer? container)
    {
        _adminConnectionString = adminConnectionString;
        _container = container;
        ConnectionString = new NpgsqlConnectionStringBuilder(adminConnectionString) { Database = _name }.ConnectionString;
    }

    public string ConnectionString { get; }

    public static async Task<TestDatabase> CreateAsync()
    {
        PostgreSqlContainer? container = null;
        var server = Environment.GetEnvironmentVariable(ServerVariable);

        if (string.IsNullOrEmpty(server))
        {
            container = new PostgreSqlBuilder(Image).Build();
            await container.StartAsync();
            server = container.GetConnectionString();
        }

        var database = new TestDatabase(server, container);
        await database.ExecuteAsAdminAsync($"CREATE DATABASE {database._name}");

        return database;
    }

    public async ValueTask DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
            return;
        }

        await ExecuteAsAdminAsync($"DROP DATABASE {_name} WITH (FORCE)");
    }

    private async Task ExecuteAsAdminAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_adminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
