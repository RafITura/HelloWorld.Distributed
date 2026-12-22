using FluentValidation;
using HelloWorld.CommandService.Domain;
using MediatR;

namespace HelloWorld.CommandService.Application.Commands;

public sealed record UpdateGreetingCommand(Guid Id, string ActorId, int ExpectedVersion, string? Message, string? Language) : IRequest<GreetingDetails>;

internal sealed class UpdateGreetingValidator : AbstractValidator<UpdateGreetingCommand>
{
    public UpdateGreetingValidator()
    {
        RuleFor(command => command.Message).ValidGreetingMessage();
        RuleFor(command => command.Language).ValidLanguageTag();
    }
}

internal sealed class UpdateGreetingHandler(IGreetingRepository greetings, IUnitOfWork unitOfWork, TimeProvider timeProvider)
    : IRequestHandler<UpdateGreetingCommand, GreetingDetails>
{
    public async Task<GreetingDetails> Handle(UpdateGreetingCommand command, CancellationToken cancellationToken)
    {
        var greeting = await greetings.FindAsync(command.Id, cancellationToken)
            ?? throw new GreetingNotFoundException(command.Id);

        greeting.Edit(
            command.ActorId,
            command.ExpectedVersion,
            GreetingMessage.Create(command.Message),
            LanguageTag.Create(command.Language),
            timeProvider.GetStorableUtcNow());

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return GreetingDetails.From(greeting);
    }
}
