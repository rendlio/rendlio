using System.Globalization;

namespace Rendlio.Tools.FixtureVerdicts;

/// <summary>
/// The exact failure messages of tools/fixture-verdicts/README.md §5. These strings are the
/// contract: tests assert them verbatim, so a reworded message is a breaking change to the
/// contract, not a tidy-up. Every path is repo-relative with forward slashes.
/// </summary>
internal static class Message
{
    /// <summary>The ledger this tool reads and refreshes.</summary>
    internal const string LedgerRelativePath = "spec/excel-verdicts.json";

    /// <summary>The tree whose workbooks are ledger-eligible.</summary>
    internal const string SpecRoot = "spec";

    /// <summary>Where the intent taxonomy is written down, for messages that need to point at it.</summary>
    internal const string TaxonomyPath = "spec/fixtures/README.md";

    /// <summary>The one instruction every stale-row message ends with.</summary>
    internal const string ReprobeHint =
        "re-run the probe verb (dotnet run --project tools/fixture-verdicts -- probe) on a Windows "
        + "machine with desktop Excel and commit the refreshed row (" + TaxonomyPath + ")";

    private static string N(int value) => value.ToString(CultureInfo.InvariantCulture);

    // ---- Unreadable input (XLV001-XLV003) — exit 2 ----

    /// <summary>An input the tool could not read at all.</summary>
    /// <param name="path">Repo-relative path.</param>
    /// <param name="osError">The OS error text.</param>
    /// <returns>The stderr line.</returns>
    internal static string Xlv001CannotRead(string path, string osError) =>
        $"XLV001: cannot read {path}: {osError}";

    /// <summary>The ledger is not valid JSON.</summary>
    /// <param name="detail">The parser's complaint.</param>
    /// <returns>The stderr line.</returns>
    internal static string Xlv002Json(string detail) =>
        $"XLV002: {LedgerRelativePath}: invalid JSON: {detail}";

    /// <summary>The ledger declares a schema this tool does not implement.</summary>
    /// <param name="declared">What the file says.</param>
    /// <param name="supported">What this tool implements.</param>
    /// <returns>The stderr line.</returns>
    internal static string Xlv003SchemaVersion(int declared, int supported) =>
        $"XLV003: {LedgerRelativePath}: schemaVersion {N(declared)} is unsupported "
        + $"(this tool implements {N(supported)})";

    // ---- Malformed ledger rows (XLV010-XLV022) — exit 1 ----

    /// <summary>A row with no path at all.</summary>
    /// <param name="index">Its 0-based position in the array.</param>
    /// <returns>The stderr line.</returns>
    internal static string Xlv010NoPath(int index) =>
        $"XLV010: {LedgerRelativePath}: row {N(index)} has no path";

    /// <summary>A path that is not repo-relative and under the spec tree.</summary>
    /// <param name="path">The offending value.</param>
    /// <returns>The stderr line.</returns>
    internal static string Xlv011BadPath(string path) =>
        $"XLV011: {LedgerRelativePath}: '{path}' is not a repo-relative forward-slashed path under "
        + $"{SpecRoot}/ — the ledger covers committed workbooks under {SpecRoot}/ and nothing else";

    /// <summary>The same workbook listed twice.</summary>
    /// <param name="path">The duplicated path.</param>
    /// <returns>The stderr line.</returns>
    internal static string Xlv012Duplicate(string path) =>
        $"XLV012: {LedgerRelativePath}: lists '{path}' twice";

    /// <summary>Rows are not in ordinal path order.</summary>
    /// <param name="path">The row that is late.</param>
    /// <param name="predecessor">The row it must precede.</param>
    /// <returns>The stderr line.</returns>
    internal static string Xlv013OutOfOrder(string path, string predecessor) =>
        $"XLV013: {LedgerRelativePath}: '{path}' is out of order (must precede '{predecessor}') — "
        + "rows are listed in ordinal order by path so a diff shows one changed line";

    /// <summary>A verdict outside the enum.</summary>
    /// <param name="path">The row.</param>
    /// <param name="verdict">The offending value.</param>
    /// <returns>The stderr line.</returns>
    internal static string Xlv014Verdict(string path, string verdict) =>
        $"XLV014: {LedgerRelativePath}: '{path}': verdict '{verdict}' is not one of "
        + $"{Verdict.Opens}, {Verdict.RefusesByDesign}, {Verdict.RefusesUndeclared}";

    /// <summary>A hash that is not a SHA-256 in canonical form.</summary>
    /// <param name="path">The row.</param>
    /// <param name="sha">The offending value.</param>
    /// <returns>The stderr line.</returns>
    internal static string Xlv015Sha(string path, string sha) =>
        $"XLV015: {LedgerRelativePath}: '{path}': sha256 '{sha}' is not 64 lower-case hex digits";

    /// <summary>A row with no evidence pointer.</summary>
    /// <param name="path">The row.</param>
    /// <returns>The stderr line.</returns>
    internal static string Xlv016Evidence(string path) =>
        $"XLV016: {LedgerRelativePath}: '{path}': no usable evidence pointer — name the file, and "
        + "the section in it, that says what this workbook's Excel verdict is FOR (a fixture README "
        + "or a section of an unpublished oracle-probe record, named as such). It must contain that "
        + "path or that name: a verdict nobody can trace is a verdict nobody can review.";

    /// <summary>An undeclared refusal with nobody owning the fix.</summary>
    /// <param name="path">The row.</param>
    /// <returns>The stderr line.</returns>
    internal static string Xlv017NoRemediation(string path) =>
        $"XLV017: {LedgerRelativePath}: '{path}': verdict {Verdict.RefusesUndeclared} with no "
        + "remediation — an accidentally-invalid workbook is a bug, so the row must name the open "
        + "work item that owns fixing it";

    /// <summary>A remediation pointer on a row that behaves as declared.</summary>
    /// <param name="path">The row.</param>
    /// <param name="verdict">What the row actually says.</param>
    /// <returns>The stderr line.</returns>
    internal static string Xlv018UnexpectedRemediation(string path, string verdict) =>
        $"XLV018: {LedgerRelativePath}: '{path}': remediation is only meaningful on a "
        + $"{Verdict.RefusesUndeclared} row (this one is {verdict}) — a workbook behaving as "
        + "declared has nothing to remediate";

    /// <summary>A malformed Excel build stamp.</summary>
    /// <param name="path">The row.</param>
    /// <param name="build">The offending value.</param>
    /// <returns>The stderr line.</returns>
    internal static string Xlv019ExcelBuild(string path, string build) =>
        $"XLV019: {LedgerRelativePath}: '{path}': excelBuild '{build}' is not a dotted version "
        + "(the Application.Version and Application.Build the probe read, e.g. 16.0.20326)";

    /// <summary>An observed verdict recorded without naming the Excel that observed it.</summary>
    /// <param name="path">The row.</param>
    /// <param name="verdict">The verdict that needs a build stamp.</param>
    /// <returns>The stderr line.</returns>
    internal static string Xlv021NoBuild(string path, string verdict) =>
        $"XLV021: {LedgerRelativePath}: '{path}': verdict {verdict} with no excelBuild — that "
        + "verdict is an observation, so it may only be recorded by a probe run that names the "
        + $"Excel it observed. {ReprobeHint}";

    /// <summary>A row still carrying the placeholder the probe wrote when it discovered the file.</summary>
    /// <param name="path">The row.</param>
    /// <returns>The stderr line.</returns>
    internal static string Xlv023Placeholder(string path) =>
        $"XLV023: {LedgerRelativePath}: '{path}': evidence is still the probe's TODO placeholder — "
        + "the probe found this workbook and recorded what Excel did with it, but only a human can "
        + $"say whether that is what the fixture is FOR ({TaxonomyPath})";

    /// <summary>A row carrying a field this tool does not know.</summary>
    /// <param name="path">The row.</param>
    /// <param name="field">The unknown field name.</param>
    /// <param name="allowed">The fields a row may carry.</param>
    /// <returns>The stderr line.</returns>
    internal static string Xlv022UnknownField(string path, string field, string allowed) =>
        $"XLV022: {LedgerRelativePath}: '{path}': unknown field '{field}' (allowed: {allowed})";

    // ---- Census disagreements (XLV030-XLV032) — exit 1. These are the gate. ----

    /// <summary>A committed workbook nothing in the ledger describes.</summary>
    /// <param name="path">Repo-relative path of the workbook.</param>
    /// <returns>The stderr line.</returns>
    internal static string Xlv030NoRow(string path) =>
        $"XLV030: {path} is committed under {SpecRoot}/ but has no row in {LedgerRelativePath} — "
        + $"a new workbook fixture lands with its ledger row in the SAME PR. {ReprobeHint}";

    /// <summary>A ledger row whose workbook is gone.</summary>
    /// <param name="path">The path the row names.</param>
    /// <returns>The stderr line.</returns>
    internal static string Xlv031NoFile(string path) =>
        $"XLV031: {LedgerRelativePath}: '{path}' is not a committed file — a row whose workbook has "
        + "been moved or deleted pins nothing; delete the row in the commit that removed the file";

    /// <summary>The bytes moved out from under a recorded verdict. This is the check that matters.</summary>
    /// <param name="path">Repo-relative path of the workbook.</param>
    /// <param name="recorded">What the ledger says.</param>
    /// <param name="observed">What the bytes hash to.</param>
    /// <returns>The stderr line.</returns>
    internal static string Xlv032ShaMismatch(string path, string recorded, string observed) =>
        $"XLV032: {path}: {LedgerRelativePath} records sha256 {recorded} but the committed bytes "
        + "hash to " + observed + " — the workbook changed, so its recorded Excel verdict no longer "
        + $"describes it. {ReprobeHint}";

    // ---- Summaries (stdout) ----

    /// <summary>The clean line, carrying the census so a vacuous pass is visible.</summary>
    /// <param name="workbooks">Committed workbooks found.</param>
    /// <param name="opens">Rows Excel opens.</param>
    /// <param name="byDesign">Rows Excel refuses on purpose.</param>
    /// <param name="undeclared">Rows Excel refuses with no declared intent.</param>
    /// <returns>The stdout line.</returns>
    internal static string Clean(int workbooks, int opens, int byDesign, int undeclared) =>
        $"fixture-verdicts: ledger clean — {N(workbooks)} committed workbooks under {SpecRoot}/, "
        + $"{N(opens)} {Verdict.Opens} / {N(byDesign)} {Verdict.RefusesByDesign} / "
        + $"{N(undeclared)} {Verdict.RefusesUndeclared}, 0 errors";

    /// <summary>The gate failed on content.</summary>
    /// <param name="errors">How many findings.</param>
    /// <returns>The stdout line.</returns>
    internal static string Violated(int errors) =>
        $"fixture-verdicts: {N(errors)} error(s) — the Excel-verdict ledger does not match the "
        + $"committed workbooks under {SpecRoot}/";

    /// <summary>The gate could not read an input, so it reached no verdict.</summary>
    /// <param name="errors">How many findings.</param>
    /// <returns>The stdout line.</returns>
    internal static string Unreadable(int errors) =>
        $"fixture-verdicts: {N(errors)} error(s) — an input could not be read, so no verdict was reached";

    // ---- Probe reporting (stdout) ----

    /// <summary>Excel loaded the workbook.</summary>
    /// <param name="path">Repo-relative path.</param>
    /// <returns>The stdout line.</returns>
    internal static string ProbeOpened(string path) => $"  opens              {path}";

    /// <summary>Excel refused the workbook — the alerts-off surface of the repair prompt.</summary>
    /// <param name="path">Repo-relative path.</param>
    /// <param name="detail">The COM failure, one line.</param>
    /// <returns>The stdout line.</returns>
    internal static string ProbeRefused(string path, string detail) =>
        $"  refuses            {path}  ({detail})";

    /// <summary>A row the probe declined to hand to Excel because opening it is a hazard.</summary>
    /// <param name="path">Repo-relative path.</param>
    /// <returns>The stdout line.</returns>
    internal static string ProbeSkippedUnsafe(string path) => $"  skipped (unsafe)   {path}";

    /// <summary>A row whose recorded hash was stale and has been refreshed.</summary>
    /// <param name="path">Repo-relative path.</param>
    /// <param name="observed">The hash the bytes actually have.</param>
    /// <returns>The stdout line.</returns>
    internal static string ProbeRehashed(string path, string observed) =>
        $"  sha256 refreshed   {path} -> {observed}";

    /// <summary>A committed workbook the ledger did not know about.</summary>
    /// <param name="path">Repo-relative path.</param>
    /// <returns>The stdout line.</returns>
    internal static string ProbeAdded(string path) =>
        $"  ADDED              {path} — fill in its evidence pointer before committing";

    /// <summary>
    /// A row an EARLIER run added and nobody has declared yet. Reported so a probe run that changed
    /// nothing else still says why it is not exiting 0.
    /// </summary>
    /// <param name="path">Repo-relative path.</param>
    /// <returns>The stdout line.</returns>
    internal static string ProbeNeedsEvidence(string path) =>
        $"  TODO evidence      {path} — still the placeholder an earlier probe run wrote; the gate "
        + $"rejects it (XLV023, {TaxonomyPath})";

    /// <summary>A row whose workbook is gone.</summary>
    /// <param name="path">Repo-relative path.</param>
    /// <returns>The stdout line.</returns>
    internal static string ProbeDropped(string path) => $"  DROPPED            {path} — no longer committed";

    /// <summary>
    /// The finding that matters most: a fixture's declared intent and its observed behaviour have
    /// diverged. Emitted on stderr, because it is a thing a human has to go and look at.
    /// </summary>
    /// <param name="path">Repo-relative path.</param>
    /// <param name="from">The verdict the ledger recorded.</param>
    /// <param name="to">The verdict this run observed.</param>
    /// <returns>The stderr line.</returns>
    internal static string Xlv100VerdictChanged(string path, string from, string to) =>
        $"XLV100: {path}: recorded verdict was {from}, desktop Excel now says {to} — the fixture's "
        + $"declared intent and its behaviour have diverged; revisit its README ({TaxonomyPath})";

    /// <summary>
    /// The probe run summary. "Probed" is split into <paramref name="opened"/> and
    /// <paramref name="refused"/> rather than reported as one count called "opened": most of the
    /// tree refuses on purpose, so a single number would make the one line an operator reads a false
    /// claim on every sweep. The total is computed here so it cannot disagree with its own parts.
    /// The <paramref name="notSelected"/> clause appears only when a <c>--path</c> filter actually
    /// held rows back: on a full sweep it is always zero, and a standing "0 row(s) not selected"
    /// would be noise on that same line.
    /// </summary>
    /// <param name="opened">Workbooks Excel loaded.</param>
    /// <param name="refused">Workbooks Excel would not load.</param>
    /// <param name="skipped">Unsafe-to-probe rows declined.</param>
    /// <param name="notSelected">Rows the <c>--path</c> filter left alone.</param>
    /// <param name="changed">Verdicts this run moved.</param>
    /// <param name="build">The Excel that produced the verdicts.</param>
    /// <returns>The stdout line.</returns>
    internal static string ProbeSummary(int opened, int refused, int skipped, int notSelected, int changed, string build)
    {
        string filtered = notSelected == 0 ? "" : $"{N(notSelected)} row(s) not selected by --path, ";

        return $"fixture-verdicts: probe complete — {N(opened + refused)} workbook(s) probed in Excel "
            + $"{build} ({N(opened)} opened, {N(refused)} refused), "
            + $"{N(skipped)} unsafe-to-probe row(s) skipped, {filtered}{N(changed)} verdict(s) changed";
    }

    /// <summary>The idempotent outcome: the ledger already said what this run observed.</summary>
    /// <returns>The stdout line.</returns>
    internal static string ProbeUnchanged() => $"fixture-verdicts: {LedgerRelativePath} unchanged";

    /// <summary>The ledger was rewritten.</summary>
    /// <returns>The stdout line.</returns>
    internal static string ProbeWrote() => $"fixture-verdicts: {LedgerRelativePath} rewritten";

    // ---- Probe environment failures (exit 2) ----

    /// <summary>The probe verb was asked for on a platform that has no desktop Excel.</summary>
    /// <param name="platform">What the host reports.</param>
    /// <returns>The stderr line.</returns>
    internal static string Xlv040NotWindows(string platform) =>
        $"XLV040: probe needs desktop Excel over COM, which is Windows-only (running on {platform}) — "
        + "the check verb is the one CI runs, and it needs no Excel at all";

    /// <summary>Excel would not start.</summary>
    /// <param name="detail">The COM failure.</param>
    /// <returns>The stderr line.</returns>
    internal static string Xlv041NoExcel(string detail) =>
        $"XLV041: probe could not start desktop Excel over COM: {detail} — a licensed local install "
        + "is required; this verb is dev/operator-run and never runs in CI";

    // ---- Usage errors (exit 3) ----

    /// <summary>An unknown verb.</summary>
    /// <param name="verb">What was typed.</param>
    /// <returns>The stderr line.</returns>
    internal static string UsageUnknownVerb(string verb) =>
        $"usage: unknown verb '{verb}' (expected check or probe)";

    /// <summary>An option that needs a value did not get one.</summary>
    /// <param name="option">The option.</param>
    /// <returns>The stderr line.</returns>
    internal static string UsageMissingValue(string option) => $"usage: {option} requires a value";

    /// <summary>
    /// The repo root could not be found, or the value given was not a path at all. Quoted, because
    /// the reachable values include the empty string and one with trailing spaces.
    /// </summary>
    /// <param name="cwd">Where the walk started, or the value that was rejected.</param>
    /// <returns>The stderr line.</returns>
    internal static string UsageNoRepoRoot(string cwd) =>
        $"usage: could not locate repo root (no {LedgerRelativePath} above '{cwd}') — pass --repo-root";

    /// <summary>A probe-only option passed to the gate.</summary>
    /// <param name="option">The option.</param>
    /// <returns>The stderr line.</returns>
    internal static string UsageProbeOnlyOption(string option) =>
        $"usage: {option} applies to the probe verb only";

    /// <summary>A path filter that matches no committed workbook.</summary>
    /// <param name="path">What was typed.</param>
    /// <returns>The stderr line.</returns>
    internal static string UsageUnknownPath(string path) =>
        $"usage: '{path}' is not a committed workbook under {SpecRoot}/";
}
