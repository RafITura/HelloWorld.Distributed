using HelloWorld.CommandService.Domain;
using Xunit;

namespace HelloWorld.CommandService.UnitTests.Domain;

public sealed class GreetingMessageTests
{
    [Fact]
    public void Trims_surrounding_whitespace() =>
        Assert.Equal("Hello", GreetingMessage.Create("  Hello  ").Value);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Hello\0world")]
    [InlineData("Hello\nworld")]
    public void Rejects_missing_text_and_control_characters(string? input)
    {
        var failure = Assert.Throws<InvalidGreetingException>(() => GreetingMessage.Create(input));

        Assert.Equal(["message"], failure.Errors.Keys);
    }

    [Fact]
    public void Accepts_the_maximum_length_and_rejects_one_more()
    {
        Assert.Equal(280, GreetingMessage.Create(new string('a', 280)).Value.Length);
        Assert.Throws<InvalidGreetingException>(() => GreetingMessage.Create(new string('a', 281)));
    }

    [Fact]
    public void Counts_an_emoji_as_one_character()
    {
        var message = string.Concat(Enumerable.Repeat("👋", 280));

        Assert.Equal(message, GreetingMessage.Create(message).Value);
    }

    [Fact]
    public void Treats_different_encodings_of_the_same_text_as_equal() =>
        Assert.Equal(GreetingMessage.Create("caf\u00e9"), GreetingMessage.Create("cafe\u0301"));
}
