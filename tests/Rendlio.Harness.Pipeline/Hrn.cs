using System.Globalization;
using System.Text;

namespace Rendlio.Harness.Pipeline;

/// <summary>How badly a <see cref="HrnCode"/> reads on a run: FS-13's Warning-codes "Severity" column.</summary>
internal enum HrnSeverity
{
    /// <summary>Recorded, does not by itself fail the run.</summary>
    Warn,

    /// <summary>Fails the run — harness exit code 1 (FS-13 §4.2).</summary>
    Error,
}

/// <summary>
/// One row of FS-13's Warning-codes table: the code, its severity, and its message template
/// verbatim from the FS.
/// </summary>
/// <param name="Id">The <c>HRN</c> code.</param>
/// <param name="Severity">Whether an occurrence fails the run.</param>
/// <param name="Template">
/// The message template exactly as FS-13 writes it, placeholders included. Kept as data rather than
/// interpolated at the call site so <c>Rendlio.Harness.Cli.Tests</c> can read the FS's own table and
/// compare the two — the table is the contract, so drift between them has to be a test failure and
/// not a discrepancy nobody looks for.
/// </param>
internal sealed record HrnCode(string Id, HrnSeverity Severity, string Template)
{
    /// <summary>The placeholder names the template carries, in the order they appear.</summary>
    internal IReadOnlyList<string> Placeholders =>
        [.. Template.Split('{').Skip(1).Select(part => part.Split('}')[0])];

    /// <summary>
    /// Renders the template by replacing each placeholder with the matching argument, positionally.
    /// </summary>
    /// <param name="arguments">One value per placeholder, in template order.</param>
    /// <returns>The message body, without the code prefix.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="arguments"/> is null.</exception>
    /// <exception cref="ArgumentException">The count does not match the template's placeholders.</exception>
    /// <remarks>
    /// One pass over the template, splitting on the same <c>{</c> that <see cref="Placeholders"/>
    /// splits on, so the two can never disagree about what a placeholder is. Substituting by repeated
    /// <c>Replace</c> would let an earlier argument's own text be rewritten by a later pass — an
    /// entry directory named <c>{reason}</c> is all it takes — and <c>HrnTableTests</c> asserts that
    /// no rendered message carries a brace.
    /// </remarks>
    internal string Format(params string[] arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        string[] parts = Template.Split('{');
        if (arguments.Length != parts.Length - 1)
        {
            throw new ArgumentException(
                $"{Id} takes {parts.Length - 1} argument(s) ({string.Join(", ", Placeholders)}) "
                    + $"but {arguments.Length} were given.",
                nameof(arguments));
        }

        var message = new StringBuilder(parts[0]);
        for (int index = 1; index < parts.Length; index++)
        {
            message.Append(arguments[index - 1]);

            int close = parts[index].IndexOf('}');
            message.Append(close < 0 ? string.Empty : parts[index][(close + 1)..]);
        }

        return message.ToString();
    }
}

/// <summary>One occurrence of an <see cref="HrnCode"/> on a run.</summary>
/// <param name="Code">The code.</param>
/// <param name="Message">The rendered message body.</param>
internal sealed record HarnessDiagnostic(HrnCode Code, string Message)
{
    /// <summary>The line a run writes, code first — the form every other gate in this repo uses.</summary>
    internal string Line => Code.Id + ": " + Message;

    /// <summary>Whether this occurrence fails the run (FS-13 §4.2 exit code 1).</summary>
    internal bool IsError => Code.Severity == HrnSeverity.Error;
}

/// <summary>
/// Every diagnostic the harness can emit, with its code — the whole of FS-13's Warning-codes table
/// and nothing else.
/// </summary>
/// <remarks>
/// <para><strong>Why all twenty-four are here before all twenty-four are reachable.</strong> The
/// table is the contract, not a by-product of the code that happens to emit each row. FS-13 fixes
/// the codes, the severities and the wording; a feature that lands later finds its row already
/// written and cannot quietly invent a twenty-fifth spelling of a failure the FS already named. Adding a
/// genuinely new code is an edit to FS-13's table in the same change, never a string appearing here
/// first.</para>
/// <para><strong>Why HRN and not W-anything.</strong> The <c>HRN</c> namespace sits deliberately
/// outside the engine's <c>W1xxx</c>–<c>W9xxx</c> ranges (FS-00 §8). These are diagnostics about the
/// measuring apparatus, not about a user's workbook, and they must never reach a compat
/// report: reusing an engine range would make that mistake possible by construction.</para>
/// <para><strong>What keeps that structural, now that the graph no longer does.</strong> The
/// <c>harness</c> binary reaches <c>Rendlio.Report</c> transitively, through the
/// <c>Rendlio.Ooxml</c> edge FS-13 §1.5 step 2's intake screen needs, so the claim is asserted
/// rather than assumed: nothing that emits an <c>HRN</c> binds a <c>Rendlio.Report</c> type, the
/// compiler therefore emits no assembly reference to it, and <c>HrnTableTests</c> reads that
/// reference list back off the tool assembly. This project reaches no engine assembly at all —
/// <see cref="RendlioSheetsCli"/> locates the built CLI rather than referencing it — so a
/// <c>ReportBuilder</c> here would have to arrive with a <c>ProjectReference</c> of its own.</para>
/// <para><strong>Why the table lives in this project and not in the binary that emits most of
/// it.</strong> There are three emitters and one contract. The FS-13 §7 verbs reach twenty of the
/// twenty-five rows — <c>HRN024</c> is the newest of them, and it is the scoring loop's own rather
/// than a step's, because the budget it reports belongs to the loop that timed the file and not to
/// whichever step was running when it expired. The §3 pipeline reaches step 2's three —
/// <c>HRN004</c>, <c>HRN023</c> (FS-13 <c>OPEN-36</c>) and <c>HRN025</c> — and, since step 4 and step 5, the four
/// rows no verb emits for itself: <c>HRN013</c>, because a region source is consulted inside the
/// pipeline and a verb only ever sees the diagnostic it hands back, and <c>HRN014</c>,
/// <c>HRN015</c> and <c>HRN016</c>, which are step 5's reading of a text layer. The third is the
/// export runner, which is the only thing in the tree that drives Excel and so the only thing that
/// can record <c>HRN001</c> and, since FS-13 §1.8, <c>HRN021</c>. The verbs are in
/// <c>tests/Rendlio.Harness.Cli</c>, which
/// references this project, and the pipeline is here, which cannot reference back — so the one
/// point in the graph both can read is this one. It was two readers of one table until the lift
/// (each asserted against FS-13's own text, so neither could drift); it is one now, and that is
/// what the lift bought.</para>
/// </remarks>
internal static class Hrn
{
    /// <summary>Excel COM export throws or times out twice (FS-13 §2.2 rule 1).</summary>
    internal static readonly HrnCode OracleExportFailed =
        new("HRN001", HrnSeverity.Error, "Oracle export failed for {id}: {comError}");

    /// <summary>Scoring requested before the oracle baseline exists (FS-13 §2.3).</summary>
    internal static readonly HrnCode OracleBaselineMissing =
        new("HRN002", HrnSeverity.Warn, "Oracle baseline missing for {id} under build {build}; queued");

    /// <summary>Runner or scorer sees a build other than the pinned one (FS-13 §2.3).</summary>
    internal static readonly HrnCode OracleBuildNotPinned =
        new("HRN003", HrnSeverity.Error, "Excel build {actual} does not match pinned baseline {expected}");

    /// <summary>pdfium returns an error (FS-13 §3 step 2).</summary>
    internal static readonly HrnCode RasterisationFailed =
        new("HRN004", HrnSeverity.Error, "Rasterisation failed for {pdf} page {n}");

    /// <summary>Sidecar validation failure (FS-13 §1.3).</summary>
    internal static readonly HrnCode SidecarInvalid =
        new("HRN005", HrnSeverity.Error, "meta.yaml missing or invalid for {path}: {reason}");

    /// <summary>A feature tag that is not in the registry (FS-13 §1.3 rule 3).</summary>
    internal static readonly HrnCode UnknownFeatureTag =
        new("HRN006", HrnSeverity.Error, "Feature tag {featureId} in {id} not present in spec/features.yaml");

    /// <summary>Fewer than three corpus files tag a feature (FS-13 §1.7).</summary>
    internal static readonly HrnCode CoverageGap =
        new("HRN007", HrnSeverity.Warn, "Coverage gap: {featureId} tagged in {n} corpus files (<3)");

    /// <summary>A confidential file referenced outside the confidential paths (FS-13 §1.6).</summary>
    internal static readonly HrnCode ConfidentialIsolationBreach =
        new("HRN008", HrnSeverity.Error, "Confidential file {id} referenced outside confidential runner paths");

    /// <summary>A competitor adapter reports a version other than the pinned one (FS-13 §6 rule 3).</summary>
    internal static readonly HrnCode CompetitorVersionDrift =
        new("HRN009", HrnSeverity.Warn, "Competitor {name} version drift: pinned {pinned}, found {actual}");

    /// <summary>A written score.json fails its own schema check (FS-13 §3.1).</summary>
    internal static readonly HrnCode ScoreSchemaInvalid =
        new("HRN010", HrnSeverity.Error, "score.json schema validation failed for {id}: {reason}");

    /// <summary>The oracle-vs-oracle diff of a re-baseline needs review (FS-13 §2.4 step 3).</summary>
    internal static readonly HrnCode RebaselineReviewRequired =
        new(
            "HRN011",
            HrnSeverity.Warn,
            "Re-baseline diff: {n} files changed between {oldBuild} and {newBuild}; review required");

    /// <summary>A feature exercised but not reported in the compat report (RUBRIC §8).</summary>
    internal static readonly HrnCode HonestFlaggingFailure =
        new("HRN012", HrnSeverity.Error, "Honest-flagging failure: {featureId} not reported in compat report of {id}");

    /// <summary>
    /// A FS-13 §3 step 4 region source could not produce its set — a text layer that will not read,
    /// a malformed region file, or a run with no workbook to probe.
    /// </summary>
    /// <remarks>
    /// <c>warn</c> because the commonest occurrence is legitimate: FS-13 §Fixtures' pairs are
    /// prepared PDFs with no workbook behind them, so their chart and CF probes have no source, and
    /// an error-severity row would fail every one of them under §4.2. The row exists so that an
    /// empty region list which was never read cannot be mistaken for one that was measured.
    /// </remarks>
    internal static readonly HrnCode RegionSourceUnavailable =
        new("HRN013", HrnSeverity.Warn, "Region source {source} unavailable for {id}: {reason}");

    /// <summary>A page whose text-extraction order is not settled (FS-13 §3 step 5a).</summary>
    internal static readonly HrnCode TextOrderUnreliable =
        new("HRN014", HrnSeverity.Warn, "Text order may be unreliable for {id} page {n}: {reason}");

    /// <summary>A document whose text layer the reader refused (FS-13 §3 step 5a).</summary>
    internal static readonly HrnCode TextExtractionFailed =
        new("HRN015", HrnSeverity.Error, "Text extraction failed for {id}: {reason}");

    /// <summary>A page past the text-diff alignment bound (FS-13 §3 step 5b).</summary>
    /// <remarks>
    /// <c>HRN016</c> and not <c>HRN013</c>, which this row claimed while it was written against a
    /// twelve-row table: step 4 landed first and took that id for
    /// <see cref="RegionSourceUnavailable"/>. A code is born in FS-13's Warning-codes table, so the
    /// two ids could not both stand and the one whose table row was already on <c>main</c> is the
    /// one that keeps it.
    /// </remarks>
    internal static readonly HrnCode AlignmentBoundExceeded =
        new(
            "HRN016",
            HrnSeverity.Error,
            "Text alignment bound exceeded for {id} page {n}: {oracle} x {candidate} tokens exceed "
                + "the {limit}-cell bound");

    /// <summary>A file scoring below its recorded baseline band (FS-13 §4.2 rule 3).</summary>
    /// <remarks>
    /// Error severity: a regression fails the nightly run, which is §4.2 rule 3 in so many words.
    /// A regression covered by a LIVE waiver produces no occurrence of this code at all — a waiver
    /// is not a downgraded diagnostic, it is a signed decision that this movement does not fail the
    /// run, and it is reported as its own row of the gate verdict.
    /// </remarks>
    internal static readonly HrnCode BandRegressed =
        new(
            "HRN017",
            HrnSeverity.Error,
            "Band regression for {id} under {profile}: baseline {baseline}, measured {measured}");

    /// <summary>The PR-time smoke set ran past its budget (FS-13 §4.1 rule 2).</summary>
    /// <remarks>
    /// Error severity, because §4.1 states the budget as part of the gate: a smoke set that no longer
    /// fits inside ten minutes has stopped being a PR-time gate, whatever it scored. Enforced in the
    /// verb rather than as a workflow timeout, so the failure names the budget instead of arriving
    /// as a cancelled job.
    /// </remarks>
    internal static readonly HrnCode SmokeBudgetExceeded =
        new("HRN018", HrnSeverity.Error, "Smoke budget exceeded: {elapsed} against the {budget} budget");

    /// <summary>A recorded waiver whose expiry date has passed (FS-13 §4.2 rule 3).</summary>
    /// <remarks>
    /// Warn severity, and that is not a softening of "expired waivers fail the run again": what fails
    /// the run is the regression the waiver has stopped covering, and that is an
    /// <see cref="BandRegressed"/> at error severity. This row is the reason beside it — and it is
    /// also emitted for a lapsed waiver covering nothing, which fails nothing and is dead config
    /// somebody has to look at.
    /// </remarks>
    internal static readonly HrnCode WaiverHasExpired =
        new("HRN019", HrnSeverity.Warn, "Waiver for {id} under {profile} expired on {date}");

    /// <summary>
    /// A candidate render that returned without writing a compat report (FS-13 §7,
    /// <c>pagecount</c>).
    /// </summary>
    /// <remarks>
    /// <para><strong>Why a code of its own.</strong> A scoring run already has a word for this: step
    /// 1 records <c>C-RENDER-FAIL</c> in the <c>score.json</c> it goes on to emit. A verb that emits
    /// no <c>score.json</c> has nowhere to put that finding, so before this row the only diagnostic
    /// to hand was <see cref="SidecarInvalid"/> — whose fixed text says "meta.yaml missing or
    /// invalid", which is an error-severity claim about a file that is fine and sends the operator
    /// to the wrong one.</para>
    /// <para>Error severity: the file was selected to be counted and was not counted, so a run that
    /// reported it at warn would exit 0 having measured less than it was asked to.</para>
    /// </remarks>
    internal static readonly HrnCode CandidateReportMissing =
        new(
            "HRN020",
            HrnSeverity.Error,
            "Candidate render produced no compat report for {id}: exit {exit}");

    /// <summary>
    /// A local fidelity battery file desktop Excel did not open (FS-13 §1.8).
    /// </summary>
    /// <remarks>
    /// <para>Warn severity, and the reason is what the battery is: §1.8's population is arbitrary
    /// third-party input with no licence and no provenance, so a file Excel declines is a
    /// <em>count</em> — one row of the denominator the aggregate reports — and not a defect in
    /// anything this repository owns. An error here would fail a run over a web crawl for the crawl
    /// being a crawl.</para>
    /// <para>Distinct from <see cref="OracleExportFailed"/>, which the runner records for the same
    /// attempt: <c>HRN001</c> is the rig's record of <em>why</em> an export did not happen, at error
    /// severity because a corpus baseline is owed; this is the battery's record that a handle is not
    /// in the scored population. Both are emitted, and §1.8's aggregate carries both counts.</para>
    /// </remarks>
    internal static readonly HrnCode BatteryFileNotOpened =
        new("HRN021", HrnSeverity.Warn, "Battery file {handle} not opened by Excel: {reason}");

    /// <summary>
    /// A battery artefact about to carry a file identity out of the store (FS-13 §1.8).
    /// </summary>
    /// <remarks>
    /// <para>Error severity, and it is the strongest guard in this table. §1.8's whole licence to
    /// exist is that nothing about an individual third-party file leaves the registered store: the
    /// aggregate is counts, the identities live in a ledger under the store, and the two are never
    /// the same document. A warn-severity row would let a run that leaked a path exit 0.</para>
    /// <para>Stronger than <see cref="ConfidentialIsolationBreach"/> rather than a second spelling
    /// of it. §1.6's guard admits a confidential id at a destination inside the store; this one
    /// admits no file identity in an aggregate at any destination, because an aggregate that carried
    /// one would be the per-file record §1.8 forbids even where it is written.</para>
    /// </remarks>
    internal static readonly HrnCode BatteryIdentityLeak =
        new("HRN022", HrnSeverity.Error, "Battery artefact {path} would carry a file identity: {what}");

    /// <summary>
    /// A page FS-13 §3 step 2 will not rasterise because it is larger than the harness can hold
    /// (FS-13 <c>OPEN-36</c>).
    /// </summary>
    /// <remarks>
    /// <para><strong>Not <see cref="RasterisationFailed"/>.</strong> HRN004's "When" is pdfium
    /// returning an error, and step 2 reads that as band D with a <c>C-RENDER-FAIL</c> beside it —
    /// a verdict about the document. This row is the harness declining before pdfium is asked, and
    /// the honest reading of it is that neither document was measured: a band would publish this
    /// front's own ceiling as a fidelity result, and on the oracle side as one against Excel.
    /// §3.1's finding set is closed and holds no code for "the harness could not hold it", which is
    /// <see cref="TextExtractionFailed"/>'s reason too.</para>
    /// <para>Error severity, matching <see cref="TextExtractionFailed"/> and for the same reason: a
    /// corpus file with no verdict is not a corpus file that passed, and §4.2's nightly gate is a
    /// statement about every file it was given. Whether it should instead be §4.2's exit 2 — the
    /// apparatus meeting a document rather than the corpus speaking — is the half of
    /// <c>OPEN-36</c> left open, exactly as <c>OPEN-22</c> leaves it for HRN015.</para>
    /// </remarks>
    internal static readonly HrnCode RasterBudgetExceeded =
        new(
            "HRN023",
            HrnSeverity.Error,
            "Raster budget exceeded for {pdf} page {n}: {w} x {h} px exceed the {limit}-pixel page budget");

    /// <summary>
    /// A corpus file still inside FS-13 §3 when its per-file budget expired (FS-13 <c>OPEN-37</c>).
    /// </summary>
    /// <remarks>
    /// <para><strong>Not <see cref="RasterBudgetExceeded"/>, and the pair is the point.</strong>
    /// HRN023 is a bound this code can decide <em>before</em> it allocates — an arithmetic property
    /// of a page, the same on every machine. This one is a bound nobody can decide in advance: the
    /// same document on the same box scored on a quiet machine and did not on a busy one (FS-13
    /// <c>OPEN-37</c>, measured 2026-12-04), so what it reports is how long this run waited and not
    /// what the document is. Both end the same way — the file is not measured on either side, takes
    /// no band and no finding — because §3.1's set is closed and a band nobody measured would
    /// publish this front's own patience as a fidelity result.</para>
    /// <para>Error severity, matching its two neighbours <see cref="RasterBudgetExceeded"/> and
    /// <see cref="TextExtractionFailed"/>: a corpus file with no verdict is not a corpus file that
    /// passed. Which exit code carries it is the scoring loop's, and it is §4.2's exit 2 — the
    /// apparatus running out of patience with a document is not the corpus speaking.</para>
    /// <para>The message names the budget and not the elapsed time, unlike
    /// <see cref="SmokeBudgetExceeded"/>. A run abandons the file <em>at</em> the budget, so an
    /// elapsed figure here would always be the budget read back, to within a scheduler tick — and a
    /// number that varies by a tick between two runs over one corpus is drift in a log that is
    /// otherwise diffable.</para>
    /// </remarks>
    internal static readonly HrnCode ScoringBudgetExceeded =
        new(
            "HRN024",
            HrnSeverity.Error,
            "Scoring budget exceeded for {id}: FS-13 §3 was still running after the {budget} budget");

    /// <summary>
    /// Two documents of equal length and more pages than are compared in the time a file has
    /// (<see cref="RasterConstants.MaxDocumentPages"/>).
    /// </summary>
    /// <remarks>
    /// Error severity, as <see cref="RasterBudgetExceeded"/>, whose limit is one page's: neither side is compared,
    /// so there is no band. Page 1 is measured by itself and keeps its row in the table.
    /// </remarks>
    internal static readonly HrnCode DocumentTooLong =
        new(
            "HRN025",
            HrnSeverity.Error,
            "Document too long for {id}: {n} pages exceed the {limit} pages that are compared");

    /// <summary>The whole table, in code order. Every diagnostic the harness can emit comes from here.</summary>
    internal static readonly IReadOnlyList<HrnCode> All =
    [
        OracleExportFailed,
        OracleBaselineMissing,
        OracleBuildNotPinned,
        RasterisationFailed,
        SidecarInvalid,
        UnknownFeatureTag,
        CoverageGap,
        ConfidentialIsolationBreach,
        CompetitorVersionDrift,
        ScoreSchemaInvalid,
        RebaselineReviewRequired,
        HonestFlaggingFailure,
        RegionSourceUnavailable,
        TextOrderUnreliable,
        TextExtractionFailed,
        AlignmentBoundExceeded,
        BandRegressed,
        SmokeBudgetExceeded,
        WaiverHasExpired,
        CandidateReportMissing,
        BatteryFileNotOpened,
        BatteryIdentityLeak,
        RasterBudgetExceeded,
        ScoringBudgetExceeded,
        DocumentTooLong,
    ];

    /// <summary>HRN001 — an export that threw, or timed out twice (FS-13 §2.2 rule 1).</summary>
    /// <param name="id">The corpus id whose export failed.</param>
    /// <param name="comError">What Excel said, on one line.</param>
    /// <returns>The diagnostic.</returns>
    internal static HarnessDiagnostic ExportFailed(string id, string comError) =>
        new(OracleExportFailed, OracleExportFailed.Format(id, comError));

    /// <summary>HRN002 — no oracle for this id under the build being scored or exported (§2.3).</summary>
    /// <param name="id">The corpus id.</param>
    /// <param name="build">The baseline directory, <c>&lt;build&gt;-&lt;channelCode&gt;</c>.</param>
    /// <returns>The diagnostic.</returns>
    internal static HarnessDiagnostic BaselineMissing(string id, string build) =>
        new(OracleBaselineMissing, OracleBaselineMissing.Format(id, build));

    /// <summary>HRN003 — a build other than the one the config pins (§2.3).</summary>
    /// <param name="actual">The build asked for, or the one the rig reported.</param>
    /// <param name="expected">The pinned baseline.</param>
    /// <returns>The diagnostic.</returns>
    internal static HarnessDiagnostic BuildNotPinned(string actual, string expected) =>
        new(OracleBuildNotPinned, OracleBuildNotPinned.Format(actual, expected));

    /// <summary>HRN008 — a confidential file about to leave the confidential paths (§1.6).</summary>
    /// <param name="id">The corpus id.</param>
    /// <returns>The diagnostic.</returns>
    internal static HarnessDiagnostic ConfidentialBreach(string id) =>
        new(ConfidentialIsolationBreach, ConfidentialIsolationBreach.Format(id));

    /// <summary>
    /// HRN011 — the oracle-vs-oracle diff of a re-baseline needs human review (§2.4 step 3).
    /// </summary>
    /// <param name="changed">
    /// How many files came out worse than band A, which is §2.4 step 3's own criterion for "changed":
    /// every one of them goes to review. Not the number of files compared, and not the number whose
    /// bytes differ — two builds that lay out one file a quarter of a point apart differ in their
    /// bytes and in nothing a reviewer is being asked about.
    /// </param>
    /// <param name="oldBuild">The retiring baseline, <c>&lt;build&gt;-&lt;channelCode&gt;</c>.</param>
    /// <param name="newBuild">The proposed baseline, in the same form.</param>
    /// <returns>The diagnostic.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <remarks>
    /// Warn severity, which is FS-13's table and is the right reading: a re-baseline diff that found
    /// changes is the procedure working, not a failure. What must not happen silently is the pin
    /// move that follows, and that is refused by the configuration rather than by this code —
    /// <c>Rendlio.Harness.Cli.RebaselineLog</c>.
    /// </remarks>
    internal static HarnessDiagnostic RebaselineDiff(int changed, string oldBuild, string newBuild)
    {
        ArgumentNullException.ThrowIfNull(oldBuild);
        ArgumentNullException.ThrowIfNull(newBuild);

        return new HarnessDiagnostic(
            RebaselineReviewRequired,
            RebaselineReviewRequired.Format(
                changed.ToString(CultureInfo.InvariantCulture),
                oldBuild,
                newBuild));
    }

    /// <summary>
    /// HRN004 — pdfium could not produce one page of one document (FS-13 §3 step 2).
    /// </summary>
    /// <param name="pdf">
    /// The document, named the way the run names it: repo-relative for a committed fixture, the
    /// corpus id's file for a corpus entry. A bare <c>candidate.pdf</c> would not say whose.
    /// </param>
    /// <param name="page">
    /// The 1-based page that failed. A document pdfium cannot open at all fails on page 1 — the
    /// first unit of work the rasteriser asks for and does not get — rather than on a page number
    /// invented for the occasion; FS-13's template is page-scoped, so the honest reading is the one
    /// that fills the slot with a page that really did not come out.
    /// </param>
    /// <returns>The diagnostic.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pdf"/> is null.</exception>
    internal static HarnessDiagnostic Rasterisation(string pdf, int page)
    {
        ArgumentNullException.ThrowIfNull(pdf);

        return new HarnessDiagnostic(
            RasterisationFailed,
            RasterisationFailed.Format(pdf, page.ToString(CultureInfo.InvariantCulture)));
    }

    /// <summary>
    /// HRN023 — one page is past <see cref="RasterConstants.MaxPagePixels"/>, so FS-13 §3 step 2
    /// did not rasterise the document (FS-13 <c>OPEN-36</c>).
    /// </summary>
    /// <param name="pdf">The document, named the way <see cref="Rasterisation"/> names it.</param>
    /// <param name="page">
    /// The 1-based page that is over the budget. The first one in page order, because the refusal is
    /// the document's and not the page's — a second page over the same budget changes nothing a
    /// reader would act on, and a list of them would read as a count of defects.
    /// </param>
    /// <param name="widthPt">The page's media-box width in points, as pdfium reports it.</param>
    /// <param name="heightPt">Its media-box height in points.</param>
    /// <returns>The diagnostic.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pdf"/> is null.</exception>
    /// <remarks>
    /// The extent is reported in <strong>pixels</strong> and not in points, though points are the
    /// media box's own unit and FS-00 §6's unit for everything else: the budget is a pixel count, and
    /// a message that named the ceiling in pixels beside a page in points would ask its reader to do
    /// the conversion before they could see which side of it the page fell. The points are in the
    /// line beneath, which is where the run says why.
    /// </remarks>
    internal static HarnessDiagnostic RasterBudget(string pdf, int page, double widthPt, double heightPt)
    {
        ArgumentNullException.ThrowIfNull(pdf);

        return new HarnessDiagnostic(
            RasterBudgetExceeded,
            RasterBudgetExceeded.Format(
                pdf,
                page.ToString(CultureInfo.InvariantCulture),
                Pixels(widthPt),
                Pixels(heightPt),
                RasterConstants.MaxPagePixels.ToString(CultureInfo.InvariantCulture)));
    }

    /// <summary>One media-box length as a whole number of pixels, for <see cref="RasterBudget"/>.</summary>
    /// <param name="points">The length in points.</param>
    /// <returns>The pixel count, rounded as FS-13 §3 step 2's conversion rounds.</returns>
    /// <remarks>
    /// In <see langword="double"/> rather than through <see cref="RasterConstants.ToPixels"/>: a page
    /// this diagnostic exists for can carry a media box whose pixel width does not fit an
    /// <see langword="int"/>, and a diagnostic that overflowed while saying a page was too large
    /// would name a negative width.
    /// </remarks>
    private static string Pixels(double points) =>
        Math.Round(points * RasterConstants.PixelsPerPoint, MidpointRounding.AwayFromZero)
            .ToString("F0", CultureInfo.InvariantCulture);

    /// <summary>HRN005 — a sidecar that is missing, unreadable, or violates a §1.3 rule.</summary>
    /// <param name="path">The entry, named relative to the corpus root.</param>
    /// <param name="reason">What is wrong, in one clause.</param>
    /// <returns>The diagnostic.</returns>
    internal static HarnessDiagnostic Sidecar(string path, string reason) =>
        new(SidecarInvalid, SidecarInvalid.Format(path, reason));

    /// <summary>
    /// HRN009 — a competitor build reports a version other than the one <c>tools/competitors.lock.json</c>
    /// pins (FS-13 §6 rule 3).
    /// </summary>
    /// <param name="name">The competitor, by the <c>name</c> its lock row carries.</param>
    /// <param name="pinned">The pinned version.</param>
    /// <param name="actual">The version the build reported at start-up.</param>
    /// <returns>The diagnostic.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <remarks>
    /// <para>Warn severity, which FS-13's table fixes and which is the right one: the build is
    /// measurable and the measurement is real, it is just not the measurement the lock says was
    /// asked for. Refusing would leave a scoreboard with no figure at all for a competitor whose
    /// container was rebuilt under one tag.</para>
    /// <para><strong>The document records the pin, not what drifted.</strong> §6 rule 3 asks for
    /// both halves in different places: "Every competitor <c>score.json</c> records the pinned
    /// version; a runtime version mismatch is HRN009." §3.1's key set is closed and HRN010 refuses a
    /// document carrying anything else, so this diagnostic could not go into <c>score.json</c> even
    /// if the rule wanted it there — the run's log is where it goes, and the pin in the document is
    /// what makes the pair legible: the document says which build was asked for, and the log beside
    /// it says which one answered.</para>
    /// </remarks>
    internal static HarnessDiagnostic CompetitorDrift(string name, string pinned, string actual)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(pinned);
        ArgumentNullException.ThrowIfNull(actual);

        return new HarnessDiagnostic(
            CompetitorVersionDrift,
            CompetitorVersionDrift.Format(name, pinned, actual));
    }

    /// <summary>HRN006 — a feature tag absent from the registry.</summary>
    /// <param name="featureId">The tag as written in the sidecar.</param>
    /// <param name="id">The corpus id carrying it.</param>
    /// <returns>The diagnostic.</returns>
    internal static HarnessDiagnostic UnknownTag(string featureId, string id) =>
        new(UnknownFeatureTag, UnknownFeatureTag.Format(featureId, id));

    /// <summary>HRN007 — a feature tagged by fewer than three corpus files.</summary>
    /// <param name="featureId">The under-covered feature.</param>
    /// <param name="count">How many files tag it.</param>
    /// <returns>The diagnostic.</returns>
    internal static HarnessDiagnostic Coverage(string featureId, int count) =>
        new(CoverageGap, CoverageGap.Format(featureId, count.ToString(CultureInfo.InvariantCulture)));

    /// <summary>
    /// HRN012 — one thing RUBRIC §8 required a file's compat report to say, and it did not.
    /// </summary>
    /// <param name="subject">
    /// What was not reported: a feature id for §8's tag arm, and
    /// <c>fonts.substitutions[requested=&lt;family&gt;]</c> for its <c>ofl-only</c> clause. FS-13's
    /// template names the slot <c>{featureId}</c> because the arm it was written for has one; the
    /// second arm's subject is a record rather than a feature, and FS-13 <c>OPEN-30</c> is where a
    /// slot of its own would be decided.
    /// </param>
    /// <param name="corpusId">The file, by its FS-13 §1.3 id or its fixture id.</param>
    /// <returns>The diagnostic.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <remarks>
    /// Error severity, so one occurrence fails the run (FS-13 §4.2 exit code 1). RUBRIC §8 makes
    /// that unconditional — "any honest-flagging failure is a release blocker at every gate,
    /// regardless of visual scores" — so there is no threshold to reach and no band that excuses it.
    /// </remarks>
    internal static HarnessDiagnostic HonestFlagging(string subject, string corpusId)
    {
        ArgumentNullException.ThrowIfNull(subject);
        ArgumentNullException.ThrowIfNull(corpusId);

        return new HarnessDiagnostic(
            HonestFlaggingFailure,
            HonestFlaggingFailure.Format(subject, corpusId));
    }

    /// <summary>
    /// HRN013 — a FS-13 §3 step 4 region source that could not produce its set.
    /// </summary>
    /// <param name="source">
    /// The source, by its <see cref="IRegionSource.Name"/>. A run consults three, and a diagnostic
    /// that did not say which would leave a reader unable to tell "no workbook was probed" from
    /// "the oracle's text layer would not read".
    /// </param>
    /// <param name="corpusId">The file the run is about — FS-13 §1.3's id, or a fixture id.</param>
    /// <param name="reason">Why the source could not run, in one clause.</param>
    /// <returns>The diagnostic.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal static HarnessDiagnostic RegionSource(string source, string corpusId, string reason)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(corpusId);
        ArgumentNullException.ThrowIfNull(reason);

        return new HarnessDiagnostic(
            RegionSourceUnavailable,
            RegionSourceUnavailable.Format(source, corpusId, reason));
    }

    /// <summary>
    /// HRN014 — one page carries text whose extraction order FS-13 OPEN-3 has not settled.
    /// </summary>
    /// <param name="id">The file, by its FS-13 §1.3 id or its fixture id.</param>
    /// <param name="page">The 1-based page.</param>
    /// <param name="reason">Which document, what was observed, and the Open row to read.</param>
    /// <returns>The diagnostic.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> or <paramref name="reason"/> is null.</exception>
    /// <remarks>
    /// Warn severity, because the page <em>is</em> measured: OPEN-3's documented fallback is that
    /// step 5a runs the FS rule as written and records the deviation, never that it silently
    /// misorders and never that it refuses. An error here would fail every run over a right-to-left
    /// corpus file on a question nobody has answered yet.
    /// </remarks>
    internal static HarnessDiagnostic TextOrder(string id, int page, string reason)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(reason);

        return new HarnessDiagnostic(
            TextOrderUnreliable,
            TextOrderUnreliable.Format(id, page.ToString(CultureInfo.InvariantCulture), reason));
    }

    /// <summary>
    /// HRN015 — one document's text layer could not be read at all.
    /// </summary>
    /// <param name="id">The file, by its FS-13 §1.3 id or its fixture id.</param>
    /// <param name="reason">Which document it was and what the reader said.</param>
    /// <returns>The diagnostic.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> or <paramref name="reason"/> is null.</exception>
    /// <remarks>
    /// Error severity and no finding, for <see cref="AlignmentBound"/>'s reason: FS-13 §3.1's closed
    /// set has no code for "the harness could not read it", and <c>C-GARBLED</c> would attribute the
    /// reader's limit to the engine — the more so on the oracle side, where the honest reading is a
    /// bad baseline rather than a bad render. The side is in the reason because the two mean
    /// opposite things and there is one template. FS-13 OPEN-22 carries the decision.
    /// </remarks>
    /// <seealso cref="RegionSource"/>
    internal static HarnessDiagnostic TextExtraction(string id, string reason)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(reason);

        return new HarnessDiagnostic(TextExtractionFailed, TextExtractionFailed.Format(id, reason));
    }

    /// <summary>
    /// HRN016 — one page's two token sequences are past the step-5b alignment bound.
    /// </summary>
    /// <param name="id">The file, by its FS-13 §1.3 id or its fixture id.</param>
    /// <param name="page">The 1-based page that was not aligned.</param>
    /// <param name="oracleTokens">How many tokens the oracle page has.</param>
    /// <param name="candidateTokens">How many the candidate page has.</param>
    /// <returns>The diagnostic.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> is null.</exception>
    /// <remarks>
    /// Error severity, so the run fails (FS-13 §4.2 exit code 1). A page the harness declined to
    /// align has no verdict to give, and a run that reported band A over it would be reporting the
    /// bound rather than the file. Both counts and the bound are in the message because the reader
    /// who has to decide whether to raise the bound cannot decide it from "exceeded".
    /// </remarks>
    internal static HarnessDiagnostic AlignmentBound(string id, int page, int oracleTokens, int candidateTokens)
    {
        ArgumentNullException.ThrowIfNull(id);

        return new HarnessDiagnostic(
            AlignmentBoundExceeded,
            AlignmentBoundExceeded.Format(
                id,
                page.ToString(CultureInfo.InvariantCulture),
                oracleTokens.ToString(CultureInfo.InvariantCulture),
                candidateTokens.ToString(CultureInfo.InvariantCulture),
                TokenAlignment.MaxCells.ToString(CultureInfo.InvariantCulture)));
    }

    /// <summary>HRN017 — a file scored below its recorded baseline band (FS-13 §4.2 rule 3).</summary>
    /// <param name="id">The corpus file, by its FS-13 §1.3 id.</param>
    /// <param name="profile">The FS-13 §2.5 profile it was measured under.</param>
    /// <param name="baseline">The recorded band and its CRITICAL count.</param>
    /// <param name="measured">The band and CRITICAL count this run measured.</param>
    /// <returns>The diagnostic.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <remarks>
    /// Both sides carry their CRITICAL count as well as their letter, because rule 3's second
    /// disjunct — "or any new CRITICAL" — is invisible in the letters alone for a file already at
    /// band D, and a reader of "baseline D, measured D" would take the line for a defect in the gate.
    /// </remarks>
    internal static HarnessDiagnostic BandRegression(
        string id,
        string profile,
        string baseline,
        string measured)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(measured);

        return new HarnessDiagnostic(BandRegressed, BandRegressed.Format(id, profile, baseline, measured));
    }

    /// <summary>HRN018 — the smoke set ran past FS-13 §4.1's budget.</summary>
    /// <param name="elapsed">What the run took, as the verdict spells it.</param>
    /// <param name="budget">§4.1's budget, in the same spelling.</param>
    /// <returns>The diagnostic.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static HarnessDiagnostic BudgetExceeded(string elapsed, string budget)
    {
        ArgumentNullException.ThrowIfNull(elapsed);
        ArgumentNullException.ThrowIfNull(budget);

        return new HarnessDiagnostic(SmokeBudgetExceeded, SmokeBudgetExceeded.Format(elapsed, budget));
    }

    /// <summary>HRN024 — one corpus file was still inside FS-13 §3 when its budget expired.</summary>
    /// <param name="id">The corpus id the run gave up on.</param>
    /// <param name="budget">§3's per-file budget, spelled as every other budget message spells one.</param>
    /// <returns>The diagnostic.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static HarnessDiagnostic ScoringBudget(string id, string budget)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(budget);

        return new HarnessDiagnostic(ScoringBudgetExceeded, ScoringBudgetExceeded.Format(id, budget));
    }

    /// <summary>HRN025 — two documents of equal length are too long to compare in the time a file has.</summary>
    /// <param name="id">The corpus id.</param>
    /// <param name="pages">How many pages each of them has.</param>
    /// <returns>The diagnostic.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> is null.</exception>
    internal static HarnessDiagnostic TooLong(string id, int pages)
    {
        ArgumentNullException.ThrowIfNull(id);

        return new HarnessDiagnostic(
            DocumentTooLong,
            DocumentTooLong.Format(
                id,
                pages.ToString(CultureInfo.InvariantCulture),
                RasterConstants.MaxDocumentPages.ToString(CultureInfo.InvariantCulture)));
    }

    /// <summary>HRN019 — a recorded waiver is past its expiry date (FS-13 §4.2 rule 3).</summary>
    /// <param name="id">The corpus file the waiver named.</param>
    /// <param name="profile">The FS-13 §2.5 profile it covered.</param>
    /// <param name="date">The expiry date, <c>yyyy-MM-dd</c>.</param>
    /// <returns>The diagnostic.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static HarnessDiagnostic WaiverExpired(string id, string profile, string date)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(date);

        return new HarnessDiagnostic(WaiverHasExpired, WaiverHasExpired.Format(id, profile, date));
    }

    /// <summary>HRN020 — a candidate render wrote no compat report (FS-13 §7, <c>pagecount</c>).</summary>
    /// <param name="id">The corpus file that was being counted.</param>
    /// <param name="exitCode">What the candidate engine exited with.</param>
    /// <returns>The diagnostic.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> is null.</exception>
    internal static HarnessDiagnostic CandidateReportUnavailable(string id, int exitCode)
    {
        ArgumentNullException.ThrowIfNull(id);

        return new HarnessDiagnostic(
            CandidateReportMissing,
            CandidateReportMissing.Format(id, exitCode.ToString(CultureInfo.InvariantCulture)));
    }

    /// <summary>HRN021 — a battery handle desktop Excel did not open (FS-13 §1.8).</summary>
    /// <param name="handle">The <c>BAT-nnnn</c> position, which is all a battery file has.</param>
    /// <param name="reason">What the rig said, on one line.</param>
    /// <returns>The diagnostic.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <remarks>
    /// The handle and never a path: FS-13 §1.8 gives a battery file no id and keeps its identity in
    /// the ledger, so a diagnostic naming the file would be the leak <see cref="BatteryIdentityLeak"/>
    /// exists to refuse — written by the code that refuses it.
    /// </remarks>
    internal static HarnessDiagnostic BatteryNotOpened(string handle, string reason)
    {
        ArgumentNullException.ThrowIfNull(handle);
        ArgumentNullException.ThrowIfNull(reason);

        return new HarnessDiagnostic(BatteryFileNotOpened, BatteryFileNotOpened.Format(handle, reason));
    }

    /// <summary>HRN022 — a battery artefact that would carry a file identity (FS-13 §1.8).</summary>
    /// <param name="path">Where it was about to go, named the way a diagnostic names it.</param>
    /// <param name="what">The identity found, and which arm of §1.8's set it is.</param>
    /// <returns>The diagnostic.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static HarnessDiagnostic BatteryLeak(string path, string what)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(what);

        return new HarnessDiagnostic(BatteryIdentityLeak, BatteryIdentityLeak.Format(path, what));
    }
}
