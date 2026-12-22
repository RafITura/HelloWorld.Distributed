using HelloWorld.CommandService.Application;
using HelloWorld.CommandService.Application.Commands;
using HelloWorld.CommandService.Domain;
using Xunit;

namespace HelloWorld.CommandService.UnitTests.Application;

public sealed class CommandPipelineTests : IDisposable
{
    private readonly CommandPipeline _pipeline = new();

    [Fact]
    public async Task Create_update_and_delete_reach_their_handlers()
    {
        var created = await _pipeline.SendAsync(new CreateGreetingCommand("alice", "Hello", "en"));
        Assert.Equal(1, _pipeline.Stored?.Version);

        var updated = await _pipeline.SendAsync(new UpdateGreetingCommand(created.Id, "alice", 1, "Goodbye", "en"));
        Assert.Equal(("Goodbye", 2), (updated.Message, updated.Version));

        await _pipeline.SendAsync(new DeleteGreetingCommand(created.Id, "alice", 2));
        Assert.Null(_pipeline.Stored);
    }

    [Fact]
    public async Task Invalid_commands_report_every_field_and_never_reach_storage()
    {
        var create = await Assert.ThrowsAsync<InvalidGreetingException>(() =>
            _pipeline.SendAsync(new CreateGreetingCommand("alice", "", "english")));
        var update = await Assert.ThrowsAsync<InvalidGreetingException>(() =>
            _pipeline.SendAsync(new UpdateGreetingCommand(Guid.NewGuid(), "alice", 1, "", "english")));

        Assert.Equal(["language", "message"], create.Errors.Keys.Order());
        Assert.Equal(["language", "message"], update.Errors.Keys.Order());
        Assert.Equal(0, _pipeline.StorageCalls);
    }

    [Fact]
    public async Task Rejected_changes_are_not_saved()
    {
        var created = await _pipeline.SendAsync(new CreateGreetingCommand("alice", "Hello", "en"));

        await Assert.ThrowsAsync<GreetingNotFoundException>(() =>
            _pipeline.SendAsync(new DeleteGreetingCommand(Guid.NewGuid(), "alice", 1)));
        await Assert.ThrowsAsync<GreetingOwnershipException>(() =>
            _pipeline.SendAsync(new DeleteGreetingCommand(created.Id, "bob", 1)));
        await Assert.ThrowsAsync<GreetingVersionConflictException>(() =>
            _pipeline.SendAsync(new UpdateGreetingCommand(created.Id, "alice", 7, "Goodbye", "en")));

        Assert.Equal(("Hello", 1), (_pipeline.Stored?.Message.Value, _pipeline.Stored?.Version));
    }

    [Fact]
    public async Task Logs_outcomes_without_user_content()
    {
        await _pipeline.SendAsync(new CreateGreetingCommand("alice", "Secret text", "en"));
        await Assert.ThrowsAsync<InvalidGreetingException>(() =>
            _pipeline.SendAsync(new CreateGreetingCommand("alice", "Secret text", "bad-language-tag")));

        Assert.Collection(
            _pipeline.LogMessages,
            message => Assert.StartsWith("CreateGreetingCommand succeeded", message, StringComparison.Ordinal),
            message => Assert.StartsWith("CreateGreetingCommand rejected with greeting.invalid", message, StringComparison.Ordinal));
        Assert.DoesNotContain(_pipeline.LogMessages, message => message.Contains("Secret", StringComparison.Ordinal));
        Assert.DoesNotContain(_pipeline.LogMessages, message => message.Contains("alice", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Unexpected_failures_pass_through_unchanged()
    {
        _pipeline.StorageFailure = new TimeoutException();

        var failure = await Assert.ThrowsAsync<TimeoutException>(() =>
            _pipeline.SendAsync(new CreateGreetingCommand("alice", "Hello", "en")));

        Assert.Same(_pipeline.StorageFailure, failure);
        Assert.Empty(_pipeline.LogMessages);
    }

    public void Dispose() => _pipeline.Dispose();
}
