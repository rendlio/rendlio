using System.Text.Json.Nodes;

namespace Rendlio.Report;

/// <summary>Which engine produced the report (FS-09 §2).</summary>
/// <param name="Version">Engine version, e.g. <c>0.3.1</c>.</param>
/// <param name="ReleaseDate">Release date as <c>yyyy-MM-dd</c> — the build stamps it into the assembly.</param>
public sealed record EngineInfo(string Version, string ReleaseDate)
{
    /// <summary>The product name. Fixed by FS-00 §2 and by the schema's <c>const</c>.</summary>
    /// <remarks>
    /// The display string, not a machine product id. Changing this value changes the
    /// schema's <c>const</c> with it — the pair is the contract, and a report carrying one without
    /// the other fails validation rather than drifting.
    /// </remarks>
    public const string Name = "Rendlio Sheets";
}

/// <summary>Identity of the input workbook (FS-09 §2).</summary>
/// <param name="Sha256">Lower-case hex SHA-256 of the input bytes.</param>
/// <param name="SizeBytes">Input size in bytes.</param>
/// <param name="FileName">File name, or <see langword="null"/> when the input came from stdin.</param>
public sealed record InputInfo(string Sha256, long SizeBytes, string? FileName);

/// <summary>One sheet of the workbook and whether it contributed pages (FS-09 §2).</summary>
/// <param name="Name">Sheet name as stored in the workbook.</param>
/// <param name="Index">Zero-based sheet index.</param>
/// <param name="Printed">False when the sheet contributed no page — hidden and not selected, wholly outside the print area, a kind that prints none, or a sheet layout never considered.</param>
/// <param name="Pages">
/// How many pages the sheet contributed, or <see langword="null"/> when this run did not paginate —
/// the optional field of FS-09 §2's amendment of 2026-11-27 (RE-1145), serialised as
/// <c>sheets[].pages</c> and omitted when null.
/// </param>
/// <remarks>
/// <para>
/// <b><see cref="Printed"/> and <see cref="Hidden"/> are independent, and that is the point of
/// having both.</b> FS-10 §2 makes a name given to <c>--sheets</c> select its sheet whatever the
/// workbook's <c>@state</c> says, so <c>hidden: true, printed: true</c> is a shape a reader has to
/// be able to see — it is exactly the run that asked for a hidden sheet by name and got it. The
/// pair is what makes that ruling observable from a report, which is why FS-09 §2 states
/// <see cref="Hidden"/> for every row rather than only for the hidden ones.
/// </para>
/// <para><strong>Why the count and not a range.</strong> The value exists so a page count can be
/// compared per sheet against the Excel oracle (FS-13 §3 step 3), and the oracle side of that
/// comparison is <c>Worksheet.PageSetup.Pages.Count</c> — a count. A first/last pair here would be
/// a field with nothing on the other side to compare it to, and the document-level
/// <c>pages.count</c> it sums to is a count as well.</para>
/// <para><strong>Nullable, and the two states are different claims.</strong> A number is a
/// pagination result; <see langword="null"/> is the absence of one, which is what
/// <c>rendlio sheets diagnose</c> has — FS-09 §2 gives a diagnose run <c>pages.count: 0</c> because
/// it never paginates, so a <c>0</c> here would say the sheet printed nothing and would be a
/// measurement nobody made. <c>0</c> therefore means exactly what <paramref name="Printed"/> false
/// means, and the two move together (FS-03 §13's <c>SheetPageMap</c>).</para>
/// <para>
/// <b><see cref="Hidden"/> and <see cref="Output"/> are <c>init</c> properties and not positional
/// parameters</b>, so every existing three-argument construction still compiles and reads
/// <see cref="Hidden"/> as <see langword="false"/> and <see cref="Output"/> as
/// <see langword="null"/> — which is the
/// truthful value for a visible sheet in a run that wrote one document. FS-14 §7 rule 3's reason
/// for preferring <c>init</c> members on a published record, applied to a record that already had
/// three positional ones.
/// </para>
/// </remarks>
public sealed record SheetEntry(string Name, int Index, bool Printed, int? Pages = null)
{
    /// <summary>
    /// Whether the workbook hides the sheet — <c>@state</c> of <c>hidden</c> or <c>veryHidden</c>
    /// (FS-01 §4.1). FS-09 §2 does not distinguish the two, because nothing downstream of FS-10 §2
    /// does.
    /// </summary>
    public bool Hidden { get; init; }

    /// <summary>
    /// The document this sheet's pages were written as, relative to the <c>-o</c> destination, or
    /// <see langword="null"/> when the sheet has no document of its own.
    /// </summary>
    /// <remarks>
    /// A file <em>name</em> and never a path: FS-09 §2 makes two runs into two different
    /// directories diff to nothing here, which is the same reason FS-10 §7.1 class 1 keeps the
    /// output out of the options echo. <see langword="null"/> for every run that writes one
    /// document for the whole workbook — <c>-o</c> already names it and it is not a per-sheet fact
    /// — and <see langword="null"/> under <c>--format png</c>, whose files are named per page by
    /// FS-07 §10.4 rather than per sheet. So it is non-null exactly under
    /// <c>--split-sheets</c> with a PDF-family format.
    /// </remarks>
    public string? Output { get; init; }
}

/// <summary>One aggregated feature outcome (FS-09 §2, §6).</summary>
/// <param name="Id">A registered feature id — see <see cref="Features"/>.</param>
/// <param name="Status">What the engine did with it.</param>
/// <param name="Count">How many occurrences were recorded.</param>
/// <param name="Locations">Up to <see cref="ReportBuilder.MaxLocations"/> locations, deterministically ordered.</param>
/// <param name="LocationsTruncated">True when occurrences beyond the cap were dropped from <paramref name="Locations"/>.</param>
/// <param name="Detail">The documented deviation, or <see langword="null"/>.</param>
public sealed record FeatureEntry(
    string Id,
    FeatureStatus Status,
    int Count,
    IReadOnlyList<ReportLocation> Locations,
    bool LocationsTruncated,
    string? Detail);

/// <summary>A font that was requested but not used (FS-09 §2).</summary>
/// <param name="Requested">Font family the workbook asked for.</param>
/// <param name="Used">Font family actually used.</param>
/// <param name="Reason">Why the swap happened.</param>
public sealed record FontSubstitution(string Requested, string Used, FontSubstitutionReason Reason);

/// <summary>Font outcomes for the run (FS-09 §2).</summary>
/// <param name="Substitutions">Every requested→used swap, deduplicated and ordered.</param>
/// <param name="Missing">Font families that were not available at all.</param>
public sealed record FontReport(IReadOnlyList<FontSubstitution> Substitutions, IReadOnlyList<string> Missing)
{
    /// <summary>No substitutions and nothing missing.</summary>
    public static FontReport Empty { get; } = new([], []);
}

/// <summary>
/// The external engine that evaluated a run's conditional-formatting and defined-name expressions,
/// and that run's per-rule counts (FS-09 §2, FS-11 §2.7 (h)).
/// </summary>
/// <param name="Name">
/// The engine's name — the wrapped engine, not the shim. <see langword="null"/> in exactly one
/// case: no engine instance was ever created (FS-11 §2.7 (g) case 1).
/// </param>
/// <param name="Version">The engine's semver. <see langword="null"/> with <paramref name="Name"/>.</param>
/// <param name="Prepared">
/// Rules the engine was <em>asked</em> to prepare — those for which <c>PrepareExpression</c>
/// returned, with or without a refusal. Stands apart from the four dispositions below.
/// </param>
/// <param name="Evaluated">Rules the engine answered at <b>every</b> cell they cover.</param>
/// <param name="Partial">Rules the CF evaluation budget cut mid-sheet (FS-04 §8).</param>
/// <param name="Refused">Rules FS-11 §2.7 refused — its nine preflight rows and its two engine-failure cases.</param>
/// <param name="Skipped">Rules the same budget cut before any cell of theirs was evaluated.</param>
/// <remarks>
/// <para><b>The two identity fields carry their state in their value.</b> FS-09 §2 rule 4 keeps
/// both <c>required</c> in the schema and types them <c>["string", "null"]</c>, so the key is
/// always present: <see langword="null"/> marks the absence of an engine <em>handle</em>, not the
/// presence of a failure. An engine that loaded and then faulted has an identity and reports it —
/// including the case where the fault leaves no workbook to evaluate against and every rule is
/// refused, which is why a report may legitimately carry a name and a version beside
/// <c>evaluated: 0</c>.</para>
/// <para><b>The four dispositions partition the rules that needed the engine</b>, one bucket each
/// and none in two, and all four are measured over <em>evaluation coverage</em> rather than over
/// what was painted. So <c>Evaluated + Partial + Refused + Skipped</c> is the number of rules that
/// needed the engine, exactly, and <c>Evaluated + Partial ≤ Prepared</c> everywhere.
/// <c>Refused = Prepared − Evaluated</c> is <em>not</em> a definition and fails in (g) case 1,
/// where nothing reaches <c>PrepareExpression</c> and nine expression rules report
/// <c>prepared: 0, evaluated: 0, partial: 0, refused: 9, skipped: 0</c>.</para>
/// </remarks>
public sealed record ExpressionEvaluatorReport(
    string? Name,
    string? Version,
    int Prepared,
    int Evaluated,
    int Partial,
    int Refused,
    int Skipped);

/// <summary>Formula and recalculation facts for the run (FS-09 §2, ENG-50).</summary>
/// <param name="CellsTotal">Formula cells seen.</param>
/// <param name="CachedMissing">Formula cells with no cached result.</param>
/// <param name="RecalcMode">Recalculation mode in force.</param>
/// <param name="ClosureSize">Closure size when strict-v1 evaluated or refused; otherwise <see langword="null"/>.</param>
/// <param name="ExpressionEvaluator">
/// FS-11 §2.7's formatting evaluation, or <see langword="null"/> when no rule ever needed the
/// engine — see the remarks.
/// </param>
/// <remarks>
/// <para><b><see cref="ExpressionEvaluator"/> is optional and defaults to absent</b>, which is
/// FS-09 §2 rule 1: "it is absent when the engine was never asked for anything — a workbook with
/// no expression formatting emits the <c>formulas</c> object it emits today, unchanged byte for
/// byte. A consumer must therefore treat absence as 'not applicable', never as 'no engine'."
/// FS-11 §2.7 (g) case 1 is present-with-nulls, not absent.</para>
/// <para><b><see cref="RecalcMode"/> stays <see cref="RecalcMode.Off"/> while it is present</b>
/// (FS-09 §2 rule 2). Nothing was recalculated; a third enum token would tell every existing
/// consumer that a mode it does not know about ran.</para>
/// </remarks>
public sealed record FormulaReport(
    int CellsTotal,
    int CachedMissing,
    RecalcMode RecalcMode,
    int? ClosureSize,
    ExpressionEvaluatorReport? ExpressionEvaluator = null)
{
    /// <summary>No formulas seen and recalculation off — the shape a failed run reports.</summary>
    public static FormulaReport None { get; } = new(0, 0, RecalcMode.Off, null);
}

/// <summary>One warning (FS-09 §2). The message comes from a <see cref="WarningMessageTable"/>.</summary>
/// <param name="Code">Warning code, <c>W</c> plus four digits (FS-00 §8 ranges).</param>
/// <param name="Severity">Severity as recorded at the decision point.</param>
/// <param name="Message">The formatted message.</param>
/// <param name="Location">Where it happened, or <see langword="null"/> when workbook-wide.</param>
public sealed record ReportWarning(string Code, WarningSeverity Severity, string Message, ReportLocation? Location);

/// <summary>Stage timings in milliseconds (FS-09 §2).</summary>
/// <param name="ParseMs">Parse stage.</param>
/// <param name="LayoutMs">Layout stage.</param>
/// <param name="RenderMs">Render stage.</param>
/// <param name="TotalMs">Whole run.</param>
/// <remarks>
/// Timings are the one part of the report that varies between runs of the same input. A
/// caller that needs byte-identical reports (golden fixtures, <c>--deterministic</c>) must
/// supply fixed values; the serializer writes exactly what it is given.
/// </remarks>
public sealed record Timings(double ParseMs, double LayoutMs, double RenderMs, double TotalMs)
{
    /// <summary>All zero — the value to use when the report must be byte-reproducible.</summary>
    public static Timings Zero { get; } = new(0, 0, 0, 0);
}

/// <summary>The run's verdict and the process exit code it maps to (FS-09 §4).</summary>
/// <param name="Status">The verdict.</param>
/// <param name="ExitCode">The FS-00 §8 exit code for that verdict.</param>
public sealed record ConversionResult(ReportStatus Status, int ExitCode);

/// <summary>
/// Everything about a run that is known only at the end, or that the accumulator does not
/// observe: identity, options echo, mode, page count, formula facts, timings and any
/// terminal condition. <see cref="ReportBuilder.Build(ReportEnvelope)"/> takes it and seals
/// the report.
/// </summary>
/// <param name="Engine">Engine identity.</param>
/// <param name="Input">Input identity.</param>
/// <param name="Options">Canonicalized effective options — the exact echo of the FS-10 flag values, defaults included.</param>
/// <param name="Mode">Convert or diagnose.</param>
/// <param name="PageCount">Pages written; zero for diagnose and for failures.</param>
/// <param name="Formulas">Formula and recalculation facts.</param>
/// <param name="Timings">Stage timings.</param>
/// <param name="Terminal">A terminal condition that outranks content-derived statuses.</param>
public sealed record ReportEnvelope(
    EngineInfo Engine,
    InputInfo Input,
    JsonObject Options,
    ReportMode Mode,
    int PageCount,
    FormulaReport Formulas,
    Timings Timings,
    TerminalCondition Terminal = TerminalCondition.None);

/// <summary>
/// One conversion's compatibility report (FS-09). Produced only by
/// <see cref="ReportBuilder.Build(ReportEnvelope)"/>, written by
/// <see cref="CompatibilityReportSerializer"/>, and validated against
/// <c>schemas/compat-report.v1.schema.json</c> — the schema is the public contract, this
/// type is its in-process shape.
/// </summary>
/// <param name="Engine">Engine identity.</param>
/// <param name="Input">Input identity.</param>
/// <param name="Options">Canonicalized effective options.</param>
/// <param name="Mode">Convert or diagnose.</param>
/// <param name="Result">Verdict and exit code.</param>
/// <param name="PageCount">Pages written.</param>
/// <param name="Sheets">Sheets, ordered by index.</param>
/// <param name="Features">Feature outcomes, ordered by (id, status).</param>
/// <param name="Fonts">Font outcomes.</param>
/// <param name="Formulas">Formula and recalculation facts.</param>
/// <param name="Warnings">Warnings, ordered by (severity descending, code, location) — FS-09 §6.</param>
/// <param name="Timings">Stage timings.</param>
public sealed record CompatibilityReport(
    EngineInfo Engine,
    InputInfo Input,
    JsonObject Options,
    ReportMode Mode,
    ConversionResult Result,
    int PageCount,
    IReadOnlyList<SheetEntry> Sheets,
    IReadOnlyList<FeatureEntry> Features,
    FontReport Fonts,
    FormulaReport Formulas,
    IReadOnlyList<ReportWarning> Warnings,
    Timings Timings)
{
    /// <summary>
    /// The schema version this type writes. Additive optional fields bump the minor part;
    /// anything else bumps major and takes a new <c>$id</c> URL (FS-09 §2).
    /// </summary>
    /// <remarks>
    /// <c>1.1</c> since 2026-11-27 — the first exercise of that rule, and one minor bump carries all
    /// three fields it added: <see cref="SheetEntry.Hidden"/> and <see cref="SheetEntry.Output"/>
    /// (RE-1152) and <see cref="SheetEntry.Pages"/> (RE-1145). Each is additive and optional
    /// (<c>schemas/compat-report.v1.schema.json</c> leaves all three out of the row's
    /// <c>required</c> list), which is the minor-bump case FS-09 §2 names, so the <c>$id</c> URL is
    /// unchanged and a v1.0 consumer reading one of these reports loses nothing it knew about.
    /// </remarks>
    public const string SchemaVersion = "1.1";

    /// <summary>
    /// The schema version a report <b>carrying <see cref="FormulaReport.ExpressionEvaluator"/></b>
    /// writes instead of <see cref="SchemaVersion"/> (FS-09 §2 rule 3).
    /// </summary>
    /// <remarks>
    /// <para><c>1.2</c>, and the rule that names it is the reason it is a second constant rather
    /// than a move of the first: "the emitted <c>schemaVersion</c> moves to <c>1.2</c> in the build
    /// that first emits the object, <b>and not before</b>", while rule 1 of the same section keeps a
    /// report with no expression formatting "unchanged byte for byte". §2's own shape block states
    /// the consequence in the form this constant takes — <c>"schemaVersion": "1.1", // 1.2 in a
    /// report carrying expressionEvaluator</c> — so the version is per <em>report</em> and not per
    /// build, and one version string never stands for two shapes.</para>
    /// <para>Additive and optional, so the <c>$id</c> URL is untouched (a new URL is for a major)
    /// and a <c>1.1</c> report validates against the <c>1.2</c> schema unchanged.</para>
    /// </remarks>
    public const string SchemaVersionWithExpressionEvaluator = "1.2";
}
