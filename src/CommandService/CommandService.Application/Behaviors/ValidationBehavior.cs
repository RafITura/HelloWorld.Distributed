using FluentValidation;
using HelloWorld.CommandService.Domain;
using MediatR;

namespace HelloWorld.CommandService.Application.Behaviors;

/// <summary>Reports every invalid field at once and stops the request before its handler runs.</summary>
internal sealed class ValidationBehavior<TRequest, TResponse>(IEnumerable<IValidator<TRequest>> validators)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        foreach (var validator in validators)
        {
            var result = await validator.ValidateAsync(request, cancellationToken);

            if (!result.IsValid)
            {
                throw new InvalidGreetingException(result.ToDictionary().AsReadOnly());
            }
        }

        return await next(cancellationToken);
    }
}
