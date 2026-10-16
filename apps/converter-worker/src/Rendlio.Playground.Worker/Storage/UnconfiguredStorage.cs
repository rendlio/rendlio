namespace Rendlio.Playground.Worker.Storage;

/// <summary>
/// The <see cref="IJobQueue"/>, <see cref="IJobBlobStore"/>, <see cref="IEmailQueue"/> and
/// <see cref="ICorpusInbox"/> registered until B2-04b lands the Azure adapters: every call fails with
/// an explanation.
/// </summary>
/// <remarks>
/// <para><b>Why the service ships without its storage adapter.</b> The FS-16 §4/§5 contract — the
/// message schema, the status documents, the invocation lines, the exit-code mapping, the hard kill,
/// poison, the tmpfs lifecycle — is all here and all tested, against the two ports. What is missing is
/// the <c>Azure.Storage.Queues</c> / <c>Azure.Storage.Blobs</c> implementation of them, and it is
/// missing for a reason outside this service: <c>apps/converter-worker/</c> is named in no
/// <c>spec/dependency-policy.json</c> <c>projects</c> list, so the first <c>PackageReference</c> from
/// this tree is <c>DEP008</c> and fails the <em>engine's</em> <c>build.yml</c> for every open PR
/// (apps/README.md, "Dependencies": "Filing the lane PR first just makes the engine's CI red for
/// everyone"). <c>spec/</c> is M1-owned and this lane may not edit it, so the widening is an M1-queue
/// item and B2-04b is the work item that consumes it.</para>
/// <para><b>Why a throwing implementation rather than no registration.</b> An unregistered dependency
/// fails as an <c>InvalidOperationException</c> from the container naming an interface, which reads
/// like a wiring bug. This fails at the first call with the reason and the work item, so the state of
/// the service is legible from its own output. It is also what makes the composition testable in full
/// — <see cref="WorkerHost"/> builds the real graph, and the suite replaces exactly these two.</para>
/// </remarks>
internal sealed class UnconfiguredStorage : IJobQueue, IJobBlobStore, IEmailQueue, ICorpusInbox
{
    /// <summary>The message every member fails with.</summary>
    internal const string Explanation =
        "The converter worker has no storage adapter yet: Azure.Storage.Queues and "
        + "Azure.Storage.Blobs cannot be referenced from apps/converter-worker/ until "
        + "spec/dependency-policy.json names its project directories (DEP008). B2-04b lands the "
        + "adapters behind that M1-queue item. Until then this host composes and starts, and the "
        + "FS-16 §4/§5 contract runs only against injected ports.";

    /// <inheritdoc />
    public Task<QueueMessageLease?> ReceiveAsync(CancellationToken cancellationToken) => throw NotYet();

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
