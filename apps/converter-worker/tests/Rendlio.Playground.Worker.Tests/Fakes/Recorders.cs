using System.Globalization;
using Microsoft.Extensions.Logging;
using Rendlio.Playground.Worker.Diagnostics;

namespace Rendlio.Playground.Worker.Tests.Fakes;

/// <summary>One <see cref="IMetrics.Count"/> or <see cref="IMetrics.Measure"/> call.</summary>
/// <param name="Name">The metric name.</param>
/// <param name="Value">The count or the measurement.</param>
/// <param name="Dimensions">The dimensions, or an empty map.</param>
internal sealed record RecordedMetric(string Name, double Value, IReadOnlyDictionary<string, string> Dimensions)
{
    /// <summary>The value of one dimension, or <see langword="null"/>.</summary>
    /// <param name="name">The dimension name.</param>
    /// <returns>The value.</returns>
    internal string? Dimension(string name) =>
        Dimensions.TryGetValue(name, out string? value) ? value : null;
}

/// <summary>An <see cref="IMetrics"/> that keeps every call.</summary>
internal sealed class RecordingMetrics : IMetrics
{
    private static readonly IReadOnlyDictionary<string, string> NoDimensions =
        new Dictionary<string, string>(StringComparer.Ordinal);

    private readonly List<RecordedMetric> _counts = [];
    private readonly List<RecordedMetric> _measurements = [];

    /// <summary>Every <see cref="Count"/> call, in order.</summary>
    internal IReadOnlyList<RecordedMetric> Counts => _counts;

    /// <summary>Every <see cref="Measure"/> call, in order.</summary>
    internal IReadOnlyList<RecordedMetric> Measurements => _measurements;

    /// <inheritdoc />
    public void Count(string name, long value = 1, IReadOnlyDictionary<string, string>? dimensions = null)
    {
        ArgumentNullException.ThrowIfNull(name);
        _counts.Add(new RecordedMetric(name, value, dimensions ?? NoDimensions));
    }

    /// <inheritdoc />
    public void Measure(string name, double value, IReadOnlyDictionary<string, string>? dimensions = null)
    {
        ArgumentNullException.ThrowIfNull(name);
        _measurements.Add(new RecordedMetric(name, value, dimensions ?? NoDimensions));
    }
}

/// <summary>One <see cref="IOpsAlerter.AlertAsync"/> call.</summary>
/// <param name="Summary">The operator-facing line.</param>
/// <param name="Context">The key/value detail, or an empty map.</param>
internal sealed record RecordedAlert(string Summary, IReadOnlyDictionary<string, string> Context);

/// <summary>An <see cref="IOpsAlerter"/> that keeps every call.</summary>
internal sealed class RecordingOpsAlerter : IOpsAlerter
{
    private static readonly IReadOnlyDictionary<string, string> NoContext =
        new Dictionary<string, string>(StringComparer.Ordinal);

    private readonly List<RecordedAlert> _alerts = [];

    /// <summary>Every alert raised, in order.</summary>
    internal IReadOnlyList<RecordedAlert> Alerts => _alerts;

    /// <inheritdoc />
    public Task AlertAsync(
        string summary,
        IReadOnlyDictionary<string, string>? context = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(summary);

        _alerts.Add(new RecordedAlert(summary, context ?? NoContext));
        return Task.CompletedTask;
    }
}

/// <summary>
/// An <see cref="ILoggerProvider"/> that keeps every rendered line, so the privacy rules can be
/// asserted against what the worker would actually write rather than against a reading of the code.
/// </summary>
/// <remarks>
/// Renders through the same formatter the real providers use, so a value that reaches a log through a
/// message template — not just through a literal — is caught.
/// </remarks>
internal sealed class RecordingLoggerProvider : ILoggerProvider
{
    private readonly List<string> _lines = [];

    /// <summary>Every line written, in order, as <c>Category|Level|message</c>.</summary>
    internal IReadOnlyList<string> Lines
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
    public ILogger CreateLogger(string categoryName) => new Recorder(this, categoryName);

    /// <inheritdoc />
    public void Dispose()
    {
        // Nothing to release; the lines outlive the provider on purpose so a test can assert after the
        // host has been disposed.
    }

    private void Add(string line)
    {
        lock (_lines)
        {
            _lines.Add(line);
        }
    }

    private sealed class Recorder : ILogger
    {
        private readonly RecordingLoggerProvider _provider;
        private readonly string _category;

        internal Recorder(RecordingLoggerProvider provider, string category)
        {
            _provider = provider;
            _category = category;
        }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            ArgumentNullException.ThrowIfNull(formatter);

            // The exception's TYPE, never its message: an exception from a storage client can carry a
            // blob path, and a recorder that swallowed it would make the privacy assertions weaker
            // than the thing they are checking.
            _provider.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"{_category}|{logLevel}|{formatter(state, exception)}|{exception?.GetType().Name ?? "-"}"));
        }
    }
}

/// <summary>A <see cref="TimeProvider"/> the test sets, so a status document is an assertion.</summary>
/// <remarks>
/// Hand-written rather than <c>Microsoft.Extensions.TimeProvider.Testing</c>: the whole of it is the
/// few lines below, and this lane's dependency rule asks for an M1-queue item per package.
/// </remarks>
internal sealed class StubTimeProvider : TimeProvider
{
    private DateTimeOffset _now;

    /// <summary>Creates a clock reading <paramref name="now"/>.</summary>
    /// <param name="now">The instant to report until it is changed.</param>
    internal StubTimeProvider(DateTimeOffset now)
    {
        _now = now;
    }

    /// <summary>Creates a clock reading an ISO-8601 instant.</summary>
    /// <param name="iso8601">The instant, e.g. <c>2026-08-19T09:15:00Z</c>.</param>
    internal StubTimeProvider(string iso8601)
        : this(DateTimeOffset.Parse(
            iso8601,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal))
    {
    }

    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow() => _now;

    /// <summary>Moves the clock on.</summary>
    /// <param name="seconds">How far.</param>
    internal void Advance(int seconds) => _now = _now.AddSeconds(seconds);
}
