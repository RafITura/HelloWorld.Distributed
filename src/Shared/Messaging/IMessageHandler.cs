using HelloWorld.Contracts;

namespace HelloWorld.Messaging;

/// <summary>
/// Processes one event. Delivery is at least once, so handling the same event twice must have the same
/// effect as handling it once.
/// </summary>
public interface IMessageHandler
{
    Task HandleAsync(IntegrationEvent integrationEvent, CancellationToken cancellationToken);
}
