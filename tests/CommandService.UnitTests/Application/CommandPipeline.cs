using HelloWorld.CommandService.Application;
using HelloWorld.CommandService.Domain;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace HelloWorld.CommandService.UnitTests.Application;

/// <summary>Sends commands through the real registrations, replacing only storage and logging.</summary>
internal sealed class CommandPipeline : IGreetingRepository, IIdempotencyStore, IUnitOfWork, ILoggerProvider, ILogger, IDisposable
{
    private readonly ServiceProvider _services;

    public CommandPipeline()
    {
        _services = new ServiceCollection()
            .AddLogging(logging => logging.AddProvider(this))
            .AddSingleton(TimeProvider.System)
            .AddSingleton<IGreetingRepository>(this)
            .AddSingleton<IIdempotencyStore>(this)
            .AddSingleton<IUnitOfWork>(this)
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
        StorageCalls++;
        return Task.FromResult(Stored?.Id == id ? Stored : null);
    }

    public void Add(Greeting greeting) => Stored = greeting;

    public void Remove(Greeting greeting) => Stored = null;

    // Idempotency depends on the database, so it is covered by integration tests.
    public Task<IdempotencyRecord?> FindAsync(string ownerId, string key, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public void Add(IdempotencyRecord record) => throw new NotSupportedException();

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        StorageCalls++;
        return StorageFailure is null ? Task.CompletedTask : Task.FromException(StorageFailure);
    }

    public ILogger CreateLogger(string categoryName) => this;

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
        LogMessages.Add(formatter(state, exception));

    public void Dispose() => _services.Dispose();
}
