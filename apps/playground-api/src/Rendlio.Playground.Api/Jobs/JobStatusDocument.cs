using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rendlio.Playground.Api.Jobs;

/// <summary>
/// <c>results/{jobId}/status.json</c> — the worker's job record, as much of it as this API reads.
/// </summary>
/// <remarks>
/// <para><b>This is a seam, and it is recorded as an FS-16 [OPEN].</b> FS-16 §5 step 6 lists the
/// document's fields for the convert pipeline only (<c>status</c>, <c>exitCode</c>, <c>pages</c>,
/// <c>thumbnails</c>, <c>startedUtc</c>/<c>finishedUtc</c>), and §3.4 requires this endpoint to
/// answer a diagnose job with <c>reportUrl</c> alone — which it cannot do unless the document says
/// which pipeline ran. <see cref="Mode"/> is the minimal discriminator that closes that gap and the
/// README records the whole contract, so neither side guessed it silently.
/// </para>
/// <para><b>The worker writes it on the <c>done</c> record, and only there (RE-246).</b> It did not
/// until then: its <c>done</c> record was §5 step 6's list for BOTH modes, so
/// <see cref="JobRunState.Done"/> plus an absent <see cref="Mode"/> was what a finished DIAGNOSIS
/// looked like, and the consequence was one layer out in <see cref="JobStatusResolver"/> —
/// <c>resultUrl</c> and <c>thumbnails</c> for a job that rendered nothing. The producer closed it
/// (<c>JobStatus.DoneDocument</c> in <c>apps/converter-worker/</c>), which is why the reader below is
/// unchanged: the fix never belonged here.</para>
/// <para><b>An absent <see cref="Mode"/> still reads as <see cref="JobMode.Convert"/>, and that is
/// now the deliberate rest of the contract rather than the gap.</b> Two reasons it must not be
/// reversed. §5 step 6's list already describes a convert record, so a document written to it exactly
/// <i>is</i> one — and during a rolling deployment an old worker replica is still writing exactly
/// that. Reading it as diagnose would withhold a real conversion's PDF from the visitor who asked for
/// it, for the whole length of every swap. The <c>running</c> and <c>failed</c> records carry no
/// <see cref="Mode"/> either, by the same producer's decision, and nothing here reads one from
/// them.</para>
/// <para><b>Unread fields are ignored, never rejected.</b> <c>exitCode</c>, <c>pages</c> and the two
/// timestamps are the worker's and the operator's; FS-16 §3.2's response carries none of them, so
/// this API neither needs them nor may echo them. A document carrying more than this type names is
/// therefore fine — one carrying <em>less</em>, or a value outside a closed set, is not: that is a
/// worker this API cannot answer for, and <see cref="JobStatusDocumentException"/> says so rather
/// than letting a guessed field reach a caller.</para>
/// </remarks>
internal sealed record JobStatusDocument
{
    /// <summary>
    /// A self-protection bound on <see cref="Thumbnails"/>. Not a product page limit — FS-16 has
    /// its own, and a job that exceeds it fails with <see cref="JobErrorCodes.ResourceLimit"/> long
    /// before this. This is the count past which a malformed record is likelier than a real job,
    /// and it exists because every thumbnail costs one minted SAS URL in the response.
    /// </summary>
    internal const int MaxThumbnails = 512;

    /// <summary>The reader's options: camelCase, the same shape the gallery document is read with.</summary>
    private static readonly JsonSerializerOptions DocumentOptions = new(JsonSerializerDefaults.Web);

    /// <summary>Which of the four FS-16 §3.2 states the job is in.</summary>
    internal required JobRunState State { get; init; }

    /// <summary>Which pipeline produced this job — the §3.4 discriminator.</summary>
    internal required JobMode Mode { get; init; }

    /// <summary>How many page thumbnails the worker wrote, <c>thumb-1.png</c> upwards.</summary>
    internal required int Thumbnails { get; init; }

    /// <summary>
    /// The failure's code when <see cref="State"/> is <see cref="JobRunState.Failed"/>, already
    /// projected onto the closed FS-16 §3.2 set; <see langword="null"/> otherwise.
    /// </summary>
    internal string? ErrorCode { get; init; }

    /// <summary>
    /// What <see cref="ErrorCode"/> was projected FROM, when it was projected at all;
    /// <see langword="null"/> when the record's code was one this API publishes — the ordinary case.
    /// </summary>
    /// <remarks>
    /// <b>For a log, never for a body.</b> Nothing in <see cref="JobStatusResponse"/> is built from
    /// this: the wire carries <see cref="ErrorCode"/>, which is always one of the four. It is data
    /// on the record rather than a log call inside <see cref="Parse"/> so that this type stays a
    /// pure reader — the drift is then asserted as a value here and emitted once, where a logger
    /// exists, by <see cref="JobStatusResolver"/>. <see cref="JobErrorCodes.DescribeDrift"/> decides
    /// what is safe to repeat.
    /// </remarks>
    internal string? ErrorCodeDrift { get; init; }

    /// <summary>Reads a job record.</summary>
    /// <param name="json">The document's bytes, as stored.</param>
    /// <returns>The parsed record.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> is null.</exception>
    /// <exception cref="JobStatusDocumentException">The record is not one this API can answer for.</exception>
    internal static JobStatusDocument Parse(byte[] json)
    {
        ArgumentNullException.ThrowIfNull(json);

        StatusRecord? record;
        try
        {
            record = JsonSerializer.Deserialize<StatusRecord>(json, DocumentOptions);
        }
        catch (JsonException exception)
        {
            throw new JobStatusDocumentException(
                "the job record is not valid JSON, or a field it defines is of the wrong type",
                exception);
        }

        if (record is null)
        {
            throw new JobStatusDocumentException("the job record is the JSON literal null");
        }

        int thumbnails = record.Thumbnails ?? 0;
        if (thumbnails < 0 || thumbnails > MaxThumbnails)
        {
            throw new JobStatusDocumentException(
                $"the job record's thumbnail count is outside 0..{MaxThumbnails}");
        }

        JobRunState state = ParseState(record.Status);

        return new JobStatusDocument
        {
            State = state,
            Mode = ParseMode(record.Mode),
            Thumbnails = thumbnails,
            ErrorCode = state == JobRunState.Failed ? JobErrorCodes.Project(record.ErrorCode) : null,
            ErrorCodeDrift = state == JobRunState.Failed
                ? JobErrorCodes.DescribeDrift(record.ErrorCode)
                : null,
        };
    }

    private static JobRunState ParseState(string? status) => status switch
    {
        "queued" => JobRunState.Queued,
        "running" => JobRunState.Running,
        "done" => JobRunState.Done,
        "failed" => JobRunState.Failed,

        // FS-16 §3.2 publishes exactly four. A fifth would have to be either invented on the wire or
        // silently mapped onto one of the four, and both are worse than saying the record cannot be
        // answered for.
        _ => throw new JobStatusDocumentException(
            "the job record's status is not one of queued, running, done, failed"),
    };

    private static JobMode ParseMode(string? mode) => mode switch
    {
        // Absent means convert: FS-16 §5 step 6 describes the convert pipeline's record and lists no
        // discriminator, so a document written to that list exactly is a convert job — and a worker
        // replica mid-swap is still writing exactly that. See the remarks on this type.
        null => JobMode.Convert,
        "convert" => JobMode.Convert,
        "diagnose" => JobMode.Diagnose,

        // NOT defaulted to convert. Guessing wrong in that direction publishes resultUrl and
        // thumbnails for a diagnose job, which is the one thing §3.4 forbids.
        _ => throw new JobStatusDocumentException(
            "the job record's mode is present but is neither convert nor diagnose"),
    };

    /// <summary>
    /// The record's own shape. Nullable throughout so a missing member is this type's business to
    /// reject with a sentence, rather than the serialiser's to reject with a stack trace.
    /// </summary>
    private sealed record StatusRecord(
        string? Status,
        string? Mode,
        int? Thumbnails,
        [property: JsonPropertyName("errorCode")] string? ErrorCode);
}

/// <summary>The four job states FS-16 §3.2 publishes.</summary>
internal enum JobRunState
{
    /// <summary>Accepted and waiting for a worker.</summary>
    Queued,

    /// <summary>A worker has it.</summary>
    Running,

    /// <summary>Finished; the artefacts exist.</summary>
    Done,

    /// <summary>Finished; there is an error code and no artefacts.</summary>
    Failed,
}

/// <summary>Which of the two FS-16 pipelines produced a job.</summary>
internal enum JobMode
{
    /// <summary><c>POST /v1/conversions</c> — a PDF, a report and page thumbnails.</summary>
    Convert,

    /// <summary><c>POST /v1/diagnose</c> — a report, and per §3.4 nothing else.</summary>
    Diagnose,
}

/// <summary>
/// A <c>status.json</c> this API cannot answer for: not JSON, a field of the wrong type, or a value
/// outside one of FS-16 §3.2's closed sets.
/// </summary>
/// <remarks>
/// <para>Not a caller's error, and never a 404. The record is written by this suite's own worker, so
/// no request a caller is able to make can provoke it; a 404 would say the job does not exist, which
/// would be a lie about a job that does. It reaches the caller as the envelope's <c>error</c> 500 and
/// the operator as a logged exception, which is where a broken worker contract belongs.</para>
/// <para>Its own type rather than a bare <see cref="InvalidOperationException"/>, for the reason
/// <c>Rendlio.Commerce.Storage.StorageRecordException</c> gives in the other lane: a caller that
/// catches this knows the record is the problem, not the request.</para>
/// </remarks>
internal sealed class JobStatusDocumentException : Exception
{
    /// <summary>Creates an exception with no message. Present for the framework pattern only.</summary>
    internal JobStatusDocumentException()
    {
    }

    /// <summary>Creates an exception describing what the record is missing.</summary>
    /// <param name="message">What is wrong with the record. Never a value out of it.</param>
    internal JobStatusDocumentException(string message)
        : base(message)
    {
    }

    /// <summary>Creates an exception describing the record, wrapping the failure underneath.</summary>
    /// <param name="message">What is wrong with the record.</param>
    /// <param name="innerException">The failure this one explains.</param>
    internal JobStatusDocumentException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
