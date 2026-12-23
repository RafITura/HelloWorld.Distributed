using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using HelloWorld.TestSupport;

namespace HelloWorld.EndToEnd.Tests;

/// <summary>
/// One service running as its own operating system process, so a test can kill it as a crash would.
/// Its output is kept in the "logs" folder beside the tests.
/// </summary>
internal sealed class ServiceProcess(string name, string projectFolder, Dictionary<string, string> settings) : IAsyncDisposable
{
    private readonly StreamWriter _log = CreateLog(name);
    private readonly ConcurrentQueue<string> _lines = [];
    private Process? _process;

    public string Address { get; } = $"http://127.0.0.1:{FindFreePort()}";

    public bool HasLogged(string text) => _lines.Any(line => line.Contains(text, StringComparison.Ordinal));

    public static int FindFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();

        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    public async Task MigrateAsync(string ownerConnection)
    {
        using var process = Launch(new(settings) { ["ConnectionStrings:Migrations"] = ownerConnection }, "migrate");
        await process.WaitForExitAsync();

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"The {name} migration failed. See its log.");
        }
    }

    public async Task StartAsync()
    {
        _process = Launch(settings, "--urls", Address);
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };

        await Eventually.TrueAsync(
            async () =>
            {
                if (_process.HasExited)
                {
                    throw new InvalidOperationException($"{name} stopped with exit code {_process.ExitCode}. See its log.");
                }

                try
                {
                    return (await client.GetAsync($"{Address}/health/live")).IsSuccessStatusCode;
                }
                catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
                {
                    return false;
                }
            },
            $"{name} starts",
            TimeSpan.FromSeconds(60));
    }

    /// <summary>Ends the process at once, without letting it finish or clean up.</summary>
    public async Task KillAsync()
    {
        if (_process is not null)
        {
            _process.Kill(entireProcessTree: true);
            await _process.WaitForExitAsync();
            _process.Dispose();
            _process = null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await KillAsync();

        lock (_log)
        {
            _log.Dispose();
        }
    }

    private static StreamWriter CreateLog(string name)
    {
        var folder = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "logs"));

        return new StreamWriter(Path.Combine(folder.FullName, $"{name}.log")) { AutoFlush = true };
    }

    private Process Launch(Dictionary<string, string> environment, params string[] arguments)
    {
        // Use the same build configuration as the tests: bin/<configuration>/<framework>.
        var framework = new DirectoryInfo(AppContext.BaseDirectory);
        var project = Repository.PathTo(projectFolder.Split('/'));
        var assembly = Path.Combine(project, "bin", framework.Parent!.Name, framework.Name, $"HelloWorld.{Path.GetFileName(project)}.dll");

        var start = new ProcessStartInfo("dotnet", [assembly, .. arguments])
        {
            WorkingDirectory = project,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        // Not Development, so nothing comes from a developer's settings.
        start.Environment["ASPNETCORE_ENVIRONMENT"] = "EndToEnd";

        foreach (var (key, value) in environment)
        {
            start.Environment[key.Replace(":", "__", StringComparison.Ordinal)] = value;
        }

        var process = Process.Start(start) ?? throw new InvalidOperationException($"Could not start {name}.");
        process.OutputDataReceived += (_, line) => Write(line.Data);
        process.ErrorDataReceived += (_, line) => Write(line.Data);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        return process;
    }

    private void Write(string? line)
    {
        lock (_log)
        {
            if (line is not null && _log.BaseStream is { CanWrite: true })
            {
                _log.WriteLine(line);
                _lines.Enqueue(line);
            }
        }
    }
}
