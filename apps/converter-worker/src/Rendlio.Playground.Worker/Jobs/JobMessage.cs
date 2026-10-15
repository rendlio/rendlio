namespace Rendlio.Playground.Worker.Jobs;

/// <summary>
/// The two job kinds FS-16 §4 puts on the wire, spelled as they appear in <c>mode</c>.
/// </summary>
/// <remarks>
/// A closed set with no "unknown" member, deliberately: an unrecognised <c>mode</c> never becomes a
/// <see cref="JobMessage"/> at all — <see cref="JobMessageParser"/> refuses it, and the acceptance
/// criterion "unknown <c>mode</c> → poison-style failure with status written" is that refusal. An
/// enum member for the unknown case would have to be handled at every switch instead.
/// </remarks>
internal enum JobMode
{
    /// <summary><c>"convert"</c> — produces a document (FS-16 §5 steps 3–6).</summary>
    Convert,

    /// <summary><c>"diagnose"</c> — report only, no document anywhere (FS-16 §3.4).</summary>
    Diagnose,
}

/// <summary>
/// The <c>options</c> object of an FS-16 §4 queue message.
/// </summary>
/// <param name="Pdfa">
/// Whether the convert job asked for PDF/A. Adds <c>--format pdfa</c> to the invocation; there is no
/// <c>--pdfa</c> flag (FS-16 §5 step 3, CONFORMANCE.md row C2).
/// </param>
/// <param name="Email">
/// Where to send the result, when the submitter asked for one. Step 8 (the <c>emails</c> enqueue) is
/// B2-05; this worker carries the value to <see cref="Outputs.IJobOutputs"/> and does nothing else
/// with it. <b>It is user-identifying data and must never be logged, put in a metric dimension,
/// or written into <c>status.json</c>.</b>
/// </param>
/// <param name="MarketingOptIn">Whether the submitter opted in to marketing contact. B2-05.</param>
/// <param name="CorpusOptIn">Whether the submitter allowed the workbook into the corpus. B2-05.</param>
internal sealed record JobOptions(bool Pdfa, string? Email, bool MarketingOptIn, bool CorpusOptIn)
{
    /// <summary>The options of a message whose <c>options</c> object was absent: everything off.</summary>
    internal static readonly JobOptions None = new(Pdfa: false, Email: null, MarketingOptIn: false, CorpusOptIn: false);
}

/// <summary>
/// One FS-16 §4 queue message, after validation.
/// </summary>
/// <remarks>
/// <para>The wire shape, quoted from FS-16 §4:</para>
/// <code>
/// {
///   "schemaVersion": 1,
///   "jobId": "9f3c2d84-5f47-4d7e-9a1e-1f2b3c4d5e6f",
///   "mode": "convert",
///   "inputBlob": "uploads/9f3c2d84-.../in.xlsx",
///   "options": { "pdfa": false, "email": "a@b.example", "marketingOptIn": false, "corpusOptIn": false },
///   "enqueuedUtc": "2026-08-19T09:15:00Z"
/// }
/// </code>
/// <para>Note what is <b>not</b> in it: the workbook's original filename. FS-16 §3.1 step 10 keeps it
/// out of the report for privacy, and the API keeps it out of the message for the same reason — the
/// blob is always named <c>in.xlsx</c> and so is the worker's local copy. A worker that never
/// receives the name cannot leak it.</para>
/// </remarks>
/// <param name="JobId">
/// The job's canonical identifier. Validated as a GUID by <see cref="JobMessageParser"/> and
/// re-serialised, so it is safe as both a path segment and a blob prefix — see that type for why
/// that matters.
/// </param>
/// <param name="Mode">Which of the two contracts to run.</param>
/// <param name="InputBlob">The blob to download to <c>{workRoot}/{jobId}/in.xlsx</c>.</param>
/// <param name="Options">The submitter's choices.</param>
/// <param name="EnqueuedUtc">When the API enqueued the message.</param>
internal sealed record JobMessage(
    string JobId,
    JobMode Mode,
    string InputBlob,
    JobOptions Options,
    DateTimeOffset EnqueuedUtc)
{
    /// <summary>The only <c>schemaVersion</c> this worker accepts (FS-16 §4).</summary>
    /// <remarks>
    /// Version 2 is refused rather than best-effort parsed. A queue is a rolling deployment boundary:
    /// during a swap, an old replica will see new messages, and reading a shape it does not know
    /// would be a silent wrong answer where a refusal is a visible one.
    /// </remarks>
    internal const int SupportedSchemaVersion = 1;

    /// <summary>The name every downloaded workbook is given, whatever the blob is called.</summary>
    /// <remarks>
    /// FS-16 §5 step 2 spells the destination <c>/tmp/{jobId}/in.xlsx</c> literally, and this constant
    /// is why the acceptance criterion "original filename never appears anywhere" holds by
    /// construction rather than by discipline: nothing in the worker ever derives a local name from a
    /// blob path.
    /// </remarks>
    internal const string InputFileName = "in.xlsx";
}
