using System.Text.Json.Nodes;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Cli.Tests;

/// <summary>
/// Reports for the two suites that assert on how a run narrates itself —
/// <see cref="HumanSummaryTests"/> and <see cref="CliNarrationTests"/>.
/// </summary>
/// <remarks>
/// <para>
/// Built through <see cref="ReportBuilder"/> rather than by constructing a
/// <see cref="CompatibilityReport"/>, because the shapes worth asserting on are the ones an engine
/// can actually produce: the FS-09 §6 orderings, the aggregation by (id, status) and the font
/// de-duplication all belong to the builder, and a hand-made report would let a test pin a
/// narration of something no run emits.
/// </para>
/// <para>
/// In a file of its own, like <see cref="CliRun"/> and <see cref="ScratchOutput"/>, because two
/// suites need the same reports: FS-10 §6's block and FS-10 §2's NDJSON stream are two renderings
/// of one report, and holding them against reports that had drifted apart would be asserting that
/// they agree about different runs.
/// </para>
/// </remarks>
internal static class HumanSummaryFixtures
{
    private const string Sha256 =
        "9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08";

    /// <summary>An empty accumulator with the PARSE message table.</summary>
    internal static ReportBuilder Builder() => new(ParseWarnings.Messages);

    /// <summary>
    /// One approximated finding and one unsupported one, both located and detailed — the two kinds
    /// FS-10 §6 lists and the two the NDJSON stream emits as <c>feature</c> events.
    /// </summary>
    internal static ReportBuilder TwoFindings()
    {
        ReportBuilder report = Builder();
        report.Add(
            Features.F_PARSE_MergedCells,
            FeatureStatus.Approximated,
            ReportLocation.ForCell("Alpha", "A1"),
            "Overlapping ranges dropped. The rest render.");
        report.Add(
            Features.F_LAY_Chartsheet,
            FeatureStatus.Unsupported,
            ReportLocation.ForSheet("Chart"),
            "Chart sheets are not rendered at M1.");
        return report;
    }

    /// <summary>
    /// One entry of each of FS-09 §3's four statuses, so a narration can be asked which of them it
    /// carries rather than which of two it happens to have been given.
    /// </summary>
    internal static ReportBuilder EveryStatus()
    {
        ReportBuilder report = TwoFindings();
        report.Add(
            Features.F_PARSE_Workbook,
            FeatureStatus.Rendered,
            ReportLocation.ForObject(null, "xl/workbook.xml"));
        report.Add(
            Features.F_PARSE_Macros,
            FeatureStatus.Skipped,
            ReportLocation.ForSheet("Macro4"),
            "Macro sheets are not part of a conversion.");
        return report;
    }

    /// <summary>
    /// An envelope with fixed values, so a rendered line is exact rather than matched.
    /// </summary>
    /// <param name="mode">Convert or diagnose.</param>
    /// <param name="pageCount">Pages written; zero for a diagnose.</param>
    /// <param name="fileName">The input's name, or null for stdin.</param>
    /// <returns>The envelope.</returns>
    /// <remarks>
    /// The defaults are FS-10 §6's own example values — version <c>0.3.1</c>, 262 ms — so a
    /// conversion's headline off this envelope is §6's example line and can be asserted against the
    /// FS text itself.
    /// </remarks>
    internal static ReportEnvelope Envelope(
        ReportMode mode = ReportMode.Diagnose,
        int pageCount = 0,
        string? fileName = "invoice.xlsx") => new(
        new EngineInfo("0.3.1", "2026-10-02"),
        new InputInfo(Sha256, 183422, fileName),
        new JsonObject(),
        mode,
        pageCount,
        FormulaReport.None,
        new Timings(262, 0, 0, 262));
}
