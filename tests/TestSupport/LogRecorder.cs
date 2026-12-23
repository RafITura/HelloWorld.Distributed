using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace HelloWorld.TestSupport;

/// <summary>Keeps log messages, for behaviour that is visible nowhere else.</summary>
public sealed class LogRecorder : ILoggerProvider, ILogger
{
    private readonly ConcurrentQueue<string> _messages = [];

    public bool Contains(string text) => Count(text) > 0;

    public int Count(string text) => _messages.Count(message => message.Contains(text, StringComparison.Ordinal));

    public ILogger CreateLogger(string categoryName) => this;

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
        _messages.Enqueue(formatter(state, exception));

    public void Dispose()
    {
    }
}
