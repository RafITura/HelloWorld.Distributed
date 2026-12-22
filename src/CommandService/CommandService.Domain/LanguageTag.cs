using System.Globalization;
using System.Text.RegularExpressions;

namespace HelloWorld.CommandService.Domain;

/// <summary>
/// A language tag in its conventional casing, such as <c>en</c>, <c>en-GB</c> or <c>zh-Hant-TW</c>.
/// Only the format is checked, not whether the language is registered.
/// </summary>
public sealed partial record LanguageTag
{
    private LanguageTag(string value) => Value = value;

    public string Value { get; }

    public static LanguageTag Create(string? input)
    {
        var match = Format().Match(input?.Trim() ?? string.Empty);

        if (!match.Success)
        {
            throw new InvalidGreetingException("language", "Language must be a tag such as 'en' or 'en-GB'.");
        }

        var parts = new List<string> { match.Groups["language"].Value.ToLowerInvariant() };

        if (match.Groups["script"] is { Success: true } script)
        {
            parts.Add(CultureInfo.InvariantCulture.TextInfo.ToTitleCase(script.Value.ToLowerInvariant()));
        }

        if (match.Groups["region"] is { Success: true } region)
        {
            parts.Add(region.Value.ToUpperInvariant());
        }

        return new LanguageTag(string.Join('-', parts));
    }

    public override string ToString() => Value;

    [GeneratedRegex(@"\A(?<language>[A-Za-z]{2,3})(-(?<script>[A-Za-z]{4}))?(-(?<region>[A-Za-z]{2}|[0-9]{3}))?\z")]
    private static partial Regex Format();
}
