using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Layout;

/// <summary>
/// FS-03 §14's fourth bullet and §12's layer 7: every anchored frame of a sheet mapped through
/// pagination (§6) to the pages that hold it, clipped to each page's own part of it.
/// </summary>
/// <remarks>
/// <para>
/// <b>What §14's fourth bullet asks for, as arithmetic.</b> §14's three bullets give a frame a
/// rectangle in sheet points; this maps that rectangle onto a page — <c>(sheetRect − sliceOrigin) ×
/// ScaleFactor + bodyOrigin</c> — and paints the frame on every page whose own slice that rectangle
/// overlaps, wrapping the painter's ops in
/// <c>save</c>/<c>clipRect(that page's block ∩ §5.4's printable body)</c>/…/<c>restore</c>. A
/// frame straddling a page break is painted on <em>every</em> page it touches and each page is
/// clipped to its own block, so the halves meet at the break rather than each page carrying the
/// whole frame. The projection is <see cref="FrameTransform"/>, and it is the same arithmetic
/// <c>PageContent.Place</c> applies to a cell's ops — §5.3's "at emission every coordinate, font
/// size and glyph advance is multiplied by <c>s/100</c>", applied to layer 7 exactly as to every
/// other layer.
/// </para>
/// <para>
/// <b>The heights are the paginated grid's — FS-03 ~~OPEN-51~~, settled here.</b> §14 is read
/// twice: §4.2(e)'s anchor → <em>cell</em> mapping keeps §3.1's base heights (it runs before §4 has
/// chosen a range, so there is no grid for §3.2 to have measured), and this anchor → <em>page</em>
/// mapping takes the grown ones, which is what §14's own "including auto-grown rows" describes. One
/// set of metrics serves every print area because a grown height is a fact about the sheet
/// (<see cref="RowAutoHeight"/> memoises it per row across areas), and it is exactly consistent with
/// the offsets <see cref="PageAxis"/> sums off each area's grid — both are prefix sums over
/// <see cref="SheetGridBuilder.ColumnMetric"/>'s widths and the same resolved heights.
/// </para>
/// <para>
/// <b>The page's body slice, and the repeated title band beside it.</b> §6.1's band is a second
/// copy of rows or columns from elsewhere on the sheet, and every body layer paints into it. That
/// layer 7 does is measured rather than assumed: FS-19 §10.1's
/// title-band row (OPEN-17, resolved 2026-12-03) reports a frame spanning rows 1–6 of a sheet with
/// <c>titlesRows</c> <c>$1:$3</c> printing on all seven pages of the export, full size each time and
/// clipped to the three title rows on pages 2 through 7. So a page shows up to four regions of the
/// sheet — the body slice, the two bands and their corner — each with its own origin in the same
/// scale, and a frame is drawn once in each region it reaches (<see cref="Region"/>).
/// </para>
/// <para>
/// <b>One pass per page over every frame kind, in drawing-part document order.</b> §12's layer 7
/// and FS-08 §5's item 7 both say so, and <see cref="Plan"/>'s switch is the one place a kind is
/// dispatched on. Three arms are live: the chart arm (RE-1235), the shape, connector and group arm
/// (<b>RE-1245</b>, FS-19 §2–§6), and the picture arm (<b>RE-1248</b>, FS-03 §14.1,
/// <see cref="PictureFramePainter"/>, whose SVG pictures FS-01 §2.1.1 draws as vector through
/// <see cref="SvgPictureArm"/> since <b>RE-1254</b>), which slotted into that same switch and kept the walk's
/// order — because the order is the walk's and not the switch's, an arm can be added without moving
/// any other frame on the page. The kinds nothing draws are carried by
/// <c>Rendlio.Ooxml.DrawingFrames</c>' honest flagging (RE-1157), which this layer does not
/// duplicate: a frame no painter claims produces no op and no report entry here, and a kind this
/// layer <em>does</em> draw is one that pass no longer reports (FS-19 §11).
/// </para>
/// <para>
/// <b>A hidden frame is skipped</b> — <c>xdr:cNvPr/@hidden</c>, FS-03 <b>OPEN-50</b>'s "a hidden
/// frame covers no cell", which is the same reading §4.2(e) takes and the only one under which the
/// printed page matches what a user sees. For a kind this layer draws it is also an occurrence:
/// FS-19 §10.2 records a hidden shape `skipped` and FS-03 §14.1 a hidden picture, which is what
/// keeps a hidden frame and an absent one different answers in the report.
/// </para>
/// <para>
/// <b>Nothing is emitted for a frame that paints nothing.</b> A painter that returns no plan, a
/// plan that returns no ops for a page, a frame whose anchor states no rectangle, a rectangle with
/// no area, an empty intersection — each produces <em>no ops at all</em> rather than an empty
/// <c>save</c>/<c>restore</c> pair, so a page's op array is the same whether a frame was considered
/// and declined or was never there. That is what keeps a LAY golden byte-identical over a frame
/// this layer considers and draws nothing for — a chart on a run that composed no painter, a
/// picture whose bytes the run's media table does not hold (every LAY golden's run holds none), a
/// shape whose fill and line both resolve to nothing at all.
/// </para>
/// <para>
/// <b>A diagnose asks this layer for the same decisions without a page</b> (<see cref="Classify"/>,
/// RE-1434). FS-19 §11 moves a kind out of the pre-render emitter once this layer draws it, and
/// FS-09 §5's diagnose runs no LAYOUT stage — so without <see cref="Classify"/> a kind this layer
/// took over would be reported by a conversion and by nothing in a diagnose. That is also why the
/// type is public, for one member and for RE-1395's reason: FS-09 §5's pipeline lives in
/// <c>Rendlio.Engine</c>, and no <c>src/</c> assembly opens its internals to another. Everything a
/// page needs — <see cref="Plan"/>, the page walk, the plan a painter returns — stays internal.
/// </para>
/// <para>
/// Pure over (sheet, pages, painter): no clock, no culture, no randomness (FS-00 §3 R3/R4). Frames
/// are walked in <c>Sheet.Drawings</c> order, which is the drawing part's document order.
/// </para>
/// </remarks>
public sealed class DrawingLayer
{
    private readonly IReadOnlyList<PlannedFrame> _frames;
    private readonly SheetAxisMetrics _metrics;

    private DrawingLayer(IReadOnlyList<PlannedFrame> frames, SheetAxisMetrics metrics)
    {
        _frames = frames;
        _metrics = metrics;
    }

    /// <summary>The plans this layer holds, one per frame a painter undertook to draw, in document order.</summary>
    /// <remarks>
    /// Read by a test that asks what the layer planned rather than what a page shows — which plans
    /// share one SVG translation, for one (FS-01 §2.1.1's "once per part and frame size").
    /// </remarks>
    internal IReadOnlyList<IChartFramePlan> Plans => [.. _frames.Select(static frame => frame.Plan)];

    /// <summary>
    /// Plans every drawable frame of one paginated sheet — once per frame, whatever pages hold it.
    /// </summary>
    /// <param name="sheet">The sheet as §4–§6 left it; its areas' grids carry §3.2's grown heights.</param>
    /// <param name="normalFace">The Normal style's resolved font, for §2.1's MDW.</param>
    /// <param name="normalSizePt">The size the Normal font record states, in points.</param>
    /// <param name="chartPainter">
    /// The run's chart painter (<see cref="LayoutInputs.ChartPainter"/>), or <see langword="null"/>
    /// when none was composed. A conversion composes one (FS-05, RE-1244); a host that composes
    /// none paints no chart, and FS-05 §12's detection sentence is what its report then carries.
    /// </param>
    /// <param name="images">
    /// The document's image table — the workbook's admitted media, and FS-08 §3's <c>images[]</c>
    /// the picture arm's ops name. One per document, so an image two sheets draw is one entry.
    /// </param>
    /// <param name="text">
    /// FS-19 §7's layout for the frames' text bodies, over the conversion's own shaper — built once
    /// per conversion by <see cref="LayoutEngine"/>, beside layer 6.
    /// </param>
    /// <param name="theme">
    /// The workbook's resolved theme (<see cref="LayoutInputs.Theme"/>), or <see langword="null"/>:
    /// FS-01 §2.1.1's <c>MsftOfcThm_*</c> rule resolves an SVG picture's theme hooks against it.
    /// </param>
    /// <param name="governor">
    /// The run's governor (<see cref="LayoutInputs.Governor"/>), or <see langword="null"/> for a host
    /// that composed none: an SVG picture's part is read through <c>GuardedXml</c> under it (FS-12 §4).
    /// </param>
    /// <param name="report">The run accumulator: FS-19 §11's occurrences and §10.1's codes.</param>
    /// <param name="slicers">
    /// The workbook's slicers and timelines (§14.2), or <see langword="null"/> for a caller without a workbook, which
    /// draws none.
    /// </param>
    /// <param name="cells">
    /// What the cells say to the form controls (FS-03 §14.4), one for the whole conversion, or <see langword="null"/>
    /// where nobody has them: every control then keeps the state the file states.
    /// </param>
    /// <returns>
    /// The layer, or <see langword="null"/> when the sheet paints no frame at all — no drawing, or
    /// no painter for any kind it carries. A null layer is a sheet whose pages carry no layer 7 and
    /// costs nothing per page.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="sheet"/>, <paramref name="normalFace"/>, <paramref name="images"/>,
    /// <paramref name="text"/> or <paramref name="report"/> is <see langword="null"/>.
    /// </exception>
    /// <remarks>
    /// <para>
    /// <b>Once per (sheet, frame), before any page is assembled.</b> The occurrences a painter's
    /// decision owes are written here, which is what makes them independent of pagination: a chart
    /// in a file is a chart in the report whether or not a page happened to hold its anchor (FS-00
    /// §3 R2). It is the same split <see cref="SparklineLayer.Plan"/> makes for FS-04 §9.6 and for
    /// the same reason; where it differs is that this runs <em>after</em>
    /// <see cref="SheetPaginator.Paginate"/> rather than before it, because the rectangle handed to
    /// a painter is at the heights the paginated grid carries and those do not exist until the
    /// sheet has been paginated (~~OPEN-51~~ again). Both positions are inside pass 1 and neither
    /// depends on which pages exist.
    /// </para>
    /// <para>
    /// <b>The painter guard is what keeps a workbook of frames nothing draws free.</b> Resolving
    /// anchors needs <see cref="SheetAxisMetrics"/>, which walks the sheet's columns and rows; a run
    /// whose only frames are slicers would build it for a frame nothing can draw.
    /// <see cref="Drawn"/> is the list of composed painters; RE-1248 grew it by the picture arm,
    /// which claims every picture, its byteless ones included, because every picture's occurrence is
    /// now this layer's to write (FS-19 §11).
    /// </para>
    /// </remarks>
    internal static DrawingLayer? Plan(
        SheetPages sheet,
        ResolvedFont normalFace,
        double normalSizePt,
        IChartFramePainter? chartPainter,
        ImageTable images,
        ShapeTextLayout text,
        ResolvedTheme? theme,
        ResourceGovernor? governor,
        ReportBuilder report,
        SlicerFrames? slicers = null,
        FormControlCells? cells = null)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(normalFace);
        ArgumentNullException.ThrowIfNull(images);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(report);

        // A chartsheet's page is FS-03 §4.3's, which plans its one chart frame itself; nothing of a
        // chartsheet's drawing is laid out against grid metrics it does not have.
        if (sheet.Sheet.Drawings.Count == 0 || sheet.Sheet.Kind == SheetKind.Chartsheet)
        {
            return null;
        }

        SheetAxisMetrics? metrics = null;
        List<PlannedFrame>? planned = null;
        int cut = 0;
        int outlined = 0;

        // FS-01 §2.1.1's translations for this sheet: each SVG part once per frame size, however
        // many pictures of that size embed it (SvgPictureTranslations' remarks).
        var pictures = new PictureSources(
            images,
            new SvgPictureTranslations(theme, governor, SvgLimits.Defaults),
            governor,
            (sheet.Setup?.ScalePercent ?? 100) / 100.0,
            sheet.Pages.FirstOrDefault()?.ForDrawings is { } page
                ? (-page.OriginXPt / page.ScaleFactor, -page.OriginYPt / page.ScaleFactor)
                : default);
        GroupedCharts? charts = chartPainter is null ? null : new GroupedCharts(sheet.Sheet, chartPainter);
        FormControlSheet? controls = cells is null ? null : new FormControlSheet(sheet.Sheet, cells);

        foreach (DrawingFrame frame in sheet.Sheet.Drawings)
        {
            if (!Drawn(frame, chartPainter, slicers))
            {
                continue;
            }

            // OPEN-50: a hidden frame is not shown in Excel, covers no cell and paints nothing.
            // FS-19 §10.2 additionally records it, which is why the skip is not a bare `continue`
            // for the kinds this layer draws.
            if (frame.Hidden)
            {
                Skip(sheet.Sheet, frame, report, ShapeFrameSkip.Hidden);
                continue;
            }

            // Every other kind's painter looks at this itself and records it. A chart's does not: what no
            // painter took is recorded when the pages are laid out (ChartDetectionLedger.Report).
            if (frame is { Kind: DrawingFrameKind.GraphicFrame, Graphic: GraphicFrameContent.Chart, PrintsWithSheet: false })
            {
                continue;
            }

            metrics ??= Metrics(sheet, normalFace, normalSizePt);

            // §14's three bullets. A null rect is an anchor that does not state the elements its own
            // kind is defined by, and §14 defines no rectangle for one; a point, and a frame over
            // hidden rows or columns alone, reaches no page (FS-19 §10.1).
            if (AnchorGeometry.Rect(frame.Anchor, metrics) is not IrRect stated)
            {
                Skip(sheet.Sheet, frame, report, ShapeFrameSkip.NoRectangle);
                continue;
            }

            if (!Covers(frame, stated is { W: > 0.0 }, stated is { H: > 0.0 }))
            {
                Skip(sheet.Sheet, frame, report, ShapeFrameSkip.NoArea);
                continue;
            }

            ReportLocation where = DrawingFrames.Locate(sheet.Sheet, frame);

            // ONE switch over the frame's kind, and the only place layer 7 dispatches on one. The
            // walk's order is the drawing part's document order and this switch does not touch it,
            // which is how RE-1248's picture arm slotted in here and reordered nothing.
            IChartFramePlan? plan = frame switch
            {
                { Kind: DrawingFrameKind.GraphicFrame, Graphic: GraphicFrameContent.Chart } =>
                    chartPainter?.Plan(new ChartFramePlanRequest(sheet.Sheet, frame, stated, where)),

                // FS-19 §2–§7 and §11: the autoshape, the text box, the connector, the group and the
                // diagram with a finished drawing, all through one painter because §8 says a connector's
                // geometry, fill, line and transform are §2–§5's unchanged, §9 says a group's members
                // are shapes, §9.4 says a diagram's are, and §7's body is the same body whatever holds it.
                _ when ShapeFramePainter.Draws(frame) =>
                    ShapeFramePainter.Plan(frame, stated, where, report, text, pictures, charts, controls),

                // FS-03 §14.1 and FS-01 §2.1: an xdr:pic is one image op over this rectangle, or over
                // the part of it an outset crop leaves; one that does not print, has no usable bytes
                // or is cropped to nothing is graded and draws nothing. An SVG picture is FS-01
                // §2.1.1's: its paths, or its PNG fallback blip (RE-1254). The arm's own remarks
                // carry the grades.
                { Kind: DrawingFrameKind.Picture } =>
                    PictureFramePainter.Plan(frame, stated, where, pictures, report),

                // §14.3: an embedded object, a control or a picture of the legacy drawing.
                { Kind: DrawingFrameKind.EmbeddedObject } =>
                    EmbeddedObjectPainter.Plan(frame, stated, where, pictures, report),

                // §14.2: a slicer or a timeline, from the parts beside the drawing that its frame names.
                { Kind: DrawingFrameKind.GraphicFrame, Graphic: GraphicFrameContent.Slicer or GraphicFrameContent.Timeline } =>
                    slicers?.Plan(frame, stated, Scale(sheet), where, report),
                // §14.4: a check box, a list or another form control.
                { Kind: DrawingFrameKind.FormControl } =>
                    FormControlPainter.Plan(frame, stated, where, controls, text, report),

                // Every other kind: no painter at this milestone. A null plan means "nothing
                // painted; the §12 detection sentence stands" — RE-1157's report pass is what says
                // so to the reader, and adding an entry here would double its count.
                _ => null,
            };

            // §10.1's three page-assembly codes are the frame's whatever a painter made of it: they
            // are facts about where the sheet puts the rectangle, so a frame whose painter declined
            // still earns none of them and a frame that drew earns them from the rectangle alone.
            if (plan is null)
            {
                continue;
            }

            IrRect rect = plan is SvgPicturePlan { Box: { Orientation: null } turned } ? turned.Bounds : stated;
            if (plan is ShapeFramePlan shapes)
            {
                outlined += shapes.OutlinedRuns;

                // FS-19 §10.1: a shape is on every page its ink reaches, not only on those its rectangle
                // does.
                if (shapes.Ink is not IrRect ink)
                {
                    continue;
                }

                rect = ink;
            }

            if (Pagination(sheet, metrics, rect, where, report))
            {
                cut++;
            }

            (planned ??= []).Add(new PlannedFrame(rect, plan));
        }

        if (cut > 0)
        {
            // §10.1: once per sheet, carrying the count of frames in that position — the cadence
            // FS-03 §8.9's W3013 paragraph fixes, decided from the sheet's frames and never from
            // how many pages then drew them.
            report.Warn(
                ShapeWarnings.FrameCutByPageBreak,
                ShapeWarnings.Severity(ShapeWarnings.FrameCutByPageBreak),
                [cut],
                ReportLocation.ForSheet(sheet.Sheet.Name));
        }

        if (outlined > 0)
        {
            // FS-19 §7.5's W4208: once per sheet, with the count of the shape text runs the sheet's
            // frames emitted as outlines — FS-03 §8.6's W3017 cadence, and decided the way it is,
            // from the frames rather than from the pages. Each frame is planned once here whatever
            // pages then draw it, so a turned text box straddling a break counts its runs once. A
            // sheet that outlined none raises nothing: the row is about runs that were.
            report.Warn(
                ShapeWarnings.ShapeRunsOutlined,
                ShapeWarnings.Severity(ShapeWarnings.ShapeRunsOutlined),
                [outlined],
                ReportLocation.ForSheet(sheet.Sheet.Name));
        }

        // Both are non-null together — a planned frame is one whose rect came off the metrics — and
        // the pair is tested rather than asserted, because a null-forgiving operator here would be
        // this file promising what the loop above happens to arrange.
        return planned is not null && metrics is not null ? new DrawingLayer(planned, metrics) : null;
    }

    /// <summary>
    /// FS-09 §5's diagnose reading of <see cref="Plan"/>: report every frame of one sheet that this
    /// layer draws, at the grade FS-19 §2–§6 give a shape and FS-03 §14.1 gives a picture, and keep
    /// none of them.
    /// </summary>
    /// <param name="sheet">The sheet whose <see cref="Sheet.Drawings"/> are walked.</param>
    /// <param name="pictures">
    /// The workbook's pictures, one object for every sheet: whether a picture's bytes are usable is the
    /// one fact the picture arm needs that the frame does not carry, and a diagnose runs FS-01 §2.1's
    /// images module exactly as a conversion does.
    /// </param>
    /// <param name="report">
    /// The run accumulator: FS-19 §11's occurrences, and the W42xx rows §2–§6 raise on the way; and
    /// FS-03 §14.1's <c>F-IMG-picture</c> occurrences with their W3023 rows, and FS-01 §2.1.1's
    /// <c>F-IMG-svg</c> ones with their W4104 and W4105 rows.
    /// </param>
    /// <param name="workbook">
    /// The workbook, whose names say which cells the entries of a list are (FS-03 §14.4), or <see langword="null"/>.
    /// </param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="sheet"/>, <paramref name="pictures"/> or <paramref name="report"/> is <see langword="null"/>.
    /// </exception>
    /// <remarks>
    /// <para>
    /// <b>The one member of this layer a project outside <c>Rendlio.Layout</c> can reach</b>, and it
    /// hands back nothing by decision: a <see cref="DrawingLayer"/> is the input to a page walk, and a
    /// pipeline that paginates nothing has no page to walk. What a diagnose wants is what the
    /// decisions put in the report — which FS-19 §11 makes the whole of what a frame owes a reader.
    /// </para>
    /// <para>
    /// <b><see cref="Plan"/>'s per-frame arm, asked without a grid.</b> The same three frames are not
    /// graded and are recorded instead, for the same three reasons: a hidden one (§10.2), an anchor
    /// that states no rectangle (W4211) and a rectangle with no area. The first two are facts about
    /// the markup and come out exactly as a conversion's. The third is decided from the markup alone
    /// (<see cref="AnchorGeometry.FlatSides"/>), so a two-cell anchor whose span only the grid
    /// collapses is graded here where a conversion skips it — FS-09 §5's narrowing. Every other frame
    /// is graded by <see cref="ShapeFramePainter.Grade"/> or <see cref="PictureFramePainter.Grade"/>,
    /// each of which writes what its own <c>Plan</c> writes. §10.1's three codes are not raised: they
    /// are facts about a pagination, and there is none.
    /// </para>
    /// <para>
    /// <b>The kinds it grades are the painters', and only those.</b> A chart frame is FS-05 §12's
    /// detection sentence in a diagnose (FS-05 OPEN-32's fallback, raised by the pipeline itself), and
    /// every other kind is still the pre-render emitter's. A rendering child that takes a kind out of
    /// that emitter makes the same decision reachable here in the same change — inside the shape
    /// painter's walk, which <see cref="ShapeFramePainter.Grade"/> already takes, or as an arm of this
    /// loop for a kind another painter draws — or the kind falls silent in every diagnose from that
    /// change on (FS-19 §11). The picture arm is the first of the second kind: RE-1248 took
    /// <c>xdr:pic</c> out of the emitter and <see cref="PictureFramePainter.Grade"/> is its arm here.
    /// A slicer needs more than its sheet, so <see cref="SlicerInspection"/> says what a diagnose has to say of it.
    /// </para>
    /// <para>
    /// Called per sheet, for every sheet: the diagnose takes no <c>--sheets</c>, which is the
    /// difference FS-09 OPEN-6 records and the one <c>SparklineLayer.Classify</c> already has.
    /// </para>
    /// </remarks>
    public static void Classify(Sheet sheet, PictureInspection pictures, ReportBuilder report, WorkbookModel? workbook = null)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(pictures);
        ArgumentNullException.ThrowIfNull(report);

        // A chartsheet's frames are FS-03 §4.3's to grade, and Chartsheets.Classify is that reading
        // for a diagnose; grading them here too would name one frame under two ids.
        if (sheet.Kind == SheetKind.Chartsheet)
        {
            return;
        }

        FormControlSheet? controls = workbook is null || !sheet.Drawings.Any(static frame => frame.Kind is DrawingFrameKind.FormControl or DrawingFrameKind.GroupShape)
            ? null
            : new FormControlSheet(sheet, new FormControlCells(workbook));
        foreach (DrawingFrame frame in sheet.Drawings)
        {
            if (!Drawn(frame, chartPainter: null, slicers: null))
            {
                continue;
            }

            if (frame.Hidden)
            {
                Skip(sheet, frame, report, ShapeFrameSkip.Hidden);
                continue;
            }

            if (!AnchorGeometry.StatesRectangle(frame.Anchor))
            {
                Skip(sheet, frame, report, ShapeFrameSkip.NoRectangle);
                continue;
            }

            (bool flatWidth, bool flatHeight) = AnchorGeometry.FlatSides(frame.Anchor);
            if (!Covers(frame, !flatWidth, !flatHeight))
            {
                Skip(sheet, frame, report, ShapeFrameSkip.NoArea);
                continue;
            }

            ReportLocation where = DrawingFrames.Locate(sheet, frame);
            if (PictureFramePainter.Draws(frame.Kind))
            {
                PictureFramePainter.Grade(frame, where, pictures.Sources, report);
            }
            else if (EmbeddedObjectPainter.Draws(frame.Kind))
            {
                EmbeddedObjectPainter.Grade(frame, where, pictures.Sources, report);
            }
            else if (FormControlPainter.Draws(frame.Kind))
            {
                FormControlPainter.Grade(frame, where, controls, report);
            }
            else
            {
                ShapeFramePainter.Grade(frame, where, pictures.Sources, report, controls);
            }
        }
    }

    /// <summary>Whether a frame whose rectangle may have no width or no height is one to draw.</summary>
    /// <remarks>
    /// FS-19 §10.1, measured: a shape, a connector or a group with one side of nought by its own anchor has
    /// an outline, and Excel prints it. A point has none, nothing prints over hidden rows or columns alone,
    /// and a picture, a chart or a diagram needs both sides.
    /// </remarks>
    private static bool Covers(DrawingFrame frame, bool hasWidth, bool hasHeight)
    {
        if (hasWidth && hasHeight)
        {
            return true;
        }

        (bool flatWidth, bool flatHeight) = AnchorGeometry.FlatSides(frame.Anchor);
        return ShapeFramePainter.IsShape(frame.Kind)
            && hasWidth != hasHeight
            && (hasWidth ? flatHeight : flatWidth);
    }

    /// <summary>Whether any painter this run composed draws frames of this frame's kind.</summary>
    /// <remarks>
    /// The guard is per <em>kind</em> and not per frame, so it can be asked before the sheet's
    /// metrics are built. A chart frame needs a composed painter, a slicer the workbook's; the four FS-19
    /// kinds and the picture do not, because both of those painters are this module's own and always there.
    /// </remarks>
    private static bool Drawn(DrawingFrame frame, IChartFramePainter? chartPainter, SlicerFrames? slicers) => frame switch
    {
        { Kind: DrawingFrameKind.GraphicFrame, Graphic: GraphicFrameContent.Chart } => chartPainter is not null,
        _ when SlicerFrames.Draws(frame) => slicers is not null,
        _ => ShapeFramePainter.Draws(frame)
            || PictureFramePainter.Draws(frame.Kind)
            || EmbeddedObjectPainter.Draws(frame.Kind)
            || FormControlPainter.Draws(frame.Kind),
    };

    /// <summary>
    /// FS-19 §10.2's and §11's entry, or FS-03 §14.1's, for a frame this layer draws but this one is
    /// not.
    /// </summary>
    private static void Skip(Sheet sheet, DrawingFrame frame, ReportBuilder report, ShapeFrameSkip reason)
    {
        if (ShapeFramePainter.Draws(frame))
        {
            ShapeFramePainter.Skip(frame, DrawingFrames.Locate(sheet, frame), report, reason);
        }
        else if (PictureFramePainter.Draws(frame.Kind))
        {
            PictureFramePainter.Skip(frame, DrawingFrames.Locate(sheet, frame), report, reason);
        }
        else if (EmbeddedObjectPainter.Draws(frame.Kind))
        {
            EmbeddedObjectPainter.Skip(frame, DrawingFrames.Locate(sheet, frame), report, reason);
        }
        else if (SlicerFrames.Draws(frame))
        {
            SlicerFrames.Skip(frame, DrawingFrames.Locate(sheet, frame), report, reason);
        }
        else if (FormControlPainter.Draws(frame.Kind))
        {
            FormControlPainter.Skip(frame, DrawingFrames.Locate(sheet, frame), report, reason);
        }
    }

    /// <summary>The scale a sheet prints at, by its first page; 1 for a sheet without one.</summary>
    private static double Scale(SheetPages sheet) =>
        sheet.Areas.SelectMany(static area => area.Pages).FirstOrDefault()?.ScaleFactor ?? 1.0;

    /// <summary>
    /// FS-19 §10.1's two per-frame codes, and whether this frame is one a page break cuts.
    /// </summary>
    /// <returns><see langword="true"/> when more than one page's body slice holds part of it.</returns>
    /// <remarks>
    /// <para>
    /// <b>Decided off the sheet's own pagination, not off the pages as they are assembled.</b> Every
    /// slice this sheet will be cut into is already on <see cref="SheetPages.Areas"/> when this runs,
    /// so the three questions §10.1 asks are answered once per frame here rather than accumulated
    /// across a page walk — which is what keeps the cardinality a fact about the frames (FS-00 §3 R2)
    /// and keeps a sheet whose pages are never assembled reporting the same thing as one whose are.
    /// That is also why these two need no cadence gate of the kind <c>ShapeFramePainter.Warn</c>
    /// keeps: the table marks W4213 and W4214 <em>per frame</em> and this method is called once per
    /// frame, so the structure is the cadence. The painter needs one because it walks a subtree.
    /// </para>
    /// <para>
    /// <b>W4214 is raised for a frame the printed range cuts and not for one it contains.</b> An explicit
    /// <c>Print_Area</c> cuts whatever hangs past it, in Excel too. A sheet without one is printed as far as
    /// its frames reach (FS-03 §4.2), so what is cut there is a text that overflows its shape, for which
    /// Excel prints more rows (FS-03 OPEN-49): the far edges alone say so, since nothing is printed left of
    /// column A or above row 1. A frame wholly outside every area is not emitted at all.
    /// </para>
    /// </remarks>
    private static bool Pagination(
        SheetPages sheet,
        SheetAxisMetrics metrics,
        IrRect rect,
        ReportLocation where,
        ReportBuilder report)
    {
        int slices = 0;
        bool band = false;
        bool inside = false;
        bool reached = false;
        bool stated = sheet.Regions.Source == PrintRegionSource.PrintArea;

        foreach (AreaPages area in sheet.Areas)
        {
            IrRect areaRect = Bounds(metrics, area.Columns.First, area.Columns.Last, area.Rows.First, area.Rows.Last);
            inside |= stated
                ? Contains(areaRect, rect)
                : rect.X + rect.W <= areaRect.X + areaRect.W && rect.Y + rect.H <= areaRect.Y + areaRect.H;
            reached |= Intersect(rect, areaRect) is not null;

            foreach (PagePlacement placement in area.Pages)
            {
                if (Intersect(rect, Bounds(metrics, placement.Slice.C1, placement.Slice.C2, placement.Slice.R1, placement.Slice.R2)) is not null)
                {
                    slices++;
                }

                band |= placement.Slice.TitleRows
                    && Intersect(rect, Bounds(metrics, placement.Slice.C1, placement.Slice.C2, area.Rows.FirstTitleIndex, area.Rows.LastTitleIndex)) is not null;

                band |= placement.Slice.TitleCols
                    && Intersect(rect, Bounds(metrics, area.Columns.FirstTitleIndex, area.Columns.LastTitleIndex, placement.Slice.R1, placement.Slice.R2)) is not null;
            }
        }

        if (band)
        {
            report.Warn(
                ShapeWarnings.FrameOverTitleBand,
                ShapeWarnings.Severity(ShapeWarnings.FrameOverTitleBand),
                [where.ObjectId ?? string.Empty],
                where);
        }

        if (reached && !inside)
        {
            report.Warn(
                ShapeWarnings.FramePastPrintArea,
                ShapeWarnings.Severity(ShapeWarnings.FramePastPrintArea),
                [where.ObjectId ?? string.Empty],
                where);
        }

        return slices > 1;
    }

    /// <summary>A span of an area's columns and rows as a sheet-space rectangle.</summary>
    /// <remarks>
    /// The far edges are where the first column and row <em>after</em> the span begin, as
    /// <see cref="Page"/>'s slice rectangle has them. An index of zero is a band an area does not
    /// repeat — <see cref="PaginationAxis.LastTitleIndex"/> is zero where there is none — and the
    /// rectangle then has no extent, which intersects nothing.
    /// </remarks>
    private static IrRect Bounds(SheetAxisMetrics metrics, int c1, int c2, int r1, int r2)
    {
        double x = metrics.ColumnOffsetPt(c1);
        double y = metrics.RowOffsetPt(r1);
        return new IrRect(
            x,
            y,
            c2 >= c1 ? metrics.ColumnOffsetPt(c2 + 1) - x : 0.0,
            r2 >= r1 ? metrics.RowOffsetPt(r2 + 1) - y : 0.0);
    }

    /// <summary>Whether the first rectangle holds the whole of the second.</summary>
    private static bool Contains(IrRect outer, IrRect inner) =>
        inner.X >= outer.X
        && inner.Y >= outer.Y
        && inner.X + inner.W <= outer.X + outer.W
        && inner.Y + inner.H <= outer.Y + outer.H;

    /// <summary>§12's layer 7 for one page, in drawing-part document order.</summary>
    /// <param name="placement">The page, as §6.5 placed it.</param>
    /// <param name="area">
    /// The print area this page belongs to, for §6.1's repeated title band indices — which rows and
    /// columns the band is a copy of, not just how wide it is.
    /// </param>
    /// <param name="titleWidthPt">
    /// §6.1's repeated title columns' extent in sheet points where this page repeats them, zero
    /// where it does not — the same number <see cref="BorderLayer"/> is handed.
    /// </param>
    /// <param name="titleHeightPt">Its row twin.</param>
    /// <param name="setup">The sheet's resolved page setup, for §5.4's printable body rect.</param>
    /// <returns>The ops, in paint order; empty when this page draws no part of any frame.</returns>
    /// <exception cref="ArgumentNullException">Any argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Either title extent is not a finite, non-negative number of points.
    /// </exception>
    /// <remarks>
    /// <b>Region-major, with the body first.</b> A page with no repeated title band has exactly one
    /// region and this walk is then the frame walk it was before FS-19 §10.1's title-band row was
    /// measured — which is what keeps every LAY golden of a sheet without titles byte-identical.
    /// Where a band is repeated, each region keeps the frames in document order inside it (§9.2) and
    /// the regions cover disjoint parts of the page, so the order between them decides no z-order.
    /// </remarks>
    internal IReadOnlyList<IrOp> Page(
        PagePlacement placement,
        AreaPages area,
        double titleWidthPt,
        double titleHeightPt,
        ResolvedPageSetup setup)
    {
        ArgumentNullException.ThrowIfNull(placement);
        ArgumentNullException.ThrowIfNull(area);
        ArgumentNullException.ThrowIfNull(setup);

        IrRect body = PageGeometry.BodyRect(setup, placement);

        List<IrOp>? ops = null;
        foreach ((FrameTransform transform, IrRect rect, _) in Regions(_metrics, placement, area, titleWidthPt, titleHeightPt))
        {
            Paint(ref ops, (transform, rect), body);
        }

        return ops ?? [];
    }

    /// <summary>The offsets of a sheet's columns and rows as they are printed: what an anchor is resolved against.</summary>
    /// <param name="sheet">The sheet, paginated.</param>
    /// <param name="normalFace">The Normal style's resolved font.</param>
    /// <param name="normalSizePt">Its size, in points.</param>
    /// <returns>The offsets.</returns>
    internal static SheetAxisMetrics Metrics(SheetPages sheet, ResolvedFont normalFace, double normalSizePt) => SheetAxisMetrics.For(
        sheet.Sheet,
        normalFace,
        normalSizePt,
        GrownHeights(sheet),
        sheet.Setup?.ScalePercent ?? 100,
        sheet.Setup is { } setup
            ? PageGeometry.WidestColumnPt(setup, PrintHeadings.For(setup, sheet.Regions, normalFace, normalSizePt))
            : double.PositiveInfinity);

    /// <summary>The parts of the sheet one page shows: its own cells, and the titles it repeats.</summary>
    /// <param name="metrics">The sheet's offsets.</param>
    /// <param name="placement">The page, as its drawings are placed.</param>
    /// <param name="area">The print area it belongs to.</param>
    /// <param name="titleWidthPt">The width of the repeated columns; 0 where the page repeats none.</param>
    /// <param name="titleHeightPt">The height of the repeated rows, likewise.</param>
    /// <returns>For each part how the sheet is mapped onto the page, where the part is on it, and its cells.</returns>
    internal static List<(FrameTransform Transform, IrRect Rect, CellRange Cells)> Regions(
        SheetAxisMetrics metrics,
        PagePlacement placement,
        AreaPages area,
        double titleWidthPt,
        double titleHeightPt)
    {
        double scale = placement.ScaleFactor;

        // Where the page's BODY slice begins, on the page and on the sheet. §6.5 anchors the whole
        // content block — titles first, then the body — so the body's own origin is the block's plus
        // the band's scaled extent, which is exactly what PageAxis's offsets already carry for a cell.
        double titleW = Extent(titleWidthPt, nameof(titleWidthPt));
        double titleH = Extent(titleHeightPt, nameof(titleHeightPt));
        double bodyOriginXPt = placement.OriginXPt + (scale * titleW);
        double bodyOriginYPt = placement.OriginYPt + (scale * titleH);

        PageSlice slice = placement.Slice;

        // The body slice: the page's own part of the sheet, always drawn.
        List<(FrameTransform Transform, IrRect Rect, CellRange Cells)> regions =
        [
            Region(metrics, slice.C1, slice.C2, slice.R1, slice.R2, bodyOriginXPt, bodyOriginYPt, scale),
        ];

        // §6.1's repeated bands, where this page repeats them. Each is a second window onto rows or
        // columns from elsewhere on the sheet, at the same scale and its own origin, and FS-19
        // §10.1 measures a frame reaching one as drawn there too, clipped to the band.
        if (titleH > 0.0)
        {
            regions.Add(Region(
                metrics, slice.C1, slice.C2, area.Rows.FirstTitleIndex, area.Rows.LastTitleIndex, bodyOriginXPt, placement.OriginYPt, scale));
        }

        if (titleW > 0.0)
        {
            regions.Add(Region(
                metrics, area.Columns.FirstTitleIndex, area.Columns.LastTitleIndex, slice.R1, slice.R2, placement.OriginXPt, bodyOriginYPt, scale));
        }

        if (titleW > 0.0 && titleH > 0.0)
        {
            regions.Add(Region(
                metrics,
                area.Columns.FirstTitleIndex,
                area.Columns.LastTitleIndex,
                area.Rows.FirstTitleIndex,
                area.Rows.LastTitleIndex,
                placement.OriginXPt,
                placement.OriginYPt,
                scale));
        }

        return regions;
    }

    /// <summary>Every frame that reaches one region of the page, in document order.</summary>
    /// <remarks>
    /// <b>The clip is the region's own block, and never the frame's rectangle.</b> FS-19 §10.1's
    /// third measured row asks that question outright — "the clip at the page edge — the content
    /// block or the body rect" — and answers <em>the content block</em>, with a straddling frame
    /// "drawn on both pages, each time at full size and each time clipped to that page's own content
    /// block". FS-03 §14.1 measures the same thing from the picture side: a rotated frame's
    /// "axis-aligned bounding box may exceed <c>frameRect</c> on both axes", and it is drawn whole.
    /// So <c>frameRect</c> decides <em>which</em> pages a frame reaches and this rectangle decides
    /// what is cut; trimming to the frame's own box as well would slice the corners off every
    /// rotated shape (FS-19 §3) — which is visible ink, not a rounding.
    /// </remarks>
    private void Paint(ref List<IrOp>? ops, (FrameTransform Transform, IrRect Rect) region, IrRect body)
    {
        if (Intersect(region.Rect, body) is not { } clip)
        {
            return;
        }

        foreach (PlannedFrame frame in _frames)
        {
            // §10.1: a frame is drawn on every page whose slice it overlaps, a shape by its ink. A zero-area
            // overlap is not an overlap, which is what keeps a frame ending exactly on a break off the page
            // it ends at.
            if (Intersect(region.Transform.Map(frame.SheetRect), region.Rect) is null)
            {
                continue;
            }

            IReadOnlyList<IrOp> painted = frame.Plan.Paint(region.Transform, clip);
            if (painted.Count == 0)
            {
                continue;
            }

            ops ??= [];
            ops.Add(new IrSaveOp());
            ops.Add(new IrClipRectOp(clip));
            ops.AddRange(painted);
            ops.Add(new IrRestoreOp());
        }
    }

    /// <summary>
    /// One window a page opens onto the sheet: the projection into it, and the page rectangle it
    /// occupies.
    /// </summary>
    /// <remarks>
    /// The rectangle's far edges are where the first column and row AFTER the span begin; its extents are read off the same
    /// prefix sums the transform is composed from, so "the frame's rect ∩ the region" is one
    /// comparison in one coordinate system.
    /// </remarks>
    private static (FrameTransform Transform, IrRect Rect, CellRange Cells) Region(
        SheetAxisMetrics metrics,
        int c1,
        int c2,
        int r1,
        int r2,
        double originXPt,
        double originYPt,
        double scale)
    {
        double sheetXPt = metrics.ColumnOffsetPt(c1);
        double sheetYPt = metrics.RowOffsetPt(r1);

        return (
            new FrameTransform(originXPt - (scale * sheetXPt), originYPt - (scale * sheetYPt), scale),
            new IrRect(
                originXPt,
                originYPt,
                scale * (metrics.ColumnOffsetPt(c2 + 1) - sheetXPt),
                scale * (metrics.RowOffsetPt(r2 + 1) - sheetYPt)),
            new CellRange(new CellRef(r1, c1), new CellRef(r2, c2)));
    }

    /// <summary>One repeated-title extent, checked the way <see cref="BorderLayer"/> checks it.</summary>
    /// <remarks>
    /// Today's caller hands both layers the same expression, so this cannot fire — which is the
    /// reason to keep it rather than to drop it as unreachable. A non-finite extent does not throw
    /// on arrival: it flows through <see cref="FrameTransform"/> into every clip rectangle the page
    /// emits, and an IR carrying a page of <c>NaN</c> rectangles is a worse answer than an
    /// exception naming the argument that produced them. The two layers agreeing is also what makes
    /// the doc comment above — "the same number <see cref="BorderLayer"/> is handed" — checkable.
    /// </remarks>
    private static double Extent(double value, string name)
    {
        if (!double.IsFinite(value) || value < 0.0)
        {
            throw new ArgumentOutOfRangeException(
                name, value, "A title extent must be a finite, non-negative number of points.");
        }

        return value;
    }

    /// <summary>
    /// The heights §3.2 grew on this sheet, by 1-based row index — ~~OPEN-51~~'s page-mapping
    /// reading, read off the grids the sheet was paginated over.
    /// </summary>
    /// <remarks>
    /// <b>The areas cannot disagree.</b> <see cref="RowAutoHeight"/> measures a row against its own
    /// cells "wherever in the sheet they sit" and memoises the answer per row, precisely so that a
    /// sheet whose <c>_xlnm.Print_Area</c> names two ranges over one row does not print that
    /// <c>row</c> element at two heights — so a row two grids carry carries one height in both, and
    /// the first one wins here without a choice being made. A row no grid carries was never
    /// measured and keeps §3.1's base, which is the honest answer for a row §3.2 never ran over.
    /// </remarks>
    private static Dictionary<int, double>? GrownHeights(SheetPages sheet)
    {
        Dictionary<int, double>? grown = null;
        foreach (AreaPages area in sheet.Areas)
        {
            foreach (RowMetric row in area.Grid.Rows)
            {
                if (row.AutoGrown)
                {
                    (grown ??= []).TryAdd(row.Index, row.HeightPt);
                }
            }
        }

        return grown;
    }

    /// <summary>
    /// Two page rectangles' overlap, or <see langword="null"/> when they do not overlap by any area.
    /// </summary>
    /// <remarks>
    /// A zero-width or zero-height overlap is not an intersection, which keeps a frame ending exactly on a
    /// page break off the page it ends at. (The printed range is closed there: <see cref="AnchorGeometry.Block"/>.)
    /// </remarks>
    internal static IrRect? Intersect(IrRect first, IrRect second) =>
        Overlap(first.X, first.W, second.X, second.W, out double x, out double width)
        && Overlap(first.Y, first.H, second.Y, second.H, out double y, out double height)
            ? new IrRect(x, y, width, height)
            : null;

    /// <summary>One axis of two rectangles' overlap: where it starts, how far it runs, and whether it runs at all.</summary>
    /// <remarks>
    /// <b>An extent the caller already has is never recomputed.</b> Where one rectangle is wholly
    /// inside the other on this axis — a frame the page does not cut, which is most frames — the
    /// overlap <em>is</em> that rectangle, and its extent is taken from it rather than derived as a
    /// difference of two page coordinates. The difference is not cosmetic: a 112.5 pt frame at page
    /// x 162.9 has far edge 275.4, and neither number is exact in binary, so
    /// <c>275.4 − 162.9</c> is 112.49999999999997 — a width that carries the error of both
    /// coordinates and that a clip rectangle would then hand to a painter and to the IR.
    /// </remarks>
    private static bool Overlap(
        double firstStart,
        double firstExtent,
        double secondStart,
        double secondExtent,
        out double start,
        out double extent)
    {
        double firstEnd = firstStart + firstExtent;
        double secondEnd = secondStart + secondExtent;

        start = Math.Max(firstStart, secondStart);
        double end = Math.Min(firstEnd, secondEnd);

        extent = firstStart >= secondStart && firstEnd <= secondEnd
            ? firstExtent
            : secondStart >= firstStart && secondEnd <= firstEnd
                ? secondExtent
                : end - start;

        return end > start;
    }

    /// <summary>One frame a painter undertook to draw: §14's rectangle, and the plan for it.</summary>
    /// <param name="SheetRect">
    /// What decides which pages hold it, in sheet points at the paginated grid's heights: §14's
    /// <c>frameRect</c>, and for a shape the rectangle its ink reaches.
    /// </param>
    /// <param name="Plan">The painter's plan, asked once for the sheet and painted once per page.</param>
    private sealed record PlannedFrame(IrRect SheetRect, IChartFramePlan Plan);
}
