using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using HelloWorld.TestSupport;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HelloWorld.CommandService.IntegrationTests.Outbox;

public sealed class OutboxMonitorTests(CommandApiFactory factory)
{
    [Fact]
    public async Task A_backlog_is_visible_and_an_unknown_state_is_not_reported_as_healthy()
    {
        await using var scenario = await OutboxScenario.CreateAsync(factory);
        await scenario.AddToOutboxAsync(OutboxScenario.Message(Guid.NewGuid()), OutboxScenario.Message(Guid.NewGuid()), OutboxScenario.Message(Guid.NewGuid()));
        await scenario.Database.ExecuteAsync(
            """
            UPDATE outbox_messages SET created_at_utc = now() - interval '5 minutes' WHERE id = 1;
            UPDATE outbox_messages SET poisoned_at_utc = now() WHERE id = 2;
            UPDATE outbox_messages SET published_at_utc = now(), created_at_utc = now() - interval '1 day' WHERE id = 3;
            """);
        var instance = scenario.StartInstance(kafkaIsAvailable: false);
        using var metrics = new Gauges(instance.Services.GetRequiredService<IMeterFactory>());

        await Eventually.TrueAsync(() => metrics.Read().ContainsKey("greetings.outbox.pending"), "the outbox is measured");
        var values = metrics.Read();
        Assert.Equal(2, values["greetings.outbox.pending"]);
        Assert.Equal(1, values["greetings.outbox.poisoned"]);
        Assert.InRange(values["greetings.outbox.oldest_pending_age"], 300, 330);

        await scenario.Database.ExecuteAsync("ALTER TABLE outbox_messages RENAME TO outbox_away");
        await Eventually.TrueAsync(() => metrics.Read().IsEmpty, "nothing is reported when the outbox cannot be read");
    }

    /// <summary>Reads the gauges of one service instance, not those of other tests in this process.</summary>
    private sealed class Gauges : IDisposable
    {
        private readonly MeterListener _listener = new();
        private ConcurrentDictionary<string, double> _values = [];

        public Gauges(IMeterFactory instance)
        {
            _listener.InstrumentPublished = (instrument, listener) =>
            {
                if (instrument.Meter.Name == "HelloWorld.Outbox" && ReferenceEquals(instrument.Meter.Scope, instance))
                {
                    listener.EnableMeasurementEvents(instrument);
                }
            };
            _listener.SetMeasurementEventCallback<long>((instrument, value, _, _) => _values[instrument.Name] = value);
            _listener.SetMeasurementEventCallback<double>((instrument, value, _, _) => _values[instrument.Name] = value);
            _listener.Start();
        }

        public ConcurrentDictionary<string, double> Read()
        {
            _values = [];
            _listener.RecordObservableInstruments();

            return _values;
        }

        public void Dispose() => _listener.Dispose();
    }
}
