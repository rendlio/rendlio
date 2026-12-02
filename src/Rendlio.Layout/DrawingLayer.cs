using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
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
/// ScaleFactor + bodyOrigin</c> — intersects it with the page's own slice and with §5.4's printable
/// body, and wraps the painter's ops in <c>save</c>/<c>clipRect(that rect)</c>/…/<c>restore</c>. A
/// frame straddling a page break is painted on <em>every</em> page it touches and each page is
/// clipped to its own part, so the halves meet at the break rather than each page carrying the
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
/// <b>Scoped to the page's body slice, never to the repeated title band.</b> §6.1's band is a
/// second copy of rows or columns from elsewhere on the sheet, and FS-03 <b>OPEN-30</b> records
/// that layer 6 is the one body layer that paints into it while every other is scoped to the slice
/// ("cell fills, row-major over the page slice", §9.3 step 1's edge grids, §7's gridlines). Layer 7
/// is one of those others: a frame is painted where the sheet puts it and not a second time over a
/// band that repeats the rows underneath it.
/// </para>
/// <para>
/// <b>One pass per page over every frame kind, in drawing-part document order.</b> §12's layer 7
/// and FS-08 §5's item 7 both say so, and <see cref="Plan"/>'s switch is the one place a kind is
/// dispatched on. Only the chart arm is live: <b>RE-1245</b> adds the shape, connector and group
/// arms and <b>RE-1248</b> adds the picture arm, each to that same switch and each keeping the
/// walk's order — because the order is the walk's and not the switch's, an arm can be added without
/// moving any other frame on the page. Until then the kinds nothing draws are carried by
/// <c>Rendlio.Ooxml.DrawingFrames</c>' honest flagging (RE-1157), which this layer does not
/// duplicate: a frame no painter claims produces no op and no report entry here.
/// </para>
/// <para>
/// <b>A hidden frame is skipped</b> — <c>xdr:cNvPr/@hidden</c>, FS-03 <b>OPEN-50</b>'s "a hidden
/// frame covers no cell", which is the same reading §4.2(e) takes and the only one under which the
/// printed page matches what a user sees.
/// </para>
/// <para>
/// <b>Nothing is emitted for a frame that paints nothing.</b> A painter that returns no plan, a
/// plan that returns no ops for a page, a frame whose anchor states no rectangle, a rectangle with
/// no area, an empty intersection — each produces <em>no ops at all</em> rather than an empty
/// <c>save</c>/<c>restore</c> pair, so a page's op array is the same whether a frame was considered
/// and declined or was never there. That is what keeps every LAY golden byte-identical while no
/// painter is composed.
/// </para>
/// <para>
/// Pure over (sheet, pages, painter): no clock, no culture, no randomness (FS-00 §3 R3/R4). Frames
/// are walked in <c>Sheet.Drawings</c> order, which is the drawing part's document order.
/// </para>
/// </remarks>
internal sealed class DrawingLayer
{
    private readonly IReadOnlyList<PlannedFrame> _frames;
    private readonly SheetAxisMetrics _metrics;

    private DrawingLayer(IReadOnlyList<PlannedFrame> frames, SheetAxisMetrics metrics)
    {
        _frames = frames;
        _metrics = metrics;
    }

    /// <summary>
    /// Plans every drawable frame of one paginated sheet — once per frame, whatever pages hold it.
    /// </summary>
    /// <param name="sheet">The sheet as §4–§6 left it; its areas' grids carry §3.2's grown heights.</param>
    /// <param name="normalFace">The Normal style's resolved font, for §2.1's MDW.</param>
    /// <param name="normalSizePt">The size the Normal font record states, in points.</param>
    /// <param name="chartPainter">
    /// The run's chart painter (<see cref="LayoutInputs.ChartPainter"/>), or <see langword="null"/>
    /// when none was composed — which is every run at this milestone.
    /// </param>
    /// <returns>
    /// The layer, or <see langword="null"/> when the sheet paints no frame at all — no drawing, or
    /// no painter for any kind it carries. A null layer is a sheet whose pages carry no layer 7 and
    /// costs nothing per page.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="sheet"/> or <paramref name="normalFace"/> is <see langword="null"/>.</exception>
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
    /// <b>The painter guard is what keeps a workbook full of pictures free.</b> Resolving anchors
    /// needs <see cref="SheetAxisMetrics"/>, which walks the sheet's columns and rows; a run that
    /// composed no painter would build it for a frame nothing can draw. The guard below is the list
    /// of composed painters and grows by one condition with each arm RE-1245 and RE-1248 add.
    /// </para>
    /// </remarks>
    internal static DrawingLayer? Plan(
        SheetPages sheet,
        ResolvedFont normalFace,
        double normalSizePt,
        IChartFramePainter? chartPainter)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(normalFace);

        if (sheet.Sheet.Drawings.Count == 0 || chartPainter is null)
        {
            return null;
        }

        SheetAxisMetrics? metrics = null;
        List<PlannedFrame>? planned = null;

        foreach (DrawingFrame frame in sheet.Sheet.Drawings)
        {
            // OPEN-50: a hidden frame is not shown in Excel, covers no cell and paints nothing.
            if (frame.Hidden)
            {
                continue;
            }

            metrics ??= SheetAxisMetrics.For(sheet.Sheet, normalFace, normalSizePt, GrownHeights(sheet));

            // §14's three bullets. A null rect is an anchor that does not state the elements its own
            // kind is defined by, and §14 defines no rectangle for one; a rect with no area on
            // either axis intersects no page (OPEN-49's reading, which §14 states for the section).
            if (AnchorGeometry.Rect(frame.Anchor, metrics) is not { W: > 0.0, H: > 0.0 } rect)
            {
                continue;
            }

            // ONE switch over the frame's kind, and the only place layer 7 dispatches on one. The
            // walk's order is the drawing part's document order and this switch does not touch it,
            // so RE-1245's shape/connector/group arms and RE-1248's picture arm slot in here and
            // reorder nothing.
            IChartFramePlan? plan = frame switch
            {
                { Kind: DrawingFrameKind.GraphicFrame, Graphic: GraphicFrameContent.Chart } =>
                    chartPainter.Plan(new ChartFramePlanRequest(
                        sheet.Sheet,
                        frame,
                        rect,
                        DrawingFrames.Locate(sheet.Sheet, frame))),

                // Every other kind: no painter at this milestone. A null plan means "nothing
                // painted; the §12 detection sentence stands" — RE-1157's report pass is what says
                // so to the reader, and adding an entry here would double its count.
                _ => null,
            };

            if (plan is null)
            {
                continue;
            }

            (planned ??= []).Add(new PlannedFrame(rect, plan));
        }

        // Both are non-null together — a planned frame is one whose rect came off the metrics — and
        // the pair is tested rather than asserted, because a null-forgiving operator here would be
        // this file promising what the loop above happens to arrange.
        return planned is not null && metrics is not null ? new DrawingLayer(planned, metrics) : null;
    }

    /// <summary>§12's layer 7 for one page, in drawing-part document order.</summary>
    /// <param name="placement">The page, as §6.5 placed it.</param>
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
    internal IReadOnlyList<IrOp> Page(
        PagePlacement placement,
        double titleWidthPt,
        double titleHeightPt,
        ResolvedPageSetup setup)
    {
        ArgumentNullException.ThrowIfNull(placement);
        ArgumentNullException.ThrowIfNull(setup);

        double scale = placement.ScaleFactor;

        // Where the page's BODY slice begins, on the page and on the sheet. §6.5 anchors the whole
        // content block — titles first, then the body — so the body's own origin is the block's plus
        // the band's scaled extent, which is exactly what PageAxis's offsets already carry for a cell.
        double bodyOriginXPt = placement.OriginXPt + (scale * Extent(titleWidthPt, nameof(titleWidthPt)));
        double bodyOriginYPt = placement.OriginYPt + (scale * Extent(titleHeightPt, nameof(titleHeightPt)));
        double sliceOriginXPt = _metrics.ColumnOffsetPt(placement.Slice.C1);
        double sliceOriginYPt = _metrics.RowOffsetPt(placement.Slice.R1);

        var transform = new FrameTransform(
            bodyOriginXPt - (scale * sliceOriginXPt),
            bodyOriginYPt - (scale * sliceOriginYPt),
            scale);

        // The page's own part of the sheet, as a page rectangle. Read off the same prefix sums the
        // transform is composed from, so "the frame's rect ∩ the page's slice" is one comparison in
        // one coordinate system; the far edges are the first column and row AFTER the slice, which
        // is the half-open reading §14 states for a frame's own edges (OPEN-49).
        var slice = new IrRect(
            bodyOriginXPt,
            bodyOriginYPt,
            scale * (_metrics.ColumnOffsetPt(placement.Slice.C2 + 1) - sliceOriginXPt),
            scale * (_metrics.RowOffsetPt(placement.Slice.R2 + 1) - sliceOriginYPt));

        IrRect body = PageGeometry.BodyRect(setup);

        List<IrOp>? ops = null;
        foreach (PlannedFrame frame in _frames)
        {
            // §14: "clipped to the page body rect", and to the page's own part of the frame, so a
            // frame straddling a break does not paint its other half into this page's slack.
            if (Intersect(transform.Map(frame.SheetRect), slice) is not { } onSlice
                || Intersect(onSlice, body) is not { } clip)
            {
                continue;
            }

            IReadOnlyList<IrOp> painted = frame.Plan.Paint(transform, clip);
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

        return ops ?? [];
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
    /// A zero-width or zero-height overlap is not an intersection — the same half-open reading
    /// <see cref="AnchorGeometry.Cells"/> takes for §4.2(e) under FS-03 <b>OPEN-49</b>, and the one
    /// that keeps a frame ending exactly on a page break off the page it ends at.
    /// </remarks>
    private static IrRect? Intersect(IrRect first, IrRect second) =>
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
    /// <param name="SheetRect">§14's <c>frameRect</c> in sheet points, at the paginated grid's heights.</param>
    /// <param name="Plan">The painter's plan, asked once for the sheet and painted once per page.</param>
    private sealed record PlannedFrame(IrRect SheetRect, IChartFramePlan Plan);
}
