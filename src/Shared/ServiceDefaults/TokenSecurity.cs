using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;

namespace HelloWorld.CommandService.Api;

internal static class Authorization
{
    public const string WritePolicy = "greetings:write";

    private const string SubjectClaim = "sub";

    public static IServiceCollection AddTokenSecurity(this IServiceCollection services)
    {
        // Issuer, audience and keys come from the Authentication:Schemes:Bearer configuration section.
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options => options.MapInboundClaims = false);

        // The fallback policy secures any endpoint that forgets to declare one.
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
            .AddPolicy(WritePolicy, policy => policy
                .RequireClaim(SubjectClaim)
                .RequireAssertion(context => HasScope(context.User, WritePolicy)));

        return services;
    }

    public static string GetActorId(this ClaimsPrincipal user) =>
        user.FindFirstValue(SubjectClaim)
        ?? throw new InvalidOperationException("The write policy should have rejected a token without a subject.");

    // OAuth sends scopes as one space-separated claim. Some issuers send one claim per scope.
    private static bool HasScope(ClaimsPrincipal user, string scope) =>
        user.FindAll("scope").Any(claim => claim.Value.Split(' ').Contains(scope));
}
