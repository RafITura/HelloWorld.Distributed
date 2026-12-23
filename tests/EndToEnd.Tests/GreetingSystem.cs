using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Confluent.Kafka;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using HelloWorld.TestSupport;
using Npgsql;
using Testcontainers.Kafka;
using Testcontainers.PostgreSql;
using Xunit;

[assembly: AssemblyFixture(typeof(HelloWorld.EndToEnd.Tests.GreetingSystem))]

namespace HelloWorld.EndToEnd.Tests;

/// <summary>
/// The whole system: five service processes, and PostgreSQL, Kafka and Keycloak prepared by the files in
/// deploy/. Each service uses its own restricted database account.
/// </summary>
public sealed class GreetingSystem : IAsyncLifetime
{
    private const string EventTopic = "greetings.greeting.events.v1";
    private const int DatabasePort = 5432;
    private const int KeycloakPort = 8080;
    private const int KeycloakHealthPort = 9000;

    // A fixed port, because a random one would change when a test restarts the container.
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder(Repository.Image("postgres"))
        .WithUsername("postgres")
        .WithPortBinding(ServiceProcess.FindFreePort(), DatabasePort)
        .Build();

    private readonly KafkaContainer _kafka = new KafkaBuilder(Repository.Image("apache/kafka"))
        .WithEnvironment("KAFKA_AUTO_CREATE_TOPICS_ENABLE", "false")
        .Build();

    private readonly IContainer _keycloak = new ContainerBuilder(Repository.Image("keycloak"))
        .WithCommand("start-dev", "--import-realm")
        .WithEnvironment("KC_HEALTH_ENABLED", "true")
        .WithPortBinding(ServiceProcess.FindFreePort(), KeycloakPort)
        .WithPortBinding(KeycloakHealthPort, assignRandomHostPort: true)
        .WithResourceMapping(FilePath.Of(Repository.PathTo("deploy", "keycloak", "helloworld-realm.json")), DirectoryPath.Of("/opt/keycloak/data/import/"))
        .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request => request.ForPath("/health/ready").ForPort(KeycloakHealthPort)))
        .Build();

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(30) };
    private readonly List<ServiceProcess> _services = [];

    internal ServiceProcess CommandService => _services[0];

    internal ServiceProcess Projector => _services[1];

    internal ServiceProcess NotificationService => _services[3];

    internal ServiceProcess Gateway => _services[4];

    public IContainer Postgres => _postgres;

    public IContainer Kafka => _kafka;

    public IContainer Keycloak => _keycloak;

    private string Realm => $"http://127.0.0.1:{_keycloak.GetMappedPublicPort(KeycloakPort)}/realms/helloworld";

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(_postgres.StartAsync(), _kafka.StartAsync(), _keycloak.StartAsync());
        await RunScriptAsync(_postgres, "postgres/create-databases.sh", $"PGHOST=127.0.0.1 PGUSER=postgres PGPASSWORD={PostgreSqlBuilder.DefaultPassword}");
        await RunScriptAsync(_kafka, "kafka/create-topics.sh", "KAFKA_SERVERS=127.0.0.1:9093");

        var kafka = new Dictionary<string, string> { ["Kafka:BootstrapServers"] = _kafka.GetBootstrapAddress() };
        var login = new Dictionary<string, string>
        {
            ["Authentication:Schemes:Bearer:Authority"] = Realm,
            ["Authentication:Schemes:Bearer:RequireHttpsMetadata"] = "false",
            ["Authentication:Schemes:Bearer:ValidAudiences:0"] = "greetings-api",
        };

        var command = new ServiceProcess("command", "src/CommandService/CommandService.Api", new(kafka.Concat(login)) { ["ConnectionStrings:CommandDb"] = Database("command_db", "command_service") });
        var projector = new ServiceProcess("projector", "src/ReadSide/ReadSide.Projector", new(kafka) { ["ConnectionStrings:ReadDb"] = Database("read_db", "read_side_projector") });
        var query = new ServiceProcess("query", "src/ReadSide/ReadSide.QueryApi", new(login) { ["ConnectionStrings:ReadDb"] = Database("read_db", "read_side_query") });
        var notification = new ServiceProcess("notification", "src/NotificationService", new(kafka) { ["ConnectionStrings:NotificationDb"] = Database("notification_db", "notification_service") });
        var gateway = new ServiceProcess("gateway", "src/Gateway", new(login)
        {
            ["ReverseProxy:Clusters:commands:Destinations:test:Address"] = command.Address,
            ["ReverseProxy:Clusters:queries:Destinations:test:Address"] = query.Address,
        });
        _services.AddRange([command, projector, query, notification, gateway]);

        await Task.WhenAll(
            command.MigrateAsync(Database("command_db", "command_owner")),
            projector.MigrateAsync(Database("read_db", "read_side_owner")),
            notification.MigrateAsync(Database("notification_db", "notification_owner")));
        await Task.WhenAll(_services.Select(service => service.StartAsync()));
    }

    /// <summary>Logs in through Keycloak and returns a client that talks only to the gateway.</summary>
    public async Task<HttpClient> LogInAsync(string user)
    {
        var response = await _http.PostAsync($"{Realm}/protocol/openid-connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "password",
            ["client_id"] = "greetings-local",
            ["username"] = user,
            ["password"] = "local-dev-only",
            ["scope"] = "greetings:read greetings:write",
        }));
        response.EnsureSuccessStatusCode();
        var token = await response.Content.ReadFromJsonAsync<JsonElement>();

        return new HttpClient
        {
            BaseAddress = new Uri($"{Gateway.Address}/api/v1/"),
            Timeout = TimeSpan.FromSeconds(30),
            DefaultRequestHeaders = { Authorization = new AuthenticationHeaderValue("Bearer", token.GetProperty("access_token").GetString()) },
        };
    }

    /// <summary>
    /// The promise of the whole design. Every saved change reaches both consumers, the two sides agree,
    /// and no healthy event was given up on.
    /// </summary>
    public async Task AssertNothingWasLostAsync()
    {
        await Eventually.TrueAsync(
            async () => await QueryAsync("command_db", "SELECT count(*)::text FROM outbox_messages WHERE published_at_utc IS NULL") is ["0"],
            "every event is published",
            TimeSpan.FromSeconds(60));

        const string Greetings = "SELECT concat_ws('|', id, version, language, message, created_at_utc, updated_at_utc) FROM greetings";
        var written = await QueryAsync("command_db", $"{Greetings} ORDER BY id");
        await EventuallyEqualAsync(written, () => QueryAsync("read_db", $"{Greetings} WHERE deleted_at_utc IS NULL ORDER BY id"), "the read model matches");

        var events = await QueryAsync("command_db", "SELECT event_id::text FROM outbox_messages ORDER BY event_id");
        await EventuallyEqualAsync(events, () => QueryAsync("notification_db", "SELECT event_id::text FROM sent_notifications ORDER BY event_id"), "every event caused a notification");

        Assert.Equal(0, CountMessages($"{EventTopic}.greetings-projector.dlt"));
        Assert.Equal(0, CountMessages($"{EventTopic}.greetings-notifications.dlt"));
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var service in _services)
        {
            await service.DisposeAsync();
        }

        await Task.WhenAll(_postgres.DisposeAsync().AsTask(), _kafka.DisposeAsync().AsTask(), _keycloak.DisposeAsync().AsTask());
        _http.Dispose();
    }

    private static Task EventuallyEqualAsync(IReadOnlyList<string> expected, Func<Task<IReadOnlyList<string>>> actual, string because) =>
        Eventually.TrueAsync(async () => expected.SequenceEqual(await actual()), because, TimeSpan.FromSeconds(90));

    private static async Task RunScriptAsync(IContainer container, string script, string environment)
    {
        var name = Path.GetFileName(script);
        await container.CopyAsync(await File.ReadAllBytesAsync(Repository.PathTo("deploy", script)), $"/tmp/{name}");
        var result = await container.ExecAsync(["bash", "-c", $"{environment} bash /tmp/{name}"]);

        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"{script} failed: {result.Stderr}");
        }
    }

    private string Database(string name, string user) =>
        $"Host=127.0.0.1;Port={_postgres.GetMappedPublicPort(DatabasePort)};Database={name};Username={user};Password=local-dev-only";

    private async Task<IReadOnlyList<string>> QueryAsync(string database, string sql)
    {
        // Not pooled, because tests restart the server.
        var settings = new NpgsqlConnectionStringBuilder(_postgres.GetConnectionString()) { Host = "127.0.0.1", Database = database, Pooling = false };
        await using var connection = new NpgsqlConnection(settings.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string>();

        while (await reader.ReadAsync())
        {
            rows.Add(reader.GetString(0));
        }

        return rows;
    }

    private long CountMessages(string topic)
    {
        using var consumer = new ConsumerBuilder<Ignore, Ignore>(new ConsumerConfig { BootstrapServers = _kafka.GetBootstrapAddress(), GroupId = "end-to-end-tests" }).Build();

        return consumer.QueryWatermarkOffsets(new TopicPartition(topic, 0), TimeSpan.FromSeconds(10)).High.Value;
    }
}
