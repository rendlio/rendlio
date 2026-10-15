using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Rendlio.Playground.Api.Tests.Fakes;

/// <summary>
/// A logger that keeps what was written, so "no caller's address reaches a log line" is an
/// assertion rather than a promise.
/// </summary>
/// <remarks>
/// <para>FS-16 §8.2 stores "only counts … never raw IPs", and a rate limiter is exactly the kind of
/// component where an address gets logged for debugging and then stays. Every message this suite
/// can provoke is captured here, formatted the way a sink would format it, and searched.</para>
/// <para>Both the formatted message AND the structured state are kept: a <c>LoggerMessage</c>
/// source-generated line puts its arguments in the state, so a sink writing JSON would emit a value
/// that never appeared in the rendered string.</para>
/// </remarks>
internal sealed class RecordingLogger<T> : ILogger<T>
{
    private readonly ConcurrentQueue<string> _lines = new();

    /// <summary>Everything written, message and structured values alike.</summary>
    internal IReadOnlyCollection<string> Lines => _lines;

    /// <summary>Every recorded line joined, for a single "does this appear anywhere" search.</summary>
    internal string All => string.Join('\n', _lines);

    /// <inheritdoc />
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    /// <inheritdoc />
    public bool IsEnabled(LogLevel logLevel) => true;

    /// <inheritdoc />
    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        ArgumentNullException.ThrowIfNull(formatter);

        _lines.Enqueue(logLevel + " " + formatter(state, exception));

        if (state is IEnumerable<KeyValuePair<string, object?>> values)
        {
            foreach (KeyValuePair<string, object?> value in values)
            {
                _lines.Enqueue(value.Key + "=" + value.Value);
            }
        }
    }
}
