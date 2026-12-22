using HelloWorld.CommandService.Application;
using HelloWorld.CommandService.Infrastructure;
using HelloWorld.CommandService.IntegrationTests.Api;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HelloWorld.CommandService.IntegrationTests.Persistence;

public sealed class CommandDatabaseTests(CommandApiFactory factory)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Migrations_match_the_model() =>
        Assert.False(await factory.QueryAsync(context => Task.FromResult(context.Database.HasPendingModelChanges())));

    [Fact]
    public async Task Stored_values_equal_the_create_response()
    {
        // The longest text allowed, in characters that take four bytes each.
        var message = string.Concat(Enumerable.Repeat("👋", 280));
        var created = await factory.CreateUserClient().CreateGreetingAsync(message);

        var stored = await factory.QueryAsync(context => context.Greetings.SingleAsync(greeting => greeting.Id == created.Id, Cancellation));

        Assert.Equal(
            created,
            new GreetingDto(stored.Id, stored.Message.Value, stored.Language.Value, stored.Version, stored.CreatedAtUtc, stored.UpdatedAtUtc));
    }

    [Fact]
    public async Task Cleanup_deletes_only_expired_idempotency_records()
    {
        var owner = Guid.NewGuid().ToString();
        var now = DateTimeOffset.UtcNow;
        var response = new GreetingDetails(Guid.NewGuid(), "Hello", "en", 1, now, now);

        await factory.QueryAsync(context =>
        {
            context.IdempotencyRecords.Add(new IdempotencyRecord(owner, "expired", response, now.AddHours(-25)));
            context.IdempotencyRecords.Add(new IdempotencyRecord(owner, "recent", response, now.AddHours(-23)));

            return context.SaveChangesAsync(Cancellation);
        });

        await factory.Services.GetRequiredService<IdempotencyCleanup>().DeleteExpiredAsync(Cancellation);

        var remaining = await factory.QueryAsync(context => context.IdempotencyRecords
            .Where(record => record.OwnerId == owner)
            .Select(record => record.Key)
            .ToListAsync(Cancellation));
        Assert.Equal(["recent"], remaining);
    }
}
