using FluentValidation;
using HelloWorld.CommandService.Domain;
using MediatR;

namespace HelloWorld.CommandService.Application.Commands;

public sealed record CreateGreetingCommand(string ActorId, string? Message, string? Language) : IRequest<GreetingDetails>;

internal sealed class CreateGreetingValidator : AbstractValidator<CreateGreetingCommand>
{
    public CreateGreetingValidator()
    {
        RuleFor(command => command.Message).ValidGreetingMessage();
        RuleFor(command => command.Language).ValidLanguageTag();
    }
}

internal sealed class CreateGreetingHandler(IGreetingRepository repository, TimeProvider timeProvider)
    : IRequestHandler<CreateGreetingCommand, GreetingDetails>
{
    public async Task<GreetingDetails> Handle(CreateGreetingCommand command, CancellationToken cancellationToken)
    {
        var greeting = Greeting.Create(
            command.ActorId,
            GreetingMessage.Create(command.Message),
            LanguageTag.Create(command.Language),
            timeProvider.GetUtcNow());

        await repository.AddAsync(greeting, cancellationToken);

        return GreetingDetails.From(greeting);
    }
}
