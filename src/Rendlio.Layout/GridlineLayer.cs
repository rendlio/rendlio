using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// FS-03 §7's printed gridlines — one sheet's layer-2 ops, page by page, and the
/// <c>F-LAY-gridlines</c> record the sheet earns.
/// </summary>
/// <remarks>
/// <para>
/// <b>Only when the file asks.</b> §7 draws gridlines iff <c>printOptions/@gridLines</c> is set,
/// which §5.5 resolved into <see cref="ResolvedPageSetup.PrintGridlines"/>. <c>@gridLinesSet</c> is
/// legacy and ignored — the model does not even carry it — and <c>sheetView/@showGridLines</c> is
/// the <em>screen</em> toggle, which §10 gives zero print semantics. Neither can reach this layer,
/// which is why neither is named below except to say so.
/// </para>
/// <para>
/// <b>The body region is the page slice, and nothing wider.</b> §7: "on every interior and boundary
/// cell edge of the page's body region — the page slice of §4.2's used range (auto) or of the
/// full explicit print area. Never outside that region." §4 decided which of those two rectangles
/// the area is and §6.3 cut it into slices, so the region is <see cref="PageSlice"/> and the two
/// edge grids are §9.3 step 1's: <c>(r2−r1+2) × (c2−c1+1)</c> horizontal edges and
/// <c>(r2−r1+1) × (c2−c1+2)</c> vertical ones. The repeated title band is outside it —
/// FS-03 <b>OPEN-30</b>, which is §12's gap and not this layer's to close.
/// </para>
/// <para>
/// <b>One op per edge: §7 states no coalescing and its sibling does — FS-03 OPEN-34.</b> §9.3 step 3
/// coalesces "collinear consecutive edges with identical style+color into single <c>line</c> ops"
/// and FS-08 §5 repeats the note on layer 5 alone; §7 says "drawn as <c>line</c> ops on every
/// interior and boundary cell edge" and neither document says it anywhere for layer 2. Implemented
/// as written — one op per surviving edge — which is also what makes a golden of this layer a direct
/// reading of the suppression rules rather than of a run-length encoding of them. The consequence is
/// stated so it is not discovered later: an A4 page of default columns and rows is about a thousand
/// ops where a coalesced layer would be twenty-one. The two paint identically — every gridline is
/// the same solid stroke in the same colour at the same width — so nothing about the page turns on
/// it, and the row is filed as a wording decision rather than a measurement.
/// </para>
/// <para>
/// <b>Op order mirrors §9.3's, and no row is filed for it.</b> §7 states which edges are drawn and
/// not in what order; §9.3 states an order for the same two grids, so this layer takes it — every
/// horizontal edge, edge-row by edge-row from the top and left to right within a row, then every
/// vertical edge, boundary by boundary from the left and top to bottom within a boundary. A golden
/// encodes it (FS-00 §3 R4), which is why it is stated here rather than left to the shape of the
/// walk; it earns no Open-decisions row because every gridline is the same opaque solid stroke and
/// none of them overlaps another, so no order paints a different page. That is <b>OPEN-17</b>'s
/// disposition: a choice that names no behaviour to approximate takes no code and no row.
/// </para>
/// <para>
/// <b>Suppression rule (a) is read, not re-derived.</b> §7's first exception is an edge "where a
/// border (any style ≠ none, incl. CF borders) paints that edge", and that is §9.3's own decision —
/// delivered through <see cref="IEdgeWinners"/>, whose remarks say why the alternative (resolving
/// §9.1 a second time over the same two cells) is not one.
/// </para>
/// <para>
/// <b>Suppression rule (b) reaches only the cells this page paints.</b> §7's second exception is
/// "either adjacent cell has an effective fill", with its reason stated beside it: "fills paint over
/// gridlines anyway — layer order §12 — but suppressing avoids hairline bleed at fill boundaries".
/// Bleed comes from ink, and §12 scopes layer 3 to "the page slice", so a cell outside the slice
/// puts no fill on this page and there is nothing for its neighbour edge to bleed at. A merged range is
/// filled by its first cell (§8.9), so that cell answers for every member (measured, FS-03 <b>OPEN-33</b>).
/// </para>
/// <para>
/// <b>A third suppression, and it is §8.9's rather than §7's.</b> §8.9 says of a merged range that
/// "interior edges have no borders <b>and no gridlines</b>" — one sentence covering both layers,
/// which is why §7 does not restate it and why reading §7 alone leaves it out. <see cref="BorderLayer"/>
/// implements the first half; the second is <see cref="GridlinePage.Interior"/>, and it is not
/// the same rule seen twice: an interior edge arrives here <em>unpainted</em> and would be drawn as a
/// gridline exactly like any other empty edge.
/// </para>
/// <para>
/// <b>Zero extent drops out of both halves — FS-03 OPEN-32.</b> §7 closes with "edges adjacent to
/// hidden rows/cols with zero extent don't exist", which reads two ways, and one of them puts a gap
/// in the grid. Implemented as <em>an edge exists iff its own entry has extent</em> — a horizontal
/// edge needs its column's width, a vertical edge its row's height — with the same test applied to a
/// suppressor: a hidden cell paints nothing, so its fill suppresses nothing. The row's discovery task
/// is in FS-03's Open-decisions table.
/// </para>
/// <para>
/// <b>Colour and width are <see cref="LayoutConstants"/>'s, and measured.</b>
/// <see cref="LayoutConstants.GridlineRgba"/> and <see cref="LayoutConstants.GridlineWidthPt"/> are
/// §7's sRGB (0,0,0) at 0.75 pt, solid — one place, named by §7 itself. FS-03 <b>OPEN-5</b>'s
/// discovery task ran on the rig on 2026-11-28 against fixture <c>LAY/grid-color</c>: the colour
/// moved to black and the width's one-device-pixel rule was confirmed. Nothing here may tune either.
/// </para>
/// <para>
/// <b>Clipping is the page skeleton's.</b> §12 wraps layers 2–7 in
/// <c>save</c>/<c>clipRect(printable body)</c>/<c>restore</c> (<see cref="PageAssembly"/>), so these
/// ops are emitted inside that frame and need no clip of their own — the arrangement
/// <see cref="BorderLayer"/> already relies on.
/// </para>
/// <para>
/// <b>What bounds the work (G1 criterion 3).</b> Per page: the sheet's gridlines are decided inside
/// §9.3's own walk, so the traversal is not repeated — what this layer adds is a constant number of
/// FS-01 §6.2 ladder lookups per edge (each cell of the slice is asked about four times, once from
/// each of its edges) and one output op per surviving edge. State is <c>O(1)</c> plus the ops
/// themselves, which exist only for an edge with extent: FS-12 §2 T18's page of 1 048 576 × 16 384
/// zero-extent entries produces none, and allocates nothing for them.
/// </para>
/// </remarks>
internal sealed class GridlineLayer
{
    private readonly Sheet _sheet;
    private readonly SheetFills _fills;
    private readonly MergeIndex _merges;
    private readonly bool _print;
    private bool _drew;

    /// <summary>Builds the layer over one sheet.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="styles">The workbook's style table (FS-01 §6), for rule (b)'s effective fills.</param>
    /// <param name="print">
    /// §5.5's resolved <c>printOptions/@gridLines</c> — <see cref="ResolvedPageSetup.PrintGridlines"/>.
    /// A sheet with no <c>printOptions</c> — every chartsheet, whose schema has none (§4.3) — resolves
    /// <see langword="false"/>, and a chartsheet's page never reaches this layer anyway: it has no grid.
    /// </param>
    /// <param name="merges">
    /// The sheet's merged ranges, for §8.9's "interior edges have no borders <b>and no gridlines</b>" and
    /// for the cell whose fill they show —
    /// <see cref="MergeLayout.Index"/>, so that this layer, the cell walk and §8.9's own records
    /// answer membership from one place.
    /// </param>
    /// <param name="facets">
    /// What the sheet's conditional formatting decided per cell, for rule (b): a fill a rule gives a
    /// cell suppresses its gridlines like the cell's own. <see langword="null"/> for a sheet that
    /// states none.
    /// </param>
    /// <exception cref="ArgumentNullException">A required reference argument is <see langword="null"/>.</exception>
    internal GridlineLayer(
        Sheet sheet,
        StyleTable styles,
        bool print,
        MergeIndex merges,
        ICellFacets? facets = null)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(merges);

        _sheet = sheet;

        // One resolver for the sheet, not one per page: its memo is per column and every page of the
        // sheet asks about the same columns. The shape BorderLayer's SheetBorders already takes.
        _fills = new SheetFills(sheet, styles, facets);
        _merges = merges;
        _print = print;
    }

    /// <summary>
    /// §7 for one page: the collector <see cref="BorderLayer.Page(PagePlacement, PageFrame, IEdgeWinners)"/>
    /// reports that page's edges to, and which afterwards holds the layer-2 ops.
    /// </summary>
    /// <param name="grid">The area's grid, for rule (b)'s zero-extent test on a neighbour.</param>
    /// <param name="slice">The page's slice — §7's body region.</param>
    /// <returns>
    /// The collector. When the sheet does not print gridlines it accepts every edge and collects
    /// nothing, so a caller never branches on the flag.
    /// </returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal GridlinePage Page(SheetGrid grid, PageSlice slice)
    {
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(slice);

        // Recorded here rather than on the first emitted op: a page whose every edge is suppressed
        // still had §7 applied to it, and the suppression is the section's own rule rather than a
        // gap. See Report.
        _drew |= _print;
        return new GridlinePage(_print, grid, slice, _fills, _merges);
    }

    /// <summary>The sheet's <c>F-LAY-gridlines</c> record, written after its last page.</summary>
    /// <param name="report">The report accumulator.</param>
    /// <exception cref="ArgumentNullException"><paramref name="report"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// <para>
    /// One <see cref="FeatureStatus.Rendered"/> occurrence per sheet that laid out at least one page
    /// with gridlines enabled — the granularity <see cref="PageSetupResolver"/> already gives
    /// <c>F-LAY-paper</c> and <c>F-LAY-margins</c>, and the one FS-09 §4's ladder can use: it does
    /// not read <c>rendered</c> at all, so a per-page or per-edge tally would be a large number of
    /// entries carrying one bit.
    /// </para>
    /// <para>
    /// <b>The gate is the page, not the op.</b> A sheet whose every edge is suppressed — one whose
    /// cells are all filled, say — drew no gridline and is still a sheet whose gridlines were
    /// printed as §7 asks: the suppression is the section's own rule and not a deviation from it.
    /// Gating on an op would report that sheet as if it had never asked. A sheet that asked and laid
    /// out no page at all (§4.2's "no printable content", <c>W3021</c>) records nothing, because
    /// there was no page for the request to be honoured on.
    /// </para>
    /// <para>
    /// <b>No warning code, and none invented.</b> §7 defines no W3xxx row for gridlines — its one
    /// code, <c>W3007</c>, belongs to the headings half (<see cref="PrintHeadings"/>) — and adding
    /// one would be an FS change rather than an implementation choice, which is <b>OPEN-17</b>'s
    /// disposition.
    /// </para>
    /// </remarks>
    internal void Report(ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(report);

        if (_drew)
        {
            report.Add(Features.F_LAY_Gridlines, FeatureStatus.Rendered, ReportLocation.ForSheet(_sheet.Name));
        }
    }
}

/// <summary>
/// FS-03 §7 over one page: the sink §9.3's edge walk reports to, and the layer-2 ops it keeps.
/// </summary>
/// <remarks>
/// <para>
/// <b>Both grids are walked once, in §9.3's interleaved order, and the ops come out in §9.3's
/// listed order.</b> The walk visits a row's horizontal edges, then its vertical ones, then the next
/// row, while §9.3 lists every horizontal segment before every vertical one and, within the
/// verticals, one boundary at a time from the left. So the horizontals are appended as they arrive
/// and the verticals are kept per boundary and flushed in boundary order — the same rearrangement
/// <see cref="BorderLayer"/> makes for the same listing, and the reason both layers' ops come out in
/// one order rather than two.
/// </para>
/// <para>
/// <b>Nothing is buffered per edge, and the per-boundary lists are <c>O(columns)</c>.</b> The
/// decision for an edge is taken when it arrives and the edge is then forgotten: §7 has no rule that
/// reads two edges together (§9.3 step 3's coalescing is the rule that would, and §7 states none —
/// <see cref="GridlineLayer"/>'s remarks, FS-03 <b>OPEN-34</b>). What is kept is the output, and the
/// slots it is kept in are one per boundary, which is what <see cref="BorderLayer"/> already spends
/// on a page the size FS-12 §2 T18 asks for.
/// </para>
/// </remarks>
internal sealed class GridlinePage : IEdgeWinners
{
    private readonly bool _print;
    private readonly SheetGrid _grid;
    private readonly PageSlice _slice;
    private readonly SheetFills _fills;
    private readonly MergeIndex _merges;
    private readonly List<IrOp> _horizontal = [];
    private readonly List<(int Row, IrOp Stroke)>?[] _vertical;
    private readonly HashSet<(int Row, int RightColumn)> _runOver = [];

    internal GridlinePage(bool print, SheetGrid grid, PageSlice slice, SheetFills fills, MergeIndex merges)
    {
        _print = print;
        _grid = grid;
        _slice = slice;
        _fills = fills;
        _merges = merges;

        // One slot per vertical boundary of the slice, and none at all for a sheet that prints no
        // gridline: the array is the only state that scales with the page.
        _vertical = print ? new List<(int Row, IrOp Stroke)>?[slice.C2 - slice.C1 + 2] : [];
    }

    /// <summary>The page's §12 layer-2 ops, in paint order; empty when the sheet prints no gridlines.</summary>
    /// <remarks>
    /// Materialised on demand rather than kept: the caller asks once, after the walk, and holding a
    /// third copy of the ops between the two lists and the page would be the page's own memory
    /// twice over.
    /// </remarks>
    internal IReadOnlyList<IrOp> Ops
    {
        get
        {
            List<IrOp> ops = new(_horizontal);
            for (int at = 0; at < _vertical.Length; at++)
            {
                int rightColumn = _slice.C1 + at;
                ops.AddRange((_vertical[at] ?? [])
                    .Where(line => !_runOver.Contains((line.Row, rightColumn)))
                    .Select(static line => line.Stroke));
            }

            return ops;
        }
    }

    /// <inheritdoc/>
    public void Horizontal(int lowerRow, int column, double x1, double x2, double y, bool painted)
    {
        // The edge's own extent is its column's width, which is the length the walk handed over —
        // so no metric is re-read to apply §7's zero-extent clause to the edge itself. Exact rather
        // than LayoutConstants.Eps for BorderLayer's reason: both ends come from one prefix sum.
        if (!_print || painted || x2 <= x1)
        {
            return;
        }

        // §8.9: "interior edges have no borders and no gridlines". An edge is interior to a merged
        // range when the two cells it separates are members of one — see Interior.
        if (Interior(lowerRow - 1, column, lowerRow, column))
        {
            return;
        }

        // The two cells the edge separates. One of them is off the page at the region's top and
        // bottom edges — the row above the first body row, and the row after the last — and a cell
        // off the page paints no fill on it (§12 scopes layer 3 to the slice), so PaintsFill answers
        // false for that one without asking the style table.
        if (PaintsFill(lowerRow - 1, column) || PaintsFill(lowerRow, column))
        {
            return;
        }

        _horizontal.Add(Stroke(x1, y, x2, y));
    }

    /// <inheritdoc/>
    public void Vertical(int row, int rightColumn, double y1, double y2, double x, bool painted)
    {
        if (!_print || painted || y2 <= y1)
        {
            return;
        }

        if (Interior(row, rightColumn - 1, row, rightColumn))
        {
            return;
        }

        if (PaintsFill(row, rightColumn - 1) || PaintsFill(row, rightColumn))
        {
            return;
        }

        (_vertical[rightColumn - _slice.C1] ??= []).Add((row, Stroke(x, y1, x, y2)));
    }

    /// <summary>Leaves out the line between two cells that a text runs over (measured).</summary>
    /// <param name="row">The row.</param>
    /// <param name="rightColumn">The column to the right of the line.</param>
    internal void RunOver(int row, int rightColumn)
    {
        if (_print)
        {
            _runOver.Add((row, rightColumn));
        }
    }

    /// <summary>
    /// The heavier line Excel draws round the printed block of a sheet that prints its gridlines: four
    /// strokes on the block's own edges, over the fills and the borders.
    /// </summary>
    /// <param name="placement">The page's placement.</param>
    /// <returns>Top, bottom, left, right; empty for a sheet that prints no gridlines.</returns>
    internal IReadOnlyList<IrOp> Outline(PagePlacement placement)
    {
        ArgumentNullException.ThrowIfNull(placement);
        return _print && placement is { BlockWidthPt: > 0.0, BlockHeightPt: > 0.0 }
            ? Frame(placement.OriginXPt, placement.OriginYPt, placement.BlockWidthPt, placement.BlockHeightPt)
            : [];
    }

    /// <summary>Four strokes round a rectangle, each half a stroke longer than its edge so that the corners close.</summary>
    private static IrOp[] Frame(double x, double y, double width, double height)
    {
        const double half = LayoutConstants.BlockOutlineWidthPt / 2.0;
        double right = x + width;
        double bottom = y + height;
        return
        [
            Heavy(x - half, y, right + half, y),
            Heavy(x - half, bottom, right + half, bottom),
            Heavy(x, y - half, x, bottom + half),
            Heavy(right, y - half, right, bottom + half),
        ];
    }

    private static IrLineOp Heavy(double x1, double y1, double x2, double y2) =>
        Stroke(x1, y1, x2, y2) with { WidthPt = LayoutConstants.BlockOutlineWidthPt };

    /// <summary>
    /// §7's gridline stroke — measured under <b>OPEN-5</b> on 2026-11-28 and not tunable here: both
    /// halves of it live in <see cref="LayoutConstants"/>, which is where the reading is cited.
    /// </summary>
    private static IrLineOp Stroke(double x1, double y1, double x2, double y2) => new(
        x1,
        y1,
        x2,
        y2,
        LayoutConstants.GridlineRgba.Value,
        LayoutConstants.GridlineWidthPt,
        Dash: null);

    /// <summary>
    /// Whether one cell puts a fill on <em>this page</em> — §7's rule (b) over the ink §12 layer 3
    /// will actually lay down.
    /// </summary>
    /// <remarks>
    /// Three conjuncts, each from a different sentence. Inside the slice, because layer 3 paints
    /// "cell fills, row-major over the page slice" (§12) and nothing outside it. Both extents
    /// non-zero, because a hidden row or column is 0 pt (§2.4, §3.1) and paints nothing (§3.3) —
    /// FS-03 <b>OPEN-32</b>. And an effective fill, which is FS-01 §6.2's
    /// (<see cref="SheetFills"/>).
    /// </remarks>
    private bool PaintsFill(int row, int column)
    {
        if (row < _slice.R1 || row > _slice.R2 || column < _slice.C1 || column > _slice.C2)
        {
            return false;
        }

        return WidthPt(column) > 0.0
            && HeightPt(row) > 0.0
            && _fills.At(_merges.Covering(row, column)?.From ?? new CellRef(row, column));
    }

    /// <summary>
    /// Whether an edge is interior to a merged range — FS-03 §8.9's "interior edges have no borders
    /// and no gridlines", the second half of a sentence <see cref="BorderLayer"/> already implements
    /// the first half of.
    /// </summary>
    /// <param name="firstRow">The row of the cell on one side of the edge.</param>
    /// <param name="firstColumn">Its column.</param>
    /// <param name="secondRow">The row of the cell on the other side.</param>
    /// <param name="secondColumn">Its column.</param>
    /// <returns>Whether both cells belong to one and the same merged range.</returns>
    /// <remarks>
    /// <para>
    /// <b>Both cells, and the same range.</b> An edge of the <em>perimeter</em> separates a member
    /// from a non-member, and §8.9 gives it the anchor's border rather than nothing; an edge between
    /// two members is the interior one the sentence names. Two <em>different</em> ranges meeting at
    /// an edge is a perimeter edge of each, so the equality is what distinguishes them — and FS-01
    /// §4.7 has already rejected overlaps (W1008), so a cell is in at most one range and the
    /// comparison is between two answers rather than two sets.
    /// </para>
    /// <para>
    /// <b>Unscoped by the slice, unlike rule (b).</b> An interior edge is interior on whichever page
    /// draws it: a range crossing a strip boundary has interior edges on both of them, and the cell
    /// on the far side of the boundary is off this page's slice but is still a member. Rule (b) is
    /// scoped to the slice because a fill outside it lays down no ink to bleed.
    /// </para>
    /// </remarks>
    private bool Interior(int firstRow, int firstColumn, int secondRow, int secondColumn) =>
        _merges.Covering(firstRow, firstColumn) is CellRange first
        && _merges.Covering(secondRow, secondColumn) is CellRange second
        && first == second;

    private double WidthPt(int column)
    {
        IReadOnlyList<ColMetric> cols = _grid.Cols;
        int at = column - cols[0].Index;
        if (at < 0 || at >= cols.Count)
        {
            throw new ArgumentOutOfRangeException(
                nameof(column), column, "The area's grid does not cover this page's columns.");
        }

        return cols[at].WidthPt;
    }

    private double HeightPt(int row)
    {
        IReadOnlyList<RowMetric> rows = _grid.Rows;
        int at = row - rows[0].Index;
        if (at < 0 || at >= rows.Count)
        {
            throw new ArgumentOutOfRangeException(
                nameof(row), row, "The area's grid does not cover this page's rows.");
        }

        return rows[at].HeightPt;
    }
}
