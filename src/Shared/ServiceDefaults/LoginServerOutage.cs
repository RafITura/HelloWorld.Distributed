using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;

namespace HelloWorld.ServiceDefaults;

/// <summary>
/// Keys are cached, so services normally keep working while the login server is down. One that starts
/// during the outage has no keys and cannot check any token. A 401 would tell users to log in again,
/// which cannot help, so this answers 503.
/// </summary>
internal static class LoginServerOutage
{
    public static async Task AnswerUnavailableAsync(JwtBearerChallengeContext context)
    {
        if (context.AuthenticateFailure is null || context.Options.ConfigurationManager is not { } keys)
        {
            return;
        }

        try
        {
            // Returns the cached keys at once. It fails only when there have never been any.
            await keys.GetConfigurationAsync(context.HttpContext.RequestAborted);
        }
        catch (InvalidOperationException)
        {
            context.HandleResponse();
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            context.Response.Headers.RetryAfter = "5";
        }
    }
}
