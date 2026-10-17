namespace Rendlio.Playground.Worker.Storage;

/// <summary>
/// The <see cref="IJobQueue"/>, <see cref="IJobBlobStore"/>, <see cref="IEmailQueue"/> and
/// <see cref="ICorpusInbox"/> registered when no Azure adapter is what resolves: every call fails
/// with an explanation.
/// </summary>
/// <remarks>
/// <para><b>Why the service boots at all without storage.</b> Neither <c>PLAY_STORAGE_ACCOUNT</c> nor
/// <c>PLAY_STORAGE_EMULATOR</c> being set is not a malformed configuration, so
/// <see cref="WorkerSettings.Read"/> does not refuse it — see
/// <see cref="WorkerSettings.HasStorage"/>. A worker that refused to boot would be a crash-looping
/// Azure Container Apps revision whose reason is buried in the platform's own diagnostics; this one
/// starts, logs, and says what is missing at the first call.</para>
/// <para><b>Why a throwing implementation rather than no registration.</b> An unregistered dependency
/// fails as an <c>InvalidOperationException</c> from the container naming an interface, which reads
/// like a wiring bug. This fails with the reason and the two settings that fix it, so the state of the
/// service is legible from its own output. It is also what makes the composition testable in full —
/// <see cref="WorkerHost"/> builds the real graph either way, and the hermetic suite replaces exactly
/// these two.</para>
/// <para><b>B2-04 registered this unconditionally</b>, because <c>apps/converter-worker/</c> was named
/// in no <c>spec/dependency-policy.json</c> <c>projects</c> list and the first
/// <c>PackageReference</c> from this tree was therefore <c>DEP008</c> — a red <em>engine</em>
/// <c>build.yml</c> for every open PR. RE-358 widened those rows and B2-04b landed
/// <see cref="AzureJobQueue"/> and <see cref="AzureJobBlobStore"/> behind them, so for those two
/// ports this type is now the unconfigured branch only. It stays the registration for
/// <see cref="IEmailQueue"/> and <see cref="ICorpusInbox"/> in every configuration: B2-05 landed
/// those ports and their call sites, and their adapters are still ahead of us.</para>
/// </remarks>
internal sealed class UnconfiguredStorage : IJobQueue, IJobBlobStore, IEmailQueue, ICorpusInbox
{
    /// <summary>The message every member fails with.</summary>
    internal const string Explanation =
        "The converter worker has no storage connection: set '" + WorkerSettings.StorageAccountKey
        + "' to the storage account name holding the FS-16 §4 queue and the §6 containers — the app's"
        + " managed identity is the credential, so there is no key to set — or, for the local"
        + " developer loop only, '" + WorkerSettings.StorageEmulatorKey + "' to an Azurite connection"
        + " string. Until one of them is set this host composes and starts, and the FS-16 §4/§5"
        + " contract runs only against an injected IJobQueue/IJobBlobStore.";

    /// <inheritdoc />
    public Task<QueueMessageLease?> ReceiveAsync(CancellationToken cancellationToken) => throw NotYet();

    /// <summary>
    /// The one member that answers instead of throwing: an unknown depth, which is what
    /// <see cref="IJobQueue.ApproximateDepthAsync"/> defines <see langword="null"/> to mean.
    /// </summary>
    /// <remarks>
    /// Deliberately not <see cref="NotYet"/>. The FS-16 §9 gauge is polled on a timer by a hosted
    /// service, so a throw here would be a warning every fifteen seconds on a revision whose only
    /// fault is the one this whole type exists to state once. "No adapter" and "the read failed" are
    /// the same fact to the gauge — nobody can say how deep the queue is — and the gauge reports
    /// nothing for both.
    /// </remarks>
    /// <param name="cancellationToken">Ignored; there is nothing to cancel.</param>
    /// <returns><see langword="null"/>, always.</returns>
    public Task<long?> ApproximateDepthAsync(CancellationToken cancellationToken) =>
        Task.FromResult<long?>(null);

    /// <inheritdoc />
    public Task DeleteAsync(QueueMessageLease lease, CancellationToken cancellationToken) => throw NotYet();

    /// <inheritdoc />
    public Task DownloadAsync(string blobPath, string destinationPath, CancellationToken cancellationToken) =>
        throw NotYet();

    /// <inheritdoc />
    public Task WriteAsync(string blobPath, ReadOnlyMemory<byte> content, CancellationToken cancellationToken) =>
        throw NotYet();

    /// <inheritdoc />
    public Task UploadAsync(string blobPath, string sourcePath, CancellationToken cancellationToken) =>
        throw NotYet();

    /// <inheritdoc />
    public Task CopyAsync(string blobPath, string sourcePath, CancellationToken cancellationToken) =>
        throw NotYet();

    /// <inheritdoc />
    public Task SendAsync(string body, CancellationToken cancellationToken) => throw NotYet();

    private static NotSupportedException NotYet() => new(Explanation);
}
