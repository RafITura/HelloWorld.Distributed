using MediatR;

namespace HelloWorld.CommandService.Application.Commands;

public sealed record DeleteGreetingCommand(Guid Id, string ActorId, int ExpectedVersion) : IRequest;

internal sealed class DeleteGreetingHandler(IGreetingRepository greetings, IUnitOfWork unitOfWork) : IRequestHandler<DeleteGreetingCommand>
{
    public async Task Handle(DeleteGreetingCommand command, CancellationToken cancellationToken)
    {
        var greeting = await greetings.FindAsync(command.Id, cancellationToken)
            ?? throw new GreetingNotFoundException(command.Id);

        greeting.EnsureCanBeChanged(command.ActorId, command.ExpectedVersion);

        greetings.Remove(greeting);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
