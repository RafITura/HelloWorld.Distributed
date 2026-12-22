using System.Net;
using Xunit;

namespace HelloWorld.CommandService.ApiTests;

public sealed class SecurityTests(CommandApiFactory factory) : IClassFixture<CommandApiFactory>
{
    [Fact]
    public async Task Requests_without_a_trusted_token_are_unauthorized()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().PostGreetingAsync()).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClientWithUntrustedSignature().PostGreetingAsync()).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClientForAnotherAudience().PostGreetingAsync()).StatusCode);
    }

    [Theory]
    [InlineData("greetings:read", HttpStatusCode.Forbidden)]
    [InlineData("greetings:read greetings:write", HttpStatusCode.Created)]
    public async Task Writing_requires_the_write_scope(string scope, HttpStatusCode expected) =>
        Assert.Equal(expected, (await factory.CreateUserClient(scope).PostGreetingAsync()).StatusCode);

    [Fact]
    public async Task Liveness_needs_no_token()
    {
        var response = await factory.CreateClient().GetAsync("/health/live", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
