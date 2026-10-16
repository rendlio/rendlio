using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

namespace Rendlio.Playground.Api.Jobs;

/// <summary>
/// The <see cref="IJobStore"/> the deployed service runs on: the two FS-16 §6 containers, read
/// through a <see cref="BlobServiceClient"/> the composition root has already authenticated.
/// </summary>
/// <remarks>
/// <para><b>It reads, and it can do nothing else.</b> There is no create, no upload and no delete
/// on this class — not even a <c>CreateIfNotExistsAsync</c>. The containers are the ops repo's Bicep seed to make;
/// the POST ladder (B2-08) writes the upload and the TTL sweep (B2-16) removes both prefixes. A
/// reader that created its own container would also be a reader that needed write authority on a
/// container holding every visitor's workbook, which is the authority FS-16 §6 spends a
/// user-delegation SAS to avoid handing out.</para>
/// <para><b>Absence is a value; everything else is an exception.</b> A missing blob is
/// <see langword="null"/> / <see langword="false"/> — the ordinary shape of a queued job and of an
/// expired one. A missing <em>container</em>, a refused token and a transient 503 all throw, and
/// the route answers <c>500</c>. The direction is what matters: a <c>404</c> tells a caller its job
/// is gone, and FS-16 §3.2 makes that answer indistinguishable from expiry, so a swallowed failure
/// would stop an island polling a conversion that is still running.</para>
/// <para><b>Which is why the 404 arm is matched on the error code and not on the status.</b>
/// <c>BlobNotFound</c> and <c>ContainerNotFound</c> are both 404s and mean opposite things here:
/// the first is the answer, the second is a storage account nobody seeded. The codes are the Blob
/// REST API's own <c>x-ms-error-code</c> values rather than a message this SDK composes, and
/// <c>BlobJobStoreTests</c> measures both against a real emulator so a drift in either spelling is
/// a red test rather than a fabricated 404.</para>
/// <para><b>The service API version is pinned</b> — see <see cref="ServiceVersion"/>.</para>
/// </remarks>
internal sealed class BlobJobStore : IJobStore
{
    /// <summary>
    /// The Blob Storage REST API version this store speaks, stated rather than inherited from the
    /// SDK default.
    /// </summary>
    /// <remarks>
    /// <para>Measured: <c>2025-05-05</c>
    /// is the ceiling of the oldest Azurite this repo names, and <c>Azure.Storage.Blobs</c> 12.29.1
    /// defaults to <c>2026-06-06</c>, which no released Azurite accepts — every request on the
    /// default comes back <c>400 InvalidHeaderValue</c>. Azure keeps accepting superseded versions
    /// indefinitely, so the floor is what has to hold.</para>
    /// <para>It is also the determinism rule pointed at the wire. Left on the default, the next
    /// <c>Azure.Storage.Blobs</c> bump would silently change the protocol this service speaks to a
    /// container holding visitors' workbooks. Raising it is an edit here, with the emulator ceiling
    /// re-measured.</para>
    /// </remarks>
    internal const BlobClientOptions.ServiceVersion ServiceVersion = BlobClientOptions.ServiceVersion.V2025_05_05;

    /// <summary>
    /// The largest <c>status.json</c> this API will read.
    /// </summary>
    /// <remarks>
    /// <para>The record is four fields this service reads and four it ignores (README, "the
    /// contract with the worker"), so 64 KiB is orders of magnitude above any record the contract
    /// describes. It is a bound rather than a limit: a poller asking for a job whose record had
    /// somehow become enormous would otherwise pull the whole thing into this service's memory,
    /// once per poll, for as long as the island keeps polling.</para>
    /// <para><b>Over the bound is refused, never truncated.</b> The read asks for one byte more
    /// than the bound, so a record at the edge is detected rather than silently cut into invalid
    /// JSON — which would surface as an unreadable record and hide the real reason.</para>
    /// </remarks>
    internal const int MaxRecordBytes = 64 * 1024;

    private readonly BlobContainerClient _results;
    private readonly BlobContainerClient _uploads;

    /// <summary>Creates the store over an already-authenticated service client.</summary>
    /// <param name="service">
    /// The blob service holding both FS-16 §6 containers. The credential is the composition root's
    /// choice, not this class's — which is what lets the fixture suite point the same code at an
    /// emulator.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="service"/> is <see langword="null"/>.</exception>
    internal BlobJobStore(BlobServiceClient service)
    {
        ArgumentNullException.ThrowIfNull(service);

        _results = service.GetBlobContainerClient(JobBlobs.ResultsContainer);
        _uploads = service.GetBlobContainerClient(JobBlobs.UploadsContainer);
    }

    /// <inheritdoc />
    public async ValueTask<byte[]?> ReadStatusAsync(string jobId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);

        try
        {
            Response<BlobDownloadResult> download = await _results
                .GetBlobClient(JobBlobs.Status(jobId))
                .DownloadContentAsync(
                    new BlobDownloadOptions { Range = new HttpRange(0, MaxRecordBytes + 1) },
                    cancellationToken)
                .ConfigureAwait(false);

            byte[] record = download.Value.Content.ToArray();

            return record.Length <= MaxRecordBytes
                ? record
                : throw new InvalidOperationException(
                    $"a job record is larger than the {MaxRecordBytes} bytes this API reads");
        }
        catch (RequestFailedException failure) when (IsBlobMissing(failure))
        {
            return null;
        }
    }

    /// <inheritdoc />
    public async ValueTask<bool> UploadExistsAsync(string jobId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);

        try
        {
            // GetProperties rather than Exists: BlobBaseClient.ExistsAsync answers `false` for a
            // missing CONTAINER as well as for a missing blob, and those are the two cases this
            // port exists to keep apart — an unseeded account would otherwise answer 404 for every
            // job, which reads as "expired or unknown" rather than as "this service could not look".
            //
            // Properties and not content, per the port's own contract: FS-16 §3.2 asks only whether
            // the job was ever accepted, and the upload is a caller's workbook.
            await _uploads.GetBlobClient(JobBlobs.Upload(jobId))
                .GetPropertiesAsync(cancellationToken: cancellationToken)
                .ConfigureAwait(false);

            return true;
        }
        catch (RequestFailedException failure) when (IsBlobMissing(failure))
        {
            return false;
        }
    }

    /// <summary>Whether a failure is "that blob is not there" and not something worse.</summary>
    /// <param name="failure">The failure the SDK raised.</param>
    /// <returns><see langword="true"/> when the blob is simply absent.</returns>
    /// <remarks>
    /// The status is checked as well as the code, so a future error code reusing the spelling on
    /// another status could not widen this arm. Internal rather than private because it is the
    /// whole of the 404-versus-500 decision: <c>BlobJobStoreTests</c> pins it directly against a
    /// fabricated <c>ContainerNotFound</c>, which is the case a real emulator cannot be asked for
    /// without deleting a container out from under a parallel run.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="failure"/> is <see langword="null"/>.</exception>
    internal static bool IsBlobMissing(RequestFailedException failure)
    {
        ArgumentNullException.ThrowIfNull(failure);

        return failure.Status == 404 && failure.ErrorCode == BlobErrorCode.BlobNotFound.ToString();
    }
}
