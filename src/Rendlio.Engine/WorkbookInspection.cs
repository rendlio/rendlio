using Rendlio.Charts;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Recalc;
using Rendlio.Report;

namespace Rendlio.Engine;

/// <summary>
/// The FS-09 §5 diagnose pipeline: FS-00 §3 stages 1–2, PARSE and MODEL, and nothing after them.
/// It writes no document, so it is a <see cref="ConversionPipeline"/> that never touches the scope
/// it is handed.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why it stops where it does.</b> FS-10 §3 makes <c>diagnose</c> an answer to "what is in this
/// workbook and what would Rendlio Sheets do with it" — not a rendering — so the stages that turn a
/// model into pages have nothing to contribute to it. The report it produces is the FS-09 schema
/// with <c>mode: "diagnose"</c> and <c>pages.count: 0</c> (FS-09 §5), and the FS-09 §4 ladder gives
/// it the same exit codes a conversion takes, where exit 2 means "this file contains content
/// Rendlio Sheets would not fully render".
/// </para>
/// <para>
/// <b>Privacy (ENG-12, FS-09 §5).</b> Nothing here puts a cell's contents anywhere. Every stage
/// records through <see cref="ReportBuilder"/>, whose details are static strings from the stage and
/// whose messages come from a code table; the only workbook-derived strings that reach the report
/// are sheet names, cell addresses, part names and font families, each of which FS-09 §2's own
/// shape requires. The shared-string table and the cell values are read — a diagnose that did not
/// read them could not count formula cells or report a missing cached result — and then discarded
/// with the model when this method returns.
/// </para>
/// <para>
/// <b>The FS-12 protocol still applies.</b> This runs inside
/// <see cref="ConversionEngine.Convert"/>, so the governor's deadline, memory cap and checkpoints
/// are in force, a hostile container is refused by the same guards a conversion uses, and the
/// report is emitted exactly once whatever the outcome (FS-12 §10.4).
/// </para>
/// </remarks>
public static class WorkbookInspection
{
    /// <summary>
    /// The location a diagnose entry takes when the graph reports no workbook part — unreachable on
    /// a completed build (<see cref="OpcPartGraph.Workbook"/>), and a location may not be empty.
    /// </summary>
    private const string WorkbookPartFallback = "xl/workbook.xml";

    /// <summary>
    /// The pipeline for a workbook on disk.
    /// </summary>
    /// <param name="path">The container's path.</param>
    /// <returns>A pipeline for <see cref="ConversionEngine.Convert"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> is null or empty.</exception>
    /// <remarks>
    /// The path is a parameter of the pipeline rather than of
    /// <see cref="ConversionRequest"/> on purpose: FS-10 §7.1 keeps stream endpoints out of the
    /// options echo, and the request carries no paths at all.
    /// </remarks>
    public static ConversionPipeline ForFile(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return For(governor => GuardedPackage.Open(path, governor));
    }

    /// <summary>
    /// The pipeline for a container a caller opens itself.
    /// </summary>
    /// <param name="open">
    /// Opens the container under the run's governor. Called once, and its result is disposed by
    /// the pipeline.
    /// </param>
    /// <returns>A pipeline for <see cref="ConversionEngine.Convert"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="open"/> is null.</exception>
    public static ConversionPipeline For(Func<ResourceGovernor, GuardedPackage> open)
    {
        ArgumentNullException.ThrowIfNull(open);
        return (context, _) => Inspect(context, open);
    }

    /// <summary>
    /// Whether a sheet is one this run would have printed, as far as a run that never paginates can
    /// tell — FS-09 §2's <c>sheets[].printed</c>.
    /// </summary>
    /// <param name="sheet">The sheet, as the parse left it.</param>
    /// <returns>True for a visible worksheet carrying at least one row.</returns>
    /// <remarks>
    /// FS-09 §2 gives the field two disqualifiers, "outside print area / hidden". A diagnose run can
    /// answer the second outright and only approach the first: whether a sheet's <em>print area</em>
    /// is empty is FS-03 §4.3's answer and there is no LAYOUT stage here to ask. So the test is the
    /// parse-level reading of FS-10 §2's <c>--sheets</c> default, "all sheets with print content" —
    /// a visible worksheet that carries content. A sheet with content whose print area excludes all
    /// of it therefore reads <c>true</c> here and would read <c>false</c> from a conversion; that
    /// narrowing is <b>FS-09 OPEN-6</b>, recorded rather than taken silently.
    /// </remarks>
    public static bool WouldPrint(Sheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        return sheet.Kind == SheetKind.Worksheet
            && sheet.Visibility == SheetVisibility.Visible
            && sheet.Rows.Count > 0;
    }

    private static ReportEnvelope Inspect(ConversionContext context, Func<ResourceGovernor, GuardedPackage> open)
    {
        ArgumentNullException.ThrowIfNull(context);

        ResourceGovernor governor = context.Governor;
        ReportBuilder report = context.Report;
        TimeSpan started = governor.Elapsed;

        WorkbookModel workbook;
        FormulaReport formulas;
        string workbookPart;

        using (GuardedPackage package = open(governor))
        {
            var graph = OpcPartGraph.Build(package, governor, report);

            // FS-01 §2.2, before anything is read out of a part: the detect-only families are a
            // fact about the package, and a workbook that fails later still contained them.
            DetectOnlyParts.Report(graph, report);

            // §2.1's xl/media/* row, for the same reason: an anchored picture nothing draws is a
            // fact about the package, and the report owes it a sentence whether or not the sheets
            // parse.
            MediaParts.Report(graph, report);

            // FS-05 §12, beside the two above and for the same reason. Unlike them it opens a part,
            // which is why it takes the package and the governor: per-family attribution needs the
            // chart's element names, and RUBRIC §8 builds O(f) from tag ids, so one "a chart is
            // present" entry would leave every per-family tag failing.
            ChartParts.Report(package, graph, governor, report);

            WorkbookParts read = WorkbookReader.ReadWithParts(package, graph, governor, report);
            workbookPart = graph.Workbook?.Part?.Name ?? WorkbookPartFallback;

            ResolvedTheme? theme = ThemeReader.Read(package, graph, governor, report);
            StyleTable styles = StyleTableReader.Read(package, graph, governor, report, theme);

            // One rich-text reader for the whole workbook: W2009 is once per workbook, and the
            // shared-string pass and the inline-string cells have to share it or it fires twice.
            var strings = new RichTextReader(report, theme, styles.Palette);
            IReadOnlyList<RichText> shared = SharedStringReader.Read(package, graph, governor, report, strings);

            governor.Checkpoint(PipelineStage.Model);

            var budget = UsedRangeBudget.For(governor.Limits);
            List<Sheet> sheets = new(read.Workbook.Sheets.Count);
            foreach (Sheet sheet in read.Workbook.Sheets)
            {
                // The part comes from the sheet's own r:id rather than from a position among the
                // worksheet relationships, which is the same binding a conversion will use.
                sheets.Add(
                    sheet.Kind == SheetKind.Worksheet
                        && read.SheetParts.TryGetValue(sheet.Index, out OpcPart? part)
                        ? WorksheetReader.Read(
                            package,
                            graph,
                            governor,
                            report,
                            budget,
                            sheet,
                            part,
                            theme,
                            styles.Palette,
                            shared,
                            strings,
                            read.Workbook.DateSystem)
                        : sheet);
            }

            workbook = read.Workbook with { Sheets = sheets };

            // FS-11 §2.1–§2.2 then §2.3, over the finished model — the order CachedValues and
            // Staleness each document, and the second needs the package still open.
            formulas = CachedValues.ReportOffMode(workbook, report);
            Staleness.Detect(package, graph, governor, report, workbook);
        }

        // FS-01 §4.9, with the selection a diagnose run means by it: every sheet. The command takes
        // no `--sheets`, so nothing was excluded, and FS-09 §4 makes diagnose's exit 2 "this file
        // contains content Rendlio Sheets would not fully render" — which a chartsheet is whether
        // or not a pagination this run never performs would have reached it. Reporting the whole
        // workbook `skipped` instead would answer a question nobody asked. FS-09 OPEN-6.
        UnrenderedSheets.Report(
            workbook.Sheets,
            workbook.Sheets.Select(static sheet => sheet.Index).ToHashSet(),
            report);

        foreach (Sheet sheet in workbook.Sheets)
        {
            report.AddSheet(new SheetEntry(sheet.Name, sheet.Index, WouldPrint(sheet)));
        }

        // The one occurrence of the feature this pipeline IS. `rendered` because the inspection is
        // faithful — FS-09 §3's "faithful per the FS rule for this feature" — and the FS-06
        // detection precedent (F-REC-stale-detect) reads the same way. objectId carries the part
        // name for the reason FS-01 OPEN-12 sets out.
        report.Add(
            Features.F_PARSE_Diagnose,
            FeatureStatus.Rendered,
            ReportLocation.ForObject(null, workbookPart));

        TimeSpan total = governor.Elapsed;
        return context.Envelope with
        {
            // FS-09 §5: a diagnose run writes no document, so it paginates nothing.
            PageCount = 0,
            Formulas = formulas,

            // Read off the governor's monotonic counter rather than a second clock — FS-12 §8.1's
            // is the only elapsed time this run measures. Layout and render are zero because
            // neither stage ran, which is the honest value for a run that has none.
            Timings = new Timings(
                (total - started).TotalMilliseconds,
                LayoutMs: 0,
                RenderMs: 0,
                total.TotalMilliseconds),
        };
    }
}
