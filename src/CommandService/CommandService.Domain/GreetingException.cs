namespace HelloWorld.CommandService.Domain;

/// <summary>An expected failure that the caller can understand and act on.</summary>
/// <param name="code">A stable identifier that clients can rely on, unlike the message text.</param>
public abstract class GreetingException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

/// <param name="errors">Every problem found, grouped by field.</param>
public sealed class InvalidGreetingException(IReadOnlyDictionary<string, string[]> errors)
    : GreetingException("greeting.invalid", "The greeting is invalid.")
{
    public InvalidGreetingException(string field, string error)
        : this(new Dictionary<string, string[]> { [field] = [error] })
    {
    }

    public IReadOnlyDictionary<string, string[]> Errors { get; } = errors;
}

public sealed class GreetingOwnershipException()
    : GreetingException("greeting.not_owner", "Only the owner can change this greeting.");

public sealed class GreetingVersionConflictException(int expectedVersion)
    : GreetingException("greeting.version_conflict", $"The greeting is no longer at version {expectedVersion}. Read it again and retry.");
