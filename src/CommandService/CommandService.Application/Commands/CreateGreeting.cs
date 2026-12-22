using FluentValidation;
using HelloWorld.CommandService.Domain;
using MediatR;

namespace HelloWorld.CommandService.Application.Commands;

/// <param name="IdempotencyKey">Optional. Repeating a request with the same key returns the original result.</param>
public sealed record CreateGreetingCommand(string ActorId, string? Message, string? Language, string? IdempotencyKey = null) : IRequest<GreetingDetails>;

internal sealed class CreateGreetingValidator : AbstractValidator<CreateGreetingCommand>
{
    public const int MaxIdempotencyKeyLength = 100;

    public CreateGreetingValidator()
    {
        RuleFor(command => command.Message).ValidGreetingMessage();
        RuleFor(command => command.Language).ValidLanguageTag();
        RuleFor(command => command.IdempotencyKey)
            .NotEmpty()
            .MaximumLength(MaxIdempotencyKeyLength)
            .When(command => command.IdempotencyKey is not null)
            .OverridePropertyName("idempotencyKey");
    }
}

internal sealed class CreateGreetingHandler(
    IGreetingRepository greetings,
    IIdempotencyStore idempotency,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : IRequestHandler<CreateGreetingCommand, GreetingDetails>
{
    public async Task<GreetingDetails> Handle(CreateGreetingCommand command, CancellationToken cancellationToken)
    {
        var greeting = Greeting.Create(
            command.ActorId,
            GreetingMessage.Create(command.Message),
            LanguageTag.Create(command.Language),
            timeProvider.GetStorableUtcNow());
        var details = GreetingDetails.From(greeting);

        if (command.IdempotencyKey is not { } key)
        {
            greetings.Add(greeting);
            await unitOfWork.SaveChangesAsync(cancellationToken);

            return details;
        }

        if (await FindOriginalAsync(details, command.ActorId, key, cancellationToken) is { } original)
        {
            return original;
        }

        greetings.Add(greeting);
        idempotency.Add(new IdempotencyRecord(command.ActorId, key, details, greeting.CreatedAtUtc));

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);

            return details;
        }
        catch (Exception failure) when (failure is DuplicateGreetingException or DuplicateIdempotencyKeyException)
        {
            // A simultaneous request with the same key may have won. Either unique index can report
            // that first, so look for its result before treating this as a real duplicate.
            if (await FindOriginalAsync(details, command.ActorId, key, cancellationToken) is { } winner)
            {
                return winner;
            }

            throw;
        }
    }

    private async Task<GreetingDetails?> FindOriginalAsync(GreetingDetails requested, string ownerId, string key, CancellationToken cancellationToken)
    {
        var record = await idempotency.FindAsync(ownerId, key, cancellationToken);

        if (record is null)
        {
            return null;
        }

        return (record.Response.Message, record.Response.Language) == (requested.Message, requested.Language)
            ? record.Response
            : throw new IdempotencyKeyReusedException();
    }
}
