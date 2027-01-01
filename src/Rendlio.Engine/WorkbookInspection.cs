using Rendlio.Charts;
using Rendlio.Layout;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Ooxml;
using Rendlio.Report;
using IRecalcEngine = Rendlio.Recalc.IRecalcEngine;

namespace Rendlio.Engine;

/// <summary>
/// The FS-09 §5 diagnose pipeline: FS-00 §3 stages 1–2 — <see cref="WorkbookLoading.Load"/> — and,
/// on top of them, the four passes that are the whole of what stage 4 owes a run which renders
/// nothing — FS-04 §3's rule <em>collection</em>, FS-04 §9.6's sparkline
/// <em>classification</em>, FS-03 §5's print-settings classification and FS-02's format-code
/// diagnostics — beside the one decision of stage 5 that needs no page: FS-19 §2–§6's grade for
/// every drawing frame layer 7 draws. It writes no document, so it is a
/// <see cref="ConversionPipeline"/> that never touches the scope it is handed.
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
/// <b>Why it collects conditional formatting, and why it stops inside stage 4 rather than after
/// it</b> (RE-1360, FS-09 §5). FS-09 §4 defines exit 2 as "this file contains content Rendlio Sheets
/// would not fully render", so a workbook whose only unsupported construct is a CF rule has to reach
/// that rung from <c>diagnose</c> as it does from <c>convert</c> — two verbs disagreeing about one
/// file is the silence FS-00 §7 calls a defect. FS-04 §3's collection is what answers it: every
/// code the module owns is raised there, "before a cell is looked at"
/// (the unpublished cf-stage-placement note), because each is a fact about a <em>rule</em> — which
/// range it names, which <c>@dxfId</c> it claims, whether its condition needs an engine this build
/// has not got. None of that needs a page. <b>W2512 is not an exception to that</b>, whatever its
/// place among §8's caps suggests: the first cap counts the rules a sheet states, so
/// <c>CfCaps.Bind</c> meters it inside <c>CfRuleCollection.Collect</c> and a sheet over
/// <c>RENDLIO_MAX_CF_RULES</c> raises it on this path — the code is merely the only one a walk can
/// raise <em>again</em>, for the two caps the paragraph below says this pipeline never spends. So the
/// collection runs and the two passes after it do
/// not: no <c>RunFormattingPass</c>, no <c>Walk</c>, no <see cref="CfEvaluator.Evaluate(CellRef)"/>,
/// and therefore no painted facet and no <c>RenderedCells</c> — a diagnose has none to offer, since
/// which cells render is FS-03 §4's answer and there is no LAYOUT stage here to ask.
/// </para>
/// <para>
/// <b>Why sparklines are classified beside them, though they are not rules</b> (RE-1395, FS-09 §5).
/// FS-04 §9's sparklines are not <c>cfRule</c>s and reach the model by a path
/// <see cref="CfEvaluator.Create"/> never touches — the worksheet's own <c>extLst</c>, read into
/// <see cref="Sheet.SparklineGroups"/> — so the collection above does not reach them, and for that
/// one construct the asymmetry it was made to close would otherwise still stand: a workbook whose
/// only unsupported construct is a sparkline column exits 2 from <c>convert</c> and exited 0 from
/// <c>diagnose</c>. The argument that settles it is the collection's own, reaching a different
/// section unchanged: §9.6's status is decided from the group's attributes and its cached values
/// alone — an <c>xm:f</c> outside §9.1's grammar, values further apart than a double can hold — and
/// none of that needs a page, which is why
/// <see cref="SparklineLayer.Classify"/> asks for a sheet and a report and nothing else. It is the
/// same call a conversion makes, made over every sheet for the reason the collection is: this
/// command takes no <c>--sheets</c>. The drawable list that call plans is discarded by the member
/// itself, because FS-03 §12's layer 4 is where one would be placed and this run reaches no layer.
/// </para>
/// <para>
/// <b>Why drawing frames are graded, though nothing is drawn</b> (RE-1434, FS-09 §5). FS-19 §11
/// moves a frame kind out of the pre-render emitter — <c>DrawingFrames.Report</c>, which
/// <see cref="WorkbookLoading.Load"/> runs at stage 2 — once layer 7 draws it, and RE-1162 phase 4a
/// did that for <c>xdr:sp</c>, <c>xdr:cxnSp</c> and <c>xdr:grpSp</c>. Layer 7 is stage 5's, so from
/// that change until this one a diagnose said nothing about any of the three: a workbook whose only
/// unsupported construct is an autoshape without an outline of ours converted
/// at exit 2 and diagnosed at exit 0. The argument that settles it is the collection's again, reaching a third
/// section: every grade FS-19 §2–§6 give is decided from the frame — the preset, the fill and
/// line elements, the effect flags, a flip beside a rotation, a group's child space — and none of it
/// needs a page, which is why <see cref="DrawingLayer.Classify"/> asks for a sheet and a report and
/// nothing else. What this run cannot have is FS-03 §14's rectangle, which is resolved through a
/// grid it never measures; FS-09 §5 states what that leaves the two verbs disagreeing about, and
/// FS-19 §10.1's three page-assembly codes stay a conversion's because they are facts about pages.
/// </para>
/// <para>
/// <b>Why print settings and format codes are classified beside them</b> (RE-1458, FS-09 §5,
/// FS-09 OPEN-6). Seven registered ids are raised by a conversion in stages this pipeline never
/// reaches, so a workbook could exit 2 from <c>convert</c> and 0 from <c>diagnose</c>.
/// <b>Five of the seven need no page</b>, and the two passes here are what reach them:
/// <see cref="PrintSettingsInspection.Classify"/> for <c>F-LAY-comments-print</c>
/// (<c>pageSetup/@cellComments</c>) and
/// <c>F-LAY-hf-path</c> / <c>F-LAY-hf-picture</c> (a <c>&amp;Z</c> or <c>&amp;G</c> in a
/// <c>headerFooter</c> string), and <see cref="NumberFormatInspection.Classify"/> for
/// <c>F-NUM-cjk-era</c> and <c>F-NUM-lang-modifier</c> — with <c>F-NUM-locale</c>, which is not one of
/// the seven, reached by the same compile. Each is an
/// attribute, a character or a format code a producer wrote into a part, so both passes are the
/// collection's own argument reaching two more fronts unchanged. Each reads exactly as far as the
/// markup decides and no further: the header/footer strings §11.3's two attributes make selectable,
/// and the codes the file's non-blank cells name — a string no attribute selects, or a code only a
/// blank cell carries, is one no conversion reads either. <b>The other two are FS-06's text
/// readings</b> — <c>F-TXT-cjk</c> and <c>F-TXT-rtl</c> — and they are deliberately <em>not</em>
/// here, for the two different reasons FS-09 §5 states: the first turns on whether this host's
/// fonts cover the characters, which is not a fact about the file at all, and the second is a fact
/// about the file raised per shaped run of a <em>rendered</em> cell, which is FS-03 §4's answer and
/// the half of OPEN-6 still open.
/// </para>
/// <para>
/// <b>Which of FS-04 §8's three caps that spends, precisely.</b> The rule-count cap, and only it.
/// §8 meters "the rule count at collection, before a cell is looked at", so it is inseparable from
/// the pass that bounds this report and is enforced here exactly as a conversion enforces it. The
/// statistics-domain cap is metered per rule "immediately before that rule's first match" and the
/// evaluation cap counts <c>(rule, cell)</c> pairs — a diagnose reaches neither, so no rule is cut
/// for a quantity this run never measures, and FS-04 <b>Open 29</b>'s cadence is read against a
/// conversion's walk exactly as it was before this pipeline collected anything. The classification
/// adds no fourth cap and spends none: FS-04 §9.7 says §8's three "do not extend to this section
/// and no cap of its own is invented", and the two bounds it names in their place — FS-12 §3's
/// per-entry decompressed-byte limit on the worksheet part, and FS-12 §5's cap on the
/// cells a file states — are spent at PARSE and by the model, which this pipeline ran in
/// full before it classified anything. The frame grade spends none of the three and adds none either:
/// FS-19 §12 states no FS-12 row of its own, because a drawing part is already bounded by FS-12 §4's
/// hardened reader and §5's registry, both spent at PARSE. Nor do the print-settings and format-code
/// passes: §5's resolution reads a handful of attributes per sheet and §11.1's tokenizer at most six
/// strings, all inside the worksheet part FS-12 §3's per-entry limit bounds, and the format-code pass
/// visits the cells the model holds — FS-12 §5's <c>RENDLIO_MAX_CELLS</c>, spent at PARSE — and
/// compiles each distinct code once, a set no larger than the <c>cellXfs</c> table
/// <c>RENDLIO_MAX_STYLES</c> bounds.
/// </para>
/// <para>
/// <b>Why it stops where it does.</b> FS-10 §3 makes <c>diagnose</c> an answer to "what is in this
/// workbook and what would Rendlio Sheets do with it" — not a rendering — so the work that turns a
/// model into pages has nothing to contribute to it: no grid, no pagination, no page. What it takes
/// from stage 5 is the one decision made before any of that, the frame grade above, asked for
/// without the stage. The report it produces is the FS-09 schema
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
/// with the model when this method returns. The collection above adds no channel to that list, and
/// the reason is where the characters come from rather than how short the list is: every string
/// FS-04's templates interpolate is read out of a <c>cfRule</c> — an <c>@iconSet</c> token, a
/// computed <c>cellIs</c> operand (W2502, when the engine refuses that formula for a cause of its
/// own), an x14 twin key, a <c>@dxfId</c>, the run's own reference date — and a rule's markup is
/// the class <c>c/@t</c>'s value is already in, which is the half of §5's sentence
/// <c>DiagnoseCellContentPrivacyTests</c> pins as permitted. W2501 is not on that list whatever
/// its template's wording suggests: all four of its sites carry a cfvo's position or a fixed
/// subject, never an operand. None of them is a cell's value: no template here reads
/// <c>sheetData</c>, and an <c>expression</c> rule's own condition is not quoted even by the code
/// that refuses it — FS-04 §5.11 leaves that shape nothing to disambiguate, so W2502 carries the
/// cause alone at that site, as it does at every site for a cause that belongs to the whole rule.
/// The classification adds none either, and for a shorter reason than the collection needed: FS-04
/// §9.6 raises no code at all, its three details are compile-time constants of
/// <see cref="SparklineLayer"/>, and the cached values <c>SparklineValues</c> reads decide whether a
/// mark is drawn without one of them reaching a string. Its locations are a sheet name and a host
/// cell's address, which are two of the four kinds FS-09 §2's own shape requires. The frame grade
/// adds none, because a drawing part holds no cell: its details are compile-time constants of
/// <c>ShapeFramePainter</c>, its locations are the sheet, the anchor's corner and the frame's
/// <c>xdr:cNvPr/@name</c> — FS-09 §2's <c>objectId</c>, which the pre-render emitter wrote into this
/// report for every frame before layer 7 drew any — and what its W42xx templates interpolate is
/// markup read out of the drawing part by the code that reports it: a preset's <c>@prst</c>, a
/// pattern's or a dash's preset, an arrowhead's type, and the guide formula W4210 names when it
/// could not evaluate it. A text body is graded from its markup and never quoted: FS-19 §7's
/// <c>F-LAY-textbox</c> details and W4209's readings are compile-time constants too, so no character
/// a body holds reaches a string (FS-09 §5). The print-settings pass adds markup and no channel:
/// <c>W3016</c> quotes <c>@cellComments</c>' value, <c>W3008</c> the name of the media part of a
/// header's picture and <c>W3023</c> its place and the attributes left out — none of it in
/// <c>sheetData</c>, and no character of a header or footer. The format-code pass reads
/// a cell's value for one bit, whether it is blank, and publishes the modifier <c>W2102</c> names
/// out of a code in <c>styles.xml</c>, at the first cell that carried the code — a sheet and a
/// reference, two of the kinds FS-09 §2's own shape requires.
/// </para>
/// <para>
/// <b>The FS-12 protocol still applies, and the cadence this pipeline keeps is item 1's pair plus
/// one checkpoint per sheet — and item 2's every thousand rows, inside the one pass that walks
/// them.</b> This runs inside <see cref="ConversionEngine.Convert"/>, so the
/// governor's deadline and memory cap are in force, a hostile container is refused by the same
/// guards a conversion uses, and the report is emitted exactly once whatever the outcome (FS-12
/// §10.4). The two passes this pipeline had before the collection take no checkpoint of their own
/// and still need none — <c>UnrenderedSheets.Report</c> and the <c>AddSheet</c> loop are both
/// O(sheets). The collection is the first input-scaled work on this path, so it is bracketed by
/// <see cref="ResourceGovernor.RunStage(PipelineStage, Action)"/> — FS-12 §6 item 1's entry and
/// exit — and takes a further checkpoint per sheet inside. The classification is the second such
/// pass, and it runs inside that same bracket and behind that same per-sheet checkpoint rather than
/// taking one of its own: what the cadence counts is sheets, because that is the quantity FS-12 §5
/// lets a hostile file make large, and a checkpoint per pass would move with this file instead. The
/// print-settings pass, the format-code pass and the frame grade join it on exactly those terms, so
/// the cadence is the collection's pair plus one per sheet — and, for the one pass that walks rows,
/// one per FS-12 §6 item 2's thousand rows. Four of the five are not interruptible below one sheet:
/// <c>CfRuleCollection.Collect</c>, <c>SparklineLayer.Plan</c>, <c>PrintSettingsInspection.Classify</c>
/// and <c>DrawingLayer.Classify</c> take no governor, which is the granularity a conversion has for the
/// same work too, since its whole LAYOUT stage sits between that stage's own two checkpoints. The
/// format-code pass is the fifth, and the one whose work inside a sheet scales with the sheet's
/// rows: it is layout row processing in item 2's own words, so <see cref="NumberFormatInspection"/>
/// is handed the governor and counts rows on <c>CheckpointCounter.PerRow</c>, the counter PARSE's
/// worksheet reader keeps for the same cells. The stage label is
/// <see cref="PipelineStage.Layout"/> because
/// FS-12 §6 pins the enum at six members with none for FS-00 §3's stage 4, and because a conversion
/// meters this same call under it; the label names a stage in a limit's message and never changes
/// what a checkpoint enforces, so it decides nothing here, least of all a timing (see the envelope
/// below, where <c>layoutMs</c> is 0 because no LAYOUT stage ran).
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
    public static ConversionPipeline ForFile(string path) => ForFile(path, engineFactory: null);

    /// <summary>
    /// <see cref="ForFile(string)"/> with FS-11 §2.7's engine source named, for the reason
    /// <see cref="WorkbookConversion"/>'s own four-argument <c>ForFile</c> gives:
    /// <c>artifacts/native/</c> is absent on a fresh checkout and present in CI, so a suite
    /// inside <c>rendlio.sln</c> that let the default composition decide would return a verdict that
    /// turns on whether a container build had run.
    /// </summary>
    /// <param name="path">The container's path.</param>
    /// <param name="engineFactory">
    /// FS-11 §4's engine. <see langword="null"/> is the shipped composition — the native adapter,
    /// probed for under §5.3's layout — and is what the public overload passes.
    /// </param>
    /// <returns>A pipeline for <see cref="ConversionEngine.Convert"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> is null or empty.</exception>
    internal static ConversionPipeline ForFile(string path, Func<IRecalcEngine?>? engineFactory)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return For(governor => GuardedPackage.Open(path, governor), engineFactory);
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
    public static ConversionPipeline For(Func<ResourceGovernor, GuardedPackage> open) =>
        For(open, engineFactory: null);

    /// <summary>
    /// <see cref="For(Func{ResourceGovernor, GuardedPackage})"/> with FS-11 §2.7's engine source
    /// named — see <see cref="ForFile(string, Func{IRecalcEngine})"/> for why a suite has to be able
    /// to name it.
    /// </summary>
    /// <param name="open">Opens the container under the run's governor.</param>
    /// <param name="engineFactory">
    /// FS-11 §4's engine. <see langword="null"/> is the shipped composition.
    /// </param>
    /// <returns>A pipeline for <see cref="ConversionEngine.Convert"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="open"/> is null.</exception>
    internal static ConversionPipeline For(
        Func<ResourceGovernor, GuardedPackage> open,
        Func<IRecalcEngine?>? engineFactory)
    {
        ArgumentNullException.ThrowIfNull(open);
        return (context, _) => Inspect(context, open, engineFactory);
    }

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

        var cfContext = new CfEvaluationContext(cfReferenceDate, workbook.DateSystem);

        // Bracketed, because this is the first input-scaled work this pipeline does after PARSE and
        // FS-12 §6 item 1 wants a checkpoint on either side of it — through RunStage rather than two
        // bare calls, for the reason §6's implementation paragraph gives: the cadence is a primitive
        // and not a habit each site is trusted to keep. PipelineStage.Layout is the label for the
        // reason the class remarks set out — §6 pins the enum at six members and none of them is
        // FS-00 §3's stage 4, and a conversion meters this same call under Layout because it runs
        // inside LayoutEngine — so it is the existing tree's answer to "which stage is this metered
        // under", not a claim that a LAYOUT stage ran here.
        governor.RunStage(PipelineStage.Layout, () =>
        {
            // FS-02's format codes are published once per code per RUN (FS-02 §5), so the pass that
            // owes them is one object across every sheet rather than a call per sheet that would
            // start counting again; it is asked one sheet at a time below, behind the same
            // checkpoint as the others (RE-1458).
            var formats = NumberFormatInspection.Create(
                loaded.Styles,
                culture,
                workbook.DateSystem,
                report,
                governor);

            // And for the slicers: a table that several of them filter is read once.
            var slicers = SlicerInspection.Create(workbook, loaded.Styles, culture, report, governor);

            // One object across the sheets for the same reason: a broken picture is reported once per part.
            var pictures = PictureInspection.Create(workbook.Media, loaded.Theme, governor);

            foreach (Sheet sheet in workbook.Sheets)
            {
                // Per sheet, so a workbook at FS-12 §5's permitted shape — many sheets each stating
                // rules toward MaxCfRulesPerSheet — unwinds at the deadline rather than at the end
                // of the pass. A function of sheets counted and never of elapsed time, so where a
                // run checkpoints does not vary between runs (FS-00 §3 R4, FS-12 §6's own rule for
                // the counted cadences).
                governor.Checkpoint(PipelineStage.Layout);

                // FS-01 §6.9: what of a table's look prints otherwise than in Excel is a fact about the file, and
                // stands before the rules as it does in a conversion.
                SheetTables.Classify(sheet, loaded.Styles, report);

                // Every sheet, for UnrenderedSheets.Report's reason below: the command takes no
                // `--sheets`, so nothing was excluded and there is no selection for a rule to fall
                // outside of. The evaluator is discarded because the collection's whole product for
                // this run is what it put in the report on the way — FS-04's per-rule codes and the
                // F-CF-* occurrences — and the rules it holds are the input to a walk this pipeline
                // does not run. A sheet stating no CF costs the construction and nothing else:
                // CfDomain derives its used range lazily, so no cell is touched on its account.
                _ = CfEvaluator.Create(
                    sheet,
                    loaded.Styles,
                    report,
                    cfContext,
                    request.Limits,
                    twinMerge: null,
                    expressions);

                // FS-04 §9.6, beside the collection and behind the same checkpoint: a sparkline is
                // not a cfRule and the call above never sees one, so without this line the two
                // verbs went on disagreeing about a workbook whose only unsupported construct is a
                // sparkline (RE-1395). Every sheet again, for the same reason. The second argument
                // is the WHOLE workbook's sheets and not this one — §9.1 admits a sheet-qualified
                // xm:f, and a reference to a sheet the workbook does not hold is one of §9.6's own
                // refusals, which a single-sheet list would turn into every cross-sheet sparkline's
                // refusal.
                SparklineLayer.Classify(sheet, workbook.Sheets, report);

                // FS-03 §5's print settings, the same argument reaching the worksheet part's own
                // markup (RE-1458): @cellComments, @headings and a &Z or &G in a headerFooter string
                // are attributes and characters a producer wrote there, so a workbook whose only
                // unsupported construct is one of them has to reach FS-09 §4's exit 2 from either
                // verb. Every sheet again; the pass itself resolves a worksheet's and a chartsheet's
                // setup and skips the dialog and macro sheets FS-03 §4.3 gives none, and reads only
                // the header/footer strings §11.3's two attributes make selectable.
                // It resolves §5 and reads §11.1's strings and stops there — no print region, no
                // pagination — because everything past that is a statement about pages.
                PrintSettingsInspection.Classify(sheet, pictures, report);

                // FS-02's format codes, the last of stage 4's passes (RE-1458). A CJK era, Thai
                // calendar or unrecognised bracketed modifier is decided while a code is COMPILED,
                // so it is knowable from styles.xml and the cells that name the code, with no value
                // formatted and no page; the cells are the ones that carry a value, because a code
                // only a blank cell carries is one no conversion compiles. Every sheet again, and
                // the instance's FS-12 §6 item 2 row checkpoints inside it.
                formats.Classify(sheet);

                // FS-19 §2–§6, after stage 4's passes and behind the same checkpoint: the
                // pre-render emitter stopped reporting xdr:sp, xdr:cxnSp and xdr:grpSp when layer 7
                // started drawing them, and layer 7 is a stage this pipeline does not run — so
                // without this line a diagnose said nothing about any of the three while a conversion
                // of the same bytes reached exit 2 on them (RE-1434). Every sheet again, for the same
                // reason. The grade is the one layer 7 records, decided without a page; §10.1's
                // page-assembly codes are a conversion's alone. FS-03 §14.1's picture grade rides the
                // same call since RE-1248 took xdr:pic out of that emitter, and it is why the media
                // table goes in: whether a picture's bytes were admitted is the one fact its grade
                // needs that the frame does not carry, and the load above ran FS-01 §2.1's images
                // module for this verb exactly as for a conversion. FS-01 §2.1.1's SVG grade is the
                // translator's, so it needs the two inputs a conversion's layout stage is given: the
                // theme an SVG's MsftOfcThm_* hooks resolve against, and the governor its part is
                // read under (RE-1254).
                DrawingLayer.Classify(sheet, pictures, report, workbook);

                // FS-03 §14.2's slicers and timelines, which the same layer draws from parts beside the drawing.
                slicers.Classify(sheet);

                // FS-03 §15's links, which layout reports as well: which address may be written and which
                // place a jump names are facts about the file.
                LinkLayer.Classify(sheet, workbook, report);

                // FS-03 §4.3's decisions about a chartsheet (RE-1941): which page it prints and
                // which of its drawing's frames that page draws, each recorded as F-LAY-chartsheet
                // at the grade a conversion records — every one of them a fact about the markup, so
                // the two verbs agree about a chartsheet without this one cutting a page. Every sheet
                // again; the call records nothing for any other kind.
                Chartsheets.Classify(sheet, report);
            }
        });

        // FS-01 §4.9, with the selection a diagnose run means by it: every sheet. The command takes
        // no `--sheets`, so nothing was excluded, and FS-09 §4 makes diagnose's exit 2 "this file
        // contains content Rendlio Sheets would not fully render" — which a dialog or macro sheet is
        // whether or not a pagination this run never performs would have reached it. Reporting the
        // whole workbook `skipped` instead would answer a question nobody asked. FS-09 OPEN-6 (b),
        // ratified with the rest of that row; a chartsheet left this rule with RE-1941, since FS-03
        // §4.3 renders one.
        UnrenderedSheets.Report(
            workbook.Sheets,
            workbook.Sheets.Select(static sheet => sheet.Index).ToHashSet(),
            report);

        foreach (Sheet sheet in workbook.Sheets)
        {
            // `hidden` is the conversion's own expression and not a second reading of it, because
            // FS-09 §2 defines the field as a fact about the *file* — "whether the workbook hides
            // it — `@state` of `hidden` or `veryHidden`" — and a fact about the file does not vary
            // with the verb that read it. Left unset it defaulted to `false` for every row, so a
            // diagnose told its reader the workbook hides nothing while a conversion of the same
            // bytes said it hides two (RE-1489): two verbs disagreeing about one file, which is the
            // silence FS-00 §7 calls a defect and which §5's own argument above is made against.
            // `printed` is untouched: OPEN-6 narrows *that* field for want of a LAYOUT stage and
            // says of this one that a run which paginates nothing "can answer the second
            // [disqualifier] outright", which is what this line does. `Output` stays null, and
            // truthfully — §2 makes it the document a sheet's pages were written as, and this run
            // writes none.
            report.AddSheet(new SheetEntry(sheet.Name, sheet.Index, WouldPrint(sheet))
            {
                Hidden = sheet.Visibility != SheetVisibility.Visible,
            });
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

            // FS-11 §2.7 (h): "the caller folds it into the envelope's formula block", on the same
            // terms as a conversion — absent when no rule ever needed the engine, so a workbook
            // stating no CF produces the formula block this pipeline produced before it collected
            // anything, byte for byte. Read after the collection, because that is the pass that asks.
            Formulas = loaded.Formulas with { ExpressionEvaluator = expressions.ExpressionEvaluator },

            // Read off the governor's monotonic counter rather than a second clock — FS-12 §8.1's
            // is the only elapsed time this run measures — and bucketed by WorkbookConversion's own
            // rule: each named field brackets one stage and nothing else, so they sum to less than
            // the total by exactly what runs between them. Here parseMs is stages 1-2 alone, and the
            // five passes after it are outside every bucket: layoutMs and renderMs are 0 because no
            // LAYOUT stage ran — no grid, no pagination, no page — and no EMIT stage either, and
            // putting the passes' cost in either — or in parseMs, which is documented as the parse
            // stage — would name a stage this run has none of. The frame grade is layer 7's
            // decision and not its stage: it is asked for over the frame alone, which is the whole
            // reason a diagnose can ask it. FS-09 §5 states the two zeroes as a property of the mode.
            Timings = new Timings(
                (parsedAt - started).TotalMilliseconds,
                LayoutMs: 0,
                RenderMs: 0,
                total.TotalMilliseconds),
        };
    }
}
