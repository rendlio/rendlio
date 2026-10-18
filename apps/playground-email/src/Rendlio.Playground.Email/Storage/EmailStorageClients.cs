using Azure.Core;
using Azure.Storage.Queues;

namespace Rendlio.Playground.Email.Storage;

/// <summary>
/// The queue service client this job drains through, built from whichever of
/// <see cref="EmailJobSettings"/>'s two connection shapes is configured.
/// </summary>
/// <remarks>
/// <para><b>Queues only.</b> The converter worker's twin builds blobs as well because FS-16 §5 has it
/// reading uploads and writing status documents; this job reads one queue and posts to one provider,
/// and a blob client it never used would be a dependency, an identity grant and a policy row bought
/// for nothing.</para>
/// <para><b>The same two shapes, decided the same way, as the two services already on this
/// account.</b> An account NAME plus the job's managed identity in Azure, or Azurite in the developer
/// loop. <see cref="EmailJobSettings.Read"/> has already refused a boot where both are set, and
/// refused an emulator connection string that names anything but the emulator — so no branch here can
/// reach a real account with a key.</para>
/// <para><b>The credential is only touched on the account-name branch, and that is a property of the
/// signature rather than of a comment.</b> It arrives as a FACTORY rather than as a resolved
/// <see cref="TokenCredential"/>, so the emulator branch — the developer loop, and every row in the
/// suite that starts an Azurite — never constructs a cloud identity, and a caller that has none can
/// still build a client. Handing over an already resolved credential is what the converter worker's
/// twin does, and there the same sentence is not true of the code: the argument is evaluated before
/// the branch is chosen.</para>
/// </remarks>
internal static class EmailStorageClients
{
    /// <summary>
    /// The Queue Storage REST version this job speaks, stated rather than inherited from the SDK
    /// default.
    /// </summary>
    /// <remarks>
    /// <para>The SDK's own default is newer than any released Azurite accepts, so an unpinned client
    /// answers <c>400 InvalidHeaderValue</c> against the emulator this lane's local loop prescribes
    /// while working in Azure — the one shape of breakage a hermetic suite cannot absorb. The converter
    /// worker measured that; this is the same conclusion, not a fresh guess.</para>
    /// <para>2025-05-05 rather than the newest an emulator understands, because the floor is what has
    /// to hold: it is the ceiling of the oldest Azurite this repo names (3.34.0, the image
    /// <c>apps-ci.yml</c> runs), so it works on that one and on every newer one, and Azure keeps
    /// accepting superseded API versions indefinitely. Receive-message and delete-message are the whole
    /// surface here and both long predate it.</para>
    /// <para><b>The same value the producing side pins</b> (the converter worker's
    /// <c>StorageClients.QueueServiceVersion</c>), which is not a coincidence to be tidied away later:
    /// the two halves of one queue have to agree about the wire, and a receive-message on a version the
    /// producer's send-message did not use is exactly the kind of drift that shows up as an empty queue
    /// rather than as an error. No test can compare them across two assemblies nothing references
    /// together, so each side pins its own to the value the lane README records, and a bump on one side
    /// is then an edit whoever reads the other side can see is missing.</para>
    /// </remarks>
    internal const QueueClientOptions.ServiceVersion QueueServiceVersion =
        QueueClientOptions.ServiceVersion.V2025_05_05;

    /// <summary>The public cloud's Queue Storage endpoint suffix.</summary>
    /// <remarks>
    /// A constant rather than a setting, for the reason the sibling services give: FS-16 §1 names no
    /// sovereign or air-gapped deployment, so a knob for one would be inventing infrastructure.
    /// </remarks>
    private const string PublicCloudQueueSuffix = "queue.core.windows.net";

    /// <summary>The queue service client for whichever connection shape is configured.</summary>
    /// <remarks>
    /// <b><see cref="QueueMessageEncoding.Base64"/>, and it has to be said out loud.</b> FS-16 §4
    /// specifies a "JSON body (base64 as per Azure queue convention)" and §7 puts the notification
    /// message on the same kind of queue, while <c>Azure.Storage.Queues</c> 12.x neither encodes nor
    /// decodes unless told to. The producer — the converter worker's own <c>emails</c> adapter — sets
    /// this option, so the consumer must, and the encoding is then the transport's business on both
    /// sides. It is also what makes <see cref="QueueMessageLease.Body"/> the decoded JSON FS-16 §7
    /// quotes, so <see cref="Jobs.EmailJobMessageParser"/> never sees the transport's encoding at all —
    /// which is exactly what the port promises.
    /// </remarks>
    /// <param name="settings">The validated startup settings.</param>
    /// <param name="credential">The job's managed identity, invoked only by the account-name branch.</param>
    /// <returns>The client.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No storage connection is configured.</exception>
    internal static QueueServiceClient Queues(EmailJobSettings settings, Func<TokenCredential> credential)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(credential);

        var options = new QueueClientOptions(QueueServiceVersion)
        {
            MessageEncoding = QueueMessageEncoding.Base64,
        };

        if (settings.StorageAccount is { } account)
        {
            return new QueueServiceClient(
                new Uri(string.Concat("https://", account, ".", PublicCloudQueueSuffix), UriKind.Absolute),
                credential(),
                options);
        }

        return new QueueServiceClient(Configured(settings), options);
    }

    /// <summary>The emulator connection string, or a refusal that says which invariant broke.</summary>
    private static string Configured(EmailJobSettings settings) =>
        settings.StorageEmulator

        // Unreachable: the caller only asks for a client when HasStorage, and EmailJobSettings.Read
        // fails the boot unless at most one of the two shapes is set. Stated rather than suppressed
        // with `!`, so a future third shape cannot arrive as a null reference.
        ?? throw new InvalidOperationException(
            "no storage connection is configured, which EmailJobSettings.Read should have refused at boot");
}
