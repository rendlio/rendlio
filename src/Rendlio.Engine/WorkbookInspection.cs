using Rendlio.Ooxml;
using IRecalcEngine = Rendlio.Recalc.IRecalcEngine;

namespace Rendlio.Engine;

/// <summary>
/// The FS-09 §5 diagnose pipeline: the conversion itself, over the sheets a conversion prints, with the
/// document dropped. Its report therefore says what the conversion's says, and ends with the same exit
/// code, because both come from one run of the same stages.
/// </summary>
/// <remarks>
/// What differs is stated in the report itself: <c>mode</c> is <c>diagnose</c>, <c>pages.count</c> is 0 and
/// no sheet row carries <c>pages</c>, because nothing was written, and the <c>rendered</c> occurrences are
/// listed, which a conversion leaves out (FS-09 §6).
/// </remarks>
public static class WorkbookInspection
{
    /// <summary>The pipeline for a workbook on disk.</summary>
    /// <param name="path">The container's path.</param>
    /// <returns>A pipeline for <see cref="ConversionEngine.Convert"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> is null or empty.</exception>
    /// <remarks>
    /// The path is a parameter of the pipeline rather than of <see cref="ConversionRequest"/>,
    /// because FS-10 §7.1 keeps stream endpoints out of the options echo and the request carries
    /// no paths at all.
    /// </remarks>
    public static ConversionPipeline ForFile(string path) => ForFile(path, engineFactory: null);

    /// <summary>
    /// <see cref="ForFile(string)"/> with FS-11 §2.7's engine source named, for the reason
    /// <see cref="WorkbookConversion.ForFile(string, ConversionDestination, Func{IRecalcEngine})"/> gives.
    /// </summary>
    /// <param name="path">The container's path.</param>
    /// <param name="engineFactory">FS-11 §4's engine. <see langword="null"/> is the shipped composition.</param>
    /// <returns>A pipeline for <see cref="ConversionEngine.Convert"/>.</returns>
    internal static ConversionPipeline ForFile(string path, Func<IRecalcEngine?>? engineFactory)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return For(governor => GuardedPackage.Open(path, governor), engineFactory);
    }

    /// <summary>The pipeline for a container a caller opens itself — FS-14's library path.</summary>
    /// <param name="open">
    /// Opens the container under the run's governor. Called once, and its result is disposed by the
    /// pipeline.
    /// </param>
    /// <returns>A pipeline for <see cref="ConversionEngine.Convert"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="open"/> is null.</exception>
    public static ConversionPipeline For(Func<ResourceGovernor, GuardedPackage> open) =>
        For(open, engineFactory: null);

    /// <summary><see cref="For(Func{ResourceGovernor, GuardedPackage})"/> with FS-11 §2.7's engine source named.</summary>
    /// <param name="open">Opens the container under the run's governor.</param>
    /// <param name="engineFactory">FS-11 §4's engine. <see langword="null"/> is the shipped composition.</param>
    /// <returns>A pipeline for <see cref="ConversionEngine.Convert"/>.</returns>
    internal static ConversionPipeline For(
        Func<ResourceGovernor, GuardedPackage> open,
        Func<IRecalcEngine?>? engineFactory)
    {
        ArgumentNullException.ThrowIfNull(open);

    /// <summary>
    /// Whether a sheet is one this run would have printed, as far as a run that never paginates can
    /// tell — FS-09 §2's <c>sheets[].printed</c>.
    /// </summary>
    /// <param name="sheet">The sheet, as the parse left it.</param>
    /// <returns>
    /// True for a visible worksheet carrying at least one row, and for a visible chartsheet whose
    /// drawing holds a chart frame.
    /// </returns>
    /// <remarks>
    /// <para>
    /// FS-09 §2 gives the field two disqualifiers, "outside print area / hidden". A diagnose run can
    /// answer the second outright and only approach the first: whether a sheet's <em>print area</em>
    /// is empty is FS-03 §4.3's answer and there is no LAYOUT stage here to ask. So the test is the
    /// parse-level reading of FS-10 §2's <c>--sheets</c> default, "all sheets with print content" —
    /// a visible worksheet that carries content. A sheet with content whose print area excludes all
    /// of it therefore reads <c>true</c> here and would read <c>false</c> from a conversion, and
    /// <b>FS-09 OPEN-6 ratified that</b> on 2026-12-09 rather than leaving it provisional: a
    /// diagnose reports what the file contains, and whether a print area excludes content is a fact
    /// about a render.
    /// </para>
    /// <para>
    /// <b>A chartsheet's answer needs no reading of that kind.</b> FS-03 §4.3 prints one page for a
    /// chartsheet whose drawing holds a chart frame and none for one whose drawing holds no chart frame
    /// (OPEN-64), and that is a fact about the markup, so a visible chartsheet reads here exactly as a
    /// conversion of the default selection would print it.
    /// </para>
    /// </remarks>
    public static bool WouldPrint(Sheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        return sheet.Visibility == SheetVisibility.Visible
            && sheet.Kind switch
            {
                SheetKind.Worksheet => sheet.Rows.Count > 0 || PrintSettingsInspection.PrintsNotes(sheet),
                SheetKind.Chartsheet => Chartsheets.Prints(sheet),
                _ => false,
            };
    }

    private static ReportEnvelope Inspect(
        ConversionContext context,
        Func<ResourceGovernor, GuardedPackage> open,
        Func<IRecalcEngine?>? engineFactory)
    {
        ArgumentNullException.ThrowIfNull(context);

        ResourceGovernor governor = context.Governor;
        ReportBuilder report = context.Report;
        ConversionRequest request = context.Request;
        ConvertOptions options = request.Options;

        // FS-04 §5.7's reference date, required of the host before the container is opened —
        // WorkbookConversion's rule for every value only the host can resolve, applied to the one
        // this pipeline now needs: it is a fact about the request that cannot become true during the
        // run, so discovering it missing after PARSE would spend a workbook's worth of work to say
        // something knowable now. It is required rather than defaulted for CfEvaluator.Create's own
        // reason — "the date a timePeriod rule is evaluated against is not in the file, and a default
        // here would silently pick one", which is the deviation FS-00 §7 forbids leaving unsaid, and
        // which W2503 would then print as though a run had established it.
        DateOnly referenceDate = options.ReferenceDate
            ?? throw WorkbookConversion.HostMustSupply(
                $"{nameof(ConvertOptions)}.{nameof(ConvertOptions.ReferenceDate)}");

        // FS-02 §15.4's snapshot, resolved here for that same rule rather than at the format-code
        // pass that needs it: a tag outside the snapshot is refused (FS-02 OPEN-26), the refusal is
        // knowable before a byte is read, and discovering it after PARSE would spend a workbook's
        // worth of work to say so. FS-10 §2's reader has already refused it for every CLI run, so
        // this arm belongs to a library host that skipped its own check.
        CultureSpec culture = WorkbookConversion.RenderCulture(options);

        // Through CfReferenceDate.Resolve rather than straight off the option, for the reason
        // WorkbookConversion gives at its own call: §5.7's three-branch precedence has one
        // implementation, and reading it a second way here is how this pipeline's answer and W2503's
        // printed date would come to differ. The first branch wins outright — the guard above has
        // already refused a run whose host resolved nothing — so the other two are unreachable, and
        // the third argument is that same resolved date rather than a clock this assembly may not
        // read (FS-00 §3 R4, FS-00 §9).
        DateOnly cfReferenceDate = CfReferenceDate.Resolve(
            referenceDate,
            options.Deterministic,
            referenceDate);

        TimeSpan started = governor.Elapsed;

        LoadedWorkbook loaded;

        using (GuardedPackage package = open(governor))
        {
            // FS-00 §3 stages 1–2 whole. The package is opened and disposed here rather than by the
            // loader for the reason WorkbookLoading's remarks give: the pipeline that opened it,
            // under this run's governor, is the one that closes it, and the loader is handed a
            // container it does not own so that a pipeline which reads more of it keeps the same
            // handle.
            loaded = WorkbookLoading.Load(
                package,
                governor,
                report,
                regional: null,

                // FS-05 §12's sentence is deferred by one statement, not by a stage: this verb
                // runs no LAYOUT and offers no chart to a renderer, so every chart part is
                // unconsumed by construction — what the deferral buys is the chance to say SO,
                // in a detail that names the verb rather than implying a render that was never
                // attempted. FS-05 OPEN-32's second policy question, and its documented
                // fallback.
                //
                // The text travels WITH the deferral rather than waiting for the statement below,
                // because the intake throws on a malformed required part and FS-12 §10.4 publishes
                // the report anyway: on that path the loader reports the ledger from its own
                // failure arm and the line below never runs, so a deferral that named no sentence
                // would leave a diagnose of an unparseable workbook carrying `convert`'s.
                deferredChartDetail: ChartParts.NotRenderedByThisVerbDetail,

                // What a conversion would do with the formulas, so that no cell is said to print empty
                // that would not. A diagnose refuses nothing, and says what a conversion would refuse.
                calculation: new WorkbookCalculationRequest(
                    options.EffectiveRecalculate == RecalcMode.StrictV1 ? RecalcMode.Auto : options.EffectiveRecalculate,
                    cfReferenceDate,
                    engineFactory));
        }

        TimeSpan parsedAt = governor.Elapsed;

        // The statement the deferral above was for, and it has to name the same sentence the
        // deferral did: a load that threw has already published the ledger with that text, and the
        // two texts are one verb's answer. Reached only when the load returned, since a throw
        // carries past it.
        loaded.ChartDetections.Report(report, ChartParts.NotRenderedByThisVerbDetail, sheets: loaded.Workbook.Sheets);

        WorkbookModel workbook = loaded.Workbook;

        // ---- Stage 4's whole contribution to a diagnose, and it is FOUR passes: FS-04 §3's rule
        // ---- collection, FS-04 §9.6's sparkline classification beside it (RE-1395), and FS-03
        // ---- §5's print settings and FS-02's format codes (RE-1458). Beside them, stage 5's one
        // ---- page-free decision: FS-19's grade per drawing frame (RE-1434). ----
        // FS-11 §2.7's evaluation, composed exactly as WorkbookConversion composes it — the same
        // default engine source, so one file's bytes reach the same rung from diagnose and from
        // convert — and disposed at the end of the pass that asks it anything, which here is the
        // collection rather than LAYOUT. §2.7 (g) case 1 is the normal state on a checkout carrying
        // no shim: the three constructs §5.11 routes through it are then refused per rule with the
        // probe's own cause named, which is precisely the report a diagnose exists to produce.
        using var expressions = RecalcCfExpressionEvaluator.Create(
            workbook,
            cfReferenceDate,
            governor,
            engineFactory);
    }
}
