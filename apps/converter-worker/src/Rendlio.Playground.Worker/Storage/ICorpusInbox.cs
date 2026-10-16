namespace Rendlio.Playground.Worker.Storage;

/// <summary>
/// The FS-16 §3.1 corpus inbox: where an opted-in workbook goes, and the only path from the
/// playground into the corpus (URS PLAY-22 / COR-03).
/// </summary>
/// <remarks>
/// <para>A port of its own rather than a third prefix on <see cref="IJobBlobStore"/>, and the reason is
/// the lifetime. Both FS-16 §6 containers are wiped — <c>uploads/</c> and <c>results/</c> on the
/// 15-minute rule — and this one is "the one FS-16 store that accumulates indefinitely"
/// (FAMILY-CONTRACTS, frozen). A single port that could address both would make "nothing reaches the
/// corpus unless the submitter opted in" something a reader has to establish by auditing call sites;
/// two ports make it a registration, and <see cref="WorkerSettings.CorpusInboxEnabled"/> can leave the
/// capability out of the graph entirely.</para>
/// <para><b>B2-OPEN-1 is open</b> on which storage account hosts the container (playground, or the
/// FS-13 corpus account) and on which component performs the copy. The proposed default while it is
/// open — the worker copies, into the playground account, after the terminal status — is what this port
/// is shaped for: the adapter (B2-04b) resolves <see cref="CopyAsync"/> against a second container in
/// the same account as <see cref="IJobBlobStore"/>. If C1 rules for the FS-13 account, that is a change
/// inside the adapter and a connection setting; nothing above this line moves.</para>
/// <para>The member is <see cref="CopyAsync"/> and not another <c>UploadAsync</c> so that one type can
/// implement both ports without explicit interface implementation — which
/// <see cref="UnconfiguredStorage"/> does today and the Azure adapter may well do tomorrow, and which
/// two identical signatures would have made a resolution puzzle rather than two methods.</para>
/// </remarks>
internal interface ICorpusInbox
{
    /// <summary>
    /// Copies one opted-in workbook into the corpus inbox, before FS-16 §5 step 9 deletes it.
    /// </summary>
    /// <remarks>
    /// <para>From the local file rather than from <c>uploads/{jobId}/in.xlsx</c>, deliberately. These
    /// are the exact bytes the CLI was given — the same file, in the job's own directory, still on disk
    /// because §3.1 says the copy happens "before cleanup" — so the corpus cannot end up holding
    /// something the conversion never saw, and cannot lose the race against the §6 15-minute wipe. It
    /// also keeps the adapter a plain block-blob upload rather than a cross-container server-side copy
    /// with its own authorisation shape.</para>
    /// <para>Overwrite semantics, as everywhere else here: a redelivered job (FS-16 §4) copies the same
    /// bytes to the same path, so the destination must not accumulate a second blob per delivery.</para>
    /// </remarks>
    /// <param name="blobPath">From <see cref="CorpusInbox.BlobPath"/> — <c>xlsx/{jobId}</c>.</param>
    /// <param name="sourcePath">
    /// <c>{workRoot}/{jobId}/in.xlsx</c>. Named by the worker and never by the submitter, which is what
    /// makes "the original filename is never persisted anywhere" true of the corpus too.
    /// </param>
    /// <param name="cancellationToken">Cancels the copy.</param>
    /// <returns>A task that completes when the workbook is in the inbox.</returns>
    public Task CopyAsync(string blobPath, string sourcePath, CancellationToken cancellationToken);
}

/// <summary>
/// The FS-16 §3.1 corpus-inbox layout: container <c>corpus-inbox</c>, path <c>xlsx/{jobId}</c>.
/// </summary>
/// <remarks>
/// <para><b>Frozen.</b> This is a FAMILY-CONTRACTS row, so neither name is configurable — a revision
/// that could move them could split one corpus across two layouts, and the store is the one that is
/// never wiped. The prefix is the <em>input format</em>, not the product: FS-16 §3.1 says a future
/// engine's playground writes under its own (<c>docx/</c>), "so opt-in corpora never interleave".</para>
/// <para>The blob is named by job id alone and carries no extension: §3.1 spells the path
/// <c>xlsx/{jobId}</c>, the prefix already states the format, and a name derived from the upload would
/// be the submitter's filename — which FS-16 §3.1 step 10 keeps out of everything and which this worker
/// never receives.</para>
/// </remarks>
internal static class CorpusInbox
{
    /// <summary>The container FS-16 §3.1 names. Access-controlled; never anonymous (§6).</summary>
    internal const string ContainerName = "corpus-inbox";

    /// <summary>The format prefix for this engine's playground.</summary>
    internal const string FormatPrefix = "xlsx/";

    /// <summary>The path an opted-in workbook is copied to.</summary>
    /// <param name="jobId">The job id, already validated by <see cref="Jobs.JobMessageParser"/>.</param>
    /// <returns><c>xlsx/{jobId}</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="jobId"/> is <see langword="null"/>.</exception>
    internal static string BlobPath(string jobId)
    {
        ArgumentNullException.ThrowIfNull(jobId);
        return string.Concat(FormatPrefix, jobId);
    }
}
