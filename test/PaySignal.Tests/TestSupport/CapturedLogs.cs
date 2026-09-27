using Microsoft.Extensions.Logging;

namespace PaySignal.Tests.TestSupport;

/// <summary>One log line as the tests see it.</summary>
internal sealed record LogLine(LogLevel Level, string Message, Exception? Exception);

/// <summary>What the library logged, in order, for the tests that check the log says what happened.</summary>
internal sealed class CapturedLogs : List<LogLine>
{
    public ILoggerProvider Provider => new CapturingProvider(this);

    private sealed class CapturingProvider(CapturedLogs logs) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => new CapturingLogger(logs);

        public void Dispose()
        {
        }
    }

    private sealed class CapturingLogger(CapturedLogs logs) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            logs.Add(new LogLine(logLevel, formatter(state, exception), exception));
    }
}
