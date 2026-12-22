using FluentValidation;
using HelloWorld.ReadSide.Persistence;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HelloWorld.ReadSide.QueryApi.Queries;

/// <param name="Days">How many days to include in the daily counts, ending today.</param>
internal sealed record GetGreetingStatisticsQuery(int Days) : IRequest<GreetingStatistics>;

public sealed record GreetingStatistics(long Total, IReadOnlyList<LanguageCount> ByLanguage, IReadOnlyList<DayCount> ByDay);

public sealed record LanguageCount(string Language, long Count);

/// <param name="Day">A UTC day. Days without greetings are left out.</param>
public sealed record DayCount(DateOnly Day, long Count);

internal sealed class GetGreetingStatisticsValidator : AbstractValidator<GetGreetingStatisticsQuery>
{
    public GetGreetingStatisticsValidator() =>
        RuleFor(query => query.Days).InclusiveBetween(1, 366).OverridePropertyName("days");
}

/// <summary>
/// Counts existing greetings on request. Stored counters would be faster, but every duplicate or late
/// event could make them wrong. Add them only when measurements show that counting is too slow.
/// </summary>
internal sealed class GetGreetingStatisticsHandler(ReadDbContext context, TimeProvider timeProvider)
    : IRequestHandler<GetGreetingStatisticsQuery, GreetingStatistics>
{
    // Users choose the language tags, so their number has no natural limit.
    private const int MaxLanguages = 50;

    public async Task<GreetingStatistics> Handle(GetGreetingStatisticsQuery query, CancellationToken cancellationToken)
    {
        var today = new DateTimeOffset(timeProvider.GetUtcNow().UtcDateTime.Date, TimeSpan.Zero);
        var firstDay = today.AddDays(1 - query.Days);

        var total = await context.Greetings.LongCountAsync(cancellationToken);

        var byLanguage = await context.Greetings
            .GroupBy(view => view.Language)
            .Select(group => new { Language = group.Key, Count = group.LongCount() })
            .OrderByDescending(group => group.Count)
            .ThenBy(group => group.Language)
            .Take(MaxLanguages)
            .ToListAsync(cancellationToken);

        var byDay = await context.Greetings
            .Where(view => view.CreatedAtUtc >= firstDay)
            .GroupBy(view => DateOnly.FromDateTime(view.CreatedAtUtc.UtcDateTime))
            .Select(group => new { Day = group.Key, Count = group.LongCount() })
            .OrderBy(group => group.Day)
            .ToListAsync(cancellationToken);

        return new GreetingStatistics(
            total,
            [.. byLanguage.Select(group => new LanguageCount(group.Language, group.Count))],
            [.. byDay.Select(group => new DayCount(group.Day, group.Count))]);
    }
}
