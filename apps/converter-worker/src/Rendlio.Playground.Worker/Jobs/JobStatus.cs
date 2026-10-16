using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Rendlio.Playground.Worker.Jobs;

/// <summary>
/// The FS-16 §5 step 4 failure reasons, spelled as they appear in <c>status.json</c>.
/// </summary>
/// <remarks>
/// A closed set behind a private constructor: FS-16 §5 fixes these four, no API anywhere takes a reason as a string, so
/// a fifth cannot be written without amending the FS first. A C# <c>enum</c> would not have closed it
/// — <c>(JobFailureReason)9</c> is a legal cast and every consumer would need a runtime guard.
/// </remarks>
internal sealed class JobFailureReason
{
    /// <summary>Exit 3 — invalid input or usage (FS-10 §4, FS-16 §5 step 4).</summary>
    internal static readonly JobFailureReason InvalidInput = new("invalid_input");

    /// <summary>Exit 4 without a <c>W8109</c> — a limit other than the clock.</summary>
    internal static readonly JobFailureReason ResourceLimit = new("resource_limit");

    /// <summary>Exit 4 whose report carries <c>W8109</c> — the limit was the wall clock.</summary>
    internal static readonly JobFailureReason Timeout = new("timeout");

    /// <summary>Exit 5, the hard kill, an unusable message, or poison. Always raises an ops alert.</summary>
    internal static readonly JobFailureReason InternalError = new("internal_error");

    /// <summary>All four, in FS-16 §5 step 4 order.</summary>
    internal static readonly IReadOnlyList<JobFailureReason> All =
    [
        InvalidInput,
        ResourceLimit,
        Timeout,
        InternalError,
    ];

    private JobFailureReason(string wire)
    {
        Wire = wire;
    }

    /// <summary>The reason as it appears in <c>status.json</c> and in a metric dimension.</summary>
    internal string Wire { get; }

    /// <summary>The wire spelling, so interpolation cannot get it wrong.</summary>
    /// <returns><see cref="Wire"/>.</returns>
    public override string ToString() => Wire;
}

/// <summary>
/// Writes the three <c>results/{jobId}/status.json</c> documents of FS-16 §5.
/// </summary>
/// <remarks>
/// <para>Serialising by hand into a <see cref="Utf8JsonWriter"/> rather than through a DTO per shape:
/// the three documents have different field sets, FS-16 quotes two of them literally, and a writer
/// that spells the quoted field names in one place is easier to hold against the FS than three record
/// types plus their naming policy.</para>
/// <para><b>Nothing here may carry content.</b> A status document is fetched by the browser that
/// submitted the job (FS-16 §3.2), so it holds the job's own outcome and nothing derived from the
/// workbook: no filename, no sheet names, no report messages, no email. What the submitter gets about
/// the conversion itself is <c>report.json</c>, which the engine writes and B2-05 uploads.</para>
/// </remarks>
internal static class JobStatus
{
    /// <summary>The blob prefix FS-16 §5 step 1 writes job results under.</summary>
    internal const string ResultsPrefix = "results/";

    /// <summary>The document's name inside <see cref="ResultsPrefix"/>.</summary>
    internal const string StatusBlobName = "status.json";

    /// <summary>Step 1 — the job has been picked up.</summary>
    internal const string Running = "running";

    /// <summary>Step 6 — the CLI exited 0, 1 or 2 and the report carries the detail.</summary>
    internal const string Done = "done";

    /// <summary>Step 4 — one of the four <see cref="JobFailureReason"/> outcomes.</summary>
    internal const string Failed = "failed";

    /// <summary>
    /// The property carrying the <see cref="JobFailureReason"/> on a <see cref="Failed"/> document.
    /// </summary>
    /// <remarks>
    /// <para><b>[W-OPEN-1, RESOLVED] — the one field name here FS-16 does not quote.</b> §4 and §5
    /// spell the outcomes as <c>failed/internal_error</c>, <c>failed/invalid_input</c>,
    /// <c>failed/resource_limit</c> and <c>failed/timeout</c> — a status and a reason — but only the
    /// <c>running</c> and <c>done</c> documents appear in the FS as literal JSON, so the reason's
    /// property name is the two lanes' to settle. It is settled as <c>errorCode</c>: the name the
    /// API's reader publishes it under (<c>JobStatusDocument</c>'s record, documented in
    /// <c>apps/playground-api/README.md</c>), and the accurate one, because the value is a member of
    /// a closed four-code set rather than a sentence. A bare <c>error</c> invites the sentence — and
    /// a document carrying both a code and a human message, which the API's suite already exercises,
    /// reads correctly only when the code says it is one.</para>
    /// <para>It stays a constant so that an FS-16 amendment is one edit and not a search. What keeps
    /// the two lanes from drifting apart again is not the constant, though — it is
    /// <c>StatusAndReportTests</c>, which reads the API's reader off disk and fails when either side
    /// is renamed alone. Until that test existed both sides were free to guess, and they did: the
    /// worker wrote <c>error</c>, the API read <c>errorCode</c>, and every real failure would have
    /// surfaced to a caller as <c>internal_error</c>.</para>
    /// </remarks>
    internal const string FailureProperty = "errorCode";

    /// <summary>
    /// The instant format the two quoted documents use: <c>2026-08-19T09:15:00Z</c>.
    /// </summary>
    /// <remarks>
    /// Second precision because that is the only ISO-8601 shape FS-16 §4 actually shows, and a status
    /// document is read by a browser poll on a several-second cadence (§3.2) where a millisecond buys
    /// nothing. Durations that do need finer resolution are logged, not published.
    /// </remarks>
    internal const string InstantFormat = "yyyy-MM-dd'T'HH:mm:ss'Z'";

    /// <summary>The blob path of one of a job's results (FS-16 §6).</summary>
    /// <remarks>
    /// The single place <c>results/{jobId}/…</c> is composed, so the status document, <c>out.pdf</c>,
    /// <c>report.json</c> and the thumbnails cannot end up under two spellings of the same prefix. The
    /// FS-16 §6 layout is flat: the thumbnails are produced into <c>{workRoot}/{jobId}/thumbs/</c> but
    /// uploaded beside the rest, as <c>results/{jobId}/thumb-1.png</c>.
    /// </remarks>
    /// <param name="jobId">The job id, already validated by <see cref="JobMessageParser"/>.</param>
    /// <param name="name">The artefact's file name.</param>
    /// <returns><c>results/{jobId}/{name}</c>.</returns>
    /// <exception cref="ArgumentNullException">Either argument is <see langword="null"/>.</exception>
    internal static string ResultPath(string jobId, string name)
    {
        ArgumentNullException.ThrowIfNull(jobId);
        ArgumentNullException.ThrowIfNull(name);

        return string.Concat(ResultsPrefix, jobId, "/", name);
    }

    /// <summary>The blob path of a job's status document.</summary>
    /// <param name="jobId">The job id, already validated by <see cref="JobMessageParser"/>.</param>
    /// <returns><c>results/{jobId}/status.json</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="jobId"/> is <see langword="null"/>.</exception>
    internal static string BlobPath(string jobId) => ResultPath(jobId, StatusBlobName);

    /// <summary>
    /// Step 1: <c>{ "status": "running", "startedUtc": ... }</c>.
    /// </summary>
    /// <param name="startedUtc">When the worker picked the job up.</param>
    /// <returns>The UTF-8 document.</returns>
    internal static byte[] RunningDocument(DateTimeOffset startedUtc) =>
        Write(writer =>
        {
            writer.WriteString("status", Running);
            writer.WriteString("startedUtc", Instant(startedUtc));
        });

    /// <summary>
    /// Step 6: <c>{ "status": "done", "exitCode": 1, "pages": 12, "thumbnails": 3, "finishedUtc": ... }</c>.
    /// </summary>
    /// <param name="exitCode">The CLI's exit code — 0, 1 or 2 (FS-16 §5 step 4).</param>
    /// <param name="pages">
    /// <c>pages.count</c> from the report. Zero for a diagnose job, which writes no document
    /// (FS-09 §5).
    /// </param>
    /// <param name="thumbnails">
    /// How many thumbnails FS-16 §5 step 5 produced and step 6 uploaded, from
    /// <see cref="Outputs.IJobOutputs.PublishAsync"/>. Zero for a diagnose job, which has none by
    /// design (FS-16 §3.4), and zero for a convert job whose thumbnail run failed — which FS-16 makes
    /// a logged non-event rather than a failed job.
    /// </param>
    /// <param name="finishedUtc">When the worker finished.</param>
    /// <returns>The UTF-8 document.</returns>
    internal static byte[] DoneDocument(int exitCode, int pages, int thumbnails, DateTimeOffset finishedUtc) =>
        Write(writer =>
        {
            writer.WriteString("status", Done);
            writer.WriteNumber("exitCode", exitCode);
            writer.WriteNumber("pages", pages);
            writer.WriteNumber("thumbnails", thumbnails);
            writer.WriteString("finishedUtc", Instant(finishedUtc));
        });

    /// <summary>
    /// Step 4 / §4 poison: <c>{ "status": "failed", "errorCode": "...", "finishedUtc": ... }</c>.
    /// </summary>
    /// <param name="reason">Which of the four FS-16 §5 failures this was.</param>
    /// <param name="finishedUtc">When the worker gave up.</param>
    /// <returns>The UTF-8 document.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reason"/> is <see langword="null"/>.</exception>
    internal static byte[] FailedDocument(JobFailureReason reason, DateTimeOffset finishedUtc)
    {
        ArgumentNullException.ThrowIfNull(reason);

        return Write(writer =>
        {
            writer.WriteString("status", Failed);
            writer.WriteString(FailureProperty, reason.Wire);
            writer.WriteString("finishedUtc", Instant(finishedUtc));
        });
    }

    private static string Instant(DateTimeOffset value) =>
        value.ToUniversalTime().ToString(InstantFormat, CultureInfo.InvariantCulture);

    private static byte[] Write(Action<Utf8JsonWriter> body)
    {
        using var buffer = new MemoryStream();

        // Not indented: this is a machine document polled by a browser, and the API serves the bytes
        // the worker wrote. No BOM either — Utf8JsonWriter emits none, which is what a JSON reader on
        // the other side expects.
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = false }))
        {
            writer.WriteStartObject();
            body(writer);
            writer.WriteEndObject();
        }

        return buffer.ToArray();
    }

    /// <summary>The document as text, for a failure message or a test. UTF-8, no BOM.</summary>
    /// <param name="document">Bytes from one of the writers above.</param>
    /// <returns>The JSON text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is <see langword="null"/>.</exception>
    internal static string ToText(byte[] document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return Encoding.UTF8.GetString(document);
    }
}
