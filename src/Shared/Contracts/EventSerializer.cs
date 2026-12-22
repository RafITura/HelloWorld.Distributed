using System.Text.Json;

namespace HelloWorld.Contracts;

/// <summary>The message is damaged. Retrying cannot help, so it belongs in the dead letter topic.</summary>
public sealed class InvalidEventException(string message, Exception? innerException = null) : Exception(message, innerException);

/// <summary>
/// The message may be fine, but this consumer is too old to read it. The consumer should stop and alert.
/// Sending these to the dead letter topic would discard every event after a deployment in the wrong order.
/// </summary>
public sealed class UnsupportedEventException(string eventType, int eventVersion)
    : Exception($"This consumer does not support {eventType} version {eventVersion}.");

public static class EventSerializer
{
    // Unknown fields are ignored, so producers can add optional ones. Missing or null required fields fail.
    private static readonly JsonSerializerOptions _options = new(JsonSerializerDefaults.Web) { RespectNullableAnnotations = true };

    public static byte[] Serialize(IntegrationEvent integrationEvent) =>
        JsonSerializer.SerializeToUtf8Bytes(integrationEvent, integrationEvent.GetType(), _options);

    /// <exception cref="InvalidEventException">The message is damaged.</exception>
    /// <exception cref="UnsupportedEventException">The type or version is unknown to this consumer.</exception>
    public static IntegrationEvent Deserialize(ReadOnlySpan<byte> json)
    {
        try
        {
            // Read the type and version first, because they decide the shape of everything else.
            var header = JsonSerializer.Deserialize<EventHeader>(json, _options)
                ?? throw new InvalidEventException("The message is null.");

            IntegrationEvent? integrationEvent = (header.EventType, header.EventVersion) switch
            {
                (GreetingCreatedIntegrationEvent.Type, GreetingCreatedIntegrationEvent.Version) =>
                    JsonSerializer.Deserialize<GreetingCreatedIntegrationEvent>(json, _options),
                (GreetingUpdatedIntegrationEvent.Type, GreetingUpdatedIntegrationEvent.Version) =>
                    JsonSerializer.Deserialize<GreetingUpdatedIntegrationEvent>(json, _options),
                (GreetingDeletedIntegrationEvent.Type, GreetingDeletedIntegrationEvent.Version) =>
                    JsonSerializer.Deserialize<GreetingDeletedIntegrationEvent>(json, _options),
                _ => throw new UnsupportedEventException(header.EventType, header.EventVersion),
            };

            return integrationEvent is { AggregateVersion: > 0 } && integrationEvent.EventId != Guid.Empty && integrationEvent.AggregateId != Guid.Empty
                ? integrationEvent
                : throw new InvalidEventException("The event has an empty ID or an invalid aggregate version.");
        }
        catch (JsonException exception)
        {
            throw new InvalidEventException("The message is not a valid event.", exception);
        }
    }

    private sealed record EventHeader
    {
        public required string EventType { get; init; }

        public required int EventVersion { get; init; }
    }
}
