using System.Collections.Concurrent;
using HelloWorld.TestSupport;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging;

namespace HelloWorld.Gateway.IntegrationTests;

/// <summary>The real gateway in front of two fake services that listen on real ports.</summary>
internal sealed class GatewayScenario : IAsyncDisposable
{
    private readonly TestTokens _tokens = new();
    private readonly WebApplicationFactory<GatewayLimits> _gateway;

    private GatewayScenario(FakeService commands, FakeService queries, Dictionary<string, string> settings)
    {
        Commands = commands;
        Queries = queries;
        _gateway = new WebApplicationFactory<GatewayLimits>().WithWebHostBuilder(builder =>
        {
            _tokens.ConfigureTrust(builder);
            builder.UseSetting("ReverseProxy:Clusters:commands:Destinations:test:Address", commands.Address);
            builder.UseSetting("ReverseProxy:Clusters:queries:Destinations:test:Address", queries.Address);

            foreach (var (name, value) in settings)
            {
                builder.UseSetting(name, value);
            }
        });
    }

    public FakeService Commands { get; }

    public FakeService Queries { get; }

    public static async Task<GatewayScenario> CreateAsync(params (string Name, string Value)[] settings) =>
        new(await FakeService.StartAsync(), await FakeService.StartAsync(), settings.ToDictionary(setting => setting.Name, setting => setting.Value));

    public HttpClient CreateClient(string? scope = "greetings:read greetings:write")
    {
        var client = _gateway.CreateClient();
        client.BaseAddress = new Uri(client.BaseAddress!, "/api/v1/");
        client.DefaultRequestHeaders.Authorization = scope is null ? null : _tokens.ForNewUser(scope);

        return client;
    }

    public HttpClient CreateClientWithUntrustedSignature()
    {
        var client = CreateClient(scope: null);
        client.DefaultRequestHeaders.Authorization = TestTokens.WithUntrustedSignature("greetings:read");

        return client;
    }

    public async ValueTask DisposeAsync()
    {
        await _gateway.DisposeAsync();
        await Commands.DisposeAsync();
        await Queries.DisposeAsync();
    }
}

internal sealed class FakeService : IAsyncDisposable
{
    private readonly WebApplication _app;

    private FakeService()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        _app = builder.Build();
        _app.Run(async context =>
        {
            Requests.Enqueue($"{context.Request.Method} {context.Request.Path}{context.Request.QueryString}");
            LastHeaders = context.Request.Headers.ToDictionary(header => header.Key, header => header.Value.ToString());
            await Respond(context);
        });
    }

    public string Address => _app.Urls.Single();

    public ConcurrentQueue<string> Requests { get; } = [];

    public IReadOnlyDictionary<string, string> LastHeaders { get; private set; } = new Dictionary<string, string>();

    public Func<HttpContext, Task> Respond { get; set; } = context => context.Response.WriteAsync("ok");

    public static async Task<FakeService> StartAsync()
    {
        var service = new FakeService();
        await service._app.StartAsync();

        return service;
    }

    public ValueTask DisposeAsync() => _app.DisposeAsync();
}
