using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

namespace Rendlio.Playground.Cleanup;

/// <summary>
/// The FS-16 §6 sweep: over the named containers, delete every blob whose <c>LastModified</c> is
/// older than the TTL, and leave everything else exactly as it was.
/// </summary>
/// <remarks>
/// <para><b>The age is re-checked at delete time, by the service.</b> Listing and deleting are two
/// round trips, and between them a conversion can write the very blob the listing called expired.
/// So the delete carries <see cref="RequestConditions.IfUnmodifiedSince"/> set to the same
/// threshold the listing was filtered on: the service evaluates "has this blob been written since
/// T?" at the instant the delete lands, and answers <c>412</c> if it has. That is what makes this
/// job safe to run beside live conversions, and safe to run twice at once — no lease, no
/// bookkeeping, no window. A client-side re-read of the properties would only move the window;
/// it would not close it.</para>
/// <para><b>The threshold is computed once for the run and truncated to whole seconds.</b> Once,
/// so every container in one run answers the same question. Truncated, because
/// <c>If-Unmodified-Since</c> travels as an RFC 1123 date with one-second resolution — an
/// untruncated threshold would let a blob pass the listing comparison and then fail the service's
/// comparison of the rounded-down value, which would read as "somebody rewrote it" when nobody
/// had.</para>
/// <para><b>Idempotence is a property of the predicate, not of any state this job keeps.</b> A
/// second run over the same containers finds the same blobs minus the deleted ones, so it deletes
/// nothing; a concurrent second instance racing on the same blob gets <c>404</c> from
/// <c>DeleteIfExistsAsync</c> and counts it as
/// <see cref="BlobDisposition.AlreadyGone"/> rather than failing.</para>
/// </remarks>
internal sealed class BlobTtlCleaner
{
    /// <summary>
    /// The Blob Storage REST API version this job speaks, stated rather than inherited from the
    /// SDK default.
    /// </summary>
    /// <remarks>
    /// The same pin, for the same measured reason, as the other Lane B blob clients:
    /// <c>Azure.Storage.Blobs</c> 12.29.1 defaults to a version no released Azurite accepts, so a
    /// client on the default answers <c>400 InvalidHeaderValue</c> against the emulator this job's
    /// own suite runs against. <c>2025-05-05</c> is the ceiling of the oldest emulator this repo
    /// names, and Azure keeps accepting superseded API versions — so it works on both. Nothing here
    /// needs a later one: it lists a container and deletes blobs.
    /// </remarks>
    internal const BlobClientOptions.ServiceVersion ServiceVersion = BlobClientOptions.ServiceVersion.V2025_05_05;

    private readonly BlobServiceClient _service;
    private readonly TimeProvider _time;
    private readonly CleanupMetrics _metrics;

    /// <summary>Creates the cleaner.</summary>
    /// <param name="service">The blob service to sweep.</param>
    /// <param name="time">The clock the TTL threshold is measured from.</param>
    /// <param name="metrics">Where each deleted blob is counted.</param>
    /// <exception cref="ArgumentNullException">Any argument is <see langword="null"/>.</exception>
    internal BlobTtlCleaner(BlobServiceClient service, TimeProvider time, CleanupMetrics metrics)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(metrics);

        _service = service;
        _time = time;
        _metrics = metrics;
    }

    /// <summary>
    /// Sweeps each container in turn and returns the run's tally.
    /// </summary>
    /// <param name="containers">The containers to sweep, in order.</param>
    /// <param name="ttl">How old a blob must be to be deleted.</param>
    /// <param name="cancellationToken">Cancelled on SIGTERM; a cancelled run reports what it did.</param>
    /// <returns>The tally, one entry per container.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="containers"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="ttl"/> is negative.</exception>
    /// <exception cref="RequestFailedException">Storage failed in a way the sweep cannot absorb.</exception>
    internal async Task<CleanupOutcome> SweepAsync(
        IReadOnlyList<string> containers,
        TimeSpan ttl,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(containers);
        ArgumentOutOfRangeException.ThrowIfLessThan(ttl, TimeSpan.Zero);

        DateTimeOffset threshold = Threshold(_time.GetUtcNow(), ttl);
        List<ContainerSweep> swept = new(containers.Count);
        bool cancelled = false;

        foreach (string container in containers)
        {
            if (cancelled || cancellationToken.IsCancellationRequested)
            {
                cancelled = true;
                break;
            }

            (ContainerSweep sweep, cancelled) = await SweepContainerAsync(container, threshold, cancellationToken)
                .ConfigureAwait(false);
            swept.Add(sweep);
        }

        return new CleanupOutcome(swept) { Cancelled = cancelled };
    }

    /// <summary>
    /// The instant a blob must not have been written after, in order to be deleted: <c>now - ttl</c>,
    /// floored to a whole second.
    /// </summary>
    /// <param name="now">The run's clock reading.</param>
    /// <param name="ttl">The retention window.</param>
    /// <returns>The threshold both the listing filter and the delete condition use.</returns>
    internal static DateTimeOffset Threshold(DateTimeOffset now, TimeSpan ttl)
    {
        DateTimeOffset threshold = now - ttl;
        return threshold - TimeSpan.FromTicks(threshold.Ticks % TimeSpan.TicksPerSecond);
    }

    /// <summary>
    /// Deletes one blob if the service agrees it is still older than <paramref name="threshold"/>.
    /// </summary>
    /// <param name="blob">The blob the listing reported as expired.</param>
    /// <param name="threshold">The instant the blob must not have been written after.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>What the service did.</returns>
    /// <remarks>
    /// The whole of the concurrency argument is the <see cref="BlobRequestConditions"/> below, which
    /// is why this is its own method: the suite drives it directly to interleave a write between
    /// the listing and the delete, which cannot be expressed through
    /// <see cref="SweepAsync"/> without a hook in production code.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="blob"/> is <see langword="null"/>.</exception>
    internal async ValueTask<BlobDisposition> DeleteIfStillExpiredAsync(
        BlobClient blob,
        DateTimeOffset threshold,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(blob);

        BlobRequestConditions conditions = new() { IfUnmodifiedSince = threshold };

        try
        {
            Response<bool> deleted = await blob
                .DeleteIfExistsAsync(DeleteSnapshotsOption.IncludeSnapshots, conditions, cancellationToken)
                .ConfigureAwait(false);

            if (!deleted.Value)
            {
                return BlobDisposition.AlreadyGone;
            }

            _metrics.BlobDeleted();
            return BlobDisposition.Deleted;
        }
        catch (RequestFailedException failure) when (failure.Status == 412)
        {
            // Status alone, not the error code: the emulator and the service are free to word
            // ConditionNotMet differently, and 412 can only be this condition — it is the only one
            // the request carries.
            return BlobDisposition.RetainedModified;
        }
    }

    private async Task<(ContainerSweep Sweep, bool Cancelled)> SweepContainerAsync(
        string name,
        DateTimeOffset threshold,
        CancellationToken cancellationToken)
    {
        BlobContainerClient container = _service.GetBlobContainerClient(name);
        Tally tally = new();

        try
        {
            await foreach (BlobItem item in container
                .GetBlobsAsync(cancellationToken: cancellationToken)
                .ConfigureAwait(false))
            {
                if (item.Properties.LastModified is not { } lastModified)
                {
                    tally.Undatable++;
                    continue;
                }

                if (lastModified > threshold)
                {
                    tally.RetainedYoung++;
                    continue;
                }

                tally.Record(
                    await DeleteIfStillExpiredAsync(container.GetBlobClient(item.Name), threshold, cancellationToken)
                        .ConfigureAwait(false));
            }
        }
        catch (RequestFailedException failure) when (failure.Status == 404)
        {
            // ContainerNotFound, and only that: the delete path swallows its own 404 through
            // DeleteIfExistsAsync, so a 404 reaching here came from the listing. A playground that
            // has taken no upload yet has no `uploads` container, and sweeping nothing is a
            // successful sweep.
            return (new ContainerSweep { Container = name, Exists = false }, Cancelled: false);
        }
        catch (OperationCanceledException)
        {
            // SIGTERM mid-container. What was deleted stays deleted and is reported; the next
            // quarter-hour's run picks up the rest, which is the whole benefit of a predicate with
            // no state behind it.
            return (tally.ToSweep(name), Cancelled: true);
        }

        return (tally.ToSweep(name), Cancelled: false);
    }

    private sealed class Tally
    {
        internal int Deleted { get; set; }

        internal int RetainedYoung { get; set; }

        internal int RetainedModified { get; set; }

        internal int AlreadyGone { get; set; }

        internal int Undatable { get; set; }

        internal void Record(BlobDisposition disposition)
        {
            switch (disposition)
            {
                case BlobDisposition.Deleted:
                    Deleted++;
                    break;
                case BlobDisposition.RetainedModified:
                    RetainedModified++;
                    break;
                case BlobDisposition.AlreadyGone:
                    AlreadyGone++;
                    break;
                case BlobDisposition.RetainedYoung:
                    RetainedYoung++;
                    break;
                case BlobDisposition.Undatable:
                    Undatable++;
                    break;
                default:
                    throw new InvalidOperationException($"unhandled blob disposition {disposition}");
            }
        }

        internal ContainerSweep ToSweep(string container) => new()
        {
            Container = container,
            Exists = true,
            Deleted = Deleted,
            RetainedYoung = RetainedYoung,
            RetainedModified = RetainedModified,
            AlreadyGone = AlreadyGone,
            Undatable = Undatable,
        };
    }
}
