using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>One cell of a row whose value stands at a slant, neither level nor upright.</summary>
/// <param name="Column">Its column.</param>
/// <param name="Angle">The angle in degrees, -89 to 89 and not 0; upwards where it is positive.</param>
/// <param name="Leans">Whether its borders and its fill lean with the text.</param>
/// <param name="Behind">
/// The column whose fill shows where the leaning one leaves its cell free: the first upright cell that this one and those
/// leaning as it does lean away from. 0 where there is none, and where the next one leans the other way (measured).
/// </param>
internal readonly record struct SlantedCell(int Column, int Angle, bool Leans, int Behind = 0)
{
    /// <summary>How far the top of the cell's sides stands to the right of their foot, in the unit of the height.</summary>
    /// <param name="height">The height of the row.</param>
    /// <returns>The distance, below zero where the text runs down; 0 for a cell that does not lean.</returns>
    internal double Shift(double height) => Leans ? TurnedFrame.LeanPt(height, Angle) : 0.0;
}

/// <summary>
/// The cells of one sheet whose values stand at a slant, and which of them lean: Excel turns their borders and their fill
/// with the text (FS-03 §8.6, §9.3).
/// </summary>
/// <remarks>
/// <para>
/// <b>A cell leans when a border is drawn on one of its four edges</b>, by itself, by the cell on the other side or by a
/// conditional format. A fill alone does not make it lean, but where a border does the fill leans too. An empty cell does
/// not lean, one that holds an empty text, TRUE or an error does, and no cell of a merged range (all measured, build
/// 16.0.20625).
/// </para>
/// <para>
/// <b>Hidden rows and columns are passed over</b>, as everywhere where borders meet (§9.3). A value in a hidden row still
/// counts for the edges it opens; one in a hidden column does not.
/// </para>
/// </remarks>
internal sealed class LeaningCells
{
    private readonly SheetBorders _borders;
    private readonly Dictionary<int, SlantedCell[]> _cells;
    private readonly HashSet<int> _asked = [];
    private readonly HiddenLines _hiddenRows;
    private readonly HiddenLines _hiddenColumns;
    private readonly Dictionary<(int Row, int Step), int> _rowBeside = [];
    private readonly Dictionary<(int Column, int Step), int> _columnBeside = [];
    private readonly Dictionary<SheetGrid, double[]> _edges = new(ReferenceEqualityComparer.Instance);

    /// <summary>Finds the cells of one sheet.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="styles">The workbook's style table (FS-01 §6).</param>
    /// <param name="merges">The sheet's merged ranges (§8.9).</param>
    /// <param name="borders">What each cell states for its borders.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal LeaningCells(Sheet sheet, StyleTable styles, MergeIndex merges, SheetBorders borders)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(merges);
        ArgumentNullException.ThrowIfNull(borders);

        _borders = borders;
        bool slants = styles.CellFormats.Any(static format => IsSlanted(format.Alignment));
        _hiddenColumns = slants || borders.HasTables ? HiddenLines.Columns(sheet) : HiddenLines.None;
        _cells = slants ? Slanted(sheet, styles, merges, _hiddenColumns) : [];
        Rows = [.. _cells.Keys.Order()];
        _hiddenRows = _cells.Count > 0 || borders.HasTables ? HiddenLines.Rows(sheet) : HiddenLines.None;
    }

    /// <summary>The rows that have a value at a slant, from the top.</summary>
    internal int[] Rows { get; }

    /// <summary>The values at a slant of one row, from left to right.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The cells; empty for a row without one.</returns>
    internal ReadOnlySpan<SlantedCell> Row(int row)
    {
        if (!_cells.TryGetValue(row, out SlantedCell[]? cells))
        {
            return [];
        }

        if (_asked.Add(row))
        {
            int above = RowBeside(row, -1);
            for (int at = 0; at < cells.Length; at++)
            {
                cells[at] = cells[at] with { Leans = HasBorder(row, cells[at].Column, above) };
            }

            for (int at = 0; at < cells.Length; at++)
            {
                Shine(cells, at, step: -1);
                Shine(cells, cells.Length - 1 - at, step: 1);
            }
        }

        return cells;
    }

    /// <summary>The value at a slant of one cell.</summary>
    /// <param name="row">The row.</param>
    /// <param name="column">The column.</param>
    /// <returns>The cell; <see langword="default"/>, whose angle is 0, where there is none.</returns>
    internal SlantedCell At(int row, int column)
    {
        ReadOnlySpan<SlantedCell> cells = Row(row);
        int at = From(cells, column);
        return at < cells.Length && cells[at].Column == column ? cells[at] : default;
    }

    /// <summary>
    /// How far the top of a leaning cell's right side stands from its foot: this side is the next cell's left one where that
    /// leans too, and has its angle (measured).
    /// </summary>
    /// <param name="row">The row.</param>
    /// <param name="cell">The cell.</param>
    /// <param name="height">The height of the row.</param>
    /// <returns>As <see cref="SlantedCell.Shift"/>.</returns>
    internal double RightShift(int row, SlantedCell cell, double height) =>
        (At(row, ColumnBeside(cell.Column, 1)) is { Leans: true } next ? next : cell).Shift(height);

    /// <summary>The first of the cells of a row that is not to the left of a column.</summary>
    /// <param name="cells">The cells.</param>
    /// <param name="column">The column.</param>
    /// <returns>Its place among them; their number where all are to the left.</returns>
    internal static int From(ReadOnlySpan<SlantedCell> cells, int column)
    {
        int low = 0;
        int high = cells.Length;
        while (low < high)
        {
            int middle = low + ((high - low) / 2);
            if (cells[middle].Column < column)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    /// <summary>The values at a slant that stand beside a band of columns and are near enough to reach into it.</summary>
    /// <param name="row">The row.</param>
    /// <param name="band">The columns.</param>
    /// <param name="grid">The widths of all columns of the sheet, printed or not.</param>
    /// <param name="reaches">
    /// Whether one is near enough: asked with the cell and with how far the band is from its nearer edge, below zero where
    /// the band is on its left.
    /// </param>
    /// <returns>Those cells from left to right, each with the place of its left edge from the band's, in points.</returns>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    internal List<(SlantedCell Cell, double XPt)> Beside(int row, PageBand band, SheetGrid? grid, Func<SlantedCell, double, bool> reaches)
    {
        ArgumentNullException.ThrowIfNull(reaches);

        List<(SlantedCell, double)> beside = [];
        ReadOnlySpan<SlantedCell> cells = Row(row);
        if (grid is null || cells.Length == 0 || (cells[0].Column >= band.First && cells[^1].Column <= band.Last))
        {
            return beside;
        }

        double[] edges = Edges(grid);
        foreach (SlantedCell cell in cells)
        {
            if (band.Contains(cell.Column) || edges[cell.Column + 1] <= edges[cell.Column])
            {
                continue;
            }

            double away = cell.Column < band.First
                ? edges[band.First] - edges[cell.Column + 1]
                : edges[band.Last + 1] - edges[cell.Column];
            if (reaches(cell, away))
            {
                beside.Add((cell, edges[cell.Column] - edges[band.First]));
            }
        }

        return beside;
    }

    /// <summary>Those of them whose sides and fill lean into the band.</summary>
    /// <param name="row">The row.</param>
    /// <param name="band">The columns.</param>
    /// <param name="grid">The widths of all columns.</param>
    /// <param name="heightPt">The height of the row, in the unit of the widths.</param>
    /// <returns>As <see cref="Beside"/>.</returns>
    internal List<(SlantedCell Cell, double XPt)> LeaningInto(int row, PageBand band, SheetGrid? grid, double heightPt) => Beside(
        row,
        band,
        grid,
        (cell, awayPt) => cell.Column < band.First
            ? awayPt < Math.Max(cell.Shift(heightPt), RightShift(row, cell, heightPt))
            : awayPt > Math.Min(cell.Shift(heightPt), RightShift(row, cell, heightPt)));

    /// <summary>The next row of the sheet on either side that is not hidden, in the print area or not.</summary>
    /// <param name="row">The row beside it.</param>
    /// <param name="step">1 for the one below, -1 for the one above.</param>
    /// <returns>The row.</returns>
    internal int RowBeside(int row, int step)
    {
        if (!_rowBeside.TryGetValue((row, step), out int next))
        {
            next = row + step;
            while (next is >= 1 and <= CellRef.MaxRow && _hiddenRows.Contains(next))
            {
                next += step;
            }

            _rowBeside.Add((row, step), next);
        }

        return next;
    }

    /// <summary>The same for a column.</summary>
    /// <param name="column">The column beside it.</param>
    /// <param name="step">1 to the right, -1 to the left.</param>
    /// <returns>The column.</returns>
    internal int ColumnBeside(int column, int step)
    {
        if (!_columnBeside.TryGetValue((column, step), out int next))
        {
            next = column + step;
            while (_hiddenColumns.Contains(next))
            {
                next += step;
            }

            _columnBeside.Add((column, step), next);
        }

        return next;
    }

    private static bool IsSlanted(CellAlignment alignment) => alignment.AngleDegrees is not (null or 0 or 90 or -90);

    private static Dictionary<int, SlantedCell[]> Slanted(Sheet sheet, StyleTable styles, MergeIndex merges, HiddenLines hiddenColumns)
    {
        var ladder = new CellStyleLadder(sheet);
        return sheet.Rows
            .Select(row => (row.Index1, Cells: row.Cells
                .Where(cell => cell.Value is not CellValue.Blank
                    && merges.Covering(cell.Ref.Row1, cell.Ref.Col1) is null
                    && !hiddenColumns.Contains(cell.Ref.Col1))
                .Select(cell => (cell.Ref.Col1, styles.Resolve(ladder.IndexAt(cell.Ref)).Alignment))
                .Where(static cell => IsSlanted(cell.Alignment))
                .Select(static cell => new SlantedCell(cell.Col1, cell.Alignment.AngleDegrees ?? 0, Leans: false))
                .ToArray()))
            .Where(static row => row.Cells.Length > 0)
            .ToDictionary(static row => row.Index1, static row => row.Cells);
    }

    // Which column shows behind one that leans away from the side the step goes to; asked after its neighbour there.
    private void Shine(SlantedCell[] cells, int at, int step)
    {
        SlantedCell cell = cells[at];
        if (!cell.Leans || cell.Angle > 0 == step > 0)
        {
            return;
        }

        int beside = ColumnBeside(cell.Column, step);
        SlantedCell next = at + step >= 0 && at + step < cells.Length ? cells[at + step] : default;
        cells[at] = cell with
        {
            Behind = next.Column != beside || !next.Leans ? Math.Max(0, beside)
                : next.Angle > 0 == cell.Angle > 0 ? next.Behind
                : 0,
        };
    }

    // On any of the four edges, stated by the cell or from the other side.
    private bool HasBorder(int row, int column, int above)
    {
        CellBorders own = _borders.At(new CellRef(row, column));
        return own.Left.IsDrawn
            || own.Right.IsDrawn
            || own.Top.IsDrawn
            || own.Bottom.IsDrawn
            || _borders.At(new CellRef(row, ColumnBeside(column, -1))).Right.IsDrawn
            || _borders.At(new CellRef(row, ColumnBeside(column, 1))).Left.IsDrawn
            || _borders.At(new CellRef(above, column)).Bottom.IsDrawn
            || _borders.At(new CellRef(RowBeside(row, 1), column)).Top.IsDrawn;
    }

    // Where each column of the sheet begins, by its number, and at last where the last one ends.
    private double[] Edges(SheetGrid grid)
    {
        if (!_edges.TryGetValue(grid, out double[]? edges))
        {
            edges = new double[CellRef.MaxColumn + 2];
            for (int column = 1; column <= CellRef.MaxColumn; column++)
            {
                edges[column + 1] = edges[column] + CellContentLayout.ColumnWidth(grid, column);
            }

            _edges.Add(grid, edges);
        }

        return edges;
    }
}
