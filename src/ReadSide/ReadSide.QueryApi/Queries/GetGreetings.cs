using System.Linq.Expressions;
using FluentValidation;
using HelloWorld.ReadSide.Persistence;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HelloWorld.ReadSide.QueryApi.Queries;

/// <param name="CreatedFrom">Inclusive.</param>
/// <param name="CreatedTo">Exclusive, so adjoining ranges never overlap.</param>
internal sealed record GetGreetingsQuery(
    string? Language,
    DateTimeOffset? CreatedFrom,
    DateTimeOffset? CreatedTo,
    string Sort,
    int PageSize,
    string? Cursor) : IRequest<GreetingPage>;

/// <param name="NextCursor">Null on the last page.</param>
public sealed record GreetingPage(IReadOnlyList<GreetingResponse> Items, string? NextCursor);

internal static class GreetingSort
{
    public const string Newest = "-createdAt";
    public const string Oldest = "createdAt";
    public const string RecentlyUpdated = "-updatedAt";
    public const string LeastRecentlyUpdated = "updatedAt";

    public static readonly string[] All = [Newest, Oldest, RecentlyUpdated, LeastRecentlyUpdated];
}

internal sealed class GetGreetingsValidator : AbstractValidator<GetGreetingsQuery>
{
    private const int MaxPageSize = 100;

    public GetGreetingsValidator()
    {
        RuleFor(query => query.PageSize)
            .InclusiveBetween(1, MaxPageSize)
            .OverridePropertyName("pageSize");

        RuleFor(query => query.Sort)
            .Must(sort => GreetingSort.All.Contains(sort))
            .WithMessage($"Sort must be one of: {string.Join(", ", GreetingSort.All)}.")
            .OverridePropertyName("sort");

        RuleFor(query => query.Language)
            .Matches(@"\A[A-Za-z0-9-]{2,12}\z")
            .WithMessage("Language must be a tag such as 'en' or 'en-GB'.")
            .OverridePropertyName("language");

        RuleFor(query => query.CreatedTo)
            .GreaterThan(query => query.CreatedFrom)
            .When(query => query.CreatedFrom is not null && query.CreatedTo is not null)
            .WithMessage("createdTo must be later than createdFrom.")
            .OverridePropertyName("createdTo");

        // A cursor from another sort order would silently skip or repeat greetings.
        RuleFor(query => query.Cursor)
            .Must((query, cursor) => PageCursor.TryDecode(cursor!, out var decoded) && decoded.Sort == query.Sort)
            .When(query => query.Cursor is not null)
            .WithMessage("Cursor must be the nextCursor of a page with the same sort.")
            .OverridePropertyName("cursor");
    }
}

/// <summary>
/// Pages by position instead of by row number. Every page costs the same, and greetings created while a
/// client is paging do not shift the rest and cause repeats.
/// </summary>
internal sealed class GetGreetingsHandler(ReadDbContext context) : IRequestHandler<GetGreetingsQuery, GreetingPage>
{
    public async Task<GreetingPage> Handle(GetGreetingsQuery query, CancellationToken cancellationToken)
    {
        var greetings = Filter(context.Greetings, query);
        var cursor = query.Cursor is not null && PageCursor.TryDecode(query.Cursor, out var decoded) ? decoded : null;

        greetings = query.Sort switch
        {
            GreetingSort.Newest => After(greetings, cursor).OrderByDescending(view => view.CreatedAtUtc).ThenByDescending(view => view.Id),
            GreetingSort.Oldest => After(greetings, cursor).OrderBy(view => view.CreatedAtUtc).ThenBy(view => view.Id),
            GreetingSort.RecentlyUpdated => After(greetings, cursor).OrderByDescending(view => view.UpdatedAtUtc).ThenByDescending(view => view.Id),
            _ => After(greetings, cursor).OrderBy(view => view.UpdatedAtUtc).ThenBy(view => view.Id),
        };

        // One extra row shows whether another page exists, without counting the whole table.
        var items = await greetings.Take(query.PageSize + 1).Select(GreetingResponse.FromView).ToListAsync(cancellationToken);

        if (items.Count <= query.PageSize)
        {
            return new GreetingPage(items, NextCursor: null);
        }

        items.RemoveAt(query.PageSize);
        var last = items[^1];
        var sortsByCreation = query.Sort is GreetingSort.Newest or GreetingSort.Oldest;

        return new GreetingPage(items, new PageCursor(query.Sort, sortsByCreation ? last.CreatedAtUtc : last.UpdatedAtUtc, last.Id).Encode());
    }

    private static IQueryable<GreetingView> Filter(IQueryable<GreetingView> greetings, GetGreetingsQuery query)
    {
        if (query.Language is not null)
        {
            var language = ToConventionalCase(query.Language);
            greetings = greetings.Where(view => view.Language == language);
        }

        if (query.CreatedFrom?.ToUniversalTime() is { } from)
        {
            greetings = greetings.Where(view => view.CreatedAtUtc >= from);
        }

        if (query.CreatedTo?.ToUniversalTime() is { } to)
        {
            greetings = greetings.Where(view => view.CreatedAtUtc < to);
        }

        return greetings;
    }

    // Compares (time, id) as one value, which lets PostgreSQL jump straight to the position in the index.
    private static IQueryable<GreetingView> After(IQueryable<GreetingView> greetings, PageCursor? cursor)
    {
        if (cursor is null)
        {
            return greetings;
        }

        var (sort, time, id) = cursor;
        Expression<Func<GreetingView, bool>> isAfter = sort switch
        {
            GreetingSort.Newest => view => EF.Functions.LessThan(ValueTuple.Create(view.CreatedAtUtc, view.Id), ValueTuple.Create(time, id)),
            GreetingSort.Oldest => view => EF.Functions.GreaterThan(ValueTuple.Create(view.CreatedAtUtc, view.Id), ValueTuple.Create(time, id)),
            GreetingSort.RecentlyUpdated => view => EF.Functions.LessThan(ValueTuple.Create(view.UpdatedAtUtc, view.Id), ValueTuple.Create(time, id)),
            _ => view => EF.Functions.GreaterThan(ValueTuple.Create(view.UpdatedAtUtc, view.Id), ValueTuple.Create(time, id)),
        };

        return greetings.Where(isAfter);
    }

    // Language tags ignore case, but are stored in their conventional one: en-GB, zh-Hant-TW.
    private static string ToConventionalCase(string tag) =>
        string.Join('-', tag.Trim().Split('-').Select((part, index) => (index, part.Length) switch
        {
            (0, _) => part.ToLowerInvariant(),
            (_, 4) => char.ToUpperInvariant(part[0]) + part[1..].ToLowerInvariant(),
            _ => part.ToUpperInvariant(),
        }));
}
