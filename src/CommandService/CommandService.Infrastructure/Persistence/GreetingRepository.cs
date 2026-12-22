using HelloWorld.CommandService.Application;
using HelloWorld.CommandService.Domain;
using Microsoft.EntityFrameworkCore;

namespace HelloWorld.CommandService.Infrastructure.Persistence;

internal sealed class GreetingRepository(CommandDbContext context) : IGreetingRepository
{
    public Task<Greeting?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        context.Greetings.SingleOrDefaultAsync(greeting => greeting.Id == id, cancellationToken);

    public void Add(Greeting greeting) => context.Greetings.Add(greeting);

    public void Remove(Greeting greeting) => context.Greetings.Remove(greeting);
}
