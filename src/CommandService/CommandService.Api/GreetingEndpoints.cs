using System.Security.Claims;
using HelloWorld.CommandService.Application;
using HelloWorld.CommandService.Application.Commands;
using HelloWorld.ServiceDefaults;
using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace HelloWorld.CommandService.Api;

internal sealed record GreetingRequest(string? Message, string? Language);

internal static class GreetingEndpoints
{
    private const string BasePath = "/api/v1/greetings";

    public static void MapGreetingEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup(BasePath)
            .WithTags("Greetings")
            .RequireAuthorization(Scopes.Write)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapPost("/", CreateAsync)
            .WithName("CreateGreeting")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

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

    private static async Task<Created<GreetingDetails>> CreateAsync(
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        GreetingRequest body,
        ClaimsPrincipal user,
        HttpResponse response,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var greeting = await sender.Send(new CreateGreetingCommand(user.GetActorId(), body.Message, body.Language, idempotencyKey), cancellationToken);
        EntityVersion.WriteETag(response, greeting.Version);

        return TypedResults.Created($"{BasePath}/{greeting.Id}", greeting);
    }

    private static async Task<Results<Ok<GreetingDetails>, ProblemHttpResult>> UpdateAsync(
        Guid id,
        [FromHeader(Name = "If-Match")] string? ifMatch,
        GreetingRequest body,
        ClaimsPrincipal user,
        HttpResponse response,
        ISender sender,
        CancellationToken cancellationToken)
    {
        if (EntityVersion.ReadIfMatch(ifMatch, out var version) is { } problem)
        {
            return problem;
        }

        var greeting = await sender.Send(new UpdateGreetingCommand(id, user.GetActorId(), version, body.Message, body.Language), cancellationToken);
        EntityVersion.WriteETag(response, greeting.Version);

        return TypedResults.Ok(greeting);
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAsync(
        Guid id,
        [FromHeader(Name = "If-Match")] string? ifMatch,
        ClaimsPrincipal user,
        ISender sender,
        CancellationToken cancellationToken)
    {
        if (EntityVersion.ReadIfMatch(ifMatch, out var version) is { } problem)
        {
            return problem;
        }

        await sender.Send(new DeleteGreetingCommand(id, user.GetActorId(), version), cancellationToken);

        return TypedResults.NoContent();
    }
}
