using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// FS-03 §9.3's painting algorithm — one sheet's border layer, page by page, and the
/// <c>F-LAY-borders</c> record the sheet earns.
/// </summary>
/// <remarks>
/// <para>
/// <b>Per sheet, used per page.</b> §9.3 builds its edge grids "for the page slice", so the drawing
/// is per page; the report is not. A shared edge on a strip boundary is drawn on both adjacent
/// pages (§9.3 step 5) and is still <em>one</em> deviation when its style is approximated, so the
/// occurrence set is accumulated across the sheet's pages and written once, by
/// <see cref="Report"/>, after the last of them.
/// </para>
/// <para>
/// <b>The gather reaches one cell outside the slice, on every side.</b> §9.3 step 2 gathers "the ≤2
/// adjacent cells' effective borders" and the qualifier is <em>≤2</em> — the sheet's own outer
/// boundary, where an edge has one neighbour instead of two — and not "the cells on this page". It
/// has to be read that way: step 5 draws a strip-boundary edge on both pages, and two pages that
/// gathered only their own cells would compute two different winners for one shared edge. The area
/// boundary is not distinguished from the slice boundary anywhere in §9.3, so the gather is over the
/// sheet throughout: the bottom edge of the last printed row can be won by the unprinted row below
/// it, which is what "each page shows the full boundary of its cells" says.
/// </para>
/// <para>
/// <b>Op order is §9.3's own listing, and it is part of the contract.</b> Step 1 names the
/// horizontal grid before the vertical one and step 4 puts the diagonals "after edges", so a page's
/// layer-5 ops are: every horizontal segment, edge-row by edge-row from the top and left to right
/// within a row; then every vertical segment, boundary by boundary from the left and top to bottom
/// within a boundary; then the diagonals, row-major over the slice's cells, <c>diagonalUp</c> before
/// <c>diagonalDown</c> as §9.3 step 4 and <see cref="BorderRecord"/> both list them. FS-00 §3 R4
/// makes the IR a pure function of (model, options) and a golden encodes this order, so it is stated
/// rather than left to the shape of the loops.
/// </para>
/// <para>
/// <b>A segment of zero length is not emitted, and the test is exact rather than
/// <see cref="LayoutConstants.Eps"/>.</b> A hidden row is 0 pt (§3.1) and "paints nothing" (§3.3),
/// and a hidden column is 0 pt (§2.4), so a vertical edge spanning only hidden rows and a horizontal
/// edge spanning only hidden columns have no length and no ink. The comparison needs no tolerance
/// because a run's two boundaries come from the <em>same</em> prefix sum: their difference is the
/// sum of the entries between them, which is exactly zero when every entry is, and there is no
/// independent quantity for a representation step to fall on the wrong side of. That is the
/// distinction §6.3 spends <c>Eps</c> on — an accumulated width against a budget it was not built
/// from — and it does not arise here.
/// </para>
/// <para>
/// <b>A zero-extent entry still takes part in the conflict.</b> The drop is at emission and not in
/// the gather: §9.1 has no clause excusing a hidden neighbour from the ranking, so the winner over
/// one is computed exactly as over a visible cell. Two consequences are deliberate and neither is a
/// dedup failure — a hidden row between two visible ones contributes two distinct shared edges, its
/// own top and its own bottom, at the same y and each drawn once; and a zero-width column whose
/// winner differs from its neighbours' splits a horizontal run into two segments that happen to
/// abut.
/// </para>
/// <para>
/// <b>The walk publishes its per-edge decision — FS-03 §7's suppression rule (a).</b> §7 does not
/// draw a gridline "where a border (any style ≠ none, incl. CF borders) paints that edge", so §7's
/// layer reads what this one decided rather than resolving §9.1 over the same two cells a second
/// time. The seam is <see cref="IEdgeWinners"/> and its own remarks give the reasons — for the
/// dependency, for pushing each edge instead of publishing a grid of them, and for handing over the
/// coordinates rather than letting a second layer recompute them.
/// </para>
/// <para>
/// <b>Clipping is the page skeleton's.</b> §9.3 step 5 clips border ops to the page body rect and
/// §12 already wraps layers 2–7 in <c>save</c>/<c>clipRect(printable body)</c>/<c>restore</c>
/// (<see cref="PageAssembly"/>), so these ops are emitted inside that frame and need no clip of
/// their own. Nothing here is clamped to the body: a stroke that overhangs is clipped by the
/// emitter, and clamping a coordinate would move ink instead of hiding it.
/// </para>
/// <para>
/// <b>The repeated title band takes no border — FS-03 OPEN-30.</b> §9.3 step 1 builds its grids over
/// "the page slice (r1..r2, c1..c2)", and <see cref="PageSlice"/>'s rows and columns exclude the
/// titles a page repeats, so a border a title cell declares does not repeat with it. §12's layers 2
/// and 3 are scoped the same way; layer 6 is not — <see cref="PageContent"/> walks the repeated band
/// before the body slice, so the band's text does repeat (RE-622). What is left of the row is the
/// band's other layers, which is a gap across §12 rather than a decision §9 gets to take on its own.
/// Implemented verbatim, and filed: FS-03's Open-decisions row says the same and keeps its
/// discovery task for the layers — this one among them — that still leave the band blank.
/// </para>
/// <para>
/// <b>What bounds the work (G1 criterion 3).</b> Per page: one pass over the slice's cells, each
/// costing FS-01 §6.2's ladder (two binary searches and a memoised column lookup,
/// <see cref="SheetBorders"/>) and a constant number of rank lookups; one filter over the sheet's
/// merged ranges; and one output op per coalesced segment. The merge sweep's active list is bounded
/// by the page's own column count, because FS-01 §4.7's accepted set holds no two ranges sharing a
/// cell — so the ranges covering any one row and touching this page are disjoint in columns. The
/// pass is therefore linear in the page's cells, which is the order <see cref="SheetGridBuilder"/>
/// and <see cref="PaginationAxis"/> already spend on the same area.
/// </para>
/// </remarks>
internal sealed class BorderLayer
{
    /// <summary>
    /// The detail beside a <c>F-LAY-borders</c> occurrence at
    /// <see cref="FeatureStatus.Approximated"/> — §9.2's stated deviation for <c>slantDashDot</c>.
    /// </summary>
    /// <remarks>
    /// Static text with no cell contents in it, per FS-09 §5, and one wording for every occurrence:
    /// FS-09 §6 keeps the first non-null detail of an aggregate, "so a stage must vary the location
    /// and not the wording".
    /// </remarks>
    internal const string SlantDashDotDetail =
        "A slantDashDot border is drawn with the dashDot dash pattern at 1.5 pt; the slanted "
        + "hatching is not reproduced.";

    private readonly Sheet _sheet;
    private readonly SheetBorders _borders;
    private readonly CellRange[] _merges;
    private readonly HashSet<CellRef> _slanted = [];
    private bool _drewFaithfully;

    /// <summary>Builds the layer over one sheet.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="styles">The workbook's style table (FS-01 §6).</param>
    /// <param name="facets">
    /// The CF seam §9.1's gather reads a conditional border through;
    /// <see cref="NoCellFacets.Instance"/> for a pass with no evaluation to offer.
    /// </param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal BorderLayer(Sheet sheet, StyleTable styles, ICellFacets facets)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(facets);

        _sheet = sheet;
        _borders = new SheetBorders(sheet, styles, facets);

        // Sorted by top row so a page's own candidates can be swept as its rows ascend. FS-01 §4.7
        // orders each range's corners and drops overlaps, so (row, column) is a total order over the
        // accepted set and the sort is a function of the file (FS-00 §3 R4).
        _merges = [.. sheet.Merges
            .OrderBy(static merge => merge.From.Row1)
            .ThenBy(static merge => merge.From.Col1)];
    }

    /// <summary>FS-03 §9.3 for one page: the layer-5 ops, in §9.3's own order.</summary>
    /// <param name="grid">The area's grid — every column and row of the slice, by prefix sum.</param>
    /// <param name="placement">The page's placement (§6.5), for the block origin and §5.3's scale.</param>
    /// <param name="titleWidthPt">
    /// The sheet-space width of the repeated title columns on this page, or 0 when the page repeats
    /// none — <see cref="PaginationAxis.TitleExtent"/> gated on <see cref="PageSlice.TitleCols"/>.
    /// The body slice starts after them.
    /// </param>
    /// <param name="titleHeightPt">The same for the repeated title rows.</param>
    /// <returns>The ops, in paint order; empty when the page draws no border.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="grid"/> or <paramref name="placement"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A title extent is negative or not finite, or the grid does not cover the page's slice.
    /// </exception>
    internal IReadOnlyList<IrOp> Page(
        SheetGrid grid,
        PagePlacement placement,
        double titleWidthPt,
        double titleHeightPt) =>
        Page(grid, placement, titleWidthPt, titleHeightPt, NoEdgeWinners.Instance);

    /// <summary>
    /// FS-03 §9.3 for one page, reporting each edge's outcome to a sink as the walk decides it.
    /// </summary>
    /// <param name="grid">The area's grid — every column and row of the slice, by prefix sum.</param>
    /// <param name="placement">The page's placement (§6.5), for the block origin and §5.3's scale.</param>
    /// <param name="titleWidthPt">The sheet-space width of the page's repeated title columns, or 0.</param>
    /// <param name="titleHeightPt">The same for the repeated title rows.</param>
    /// <param name="edges">
    /// §7's seam — <see cref="NoEdgeWinners.Instance"/> for a caller that wants the ops alone. It is
    /// told about <em>every</em> edge of both grids, painted or not, because that is the set §7 draws
    /// a gridline on the complement of.
    /// </param>
    /// <returns>The ops, in paint order; empty when the page draws no border.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A title extent is negative or not finite, or the grid does not cover the page's slice.
    /// </exception>
    internal IReadOnlyList<IrOp> Page(
        SheetGrid grid,
        PagePlacement placement,
        double titleWidthPt,
        double titleHeightPt,
        IEdgeWinners edges)
    {
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(placement);
        ArgumentNullException.ThrowIfNull(edges);

        return new PagePass(this, grid, placement, titleWidthPt, titleHeightPt, edges).Run();
    }

    /// <summary>
    /// The sheet's <c>F-LAY-borders</c> record, written after its last page.
    /// </summary>
    /// <param name="report">The report accumulator.</param>
    /// <exception cref="ArgumentNullException"><paramref name="report"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// <para>
    /// <b>Two granularities, because the two statuses are for different things.</b> One
    /// <see cref="FeatureStatus.Rendered"/> occurrence per sheet that drew a stroke whose style §9.2
    /// reproduces: FS-09 §4's ladder does not read <c>rendered</c> at all, so a per-cell tally would
    /// be a million entries carrying one bit — the shape <see cref="PageSetupResolver"/> already
    /// takes for <c>F-LAY-paper</c> and <c>F-LAY-margins</c>. One
    /// <see cref="FeatureStatus.Approximated"/> occurrence <em>per cell</em> that drew a
    /// <c>slantDashDot</c> stroke: there the location is the whole value of the entry, because it is
    /// the only record of where in the workbook the deviation is, and §9.2 states the approximation
    /// per occurrence.
    /// </para>
    /// <para>
    /// A sheet whose only borders are <c>slantDashDot</c> therefore reports no <c>rendered</c>
    /// occurrence — it drew nothing faithfully — which is the either/or
    /// <see cref="PageSetupResolver"/> applies to a sheet whose paper size was substituted.
    /// </para>
    /// <para>
    /// <b>No warning code.</b> §9 defines no W3xxx row and the deviation rides the feature status
    /// (FS-09 §4: an <c>approximated</c> occurrence alone is exit 1). Inventing a code here would be
    /// an FS change rather than an implementation choice — the disposition FS-03 OPEN-17 states.
    /// </para>
    /// </remarks>
    internal void Report(ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(report);

        if (_drewFaithfully)
        {
            report.Add(Features.F_LAY_Borders, FeatureStatus.Rendered, ReportLocation.ForSheet(_sheet.Name));
        }

        // Ordered before recording rather than left to the page walk: FS-09 §6 orders the twenty
        // locations it keeps, and OPEN-3 leaves WHICH twenty to recording order — so the set has to
        // arrive in an order that is a function of the workbook.
        foreach (CellRef cell in _slanted.OrderBy(static cell => cell.Row1).ThenBy(static cell => cell.Col1))
        {
            report.Add(
                Features.F_LAY_Borders,
                FeatureStatus.Approximated,
                ReportLocation.ForCell(_sheet.Name, cell.ToA1()),
                SlantDashDotDetail);
        }
    }

    /// <summary>
    /// §9.1 for one shared edge, and the record the winner earns when its own entry has any extent.
    /// </summary>
    /// <remarks>
    /// The extent gate is the edge's <em>own</em> entry — the column's width for a horizontal edge,
    /// the row's height for a vertical one — and not the coalesced run's length, so a run that mixes
    /// hidden entries with visible ones records the visible ones and no others. Exactly zero is the
    /// hidden case (§2.4, §3.1), which is why the test needs no tolerance.
    /// <para><b>An edge a rule gives a cell is drawn whatever the neighbour states for itself</b>, and the
    /// ranks decide only between two edges of one kind (FS-04 §6): Excel draws a rule's hair line over the
    /// neighbour's own double one, on either side of the edge.</para>
    /// </remarks>
    private BorderPaint? Resolve(
        (BorderEdge Edge, bool Ruled) nearSide,
        (BorderEdge Edge, bool Ruled) farSide,
        CellRef nearCell,
        CellRef farCell,
        double extentPt)
    {
        (BorderEdge near, bool nearRuled) = nearSide;
        (BorderEdge far, bool farRuled) = farSide;
        if (nearRuled && !farRuled && near.Style != BorderStyle.None)
        {
            far = BorderEdge.None;
        }
        else if (farRuled && !nearRuled && far.Style != BorderStyle.None)
        {
            near = BorderEdge.None;
        }

        BorderPaint? paint = BorderPrecedence.Winner(near, far);
        if (paint is not { } won || extentPt <= 0.0)
        {
            return paint;
        }

        // Whose declaration won, so the approximation is recorded at the cell that asked for it.
        // The near side wins the tie, matching BorderPrecedence.Winner's own comparison.
        Drew(
            won.Style,
            BorderPrecedence.Rank(near.Style) >= BorderPrecedence.Rank(far.Style) ? nearCell : farCell);
        return paint;
    }

    /// <summary>Records what the sheet drew: §9.2's approximation at a cell, or a faithful stroke.</summary>
    private void Drew(BorderStyle style, CellRef cell)
    {
        if (BorderStroke.ReproducesItsStyleFaithfully(style))
        {
            _drewFaithfully = true;
            return;
        }

        _slanted.Add(cell);
    }

    /// <summary>One coalesced run of collinear edges sharing a stroke (§9.3 step 3).</summary>
    /// <param name="Paint">The stroke.</param>
    /// <param name="Start">The 0-based offset within the slice at which the run opened.</param>
    private readonly record struct OpenRun(BorderPaint Paint, int Start);

    /// <summary>
    /// §9.3 over one page: the two edge grids, the gather, the coalescing and the emission.
    /// </summary>
    /// <remarks>
    /// One row-major walk rather than one per grid. A horizontal run closes inside a single
    /// edge-row and is appended as it closes; a vertical run stays open across rows, so one run per
    /// boundary is carried and its closed segments are buffered per boundary and flushed in boundary
    /// order at the end. That produces the op order §9.3 states while visiting each cell of the
    /// slice — and resolving its style ladder — exactly once.
    /// </remarks>
    private sealed class PagePass
    {
        private readonly BorderLayer _layer;
        private readonly SheetGrid _grid;
        private readonly IEdgeWinners _edges;
        private readonly PageSlice _slice;
        private readonly double _factor;
        private readonly int _width;
        private readonly int _height;
        private readonly double[] _x;
        private readonly double[] _y;
        private readonly List<IrOp> _horizontal = [];
        private readonly List<IrOp>?[] _vertical;
        private readonly OpenRun?[] _open;
        private readonly List<IrOp> _diagonals = [];
        private readonly CellRange[] _candidates;
        private readonly List<CellRange> _active = [];
        private int _nextCandidate;
        private int _sweptRow = int.MinValue;
        private CellRange? _anchorOf;
        private CellBorders _anchorEdges;
        private CellBorders[] _above;
        private CellBorders[] _current;

        internal PagePass(
            BorderLayer layer,
            SheetGrid grid,
            PagePlacement placement,
            double titleWidthPt,
            double titleHeightPt,
            IEdgeWinners edges)
        {
            _layer = layer;
            _grid = grid;
            _edges = edges;
            _slice = placement.Slice;
            _factor = placement.ScaleFactor;
            _width = _slice.C2 - _slice.C1 + 1;
            _height = _slice.R2 - _slice.R1 + 1;

            // §6.5 places the whole block — the repeated titles, then the body slice — so the body's
            // own origin is the block origin plus the titles' extent at final scale.
            _x = Boundaries(
                placement.OriginXPt + (Extent(titleWidthPt, nameof(titleWidthPt)) * _factor),
                _width,
                offset => ColumnWidthPt(_slice.C1 + offset));
            _y = Boundaries(
                placement.OriginYPt + (Extent(titleHeightPt, nameof(titleHeightPt)) * _factor),
                _height,
                offset => RowHeightPt(_slice.R1 + offset));

            _vertical = new List<IrOp>?[_width + 1];
            _open = new OpenRun?[_width + 1];
            _above = new CellBorders[_width];
            _current = new CellBorders[_width];

            // The page's own cell rectangle, widened by the one row and column the gather reaches.
            _candidates = [.. layer._merges.Where(merge =>
                merge.From.Row1 <= _slice.R2 + 1
                && merge.To.Row1 >= _slice.R1 - 1
                && merge.From.Col1 <= _slice.C2 + 1
                && merge.To.Col1 >= _slice.C1 - 1)];
        }

        internal List<IrOp> Run()
        {
            FillRow(_above, _slice.R1 - 1);

            for (int rowOffset = 0; rowOffset < _height; rowOffset++)
            {
                int row = _slice.R1 + rowOffset;
                FillRow(_current, row);

                Horizontal(rowOffset, row);
                Vertical(rowOffset, row);
                Diagonals(rowOffset, row);

                (_above, _current) = (_current, _above);
            }

            // §9.3 step 1's last horizontal edge-grid row — the `r2−r1+2`nd — between the slice's
            // last row and the row below it, which the slice does not show and the gather still reads.
            FillRow(_current, _slice.R2 + 1);
            Horizontal(_height, _slice.R2 + 1);

            for (int boundary = 0; boundary <= _width; boundary++)
            {
                CloseVertical(boundary, _height);
            }

            List<IrOp> ops = new(_horizontal);
            foreach (List<IrOp>? segments in _vertical)
            {
                if (segments is not null)
                {
                    ops.AddRange(segments);
                }
            }

            ops.AddRange(_diagonals);
            return ops;
        }

        /// <summary>One row of the horizontal edge grid: the winner per column, coalesced left to right.</summary>
        private void Horizontal(int edgeRow, int lowerRow)
        {
            double edgeY = _y[edgeRow];
            OpenRun? run = null;

            for (int columnOffset = 0; columnOffset < _width; columnOffset++)
            {
                int column = _slice.C1 + columnOffset;
                double width = ColumnWidthPt(column);

                // §9.1's tie-break favours the upper cell, which is the near argument.
                BorderPaint? paint = _layer.Resolve(
                    (_above[columnOffset].Bottom, _above[columnOffset].Ruled.HasFlag(CellSides.Bottom)),
                    (_current[columnOffset].Top, _current[columnOffset].Ruled.HasFlag(CellSides.Top)),
                    new CellRef(lowerRow - 1, column),
                    new CellRef(lowerRow, column),
                    width);

                _edges.Horizontal(
                    lowerRow,
                    column,
                    _x[columnOffset],
                    _x[columnOffset + 1],
                    edgeY,
                    paint is not null && width > 0.0);

                if (run is { } open && open.Paint == paint)
                {
                    continue;
                }

                CloseHorizontal(run, columnOffset, edgeY);
                run = paint is { } opened ? new OpenRun(opened, columnOffset) : null;
            }

            CloseHorizontal(run, _width, edgeY);
        }

        /// <summary>One row's vertical boundaries: the winner per boundary, each extending a run down the page.</summary>
        private void Vertical(int rowOffset, int row)
        {
            double height = RowHeightPt(row);

            for (int boundary = 0; boundary <= _width; boundary++)
            {
                int leftColumn = _slice.C1 + boundary - 1;
                int rightColumn = _slice.C1 + boundary;

                CellBorders left = boundary == 0 ? EdgesAt(row, leftColumn) : _current[boundary - 1];
                CellBorders right = boundary == _width ? EdgesAt(row, rightColumn) : _current[boundary];

                // §9.1's tie-break favours the left cell, which is the near argument.
                BorderPaint? paint = _layer.Resolve(
                    (left.Right, left.Ruled.HasFlag(CellSides.Right)),
                    (right.Left, right.Ruled.HasFlag(CellSides.Left)),
                    new CellRef(row, leftColumn),
                    new CellRef(row, rightColumn),
                    height);

                _edges.Vertical(
                    row,
                    rightColumn,
                    _y[rowOffset],
                    _y[rowOffset + 1],
                    _x[boundary],
                    paint is not null && height > 0.0);

                if (_open[boundary] is { } open && open.Paint == paint)
                {
                    continue;
                }

                CloseVertical(boundary, rowOffset);
                _open[boundary] = paint is { } opened ? new OpenRun(opened, rowOffset) : null;
            }
        }

        /// <summary>§9.3 step 4 for one row of the slice: per cell, no conflict, across the cell rect corners.</summary>
        /// <remarks>
        /// <b>Per cell is verbatim, including inside a merged range — FS-03 OPEN-29.</b> Step 4 says
        /// "per-cell" and "across the cell rect corners", and §8.9's border sentence is about the
        /// range perimeter and the interior <em>edges</em>; neither section says what a diagonal
        /// declared on a merged range draws. Implemented as step 4 states it, so every member of the
        /// range draws the diagonal its own effective format states — which for a range formatted
        /// through the Excel UI, where every member carries the anchor's <c>@s</c>, is one diagonal
        /// per member rather than one across the union. The row's discovery task is in FS-03's
        /// Open-decisions table.
        /// <para>
        /// <b>A <c>double</c> diagonal offsets its pair in y — FS-03 OPEN-31.</b> §9.2 states
        /// <c>double</c>'s "offsets ±0.75 pt" for an edge it is "centered on", and every edge §9.3
        /// steps 1–3 draws is axis-aligned, so the offset axis is the one the edge is not along.
        /// A diagonal is along neither, and step 4 says only "across the cell rect corners" — so the
        /// section states no axis for this one combination. Implemented on y, which is
        /// <see cref="Emit"/>'s reading of any segment that is not a vertical edge: the two lines
        /// stay parallel to the diagonal and straddle it, which is what "centered on" asks for, at a
        /// perpendicular separation of <c>0.75 × cos θ</c> rather than 0.75 pt. Pinned by
        /// <c>BorderLayerTests</c> so the reading cannot drift silently, and filed rather than
        /// inferred quietly.
        /// </para>
        /// </remarks>
        private void Diagonals(int rowOffset, int row)
        {
            double top = _y[rowOffset];
            double bottom = _y[rowOffset + 1];
            if (bottom <= top)
            {
                return;
            }

            for (int columnOffset = 0; columnOffset < _width; columnOffset++)
            {
                double left = _x[columnOffset];
                double right = _x[columnOffset + 1];
                if (right <= left)
                {
                    continue;
                }

                CellBorders declared = _current[columnOffset];
                if (!declared.Diagonal.IsDrawn || (!declared.DiagonalUp && !declared.DiagonalDown))
                {
                    continue;
                }

                var cell = new CellRef(row, _slice.C1 + columnOffset);
                var paint = new BorderPaint(declared.Diagonal.Style, declared.Diagonal.Color ?? Rgba.Black);
                _layer.Drew(paint.Style, cell);

                // §9.3 step 4 and BorderRecord both list diagonalUp before diagonalDown.
                if (declared.DiagonalUp)
                {
                    Emit(_diagonals, paint, left, bottom, right, top, vertical: false);
                }

                if (declared.DiagonalDown)
                {
                    Emit(_diagonals, paint, left, top, right, bottom, vertical: false);
                }
            }
        }

        private void CloseHorizontal(OpenRun? run, int end, double edgeY)
        {
            if (run is not { } open)
            {
                return;
            }

            double from = _x[open.Start];
            double to = _x[end];
            if (to <= from)
            {
                return;
            }

            Emit(_horizontal, open.Paint, from, edgeY, to, edgeY, vertical: false);
        }

        private void CloseVertical(int boundary, int end)
        {
            if (_open[boundary] is not { } open)
            {
                return;
            }

            _open[boundary] = null;
            double from = _y[open.Start];
            double to = _y[end];
            if (to <= from)
            {
                return;
            }

            double edgeX = _x[boundary];
            Emit(_vertical[boundary] ??= [], open.Paint, edgeX, from, edgeX, to, vertical: true);
        }

        /// <summary>
        /// One coalesced segment as <c>line</c> ops: one, or two for <c>double</c>'s pair of offsets
        /// (§9.2), the negative offset first.
        /// </summary>
        private static void Emit(
            List<IrOp> into,
            BorderPaint paint,
            double x1,
            double y1,
            double x2,
            double y2,
            bool vertical)
        {
            double width = BorderStroke.WidthPt(paint.Style);
            IReadOnlyList<double>? dash = BorderStroke.Dash(paint.Style);

            foreach (double offset in BorderStroke.Offsets(paint.Style))
            {
                double dx = vertical ? offset : 0.0;
                double dy = vertical ? 0.0 : offset;
                into.Add(new IrLineOp(x1 + dx, y1 + dy, x2 + dx, y2 + dy, paint.Color.Value, width, dash));
            }
        }

        private void FillRow(CellBorders[] into, int row)
        {
            for (int columnOffset = 0; columnOffset < _width; columnOffset++)
            {
                into[columnOffset] = EdgesAt(row, _slice.C1 + columnOffset);
            }
        }

        /// <summary>
        /// One cell's declaration, with FS-03 §8.9's merge mapping applied: the range perimeter takes
        /// the anchor's record and the interior sides declare nothing.
        /// </summary>
        /// <remarks>
        /// <b>FS-03 OPEN-29's implemented reading.</b> §8.9 says the perimeter "takes the border
        /// resolved per FS-01's merged-range rule" and FS-01 §6.6 hands "merge-range edge
        /// composition" back to this module, so neither document states a rule under that name. What
        /// <em>is</em> stated is that the anchor supplies the range's <c>xf</c> (FS-01 §4.7) and that
        /// "the anchor's effective fill paints the whole union rect" (§8.9) — so the anchor's four
        /// sides are the union's four sides, which is the only reading that makes §8.9's
        /// cross-reference name something FS-01 actually says. §8.9's other half is verbatim:
        /// "interior edges have no borders". A neighbour outside the range still competes for the
        /// perimeter edge under §9.1, which is what makes this a mapping and not an override.
        /// </remarks>
        private CellBorders EdgesAt(int row, int column)
        {
            SweepTo(row);
            CellBorders declared = _layer._borders.At(new CellRef(row, column));
            if (MergeAt(column) is not { } merge)
            {
                return declared;
            }

            if (_anchorOf != merge)
            {
                _anchorOf = merge;
                _anchorEdges = _layer._borders.At(merge.From);
            }

            return declared.WithEdges(
                column == merge.From.Col1 ? _anchorEdges.Left : BorderEdge.None,
                column == merge.To.Col1 ? _anchorEdges.Right : BorderEdge.None,
                row == merge.From.Row1 ? _anchorEdges.Top : BorderEdge.None,
                row == merge.To.Row1 ? _anchorEdges.Bottom : BorderEdge.None) with
            {
                Ruled = _anchorEdges.Ruled,
            };
        }

        /// <summary>The merged range covering a column of the row the sweep stands on, if any.</summary>
        private CellRange? MergeAt(int column)
        {
            for (int at = 0; at < _active.Count; at++)
            {
                CellRange merge = _active[at];
                if (column >= merge.From.Col1 && column <= merge.To.Col1)
                {
                    return merge;
                }
            }

            return null;
        }

        /// <summary>Advances the merge sweep to a row. Rows only ever ascend within one page.</summary>
        private void SweepTo(int row)
        {
            if (row == _sweptRow)
            {
                return;
            }

            _sweptRow = row;

            int kept = 0;
            for (int at = 0; at < _active.Count; at++)
            {
                if (_active[at].To.Row1 >= row)
                {
                    _active[kept++] = _active[at];
                }
            }

            _active.RemoveRange(kept, _active.Count - kept);

            while (_nextCandidate < _candidates.Length && _candidates[_nextCandidate].From.Row1 <= row)
            {
                CellRange merge = _candidates[_nextCandidate++];
                if (merge.To.Row1 >= row)
                {
                    _active.Add(merge);
                }
            }
        }

        private double ColumnWidthPt(int column)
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

        private double RowHeightPt(int row)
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

        /// <summary>The page-space boundaries of a run of entries: a prefix sum at final scale.</summary>
        private double[] Boundaries(double origin, int count, Func<int, double> extentOf)
        {
            double[] boundaries = new double[count + 1];
            boundaries[0] = origin;
            for (int offset = 0; offset < count; offset++)
            {
                boundaries[offset + 1] = boundaries[offset] + (extentOf(offset) * _factor);
            }

            return boundaries;
        }

        private static double Extent(double value, string name)
        {
            if (!double.IsFinite(value) || value < 0.0)
            {
                throw new ArgumentOutOfRangeException(
                    name, value, "A title extent must be a finite, non-negative number of points.");
            }

            return value;
        }
    }
}
