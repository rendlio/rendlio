using System.Diagnostics.Metrics;

namespace Rendlio.Playground.Cleanup;

/// <summary>
/// The one metric FS-16 §9 gives this job: <c>rendlio_play_cleanup_deleted_blobs_total</c>, a
/// counter with no labels.
/// </summary>
/// <remarks>
/// <para><b><see cref="System.Diagnostics.Metrics"/>, not an exporter.</b> The instrument is BCL,
/// so the counter exists and is observable from the moment this job runs; which sink it reaches is
/// a separate decision that Lane B has deliberately not made yet — the root
/// <c>Directory.Packages.props</c> pins <em>both</em> candidate exporters (OTLP and Azure Monitor)
/// precisely so that choosing one stays a lane-local PR. Adding one here would make the choice by
/// accident, in the smallest component that has an opinion about it. A
/// <see cref="MeterListener"/> reads the same instrument in the meantime, which is how the suite
/// asserts the count.</para>
/// <para><b>The name is FS-16 §9's, spelled exactly.</b> An OpenTelemetry-native instrument would
/// be <c>rendlio.play.cleanup.deleted_blobs</c> and let the Prometheus exporter append the
/// <c>_total</c> suffix, but the spec names the wire metric and the spec is what an ops dashboard
/// is built against — so the instrument carries that name verbatim rather than one that renders
/// into it under one exporter and not another.</para>
/// <para><b>No labels, also from §9.</b> The obvious label would be the container, and the obvious
/// next one the job id — which is a caller's upload, and so exactly the content-derived value the
/// lane rules keep out of telemetry. The per-container split is in the run's log line instead,
/// where it is a count and not a series.</para>
/// </remarks>
internal sealed class CleanupMetrics : IDisposable
{
    /// <summary>The meter name, so a listener and a future exporter agree on one string.</summary>
    internal const string MeterName = "Rendlio.Playground.Cleanup";

    /// <summary>The FS-16 §9 counter name, spelled as the spec spells it.</summary>
    internal const string DeletedBlobsTotal = "rendlio_play_cleanup_deleted_blobs_total";

    private readonly Meter _meter;
    private readonly Counter<long> _deletedBlobs;

    /// <summary>Creates the meter and its one instrument.</summary>
    internal CleanupMetrics()
    {
        _meter = new Meter(MeterName);
        _deletedBlobs = _meter.CreateCounter<long>(
            DeletedBlobsTotal,
            unit: "{blob}",
            description: "Blobs deleted by the FS-16 §6 playground retention sweep.");
    }

    /// <summary>
    /// Advances the counter by one deleted blob.
    /// </summary>
    /// <remarks>
    /// Called once per blob at the moment the delete is acknowledged, not once per container with a
    /// batch total: a sweep that fails half way through has still deleted what it deleted, and the
    /// counter has to have said so before the exception left.
    /// </remarks>
    internal void BlobDeleted() => _deletedBlobs.Add(1);

    /// <inheritdoc />
    public void Dispose() => _meter.Dispose();
}
