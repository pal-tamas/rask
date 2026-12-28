using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Rask.Storage.Tests;

/// <summary>Keeps every line logged, for a test that reads what an app was told.</summary>
internal sealed class CapturingLoggerProvider : ILoggerProvider
{
    /// <summary>The lines, in the order logged.</summary>
    public ConcurrentQueue<string> Messages { get; } = new();

    public ILogger CreateLogger(string categoryName) => new Logger(Messages);

    public void Dispose()
    {
    }

    private sealed class Logger(ConcurrentQueue<string> messages) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            messages.Enqueue(formatter(state, exception));
    }
}
