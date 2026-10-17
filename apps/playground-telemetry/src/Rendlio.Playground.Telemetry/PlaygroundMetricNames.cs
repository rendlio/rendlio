namespace Rendlio.Playground.Telemetry;

/// <summary>
/// The FS-16 §9 metric table: ten names, their label names, and the meter they are published on.
/// </summary>
/// <remarks>
/// <para><b>The names are the contract, not an implementation detail.</b> An ops dashboard, an alert
/// rule and the URS §9.5 fidelity board are written against these exact strings, so they live in one
/// place rather than at each call site — and in ONE assembly rather than one per service, which is
/// what lets a single snapshot test fail CI on a rename
/// (<c>MetricNameSnapshotTests</c>).</para>
/// <para><b>Counts, durations and codes only.</b> §9 is explicit: "NEVER file names, content, hashes,
/// IPs, or emails". A metric dimension is as public as a log line and is retained longer, so a label
/// value here is a constant from this file or a value <see cref="PlaygroundLabelValues"/> has
/// checked against a schema-pinned pattern. Nothing else ever reaches an instrument.</para>
/// </remarks>
public static class PlaygroundMetricNames
{
    /// <summary>
    /// The one meter every FS-16 §9 instrument is published on, in every playground process.
    /// </summary>
    /// <remarks>
    /// <para>One name and not one per service, so a host subscribes with a single
    /// <c>AddMeter(<see cref="MeterName"/>)</c> and a metric moving between the API, the worker and
    /// the jobs is not a dashboard change. The .NET convention is that a meter name is the producing
    /// instrumentation library, and this assembly is exactly that — the library that produces all
    /// ten. The <em>metric</em> names below are the wire contract and are §9's exactly; both facts
    /// stay true at once.</para>
    /// <para>It is deliberately not <c>rendlio_play_</c>-prefixed: a meter name is a scope, not a
    /// metric, and prefixing it would put the string in front of a dashboard reader who is looking
    /// for the names in the table below.</para>
    /// </remarks>
    public const string MeterName = "Rendlio.Playground";

    /// <summary>
    /// The instrumentation-scope version reported alongside <see cref="MeterName"/>.
    /// </summary>
    /// <remarks>
    /// Fixed here rather than read from the assembly: an assembly version moves with every release
    /// and would make the exported scope — which some backends key a series on — change for reasons
    /// unrelated to the metric table. It changes when the §9 table changes, and not before.
    /// </remarks>
    public const string MeterVersion = "1.0.0";

    /// <summary>
    /// <c>rendlio_play_uploads_total{outcome=accepted|rejected}</c> — every upload the FS-16 §3.1
    /// ladder decided, whichever way.
    /// </summary>
    public const string UploadsTotal = "rendlio_play_uploads_total";

    /// <summary>
    /// <c>rendlio_play_upload_rejected_total{reason=…}</c> — the per-rung breakdown of the
    /// rejections.
    /// </summary>
    public const string UploadRejectedTotal = "rendlio_play_upload_rejected_total";

    /// <summary>
    /// <c>rendlio_play_conversions_total{status=…}</c> — every job the worker retired, by outcome.
    /// </summary>
    public const string ConversionsTotal = "rendlio_play_conversions_total";

    /// <summary>
    /// <c>rendlio_play_conversion_duration_seconds</c> — end-to-end job duration, no labels.
    /// </summary>
    /// <remarks>
    /// Seconds, because §9 spells the unit into the name and the bucket boundaries are seconds. The
    /// worker measures a <see cref="TimeSpan"/> and converts at the call site rather than carrying
    /// milliseconds to the instrument.
    /// </remarks>
    public const string ConversionDurationSeconds = "rendlio_play_conversion_duration_seconds";

    /// <summary>
    /// <c>rendlio_play_queue_depth</c> — how many messages are waiting on the FS-16 §4 queue.
    /// </summary>
    public const string QueueDepth = "rendlio_play_queue_depth";

    /// <summary>
    /// <c>rendlio_play_engine_exit_code_total{code=0|1|2|3|4|5}</c> — the FS-10 §4 exit-code table,
    /// counted.
    /// </summary>
    public const string EngineExitCodeTotal = "rendlio_play_engine_exit_code_total";

    /// <summary>
    /// <c>rendlio_play_report_feature_status_total{feature_id,status}</c> — the URS §9.5
    /// fidelity-dashboard feed.
    /// </summary>
    /// <remarks>
    /// One increment per <c>features[]</c> entry per conversion, which is what §9's "one increment
    /// per feature occurrence aggregate from report.json" says: the ENTRY is the aggregate, and its
    /// own <c>count</c> field is not what is added. A dashboard built on the entry answers "in how
    /// many conversions was this feature approximated"; one built on <c>count</c> would answer "how
    /// many cells", which a single pathological workbook can dominate.
    /// </remarks>
    public const string ReportFeatureStatusTotal = "rendlio_play_report_feature_status_total";

    /// <summary>
    /// <c>rendlio_play_report_warning_total{code}</c> — one increment per <c>warnings[]</c> entry
    /// per conversion.
    /// </summary>
    /// <remarks>
    /// The <c>code</c> and never the <c>message</c>: FS-09 puts sheet names, cell references and
    /// chart titles in a warning's message, which is content.
    /// </remarks>
    public const string ReportWarningTotal = "rendlio_play_report_warning_total";

    /// <summary>
    /// <c>rendlio_play_emails_sent_total{template}</c> — the FS-16 §5 step 8 mail, by template.
    /// </summary>
    public const string EmailsSentTotal = "rendlio_play_emails_sent_total";

    /// <summary>
    /// <c>rendlio_play_cleanup_deleted_blobs_total</c> — how many blobs the retention sweep removed.
    /// </summary>
    public const string CleanupDeletedBlobsTotal = "rendlio_play_cleanup_deleted_blobs_total";

    /// <summary>All ten §9 names, in the order §9's table lists them.</summary>
    /// <remarks>
    /// The roster the snapshot test reads, and the reason a rename cannot be a one-line change: a
    /// name added, removed or respelled here has to be respelled in the test too, which is where a
    /// reviewer is asked whether the dashboards were moved with it.
    /// </remarks>
    public static readonly IReadOnlyList<string> All =
    [
        UploadsTotal,
        UploadRejectedTotal,
        ConversionsTotal,
        ConversionDurationSeconds,
        QueueDepth,
        EngineExitCodeTotal,
        ReportFeatureStatusTotal,
        ReportWarningTotal,
        EmailsSentTotal,
        CleanupDeletedBlobsTotal,
    ];

    /// <summary>
    /// The FS-16 §9 histogram boundaries for <see cref="ConversionDurationSeconds"/>, in seconds.
    /// </summary>
    /// <remarks>
    /// <para>Quoted from §9 exactly — "buckets 1,2,5,10,20,30,45,60,90" — and 90 is the FS-16 §5
    /// step 3 hard kill, so the top bucket's overflow is by construction the jobs that did not
    /// finish at all.</para>
    /// <para>Published from here rather than configured in each host, because a view registered with
    /// different boundaries in the API and in the worker would produce two incompatible histograms
    /// under one metric name.</para>
    /// </remarks>
    public static readonly IReadOnlyList<double> ConversionDurationSecondsBuckets =
    [
        1, 2, 5, 10, 20, 30, 45, 60, 90,
    ];
}

/// <summary>The FS-16 §9 label names — the only tag keys any instrument here carries.</summary>
/// <remarks>
/// <b>Exactly these and no others.</b> §9's table fixes each metric's label set, and a label the
/// table does not list is rejected gold-plating however useful it would be: it changes the series a
/// dashboard is written against and it widens cardinality nobody bounded. The one that had to go to
/// make that true was the worker's own <c>mode</c> dimension on
/// <see cref="PlaygroundMetricNames.ConversionsTotal"/> — see the converter worker's README,
/// W-OPEN-3.
/// </remarks>
public static class PlaygroundMetricLabels
{
    /// <summary><see cref="PlaygroundMetricNames.UploadsTotal"/>'s only label.</summary>
    public const string Outcome = "outcome";

    /// <summary><see cref="PlaygroundMetricNames.UploadRejectedTotal"/>'s only label.</summary>
    public const string Reason = "reason";

    /// <summary>
    /// Carried by <see cref="PlaygroundMetricNames.ConversionsTotal"/> and by
    /// <see cref="PlaygroundMetricNames.ReportFeatureStatusTotal"/>, with different value sets.
    /// </summary>
    public const string Status = "status";

    /// <summary><see cref="PlaygroundMetricNames.EngineExitCodeTotal"/>'s only label.</summary>
    public const string Code = "code";

    /// <summary>The registry id on <see cref="PlaygroundMetricNames.ReportFeatureStatusTotal"/>.</summary>
    public const string FeatureId = "feature_id";

    /// <summary>The W-code on <see cref="PlaygroundMetricNames.ReportWarningTotal"/>.</summary>
    public const string WarningCode = "code";

    /// <summary><see cref="PlaygroundMetricNames.EmailsSentTotal"/>'s only label.</summary>
    public const string Template = "template";
}

/// <summary>The two values of <c>rendlio_play_uploads_total</c>'s <c>outcome</c> label.</summary>
/// <remarks>
/// <b>One pair of counters for both POST ladders, with no <c>mode</c> dimension.</b> §9's names and
/// labels were written for FS-16 §3.1 and §3.4 adds none of its own, so a diagnose rejection counts
/// in exactly the same series a convert one does. Splitting them — or adding a ninth
/// <see cref="UploadRejectionReasons"/> value, or a second dimension — would be inventing part of
/// the contract this exporter and the ops dashboards read. Recorded as an FS-16 §9 <c>[OPEN]</c> in
/// the playground API's README, because it does mean a dashboard cannot tell the two ladders apart.
/// </remarks>
public static class UploadOutcomes
{
    /// <summary>FS-16 §3.1 step 12 — the job was stored, enqueued and answered 202.</summary>
    /// <remarks>A diagnose job too: §3.4 shares §3.1's ladder and therefore its step 12.</remarks>
    public const string Accepted = "accepted";

    /// <summary>Any rung of the ladder refused.</summary>
    public const string Rejected = "rejected";

    /// <summary>Both values, for the roster tests and for a reader.</summary>
    public static readonly IReadOnlyList<string> All = [Accepted, Rejected];
}

/// <summary>
/// The eight values FS-16 §9 gives <c>rendlio_play_upload_rejected_total</c>'s <c>reason</c> label,
/// each named for the FS-16 §3.1 ladder rung that refuses.
/// </summary>
public static class UploadRejectionReasons
{
    /// <summary>Step 1 — <c>PLAY_ENABLED</c> is not <c>true</c>.</summary>
    public const string Disabled = "disabled";

    /// <summary>Step 2 — over 10 MB, by the header or by the bytes that actually arrived.</summary>
    public const string Size = "size";

    /// <summary>Step 3 — the FS-16 §8.2 allowance is spent.</summary>
    public const string Rate = "rate";

    /// <summary>Step 5 — siteverify did not answer success.</summary>
    public const string Turnstile = "turnstile";

    /// <summary>Step 6 — the filename's extension is not <c>.xlsx</c> or <c>.xlsm</c>.</summary>
    public const string Extension = "extension";

    /// <summary>Step 7 — the first bytes are neither ZIP nor the CFB wrapper.</summary>
    public const string Magic = "magic";

    /// <summary>Step 7 — the CFB wrapper Excel puts an encrypted workbook in.</summary>
    public const string Encrypted = "encrypted";

    /// <summary>
    /// Step 8 — the <c>options</c> JSON is not the object §3.1 specifies, or (§3.4, diagnose only)
    /// it asked for PDF/A. One label for one rung: §9 names no second value for it.
    /// </summary>
    public const string Options = "options";

    /// <summary>Every value §9 lists, in ladder order.</summary>
    public static readonly IReadOnlyList<string> All =
        [Disabled, Size, Rate, Turnstile, Extension, Magic, Encrypted, Options];
}

/// <summary>
/// The six values FS-16 §9 gives <c>rendlio_play_conversions_total</c>'s <c>status</c> label.
/// </summary>
/// <remarks>
/// Five of them are the <c>status.json</c> spellings the worker already writes — <c>done</c> and the
/// four FS-16 §5 step 4 failure reasons — so the metric and the document a submitter polls agree by
/// construction. The sixth is §4's poison path, which writes <c>failed/internal_error</c> to the
/// document but is counted apart, because a poison rate folded into the internal-error rate cannot
/// be read.
/// </remarks>
public static class ConversionStatuses
{
    /// <summary>Exit 0, 1 or 2 — FS-16 §5 step 4's "proceed as <c>done</c>".</summary>
    public const string Done = "done";

    /// <summary>Exit 3 — invalid input or invalid usage.</summary>
    public const string InvalidInput = "invalid_input";

    /// <summary>Exit 4 without a <c>W8109</c> — a limit other than the clock.</summary>
    public const string ResourceLimit = "resource_limit";

    /// <summary>Exit 4 whose report carries <c>W8109</c> — the limit was the wall clock.</summary>
    public const string Timeout = "timeout";

    /// <summary>Exit 5, the hard kill, or a message this worker cannot use.</summary>
    public const string InternalError = "internal_error";

    /// <summary>FS-16 §4 — a message past the <c>dequeueCount</c> threshold.</summary>
    public const string Poison = "poison";

    /// <summary>Every value §9 lists, in §9's order.</summary>
    public static readonly IReadOnlyList<string> All =
        [Done, InvalidInput, ResourceLimit, Timeout, InternalError, Poison];
}

/// <summary>
/// The four values of <c>rendlio_play_report_feature_status_total</c>'s <c>status</c> label.
/// </summary>
/// <remarks>
/// FS-16 §9's list and <c>schemas/compat-report.v1.schema.json</c>'s <c>features[].status</c> enum
/// are the same four words, which is what makes this metric a faithful projection of the report
/// rather than a re-interpretation of it.
/// </remarks>
public static class FeatureStatuses
{
    /// <summary>Rendered faithfully.</summary>
    public const string Rendered = "rendered";

    /// <summary>Rendered with a documented deviation (FS-09).</summary>
    public const string Approximated = "approximated";

    /// <summary>Present and not rendered.</summary>
    public const string Unsupported = "unsupported";

    /// <summary>Detected and deliberately not printed.</summary>
    public const string Skipped = "skipped";

    /// <summary>Every value §9 lists, in §9's order.</summary>
    public static readonly IReadOnlyList<string> All = [Rendered, Approximated, Unsupported, Skipped];
}

/// <summary>
/// The six values FS-16 §9 gives <c>rendlio_play_engine_exit_code_total</c>'s <c>code</c> label —
/// the FS-10 §4 table, which §9 of that document freezes.
/// </summary>
public static class EngineExitCodes
{
    /// <summary>The lowest code FS-10 §4 defines.</summary>
    public const int Lowest = 0;

    /// <summary>The highest code FS-10 §4 defines.</summary>
    public const int Highest = 5;

    /// <summary>All six, as the label values §9 spells.</summary>
    public static readonly IReadOnlyList<string> All = ["0", "1", "2", "3", "4", "5"];

    /// <summary>Whether an exit code is one of the six §9 gives a label value for.</summary>
    /// <param name="exitCode">The child process's exit code.</param>
    /// <returns><see langword="true"/> for 0 through 5.</returns>
    /// <remarks>
    /// FS-10 §9 freezes the table at those six, so anything else did not come from the CLI's own
    /// contract — a child killed by a signal reports 128+n, and a runtime that failed to start
    /// reports its own code. Those are counted on
    /// <see cref="PlaygroundMetricNames.ConversionsTotal"/> as <c>internal_error</c>, which is what
    /// the worker concluded about them; inventing a seventh label value here would be inventing part
    /// of §9's table.
    /// </remarks>
    public static bool IsDefined(int exitCode) => exitCode is >= Lowest and <= Highest;
}
