using HelloWorld.CommandService.Application;
using HelloWorld.CommandService.Domain;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace HelloWorld.CommandService.UnitTests.Application;

/// <summary>Sends commands through the real registrations, replacing only storage and logging.</summary>
internal sealed class CommandPipeline : IGreetingRepository, ILoggerProvider, ILogger, IDisposable
{
    private readonly ServiceProvider _services;

    public CommandPipeline()
    {
        _services = new ServiceCollection()
            .AddLogging(logging => logging.AddProvider(this))
            .AddSingleton(TimeProvider.System)
            .AddSingleton<IGreetingRepository>(this)
            .AddApplication()
            .BuildServiceProvider(validateScopes: true);
    }

    public Greeting? Stored { get; private set; }

    public int StorageCalls { get; private set; }

    public Exception? StorageFailure { get; set; }

    public List<string> LogMessages { get; } = [];

    public async Task<T> SendAsync<T>(IRequest<T> command)
    {
        await using var scope = _services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ISender>().Send(command, Xunit.TestContext.Current.CancellationToken);
    }

    public async Task SendAsync(IRequest command)
    {
        await using var scope = _services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ISender>().Send(command, Xunit.TestContext.Current.CancellationToken);
    }

    public Task<Greeting?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        RecordStorageCall();
        return Task.FromResult(Stored?.Id == id ? Stored.Copy() : null);
    }

    public Task AddAsync(Greeting greeting, CancellationToken cancellationToken)
    {
        RecordStorageCall();
        Stored = greeting;
        return Task.CompletedTask;
    }

    public Task UpdateAsync(Greeting greeting, int expectedVersion, CancellationToken cancellationToken) =>
        AddAsync(greeting, cancellationToken);

    public Task DeleteAsync(Guid id, int expectedVersion, CancellationToken cancellationToken)
    {
        RecordStorageCall();
        Stored = null;
        return Task.CompletedTask;
    }

    public ILogger CreateLogger(string categoryName) => this;

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
        LogMessages.Add(formatter(state, exception));

    public void Dispose() => _services.Dispose();

    private void RecordStorageCall()
    {
        StorageCalls++;

        if (StorageFailure is not null)
        {
            throw StorageFailure;
        }
    }
}
