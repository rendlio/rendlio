namespace Rendlio.Playground.Worker.Storage;

/// <summary>
/// The blob side of FS-16 §5: fetch the input (step 2), publish the status document (steps 1, 6) and
/// upload the artefacts (step 6).
/// </summary>
/// <remarks>
/// <para>A port for the same two reasons as <see cref="IJobQueue"/>: the FS-16 §5 branches are
/// assertable without a container, which is what makes the contract suite something that runs on
/// every push, and the deployed composition stays one graph. <see cref="AzureJobBlobStore"/> is the
/// implementation the deployed worker gets.</para>
/// <para>Paths are full blob paths, composed by the worker — <c>results/{jobId}/…</c> comes from
/// <see cref="Jobs.JobStatus.ResultPath"/>, and the input path arrives on the message. <b>The first
/// segment is the container</b> and the rest is the blob within it: FS-16 §6 defines two containers,
/// and §4's <c>"inputBlob": "uploads/9f3c2d84-.../in.xlsx"</c> is where the API's own upload store
/// put it. The adapter splits on that and adds nothing of its own, so what FS-16 §5 spells is what
/// the storage account holds.</para>
/// <para><b>Only the two containers FS-16 §6 names.</b> The corpus inbox is a different container
/// with a different lifetime — <c>uploads/</c> and <c>results/</c> are wiped on the §6 15-minute
/// rule, <c>corpus-inbox</c> accumulates indefinitely — so it is <see cref="ICorpusInbox"/> and not
/// a third path here. A port that could address both would make "the worker cannot write to the
/// corpus unless the submitter opted in" a matter of reading the call sites.</para>
/// </remarks>
internal interface IJobBlobStore
{
    /// <summary>
    /// Step 2 — downloads the input workbook to the job's own directory.
    /// </summary>
    /// <param name="blobPath">The message's <c>inputBlob</c>.</param>
    /// <param name="destinationPath">
    /// Where to write it: always <c>{workRoot}/{jobId}/in.xlsx</c>. The name is the worker's, never
    /// the blob's — see <see cref="Jobs.JobMessage.InputFileName"/>.
    /// </param>
    /// <param name="cancellationToken">Cancels the download.</param>
    /// <returns>A task that completes when the file is on disk.</returns>
    public Task DownloadAsync(string blobPath, string destinationPath, CancellationToken cancellationToken);

    /// <summary>
    /// Steps 1 and 6 — writes (or overwrites) the job's status document.
    /// </summary>
    /// <remarks>
    /// Overwrite, not append or create-if-absent: a job writes <c>running</c> and then exactly one
    /// terminal document to the same path, and the browser polling it (FS-16 §3.2) must see the
    /// latest.
    /// </remarks>
    /// <param name="blobPath">From <see cref="Jobs.JobStatus.BlobPath"/>.</param>
    /// <param name="content">The UTF-8 document.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>A task that completes when the document is stored.</returns>
    public Task WriteAsync(string blobPath, ReadOnlyMemory<byte> content, CancellationToken cancellationToken);

    /// <summary>
    /// Step 6 — uploads one artefact the CLI wrote: <c>out.pdf</c>, <c>report.json</c> or a thumbnail.
    /// </summary>
    /// <remarks>
    /// A path and not a byte array: an <c>out.pdf</c> is the largest thing this service handles, the
    /// container's tmpfs is 512 MiB, and there is no reason for the whole document to exist twice.
    /// Overwrite semantics, as for <see cref="WriteAsync"/> — a redelivered job (FS-16 §4) re-uploads
    /// the same artefacts to the same paths, and the second run's are the ones to keep.
    /// </remarks>
    /// <param name="blobPath">From <see cref="Jobs.JobStatus.ResultPath"/>.</param>
    /// <param name="sourcePath">The file inside the job's own working directory.</param>
    /// <param name="cancellationToken">Cancels the upload.</param>
    /// <returns>A task that completes when the artefact is stored.</returns>
    public Task UploadAsync(string blobPath, string sourcePath, CancellationToken cancellationToken);
}
