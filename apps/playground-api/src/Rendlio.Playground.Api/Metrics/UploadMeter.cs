using System.Diagnostics.Metrics;

namespace Rendlio.Playground.Api.Metrics;

/// <summary>
/// The default <see cref="IUploadMetrics"/>: two <see cref="Counter{T}"/> instruments on the
/// <see cref="UploadMetricNames.MeterName"/> meter.
/// </summary>
/// <remarks>
/// <para><b>The BCL's metrics API, not a package.</b> <c>System.Diagnostics.Metrics</c> is in the
/// shared framework, and an OpenTelemetry exporter subscribes to a meter by name — so B2-14 wires
/// this by adding <c>.AddMeter(<see cref="UploadMetricNames.MeterName"/>)</c> to its pipeline and
/// changes nothing here. That is the whole reason the counters exist before the exporter does: a
/// counter added at the same time as its exporter is a counter nobody has ever seen fire.</para>
/// <para><b>Built through <see cref="IMeterFactory"/></b>, which the host registers, so the meter's
/// lifetime is the container's and a test can hold two servers at once without them sharing one
/// process-wide meter.</para>
/// <para><b>Nothing request-derived is ever a label.</b> The only tag values that reach an
/// instrument are the constants in <see cref="UploadOutcomes"/> and
/// <see cref="UploadRejectionReasons"/> — checked, not trusted, in
/// <see cref="UploadRejected"/>. A metric dimension is as public as a log line and is
/// retained longer, so an address, a filename or an email arriving in one would outlive every other
/// place this lane refuses to keep them (FS-16 §8.2, SEC-04).</para>
/// </remarks>
internal sealed class UploadMeter : IUploadMetrics, IDisposable
{
    private readonly Meter _meter;
    private readonly Counter<long> _uploads;
    private readonly Counter<long> _rejected;

    /// <summary>Creates the counters.</summary>
    /// <param name="factory">The host's meter factory.</param>
    /// <exception cref="ArgumentNullException"><paramref name="factory"/> is null.</exception>
    internal UploadMeter(IMeterFactory factory)
    {
        ArgumentNullException.ThrowIfNull(factory);

        _meter = factory.Create(UploadMetricNames.MeterName);
        _uploads = _meter.CreateCounter<long>(UploadMetricNames.UploadsTotal);
        _rejected = _meter.CreateCounter<long>(UploadMetricNames.UploadRejectedTotal);
    }

    /// <inheritdoc />
    public void UploadAccepted() =>
        _uploads.Add(1, new KeyValuePair<string, object?>(UploadMetricNames.OutcomeLabel, UploadOutcomes.Accepted));

    /// <inheritdoc />
    public void UploadRejected(string? reason)
    {
        if (reason is not null && !UploadRejectionReasons.All.Contains(reason, StringComparer.Ordinal))
        {
            // Refused rather than passed through. The label set is FS-16 §9's, and an unrecognised
            // value here would either be a typo nobody notices until a dashboard is empty, or
            // something derived from the request on its way into a metric dimension.
            throw new ArgumentException(
                $"'{reason}' is not one of the FS-16 §9 rejection reasons", nameof(reason));
        }

        _uploads.Add(1, new KeyValuePair<string, object?>(UploadMetricNames.OutcomeLabel, UploadOutcomes.Rejected));

        if (reason is not null)
        {
            _rejected.Add(1, new KeyValuePair<string, object?>(UploadMetricNames.ReasonLabel, reason));
        }
    }

    /// <summary>Disposes the meter.</summary>
    public void Dispose() => _meter.Dispose();
}
