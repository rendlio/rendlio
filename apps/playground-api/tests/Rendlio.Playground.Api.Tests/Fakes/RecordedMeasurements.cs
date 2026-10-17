using System.Diagnostics.Metrics;

namespace Rendlio.Playground.Api.Tests.Fakes;

/// <summary>One counter measurement, as a listener saw it.</summary>
/// <param name="Instrument">The counter's name, e.g. <c>rendlio_play_uploads_total</c>.</param>
/// <param name="Value">How much was added.</param>
/// <param name="Tags">The labels, by name.</param>
internal sealed record RecordedMeasurement(string Instrument, long Value, IReadOnlyDictionary<string, string> Tags)
{
    /// <summary>One label's value, or <see langword="null"/> when the measurement had no such label.</summary>
    /// <param name="name">The label name, e.g. <c>reason</c>.</param>
    /// <returns>The value.</returns>
    internal string? Tag(string name) => Tags.TryGetValue(name, out string? value) ? value : null;
}

/// <summary>
/// The FS-16 §9 counters, watched through a real <see cref="MeterListener"/>.
/// </summary>
/// <remarks>
/// <para><b>The listener, not a fake <c>IPlaygroundMetrics</c>.</b> §9's contract is the metric
/// NAMES and the LABEL values that reach an exporter, and a fake in front of the port would let both
/// be wrong while every assertion passed. The OTLP exporter subscribes to a meter by name and reads
/// exactly what this reads — see <c>Rendlio.Playground.Api.Metrics.PlaygroundApiTelemetry</c>.</para>
/// <para><b>Scoped to one server, and to this lane's meter.</b> A <see cref="Meter"/> is published
/// process-wide and these test classes run in parallel, so the listener enables only instruments
/// whose meter carries the given <see cref="IMeterFactory"/> as its scope — the identity the host's
/// own factory gives every meter it creates. The meter NAME is checked as well, because ASP.NET
/// Core's own instruments (<c>http.server.*</c>, <c>kestrel.*</c>) come from that same factory, and
/// a test asserting "nothing was counted" would otherwise be reading Kestrel's connections.</para>
/// </remarks>
internal sealed class RecordedMeasurements : IDisposable
{
    private readonly MeterListener _listener = new();
    private readonly Lock _gate = new();
    private readonly List<RecordedMeasurement> _measurements = [];

    /// <summary>Starts listening to one server's meters.</summary>
    /// <param name="scope">The server's meter factory.</param>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is null.</exception>
    internal RecordedMeasurements(IMeterFactory scope)
    {
        ArgumentNullException.ThrowIfNull(scope);

        _listener.InstrumentPublished = (instrument, listener) =>
        {
            if (ReferenceEquals(instrument.Meter.Scope, scope)
                && instrument.Meter.Name == Rendlio.Playground.Telemetry.PlaygroundMetricNames.MeterName)
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };

        _listener.SetMeasurementEventCallback<long>(OnMeasurement);
        _listener.Start();
    }

    /// <summary>Every measurement seen so far, in order.</summary>
    internal IReadOnlyList<RecordedMeasurement> All
    {
        get
        {
            // RecordObservableInstruments is not called: both instruments are Counter<long>, which
            // reports on Add rather than on poll.
            lock (_gate)
            {
                return [.. _measurements];
            }
        }
    }

    /// <summary>Every measurement on one counter.</summary>
    /// <param name="instrument">The counter's name.</param>
    /// <returns>The measurements, in order.</returns>
    internal IReadOnlyList<RecordedMeasurement> On(string instrument) =>
        [.. All.Where(measurement => measurement.Instrument == instrument)];

    /// <summary>Stops listening.</summary>
    public void Dispose() => _listener.Dispose();

    private void OnMeasurement(
        Instrument instrument,
        long measurement,
        ReadOnlySpan<KeyValuePair<string, object?>> tags,
        object? state)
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
