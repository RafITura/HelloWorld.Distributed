namespace HelloWorld.CommandService.Domain;

/// <summary>An expected failure that the caller can understand and act on.</summary>
/// <param name="code">A stable identifier that clients can rely on, unlike the message text.</param>
public abstract class GreetingException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

public sealed class InvalidGreetingException(string field, string message)
    : GreetingException("greeting.invalid", message)
{
    public string Field { get; } = field;
}

public sealed class GreetingOwnershipException()
    : GreetingException("greeting.not_owner", "Only the owner can change this greeting.");

public sealed class GreetingVersionConflictException(int expectedVersion)
    : GreetingException("greeting.version_conflict", $"The greeting is no longer at version {expectedVersion}. Read it again and retry.");
