using HelloWorld.CommandService.Application;
using HelloWorld.CommandService.Domain;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace HelloWorld.CommandService.Api;

/// <summary>Turns expected failures into problem details. Anything else stays an unexplained 500.</summary>
internal sealed class GreetingExceptionHandler(IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not GreetingException failure)
        {
            return false;
        }

        ProblemDetails problem = failure is InvalidGreetingException invalid
            ? new HttpValidationProblemDetails(invalid.Errors.ToDictionary())
            : new ProblemDetails { Detail = failure.Message };

        problem.Status = failure switch
        {
            InvalidGreetingException => StatusCodes.Status400BadRequest,
            GreetingOwnershipException => StatusCodes.Status403Forbidden,
            GreetingNotFoundException => StatusCodes.Status404NotFound,
            DuplicateGreetingException => StatusCodes.Status409Conflict,
            GreetingVersionConflictException => StatusCodes.Status412PreconditionFailed,
            IdempotencyKeyReusedException => StatusCodes.Status422UnprocessableEntity,
            _ => StatusCodes.Status500InternalServerError,
        };
        problem.Extensions["code"] = failure.Code;

        httpContext.Response.StatusCode = problem.Status.Value;

        return await problemDetails.TryWriteAsync(new ProblemDetailsContext { HttpContext = httpContext, ProblemDetails = problem });
    }
}
