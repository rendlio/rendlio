namespace Rendlio.Playground.Api.Jobs;

/// <summary>
/// The two reads <c>GET /v1/conversions/{jobId}</c> needs from the FS-16 §6 containers.
/// </summary>
/// <remarks>
/// <para><b>Read-only by construction.</b> Nothing on this port writes, deletes or lists. The status
/// endpoint is a reader; the POST ladder that creates <c>uploads/{jobId}/in.xlsx</c> (B2-08) and the
/// TTL cleanup that removes both prefixes (B2-16) own the writes, and neither can arrive through
/// here by accident.</para>
/// <para><b>Absence is a value, not an exception.</b> Both members answer "no such blob" with
/// <see langword="null"/> / <see langword="false"/>, because for FS-16 §3.2 absence is the ordinary
/// case: it is what a job in the queue looks like, and it is what a job whose 60-minute TTL has
/// passed looks like. An exception is reserved for a container that could not be reached, which is a
/// 500 and not a 404.</para>
/// <para><b>Who implements it.</b> <see cref="BlobJobStore"/> — a <c>BlobContainerClient</c> per
/// container, over a service client the app's managed identity has authenticated. It is registered
/// only when a revision names a storage account; with none named the route answers <c>501</c> for
/// every identifier alike, which is the developer loop's state. See
/// <see cref="Endpoints.JobStatusEndpoint"/> and <see cref="JobStorageRegistration"/>.</para>
/// </remarks>
internal interface IJobStore
{
    /// <summary>Reads <c>results/{jobId}/status.json</c>.</summary>
    /// <param name="jobId">A job identifier already checked by <see cref="JobId.IsWellFormed"/>.</param>
    /// <param name="cancellationToken">Abandons the read.</param>
    /// <returns>The record's bytes, or <see langword="null"/> when the blob does not exist.</returns>
    /// <exception cref="ArgumentException"><paramref name="jobId"/> is null or blank.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was signalled.</exception>
    public ValueTask<byte[]?> ReadStatusAsync(string jobId, CancellationToken cancellationToken);

    /// <summary>Whether <c>uploads/{jobId}/in.xlsx</c> exists.</summary>
    /// <param name="jobId">A job identifier already checked by <see cref="JobId.IsWellFormed"/>.</param>
    /// <param name="cancellationToken">Abandons the read.</param>
    /// <returns><see langword="true"/> when the upload is still there.</returns>
    /// <remarks>
    /// Existence, not content: FS-16 §3.2 asks only whether the job was ever accepted, and the
    /// upload is a caller's workbook — this service does not read one back.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="jobId"/> is null or blank.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was signalled.</exception>
    public ValueTask<bool> UploadExistsAsync(string jobId, CancellationToken cancellationToken);
}
