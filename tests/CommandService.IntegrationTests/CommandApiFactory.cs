using System.Net.Http.Headers;
using System.Security.Cryptography;
using HelloWorld.CommandService.Infrastructure;
using HelloWorld.CommandService.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Xunit;

[assembly: AssemblyFixture(typeof(HelloWorld.CommandService.IntegrationTests.CommandApiFactory))]

namespace HelloWorld.CommandService.IntegrationTests;

/// <summary>
/// Runs the real service against real PostgreSQL. One instance serves all tests, which stay independent
/// because each signs in as a new user.
/// </summary>
public sealed class CommandApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private const string Issuer = "tests";
    private const string Audience = "greetings-api";

    private readonly byte[] _signingKey = RandomNumberGenerator.GetBytes(32);
    private TestDatabase? _database;

    public async ValueTask InitializeAsync()
    {
        _database = await TestDatabase.CreateAsync();
        await Services.MigrateDatabaseAsync();
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();

        if (_database is not null)
        {
            await _database.DisposeAsync();
        }
    }

    public async Task<T> QueryAsync<T>(Func<CommandDbContext, Task<T>> query)
    {
        await using var scope = Services.CreateAsyncScope();

        return await query(scope.ServiceProvider.GetRequiredService<CommandDbContext>());
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Not Development, so a developer's user secrets cannot affect the tests.
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:CommandDb", _database?.ConnectionString);
        builder.UseSetting("Authentication:Schemes:Bearer:ValidIssuer", Issuer);
        builder.UseSetting("Authentication:Schemes:Bearer:ValidAudiences:0", Audience);
        builder.UseSetting("Authentication:Schemes:Bearer:SigningKeys:0:Issuer", Issuer);
        builder.UseSetting("Authentication:Schemes:Bearer:SigningKeys:0:Value", Convert.ToBase64String(_signingKey));
    }

    /// <summary>A client signed in as a new user, so tests never share data.</summary>
    public HttpClient CreateUserClient(string scope = "greetings:write") =>
        CreateTokenClient(CreateToken(_signingKey, Audience, scope));

    public HttpClient CreateClientWithUntrustedSignature() =>
        CreateTokenClient(CreateToken(RandomNumberGenerator.GetBytes(32), Audience, "greetings:write"));

    public HttpClient CreateClientForAnotherAudience() =>
        CreateTokenClient(CreateToken(_signingKey, "another-api", "greetings:write"));

    private HttpClient CreateTokenClient(string token)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return client;
    }

    private static string CreateToken(byte[] key, string audience, string scope) =>
        new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = audience,
            Claims = new Dictionary<string, object> { ["sub"] = Guid.NewGuid().ToString(), ["scope"] = scope },
            Expires = DateTime.UtcNow.AddMinutes(5),
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(key), SecurityAlgorithms.HmacSha256),
        });
}
