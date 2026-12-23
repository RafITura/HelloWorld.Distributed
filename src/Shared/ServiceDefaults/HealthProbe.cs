using System.Net;

namespace HelloWorld.ServiceDefaults;

/// <summary>
/// Lets a service check itself with the "healthcheck" argument. Its image has no shell or curl that could
/// call the health endpoint.
/// </summary>
public static class HealthProbe
{
    public static async Task<bool> HandleAsync(string[] args)
    {
        if (args is not ["healthcheck"])
        {
            return false;
        }

        var port = Environment.GetEnvironmentVariable("ASPNETCORE_HTTP_PORTS") ?? "8080";
        Environment.ExitCode = await IsReadyAsync($"http://127.0.0.1:{port}/health/ready") ? 0 : 1;

        return true;
    }

    private static async Task<bool> IsReadyAsync(string address)
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(4) };

        try
        {
            return (await client.GetAsync(address)).StatusCode == HttpStatusCode.OK;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            return false;
        }
    }
}
