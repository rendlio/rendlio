using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Ooxml;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Layout;

/// <summary>
/// What the layout stage needs beyond FS-03 §13's three arguments, resolved by the host before the
/// stage runs and fixed for one conversion.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="ILayoutEngine.Layout"/> takes the model, the options and the report and nothing else —
/// FS-03 §13 pins the signature — while several of its inputs come from stages FS-00 §3 places before
/// LAYOUT and are not on the model: the style table (FS-01 §4.1 lists it and <c>WorkbookModel</c>
/// omits it "until the styles front lands them"), the Normal style's resolved face (FS-06 §1's, which
/// FS-03 §2.1 "receives"), the conversion's font resolver and shaper (FS-06 §1 and §6, "one instance
/// per conversion" — §8's cell text and §11's headers and footers shape through them, and every text
/// layer after them will), and the FS-12 §5 registry FS-04 §8's caps and §6.3's two caps travel on.
/// The remaining three are provenance the IR carries (FS-08 §3's <c>meta</c>) and §5.7's reference
/// date, which FS-04 wants resolved rather than defaulted. They arrive here, once, and the engine is
/// built over them.
/// </para>
/// <para>
/// <b>The resolver and the shaper share the run's <see cref="ReportBuilder"/></b> — the one the host
/// later passes to <see cref="ILayoutEngine.Layout"/> — because FS-06 §1's substitutions and §6.7's
/// missing glyphs are reported by them at the moment of decision, into the same report the layout
/// writes. <see cref="NormalFace"/> is the face that resolver produced for the Normal font, so its
/// <c>IrFontId</c> is one of the ids the IR's <c>fonts[]</c> will carry.
/// </para>
/// </remarks>
/// <param name="Styles">The workbook's style table (FS-01 §6), for §4.2(b), FS-04 §3's <c>@dxfId</c>s and §11.2's FS-02 palette.</param>
/// <param name="NormalFace">The workbook's first font as FS-06 §1 resolved it, for §2.1 and §11.4's default font.</param>
/// <param name="NormalSizePt">The Normal font record's size, in points.</param>
/// <param name="Fonts">
/// The conversion's FS-06 §1 resolver — the one <paramref name="NormalFace"/> was resolved through,
/// so the dense <c>IrFontId</c>s §8's text ops carry, §11's line metrics and the IR's <c>fonts[]</c>
/// are one numbering.
/// </param>
/// <param name="Shaper">
/// The conversion's FS-06 §6 shaper, over <paramref name="Fonts"/>; §8's cell text and §11's text
/// runs are shaped through it.
/// <para>
/// <b>The host owns its lifetime, together with the resolver it was built over</b> — it builds both
/// and disposes both when the conversion is done. That is what makes FS-06 §1/§6's "one instance per
/// conversion" hold across a host that calls <see cref="ILayoutEngine.Layout"/> more than once inside
/// one conversion: both calls shape through this shaper, so one set of HarfBuzz faces is opened and
/// §6.7's missing-glyph entries are written once into one report.
/// </para>
/// <para>
/// <b>And it is where the glyph usage FS-07 subsets from comes back.</b> <c>TextShaper.Usage</c> is
/// FS-06 §11.1's union for the conversion, and the shaper records every drawn result into it — so
/// after <see cref="ILayoutEngine.Layout"/> returns, the host reads <c>Shaper.Usage</c> and hands it
/// to <c>FontSubsetter.SubsetAll</c>. <b>Nothing in this stage collects it and
/// <see cref="LayoutResult"/> does not carry it</b>, deliberately: FS-03 §13's seam is
/// <c>(DocumentIr, PageMaps)</c> and stays that, because a union assembled by the layers that draw
/// is complete only while each of them remembers to add to it, and one that forgets ships a subset
/// missing gids the page paints. FS-06 OPEN-18 records the choice and the reasoning; a layout layer
/// that shapes text has nothing to do about it.
/// </para>
/// </param>
/// <param name="Limits">
/// The FS-12 §5 registry, resolved for the run — FS-04 §8's three caps, <c>RENDLIO_MAX_PAGES</c>
/// and <c>RENDLIO_MAX_GRID_ENTRIES</c> are read from it here.
/// </param>
/// <param name="CfReferenceDate">FS-04 §5.7's <b>R</b>, resolved by <see cref="CfReferenceDate.Resolve"/>.</param>
/// <param name="EngineVersion">FS-08 §3's <c>meta.engineVersion</c>.</param>
/// <param name="SourceSha256">FS-08 §3's <c>meta.sourceSha256</c>: the input workbook's digest, lowercase hex.</param>
/// <param name="Regional">
/// <para>The run's <c>--regional-profile</c> composition (FS-10 §2, FS-02 §16.4), or
/// <see langword="null"/> when the command line passed none — which is the default and renders
/// exactly as this stage did before the option existed.</para>
/// <para>It travels beside <paramref name="Styles"/> rather than on it because <c>Rendlio.Model</c>
/// may not reference <c>Rendlio.NumberFormats</c> (FS-00 §4), and it travels at all because the
/// style read's report and this stage's render have to agree about what a machine-composed id
/// resolved to: the report names a code, and the cell has to print that code.</para>
/// </param>
/// <param name="ChartPainter">
/// <para>FS-03 §12's layer 7 for a chart frame (FS-05 §1), or <see langword="null"/> when the host
/// composed none — which is the default and renders exactly as this stage did before the seam
/// existed: no chart is painted and §12's detection sentence for charts stands.</para>
/// <para>It travels here rather than on the model for the reason every other member of this record
/// does: FS-00 §4 puts <c>Rendlio.Charts</c> <em>above</em> this module, so this module cannot name
/// it and the host that can is the one that composes it — the same arrangement
/// <paramref name="Fonts"/> and <paramref name="Shaper"/> arrive under, including their report:
/// a painter writes its occurrences into the run's own <c>ReportBuilder</c>, which it was built
/// over.</para>
/// <para>Optional and last, like <paramref name="Regional"/>, because a run that composes no
/// painter is the milestone's ordinary state rather than a degraded one.</para>
/// </param>
/// <param name="CfExpressions">
/// <para>FS-04 §5.11's external formula engine (FS-11 §2.7) — what an <c>expression</c> rule's
/// condition, a computed <c>cellIs</c> operand and a <c>formula</c> cfvo are all evaluated through —
/// or <see langword="null"/> when the host composed none.</para>
/// <para>It travels here for the reason every other member of this record does: FS-00 §4 puts
/// <c>Rendlio.Recalc</c> at stage 3 and this module at stage 5, so this module declares the seam and
/// cannot implement it, and the host that can see both sides is the one that composes it — one
/// instance per conversion, disposed with it.</para>
/// <para><b><see langword="null"/> is FS-11 §2.7 (g) case 1 and a supported state</b>, not a
/// degraded one: every one of those three constructs is then refused per rule with its cause named
/// (W2502), and every other rule on the sheet renders. Optional and last, like
/// <paramref name="ChartPainter"/>.</para>
/// </param>
/// <param name="Theme">
/// <para>The workbook's resolved theme (FS-01 §6.7.2), or <see langword="null"/> when the package has
/// none or the host passed none. FS-01 §2.1.1's <c>MsftOfcThm_*</c> rule resolves an SVG picture's
/// theme hooks against it (RE-1254), and nothing else in this stage reads it.</para>
/// <para>It travels beside <paramref name="Styles"/> for <paramref name="Styles"/>' own reason: FS-01
/// §4.1 lists <c>Theme</c> on the model and the model does not carry it yet, so the host hands over
/// the value its load produced — the same one every <c>@theme</c> colour of the style table was
/// resolved against.</para>
/// </param>
/// <param name="Governor">
/// <para>The run's FS-12 governor, or <see langword="null"/> for a host that composed none. FS-01
/// §2.1.1 reads an SVG picture's part through <c>GuardedXml</c> (FS-12 §4, RENDLIO005), whose depth
/// and string caps and checkpoints are the governor's (RE-1254).</para>
/// <para>The stage asks it before every page and at every thousandth cell whose height is measured. It
/// can end the stage; it never changes what the stage makes (FS-03 §1).</para>
/// <para>Optional because a host that lays a sheet out over a model with no SVG payload in its media
/// table — every LAY golden, every run whose media FS-01 §2.1's images module did not fill — needs
/// none. An SVG payload reaches the media table only through that module, which runs under the
/// governor, so a host holding one and passing none is refused with an
/// <see cref="InvalidOperationException"/> naming this member rather than drawing in silence.</para>
/// </param>
public sealed record LayoutInputs(
    StyleTable Styles,
    ResolvedFont NormalFace,
    double NormalSizePt,
    FontResolver Fonts,
    TextShaper Shaper,
    ResourceLimits Limits,
    DateOnly CfReferenceDate,
    string EngineVersion,
    string SourceSha256,
    RegionalComposition? Regional = null,
    IChartFramePainter? ChartPainter = null,
    ICfExpressionEvaluator? CfExpressions = null,
    ResolvedTheme? Theme = null,
    ResourceGovernor? Governor = null)
{
    /// <summary>The labels of pivot tables that stand once more at the head of a page (FS-03 §6.7).</summary>
    internal PivotTitles PivotTitles { get; init; } = PivotTitles.None;
}

/// <summary>
/// The first implementation of FS-03 §13's <see cref="ILayoutEngine"/>: §4–§6 over every sheet in
/// the selection, and §12's page assembly on every page — layer 1's background with §11's header on
/// it, the body clip with the body layers inside it, and over them, in layer 8, §11's footer.
/// </summary>
/// <remarks>
/// <para>
/// <b>What it emits, and what it does not.</b> Per page, in §12's order: the explicit white
/// <c>fillRect</c> covering the page (layer 1, "never assumed") and on it the header, then the <c>save</c> /
/// <c>clipRect(printable body)</c> / <c>restore</c> that layers 2–7 draw inside, holding layer 2
/// (<see cref="GridlineLayer"/>, §7), layer 3 (<see cref="CellFillLayer"/>, the effective cell fills,
/// one colour side by side as one area), layer 5
/// (<see cref="BorderLayer"/>, §9.3) and over them layer 6
/// (<see cref="PageContent"/>, §8.1–§8.4's cell text, row-major), then the
/// footer (layer 8), outside that clip as the header is. Layer 7 (<see cref="DrawingLayer"/>, §14's fourth bullet) draws: FS-19's
/// autoshapes, connectors and groups through <see cref="ShapeFramePainter"/>, every anchored picture
/// whose bytes the model's media table holds through <see cref="PictureFramePainter"/> (FS-03
/// §14.1), plus whatever a composed painter gives it for a chart frame — FS-05's, which a
/// conversion composes (RE-1244), and nothing at all on a host that composes none. Layer 4
/// (<see cref="ConditionalFormatLayer"/>) is FS-04's data bars and sparklines; what else a rule sets
/// is drawn by the layer the cell itself is drawn by — its fill in layer 3, its borders in layer 5,
/// its font, number format and icon in layer 6 (<see cref="CfSheetFacets"/>). Each layer is a
/// positioned parameter of <see cref="PageAssembly.Page"/>, so an empty one is a page with nothing of
/// that layer to draw. So the page <em>count</em>, <em>size</em> and
/// <em>order</em> a full-IR golden already pinned are joined by every printed gridline, every cell
/// fill and every shared edge of every page, by the glyphs, their font ids and their baselines, by
/// the page's header and footer, and by a <see cref="LayoutResult"/> whose
/// <see cref="LayoutResult.PageMaps"/> are the numbers FS-09's <c>pages</c> and <c>sheets[]</c>
/// publish.
/// </para>
/// <para>
/// <b>Two passes, because §11.2 needs the whole document.</b> <c>&amp;N</c> is the physical page count
/// of the output and §11.3's logical numbering runs across every printed sheet, so no page's header
/// can be composed until every sheet has been paginated. The first pass paginates the selection and
/// charges the page cap; the second numbers the pages, paints each page's cell content, composes its
/// header and footer and emits it. The IR's <c>fonts[]</c> is the resolver's table after the second
/// pass — every face the cells, the headers and the footers resolved, in first-use order (FS-08 §3).
/// </para>
/// <para>
/// <b>Sheet selection is FS-10's.</b> §4.3: "sheet selection and order come from FS-10
/// (<c>--sheets</c>, <c>--active-sheet</c>; default: all visible worksheets in workbook order)", and
/// <c>Selected</c> is the whole of it — one ladder with three arms and never two filters in
/// sequence. An <em>explicit</em> selection decides on its own:
/// <see cref="RenderOptions.ActiveSheetIndex"/> selects the one sheet at that position,
/// <see cref="RenderOptions.Sheets"/> selects the sheets it names, and neither consults
/// <see cref="SheetVisibility"/> at all — FS-10 §2's ruling on ~~OPEN-18(a)~~ is that naming a
/// sheet selects it whatever the workbook hides it behind. The word <em>visible</em> in §4.3
/// qualifies the third arm, the default, where the candidates are every
/// <see cref="SheetVisibility.Visible"/> sheet in workbook order. A chartsheet in the selection —
/// however it got there — contributes §4.3's one page in its place in workbook order (and none when its
/// drawing holds no chart frame, OPEN-64), with every decision about it recorded by
/// <see cref="Chartsheets"/>.
/// </para>
/// <para>
/// <b>Selection is never ordering.</b> Workbook order is the order §4.3 states, and a selection is
/// applied by asking each candidate whether it is selected rather than by walking the list — so
/// <c>--sheets "Data,Summary"</c> and <c>--sheets "Summary,Data"</c> produce the same document.
/// That half is FS-10 <b>OPEN-18(b)</b>, still open, and not this stage's ruling to take; it is
/// written up on <see cref="RenderOptions.Sheets"/>.
/// </para>
/// <para>
/// <b>What is printed of a selected sheet can also be FS-10's</b>, through
/// <see cref="RenderOptions.PrintRanges"/>: <c>--range</c> replaces a sheet's own
/// <c>_xlnm.Print_Area</c> for the run (FS-03 §4.1), and it changes no sheet's membership of the
/// selection — a sheet with an override the selection excludes prints nothing, exactly as it would
/// without one.
/// </para>
/// <para>
/// <b>FS-12 §5's page cap and grid cap are spent here</b>, and its cap on edited pictures in
/// <see cref="EditBudget"/>. A <see cref="PageBudget"/> and a
/// <see cref="GridBudget"/> are created once per call — each cap is a workbook total, and one call is
/// one workbook — and <see cref="SheetPaginator"/> charges the grid budget with every print area's
/// rows and columns before a sheet's first grid is built, then the page budget with every area's page
/// count before the area's pages are built. So a hostile print area over the whole addressable sheet
/// (FS-12 §2 T17) is refused with W8113 before the loop below sees a page of it, and a union of
/// full-height areas that hides every row to stay under the page cap (T18) is refused with W8114
/// before a grid of it exists — both <c>resource-limit</c>, exit 4. The
/// <see cref="ResourceLimitException"/> unwinds to FS-12 §10's handler like every other; nothing is
/// written to the report here, because the fault carries its own entry.
/// </para>
/// <para>
/// <b>Public since RE-989, and that was the one keyword this type's remarks reserved.</b> It was
/// internal while the host that composes <see cref="LayoutInputs"/> — FS-10's orchestrator — did
/// not exist; <c>Rendlio.Engine</c>'s <c>WorkbookConversion</c> is that host, it lives in another
/// assembly, and FS-00 §4 makes it the project that references everything. So the widening is the
/// stated one and not a new decision: FS-03 §13's published surface is still the records and the
/// interface, FS-14 still owns the *consumer-facing* facade, and what is public here is the
/// engine-internal seam one project above calls. <see cref="PageAssembly"/> stays internal — it is
/// §12's assembly step and has no caller outside this file.
/// </para>
/// <para>
/// <b>What a caller has to compose, and where each piece comes from.</b> <see cref="LayoutInputs"/>
/// is the whole of it: the style table and the theme come back from the shared loader (FS-00 §3
/// stages 1–2), the Normal face and its size are <see cref="NormalFont"/>'s request resolved
/// through FS-06 §1's resolver, the resolver and the shaper are the conversion's own (FS-06 §1/§6,
/// "one instance per conversion" — the host builds both and disposes both), the limits are the run's
/// FS-12 §5 registry, and the last three are provenance the IR carries. Nothing here reads any of
/// them from an ambient source.
/// </para>
/// <para>
/// <b>Pure</b> (FS-03 §1, FS-00 §3 R4): a function of (model, options) and the inputs it was built
/// over. Sheets are walked in model order, areas in §4.1's order, pages in §6.4's, and every report
/// entry is written at the decision that made it (FS-00 §3 R2). §11.2's date and time come from the
/// options alone (<see cref="HeaderFooterFields"/>).
/// </para>
/// </remarks>
public sealed class LayoutEngine : ILayoutEngine
{
    private readonly LayoutInputs _inputs;

    /// <summary>Builds the engine over one conversion's inputs.</summary>
    /// <param name="inputs">The inputs FS-03 §13's signature does not carry.</param>
    /// <exception cref="ArgumentNullException"><paramref name="inputs"/> or one of its reference members is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The Normal face's requested family is blank — a request FS-06 §1 cannot resolve.</exception>
    public LayoutEngine(LayoutInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(inputs.Styles);
        ArgumentNullException.ThrowIfNull(inputs.NormalFace);
        ArgumentNullException.ThrowIfNull(inputs.Fonts);
        ArgumentNullException.ThrowIfNull(inputs.Shaper);
        ArgumentNullException.ThrowIfNull(inputs.Limits);
        ArgumentNullException.ThrowIfNull(inputs.EngineVersion);
        ArgumentNullException.ThrowIfNull(inputs.SourceSha256);

        // §11.4's default font is this family, and FS-06 §1 refuses a request with no
        // family — so a blank one here would surface as an ArgumentException inside the shaper on
        // the first page with a header, naming neither the input nor the rule.
        if (string.IsNullOrWhiteSpace(inputs.NormalFace.Requested.Family))
        {
            throw new ArgumentException(
                "The Normal face's requested family is blank; FS-03 §11.4 makes it the default header/footer font.",
                nameof(inputs));
        }

        _inputs = inputs;
    }

    /// <inheritdoc/>
    public LayoutResult Layout(WorkbookModel model, RenderOptions options, ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(report);

        return Dressed(ref model).LayOut(model, options, report);
    }

    /// <summary>The engine for a workbook whose tables have given their cells the look of a text (FS-01 §6.9).</summary>
    /// <param name="model">The workbook; with these cells afterwards.</param>
    /// <returns>This engine, or one over the styles that the cells name now.</returns>
    private LayoutEngine Dressed(ref WorkbookModel model)
    {
        if (!TableTexts.TryDress(model, _inputs.Styles, out WorkbookModel? dressed, out StyleTable? styles, out PivotTitles titles, _inputs.Governor))
        {
            return this;
        }

        model = dressed;
        return new LayoutEngine(_inputs with { Styles = styles, PivotTitles = titles });
    }

    private LayoutResult LayOut(WorkbookModel model, RenderOptions options, ReportBuilder report)
    {
        // §3.2's measurement, for both passes: the second asks it where the text of a row stands (§8.3). It holds a
        // shaper of its own (AutoHeightCells says why) and that shaper holds HarfBuzz faces, so it is disposed on the way
        // out however this returns — including on the ResourceLimitException FS-12 §5's two caps throw.
        using var autoHeightCells = new AutoHeightCells(_inputs, options.Culture, model.DateSystem, report);

        // Pass 1: §4–§6 over the selection.
        List<LaidSheet> laid = Paginate(model, options, report, autoHeightCells);
        List<SheetPages> paginated = [.. laid.Select(static sheet => sheet.Pages)];
        List<SheetPageMap> maps = [.. paginated.Select(static sheet => sheet.Map)];

        // Pass 2: §11.3's numbering over the whole job, then §12 per page.
        int physicalTotal = paginated.Sum(static sheet => sheet.PageCount);
        IReadOnlyList<IReadOnlyList<int>> logical = HeaderFooterVariants.LogicalNumbers(paginated);

        // §12's layer 6, over the conversion's own shaper rather than one of the engine's: FS-06
        // §1/§6 is "one instance per conversion", the host builds it and hands it over on
        // LayoutInputs, and so this pass and §11's composer shape through the same one — one set
        // of open faces, and §6.7's entries written once into the report both write to.
        using var content = new PageContent(_inputs, _inputs.Shaper, options.Culture, model.DateSystem, report);

        // FS-08 §3's images[], one table for the whole document: the picture arm of §12's layer 7
        // names an entry the first time a page draws it, so ids follow page order and an image two
        // sheets draw is one entry (ImageTable's remarks).
        var images = new ImageTable(model.Media);
        var fontRecords = new FontIndex(_inputs.Styles.Fonts);
        var composer = new HeaderFooterComposer(_inputs, options, model.DateSystem, images, fontRecords, report);

        // §12's layer 7 text — FS-19 §7's bodies — over the same shaper and resolver for the same
        // reason: a body's glyphs belong in FS-06 §11.1's union and its font ids in the one
        // `fonts[]` this document carries. Per conversion, like layer 6, because nothing in it is a
        // fact about one sheet.
        var fonts = new CellFonts(_inputs.Styles, _inputs.Fonts, _inputs.NormalFace, _inputs.NormalSizePt);
        var shapeText = new ShapeTextLayout(_inputs.Shaper, fonts, new TextDecorator(report));
        var noteText = new NoteText(_inputs, fonts, report);

        // §14.2's slicers and timelines, once for the workbook: two sheets can show one column.
        var slicers = new SlicerFrames(
            model,
            _inputs.Styles,
            new SlicerItems(model, _inputs.Styles, options.Culture, _inputs.Regional, _inputs.Governor),
            new SlicerTexts(
                _inputs.Shaper,
                new CellFonts(_inputs.Styles, _inputs.Fonts, _inputs.NormalFace, _inputs.NormalSizePt),
                new TextDecorator(report)));

        // §14.4's form controls ask their linked cells and their entries, and what a cell with a code of its own
        // says about that code is said where the cell is drawn.
        var controlCells = new FormControlCells(
            model,
            _inputs.Styles,
            new CellDisplayFormatter(
                _inputs.Styles, options.Culture, model.DateSystem, new ReportBuilder(report.Messages), _inputs.Regional));

        // §15's links. After pass 1, because a jump leads to a page and all of them are known now.
        LinkLayer? links = options.Links ? new LinkLayer(model, paginated, report) : null;

        // One number for all the sheets' gradients, so that no workbook makes a document without an end of them.
        var bands = new BandBudget(CellGradients.DocumentBands);

        List<IrPage> pages = new(physicalTotal);
        for (int index = 0; index < paginated.Count; index++)
        {
            SheetPages sheet = paginated[index];

            // §4.3: a chartsheet's one page, which is not an area's page and draws none of the body
            // layers a grid feeds — so it is assembled here, before the worksheet walk, and the
            // drawing layer below never sees a chartsheet's frames, printed or not: Chartsheets has
            // already decided every one of them, and a second pass over them would name a frame twice.
            if (sheet.Sheet.Kind == SheetKind.Chartsheet)
            {
                if (sheet.Chartsheet is { } chartsheet && sheet.Setup is { } chartsheetSetup)
                {
                    _inputs.Governor?.Checkpoint(PipelineStage.Layout);
                    pages.Add(AssembleChartsheetPage(
                        new ChartPictures(
                            new PictureSources(
                                images,
                                new SvgPictureTranslations(_inputs.Theme, _inputs.Governor, SvgLimits.Defaults),
                                _inputs.Governor),
                            report,
                            chartsheetSetup.BlackAndWhite),
                        sheet,
                        chartsheet,
                        chartsheetSetup,
                        composer,
                        new HeaderFooterPage(pages.Count + 1, logical[index][0], physicalTotal, sheet.Sheet.Name)));
                }

                continue;
            }

            // §14's fourth bullet, planned BEFORE the guard below and not after it: a frame's
            // painter decides what it draws from the frame and its rectangle alone, so the
            // occurrences that decision owes are owed by a sheet that paginates to nothing exactly
            // as by one that fills ten pages (FS-00 §3 R2). That is the same split
            // SparklineLayer.Plan makes one pass up; what it cannot share is the position, because
            // the rectangle is at the heights the paginated grid carries (FS-03 OPEN-51) and those
            // do not exist until the sheet has been paginated.
            var drawings = DrawingLayer.Plan(
                sheet,
                _inputs.NormalFace,
                _inputs.NormalSizePt,
                _inputs.ChartPainter,
                images,
                shapeText,
                _inputs.Theme,
                _inputs.Governor,
                report,
                slicers,
                controlCells);

            // Before the guard for the same reason: what is said about a link does not turn on whether a
            // page happens to hold its cell.
            SheetLinks? sheetLinks = links?.For(sheet.Sheet);

            if (sheet.Setup is not ResolvedPageSetup setup || sheet.PageCount == 0)
            {
                // Setup is non-null wherever a page exists: a sheet §4.3 never lays out has no
                // areas. A sheet with no pages has no header to compose either (§11.3's counter
                // skips it too), and no page for §7's or §9's layer to be drawn on — neither layer's
                // Report records anything for a sheet whose pages were never walked.
                continue;
            }

            // FS-04's answers, for every layer below. One instance per sheet: a cell is asked about by
            // each of them and evaluated once.
            CfSheetFacets? rules = laid[index].Rules;
            ICellFacets facets = rules is null ? NoCellFacets.Instance : rules;
            rules?.Prepare(sheet.Areas);

            // §7's and §9's layers are per sheet and drawn per page, and each record is written once,
            // after the sheet's last page.
            // §8.9's layer is per sheet for the same reason §7's and §9's are: its two records —
            // F-LAY-merge and W3013 — are once per merged range however many pages draw it, and one
            // MergeIndex then serves the cell walk and §7's interior-edge rule.
            var merges = new MergeLayout(sheet.Sheet, sheet.Areas);
            var borders = new BorderLayer(sheet.Sheet, _inputs.Styles, merges.Index, facets, setup.BlackAndWhite);
            var gridlines = new GridlineLayer(
                sheet.Sheet,
                _inputs.Styles,
                setup.PrintGridlines && !setup.Draft,
                merges.Index,
                facets,
                setup.PrintsCellFills);

            // §7's other half. The headings bring the outline of the page with them.
            HeadingLayer? headings = setup.PrintHeadings ? new HeadingLayer(_inputs, fonts, sheet.Sheet, setup.Draft) : null;

            // §12's layer 3. Per sheet like the three above, and for the plainest of their reasons:
            // FS-01 §6.2's ladder memoises the covering `cols` span per column, which is the same
            // answer on every page of the sheet.
            var fills = new CellFillLayer(sheet.Sheet, _inputs.Styles, merges.Index, bands, facets, borders.Leaning);

            // §12's layer 4. It records nothing either: FS-04 reports a rule when it is collected and a
            // sparkline when it is planned, whether or not a page happens to show the cell.
            var formats = new ConditionalFormatLayer(sheet.Sheet, facets, laid[index].Sparklines, merges.Index);

            // §16.2, and §16.1's pages behind the loop below.
            var notes = NoteBoxLayer.Plan(sheet, _inputs.NormalFace, _inputs.NormalSizePt, noteText);

            HeaderFooterSheetState state = HeaderFooterComposer.Begin(sheet.Sheet, setup);
            var lastCell = new LastCellFont(
                sheet.Sheet,
                _inputs.Styles,
                fontRecords,
                facets,
                (row, cell, columns) => content.IsShrunk(sheet.Sheet, row, cell, columns, merges.Index, setup, facets));
            int pageInSheet = 0;
            foreach (AreaPages area in sheet.Areas)
            {
                foreach (PagePlacement placement in area.Pages)
                {
                    _inputs.Governor?.Checkpoint(PipelineStage.Layout);

                    double titleWidthPt = placement.Slice.TitleCols ? area.Columns.TitleExtent : 0.0;
                    double titleHeightPt = placement.Slice.TitleRows ? area.Rows.TitleExtent : 0.0;

                    // §12's body layers are placed against one set of axes and one list of §8.9
                    // placements, built here rather than by each of them (PageFrame).
                    var frame = PageFrame.Of(sheet, placement, merges);

                    var page = new HeaderFooterPage(
                        pages.Count + 1,
                        logical[index][pageInSheet],
                        physicalTotal,
                        sheet.Sheet.Name);
                    pageInSheet++;

                    // The texts first: neither layer of lines draws one that a text runs over.
                    var over = new EdgesUnderText();
                    IReadOnlyList<IrOp> cells = content.Paint(sheet, placement, merges, frame, over, facets, sheetLinks, borders.Leaning);

                    // §7 reads §9.3's per-edge decision rather than resolving §9.1 a second time, so
                    // layer 2 is collected by the walk that emits layer 5 — which is also what keeps
                    // the two layers' strokes on the same lines.
                    GridlinePage grid = gridlines.Page(frame);
                    IReadOnlyList<IrOp> strokes = setup.Draft ? [] : borders.Page(placement, frame, grid, over);
                    IReadOnlyList<IrOp> drawn = drawings?.Page(placement.ForDrawings, area, titleWidthPt, titleHeightPt, setup) ?? [];

                    // §11.4: where a note is written after the cells, it is not black whatever they are in.
                    (IReadOnlyList<IrOp> header, IReadOnlyList<IrOp> footer) = composer.Compose(
                        state,
                        page,
                        font => notes?.HasText(frame, placement.ScaleFactor) is true
                            ? false
                            : lastCell.IsRecord(font, sheet.Areas[placement.Slice.AreaIndex].Grid, frame));

                    pages.Add(PageAssembly.Page(
                        setup,
                        placement,
                        header,
                        grid.Ops,
                        setup.PrintsCellFills ? fills.Page(placement, frame) : [],
                        setup.PrintsCellFills ? formats.Page(placement, frame) : [],
                        [.. grid.SeamOps, .. strokes, .. headings?.Page(placement, frame) ?? grid.Outline(placement)],
                        cells,
                        drawn,
                        footer,
                        notes?.Page(placement, area, titleWidthPt, titleHeightPt, setup)) with
                    {
                        Links = sheetLinks?.Page(placement, frame, PageGeometry.BodyRect(setup, placement)),
                    });
                }
            }

            for (int page = 0; page < (sheet.Notes?.Pages.Count ?? 0); page++)
            {
                _inputs.Governor?.Checkpoint(PipelineStage.Layout);
                (IReadOnlyList<IrOp> header, IReadOnlyList<IrOp> footer) = composer.Compose(
                    state,
                    new HeaderFooterPage(pages.Count + 1, logical[index][pageInSheet], physicalTotal, sheet.Sheet.Name));
                pageInSheet++;
                pages.Add(PageAssembly.Page(
                    setup,
                    NoteList.Placement(setup),
                    header,
                    gridlines: [],
                    cellFills: [],
                    conditionalFormatting: [],
                    borders: [],
                    content: [],
                    drawings: [],
                    footer,
                    sheet.Notes!.Page(page, sheet.Sheet, setup, noteText)));
            }

            if (sheet.Notes is not null)
            {
                report.Add(Features.F_LAY_CommentsPrint, FeatureStatus.Rendered, ReportLocation.ForSheet(sheet.Sheet.Name));
            }

            notes?.Report(report);
            gridlines.Report(report);
            if (headings is not null)
            {
                report.Add(Features.F_LAY_Headings, FeatureStatus.Rendered, ReportLocation.ForSheet(sheet.Sheet.Name));
            }

            fills.Report(report);
            borders.Report(report);
            merges.Report(report);

            // Layer 6's one per-sheet record — §8.6 step 5's W3017, "once per sheet (with count)".
            // It writes to the report the pass was built over rather than to this one, which is what
            // keeps §3.2's measuring instance of the same pass out of it (CellContentLayout.ReportSheet).
            content.Report(sheet.Sheet.Name);
            composer.End(state);
        }

        // FS-08 §3's fonts[]: every face the run resolved, in IrFontId order — the ids the text ops
        // above carry. Read after the walk, because a face is resolved by the cell that first asks
        // for it; the resolver's own list is already dense and ordered, and IrValidator refuses a
        // fontId the document does not declare (FS-08 §7). images[] is read after the walk for the
        // same reason: an entry exists once a page's image op has named it, and not before.
        var document = new DocumentIr(
            IrJson.VersionOf(pages),
            // meta.title is FS-10's --title carried verbatim (FS-08 §3), null included: FS-07 §9's
            // rule 1 reads a non-null Title as the document's, and its later rules own the stem
            // fallback a null one asks for. Nothing is resolved here — the stem is a path fragment
            // and FS-10 §7.1's exclusion class 1 keeps those out of a run's identity.
            new IrMeta(_inputs.EngineVersion, _inputs.SourceSha256, options.Deterministic, options.Title),
            _inputs.Fonts.ToIrFonts(),
            [.. images.Images],
            pages);

        return new LayoutResult(document, maps);
    }

    /// <summary>
    /// FS-03 §4.3's chartsheet page: §12's layer 1 with the header and the footer on it, and over them layer
    /// 7's one chart frame — layers 2–6 have no input on a sheet with no cells.
    /// </summary>
    /// <param name="pictures">The pictures the chart's elements may be filled with.</param>
    /// <param name="sheet">The chartsheet, as pass 1 left it.</param>
    /// <param name="page">§4.3's decision: the frame drawn, its rectangle and the page's placement.</param>
    /// <param name="setup">The chartsheet's own resolved page setup (§5).</param>
    /// <param name="composer">§11's composer for the run.</param>
    /// <param name="place">The page's place in the print, the numbers §11.3 gave it, and the sheet name.</param>
    /// <returns>The page.</returns>
    /// <remarks>
    /// <para>
    /// <b>The footer lies under the chart too,</b> unlike a worksheet's, which lies over the cells: so Excel
    /// paints a chartsheet (§12).
    /// </para>
    /// <para>
    /// <b>The painter's contract is kept exactly, and the transform is the identity scale.</b> §14 has a
    /// painter lay a frame out in sheet points and applies the page transform at emission. A
    /// chartsheet's sheet space is its drawing's own absolute space, so the frame is planned once over
    /// <c>xdr:pos</c>/<c>xdr:ext</c> as they stand and painted once with the body's top-left corner as
    /// the origin and a scale of 1 — §4.3's measured rule that the chart is drawn at the size its anchor
    /// states, with nothing fitted or filled. The clip is the printable body, which is the block a
    /// chartsheet's page shows: a frame larger than the body, or placed past it by <c>xdr:pos</c>, is cut
    /// at the body's edge, as Excel was measured to cut it.
    /// </para>
    /// <para>
    /// <b>A run that composes no painter still prints the page</b>, with its header and footer and no
    /// chart — the state every LAY golden is in, and the one in which FS-05 §12's detection sentence for
    /// the chart stands, as it does for a worksheet's chart frame on such a run.
    /// </para>
    /// </remarks>
    private IrPage AssembleChartsheetPage(
        ChartPictures pictures,
        SheetPages sheet,
        ChartsheetPage page,
        ResolvedPageSetup setup,
        HeaderFooterComposer composer,
        HeaderFooterPage place)
    {
        IrRect body = PageGeometry.BodyRect(setup);
        IReadOnlyList<IrOp> drawing = [];

        if (page is { Frame: { } stated, SheetRect: { } rect } && _inputs.ChartPainter is { } painter)
        {
            DrawingFrame frame = setup.BlackAndWhite ? PrintedDrawings.InBlackAndWhite(stated) : stated;
            IChartFramePlan? plan = painter.Plan(
                new ChartFramePlanRequest(sheet.Sheet, frame, rect, DrawingFrames.Locate(sheet.Sheet, frame))
                {
                    Pictures = pictures.Picture,
                });

            // A body with no area (OPEN-28's floor) shows nothing, so nothing is painted into it — the
            // plan was still made, because the occurrences its decision owes are owed by the decision
            // to draw and not by the page (FS-00 §3 R2).
            if (plan is not null && body is { W: > 0.0, H: > 0.0 })
            {
                IReadOnlyList<IrOp> painted = plan.Paint(page.Transform, body);
                if (painted.Count > 0)
                {
                    drawing = [new IrSaveOp(), new IrClipRectOp(body), .. painted, new IrRestoreOp()];
                }
            }
        }

        HeaderFooterSheetState state = HeaderFooterComposer.Begin(sheet.Sheet, setup);
        (IReadOnlyList<IrOp> header, IReadOnlyList<IrOp> footer) = composer.Compose(state, place);
        composer.End(state);

        return PageAssembly.Page(
            setup,
            page.Placement,
            header: [.. header, .. footer],
            gridlines: [],
            cellFills: [],
            conditionalFormatting: [],
            borders: [],
            content: [],
            drawing,
            footer: []);
    }

    /// <summary>
    /// FS-03 §13.1's probe mode for a caller that already has a <see cref="LayoutInputs"/>: what
    /// §4–§6 decided about a workbook, without emitting an IR.
    /// </summary>
    /// <param name="model">The workbook model, as <see cref="Layout"/> takes it.</param>
    /// <param name="options">
    /// The options, as <see cref="Layout"/> takes them. The same (model, options) that produced a
    /// document produce the pages of that document here, in the same order — see
    /// <see cref="ProbePage.PageNumber"/>.
    /// </param>
    /// <param name="report">The accumulator §4–§6's decisions are written to.</param>
    /// <returns>One record per printed page, in emission order.</returns>
    /// <exception cref="ArgumentNullException">Any argument is <see langword="null"/>.</exception>
    /// <exception cref="Rendlio.Ooxml.ResourceLimitException">
    /// The workbook passes one of FS-12 §5's two layout-stage caps, exactly as <see cref="Layout"/>
    /// describes: a probe run is charged the same budgets by the same code, so a workbook a
    /// conversion refuses is a workbook a probe refuses.
    /// </exception>
    /// <remarks>
    /// <para>
    /// <b><see langword="internal"/>, and the published route is <see cref="LayoutProbe.Pages"/>.</b>
    /// This overload takes the report and the composed inputs, which is exactly what the consumer
    /// FS-13 §3 step 4 names cannot supply — see <see cref="LayoutProbe"/> for both reasons. It also
    /// measures §3.2 through the <see cref="LayoutInputs.Fonts"/> it was built over, which assigns
    /// <c>IrFontId</c>s in first-use order: a caller that probed one workbook and then converted
    /// another through the same inputs would put the first workbook's faces in the second one's
    /// <c>fonts[]</c>, so this is not a member a host may reach for between conversions. The public
    /// route owns a resolver per call and has neither problem.
    /// </para>
    /// <para>
    /// <b>It runs the engine's own pass 1</b> — <see cref="Paginate"/>, the same method
    /// <see cref="Layout"/> calls, over the same <see cref="LayoutInputs"/> — so the grid metrics are
    /// the ones the document was drawn from and the page boundaries are the ones it was cut at. What
    /// it leaves out is pass 2: no header is composed, no cell is shaped into a glyph run, no page is
    /// assembled. That is FS-13 §3 step 4's "probe mode, no rendering".
    /// </para>
    /// </remarks>
    internal IReadOnlyList<ProbePage> Probe(WorkbookModel model, RenderOptions options, ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(report);

        LayoutEngine engine = Dressed(ref model);
        using var autoHeightCells = new AutoHeightCells(engine._inputs, options.Culture, model.DateSystem, report);
        return LayoutProbe.Flatten([.. engine.Paginate(model, options, report, autoHeightCells).Select(static sheet => sheet.Pages)]);
    }

    /// <summary>
    /// Pass 1 — §4–§6 over FS-10's selection, charging FS-12 §5's two caps — for the conversion and
    /// for the probe alike.
    /// </summary>
    /// <param name="model">The workbook model.</param>
    /// <param name="options">The options, whose <see cref="RenderOptions.Sheets"/> narrows the selection.</param>
    /// <param name="report">The accumulator §4–§6's decisions are written to.</param>
    /// <param name="autoHeightCells">§3.2's measurement of the cells.</param>
    /// <returns>One entry per sheet the run considered, in FS-10's order.</returns>
    /// <remarks>
    /// <b>One walk, because two would be free to disagree.</b> <see cref="Probe"/> publishes a page
    /// number that is the IR's page index plus one, which holds only while the two paths select the
    /// same sheets, paginate them with the same inputs and visit them in the same order. Sharing the
    /// pass is what makes that a property of the code rather than of two comments agreeing.
    /// </remarks>
    private List<LaidSheet> Paginate(WorkbookModel model, RenderOptions options, ReportBuilder report, AutoHeightCells autoHeightCells)
    {
        // FS-12 §5's two layout caps are workbook totals — §6.4 concatenates every sheet's areas into
        // one document — so each budget is one per call, not one per sheet and not one per engine: an
        // engine is built once per conversion, and this call is the conversion.
        var pageBudget = PageBudget.For(_inputs.Limits);
        var gridBudget = GridBudget.For(_inputs.Limits);

        var reach = new TextReach(_inputs, options.Culture, model.DateSystem, report);
        var noteText = new NoteText(
            _inputs, new CellFonts(_inputs.Styles, _inputs.Fonts, _inputs.NormalFace, _inputs.NormalSizePt), report);

        List<LaidSheet> paginated = [];
        foreach (Sheet sheet in model.Sheets)
        {
            // §4.3's selection, as one ladder with three arms and never two filters in a row. An
            // EXPLICIT selection — a name given to --sheets, or the sheet --active-sheet resolved —
            // decides on its own and the visibility test is not applied to it at all: FS-10 §2's
            // ruling on OPEN-18(a) is that naming a sheet selects it whatever the workbook's @state
            // says. The DEFAULT selection is the one the word "visible" in §4.3 qualifies. Written
            // as one ladder because the earlier shape — visibility first, then the name filter —
            // could not express that at all, and because "a hidden sheet is skipped" and "a named
            // sheet is printed" are two answers to one question rather than two questions.
            if (!Selected(sheet, options))
            {
                continue;
            }

            SheetTables.Classify(sheet, _inputs.Styles, report);

            // FS-04 §9.6, before the sheet is cut into pages and whether or not it ever is: the
            // decision to draw a sparkline or refuse it is made from its group and its values
            // alone, so the occurrence is owed here and not from a paint site (FS-00 §3 R2). The report
            // a reader gets for a sparkline does not depend on whether a page happened to hold its cell.
            IReadOnlyList<SparklineCell> sparklines = SparklineLayer.Plan(sheet, model.Sheets, report, model.ActiveTab);
            CfSheetFacets? rules = Rules(sheet, model.DateSystem, report);

            SheetPages paginatedSheet = SheetPaginator.Paginate(
                sheet,
                model.DefinedNames,
                _inputs.Styles,
                _inputs.NormalFace,
                _inputs.NormalSizePt,
                report,
                pageBudget,
                gridBudget,
                autoHeightCells,

                // FS-10 §2's --range, for the sheets it names and no others. By name and last
                // because this parameter is optional: SheetPaginator.Paginate is reached from a
                // dozen test call sites that state no override, and a run with no --range is
                // exactly that state.
                printRanges: options.PrintRanges,
                defaultPaper: options.DefaultPaper,
                reach: reach,
                noteText: noteText);

            paginated.Add(new LaidSheet(paginatedSheet, rules, sparklines));
        }

        return paginated;
    }

    /// <summary>
    /// FS-03 §4.3's selection, over one sheet: whether this run prints it at all.
    /// </summary>
    /// <param name="sheet">The candidate, walked in workbook order.</param>
    /// <param name="options">The run's options, carrying FS-10 §2's two selection flags.</param>
    /// <returns>Whether the sheet is in the run.</returns>
    /// <remarks>
    /// <para>
    /// <b>Three arms, in FS-10 §2's own precedence — which is that there is none.</b> The two flags
    /// cannot both be set: <b>FS-10</b> §2 refuses that command line (<b>FS-10 OPEN-24</b>) and
    /// <see cref="RenderOptions"/>' constructor refuses the pair for a caller that skipped the
    /// check, so the order the two are tested in here is unobservable and the ladder is a
    /// convenience rather than a rule.
    /// </para>
    /// <para>
    /// <b>Asked of the sheet, never of the list.</b> The walk is over the workbook and each
    /// candidate is asked whether the selection names it, so §4.3's workbook order survives a
    /// selection written in any order — FS-10 <b>OPEN-18(b)</b>, the half that is still open, and
    /// not a ruling this method is free to take. Matching is ordinal, which is §2's "exact,
    /// case-sensitive" and not a case-folding rule invented here.
    /// </para>
    /// </remarks>
    private static bool Selected(Sheet sheet, RenderOptions options)
    {
        if (options.ActiveSheetIndex is { } active)
        {
            return sheet.Index == active;
        }

        if (options.Sheets is { } selection)
        {
            return selection.Contains(sheet.Name, StringComparer.Ordinal);
        }

        // §4.3's default, and the one arm the word "visible" qualifies. A hidden sheet is not in the
        // run at all, so it has no page map — FS-09's sheets[] still lists it, with `printed: false`
        // and `hidden: true`, which is what says why.
        return sheet.Visibility == SheetVisibility.Visible;
    }

    /// <summary>One sheet after pass 1: its pages, and what pass 2 draws in them from FS-04.</summary>
    /// <param name="Pages">§4–§6's answer.</param>
    /// <param name="Rules">The sheet's conditional formatting, or <see langword="null"/> when it states none.</param>
    /// <param name="Sparklines">The sheet's sparklines that are drawn.</param>
    private sealed record LaidSheet(
        SheetPages Pages,
        CfSheetFacets? Rules,
        IReadOnlyList<SparklineCell> Sparklines);

    /// <summary>
    /// One sheet's conditional formatting, for every layer that draws a cell, or <see langword="null"/>
    /// for a sheet that states none, which spends nothing of FS-04 §8's budget.
    /// </summary>
    private CfSheetFacets? Rules(Sheet sheet, DateSystem dateSystem, ReportBuilder report)
    {
        if (sheet.Kind != SheetKind.Worksheet
            || (sheet.ConditionalFormatting.Count == 0 && sheet.ConditionalFormattingExtensions.Count == 0))
        {
            return null;
        }

        return new CfSheetFacets(CfEvaluator.Create(
            sheet,
            _inputs.Styles,
            report,
            new CfEvaluationContext(_inputs.CfReferenceDate, dateSystem),
            _inputs.Limits,
            twinMerge: null,
            _inputs.CfExpressions,
            _inputs.Regional));
    }
}

/// <summary>
/// FS-03 §12's page assembly: layer 1 with the header on it, the clip frame around layers 2–7 with
/// all six body layers inside it in the section's order, and the footer, layer 8, over them.
/// </summary>
/// <remarks>
/// <para>
/// §12: "1. Page background: explicit white <c>fillRect</c> covering the page (never assumed)", and
/// "The body layers 2–7 are wrapped in <c>save</c>/<c>clipRect(printable body rect)</c>/…/<c>restore</c>.
/// The header and the footer emit outside that clip." So a page is <c>fillRect</c>, §11's header, <c>save</c>,
/// <c>clipRect</c>, layers 2, 3, 4, 5, 6 and 7 in that order, <c>restore</c>, then §11's footer. White is FS-00 §6's
/// sRGB, opaque, taken from <c>Rendlio.Model.Rgba</c> unchanged (FS-08 §4).
/// </para>
/// <para>
/// <b>The header lies under the sheet and the footer over it,</b> as in Excel: a picture in a header is a
/// watermark, and the fill of a cell covers the line of a header that is longer than the margin is high.
/// </para>
/// <para>
/// <b>Every layer is a parameter, and the order is this method's alone.</b> Eight lists arrive in
/// §12's order and are concatenated in it; nothing decides an order downstream and no layer can
/// append to another's. An empty list is a page with nothing of that layer to draw.
/// </para>
/// <para>
/// The ops are passed in rather than produced here: §7 and §9.3 need the sheet, the style table and
/// the area's grid, §12's layer 3 needs FS-01 §6.2's ladder and §8 needs the shaper and the resolved
/// faces, none of which a page-assembly helper has any other use for, and the clip they sit inside
/// is §9.3 step 5's own ("border ops are clipped to the page body rect").
/// </para>
/// </remarks>
internal static class PageAssembly
{
    /// <summary>
    /// How many frame ops a page carries: the background and the three-op clip frame.
    /// </summary>
    /// <remarks>
    /// It is no index: the header stands between the first of the four and the other three, and the body
    /// before the last. Who wants the header or the footer of a page looks for the <c>save</c> that opens
    /// the frame and the <c>restore</c> that closes it, as the §11 tests do.
    /// </remarks>
    internal const int FrameOpCount = 4;

    /// <summary>One page's ops: layer 1 and the header, the body clip frame with layers 2–7 inside it, then the footer.</summary>
    /// <param name="setup">The sheet's resolved page setup, for the page size and §5.4's body rect.</param>
    /// <param name="placement">The page's placement; carried for the children that fill the frame.</param>
    /// <param name="header">§11's header of this page, in paint order; empty when the page has none.</param>
    /// <param name="gridlines">
    /// §12's layer 2 for this page (§7), in paint order; empty when the sheet's
    /// <c>printOptions/@gridLines</c> is clear, which is a page with no printed gridline and not a
    /// page whose layer 2 has not been implemented.
    /// </param>
    /// <param name="cellFills">
    /// §12's layer 3 for this page (<see cref="CellFillLayer"/>), by the first cell of each area; empty
    /// for a page no cell of which states an effective fill.
    /// </param>
    /// <param name="conditionalFormatting">
    /// §12's layer 4 for this page (<see cref="ConditionalFormatLayer"/>): FS-04's data bars and
    /// sparklines, over the cell fills.
    /// </param>
    /// <param name="borders">
    /// §12's layer 5 for this page (§9.3), in paint order; an empty list is a page with no border
    /// and not a page whose layer 5 has not been implemented.
    /// </param>
    /// <param name="content">
    /// §12's layer 6 for this page (§8.1–§8.4), in row-major cell order. An empty list is a page
    /// with nothing to draw and not a page whose layer 6 has not been implemented.
    /// </param>
    /// <param name="drawings">
    /// §12's layer 7 for this page — every frame of a drawing part in document order, each wrapped
    /// in its own <c>save</c>/<c>clipRect</c>/<c>restore</c> (<see cref="DrawingLayer"/>, §14's
    /// fourth bullet). Empty for a page that holds no part of any frame, and for a sheet whose only
    /// frames draw nothing — a picture whose bytes the model's media table does not hold, a chart
    /// on a run that composed no painter (<see cref="LayoutInputs.ChartPainter"/>), or a kind no
    /// painter draws yet.
    /// </param>
    /// <param name="footer">§11's footer of this page, in paint order; empty when the page has none.</param>
    /// <param name="notes">§16's notes, over the sheet and outside its clip; <see langword="null"/> for a page without any.</param>
    /// <returns>The page.</returns>
    /// <exception cref="ArgumentNullException">Any reference argument is <see langword="null"/>.</exception>
    internal static IrPage Page(
        ResolvedPageSetup setup,
        PagePlacement placement,
        IReadOnlyList<IrOp> header,
        IReadOnlyList<IrOp> gridlines,
        IReadOnlyList<IrOp> cellFills,
        IReadOnlyList<IrOp> conditionalFormatting,
        IReadOnlyList<IrOp> borders,
        IReadOnlyList<IrOp> content,
        IReadOnlyList<IrOp> drawings,
        IReadOnlyList<IrOp> footer,
        IReadOnlyList<IrOp>? notes = null)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(placement);
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(gridlines);
        ArgumentNullException.ThrowIfNull(cellFills);
        ArgumentNullException.ThrowIfNull(conditionalFormatting);
        ArgumentNullException.ThrowIfNull(borders);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(drawings);
        ArgumentNullException.ThrowIfNull(footer);

        int body = gridlines.Count
            + cellFills.Count
            + conditionalFormatting.Count
            + borders.Count
            + content.Count
            + drawings.Count;

        List<IrOp> ops = new(FrameOpCount + header.Count + body + footer.Count)
        {
            new IrFillRectOp(new IrRect(0.0, 0.0, setup.PaperWPt, setup.PaperHPt), Rgba.White.Value),
        };
        ops.AddRange(header);
        ops.Add(new IrSaveOp());
        ops.Add(new IrClipRectOp(PageGeometry.BodyRect(setup, placement)));

        // §12's body order, and the only place it is stated: 2 gridlines, 3 cell fills, 4 CF
        // geometry, 5 borders, 6 cell content, 7 drawings.
        ops.AddRange(gridlines);
        ops.AddRange(cellFills);
        ops.AddRange(conditionalFormatting);
        ops.AddRange(borders);
        ops.AddRange(content);
        ops.AddRange(drawings);
        ops.Add(new IrRestoreOp());
        ops.AddRange(notes ?? []);
        ops.AddRange(footer);

        return new IrPage(setup.PaperWPt, setup.PaperHPt, ops);
    }
}
