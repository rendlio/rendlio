using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Layout;

/// <summary>
/// One printed page of a probe run — FS-03 §13.1's probe surface, and the input FS-13 §3 step 4 maps
/// a cell range through to per-page rectangles.
/// </summary>
/// <remarks>
/// <para>
/// <b>What a consumer does with it.</b> A cell range lands on this page when it meets
/// <see cref="Slice"/>; where it lands is a prefix sum over <see cref="Grid"/> from the slice's first
/// body row and column, scaled by <see cref="ScaleFactor"/> and offset by
/// <see cref="BodyOriginXPt"/>/<see cref="BodyOriginYPt"/>. That is the same arithmetic
/// <c>BorderLayer</c> and <c>PageContent</c> do to place a stroke and a glyph, over the same three
/// numbers, which is the point: a probe that carried its own projection could disagree with the
/// document it is measuring.
/// </para>
/// <para>
/// <b>The grid is the area's, not the sheet's.</b> §6.1 takes titles from the sheet even where the
/// print area excludes them, so <c>SheetPaginator</c> builds one grid per print area over the area
/// widened to the title band — and a sheet with a comma-separated <c>_xlnm.Print_Area</c> (§4.1)
/// therefore has one grid per rectangle, each starting at its own column and row. Every page carries
/// the grid it was paginated over, by reference, so the pages of one area share one grid and a
/// consumer never has to ask which of a sheet's grids applies. <see cref="PageSlice.AreaIndex"/> is
/// which rectangle it was.
/// </para>
/// <para>
/// <b>Hidden rows and columns are present at zero extent</b> — <see cref="ColMetric.Hidden"/> and
/// <see cref="RowMetric.Hidden"/>, §2.4 step 2 and §3.1 — because §6.3 step 1 paginates over them.
/// So the prefix sum runs over every index between the slice's bounds with no gaps, and a consumer
/// that skipped them would place every later column short.
/// </para>
/// <para>
/// <b>A chartsheet's page (§4.3) shows no cell</b>, and says so in the members a cell range is mapped
/// through: its <see cref="Grid"/> has no column and no row, and its <see cref="Slice"/> is empty —
/// first row and column 1, last 0 — so no range meets it. Its <see cref="ScaleFactor"/> is 1 and its
/// body origin is the printable body's top-left corner, which is §14's transform for a chartsheet's
/// drawing: a frame's <c>xdr:pos</c>/<c>xdr:ext</c> lands on the page at that origin, unscaled. The page
/// is in the list at all because <see cref="PageNumber"/> has to keep counting the document's pages.
/// </para>
/// </remarks>
/// <param name="PageNumber">
/// The page's 1-based number in the document, in the order the pages come out: sheets in FS-10's
/// selection order, that sheet's print areas in §4.1's order, and each area's pages in §6.4's. It is
/// therefore the 1-based index of the matching <c>IrPage</c> in
/// <see cref="LayoutResult.Ir"/>'s <c>Pages</c> — the numbering a rasteriser's page index shares, and
/// the reason a probe run over the same (model, options) can be aligned page-for-page with an emitted
/// document. Not §11.3's logical page number, which restarts per sheet and can be set by
/// <c>firstPageNumber</c>; that one is a header field and nothing addresses a page by it.
/// </param>
/// <param name="SheetIndex">The sheet's index in the workbook, as <c>Rendlio.Model.Sheet.Index</c> assigns it — <see cref="SheetPageMap.SheetIndex"/>.</param>
/// <param name="SheetName">The sheet's name, verbatim from the model.</param>
/// <param name="Grid">The grid this page's print area was paginated over (§2, §3).</param>
/// <param name="Slice">The page's body rows and columns, and whether it repeats §6.1's titles.</param>
/// <param name="ScaleFactor">
/// §5.3's <c>s/100</c> — the factor every sheet-space extent on this page is multiplied by, after
/// fit-to-page has narrowed it (§5.3 steps 2–7). Never a percentage.
/// </param>
/// <param name="BodyOriginXPt">
/// The page x of the top-left corner of the <b>body</b> slice, in points on a top-left origin: §6.5's
/// placement of the whole content block, plus the repeated title columns' extent at final scale where
/// this page repeats them. It is <em>not</em> the block's own origin — a page that repeats titles
/// starts its body one title band in, and a consumer given the block origin would place every body
/// cell of every such page too far left.
/// </param>
/// <param name="BodyOriginYPt">The page y of the same corner, on the same terms.</param>
public sealed record ProbePage(
    int PageNumber,
    int SheetIndex,
    string SheetName,
    SheetGrid Grid,
    PageSlice Slice,
    double ScaleFactor,
    double BodyOriginXPt,
    double BodyOriginYPt);

/// <summary>
/// FS-03 §13.1's probe mode: §4–§6 over a workbook, published as <see cref="ProbePage"/> records,
/// emitting no IR and asking its caller for no accumulator.
/// </summary>
/// <remarks>
/// <para>
/// <b>Static, and it obliges its caller to name no report type.</b> The consumer FS-13 §3 step 4
/// names is the harness tool project, and it may not bind a <c>Rendlio.Report</c> type at all: the
/// HRN diagnostic namespace sits outside the engine's W-ranges precisely so a measuring apparatus
/// cannot write into a user's report, and
/// <c>HrnTableTests.The_tool_cannot_reach_a_compat_report</c> asserts it over the emitted assembly
/// references. A report-free <em>signature</em> is not enough for that, and RE-1073 review round 1
/// is where that was measured: <see cref="LayoutEngine"/>'s own probe overload takes a
/// <see cref="LayoutInputs"/>, whose <see cref="LayoutInputs.Fonts"/> and
/// <see cref="LayoutInputs.Shaper"/> have one public constructor each and both take a
/// <see cref="ReportBuilder"/>, and whose <see cref="LayoutInputs.NormalFace"/> can only come from
/// <c>FontResolver.Resolve(FontKey, ReportLocation)</c> — so a caller composing the inputs binds
/// three <c>Rendlio.Report</c> types before it reaches the probe. This class composes the FS-06 half
/// itself, over an accumulator of its own, so the call site names none of them. Being
/// <see langword="static"/> is the other half: there is no instance to construct either.
/// </para>
/// <para>
/// <b>What that does not settle, said here so it is not mistaken for settled.</b> Two of the six
/// arguments are FS-01 reader outputs, and reading them takes a <see cref="ReportBuilder"/>:
/// <c>WorkbookReader.Read</c> for the model (and <c>WorksheetReader.Read</c> for its sheets, without
/// which <c>Sheet.Print</c> is null and a probe measures nothing) and <c>StyleTableReader.Read</c>
/// for the style table — <c>StyleTable.Synthetic</c> being FS-01 §6.1's table for a workbook with no
/// <c>styles.xml</c>, not a route to a real one's styles. So this class removes one obstacle between
/// that consumer and a probe and not the one it meets first; a report-free FS-01 intake is FS-01's
/// decision.
/// </para>
/// <para>
/// <b>What the discarded accumulator costs, and why it is safe.</b> §4–§6 decide deviations as they
/// go and FS-00 §3 R2 has them written at the moment of decision, so pagination cannot run with
/// nowhere to put them; this builds one over <see cref="LayoutStageMessages.Messages"/> and drops it.
/// Nothing is thereby unreported — FS-13 §3 step 1 renders the same workbook through the CLI with
/// compat-report emission on, over the same options, and that run publishes every entry this one
/// discards. A probe is a second reading of a document whose report the harness already holds; it is
/// not a conversion and must never be used as one, which is why the conversion seam stays the
/// one-member <see cref="ILayoutEngine"/> and this is not on it.
/// </para>
/// <para>
/// <b>It owns the font stack it measures through.</b> A resolver assigns dense <c>IrFontId</c>s in
/// first-use order, so a probe sharing a conversion's resolver would put the probed workbook's faces
/// in the converted document's <c>fonts[]</c> and its substitution entries in that run's report — the
/// same (model, options) then producing different IR bytes depending on whether a probe ran first,
/// against FS-00 §3 R4. So the resolver and the shaper are built per call and disposed on the way
/// out, and no state of a probe run outlives it.
/// </para>
/// <para>
/// <b>It reads the pagination the engine did; it does not paginate again.</b> The call goes through
/// <see cref="LayoutEngine"/>'s pass 1 — the same method <see cref="ILayoutEngine.Layout"/> calls —
/// so the grid metrics are the ones a document would be drawn from and the page boundaries are the
/// ones it would be cut at. A probe that re-derived a page boundary would be a second implementation
/// of §6.3, free to disagree with the document on exactly the workbooks a harness is measuring.
/// </para>
/// </remarks>
public static class LayoutProbe
{
    /// <summary>
    /// The part an FS-06 §3 substitution of the Normal face is attributed to — the same string
    /// <c>WorkbookConversion</c> uses, because it is the same resolution.
    /// </summary>
    private const string StylesPart = "xl/styles.xml";

    /// <summary>
    /// The grid a chartsheet's page carries: no column, no row, and no §2/§3 default either, because a
    /// chartsheet has no grid for §2.3 or §3.1 to have resolved one for. One instance, shared by
    /// reference, as an area's pages share their area's grid.
    /// </summary>
    private static readonly SheetGrid ChartsheetGrid = new([], [], DefaultColWidthPt: 0.0, DefaultRowHeightPt: 0.0, MdwPx: 0);

    /// <summary>
    /// Probes a workbook: the grid metrics and the per-page slices and placement FS-13 §3 step 4 maps
    /// a cell range through to per-page rectangles.
    /// </summary>
    /// <param name="model">The workbook model (FS-01), as <see cref="ILayoutEngine.Layout"/> takes it.</param>
    /// <param name="options">
    /// The options, as <see cref="ILayoutEngine.Layout"/> takes them. The same (model, options) that
    /// would produce a document produce that document's pages here, in the same order — see
    /// <see cref="ProbePage.PageNumber"/>.
    /// </param>
    /// <param name="styles">The workbook's style table, as <see cref="LayoutInputs.Styles"/> takes it.</param>
    /// <param name="fontOptions">
    /// FS-06 §1's font sources. <b>Not defaulted, deliberately:</b> the Normal face decides §2.1's
    /// MDW, which decides every column width and therefore every page boundary, so a probe resolving
    /// fonts differently from the render it is measuring would answer about a different document.
    /// FS-13 §3 step 1 renders with "font directory = active profile"; pass that profile's sources
    /// here.
    /// </param>
    /// <param name="limits">The FS-12 §5 registry for the run — the same two caps a conversion is charged.</param>
    /// <param name="cfReferenceDate">
    /// FS-04 §5.7's <b>R</b>, which a conversion takes as an input and a probe of the same run states
    /// alike. <see cref="CfReferenceDate.DeterministicReferenceDate"/> is the value a deterministic
    /// run uses.
    /// </param>
    /// <returns>One record per printed page, ascending by <see cref="ProbePage.PageNumber"/>.</returns>
    /// <exception cref="ArgumentNullException">Any reference argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The Normal style's requested family is blank — a request FS-06 §1 cannot resolve.
    /// </exception>
    /// <exception cref="ResourceLimitException">
    /// The workbook passes one of FS-12 §5's two layout-stage caps (W8113, W8114 — both
    /// <c>resource-limit</c>, exit 4). A probe is charged the same budgets by the same code, so a
    /// workbook a conversion refuses is a workbook a probe refuses.
    /// </exception>
    public static IReadOnlyList<ProbePage> Pages(
        WorkbookModel model,
        RenderOptions options,
        StyleTable styles,
        FontResolverOptions fontOptions,
        ResourceLimits limits,
        DateOnly cfReferenceDate)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(fontOptions);
        ArgumentNullException.ThrowIfNull(limits);

        var report = new ReportBuilder(LayoutStageMessages.Messages);

        // FS-06 §1/§6's pair, built here and disposed here — the shaper owns HarfBuzz faces, and the
        // resolver's id numbering must not outlive the probe (this type's remarks say why).
        var fonts = new FontResolver(fontOptions, report);
        using var shaper = new TextShaper(fonts, report);

        // §2.1 receives the Normal style's resolved face; NormalFont is FS-03's own reading of which
        // font record that is, so the probe and a conversion ask the same question of the styles —
        // request, location and all (WorkbookConversion resolves it with this exact pair). The
        // location matters even though this report is discarded: it is what an FS-06 §3 substitution
        // would be attributed to, and two spellings of it would make the probe's entry and the
        // render's entry two facts.
        ResolvedFont normalFace = fonts.Resolve(
            NormalFont.KeyOf(styles),
            ReportLocation.ForObject(null, StylesPart));

        var engine = new LayoutEngine(new LayoutInputs(
            styles,
            normalFace,
            NormalFont.SizePtOf(styles),
            fonts,
            shaper,
            limits,
            cfReferenceDate,

            // FS-08 §3's two provenance strings. A probe emits no IR, so nothing reads either; empty
            // rather than invented, because a version string no document carries is a string a reader
            // could mistake for one.
            EngineVersion: string.Empty,
            SourceSha256: string.Empty));

        return engine.Probe(model, options, report);
    }

    /// <summary>
    /// Flattens a paginated selection into FS-13 §3 step 4's per-page records, numbering the pages in
    /// emission order.
    /// </summary>
    /// <param name="paginated">The selection as pass 1 paginated it, in FS-10's sheet order.</param>
    /// <returns>One record per printed page, ascending by <see cref="ProbePage.PageNumber"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paginated"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// The walk is <c>LayoutEngine.Layout</c>'s pass-2 walk with the drawing left out: sheet, then
    /// area, then page — or a chartsheet's one page, where pass 2 emits it. A sheet that printed
    /// nothing has no areas and no chartsheet page, and so contributes no record and consumes no number
    /// — which is what makes <see cref="ProbePage.PageNumber"/> agree with the IR's page index, since
    /// pass 2 skips such a sheet before it appends a page.
    /// </remarks>
    internal static IReadOnlyList<ProbePage> Flatten(IReadOnlyList<SheetPages> paginated)
    {
        ArgumentNullException.ThrowIfNull(paginated);

        List<ProbePage> probed = [];
        int number = 0;
        foreach (SheetPages sheet in paginated)
        {
            // §4.3's chartsheet page takes its number where pass 2 emits it — in workbook order,
            // between the sheets around it — so every later sheet's pages keep the IR's numbering.
            // It shows no cell: an empty grid, the empty slice ChartsheetPage carries, scale 1 and the
            // printable body's corner, which are the three numbers §14 maps a chartsheet's
            // xdr:pos/xdr:ext onto the page with.
            if (sheet.Chartsheet is { } chartsheet)
            {
                probed.Add(new ProbePage(
                    ++number,
                    sheet.Sheet.Index,
                    sheet.Sheet.Name,
                    ChartsheetGrid,
                    chartsheet.Placement.Slice,
                    chartsheet.Placement.ScaleFactor,
                    chartsheet.Placement.OriginXPt,
                    chartsheet.Placement.OriginYPt));
                continue;
            }

            foreach (AreaPages area in sheet.Areas)
            {
                foreach (PagePlacement placement in area.Pages)
                {
                    PageSlice slice = placement.Slice;

                    // §6.1's band costs the page nothing where the page does not repeat it — the
                    // same two flags §12's layers are placed against (LayoutEngine's pass 2).
                    double titleWidthPt = slice.TitleCols ? area.Columns.TitleExtent : 0.0;
                    double titleHeightPt = slice.TitleRows ? area.Rows.TitleExtent : 0.0;

                    probed.Add(new ProbePage(
                        ++number,
                        sheet.Sheet.Index,
                        sheet.Sheet.Name,
                        area.Grid,
                        slice,
                        placement.ScaleFactor,
                        placement.OriginXPt + (titleWidthPt * placement.ScaleFactor),
                        placement.OriginYPt + (titleHeightPt * placement.ScaleFactor)));
                }
            }

            // §16.1's pages take their numbers behind the sheet's others and show no cell either.
            if (sheet is { Notes: { } notes, Setup: { } setup })
            {
                PagePlacement placement = NoteList.Placement(setup);
                probed.AddRange(notes.Pages.Select(_ => new ProbePage(
                    ++number,
                    sheet.Sheet.Index,
                    sheet.Sheet.Name,
                    ChartsheetGrid,
                    placement.Slice,
                    placement.ScaleFactor,
                    placement.OriginXPt,
                    placement.OriginYPt)));
            }
        }

        return probed;
    }
}
