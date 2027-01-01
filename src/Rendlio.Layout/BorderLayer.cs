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
/// <b>A page draws what its own visible cells state</b> (measured, <c>tools/oracle-probe/fs03-borders.py</c>, sheets
/// <c>Break</c>, <c>Area</c>, <c>Seams</c>, <c>Titles</c> and <c>End…</c>). A cell on the next page or outside the print
/// area gives this page no line, not even on the edge it shares with it. A hidden row or column gives none either: the
/// cells before and after it meet on one edge. The rows and columns a page repeats are cells of the page like the
/// others.
/// </para>
/// <para>
/// <b>But a text at a slant opens the edges of the page</b> (sheets <c>Turned…</c> and <c>Slant…</c>): the page draws
/// there also what the next cell of the sheet states, inside the print area or not. The repeated band and the page's
/// own cells are each asked for themselves. The lower edge opens over its whole length, the right one from the row of
/// the text down, the left one in the row after it; and in a part of the page that lies to the left or to the right of
/// the text, the edge towards it in the row of the text. The upper edge stays, and a text in a merged range opens none.
/// </para>
/// <para>
/// <b>And the borders of its cell lean with it</b> (sheet <c>Leaning</c> of
/// <c>tools/oracle-probe/fs03-turned-text.py</c>, <see cref="LeaningCells"/>). The foot of a side stays where it is, and
/// its top stands as far beside it as the text goes in the height of the row. An edge between two cells leans with the
/// right one, or with the left one where the right one does not lean. A border above a leaning cell stays level and belongs
/// to the cell below it: it goes from the top of its left side to the top of its right one, and the border of an upright
/// cell beside it goes on to there. The sides run over the cells beside them, and a cell beside the page, printed or not,
/// runs into it (<see cref="LeaningOps"/>).
/// </para>
/// <para>
/// <b>No upright line runs through a text</b> that goes over its neighbours (sheet <c>TextOver</c>):
/// <see cref="EdgesUnderText"/>.
/// </para>
/// <para>
/// <b>Every cell on the edge of a merged range gives its own side</b> (sheet <c>Merge</c>). The first cell
/// has no say over the others, an edge inside the range draws nothing, and a side whose cell is hidden is not
/// drawn. A range's diagonal is the first cell's, once, from corner to corner of the whole range.
/// </para>
/// <para>
/// <b>Op order is §9.3's own listing, and a golden encodes it</b>: the horizontal lines from the top and each
/// from left to right, then the vertical ones from the left and each from the top, then the diagonals of the
/// cells in row-major order and those of the merged ranges, up before down. What leans comes before the diagonals, row by
/// row and cell by cell: the left side, what is above the cell, the right side.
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
    private readonly bool _isBlack;
    private readonly LeaningCells _leaning;
    private bool _drew;

    /// <summary>Builds the layer over one sheet.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="styles">The workbook's style table (FS-01 §6).</param>
    /// <param name="merges">The sheet's §8.9 membership index (<see cref="MergeLayout.Index"/>).</param>
    /// <param name="facets">
    /// What the sheet's conditional formatting decided per cell; <see cref="NoCellFacets.Instance"/> for a
    /// pass with no evaluation to offer.
    /// </param>
    /// <param name="isBlack">Whether every border is black, as on a sheet in black and white (§5.5).</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal BorderLayer(Sheet sheet, StyleTable styles, MergeIndex merges, ICellFacets facets, bool isBlack = false)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(merges);
        ArgumentNullException.ThrowIfNull(facets);

        _sheet = sheet;
        _borders = new SheetBorders(sheet, styles, facets);
        _merges = merges;
        _isBlack = isBlack;
        _leaning = new LeaningCells(sheet, styles, merges, _borders);
    }

    /// <summary>The sheet's cells whose borders and fills lean, for the layers that draw the rest of them.</summary>
    internal LeaningCells Leaning => _leaning;

    /// <summary>The layer-5 ops of one page, in §9.3's own order.</summary>
    /// <param name="page">The page, as §6.5 placed it.</param>
    /// <param name="frame">The page's shared sheet-space geometry.</param>
    /// <param name="edges">
    /// §7's seam — <see cref="NoEdgeWinners.Instance"/> for a caller that wants the ops alone.
    /// </param>
    /// <param name="over">The edges a text runs over; <see langword="null"/> for a page without one.</param>
    /// <returns>The ops, in paint order; empty when the page draws no border.</returns>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    internal IReadOnlyList<IrOp> Page(
        PagePlacement page,
        PageFrame frame,
        IEdgeWinners edges,
        EdgesUnderText? over = null)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(edges);

        List<IrOp> ops = new PagePass(this, page, frame, edges, over ?? new EdgesUnderText()).Run();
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
    /// neighbour's own double one, on either side of the edge. <b>A line of a table's style is the last in turn</b>
    /// (FS-01 §6.9): any line that a cell on either side has of itself or from a rule stands in its place, and a rule
    /// that states the side without one takes it away. <b>A line of the format that a table names for itself is the
    /// first</b>, over a rule's as well, and of two such lines the ranks decide (measured, sheets <c>Frames</c> and
    /// <c>FramesTouch</c>).
    /// </remarks>
    private static BorderPaint? Winner(CellBorders nearCell, CellSides nearSide, CellBorders farCell, CellSides farSide)
    {
        BorderEdge near = nearCell.Edge(nearSide);
        BorderEdge far = farCell.Edge(farSide);
        bool nearFramed = nearCell.Framed.HasFlag(nearSide);
        bool farFramed = farCell.Framed.HasFlag(farSide);
        if (nearFramed || farFramed)
        {
            return nearFramed && farFramed ? BorderPrecedence.Winner(near, far) : BorderPaint.Of(nearFramed ? near : far);
        }

        bool nearTabled = nearCell.Tabled.HasFlag(nearSide);
        if (nearTabled != farCell.Tabled.HasFlag(farSide))
        {
            (BorderEdge table, BorderEdge other) = nearTabled ? (near, far) : (far, near);
            bool ruled = nearTabled ? farCell.Ruled.HasFlag(farSide) : nearCell.Ruled.HasFlag(nearSide);
            return BorderPaint.Of(other.IsDrawn || ruled ? other : table);
        }

        bool nearRuled = near.IsDrawn && nearCell.Ruled.HasFlag(nearSide);
        bool farRuled = far.IsDrawn && farCell.Ruled.HasFlag(farSide);
        return nearRuled == farRuled
            ? BorderPrecedence.Winner(near, far)
            : BorderPaint.Of(nearRuled ? near : far);
    }

    /// <summary>A cell whose edge has also what its neighbour in the sheet states there (§9.1).</summary>
    private static CellBorders With(CellBorders cell, CellSides side, CellBorders next, CellSides opposite) =>
        Winner(cell, side, next, opposite) == BorderPaint.Of(cell.Edge(side))
            ? cell
            : cell.With(side, next, opposite);

    /// <summary>The two edges that cross a line where it begins or ends.</summary>
    /// <param name="Before">The one above a horizontal line, or to the left of a vertical one.</param>
    /// <param name="After">The one below it, or to the right.</param>
    private readonly record struct Crossing(BorderPaint? Before, BorderPaint? After);

    /// <summary>A vertical line that is not at its end yet.</summary>
    /// <param name="Paint">The stroke.</param>
    /// <param name="From">The number of the page's row it begins with.</param>
    /// <param name="Begin">What crosses it there.</param>
    private readonly record struct OpenLine(BorderPaint Paint, int From, Crossing Begin);

    /// <summary>What the texts at a slant do to one row of a part of the page.</summary>
    /// <param name="Here">One of them stands in this row.</param>
    /// <param name="Any">One stands in this row or above it.</param>
    /// <param name="Left">The left edge is open.</param>
    /// <param name="Right">The right edge is.</param>
    private readonly record struct Slants(bool Here, bool Any, bool Left, bool Right);

    /// <summary>§9.3 over one page: the visible rows and columns, and the edges between them.</summary>
    private sealed class PagePass
    {
        private readonly BorderLayer _layer;
        private readonly PagePlacement _page;
        private readonly PageFrame _frame;
        private readonly IEdgeWinners _winners;
        private readonly EdgesUnderText _over;
        private readonly Dictionary<BorderStyle, BorderStroke> _strokes = [];
        private readonly IReadOnlyList<PageEntry> _columns;
        private readonly IReadOnlyList<PageEntry> _rows;
        private readonly Slants[] _slants;
        private readonly double[] _x;
        private readonly double[] _y;
        private readonly List<IrOp> _background = [];
        private readonly List<IrOp> _horizontal = [];
        private readonly List<IrOp>?[] _vertical;
        private readonly OpenLine?[] _open;
        private readonly List<IrOp> _diagonals = [];
        private readonly LeaningOps _lean;
        private readonly SlantedCell[] _cells;
        private readonly bool[] _sides;
        private readonly Dictionary<(BorderStyle Style, int Angle), BorderStroke> _leaningStrokes = [];

        // What leans in the row of the sheet that follows, where the page or its repeated rows end; and the same of the row before.
        private SlantedCell[] _below;
        private SlantedCell[] _belowAbove;

        internal PagePass(
            BorderLayer layer,
            PagePlacement page,
            PageFrame frame,
            IEdgeWinners winners,
            EdgesUnderText over)
        {
            _layer = layer;
            _page = page;
            _frame = frame;
            _winners = winners;
            _over = over;
            _columns = frame.Columns.Shown;
            _rows = frame.Rows.Shown;
            _slants = new Slants[frame.Columns.Bands.Count];
            _x = Edges(_columns, page.OriginXPt, page.ScaleFactor);
            _y = Edges(_rows, page.OriginYPt, page.ScaleFactor);
            _vertical = new List<IrOp>?[_x.Length];
            _open = new OpenLine?[_x.Length];
            _lean = new LeaningOps(page, frame, layer._merges, BorderStroke.Of(BorderStyle.Thick, 1.0).HalfPt);
            _cells = new SlantedCell[_columns.Count];
            _sides = new bool[_x.Length];
            _below = new SlantedCell[_columns.Count];
            _belowAbove = new SlantedCell[_columns.Count];
        }

        internal List<IrOp> Run()
        {
            int width = _columns.Count;
            var above = new CellBorders[width];
            var cells = new CellBorders[width];
            Array.Fill(cells, CellBorders.None);

            // The edges round one row: those above it, those beside its cells, and those beside the row above.
            var over = new BorderPaint?[width];
            var beside = new BorderPaint?[width + 1];
            var besideAbove = new BorderPaint?[width + 1];

            // One more turn than there are rows, for the edge below the last one.
            for (int row = 0; row <= _rows.Count; row++)
            {
                (above, cells) = (cells, above);
                (besideAbove, beside) = (beside, besideAbove);
                Read(row, cells);

                for (int column = 0; column < width; column++)
                {
                    over[column] = Winner(above[column], CellSides.Bottom, cells[column], CellSides.Top);
                }

                // What leans is taken from the upright lines. A gridline stays where a border was that moved away above
                // a cell, and not where one is that leans beside it (measured).
                Lean(row, over);
                for (int column = 0; column < width; column++)
                {
                    TellHorizontal(row, column, over[column] is not null);
                }

                for (int edge = 0; edge <= width; edge++)
                {
                    // Where the repeated columns meet the page's own, the line has two edges of the sheet, and a text
                    // may run over either.
                    beside[edge] = Winner(
                        edge > 0 && StandsUpright(row, edge - 1, 1) ? cells[edge - 1] : CellBorders.None,
                        CellSides.Right,
                        edge < width && StandsUpright(row, edge, -1) ? cells[edge] : CellBorders.None,
                        CellSides.Left);
                    TellVertical(row, edge, beside[edge] is not null || _sides[edge]);
                }

                Horizontal(row, over, besideAbove, beside);
                Vertical(row, over, beside);
            }

            Ranges();

            List<IrOp> ops = [.. _background, .. _horizontal];
            foreach (List<IrOp>? lines in _vertical)
            {
                ops.AddRange(lines ?? []);
            }

            ops.AddRange(_lean.All());
            ops.AddRange(_diagonals);
            return ops;
        }

        /// <summary>What the cells of one row state; nothing below the last row.</summary>
        private void Read(int row, CellBorders[] cells)
        {
            (_belowAbove, _below) = (_below, _belowAbove);
            Array.Clear(_below);
            if (row == _rows.Count)
            {
                Array.Fill(cells, CellBorders.None);
                Array.Clear(_cells);
                return;
            }

            Slant(row);
            bool ends = EndsBand(_rows, row);
            for (int column = 0; column < cells.Length; column++)
            {
                var cell = new CellRef(_rows[row].Index, _columns[column].Index);
                CellBorders own = Sides(cell);
                if (_layer._merges.Covering(cell.Row1, cell.Col1) is null)
                {
                    Diagonal(own, _x[column], _y[row], _x[column + 1], _y[row + 1]);
                }

                Slants slants = _slants[_columns[column].Band];
                _cells[column] = slants.Here ? _layer._leaning.At(cell.Row1, cell.Col1) : default;
                if (slants.Any && ends)
                {
                    CellBorders below = Sides(cell with { Row1 = _layer._leaning.RowBeside(cell.Row1, 1) });
                    own = With(own, CellSides.Bottom, below, CellSides.Top);
                    _below[column] = _layer._leaning.At(_layer._leaning.RowBeside(cell.Row1, 1), cell.Col1);
                }

                if (slants.Right && EndsBand(_columns, column))
                {
                    CellBorders after = Sides(cell with { Col1 = _layer._leaning.ColumnBeside(cell.Col1, 1) });
                    own = With(own, CellSides.Right, after, CellSides.Left);
                }

                if (_layer._borders.HasTables)
                {
                    own = BesideTables(own, cell, row, column);
                }

                if (slants.Left && (column == 0 || EndsBand(_columns, column - 1)))
                {
                    CellBorders before = Sides(cell with { Col1 = _layer._leaning.ColumnBeside(cell.Col1, -1) });
                    own = With(own, CellSides.Left, before, CellSides.Right);
                }

                cells[column] = own;
            }
        }

        /// <summary>A cell at the edge of a page or of a repeated band, beside a table that this page may not show.</summary>
        /// <remarks>
        /// The line a table begins with, on its left or above it, stands at the end of the cells before it as well: at a
        /// page break, at the end of the print area, at a repeated title. The line it ends with stands only at its own
        /// cells, and so does every line that is a cell's own (FS-01 §6.9, measured, sheets <c>Beside…</c>). A line of the
        /// table's own format is on neither side but its own, and the cell beside it has none there, not even one that it
        /// states itself (sheets <c>FramesBreak</c> and <c>FramesArea</c>). Inside a pivot table it is alike: where a row or a
        /// column begins with nothing of its own, the line that the one before ends with is on that one's page only
        /// (FS-01 §6.12, measured, a page for every row and every column).
        /// </remarks>
        private CellBorders BesideTables(CellBorders own, CellRef cell, int row, int column)
        {
            if (EndsBand(_rows, row))
            {
                own = Beside(own, CellSides.Bottom, Sides(cell with { Row1 = _layer._leaning.RowBeside(cell.Row1, 1) }), CellSides.Top);
            }

            if (EndsBand(_columns, column))
            {
                own = Beside(own, CellSides.Right, Sides(cell with { Col1 = _layer._leaning.ColumnBeside(cell.Col1, 1) }), CellSides.Left);
            }

            if (row == 0 || EndsBand(_rows, row - 1))
            {
                own = Beside(own, CellSides.Top, Sides(cell with { Row1 = _layer._leaning.RowBeside(cell.Row1, -1) }), CellSides.Bottom);
            }

            return column == 0 || EndsBand(_columns, column - 1)
                ? Beside(own, CellSides.Left, Sides(cell with { Col1 = _layer._leaning.ColumnBeside(cell.Col1, -1) }), CellSides.Right)
                : own;

            static CellBorders Beside(CellBorders cell, CellSides side, CellBorders next, CellSides opposite)
            {
                if (cell.Borrowed.HasFlag(side))
                {
                    return cell.With(side, CellBorders.None, opposite);
                }

                if (next.Framed.HasFlag(opposite))
                {
                    return cell.Framed.HasFlag(side) ? cell : cell.With(side, CellBorders.None, opposite);
                }

                return side is CellSides.Bottom or CellSides.Right && next.Tabled.HasFlag(opposite)
                    ? With(cell, side, next, opposite)
                    : cell;
            }
        }

        /// <summary>Which edges the texts at a slant open in one row, in each of the bands of columns.</summary>
        private void Slant(int row)
        {
            int index = _rows[row].Index;
            bool begins = row == 0 || EndsBand(_rows, row - 1);
            int from = begins ? _frame.Rows.Bands[_rows[row].Band].First : _rows[row - 1].Index + 1;
            if (begins)
            {
                Array.Clear(_slants);
            }

            // A text in a hidden row counts as well, one in a hidden column does not (measured, sheets TurnedHidden…).
            int[] slanted = _layer._leaning.Rows;
            int at = Array.BinarySearch(slanted, from);
            for (at = at < 0 ? ~at : at; at < slanted.Length && slanted[at] < index; at++)
            {
                Slant(_layer._leaning.Row(slanted[at]));
            }

            Slant(_layer._leaning.Row(index));
        }

        /// <summary>The next row of a band, with its texts at a slant.</summary>
        private void Slant(ReadOnlySpan<SlantedCell> cells)
        {
            for (int at = 0; at < _slants.Length; at++)
            {
                PageBand band = _frame.Columns.Bands[at];
                Slants above = _slants[at];
                int first = LeaningCells.From(cells, band.First);
                bool here = first < cells.Length && cells[first].Column <= band.Last;
                _slants[at] = new Slants(
                    here,
                    above.Any || here,
                    above.Here || (cells.Length > 0 && cells[0].Column < band.First),
                    above.Any || here || (cells.Length > 0 && cells[^1].Column > band.Last));
            }
        }

        /// <summary>Whether the edge on one side of a column stands upright and no text runs over it.</summary>
        private bool StandsUpright(int row, int column, int step)
        {
            if (row == _rows.Count)
            {
                return true;
            }

            int index = _columns[column].Index;
            return !UnderText(row, step > 0 ? index + 1 : index)
                && !_cells[column].Leans
                && !(_layer._leaning.Rows.Length > 0
                    && _layer._leaning.At(_rows[row].Index, _layer._leaning.ColumnBeside(index, step)).Leans);
        }

        /// <summary>The borders that lean in one row and those that stand moved above it.</summary>
        /// <param name="row">The number of the page's row; the one after the last for what is below the page's cells.</param>
        /// <param name="over">The borders above the row; the ones that move are taken out.</param>
        private void Lean(int row, BorderPaint?[] over)
        {
            Array.Clear(_sides);
            if (_layer._leaning.Rows.Length == 0 || _rows.Count == 0)
            {
                return;
            }

            bool last = row == _rows.Count;
            int index = last ? _layer._leaning.RowBeside(_rows[row - 1].Index, 1) : _rows[row].Index;
            _lean.Row(index, _y[row], last ? _y[row] : _y[row + 1]);
            for (int band = 0; band < _slants.Length; band++)
            {
                PageBand columns = _frame.Columns.Bands[band];
                List<(SlantedCell Cell, double XPt)> beside = last
                    ? []
                    : _layer._leaning.LeaningInto(index, columns, _frame.Grid, _rows[row].ExtentPt);
                foreach ((SlantedCell cell, double xPt) in beside.Where(one => one.Cell.Column < columns.First))
                {
                    FromBeside(row, band, cell, xPt);
                }

                for (int column = 0; column < _columns.Count; column++)
                {
                    if (_columns[column].Band != band)
                    {
                        continue;
                    }

                    if (_cells[column].Leans)
                    {
                        (bool left, bool right) = LeanCell(row, _cells[column], _x[column], _x[column + 1], over[column], band: null);
                        _sides[column] |= left;
                        _sides[column + 1] |= right;
                    }
                    else if (_belowAbove[column].Leans)
                    {
                        // The edge below the page's cells is the one above the next row of the sheet.
                        int below = _layer._leaning.RowBeside(_rows[row - 1].Index, 1);
                        Tops(row, below, _belowAbove[column], _x[column], _x[column + 1], over[column], band: null);
                    }
                }

                foreach ((SlantedCell cell, double xPt) in beside.Where(one => one.Cell.Column > columns.Last))
                {
                    FromBeside(row, band, cell, xPt);
                }
            }

            for (int column = 0; column < over.Length; column++)
            {
                if (_cells[column].Leans || _belowAbove[column].Leans)
                {
                    over[column] = null;
                }
            }
        }

        /// <summary>What a cell beside a band of columns brings into it.</summary>
        private void FromBeside(int row, int band, SlantedCell cell, double xPt)
        {
            _frame.Columns.TryLocate(_frame.Columns.Bands[band].First, out double begin, out _, out _);
            double left = _page.OriginXPt + ((begin + xPt) * _page.ScaleFactor);
            double right = left + (CellContentLayout.ColumnWidth(_frame.Grid!, cell.Column) * _page.ScaleFactor);
            LeanCell(row, cell, left, right, TopOf(row, _rows[row].Index, cell.Column), band);
        }

        /// <summary>
        /// One cell that leans: its left side, what stands above it, and its right side, which is the next cell's where that
        /// leans too.
        /// </summary>
        /// <returns>Which of its sides there is a border on.</returns>
        private (bool Left, bool Right) LeanCell(
            int row, SlantedCell cell, double left, double right, BorderPaint? top, int? band)
        {
            var at = new CellRef(_rows[row].Index, cell.Column);
            CellBorders own = Sides(at);
            CellBorders before = Sides(at with { Col1 = _layer._leaning.ColumnBeside(cell.Column, -1) });
            BorderPaint? first = Winner(before, CellSides.Right, own, CellSides.Left);
            Side(row, first, cell, left, band);
            Tops(row, at.Row1, cell, left, right, top, band);

            int next = _layer._leaning.ColumnBeside(cell.Column, 1);
            if (_layer._leaning.At(at.Row1, next).Leans)
            {
                return (first is not null, false);
            }

            BorderPaint? second = Winner(own, CellSides.Right, Sides(at with { Col1 = next }), CellSides.Left);
            Side(row, second, cell, right, band);
            return (first is not null, second is not null);
        }

        /// <summary>
        /// The borders above a cell that leans. Its own goes from the top of its left side to the top of its right one, and
        /// there is none where these cross. The one of an upright cell beside it that it leans away from goes on to the top of
        /// the side between them (measured).
        /// </summary>
        /// <param name="row">The number of the page's row the edge is above.</param>
        /// <param name="index">The number of the cell's row in the sheet.</param>
        /// <param name="cell">The cell.</param>
        /// <param name="left">Where the foot of its left side is on the page.</param>
        /// <param name="right">Where the foot of its right side is.</param>
        /// <param name="top">The border above it.</param>
        /// <param name="band">The band of columns this is cut to.</param>
        private void Tops(int row, int index, SlantedCell cell, double left, double right, BorderPaint? top, int? band)
        {
            double height = _frame.Rows.ExtentPt(index) * _page.ScaleFactor;
            double shift = cell.Shift(height);
            int beside = _layer._leaning.ColumnBeside(cell.Column, shift > 0.0 ? -1 : 1);
            if (!_layer._leaning.At(index, beside).Leans)
            {
                double foot = shift > 0.0 ? left : right;
                Level(row, TopOf(row, index, beside), Math.Min(foot, foot + shift), Math.Max(foot, foot + shift), band);
            }

            Level(row, top, left + shift, right + _layer._leaning.RightShift(index, cell, height), band);
        }

        /// <summary>The border above a cell of the sheet that need not be on the page.</summary>
        private BorderPaint? TopOf(int row, int index, int column)
        {
            CellBorders above = row > 0 ? Sides(new CellRef(_rows[row - 1].Index, column)) : CellBorders.None;
            return Winner(above, CellSides.Bottom, Sides(new CellRef(index, column)), CellSides.Top);
        }

        /// <summary>A line from the top of a row to its foot, which stands where the edge of the column is.</summary>
        private void Side(int row, BorderPaint? line, SlantedCell cell, double x, int? band)
        {
            if (line is not { } paint)
            {
                return;
            }

            double top = x + cell.Shift(_y[row + 1] - _y[row]);
            var track = BorderTrack.Between(top, _y[row], x, _y[row + 1], out double length);
            if (!_leaningStrokes.TryGetValue((paint.Style, cell.Angle), out BorderStroke? stroke))
            {
                stroke = BorderStroke.Leaning(paint.Style, _page.ScaleFactor, 1.0 / Math.Abs(DegreeTrig.Sin(cell.Angle)));
                _leaningStrokes.Add((paint.Style, cell.Angle), stroke);
            }

            List<IrOp> ops = [];
            stroke.Draw(ops, track, _ => (0.0, length), paint.Color.Value);
            _lean.Add(Math.Min(x, top), Math.Max(x, top), ops, band);
        }

        /// <summary>A part of a border above a cell that leans.</summary>
        private void Level(int row, BorderPaint? line, double from, double to, int? band)
        {
            if (line is not { } paint || to <= from)
            {
                return;
            }

            List<IrOp> ops = [];
            Stroke(paint.Style).Draw(ops, BorderTrack.Horizontal(_y[row]), _ => (from, to), paint.Color.Value);
            _lean.Add(from, to, ops, band);
        }

        /// <summary>Whether an entry is the last of the repeated band, or of the page.</summary>
        private static bool EndsBand(IReadOnlyList<PageEntry> entries, int at) =>
            at == entries.Count - 1 || entries[at + 1].Band != entries[at].Band;

        private bool UnderText(int row, int rightColumn) =>
            row < _rows.Count && _over.Contains(_rows[row].Index, rightColumn);

        /// <summary>What a cell states for its sides, in a merged range or not.</summary>
        private CellBorders Sides(CellRef cell)
        {
            CellBorders own = _layer._borders.At(cell);
            return _layer._merges.Covering(cell.Row1, cell.Col1) is CellRange merge ? OnTheRim(own, cell, merge) : own;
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

        /// <summary>One line. One in the system's background lies under all others: it cuts into none that it meets.</summary>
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
                paint.IsBackground ? _background : into,
                track,
                side => (from - Past(stroke, side, begin), to + Past(stroke, side, end)),
                Ink(paint));
        }

        /// <summary>§5.5: every line is black on a sheet in black and white, but one in the system's background.</summary>
        private uint Ink(BorderPaint paint) => (_layer._isBlack && !paint.IsBackground ? Rgba.Black : paint.Color).Value;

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
            Stroke(isDouble ? BorderStyle.Thick : paint.Style).Draw(_diagonals, track, Whole, Ink(paint));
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

        /// <summary>Tells §7 about the edge above one of the page's rows.</summary>
        private void TellHorizontal(int row, int column, bool painted)
        {
            foreach (int lower in EdgesBefore(_frame.Rows, _rows, row))
            {
                _winners.Horizontal(lower, _columns[column].Index, _x[column], _x[column + 1], _y[row], painted);
            }
        }

        /// <summary>The same for the edge to the left of one of its columns.</summary>
        private void TellVertical(int row, int edge, bool painted)
        {
            if (row == _rows.Count)
            {
                return;
            }

            foreach (int right in EdgesBefore(_frame.Columns, _columns, edge).Where(right => !UnderText(row, right)))
            {
                _winners.Vertical(_rows[row].Index, right, _y[row], _y[row + 1], _x[edge], painted);
            }
        }

        /// <summary>
        /// The sheet's own edges, by the entry after each, that lie before one of the page's entries: more than one
        /// where the entries between are hidden, and those at the end of the repeated band and at the beginning of the
        /// page's own where the two meet.
        /// </summary>
        private static IEnumerable<int> EdgesBefore(PageAxis axis, IReadOnlyList<PageEntry> entries, int at)
        {
            int band = at < entries.Count ? entries[at].Band : axis.Bands.Count - 1;
            int before = at > 0 ? entries[at - 1].Band : band;
            int first = at > 0 ? entries[at - 1].Index + 1 : axis.Bands[band].First;
            int last = at < entries.Count ? entries[at].Index : axis.Bands[band].Last + 1;
            if (before == band)
            {
                return Enumerable.Range(first, last - first + 1);
            }

            int seam = axis.Bands[before].Last + 1;
            int own = Math.Max(axis.Bands[band].First, seam + 1);
            return Enumerable.Range(first, seam - first + 1).Concat(Enumerable.Range(own, Math.Max(0, last - own + 1)));
        }

        /// <summary>Where each of the page's columns or rows begins, and the end of the last.</summary>
        private static double[] Edges(IReadOnlyList<PageEntry> entries, double origin, double scale) =>
        [
            .. entries.Select(entry => origin + (entry.OffsetPt * scale)),
            origin + ((entries.Count > 0 ? entries[^1].EndPt : 0.0) * scale),
        ];
    }
}
