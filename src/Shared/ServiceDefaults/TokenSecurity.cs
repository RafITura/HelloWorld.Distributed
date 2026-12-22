using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace HelloWorld.ServiceDefaults;

/// <summary>Scopes double as the names of the policies that require them.</summary>
public static class Scopes
{
    public const string Read = "greetings:read";
    public const string Write = "greetings:write";
}

public static class TokenSecurity
{
    private const string SubjectClaim = "sub";

    public static IServiceCollection AddTokenSecurity(this IServiceCollection services)
    {
        // Issuer, audience and keys come from the Authentication:Schemes:Bearer configuration section.
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;
                options.BackchannelTimeout = TimeSpan.FromSeconds(5);
                options.Events = new JwtBearerEvents { OnChallenge = LoginServerOutage.AnswerUnavailableAsync };
            });

        // The fallback policy secures any endpoint that forgets to declare one.
        var authorization = services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        foreach (var scope in new[] { Scopes.Read, Scopes.Write })
        {
            authorization.AddPolicy(scope, policy => policy
                .RequireClaim(SubjectClaim)
                .RequireAssertion(context => HasScope(context.User, scope)));
        }

        return services;
    }

    public static string GetActorId(this ClaimsPrincipal user) =>
        user.FindFirstValue(SubjectClaim)
        ?? throw new InvalidOperationException("The scope policy should have rejected a token without a subject.");

    // OAuth sends scopes as one space-separated claim. Some issuers send one claim per scope.
    private static bool HasScope(ClaimsPrincipal user, string scope) =>
        user.FindAll("scope").Any(claim => claim.Value.Split(' ').Contains(scope));
}
