using System.Linq.Expressions;
using HelloWorld.ReadSide.Persistence;

namespace HelloWorld.ReadSide.QueryApi.Queries;

/// <param name="Version">Send this in <c>If-Match</c> to change the greeting.</param>
public sealed record GreetingResponse(
    Guid Id,
    string Message,
    string Language,
    int Version,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc)
{
    /// <summary>An expression, so the database returns only these columns.</summary>
    internal static readonly Expression<Func<GreetingView, GreetingResponse>> FromView = view =>
        new GreetingResponse(view.Id, view.Message, view.Language, view.Version, view.CreatedAtUtc, view.UpdatedAtUtc);
}
