using System.Text;

namespace HelloWorld.CommandService.Domain;

/// <summary>Greeting text that is trimmed, normalized and within the allowed length.</summary>
public sealed record GreetingMessage
{
    public const int MaxLength = 280;

    private GreetingMessage(string value) => Value = value;

    public string Value { get; }

    public static GreetingMessage Create(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            throw Invalid("Message is required.");
        }

        // The same visible text can have several Unicode encodings. Normalizing makes them equal,
        // so the uniqueness rule cannot be bypassed by accident.
        var value = input.Trim().Normalize(NormalizationForm.FormC);

        // PostgreSQL text cannot store NUL, and no control character belongs in a greeting.
        if (value.Any(char.IsControl))
        {
            throw Invalid("Message cannot contain control characters.");
        }

        // Count code points, as PostgreSQL does. string.Length counts most emoji as two.
        if (value.EnumerateRunes().Count() > MaxLength)
        {
            throw Invalid($"Message cannot exceed {MaxLength} characters.");
        }

        return new GreetingMessage(value);
    }

    public override string ToString() => Value;

    private static InvalidGreetingException Invalid(string message) => new("message", message);
}
