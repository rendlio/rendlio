namespace Rendlio.Playground.Api.Jobs;

/// <summary>
/// FS-16 §3.2's resolution: what a job identifier means, and what a caller is told about it.
/// </summary>
/// <remarks>
/// <para>The FS states it as three cases and this class is those three cases and nothing else:
/// no upload and no job record is <c>404</c>; an upload with no job record is <c>queued</c>;
/// otherwise the job record governs.</para>
/// <para><b>The job record is read first, and that is the resolution's own order rather than an
/// optimisation.</b> "Otherwise <c>status.json</c> governs" means the record outranks the upload
/// whenever both exist, so reading it first is what the FS says; that it also makes the common
/// case — a caller polling a job that is running or done — a single round trip is a consequence,
/// not the reason. The upload is only consulted when there is no record to govern, which is exactly
/// the <c>queued</c>-versus-<c>404</c> question.</para>
/// <para><b>Unknown and expired are the same answer, on the same path.</b> §3.2: "also after TTL
/// cleanup — expiry looks identical to unknown". Cleanup removes both prefixes, so a job whose hour
/// has passed reaches the same two misses a job that never existed does — same body, same status,
/// and the same two reads, so the two are not separable by timing either.</para>
/// </remarks>
internal static partial class JobStatusResolver
{
    /// <summary>
    /// How long a minted URL lives. FS-16 §3.2: "SAS URLs are read-only, expiry now+1h, minted per
    /// GET call."
    /// </summary>
    internal static readonly TimeSpan SasLifetime = TimeSpan.FromHours(1);

    /// <summary>Resolves one job identifier into the body <c>GET /v1/conversions/{jobId}</c> serves.</summary>
    /// <param name="jobId">A job identifier already checked by <see cref="JobId.IsWellFormed"/>.</param>
    /// <param name="store">The FS-16 §6 containers.</param>
    /// <param name="minter">Mints the <c>done</c> response's URLs.</param>
    /// <param name="logger">Where a worker's drift from the <c>status.json</c> contract is recorded.</param>
    /// <param name="mintedAt">
    /// The instant this GET was served. Read once by the caller and passed in, so every URL in one
    /// response carries one expiry — "minted per GET call" is about the call, not about the blob.
    /// </param>
    /// <param name="cancellationToken">Abandons the reads and the mints.</param>
    /// <returns>The response, or <see langword="null"/> when there is no such job.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="jobId"/> is blank.</exception>
    /// <exception cref="JobStatusDocumentException">The job record is not one this API can answer for.</exception>
    internal static async Task<JobStatusResponse?> ResolveAsync(
        string jobId,
        IJobStore store,
        IArtefactSasMinter minter,
        ILogger logger,
        DateTimeOffset mintedAt,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(minter);
        ArgumentNullException.ThrowIfNull(logger);

        byte[]? record = await store.ReadStatusAsync(jobId, cancellationToken).ConfigureAwait(false);
        if (record is null)
        {
            bool accepted = await store.UploadExistsAsync(jobId, cancellationToken).ConfigureAwait(false);
            return accepted ? new JobStatusResponse { Status = JobStatusWire.Queued } : null;
        }

        var document = JobStatusDocument.Parse(record);

        if (document.ErrorCodeDrift is { } drift)
        {
            // JobErrorCodes.Project is the one place this API rewrites a worker-supplied value
            // instead of refusing it, and what makes that defensible is that the rewrite reaches an
            // operator rather than only a caller. This line is that half. Emitted per GET because
            // the route holds nothing between polls — the same property StorageNotConfigured has —
            // and a repeated warning about a broken contract is the right failure direction.
            UnpublishedFailureCode(logger, drift);
        }

        return document.State switch
        {
            JobRunState.Queued => new JobStatusResponse { Status = JobStatusWire.Queued },
            JobRunState.Running => new JobStatusResponse { Status = JobStatusWire.Running },
            JobRunState.Failed => Failed(document),
            _ => await DoneAsync(jobId, document, minter, mintedAt, cancellationToken).ConfigureAwait(false),
        };
    }

    /// <summary>
    /// The <c>failed</c> body: a code and a sentence, and — per §3.2's "present only when
    /// <c>done</c>" — not one URL.
    /// </summary>
    private static JobStatusResponse Failed(JobStatusDocument document)
    {
        string code = document.ErrorCode ?? JobErrorCodes.InternalError;

        return new JobStatusResponse
        {
            Status = JobStatusWire.Failed,
            Error = new JobStatusError(code, JobErrorCodes.Message(code)),
        };
    }

    /// <summary>
    /// The <c>done</c> body. A convert job gets the PDF, the report and one URL per page thumbnail;
    /// a diagnose job gets the report and, per §3.4, nothing else.
    /// </summary>
    private static async Task<JobStatusResponse> DoneAsync(
        string jobId,
        JobStatusDocument document,
        IArtefactSasMinter minter,
        DateTimeOffset mintedAt,
        CancellationToken cancellationToken)
    {
        // One expiry for the whole response, computed before the first mint: a caller holding three
        // links should not find that they die a few milliseconds apart.
        DateTimeOffset expiresAt = mintedAt + SasLifetime;

        string reportUrl = await MintAsync(
            minter, JobBlobs.Report(jobId), expiresAt, cancellationToken).ConfigureAwait(false);

        if (document.Mode == JobMode.Diagnose)
        {
            // FS-16 §3.4: "the `done` response carries `reportUrl` only (never `resultUrl`/
            // `thumbnails`)". The early return is the enforcement — there is no path below this line
            // that a diagnose job can reach, so the rule cannot be lost to a later edit that adds a
            // field to the convert branch.
            return new JobStatusResponse
            {
                Status = JobStatusWire.Done,
                ReportUrl = reportUrl,
            };
        }

        string resultUrl = await MintAsync(
            minter, JobBlobs.Result(jobId), expiresAt, cancellationToken).ConfigureAwait(false);

        string[] thumbnails = new string[document.Thumbnails];
        for (int page = 1; page <= document.Thumbnails; page++)
        {
            thumbnails[page - 1] = await MintAsync(
                minter, JobBlobs.Thumbnail(jobId, page), expiresAt, cancellationToken).ConfigureAwait(false);
        }

        return new JobStatusResponse
        {
            Status = JobStatusWire.Done,
            ResultUrl = resultUrl,
            ReportUrl = reportUrl,

            // Present and empty rather than absent when the worker wrote no thumbnails: §3.2 lists
            // thumbnails among the members a `done` response carries, and an island reading
            // `body.thumbnails.length` should not have to tell "none" apart from "not this shape".
            Thumbnails = thumbnails,
        };
    }

    private static async Task<string> MintAsync(
        IArtefactSasMinter minter,
        string blobName,
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken)
    {
        // Results only. The uploads container holds a caller's own workbook and FS-16 §3.2 hands out
        // no link to it, so no grant this endpoint mints may name it.
        Uri url = await minter
            .MintReadOnlyAsync(
                new ArtefactGrant(JobBlobs.ResultsContainer, blobName, expiresAt),
                cancellationToken)
            .ConfigureAwait(false);

        return url.AbsoluteUri;
    }

    [LoggerMessage(
        EventId = 3,
        Level = LogLevel.Warning,
        Message = "A job record's failure code {Drift} is not one this API publishes; it was answered as internal_error. The worker's status.json contract has drifted.")]
    private static partial void UnpublishedFailureCode(ILogger logger, string drift);
}

/// <summary>The four <c>status</c> values FS-16 §3.2 puts on the wire, spelled once.</summary>
internal static class JobStatusWire
{
    /// <summary>Accepted; no worker has it yet.</summary>
    internal const string Queued = "queued";

    /// <summary>A worker has it.</summary>
    internal const string Running = "running";

    /// <summary>Finished, with artefacts.</summary>
    internal const string Done = "done";

    /// <summary>Finished, with an error code.</summary>
    internal const string Failed = "failed";

    /// <summary>The four, in the order FS-16 §3.2 lists them.</summary>
    internal static readonly string[] All = [Queued, Running, Done, Failed];
}
