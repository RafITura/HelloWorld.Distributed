using HelloWorld.ReadSide.Persistence;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HelloWorld.ReadSide.QueryApi.Queries;

internal sealed record GetGreetingByIdQuery(Guid Id) : IRequest<GreetingResponse?>;

internal sealed class GetGreetingByIdHandler(ReadDbContext context) : IRequestHandler<GetGreetingByIdQuery, GreetingResponse?>
{
    public Task<GreetingResponse?> Handle(GetGreetingByIdQuery query, CancellationToken cancellationToken) =>
        context.Greetings
            .Where(view => view.Id == query.Id)
            .Select(GreetingResponse.FromView)
            .SingleOrDefaultAsync(cancellationToken);
}
