using System.Net.Http.Headers;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace HelloWorld.TestSupport;

/// <summary>Issues tokens that a service under test trusts, signed with a key created for the run.</summary>
public sealed class TestTokens
{
    private const string Issuer = "tests";
    private const string Audience = "greetings-api";

    private readonly byte[] _signingKey = RandomNumberGenerator.GetBytes(32);

    public void ConfigureTrust(IWebHostBuilder builder)
    {
        // Not Development, so a developer's user secrets cannot affect the tests.
        builder.UseEnvironment("Testing");
        builder.UseSetting("Authentication:Schemes:Bearer:ValidIssuer", Issuer);
        builder.UseSetting("Authentication:Schemes:Bearer:ValidAudiences:0", Audience);
        builder.UseSetting("Authentication:Schemes:Bearer:SigningKeys:0:Issuer", Issuer);
        builder.UseSetting("Authentication:Schemes:Bearer:SigningKeys:0:Value", Convert.ToBase64String(_signingKey));
    }

    public AuthenticationHeaderValue ForNewUser(string scope) => Create(_signingKey, Audience, scope);

    public static AuthenticationHeaderValue WithUntrustedSignature(string scope) => Create(RandomNumberGenerator.GetBytes(32), Audience, scope);

    public AuthenticationHeaderValue ForAnotherAudience(string scope) => Create(_signingKey, "another-api", scope);

    private static AuthenticationHeaderValue Create(byte[] key, string audience, string scope) =>
        new("Bearer", new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = audience,
            Claims = new Dictionary<string, object> { ["sub"] = Guid.NewGuid().ToString(), ["scope"] = scope },
            Expires = DateTime.UtcNow.AddMinutes(5),
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(key), SecurityAlgorithms.HmacSha256),
        }));
}
