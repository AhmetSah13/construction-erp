using Microsoft.Extensions.Logging;

namespace ConstructionERP.IntegrationTests.Infrastructure;

/// <summary>
/// Test-only <see cref="ILoggerProvider"/> that captures warning-and-above server-side log
/// entries in memory, including full exception type, message and stack trace.
/// </summary>
/// <remarks>
/// ASP.NET Core's <c>ExceptionHandlerMiddleware</c> logs every unhandled exception at
/// <see cref="LogLevel.Error"/> with the full <see cref="Exception"/> before the client ever
/// sees the sanitized Problem Details body the API's exception handler writes; this capture
/// exists to surface that server-side log to a failing test, not to change what the client
/// receives.
/// </remarks>
public sealed class TestLogCapture : ILoggerProvider
{
    private readonly object _gate = new();
    private readonly List<string> _entries = [];

    public ILogger CreateLogger(string categoryName) => new CapturingLogger(this, categoryName);

    /// <summary>A point-in-time copy of everything captured so far.</summary>
    public IReadOnlyList<string> Snapshot()
    {
        lock (_gate)
        {
            return _entries.ToArray();
        }
    }

    private void Add(string entry)
    {
        lock (_gate)
        {
            _entries.Add(entry);
        }
    }

    public void Dispose()
    {
    }

    private sealed class CapturingLogger(TestLogCapture owner, string categoryName) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        // Warning and above only, so routine request-pipeline chatter does not drown out the
        // one exception a failing test actually needs.
        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            var entry = $"[{logLevel}] {categoryName}: {formatter(state, exception)}";

            if (exception is not null)
            {
                // ToString() carries the exception type, message and full stack trace, including
                // any inner exception chain.
                entry += Environment.NewLine + exception;
            }

            owner.Add(entry);
        }
    }
}
