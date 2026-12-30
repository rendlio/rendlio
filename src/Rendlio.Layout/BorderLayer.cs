using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// FS-03 §9.3's painting algorithm: one sheet's border layer, page by page, and the
/// <c>F-LAY-borders</c> record the sheet earns.
/// </summary>
/// <remarks>
/// <para>
/// <b>A page draws what its own visible cells state, and nothing else</b> (measured,
/// <c>tools/oracle-probe/fs03-borders.py</c>, sheets <c>Break</c>, <c>Area</c>, <c>Seams</c> and
/// <c>Titles</c>). A cell on the next page or outside the print area gives this page no line, not even on
/// the edge it shares with it. A hidden row or column gives none either: the cells before and after it meet
/// on one edge. The rows and columns a page repeats are cells of the page like the others.
/// </para>
/// <para>
/// <b>Every cell on the edge of a merged range gives its own side</b> (sheet <c>Merge</c>). The first cell
/// has no say over the others, an edge inside the range draws nothing, and a side whose cell is hidden is not
/// drawn. A range's diagonal is the first cell's, once, from corner to corner of the whole range.
/// </para>
/// <para>
/// <b>Op order is §9.3's own listing, and a golden encodes it</b>: the horizontal lines from the top and each
/// from left to right, then the vertical ones from the left and each from the top, then the diagonals of the
/// cells in row-major order and those of the merged ranges, up before down.
/// </para>
/// <para>
/// <b>The walk publishes what it decides per edge</b> through <see cref="IEdgeWinners"/>, for §7's rule that no
/// gridline is drawn where a border is. Clipping is the page skeleton's (<see cref="PageAssembly"/>).
/// </para>
/// <para>
/// <b>What bounds the work.</b> Per page one pass over its visible cells, each costing FS-01 §6.2's ladder and
/// one membership lookup, and one op per run of equal edges.
/// </para>
/// </remarks>
internal sealed class BorderLayer
{
    private readonly Sheet _sheet;
    private readonly SheetBorders _borders;
    private readonly MergeIndex _merges;
    private bool _drew;

    /// <summary>Builds the layer over one sheet.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="styles">The workbook's style table (FS-01 §6).</param>
    /// <param name="merges">The sheet's §8.9 membership index (<see cref="MergeLayout.Index"/>).</param>
    /// <param name="facets">
    /// What the sheet's conditional formatting decided per cell; <see cref="NoCellFacets.Instance"/> for a
    /// pass with no evaluation to offer.
    /// </param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal BorderLayer(Sheet sheet, StyleTable styles, MergeIndex merges, ICellFacets facets)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(merges);
        ArgumentNullException.ThrowIfNull(facets);

        _sheet = sheet;
        _borders = new SheetBorders(sheet, styles, facets);
        _merges = merges;
    }

    /// <summary>The layer-5 ops of one page, in §9.3's own order.</summary>
    /// <param name="page">The page, as §6.5 placed it.</param>
    /// <param name="frame">The page's shared sheet-space geometry.</param>
    /// <param name="edges">
    /// §7's seam — <see cref="NoEdgeWinners.Instance"/> for a caller that wants the ops alone.
    /// </param>
    /// <returns>The ops, in paint order; empty when the page draws no border.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal IReadOnlyList<IrOp> Page(PagePlacement page, PageFrame frame, IEdgeWinners edges)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(edges);

        List<IrOp> ops = new PagePass(this, page, frame, edges).Run();
        _drew |= ops.Count > 0;
        return ops;
    }

    /// <summary>The sheet's <c>F-LAY-borders</c> record, written after its last page.</summary>
    /// <param name="report">The report accumulator.</param>
    /// <exception cref="ArgumentNullException"><paramref name="report"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// One <see cref="FeatureStatus.Rendered"/> occurrence per sheet that drew a border. FS-09 §4's ladder does
    /// not read <c>rendered</c> at all, so a record per cell would be a million entries carrying one bit.
    /// </remarks>
    internal void Report(ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(report);

        if (_drew)
        {
            report.Add(Features.F_LAY_Borders, FeatureStatus.Rendered, ReportLocation.ForSheet(_sheet.Name));
        }
    }

    /// <summary>§9.1 for one shared edge.</summary>
    /// <remarks>
    /// <b>An edge a rule gives a cell is drawn whatever the neighbour states for itself</b>, and the ranks
    /// decide only between two edges of one kind (FS-04 §6): Excel draws a rule's hair line over the
    /// neighbour's own double one, on either side of the edge.
    /// </remarks>
    private static BorderPaint? Winner(CellBorders nearCell, CellSides nearSide, CellBorders farCell, CellSides farSide)
    {
        BorderEdge near = nearCell.Edge(nearSide);
        BorderEdge far = farCell.Edge(farSide);
        bool nearRuled = near.IsDrawn && nearCell.Ruled.HasFlag(nearSide);
        bool farRuled = far.IsDrawn && farCell.Ruled.HasFlag(farSide);
        return nearRuled == farRuled
            ? BorderPrecedence.Winner(near, far)
            : BorderPaint.Of(nearRuled ? near : far);
    }

    /// <summary>The two edges that cross a line where it begins or ends.</summary>
    /// <param name="Before">The one above a horizontal line, or to the left of a vertical one.</param>
    /// <param name="After">The one below it, or to the right.</param>
    private readonly record struct Crossing(BorderPaint? Before, BorderPaint? After);

    /// <summary>A vertical line that is not at its end yet.</summary>
    /// <param name="Paint">The stroke.</param>
    /// <param name="From">The number of the page's row it begins with.</param>
    /// <param name="Begin">What crosses it there.</param>
    private readonly record struct OpenLine(BorderPaint Paint, int From, Crossing Begin);

    /// <summary>§9.3 over one page: the visible rows and columns, and the edges between them.</summary>
    private sealed class PagePass
    {
        private readonly BorderLayer _layer;
        private readonly PagePlacement _page;
        private readonly PageFrame _frame;
        private readonly IEdgeWinners _winners;
        private readonly Dictionary<BorderStyle, BorderStroke> _strokes = [];
        private readonly int[] _columns;
        private readonly int[] _rows;
        private readonly double[] _x;
        private readonly double[] _y;
        private readonly List<IrOp> _horizontal = [];
        private readonly List<IrOp>?[] _vertical;
        private readonly OpenLine?[] _open;
        private readonly List<IrOp> _diagonals = [];

        internal PagePass(BorderLayer layer, PagePlacement page, PageFrame frame, IEdgeWinners winners)
        {
            _layer = layer;
            _page = page;
            _frame = frame;
            _winners = winners;
            (_columns, _x) = Visible(frame.Columns, page.OriginXPt);
            (_rows, _y) = Visible(frame.Rows, page.OriginYPt);
            _vertical = new List<IrOp>?[_x.Length];
            _open = new OpenLine?[_x.Length];
        }

        internal List<IrOp> Run()
        {
            int width = _columns.Length;
            var above = new CellBorders[width];
            var cells = new CellBorders[width];
            Array.Fill(cells, CellBorders.None);

            // The edges round one row: those above it, those beside its cells, and those beside the row above.
            var over = new BorderPaint?[width];
            var beside = new BorderPaint?[width + 1];
            var besideAbove = new BorderPaint?[width + 1];

            // One more turn than there are rows, for the edge below the last one.
            for (int row = 0; row <= _rows.Length; row++)
            {
                (above, cells) = (cells, above);
                (besideAbove, beside) = (beside, besideAbove);
                Read(row, cells);

                for (int column = 0; column < width; column++)
                {
                    over[column] = Winner(above[column], CellSides.Bottom, cells[column], CellSides.Top);
                    TellHorizontal(row, column, over[column] is not null);
                }

                for (int edge = 0; edge <= width; edge++)
                {
                    beside[edge] = Winner(
                        edge > 0 ? cells[edge - 1] : CellBorders.None,
                        CellSides.Right,
                        edge < width ? cells[edge] : CellBorders.None,
                        CellSides.Left);
                    TellVertical(row, edge, beside[edge] is not null);
                }

                Horizontal(row, over, besideAbove, beside);
                Vertical(row, over, beside);
            }

            Ranges();

            List<IrOp> ops = _horizontal;
            foreach (List<IrOp>? lines in _vertical)
            {
                ops.AddRange(lines ?? []);
            }

            ops.AddRange(_diagonals);
            return ops;
        }

        /// <summary>What the cells of one row state; nothing below the last row.</summary>
        private void Read(int row, CellBorders[] cells)
        {
            if (row == _rows.Length)
            {
                Array.Fill(cells, CellBorders.None);
                return;
            }

            for (int column = 0; column < cells.Length; column++)
            {
                var cell = new CellRef(_rows[row], _columns[column]);
                CellBorders own = _layer._borders.At(cell);
                if (_layer._merges.Covering(cell.Row1, cell.Col1) is CellRange merge)
                {
                    own = OnTheRim(own, cell, merge);
                }
                else
                {
                    Diagonal(own, _x[column], _y[row], _x[column + 1], _y[row + 1]);
                }

                cells[column] = own;
            }
        }

        /// <summary>One member of a merged range: its own sides where they are the range's, and no others (§8.9).</summary>
        private static CellBorders OnTheRim(CellBorders own, CellRef cell, CellRange merge) => own.WithEdges(
            cell.Col1 == merge.From.Col1 ? own.Left : BorderEdge.None,
            cell.Col1 == merge.To.Col1 ? own.Right : BorderEdge.None,
            cell.Row1 == merge.From.Row1 ? own.Top : BorderEdge.None,
            cell.Row1 == merge.To.Row1 ? own.Bottom : BorderEdge.None);

        /// <summary>The lines above one row, each as long as its stroke stays the same (§9.3 step 3).</summary>
        private void Horizontal(int row, BorderPaint?[] over, BorderPaint?[] besideAbove, BorderPaint?[] beside)
        {
            int from = 0;
            for (int column = 1; column <= over.Length; column++)
            {
                if (column < over.Length
                    && over[column] == over[from]
                    && !Parts(over[from], besideAbove[column], beside[column]))
                {
                    continue;
                }

                if (over[from] is { } paint)
                {
                    Line(
                        _horizontal,
                        paint,
                        BorderTrack.Horizontal(_y[row]),
                        _x[from],
                        _x[column],
                        new Crossing(besideAbove[from], beside[from]),
                        new Crossing(besideAbove[column], beside[column]));
                }

                from = column;
            }
        }

        /// <summary>The lines down the page: one goes on through every row whose edge has its stroke.</summary>
        private void Vertical(int row, BorderPaint?[] over, BorderPaint?[] beside)
        {
            for (int edge = 0; edge < beside.Length; edge++)
            {
                OpenLine? open = _open[edge];
                var crossing = new Crossing(
                    edge > 0 ? over[edge - 1] : null,
                    edge < over.Length ? over[edge] : null);
                if (open?.Paint == beside[edge] && !Parts(beside[edge], crossing.Before, crossing.After))
                {
                    continue;
                }

                if (open is { } line)
                {
                    Line(
                        _vertical[edge] ??= [],
                        line.Paint,
                        BorderTrack.Vertical(_x[edge]),
                        _y[line.From],
                        _y[row],
                        line.Begin,
                        crossing);
                }

                _open[edge] = beside[edge] is { } paint ? new OpenLine(paint, row, crossing) : null;
            }
        }

        /// <summary>Whether a double line opens for another double one that meets it (sheet <c>Boxes</c>).</summary>
        private static bool Parts(BorderPaint? line, BorderPaint? before, BorderPaint? after) =>
            line?.Style == BorderStyle.Double
            && (before?.Style == BorderStyle.Double || after?.Style == BorderStyle.Double);

        private void Line(
            List<IrOp> into,
            BorderPaint paint,
            BorderTrack track,
            double from,
            double to,
            Crossing begin,
            Crossing end)
        {
            BorderStroke stroke = Stroke(paint.Style);
            stroke.Draw(
                into,
                track,
                side => (from - Past(stroke, side, begin), to + Past(stroke, side, end)),
                paint.Color.Value);
        }

        /// <summary>
        /// How far a line runs past the point where it meets others, so that the corners of a frame are closed
        /// and those of a double one stay two lines (measured, sheets <c>Boxes</c> and <c>Corners</c>).
        /// </summary>
        /// <param name="stroke">The border the line belongs to.</param>
        /// <param name="side">The side of the edge the line is on; 0 for one that is on the edge itself.</param>
        /// <param name="crossing">The edges that meet it there.</param>
        /// <returns>The length in points; below zero for a line that ends before that point.</returns>
        private double Past(BorderStroke stroke, int side, Crossing crossing)
        {
            BorderStroke? before = crossing.Before is { } first ? Stroke(first.Style) : null;
            BorderStroke? after = crossing.After is { } second ? Stroke(second.Style) : null;

            // The one that turns off to the side the line is on, and the one opposite.
            (BorderStroke? inner, BorderStroke? outer) = side < 0 ? (before, after) : (after, before);
            if (side == 0)
            {
                if (before is null || after is null)
                {
                    return (before ?? after)?.HalfPt ?? 0.0;
                }

                // The other one goes on: up to its nearer line if it is double.
                return before.IsDouble || after.IsDouble ? -Stroke(BorderStyle.Double).OffsetPt : 0.0;
            }

            if (inner is not null)
            {
                return inner.IsDouble ? (stroke.LinePt / 2.0) - stroke.OffsetPt : 0.0;
            }

            return outer is { IsDouble: true } ? outer.HalfPt : 0.0;
        }

        /// <summary>The diagonals of a cell or a range, up before down: its corners are where they begin and end.</summary>
        private void Diagonal(CellBorders cell, double left, double top, double right, double bottom)
        {
            if (BorderPaint.Of(cell.Diagonal) is not { } paint || (!cell.DiagonalUp && !cell.DiagonalDown))
            {
                return;
            }

            if (cell.DiagonalUp)
            {
                Between(paint, left, bottom, right, top);
            }

            if (cell.DiagonalDown)
            {
                Between(paint, left, top, right, bottom);
            }
        }

        private void Between(BorderPaint paint, double x1, double y1, double x2, double y2)
        {
            var track = BorderTrack.Between(x1, y1, x2, y2, out double length);
            (double, double) Whole(int side) => (0.0, length);

            // Excel's double diagonal is a thick line with a thin white one on it.
            bool isDouble = paint.Style == BorderStyle.Double;
            Stroke(isDouble ? BorderStyle.Thick : paint.Style).Draw(_diagonals, track, Whole, paint.Color.Value);
            if (isDouble)
            {
                Stroke(BorderStyle.Thin).Draw(_diagonals, track, Whole, Rgba.White.Value);
            }
        }

        /// <summary>The diagonals of the merged ranges, cut to the part of a range the page shows.</summary>
        private void Ranges()
        {
            foreach (MergePlacement range in _frame.Merges)
            {
                CellBorders first = _layer._borders.At(range.Merge.From);
                IrRect whole = OnPage(range.UnionRect);
                if (!first.Diagonal.IsDrawn || whole.W <= 0.0 || whole.H <= 0.0)
                {
                    continue;
                }

                int before = _diagonals.Count;
                Diagonal(first, whole.X, whole.Y, whole.X + whole.W, whole.Y + whole.H);
                if (range.PaintLimit is IrRect limit && _diagonals.Count > before)
                {
                    _diagonals.InsertRange(
                        before,
                        [new IrSaveOp(), new IrClipRectOp(OnPage(limit with { X = range.XPt + limit.X, Y = range.YPt + limit.Y }))]);
                    _diagonals.Add(new IrRestoreOp());
                }
            }
        }

        private IrRect OnPage(IrRect rect) => new(
            _page.OriginXPt + (rect.X * _page.ScaleFactor),
            _page.OriginYPt + (rect.Y * _page.ScaleFactor),
            rect.W * _page.ScaleFactor,
            rect.H * _page.ScaleFactor);

        private BorderStroke Stroke(BorderStyle style)
        {
            if (!_strokes.TryGetValue(style, out BorderStroke? stroke))
            {
                stroke = BorderStroke.Of(style, _page.ScaleFactor);
                _strokes.Add(style, stroke);
            }

            return stroke;
        }

        /// <summary>
        /// Tells §7 about the edge above one of the page's rows. The sheet's own edges that lie on it, because
        /// the rows between are hidden, are told each by itself, and those of the repeated titles are not told:
        /// §7 has no gridline there (FS-03 OPEN-30).
        /// </summary>
        private void TellHorizontal(int row, int column, bool painted)
        {
            PageSlice slice = _page.Slice;
            if (_columns[column] < slice.C1)
            {
                return;
            }

            (int first, int last) = EdgesBefore(_rows, row, slice.R1, slice.R2);
            for (int lower = first; lower <= last; lower++)
            {
                _winners.Horizontal(lower, _columns[column], _x[column], _x[column + 1], _y[row], painted);
            }
        }

        /// <summary>The same for the edge to the left of one of its columns.</summary>
        private void TellVertical(int row, int edge, bool painted)
        {
            PageSlice slice = _page.Slice;
            if (row == _rows.Length || _rows[row] < slice.R1)
            {
                return;
            }

            (int first, int last) = EdgesBefore(_columns, edge, slice.C1, slice.C2);
            for (int right = first; right <= last; right++)
            {
                _winners.Vertical(_rows[row], right, _y[row], _y[row + 1], _x[edge], painted);
            }
        }

        /// <summary>The body's own edges, by the entry after each, that lie before one of the page's entries.</summary>
        private static (int First, int Last) EdgesBefore(int[] entries, int at, int first, int last) => (
            at > 0 ? Math.Max(entries[at - 1] + 1, first) : first,
            at < entries.Length ? entries[at] : last + 1);

        /// <summary>
        /// The columns or rows the page shows, the repeated ones first, and where each begins on it; one place
        /// more than there are entries, for the end of the last.
        /// </summary>
        private (int[] Entries, double[] Edges) Visible(PageAxis axis, double origin)
        {
            List<int> entries = [];
            List<double> edges = [];
            double end = 0.0;
            foreach (PageBand band in axis.Bands)
            {
                for (int index = band.First; index <= band.Last; index++)
                {
                    axis.TryLocate(index, out double offset, out double extent, out _);
                    if (extent > 0.0)
                    {
                        entries.Add(index);
                        edges.Add(origin + (offset * _page.ScaleFactor));
                        end = offset + extent;
                    }
                }
            }

            edges.Add(origin + (end * _page.ScaleFactor));
            return ([.. entries], [.. edges]);
        }
    }
}
