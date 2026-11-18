using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Engine;

/// <summary>
/// The FS-09 §5 diagnose pipeline: FS-00 §3 stages 1–2 — <see cref="WorkbookLoading.Load"/> — and
/// nothing after them. It writes no document, so it is a <see cref="ConversionPipeline"/> that never
/// touches the scope it is handed.
/// </summary>
/// <remarks>
/// <para>
/// <b>What is here and what is the loader's.</b> PARSE and MODEL are
/// <see cref="WorkbookLoading"/>'s, shared with every pipeline that needs a model; what stays here
/// is what a <em>diagnose</em> means by them — FS-01 §4.9's unrendered-sheet pass over the whole
/// workbook, FS-09 §2's <c>sheets[]</c>, the one <c>F-PARSE-diagnose</c> occurrence, and an envelope
/// that paginates nothing.
/// </para>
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

        LoadedWorkbook loaded;

        using (GuardedPackage package = open(governor))
        {
            // FS-00 §3 stages 1–2 whole, and FS-09 §5 stops there. The package is opened and
            // disposed here rather than by the loader for the reason WorkbookLoading's remarks
            // give: the pipeline that opened it, under this run's governor, is the one that closes
            // it, and the loader is handed a container it does not own so that a pipeline which
            // reads more of it keeps the same handle.
            loaded = WorkbookLoading.Load(package, governor, report);
        }

        WorkbookModel workbook = loaded.Workbook;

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
            ReportLocation.ForObject(null, loaded.WorkbookPart));

        TimeSpan total = governor.Elapsed;
        return context.Envelope with
        {
            // FS-09 §5: a diagnose run writes no document, so it paginates nothing.
            PageCount = 0,
            Formulas = loaded.Formulas,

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
