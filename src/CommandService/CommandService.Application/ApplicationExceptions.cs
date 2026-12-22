using HelloWorld.CommandService.Domain;

namespace HelloWorld.CommandService.Application;

public sealed class GreetingNotFoundException(Guid id)
    : GreetingException("greeting.not_found", $"Greeting {id} does not exist.");

public sealed class DuplicateGreetingException()
    : GreetingException("greeting.duplicate", "You already have this message in this language.");

public sealed class IdempotencyKeyReusedException()
    : GreetingException("idempotency.key_reused", "This Idempotency-Key was already used for a different greeting.");

/// <summary>Signals a lost race for a key. The handler resolves it, so callers never see it.</summary>
public sealed class DuplicateIdempotencyKeyException : Exception;
