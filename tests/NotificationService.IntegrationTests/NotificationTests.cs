using System.Collections.Concurrent;
using HelloWorld.Contracts;
using HelloWorld.NotificationService;
using HelloWorld.TestSupport;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

[assembly: AssemblyFixture(typeof(HelloWorld.NotificationService.IntegrationTests.NotificationFixture))]

namespace HelloWorld.NotificationService.IntegrationTests;

/// <summary>The real service with a provider that records what it was asked to send.</summary>
public sealed class NotificationFixture : WebApplicationFactory<GreetingNotifier>, IAsyncLifetime
{
    private TestDatabase? _database;
    private TestKafka? _kafka;

    public TestKafka Kafka => _kafka ?? throw new InvalidOperationException("Kafka has not started.");

    public RecordingSender Sender { get; } = new();

    public LogRecorder Log { get; } = new();

    public TestDatabase Database => _database ?? throw new InvalidOperationException("The database has not started.");

    public async ValueTask InitializeAsync()
    {
        var kafka = TestKafka.StartAsync();
        _database = await TestDatabase.CreateAsync();
        _kafka = await kafka;
        await _kafka.CreateTopicsAsync(6, GreetingTopics.Events);
        await using var scope = Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<NotificationDbContext>().Database.MigrateAsync();
    }

    public async Task HandleAsync(IntegrationEvent integrationEvent)
    {
        await using var scope = Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<GreetingNotifier>().HandleAsync(integrationEvent, TestContext.Current.CancellationToken);
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();

        foreach (var resource in new IAsyncDisposable?[] { _database, _kafka })
        {
            if (resource is not null)
            {
                await resource.DisposeAsync();
            }
        }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder) => builder
        .UseEnvironment("Testing")
        .ConfigureLogging(logging => logging.AddProvider(Log))
        .UseSetting("ConnectionStrings:NotificationDb", _database?.ConnectionString)
        .UseSetting("Kafka:BootstrapServers", _kafka?.BootstrapServers)
        .ConfigureTestServices(services => services.AddSingleton<INotificationSender>(Sender));
}

public sealed class RecordingSender : INotificationSender
{
    private readonly ConcurrentQueue<Notification> _sent = [];
    private readonly ConcurrentDictionary<Guid, bool> _loseResponse = [];

    public IReadOnlyList<Notification> SentFor(IntegrationEvent integrationEvent) =>
        [.. _sent.Where(notification => notification.IdempotencyKey == integrationEvent.EventId)];

    /// <summary>The provider sends the next notification, but the service never learns that it did.</summary>
    public void LoseNextResponse(IntegrationEvent integrationEvent) => _loseResponse[integrationEvent.EventId] = true;

    public Task SendAsync(Notification notification, CancellationToken cancellationToken)
    {
        _sent.Enqueue(notification);

        return _loseResponse.TryRemove(notification.IdempotencyKey, out _)
            ? throw new IOException("The connection was lost.")
            : Task.CompletedTask;
    }
}

public sealed class NotificationTests(NotificationFixture fixture)
{
    [Fact]
    public async Task Each_change_notifies_the_owner_once()
    {
        var id = Guid.NewGuid();
        IntegrationEvent[] events = [TestEvents.Created(id, "Hi"), TestEvents.Updated(id, 2, "Bye"), TestEvents.Deleted(id, 3)];

        // The second round is what a crash of the outbox publisher can cause.
        await fixture.Kafka.SendAsync(GreetingTopics.Events, [.. events, .. events]);
        var afterwards = TestEvents.Updated(id, 4);
        await fixture.Kafka.SendAsync(GreetingTopics.Events, afterwards);
        await Eventually.TrueAsync(() => fixture.Sender.SentFor(afterwards).Count == 1, "all earlier events were handled");

        var sent = events.Select(integrationEvent => Assert.Single(fixture.Sender.SentFor(integrationEvent))).ToList();
        Assert.All(sent, notification => Assert.Equal("alice", notification.RecipientId));
        Assert.Contains("Hi", sent[0].Text, StringComparison.Ordinal);
        Assert.Contains("Bye", sent[1].Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_repeat_after_a_lost_response_uses_the_same_idempotency_key()
    {
        var created = TestEvents.Created(Guid.NewGuid());
        fixture.Sender.LoseNextResponse(created);

        await Assert.ThrowsAsync<IOException>(() => fixture.HandleAsync(created));
        await fixture.HandleAsync(created);
        await fixture.HandleAsync(created);

        // SentFor selects by key, so two results mean that both attempts used the same one.
        Assert.Equal(2, fixture.Sender.SentFor(created).Count);
    }

    [Fact]
    public async Task Events_wait_while_the_database_is_broken()
    {
        var created = TestEvents.Created(Guid.NewGuid());
        await fixture.Database.ExecuteAsync("ALTER TABLE sent_notifications RENAME TO sent_notifications_away");

        try
        {
            await fixture.Kafka.SendAsync(GreetingTopics.Events, created);
            await Eventually.TrueAsync(() => fixture.Log.Contains("Temporary failure"), "the service waits");
            Assert.Empty(fixture.Sender.SentFor(created));
        }
        finally
        {
            await fixture.Database.ExecuteAsync("ALTER TABLE sent_notifications_away RENAME TO sent_notifications");
        }

        await Eventually.TrueAsync(() => fixture.Sender.SentFor(created).Count == 1, "the owner is notified after the repair");
    }

    [Theory]
    [InlineData(-8, 0)]
    [InlineData(-6, 1)]
    public async Task Nobody_is_notified_about_old_events(int ageInDays, int expected)
    {
        var created = TestEvents.Created(Guid.NewGuid(), occurredAt: TestEvents.Now.AddDays(ageInDays));

        await fixture.HandleAsync(created);

        Assert.Equal(expected, fixture.Sender.SentFor(created).Count);
    }
}
