using Microsoft.Extensions.Logging;

namespace Rendlio.Playground.Api.Tests.Fakes;

/// <summary>
/// Keeps every line the running service logs, so a test can assert one was written — and, just as
/// often here, that something was not.
/// </summary>
/// <remarks>
/// <para>Registered as an <see cref="ILoggerProvider"/> through
/// <c>PlaygroundApiHost.Build</c>'s service seam, which is how the host's own
/// <see cref="ILoggerFactory"/> finds it; the route logs through <c>app.Logger</c> and reaches this
/// with no change to the code under test.</para>
/// <para>Hand-written for the reason <see cref="StubTimeProvider"/> gives: a fake this small does
/// not earn a package, and this lane may reference only packages already pinned and already
/// recorded (apps/README.md, "Dependencies").</para>
/// <para><see cref="ILogger.IsEnabled"/> answers true for every level on purpose. The point of
/// capturing is to see what the service tried to write, not what the host's filters would have kept;
/// a test that a value never reaches a log must not pass merely because the level was filtered out
/// in this configuration.</para>
/// </remarks>
internal sealed class CapturingLoggerProvider : ILoggerProvider
{
    private readonly List<LogLine> _lines = [];

    /// <summary>Every line written, in order.</summary>
    internal IReadOnlyList<LogLine> Lines
    {
        get
        {
            lock (_lines)
            {
                return [.. _lines];
            }
        }
    }

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName) => new CapturingLogger(this, categoryName);

    /// <inheritdoc />
    public void Dispose()
    {
        // Nothing to release: the lines outlive the server the test is asserting about.
    }

    private void Add(LogLine line)
    {
        lock (_lines)
        {
            _lines.Add(line);
        }
    }

    private sealed class CapturingLogger : ILogger
    {
        private readonly CapturingLoggerProvider _provider;
        private readonly string _category;

        internal CapturingLogger(CapturingLoggerProvider provider, string category)
        {
            _provider = provider;
            _category = category;
        }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            ArgumentNullException.ThrowIfNull(formatter);

            _provider.Add(new LogLine(
                _category,
                logLevel,
                eventId,
                formatter(state, exception)));
        }
    }
}

/// <summary>One captured log line, rendered as a sink would render it.</summary>
/// <param name="Category">The logger's category.</param>
/// <param name="Level">The level it was written at.</param>
/// <param name="EventId">The event id.</param>
/// <param name="Message">The formatted message, with its parameters substituted in.</param>
internal sealed record LogLine(string Category, LogLevel Level, EventId EventId, string Message);
