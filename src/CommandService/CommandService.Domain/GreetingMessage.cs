using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace HelloWorld.CommandService.Domain;

/// <summary>Greeting text that is trimmed, normalized and within the allowed length.</summary>
public sealed record GreetingMessage
{
    public const string Field = "message";
    public const int MaxLength = 280;

    private GreetingMessage(string value) => Value = value;

    public string Value { get; }

    public static GreetingMessage Create(string? input) =>
        TryCreate(input, out var message, out var error) ? message : throw new InvalidGreetingException(Field, error);

    public static bool TryCreate(string? input, [NotNullWhen(true)] out GreetingMessage? message, [NotNullWhen(false)] out string? error)
    {
        message = null;
        error = null;

        if (string.IsNullOrWhiteSpace(input))
        {
            error = "Message is required.";
            return false;
        }

        // The same visible text can have several Unicode encodings. Normalizing makes them equal,
        // so the uniqueness rule cannot be bypassed by accident.
        var value = input.Trim().Normalize(NormalizationForm.FormC);

        // PostgreSQL text cannot store NUL, and no control character belongs in a greeting.
        if (value.Any(char.IsControl))
        {
            error = "Message cannot contain control characters.";
            return false;
        }

        // Count code points, as PostgreSQL does. string.Length counts most emoji as two.
        if (value.EnumerateRunes().Count() > MaxLength)
        {
            error = $"Message cannot exceed {MaxLength} characters.";
            return false;
        }

        message = new GreetingMessage(value);
        return true;
    }

    public override string ToString() => Value;
}
