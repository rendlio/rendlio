using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Rendlio.Playground.Api.Jobs;

namespace Rendlio.Playground.Api.Conversions;

/// <summary>
/// The default <see cref="IUploadStore"/>: the FS-16 §6 <c>uploads</c> container, created once per
/// process on first use.
/// </summary>
/// <remarks>
/// <para><b>No key, in the deployed shape.</b> The service client is built by
/// <see cref="StorageClients"/> from whichever of the two connection shapes
/// <see cref="PlaygroundSettings"/> allowed to boot — an account NAME plus the app's managed
/// identity in Azure, Azurite in the developer loop — so there is no branch in which a production
/// storage key exists.</para>
/// <para><b>The container is created private, explicitly.</b> <c>CreateIfNotExistsAsync</c> already
/// defaults to <see cref="PublicAccessType.None"/> and this passes it anyway: FS-16 §6 puts both
/// containers behind "no anonymous access; access only via per-job read-only 1h SAS", so private is
/// a requirement of this container rather than a default it happens to inherit, and a future SDK
/// default cannot quietly widen it.</para>
/// <para><b>The upload carries the caller's bytes and nothing else about the caller.</b> Content
/// type is <c>application/octet-stream</c>, as §3.1 step 10 fixes it; there is no
/// <c>Content-Disposition</c>, no blob metadata and no tag, because the only thing this service
/// knows about the file that it is not allowed to keep is its name (§3.1 step 10: "NOT persisted
/// anywhere").</para>
/// <para><b>Overwrite is off.</b> The blob name contains a job identifier this service minted from
/// <c>Guid.NewGuid()</c> moments earlier, so a collision is not a retry — it is either a
/// catastrophic identifier failure or somebody else's job, and both are better as a 500 than as a
/// silently replaced upload.</para>
/// <para><b>The create-if-absent is shared and carries no caller's cancellation</b>, the same shape
/// as <see cref="RateLimiting.TableRateLimitCounterStore"/>: the first caller starts the create every concurrent caller then
/// awaits, each applies its own token to its own wait, and a failed create is not remembered so one
/// transient 503 does not take uploads out for the life of the process.</para>
/// </remarks>
internal sealed class BlobUploadStore : IUploadStore
{
    /// <summary>The content type FS-16 §3.1 step 10 fixes for the uploaded workbook.</summary>
    /// <remarks>
    /// Deliberately not the OOXML media type. §3.1 names this one, and it is also the honest one:
    /// the blob is opaque bytes to everything downstream of here, and a type that claimed otherwise
    /// would be a claim this service cannot make about content it does not parse.
    /// </remarks>
    internal const string UploadContentType = "application/octet-stream";

    private readonly BlobServiceClient _service;
    private readonly Lock _gate = new();

    private Task<BlobContainerClient>? _ensured;

    /// <summary>Binds the store to one account's <c>uploads</c> container.</summary>
    /// <param name="service">The service client, built from whichever connection shape is configured.</param>
    /// <exception cref="ArgumentNullException"><paramref name="service"/> is null.</exception>
    internal BlobUploadStore(BlobServiceClient service)
    {
        ArgumentNullException.ThrowIfNull(service);
        _service = service;
    }

    /// <inheritdoc />
    public async ValueTask UploadAsync(
        string jobId,
        ReadOnlyMemory<byte> content,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);

        BlobContainerClient container = await ContainerAsync(cancellationToken).ConfigureAwait(false);

        await container.GetBlobClient(JobBlobs.Upload(jobId))
            .UploadAsync(
                BinaryData.FromBytes(content),
                new BlobUploadOptions
                {
                    HttpHeaders = new BlobHttpHeaders { ContentType = UploadContentType },

                    // If-None-Match: * — what the `overwrite: false` overload sends, written out
                    // because the BlobUploadOptions overload has no such parameter and overwrites
                    // by default. See the type's remarks for why a collision must fail loudly.
                    Conditions = new BlobRequestConditions { IfNoneMatch = ETag.All },
                },
                cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>The container, with the create-if-absent done once for the process.</summary>
    private async ValueTask<BlobContainerClient> ContainerAsync(CancellationToken cancellationToken)
    {
        Task<BlobContainerClient> ensure;
        lock (_gate)
        {
            ensure = _ensured ??= EnsureAsync();
        }

        try
        {
            // The caller's token is applied to the wait, not to the shared work: one caller giving
            // up must not fail the create every other caller is waiting on.
            return await ensure.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch when (ensure.IsFaulted || ensure.IsCanceled)
        {
            lock (_gate)
            {
                if (ReferenceEquals(_ensured, ensure))
                {
                    _ensured = null;
                }
            }

            throw;
        }
    }

    private async Task<BlobContainerClient> EnsureAsync()
    {
        BlobContainerClient container = _service.GetBlobContainerClient(JobBlobs.UploadsContainer);

        // CancellationToken.None, deliberately: this task is shared, so a token from whichever
        // caller happened to be first would cancel the others' work too.
        await container.CreateIfNotExistsAsync(PublicAccessType.None, cancellationToken: CancellationToken.None)
            .ConfigureAwait(false);

        return container;
    }
}
