using System.Text.Json.Nodes;

namespace Rendlio.Report;

/// <summary>Which engine produced the report (FS-09 §2).</summary>
/// <param name="Version">Engine version, e.g. <c>0.3.1</c>.</param>
/// <param name="ReleaseDate">Release date as <c>yyyy-MM-dd</c> — FS-15 §7 stamps it into the assembly.</param>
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
/// <param name="Printed">False when the sheet is hidden or wholly outside the print area.</param>
public sealed record SheetEntry(string Name, int Index, bool Printed);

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

/// <summary>Formula and recalculation facts for the run (FS-09 §2, ENG-50).</summary>
/// <param name="CellsTotal">Formula cells seen.</param>
/// <param name="CachedMissing">Formula cells with no cached result.</param>
/// <param name="RecalcMode">Recalculation mode in force.</param>
/// <param name="ClosureSize">Closure size when strict-v1 evaluated or refused; otherwise <see langword="null"/>.</param>
public sealed record FormulaReport(int CellsTotal, int CachedMissing, RecalcMode RecalcMode, int? ClosureSize)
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
    public const string SchemaVersion = "1.0";
}
