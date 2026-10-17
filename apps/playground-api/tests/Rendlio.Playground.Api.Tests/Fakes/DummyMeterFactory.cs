using System.Diagnostics.Metrics;

namespace Rendlio.Playground.Api.Tests.Fakes;

/// <summary>
/// An <see cref="IMeterFactory"/> for the unit cases, which need no server.
/// </summary>
/// <remarks>
/// A factory rather than a bare <see cref="Meter"/> because <c>PlaygroundMeter</c> takes one, and
/// because the scope it sets is the identity <see cref="RecordedMeasurements"/> filters on — two
/// cases running in parallel must not hear each other's instruments.
/// </remarks>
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
