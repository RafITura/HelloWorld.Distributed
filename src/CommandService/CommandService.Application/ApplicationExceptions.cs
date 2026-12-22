using HelloWorld.CommandService.Domain;

namespace HelloWorld.CommandService.Application;

public sealed class GreetingNotFoundException(Guid id)
    : GreetingException("greeting.not_found", $"Greeting {id} does not exist.");

public sealed class DuplicateGreetingException()
    : GreetingException("greeting.duplicate", "You already have this message in this language.");
