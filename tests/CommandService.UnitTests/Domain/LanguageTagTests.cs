using HelloWorld.CommandService.Domain;
using Xunit;

namespace HelloWorld.CommandService.UnitTests.Domain;

public sealed class LanguageTagTests
{
    [Theory]
    [InlineData("EN", "en")]
    [InlineData("en-gb", "en-GB")]
    [InlineData("ZH-HANT-tw", "zh-Hant-TW")]
    [InlineData("es-419", "es-419")]
    public void Uses_conventional_casing(string input, string expected) =>
        Assert.Equal(expected, LanguageTag.Create(input).Value);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("e")]
    [InlineData("english")]
    [InlineData("en_GB")]
    [InlineData("en-GB\nx")]
    public void Rejects_malformed_tags(string? input)
    {
        var failure = Assert.Throws<InvalidGreetingException>(() => LanguageTag.Create(input));

        Assert.Equal(["language"], failure.Errors.Keys);
    }
}
