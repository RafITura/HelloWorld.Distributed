using System.Security.Claims;
using HelloWorld.CommandService.Application;
using HelloWorld.CommandService.Domain;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace HelloWorld.CommandService.Api;

internal sealed record GreetingRequest(string? Message, string? Language);

internal sealed record GreetingResponse(Guid Id, string Message, string Language, int Version, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc)
{
    public static GreetingResponse From(Greeting greeting) => new(
        greeting.Id,
        greeting.Message.Value,
        greeting.Language.Value,
        greeting.Version,
        greeting.CreatedAtUtc,
        greeting.UpdatedAtUtc);
}

internal static class GreetingEndpoints
{
    private const string BasePath = "/api/v1/greetings";

    public static void MapGreetingEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup(BasePath)
            .WithTags("Greetings")
            .RequireAuthorization(Authorization.WritePolicy)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapPost("/", CreateAsync)
            .WithName("CreateGreeting")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPut("/{id:guid}", UpdateAsync)
            .WithName("UpdateGreeting")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);

        group.MapDelete("/{id:guid}", DeleteAsync)
            .WithName("DeleteGreeting")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);
    }

    private static async Task<Created<GreetingResponse>> CreateAsync(
        GreetingRequest body, ClaimsPrincipal user, HttpResponse response, GreetingService service, CancellationToken cancellationToken)
    {
        var greeting = await service.CreateAsync(user.GetActorId(), body.Message, body.Language, cancellationToken);
        EntityVersion.WriteETag(response, greeting.Version);

        return TypedResults.Created($"{BasePath}/{greeting.Id}", GreetingResponse.From(greeting));
    }

    private static async Task<Results<Ok<GreetingResponse>, ProblemHttpResult>> UpdateAsync(
        Guid id,
        [FromHeader(Name = "If-Match")] string? ifMatch,
        GreetingRequest body,
        ClaimsPrincipal user,
        HttpResponse response,
        GreetingService service,
        CancellationToken cancellationToken)
    {
        if (EntityVersion.ReadIfMatch(ifMatch, out var version) is { } problem)
        {
            return problem;
        }

        var greeting = await service.UpdateAsync(id, user.GetActorId(), version, body.Message, body.Language, cancellationToken);
        EntityVersion.WriteETag(response, greeting.Version);

        return TypedResults.Ok(GreetingResponse.From(greeting));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAsync(
        Guid id,
        [FromHeader(Name = "If-Match")] string? ifMatch,
        ClaimsPrincipal user,
        GreetingService service,
        CancellationToken cancellationToken)
    {
        if (EntityVersion.ReadIfMatch(ifMatch, out var version) is { } problem)
        {
            return problem;
        }

        await service.DeleteAsync(id, user.GetActorId(), version, cancellationToken);

        return TypedResults.NoContent();
    }
}
