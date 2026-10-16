using Azure.Core;
using Azure.Storage.Blobs;
using Azure.Storage.Queues;

namespace Rendlio.Playground.Worker.Storage;

/// <summary>
/// The blob and queue service clients the FS-16 §5 worker reads and writes through, built from
/// whichever of <see cref="WorkerSettings"/>'s two connection shapes is configured.
/// </summary>
/// <remarks>
/// <para><b>The same two shapes, decided the same way, as the API's own clients</b> (the sibling
/// <c>Rendlio.Playground.Api.Conversions.StorageClients</c>): an account NAME plus the app's managed
/// identity in Azure, or Azurite in the developer loop. <see cref="WorkerSettings.Read"/> has already
/// refused a boot where both are set, and refused an emulator connection string that names anything
/// but the emulator — so no branch here can reach a real account with a key.</para>
/// <para><b>Two services, two copies, on purpose.</b> This is a near-duplicate of the API's file and
/// stays one: the worker takes no project reference on the API (they are separate ACA apps behind one
/// storage account), and a shared library between them would be a third deployable to version. What
/// must not drift is the two pinned service versions — no test can compare them across two assemblies
/// nothing references together, so each side pins its own to the value the lane README records, and a
/// bump on one side is then an edit a reviewer can see is missing on the other.</para>
/// <para><b>The credential is only touched on the account-name branch.</b> It arrives as an already
/// resolved <see cref="TokenCredential"/> rather than being constructed here, so the emulator branch
/// needs no Azure identity to be resolvable and a test needs none either.</para>
/// <para><b>Both service versions are pinned</b> — see <see cref="BlobServiceVersion"/> and
/// <see cref="QueueServiceVersion"/>. An unpinned client sends the SDK's newest default, which no
/// released Azurite answers.</para>
/// </remarks>
internal static class StorageClients
{
    /// <summary>
    /// The Blob Storage REST version this worker speaks.
    /// </summary>
    /// <remarks>
    /// <para>The API's measurement, and its conclusion, apply unchanged here: the SDK's own default is
    /// newer than any released Azurite accepts, so an unpinned client answers
    /// <c>400 InvalidHeaderValue</c> against the emulator this lane's local loop prescribes while
    /// working in Azure — the one shape of breakage a hermetic suite cannot absorb.</para>
    /// <para>2025-05-05 rather than the newest an emulator understands, because the floor is what has
    /// to hold: it is the ceiling of the oldest Azurite this repo names (3.34.0, the image
    /// <c>apps-ci.yml</c> runs), so it works on that one and on every newer one, and Azure keeps
    /// accepting superseded API versions indefinitely. Download-to-file, upload and
    /// create-if-absent are the whole surface here and all three long predate it.</para>
    /// </remarks>
    internal const BlobClientOptions.ServiceVersion BlobServiceVersion =
        BlobClientOptions.ServiceVersion.V2025_05_05;

    /// <summary>
    /// The Queue Storage REST version this worker speaks, stated rather than inherited from the SDK
    /// default. Same value, same reason, as <see cref="BlobServiceVersion"/>.
    /// </summary>
    /// <remarks>
    /// The producing side pins the same version (the API's <c>StorageConvertJobQueue</c>), which is
    /// not a coincidence to be tidied away later: the two halves of one queue have to agree about the
    /// wire, and a receive-message on a version the producer's send-message did not use is exactly
    /// the kind of drift that shows up as an empty queue rather than as an error.
    /// </remarks>
    internal const QueueClientOptions.ServiceVersion QueueServiceVersion =
        QueueClientOptions.ServiceVersion.V2025_05_05;

    /// <summary>The public cloud's Blob Storage endpoint suffix.</summary>
    /// <remarks>
    /// A constant rather than a setting, for the reason the API's twin gives: FS-16 §1 names no
    /// sovereign or air-gapped deployment, so a knob for one would be inventing infrastructure.
    /// </remarks>
    private const string PublicCloudBlobSuffix = "blob.core.windows.net";

    /// <summary>The public cloud's Queue Storage endpoint suffix.</summary>
    private const string PublicCloudQueueSuffix = "queue.core.windows.net";

    /// <summary>The blob service client for whichever connection shape is configured.</summary>
    /// <param name="settings">The validated startup settings.</param>
    /// <param name="credential">The app's managed identity, used only by the account-name branch.</param>
    /// <returns>The client.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No storage connection is configured.</exception>
    internal static BlobServiceClient Blobs(WorkerSettings settings, TokenCredential credential)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(credential);

        var options = new BlobClientOptions(BlobServiceVersion);

        if (settings.StorageAccount is { } account)
        {
            return new BlobServiceClient(Endpoint(account, PublicCloudBlobSuffix), credential, options);
        }

        return new BlobServiceClient(Configured(settings), options);
    }

    /// <summary>The queue service client for whichever connection shape is configured.</summary>
    /// <remarks>
    /// <b><see cref="QueueMessageEncoding.Base64"/>, and it has to be said out loud.</b> FS-16 §4
    /// specifies a "JSON body (base64 as per Azure queue convention)", and
    /// <c>Azure.Storage.Queues</c> 12.x neither encodes nor decodes unless told to — while the
    /// Functions queue extension a sibling service uses decodes by default. Two halves of one queue
    /// disagreeing about that is a message the worker cannot read, so the encoding is pinned on both
    /// sides: here, and on the API's producer. It is also what makes
    /// <see cref="QueueMessageLease.Body"/> the decoded JSON that FS-16 §4 quotes, so
    /// <see cref="Jobs.JobMessageParser"/> never sees the transport's encoding at all.
    /// </remarks>
    /// <param name="settings">The validated startup settings.</param>
    /// <param name="credential">The app's managed identity, used only by the account-name branch.</param>
    /// <returns>The client.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No storage connection is configured.</exception>
    internal static QueueServiceClient Queues(WorkerSettings settings, TokenCredential credential)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(credential);

        var options = new QueueClientOptions(QueueServiceVersion)
        {
            MessageEncoding = QueueMessageEncoding.Base64,
        };

        if (settings.StorageAccount is { } account)
        {
            return new QueueServiceClient(Endpoint(account, PublicCloudQueueSuffix), credential, options);
        }

        return new QueueServiceClient(Configured(settings), options);
    }

    private static Uri Endpoint(string account, string suffix) =>
        new(string.Concat("https://", account, ".", suffix), UriKind.Absolute);

    /// <summary>The emulator connection string, or a refusal that says which invariant broke.</summary>
    private static string Configured(WorkerSettings settings) =>
        settings.StorageEmulator

        // Unreachable: the caller only asks for a client when HasStorage, and WorkerSettings.Read
        // fails the boot unless at most one of the two shapes is set. Stated rather than suppressed
        // with `!`, so a future third shape cannot arrive as a null reference.
        ?? throw new InvalidOperationException(
            "no storage connection is configured, which WorkerSettings.Read should have refused at boot");
}
