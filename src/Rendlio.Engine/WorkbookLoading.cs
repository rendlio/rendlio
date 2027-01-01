using Rendlio.Charts;
using Rendlio.Images;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Engine;

/// <summary>
/// One workbook as FS-00 §3 stages 1–2 leave it: the immutable model, the two tables FS-01 §4.1
/// lists on that model and the implementation does not yet carry there, and the FS-11 facts a run
/// already knows by the time MODEL ends.
/// </summary>
/// <param name="Workbook">
/// The FS-01 §4.1 model, with every worksheet part read into it — the sheets carry their rows, not
/// just the names <c>xl/workbook.xml</c> declares.
/// </param>
/// <param name="Styles">
/// The workbook's style table (FS-01 §6), or §6.1's defaults for a package with
/// no style part. Carried beside the model rather than inside it because the implemented
/// <see cref="WorkbookModel"/> does not yet hold it: FS-01 §4.1 lists <c>Styles</c> and
/// <c>Theme</c> on the model and both are absent until the styles front lands them — the model's
/// own remarks say why they are omitted rather than stubbed — and <c>Rendlio.Layout</c>'s layout
/// inputs take the table as their own member meanwhile. So this member is temporary: when the
/// styles front lands it is redundant with <c>WorkbookModel.Styles</c>.
/// </param>
/// <param name="Theme">
/// The resolved theme (FS-01 §6.7.2, §6.7.3): the package's, or one of Excel's own. §4.1
/// lists it on the model too, and it is off the model for the same reason and until the same
/// front lands. This is the same value <paramref name="Styles"/> was read against, so a consumer
/// resolving a <c>@theme</c> slot itself resolves it the way the styles did.
/// </param>
/// <param name="Charts">
/// One <see cref="ChartSpace"/> per well-formed ChartML part the package reaches by a
/// <c>chart</c> relationship (FS-05 §1–§2), keyed by OPC part name — the key
/// <c>DrawingFrame.ChartPartName</c> carries, so a layout frame and its chart meet without either
/// side knowing where the other's part sits. Empty for a workbook with no charts, and a chart part
/// that is malformed or whose root is not <c>c:chartSpace</c> has no entry: FS-05 §12's W4020 is
/// the sentence that one gets.
/// </param>
/// <param name="Formulas">
/// FS-11 §2.1–§2.2's counts for the FS-09 §2 envelope: how many cells carry a formula, how many of
/// those carry no cached result, and the recalculation mode the run took.
/// </param>
/// <param name="WorkbookPart">
/// The workbook part's name, for a report entry that has to name a location (FS-09 §2). Never
/// empty: a location may not be, and a graph that reports no workbook part is unreachable on a
/// completed build.
/// </param>
/// <param name="ChartDetections">
/// FS-05 §12's pass over the same parts, as a ledger rather than as report entries. A pipeline that
/// draws charts consumes the parts a painter planned and reports the rest after LAYOUT; a pipeline
/// that named no <c>deferredChartDetail</c> is handed one already settled, because
/// <c>WorkbookLoading.Load</c> reported it before returning. See <see cref="ChartDetectionLedger"/>.
/// </param>
/// <param name="Chartsheets">The part name of every chart sheet, by the sheet's index.</param>
public sealed record LoadedWorkbook(
    WorkbookModel Workbook,
    StyleTable Styles,
    ResolvedTheme Theme,
    IReadOnlyDictionary<string, ChartSpace> Charts,
    FormulaReport Formulas,
    string WorkbookPart,
    ChartDetectionLedger ChartDetections,
    IReadOnlyDictionary<int, string> Chartsheets);

/// <summary>
/// FS-00 §3 stages 1 and 2 — PARSE and MODEL — as the one call every pipeline makes to get from
/// a guarded container to a workbook model.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why it is one call and not a sequence each pipeline writes.</b> The order below is the
/// requirement, not an implementation detail: the detect-only and media rows are facts about the
/// package and are recorded before a part is read out of it; FS-01 §3.1's read then turns the parts
/// into the model; FS-05's chart read follows it, because a chart's theme colours resolve against
/// the theme that read produces; and FS-11's two passes run over that model with the package still
/// open. Each of those carries its own comment below. A second copy of the sequence would drift
/// from this one — the chart row and the <c>xl/media/*</c> row were each added to a single site
/// once — and FS-00 §4 puts the composition here, in the only project that references everything.
/// </para>
/// <para>
/// <b>The middle of it is not here, and that is FS-01 §3.1's decision rather than a factoring.</b>
/// The part order that produces the model — workbook part, theme, styles, shared strings, the
/// governor's MODEL checkpoint, then each worksheet — lives in
/// <see cref="WorkbookIntakeReader"/>, because §3.1 publishes a <em>report-free</em> form of it for
/// a caller that may name no <see cref="ReportBuilder"/> type (FS-13 §3 step 4's probe host). The
/// two forms have to be one sequence or a probe would measure a different workbook from the one a
/// conversion renders, so this composition <em>calls</em> that read rather than restating it. What
/// stays here is everything around it: the three package-level report passes above, which put
/// nothing on the model, and FS-11's two below, which need it finished.
/// </para>
/// <para>
/// <b>The caller owns the package.</b> No FS section legislates the container's lifetime, so this
/// is a convention of this engine rather than a requirement quoted from one:
/// <see cref="Load"/> neither opens the package nor disposes it, and the pipeline that opened it
/// under the run's governor is the one that closes it. That is what lets a pipeline with more to
/// read out of the container — a convert run reaching for a part after MODEL — keep the handle it
/// already has instead of walking the same bytes a second time, and it keeps the lifetime in one
/// place per run.
/// </para>
/// <para>
/// <b>What it does not do.</b> Nothing after MODEL: no selection, no pagination, no document, and
/// no entry for the <em>command</em> that ran — FS-09 §5's diagnose entry and FS-01 §4.9's
/// unrendered-sheet pass both belong to the pipeline, because what they say depends on which
/// command asked. Everything it does record is a fact about the workbook that holds whichever
/// command is running.
/// </para>
/// </remarks>
public static class WorkbookLoading
{
    /// <summary>
    /// Runs FS-00 §3 stages 1–2 over an open container.
    /// </summary>
    /// <param name="package">
    /// The container, already opened under <paramref name="governor"/> and already past the FS-12
    /// §3 walk. Not disposed here — see this type's remarks.
    /// </param>
    /// <param name="governor">
    /// The run's FS-12 governor. Its limits are charged by every reader below and its MODEL
    /// checkpoint (FS-12 §6 item 1) is taken between the workbook-level parts and the sheets.
    /// </param>
    /// <param name="report">
    /// The FS-09 §6 accumulator. Every stage below records into it at the moment of decision
    /// (FS-00 §3 R2); nothing is scanned for afterwards.
    /// </param>
    /// <param name="regional">
    /// The run's <c>--regional-profile</c> composition (FS-02 §16.4), or <see langword="null"/>
    /// when the command line passed none. Handed to FS-01 §3.1's read, whose style pass is where a
    /// machine-composed built-in id is either composed from it or left on §16's pin.
    /// </param>
    /// <param name="deferredChartDetail">
    /// <para>
    /// <see langword="null"/> — the default, and every caller that draws no chart — reports FS-05
    /// §12's sentence for every chart part before returning, under
    /// <see cref="ChartParts.NotRenderedDetail"/>, which is what this stage did before a family
    /// rendered. A non-null value holds it: the caller takes
    /// <see cref="LoadedWorkbook.ChartDetections"/>, lets a painter consume the parts it draws, and
    /// reports the rest after LAYOUT. Either way a failure below reports the whole ledger before the
    /// exception travels on, so FS-05 Open 14's ordering property does not depend on the caller.
    /// </para>
    /// <para>
    /// <b>Why the text and not a flag.</b> A caller that defers owns the sentence as well as the
    /// timing, and its own call is below the throw: a failure here means the deferring caller never
    /// runs, so what it <em>would</em> have published is what this stage publishes on its behalf.
    /// A <see langword="bool"/> could only publish §12's own generic sentence, which is false of a
    /// <c>diagnose</c> run — FS-05 OPEN-32(l) gives that verb a detail naming it and pointing at
    /// <c>convert --report</c>, and a workbook whose sheets do not parse is a diagnose run like any
    /// other. So this stage is told the payload rather than asked to guess it.
    /// </para>
    /// </param>
    /// <param name="calculation">
    /// What is wanted of the formulas (FS-11 §3.1), or <see langword="null"/> for the results they were
    /// saved with.
    /// </param>
    /// <returns>The model and the tables beside it.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <exception cref="InvalidContainerException">
    /// A required part is missing or malformed (FS-01 §1.4): <c>invalid-input</c>, exit 3.
    /// </exception>
    /// <exception cref="ResourceLimitException">
    /// An FS-12 §5 parse-stage cap was breached: <c>resource-limit</c>, exit 4.
    /// </exception>
    /// <exception cref="FormulasRefusedException">
    /// <paramref name="calculation"/> wants every formula calculated and that cannot be done.
    /// </exception>
    public static LoadedWorkbook Load(
        GuardedPackage package,
        ResourceGovernor governor,
        ReportBuilder report,
        RegionalComposition? regional = null,
        string? deferredChartDetail = null,
        WorkbookCalculationRequest? calculation = null)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(governor);
        ArgumentNullException.ThrowIfNull(report);

        var graph = OpcPartGraph.Build(package, governor, report);

        // FS-01 §2.2, before anything is read out of a part: the detect-only families are a
        // fact about the package, and a workbook that fails later still contained them.
        // The notes are apart: whether they are printed is a setting of their sheet.
        DetectOnlyParts.ReportApartFromNotes(graph, report);

        // §2.1's xl/media/* row, for the same reason: an anchored picture nothing draws is a
        // fact about the package, and the report owes it a sentence whether or not the sheets
        // parse.
        MediaParts.Report(graph, report);

        // FS-05 §12, beside the two above and for the same reason. Unlike them it opens a part,
        // which is why it takes the package and the governor: per-family attribution needs the
        // chart's element names, and RUBRIC §8 builds O(f) from tag ids, so one "a chart is
        // present" entry would leave every per-family tag failing.
        //
        // The READ stays HERE, ahead of the intake below, while FS-05 §1–§2's model read sits
        // after it —
        // the two chart stages are deliberately on opposite sides of the intake, and FS-05 Open 14
        // is where that is written down. The intake throws on a malformed required part (W1004),
        // so a detection pass moved behind it reports nothing at all for a workbook whose sheets
        // do not parse, and the report that FS-12 §10.4 publishes anyway would carry no chart
        // sentence. What the model read needs from the intake is the theme; what this pass needs
        // is only the graph, so nothing is gained by moving it and a whole class of report is lost.
        ChartDetectionLedger detections = ChartParts.DetectParts(package, graph, governor, report);

        try
        {
            return Read(package, graph, governor, report, regional, detections, deferredChartDetail, calculation);
        }
        catch
        {
            // Open 14's property, kept rather than promised. The intake below throws on a malformed
            // required part (W1004) and FS-12 §10.4 publishes the report anyway, so a workbook whose
            // sheets do not parse still has to carry its chart rows — which is exactly what the
            // detection staying ahead of the intake buys, and what holding its sentence back would
            // otherwise give away. ChartDetectionLedger.Report is idempotent, so the caller that
            // deferred cannot double an entry afterwards.
            //
            // It carries the DEFERRING CALLER'S text, not §12's own: idempotency answers "how many
            // times", and what a throw puts at stake is "which sentence". The caller that deferred
            // reports after this call returns, so on this path it never runs at all — publishing
            // the generic detail here would tell a `diagnose` user that a family `convert` draws
            // has not landed, which FS-05 OPEN-32(l) settles the other way for every occurrence of
            // that verb. A caller that deferred nothing gets §12's own sentence, which is the one
            // the success path would have given it.
            detections.Report(report, deferredChartDetail ?? ChartParts.NotRenderedDetail);
            throw;
        }
    }

    /// <summary>
    /// The rest of stages 1–2, after §12's detection has been read off the package.
    /// </summary>
    /// <remarks>
    /// Split out so the failure path above wraps exactly the calls that can throw: a try/catch
    /// around the detection itself would report a ledger that read nothing.
    /// </remarks>
    private static LoadedWorkbook Read(
        GuardedPackage package,
        OpcPartGraph graph,
        ResourceGovernor governor,
        ReportBuilder report,
        RegionalComposition? regional,
        ChartDetectionLedger detections,
        string? deferredChartDetail,
        WorkbookCalculationRequest? calculation)
    {
        // FS-01 §3.1's read: the workbook part, the theme, the styles, the shared strings, the
        // MODEL checkpoint and the per-sheet pass, in the order that section makes normative. It
        // lives in Rendlio.Ooxml rather than here because that section also publishes a
        // report-free form of it for FS-13 §3 step 4's probe host, and the two forms must be one
        // sequence — the drift this comment used to warn about is now a property of the code.
        WorkbookIntake intake;
        try
        {
            intake = WorkbookIntakeReader.Read(package, graph, governor, report, regional);
        }
        catch
        {
            DetectOnlyParts.ReportNotes(graph, report, []);
            throw;
        }

        DetectOnlyParts.ReportNotes(graph, report, intake.SheetsWithPrintedNotes);
        WorkbookModel workbook = intake.Workbook;

        // FS-03 §14, and it has to be here rather than beside the three passes above: a frame is on
        // the model, and the sheet it sits on and the cell its anchor hangs off are what let the
        // report say which frame rather than which part. A frame of a kind FS-03 §12's layer 7
        // does not draw — SmartArt, a slicer — is a loss the report owes
        // a sentence (FS-00 §7); RE-784 minted the seven ids and emitted none of them, and this
        // call is the emission for the kinds still on that list. The three RE-1162 phase 4a draws,
        // and the picture RE-1248 draws, report themselves at the moment of drawing and fall
        // through this pass (FS-19 §11).
        DrawingFrames.Report(workbook, report);

        // FS-05 §1–§2's model read, and AFTER the intake because that order is a requirement
        // rather than a convenience: the theme is read inside §3.1's sequence, and a chart's
        // a:schemeClr resolves against it (FS-01 §6.7.2). Run before, this stage would have no
        // theme to resolve against and every themed series colour would come back unset —
        // silently, because an absent slot and an absent theme look alike to the colour ladder.
        //
        // It reports nothing. §12's reading was taken above, off the same part set, before the
        // intake could throw; this read adds a model and no entry, so the report is identical
        // whether or not it runs. The two passes derive their part set from the graph
        // independently and neither is the other's guard — what holds them to one list is
        // ChartParts.ChartTypeElements, which both dispatch on.
        IReadOnlyDictionary<string, ChartSpace> chartModels =
            ChartReader.Read(package, graph, governor, report, intake.Theme);

        // FS-01 §2.1's images module, over the model's frames: the media each anchored picture that
        // prints reaches, onto WorkbookModel.Media — a JPEG or PNG verbatim, a BMP, GIF or TIFF as
        // the PNG it transcodes to (RE-1253) — under FS-12 §11.2's pre-decode bounds guard and §11
        // item 3's registration of every decode it makes.
        // The picture's own F-IMG-picture sentence is not written at this stage at all: layer 7's
        // picture arm writes it when it decides (FS-19 §11, RE-1248) — a conversion over the
        // sheets it lays out, a diagnose over every sheet — and it reads this table to decide.
        //
        // Deliberately NOT inside FS-01 §3.1's composed intake, and MediaNormalisation's own
        // remarks carry the argument: §3.1's second, report-free form serves FS-13 §3 step 4's
        // probe host, which paginates and needs no pixel — folding this in would open every media
        // part of every workbook in a corpus sweep, and would need a ReportBuilder that form does
        // not have.
        workbook = MediaNormalisation.Apply(package, graph, governor, report, workbook);

        // FS-11, over the finished model and with the package still open: the results of the formulas, as
        // they were saved or calculated. A chart and a linked shape hold a copy of the cells they show, and
        // that is of no use once the cells are calculated.
        (workbook, FormulaReport formulas, bool isCalculated) =
            WorkbookCalculation.Apply(package, graph, governor, report, workbook, calculation);

        // FS-01 §4.6: how far a print area goes that is a formula, and which cells a name stands for, can be results too.
        var names = new NamedCells(workbook);
        workbook = WorkbookReader.WithPrintAreas(workbook, names, report);
        if (isCalculated)
        {
            var texts = new CellTexts(workbook, intake.Styles, regional, calculation?.Culture ?? CultureSpec.EnUs);
            var cells = new WorkbookCells(workbook);
            chartModels = ChartValues.FromCells(chartModels, workbook, cells, names, texts, governor, report);
            workbook = ShapeTexts.FromCells(workbook, cells, names, texts, governor, report);
        }

        // FS-12 §3.1 step 8, once the last part anything is printed from has been read. The parts
        // read above were held against their checksums as they were opened; this is the rest of the
        // file, so that a damaged one never ends as a success because the damage missed the pages.
        package.CheckUnreadParts(report);

        // A caller that did not defer gets exactly what this stage did before the split: §12's
        // sentence for every chart part, at the moment stages 1–2 finish. A caller that deferred
        // owns the timing instead — it will settle which charts a painter drew and report the rest,
        // in the words it named.
        if (deferredChartDetail is null)
        {
            detections.Report(report, ChartParts.NotRenderedDetail);
        }

        return new LoadedWorkbook(
            workbook,
            intake.Styles,
            intake.Theme,
            chartModels,
            formulas,
            intake.WorkbookPart,
            detections,
            intake.Chartsheets);
    }
}
