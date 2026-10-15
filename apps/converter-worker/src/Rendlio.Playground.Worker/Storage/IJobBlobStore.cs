namespace Rendlio.Playground.Worker.Storage;

/// <summary>
/// The blob side of FS-16 §5: fetch the input (step 2) and publish the status document (steps 1, 6).
/// </summary>
/// <remarks>
/// <para>A port for the same two reasons as <see cref="IJobQueue"/>: the FS-16 §5 branches are
/// assertable without a container, and this tree may not take an <c>Azure.Storage.Blobs</c> reference
/// until the M1-queue item widens the <c>spec/dependency-policy.json</c> rows (B2-04b).</para>
/// <para>Paths are full blob paths, composed by the worker — <c>results/{jobId}/status.json</c> comes
/// from <see cref="Jobs.JobStatus.BlobPath"/>, and the input path arrives on the message. The adapter
/// resolves them against one container and adds nothing of its own, so what FS-16 §5 spells is what
/// the storage account holds.</para>
/// <para>The rest of step 6 — uploading <c>out.pdf</c>, <c>report.json</c> and the thumbnails — is
/// B2-05 and goes through <see cref="Outputs.IJobOutputs"/> rather than being added here. This port
/// stays the shape the FS-16 §4/§5 contract itself needs.</para>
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
}
