using Azure.Core;
using Azure.Storage.Blobs;
using Azure.Storage.Queues;

namespace Rendlio.Playground.Api.Conversions;

/// <summary>
/// The blob and queue service clients FS-16 §3.1 steps 10 and 11 write through, built from whichever
/// of <see cref="PlaygroundSettings"/>'s two connection shapes is configured.
/// </summary>
/// <remarks>
/// <para><b>The same two shapes, decided the same way, as the §8.2 table client</b>
/// (<see cref="RateLimiting.RateLimitingServices"/>): an account NAME plus the app's managed
/// identity in Azure, or Azurite in the developer loop.
/// <see cref="PlaygroundSettings.Read"/> has already refused a boot where both are set, and refused
/// an emulator connection string that names anything but the emulator — so no branch here can reach
/// a real account with a key.</para>
/// <para><b>The credential is only touched on the account-name branch.</b> It arrives as an already
/// resolved <see cref="TokenCredential"/> rather than being constructed here, so the emulator branch
/// needs no Azure identity to be resolvable and a test needs none either.</para>
/// <para><b>Both service versions are pinned</b> — see <see cref="BlobServiceVersion"/> and
/// <see cref="StorageConvertJobQueue.PinnedServiceVersion"/>. An unpinned client sends the SDK's
/// newest default, which no released Azurite answers.</para>
/// </remarks>
internal static class StorageClients
{
    /// <summary>
    /// The Blob Storage REST version this service speaks.
    /// </summary>
    /// <remarks>
    /// <para>Same measurement, same conclusion, as the queue producer's pin: the SDK's own default
    /// is newer than any released Azurite accepts, so an unpinned client answers
    /// <c>400 InvalidHeaderValue</c> against the emulator the lane README's local loop prescribes,
    /// while working in Azure — the one shape of breakage "nothing in the local loop touches Azure"
    /// cannot absorb.</para>
    /// <para>It is also the determinism rule applied to the wire: left on the default, the next
    /// <c>Azure.Storage.Blobs</c> bump silently changes the API version this service speaks to a
    /// caller's uploaded workbook. Raising it is an edit here, with the emulator ceiling
    /// re-measured.</para>
    /// </remarks>
    internal const BlobClientOptions.ServiceVersion BlobServiceVersion =
        BlobClientOptions.ServiceVersion.V2025_05_05;

    /// <summary>The public cloud's Blob Storage endpoint suffix.</summary>
    /// <remarks>
    /// A constant rather than a setting, for the reason the table client's twin gives: FS-16 §1
    /// names no sovereign or air-gapped deployment, so a knob for one would be inventing
    /// infrastructure.
    /// </remarks>
    private const string PublicCloudBlobSuffix = "blob.core.windows.net";

    /// <summary>The public cloud's Queue Storage endpoint suffix.</summary>
    private const string PublicCloudQueueSuffix = "queue.core.windows.net";

    /// <summary>The blob service client for whichever connection shape is configured.</summary>
    /// <param name="settings">The validated startup settings.</param>
    /// <param name="credential">The app's managed identity, used only by the account-name branch.</param>
    /// <returns>The client.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="InvalidOperationException">No storage connection is configured.</exception>
    internal static BlobServiceClient Blobs(PlaygroundSettings settings, TokenCredential credential)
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
    /// <param name="settings">The validated startup settings.</param>
    /// <param name="credential">The app's managed identity, used only by the account-name branch.</param>
    /// <returns>The client.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="InvalidOperationException">No storage connection is configured.</exception>
    internal static QueueServiceClient Queues(PlaygroundSettings settings, TokenCredential credential)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(credential);

        var options = new QueueClientOptions(StorageConvertJobQueue.PinnedServiceVersion)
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
    private static string Configured(PlaygroundSettings settings) =>
        settings.StorageEmulator

        // Unreachable: the caller only asks for a client when HasStorage, and PlaygroundSettings.Read
        // fails the boot unless exactly one of the two shapes is set. Stated rather than suppressed
        // with `!`, so a future third shape cannot arrive as a null reference.
        ?? throw new InvalidOperationException(
            "no storage connection is configured, which PlaygroundSettings.Read should have refused at boot");
}
