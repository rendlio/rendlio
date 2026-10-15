namespace Rendlio.Playground.Api.Conversions;

/// <summary>
/// The one write FS-16 §3.1 step 10 needs: <c>uploads/{jobId}/in.xlsx</c>.
/// </summary>
/// <remarks>
/// <para><b>Write-only by construction, and one blob wide.</b> Nothing on this port reads, lists or
/// deletes, and nothing on it names a container: the caller supplies a job identifier and the
/// adapter puts that job's workbook where <see cref="Jobs.JobBlobs"/> says it goes. The status
/// route's <see cref="Jobs.IJobStore"/> is the mirror image — read-only, over the same two
/// containers — and the TTL cleanup that removes both prefixes is B2-12's. None of the three can
/// arrive through another's port by accident.</para>
/// <para><b>No filename, no content type of the caller's choosing, no metadata.</b> §3.1 step 10
/// fixes the content type at <c>application/octet-stream</c> and is explicit that "the original
/// filename is NOT persisted anywhere and NOT passed onward" — so the signature has nowhere to put
/// one, which is stronger than remembering not to.</para>
/// <para><b>Who implements it.</b> <see cref="BlobUploadStore"/>, over the app's managed identity;
/// it is registered only when a storage connection is configured, and the ladder answers
/// <c>501 not_implemented</c> when it is not (see <c>Endpoints.ConversionEndpoint</c>).</para>
/// </remarks>
internal interface IUploadStore
{
    /// <summary>Writes the uploaded workbook.</summary>
    /// <param name="jobId">A job identifier this service has just minted.</param>
    /// <param name="content">The workbook's bytes, already checked by steps 6 and 7.</param>
    /// <param name="cancellationToken">Abandons the write.</param>
    /// <returns>A task that completes when the blob exists.</returns>
    /// <remarks>
    /// Failure is an exception, not a value. Unlike the status route's reads — where "no such blob"
    /// is the ordinary answer for a queued job — there is no ordinary reason for this write to fail,
    /// and a caller who is told 202 has to be able to rely on the workbook being there.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="jobId"/> is null or blank.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was signalled.</exception>
    public ValueTask UploadAsync(string jobId, ReadOnlyMemory<byte> content, CancellationToken cancellationToken);
}
