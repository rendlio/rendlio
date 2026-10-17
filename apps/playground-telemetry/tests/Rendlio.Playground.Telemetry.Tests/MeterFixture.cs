using System.Diagnostics.Metrics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Rendlio.Playground.Telemetry.Tests;

/// <summary>One measurement, as a listener saw it.</summary>
/// <param name="Instrument">The metric name, e.g. <c>rendlio_play_uploads_total</c>.</param>
/// <param name="Value">What was added or recorded.</param>
/// <param name="Tags">The labels, by name.</param>
internal sealed record RecordedMeasurement(string Instrument, double Value, IReadOnlyDictionary<string, string> Tags)
{
    /// <summary>One label's value, or <see langword="null"/> when the measurement had no such label.</summary>
    /// <param name="name">The label name, e.g. <c>reason</c>.</param>
    /// <returns>The value.</returns>
    internal string? Tag(string name) => Tags.TryGetValue(name, out string? value) ? value : null;
}

/// <summary>
/// A <see cref="PlaygroundMeter"/> and a real <see cref="MeterListener"/> watching it.
/// </summary>
/// <remarks>
/// <para><b>The listener, not a fake port.</b> FS-16 §9's contract is the metric names and the label
/// values that reach an exporter, and a fake in front of <see cref="IPlaygroundMetrics"/> would let
/// both be wrong while every assertion passed. The OTLP exporter subscribes to a meter by name and
/// reads exactly what this reads.</para>
/// <para><b>Scoped to this fixture's own meter.</b> A <see cref="Meter"/> is published process-wide
/// and these classes run in parallel, so the listener enables only instruments whose meter carries
/// this fixture's factory as its scope — the identity <see cref="IMeterFactory"/> gives every meter
/// it creates.</para>
/// </remarks>
internal sealed class MeterFixture : IDisposable
{
    private readonly DummyMeterFactory _factory = new();
    private readonly MeterListener _listener = new();
    private readonly Lock _gate = new();
    private readonly List<RecordedMeasurement> _measurements = [];

    /// <summary>Creates the meter and starts listening.</summary>
    /// <param name="logger">
    /// Where the meter reports a refused label value. <see cref="NullLogger{T}"/> unless the case is
    /// about the refusal itself.
    /// </param>
    internal MeterFixture(ILogger<PlaygroundMeter>? logger = null)
    {
        Meter = new PlaygroundMeter(_factory, logger ?? NullLogger<PlaygroundMeter>.Instance);

        _listener.InstrumentPublished = (instrument, listener) =>
        {
            if (ReferenceEquals(instrument.Meter.Scope, _factory))
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };

        _listener.SetMeasurementEventCallback<long>(
            (instrument, measurement, tags, _) => Record(instrument, measurement, tags));
        _listener.SetMeasurementEventCallback<double>(Record);
        _listener.Start();
    }

    /// <summary>The recorder under test.</summary>
    internal PlaygroundMeter Meter { get; }

    /// <summary>Every measurement seen so far, in order.</summary>
    internal IReadOnlyList<RecordedMeasurement> All
    {
        get
        {
            lock (_gate)
            {
                return [.. _measurements];
            }
        }
    }

    /// <summary>Every measurement on one metric.</summary>
    /// <param name="instrument">The metric name.</param>
    /// <returns>The measurements, in order.</returns>
    internal IReadOnlyList<RecordedMeasurement> On(string instrument) =>
        [.. All.Where(measurement => measurement.Instrument == instrument)];

    /// <summary>
    /// Drives the observable instruments once, so a gauge reports what it currently holds.
    /// </summary>
    /// <remarks>
    /// The counters and the histogram report on the call; a gauge reports only when something
    /// collects, which in a deployed process is the exporter's own cadence and here is this.
    /// </remarks>
    internal void Collect() => _listener.RecordObservableInstruments();

    /// <summary>Stops listening and disposes the meter.</summary>
    public void Dispose()
    {
        _listener.Dispose();
        Meter.Dispose();
        _factory.Dispose();
    }

    private void Record(
        Instrument instrument,
        double measurement,
        ReadOnlySpan<KeyValuePair<string, object?>> tags,
        object? state = null)
    {
        var labels = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, object?> tag in tags)
        {
            labels[tag.Key] = tag.Value?.ToString() ?? string.Empty;
        }

        lock (_gate)
        {
            _measurements.Add(new RecordedMeasurement(instrument.Name, measurement, labels));
        }
    }
}

/// <summary>An <see cref="IMeterFactory"/> that keeps its meters apart from every other case's.</summary>
internal sealed class DummyMeterFactory : IMeterFactory
{
    private readonly List<Meter> _meters = [];

    /// <inheritdoc />
    public Meter Create(MeterOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var meter = new Meter(options.Name, options.Version, options.Tags, scope: this);
        _meters.Add(meter);
        return meter;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        foreach (Meter meter in _meters)
        {
            meter.Dispose();
        }

        _meters.Clear();
    }
}

/// <summary>An <see cref="ILogger{T}"/> that keeps every rendered line.</summary>
/// <remarks>
/// Hand-written for the same reason the worker's is: the whole of it is below, and this lane's
/// dependency rule asks for an M1-queue item per package (apps/README.md, "Dependencies").
/// </remarks>
internal sealed class RecordingLogger : ILogger<PlaygroundMeter>
{
    private readonly List<string> _lines = [];

    /// <summary>Every line written, in order.</summary>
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
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    /// <inheritdoc />
    public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

    /// <inheritdoc />
    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        ArgumentNullException.ThrowIfNull(formatter);

        lock (_lines)
        {
            _lines.Add(formatter(state, exception));
        }
    }
}
