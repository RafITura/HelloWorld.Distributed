namespace HelloWorld.CommandService.Application;

/// <summary>Links events to the request that caused them.</summary>
public interface IRequestContext
{
    string CorrelationId { get; }

    string CausationId { get; }
}
