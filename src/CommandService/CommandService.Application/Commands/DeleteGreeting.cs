using MediatR;

namespace HelloWorld.CommandService.Application.Commands;

public sealed record DeleteGreetingCommand(Guid Id, string ActorId, int ExpectedVersion) : IRequest;

internal sealed class DeleteGreetingHandler(IGreetingRepository repository) : IRequestHandler<DeleteGreetingCommand>
{
    public async Task Handle(DeleteGreetingCommand command, CancellationToken cancellationToken)
    {
        var greeting = await repository.FindAsync(command.Id, cancellationToken)
            ?? throw new GreetingNotFoundException(command.Id);

        greeting.EnsureCanBeChanged(command.ActorId, command.ExpectedVersion);

        await repository.DeleteAsync(command.Id, command.ExpectedVersion, cancellationToken);
    }
}
