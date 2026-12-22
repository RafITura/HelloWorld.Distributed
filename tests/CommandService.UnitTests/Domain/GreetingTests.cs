using HelloWorld.CommandService.Domain;
using Xunit;

namespace HelloWorld.CommandService.UnitTests.Domain;

public sealed class GreetingTests
{
    private static readonly DateTimeOffset _created = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly GreetingMessage _hello = GreetingMessage.Create("Hello");
    private static readonly GreetingMessage _goodbye = GreetingMessage.Create("Goodbye");
    private static readonly LanguageTag _english = LanguageTag.Create("en");

    [Fact]
    public void Starts_at_version_one()
    {
        var greeting = Greeting.Create("alice", _hello, _english, _created);

        Assert.Equal(1, greeting.Version);
        Assert.Equal(_created, greeting.CreatedAtUtc);
        Assert.Equal(_created, greeting.UpdatedAtUtc);
    }

    [Fact]
    public void Editing_increments_the_version_and_keeps_the_creation_time()
    {
        var greeting = Greeting.Create("alice", _hello, _english, _created);

        greeting.Edit("alice", expectedVersion: 1, _goodbye, _english, _created.AddHours(1));

        Assert.Equal(2, greeting.Version);
        Assert.Equal(_goodbye, greeting.Message);
        Assert.Equal(_created, greeting.CreatedAtUtc);
        Assert.Equal(_created.AddHours(1), greeting.UpdatedAtUtc);
    }

    [Fact]
    public void Rejected_edits_change_nothing()
    {
        var greeting = Greeting.Create("alice", _hello, _english, _created);

        Assert.Throws<GreetingOwnershipException>(() => greeting.Edit("bob", 1, _goodbye, _english, _created));
        Assert.Throws<GreetingVersionConflictException>(() => greeting.Edit("alice", 2, _goodbye, _english, _created));

        Assert.Equal(1, greeting.Version);
        Assert.Equal(_hello, greeting.Message);
    }

    [Fact]
    public void Every_change_records_an_event_with_its_version()
    {
        var greeting = Greeting.Create("alice", _hello, _english, _created);
        greeting.Edit("alice", 1, _goodbye, _english, _created.AddHours(1));
        greeting.Delete("alice", 2, _created.AddHours(2));

        Assert.Equal(
            [
                new GreetingCreated(greeting.Id, "alice", 1, _hello, _english, _created),
                new GreetingUpdated(greeting.Id, "alice", 2, _goodbye, _english, _created, _created.AddHours(1)),
                new GreetingDeleted(greeting.Id, "alice", 3, _created.AddHours(2)),
            ],
            greeting.Events);
    }

    [Fact]
    public void Rejected_changes_record_nothing()
    {
        var greeting = Greeting.Create("alice", _hello, _english, _created);

        Assert.Throws<GreetingOwnershipException>(() => greeting.Delete("bob", 1, _created));

        Assert.Single(greeting.Events);
    }
}
