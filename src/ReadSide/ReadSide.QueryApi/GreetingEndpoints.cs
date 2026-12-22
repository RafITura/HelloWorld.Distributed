using System.Globalization;
using HelloWorld.ReadSide.QueryApi.Queries;
using HelloWorld.ServiceDefaults;
using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;

namespace HelloWorld.ReadSide.QueryApi;

internal static class GreetingEndpoints
{
    public static void MapGreetingEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/greetings")
            .WithTags("Greetings")
            .RequireAuthorization(Scopes.Read)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapGet("/{id:guid}", GetByIdAsync).WithName("GetGreetingById").ProducesProblem(StatusCodes.Status404NotFound);
        group.MapGet("/", GetPageAsync).WithName("GetGreetings").ProducesValidationProblem();
        group.MapGet("/statistics", GetStatisticsAsync).WithName("GetGreetingStatistics").ProducesValidationProblem();
    }

    private static async Task<Results<Ok<GreetingResponse>, ProblemHttpResult>> GetByIdAsync(
        Guid id,
        HttpResponse response,
        ISender sender,
        CancellationToken cancellationToken)
    {
        if (await sender.Send(new GetGreetingByIdQuery(id), cancellationToken) is not { } greeting)
        {
            // The client cannot tell a missing greeting from a very new one, so the message says so.
            return TypedResults.Problem(
                "The greeting does not exist, or was created moments ago and is not readable yet.",
                statusCode: StatusCodes.Status404NotFound,
                extensions: new Dictionary<string, object?> { ["code"] = "greeting_not_found" });
        }

        response.Headers.ETag = $"\"{greeting.Version.ToString(CultureInfo.InvariantCulture)}\"";

        return TypedResults.Ok(greeting);
    }

    private static async Task<Ok<GreetingPage>> GetPageAsync(
        ISender sender,
        CancellationToken cancellationToken,
        string? language = null,
        DateTimeOffset? createdFrom = null,
        DateTimeOffset? createdTo = null,
        string sort = GreetingSort.Newest,
        int pageSize = 20,
        string? cursor = null) =>
        TypedResults.Ok(await sender.Send(new GetGreetingsQuery(language, createdFrom, createdTo, sort, pageSize, cursor), cancellationToken));

    private static async Task<Ok<GreetingStatistics>> GetStatisticsAsync(ISender sender, CancellationToken cancellationToken, int days = 30) =>
        TypedResults.Ok(await sender.Send(new GetGreetingStatisticsQuery(days), cancellationToken));
}
