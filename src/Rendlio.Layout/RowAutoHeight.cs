using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>What one cell asks of the height of its row, in whole display pixels (FS-03 §3.2 step 3).</summary>
/// <param name="HeightPx">The height of the cell's text.</param>
/// <param name="DescentPx">The part of it below the baseline of the last line.</param>
/// <param name="OnBaseline">
/// Whether the text stands on the row's common baseline: bottom-aligned text does, so a small font beside
/// a large one still leaves room for the large one's descent. Text at the top or in the middle does not.
/// </param>
internal readonly record struct AutoHeightCell(int HeightPx, int DescentPx, bool OnBaseline)
{
    /// <summary>A cell that asks for nothing, not even for a line of its font.</summary>
    internal static AutoHeightCell Nothing => default;

    /// <inheritdoc/>
    public override int GetHashCode() => KeyHash.Of(HeightPx, DescentPx, OnBaseline ? 1 : 0);
}

/// <summary>FS-03 §3.2's per-cell measurement, as <see cref="RowAutoHeight"/> consumes it.</summary>
/// <remarks>
/// An interface because §3.2 runs while the grid is built and §8 per page, after pagination; the seam is
/// also what lets the pagination tests state row heights without a font.
/// </remarks>
internal interface IAutoHeightCells
{
    /// <summary>The same measurement for rows that may not print: the run's report and the document's fonts do not hear of it.</summary>
    public IAutoHeightCells Unreported { get; }

    /// <summary>One line of a font of the workbook, as Excel measures it on the display.</summary>
    /// <param name="fontId">The index into <c>styles.xml</c>'s <c>fonts</c>.</param>
    /// <param name="drawnAt">
    /// A cell that is written in this font, or <see langword="null"/> when none is. Only a font that is used is read out
    /// of its own file where nobody measured it: resolved for an empty cell it would stand in the document's
    /// <c>fonts[]</c> with nothing drawn in it.
    /// </param>
    /// <returns>The line, or <see langword="null"/> from a caller that measures nothing.</returns>
    public ExcelLine? Line(int fontId, ReportLocation? drawnAt);

    /// <summary>The text of one cell that may need more than one line of its font, or turns it.</summary>
    /// <param name="site">
    /// The cell with the row's format and the column's width, and for one that is turned and wraps the height it is laid out in.
    /// </param>
    /// <returns>What it asks for, or <see langword="null"/> when one line of its font is all.</returns>
    public AutoHeightCell? Of(CellSite site);
}

/// <summary>The seam of a caller with no fonts to offer: every row keeps the height §3.1 gave it.</summary>
/// <remarks>The control the grid and pagination tests are taken with; the engine never builds it.</remarks>
internal sealed class NoAutoHeightCells : IAutoHeightCells
{
    /// <summary>The single instance; the type has no state.</summary>
    internal static NoAutoHeightCells Instance { get; } = new();

    /// <inheritdoc/>
    public IAutoHeightCells Unreported => this;

    /// <inheritdoc/>
    public ExcelLine? Line(int fontId, ReportLocation? drawnAt) => null;

    /// <inheritdoc/>
    public AutoHeightCell? Of(CellSite site)
    {
        ArgumentNullException.ThrowIfNull(site);
        return null;
    }
}

/// <summary>
/// FS-03 §3.2: the height of every row whose height the workbook does not fix, fitted to its content the
/// way Excel fits it when it opens the file.
/// </summary>
/// <remarks>
/// <para>
/// <b>A stored height is only kept where <c>@customHeight</c> says so.</b> Excel fits every other row anew
/// on open, larger or smaller, whatever <c>row/@ht</c> says and whichever program wrote the file. So the
/// stored number is not a minimum here either. Only what is turned and wraps is laid out in it first: what has no
/// room there is divided, or becomes hashes.
/// </para>
/// <para>
/// <b>Every column takes part, not only those with text.</b> A row is as high as the tallest font any of its
/// columns is formatted in: the cell's, else the row's, else the column's, else the workbook's default. An
/// empty cell counts, and so does one in a hidden column or in a merged range of one row. What only text can do
/// is ask for more lines, and a merged cell cannot do that. A merged range of several rows asks for nothing at
/// all, and neither does an empty or a merged cell whose format turns its text. A row whose <c>@thickTop</c> or
/// <c>@thickBot</c> is set gets a pixel more for each.
/// </para>
/// <para>
/// <b>A sheet can fix its default height for the rows it lists, too.</b> With
/// <c>sheetFormatPr/@customHeight</c> a listed row that states no height keeps the default one, whatever is
/// in it — unless any row of the sheet states a height: then Excel fits the others.
/// </para>
/// <para>
/// A height is a fact of the sheet and not of the area being printed, so it is computed once per row and
/// from all of the row's cells. A row past the printable height is §6.3 step 4's case.
/// </para>
/// </remarks>
internal sealed class RowAutoHeight
{
    /// <summary>409.5 pt, the highest row Excel makes, in display pixels.</summary>
    internal const int MaxRowPx = 956;

    private readonly Sheet _sheet;
    private readonly StyleTable _styles;
    private readonly MergeIndex _merges;
    private readonly IAutoHeightCells _cells;
    private readonly ErrorDisplay _errors;
    private readonly PrintedGrid _printed;
    private readonly ReportBuilder _report;
    private readonly Dictionary<int, double> _heights = [];
    private readonly Dictionary<int, double> _baselines = [];
    private readonly Dictionary<NumberKey, AutoHeightCell> _lines = [];
    private readonly Dictionary<NumberKey, ReportLocation> _drawnFonts;
    private readonly Dictionary<AutoHeightCell, List<ColumnSpan>> _columnLines = [];
    private readonly bool _defaultFormatIsInUse;
    private readonly bool _listedRowsKeepTheDefault;
    private readonly Lazy<bool> _aRowStatesAnotherHeight;
    private SheetColumnWidths? _columns;
    private int? _lastRowOfWindow;
    private double? _emptyRowPt;

    /// <summary>Binds the pass to one sheet's model, styles, merges and resolved <c>@errors</c>.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="styles">The workbook's style table, for FS-01 §6.2's ladder.</param>
    /// <param name="cells">The font and text measurement.</param>
    /// <param name="errors">The sheet's resolved <c>pageSetup/@errors</c> (§5.5), which an error cell's display reads.</param>
    /// <param name="printed">The workbook's printed grid (§2.2).</param>
    /// <param name="report">The run's accumulator, where <c>F-LAY-row-auto</c> is recorded.</param>
    /// <exception cref="ArgumentNullException">Any argument is <see langword="null"/>.</exception>
    internal RowAutoHeight(
        Sheet sheet,
        StyleTable styles,
        IAutoHeightCells cells,
        ErrorDisplay errors,
        PrintedGrid printed,
        ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(cells);
        ArgumentNullException.ThrowIfNull(printed);
        ArgumentNullException.ThrowIfNull(report);

        _sheet = sheet;
        _styles = styles;
        _merges = new MergeIndex(sheet.Merges);
        _cells = cells;
        _errors = errors;
        _printed = printed;
        _report = report;
        _drawnFonts = DrawnFonts(sheet, styles);

        // The default format has a column left unless styled `col` spans cover the whole sheet. Counted as
        // Excel writes them, without overlaps; one too many only leaves the workbook's own font in play.
        long styled = sheet.Columns.Where(static span => span.StyleXf is not null).Sum(static span => (long)span.Max - span.Min + 1);
        _defaultFormatIsInUse = styled < CellRef.MaxColumn;
        foreach (ColumnSpan span in sheet.Columns)
        {
            if (span.StyleXf is int style && !IsTurned(style))
            {
                AutoHeightCell line = LineOf(style);
                if (!_columnLines.TryGetValue(line, out List<ColumnSpan>? spans))
                {
                    _columnLines.Add(line, spans = []);
                }

                spans.Add(span);
            }
        }

        _listedRowsKeepTheDefault = ListedRowsKeepTheDefault(sheet);
        _aRowStatesAnotherHeight = new Lazy<bool>(() => sheet.Rows.Any(StatesAnotherHeight));
    }

    /// <summary>Whether a listed row that states no height keeps the sheet's default one, whatever is in it.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <returns><see langword="true"/> under <c>sheetFormatPr/@customHeight</c>, unless a row states a height.</returns>
    internal static bool ListedRowsKeepTheDefault(Sheet sheet) =>
        sheet.Format.CustomHeight && !sheet.Rows.Any(static row => row.HeightPt is not null);

    /// <summary>Applies the sheet's §3.2 heights to one area's grid.</summary>
    /// <param name="grid">The grid <see cref="SheetGridBuilder.Build"/> produced for the area.</param>
    /// <param name="range">The range it describes; it locates the report entries and bounds no cell that is measured.</param>
    /// <param name="records">Whether the fitted rows are recorded: not where they are only measured and do not print.</param>
    /// <returns>
    /// The grid with every fitted row's height and <see cref="RowMetric.AutoGrown"/> set where they differ
    /// from §3.1's; the same instance when none does.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="grid"/> is <see langword="null"/>.</exception>
    internal SheetGrid Grow(SheetGrid grid, CellRange range, bool records = true)
    {
        ArgumentNullException.ThrowIfNull(grid);

        if (_cells.Line(_styles.Resolve(StyleTable.DefaultStyleIndex).FontId, ReportLocation.ForSheet(_sheet.Name)) is null)
        {
            return grid;
        }

        List<RowMetric>? fitted = null;

        // Sheet.Rows is sparse and ascending (FS-01 §4.1), and so are the grid's rows: one forward cursor.
        int cursor = 0;
        for (int index = 0; index < grid.Rows.Count; index++)
        {
            RowMetric metric = grid.Rows[index];
            while (cursor < _sheet.Rows.Count && _sheet.Rows[cursor].Index1 < metric.Index)
            {
                cursor++;
            }

            Row? entry = cursor < _sheet.Rows.Count && _sheet.Rows[cursor].Index1 == metric.Index
                ? _sheet.Rows[cursor]
                : null;

            // Hidden is read off the metric, because @zeroHeight hides a row that has no entry at all.
            if (metric.Hidden || (entry is null ? _sheet.Format.CustomHeight : KeepsItsHeight(entry)))
            {
                continue;
            }

            double heightPt = entry is null ? EmptyRowPt() : HeightPt(entry, grid);
            if (Math.Abs(heightPt - metric.HeightPt) <= LayoutConstants.Eps)
            {
                continue;
            }

            fitted ??= [.. grid.Rows];
            fitted[index] = metric with { HeightPt = heightPt, AutoGrown = true };

            // A row the file says nothing about has made no decision to report.
            if (records && entry is not null)
            {
                _report.Add(Features.F_LAY_RowAuto, FeatureStatus.Rendered, RowAt(range, metric.Index));
            }
        }

        return fitted is null ? grid : grid with { Rows = fitted };
    }

    /// <summary>Whether the workbook fixes the height of a row it lists.</summary>
    private bool KeepsItsHeight(Row entry) =>
        entry is { CustomHeight: true, HeightPt: not null } || (_listedRowsKeepTheDefault && entry.HeightPt is null);

    /// <summary>§8.3: how high above the foot of a row a text of one line stands that is aligned with the bottom.</summary>
    /// <param name="index">The row.</param>
    /// <param name="grid">The area's grid at 100 %.</param>
    /// <returns>The height in points.</returns>
    /// <remarks>
    /// Every cell of the row takes part that stands on that line, an empty one as well, whether or not the file fixes the
    /// row's height. What is turned, set at the top or in the middle does not, and neither does a range merged over
    /// several rows (measured).
    /// </remarks>
    internal double BaselinePt(int index, SheetGrid grid)
    {
        ArgumentNullException.ThrowIfNull(grid);

        if (!_baselines.TryGetValue(index, out double baselinePt))
        {
            baselinePt = _printed.BaselinePt(DescentPx(RowAt(index), grid));
            _baselines.Add(index, baselinePt);
        }

        return baselinePt;
    }

    private int DescentPx(Row? entry, SheetGrid grid)
    {
        Tallest row = default;
        foreach (Cell cell in entry?.Cells ?? [])
        {
            int style = StyleTable.StyleIndexFor(cell, entry!, _sheet.Columns);
            CellFormat format = _styles.Resolve(style);
            CellRange? merge = _merges.Covering(cell.Ref.Row1, cell.Ref.Col1);
            if (format.Alignment.TextRotation != 0 || (merge is CellRange range && range.From.Row1 != range.To.Row1))
            {
                continue;
            }

            AutoHeightCell? asked = merge is null && RunsOf(cell) is not null ? Measured(entry!, cell, format, grid) : null;
            row.Add(asked ?? LineOf(style));
            if (asked is not null && !CellContentLayout.WrapApplies(format.Alignment))
            {
                row.Add(LineOf(style));
            }
        }

        AddRest(ref row, entry);
        return AtLeastDefault(row).DescentPx;
    }

    private Row? RowAt(int index)
    {
        int low = 0;
        int high = _sheet.Rows.Count;
        while (low < high)
        {
            int middle = low + ((high - low) / 2);
            if (_sheet.Rows[middle].Index1 < index)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low < _sheet.Rows.Count && _sheet.Rows[low].Index1 == index ? _sheet.Rows[low] : null;
    }

    /// <summary>The runs of a cell's text that state a font of their own, or <see langword="null"/> where it has none.</summary>
    private static IReadOnlyList<RichRun>? RunsOf(Cell cell) =>
        cell.Value is CellValue.Text { Value.Runs: not ([{ Props: null }] or []) } text ? text.Value.Runs : null;

    /// <summary>The height of a row with no <c>row</c> element, under the sheet's column formats.</summary>
    /// <returns>The height in points.</returns>
    private double EmptyRowPt() => _emptyRowPt ??= _printed.FittedRowHeightPt(EmptyRowPx());

    private int EmptyRowPx()
    {
        Tallest row = default;
        AddColumns(ref row, []);
        return Math.Min(MaxRowPx, AtLeastDefault(row).HeightPx);
    }

    /// <summary>The height one row that the file lists is fitted to.</summary>
    /// <param name="entry">The row; not one that the file fixes.</param>
    /// <param name="grid">A grid of the sheet at 100 %, of any range.</param>
    /// <returns>The height in points.</returns>
    internal double HeightPt(Row entry, SheetGrid grid)
    {
        // Once per sheet, however many of its areas contain the row: the areas of one sheet cannot
        // disagree about how tall one `row` element is.
        if (!_heights.TryGetValue(entry.Index1, out double heightPt))
        {
            bool isSaved = entry.Cells.Any(static cell => cell.SavedValue is not null) && entry.Index1 <= LastRowOfWindow(grid);
            heightPt = Fit(entry, grid, isSaved).HeightPt;
            _heights.Add(entry.Index1, heightPt);
        }

        return heightPt;
    }

    /// <summary>The last row that Excel fits before it calculates, to what the file holds for its cells.</summary>
    private int LastRowOfWindow(SheetGrid grid)
    {
        if (_lastRowOfWindow is not int last)
        {
            // The window shows rows that do not print as well, so this pass reports nothing. A row that prints is fitted again.
            var unreported = new RowAutoHeight(_sheet, _styles, _cells.Unreported, _errors, _printed, _report);
            _lastRowOfWindow = last = new FirstWindow(
                _sheet,
                _printed.DisplayLinePx,
                unreported.EmptyRowPx(),
                entry => KeepsItsHeight(entry) ? null : unreported.Fit(entry, grid, isSaved: true).DisplayPx).LastRow;
        }

        return last;
    }

    private FittedRow Fit(Row entry, SheetGrid grid, bool isSaved)
    {
        Tallest row = default;
        List<(Cell Cell, int Style)>? inLines = null;
        foreach (Cell one in entry.Cells)
        {
            Cell cell = isSaved && one.SavedValue is { } saved ? one with { Value = saved } : one;
            int style = StyleTable.StyleIndexFor(cell, entry, _sheet.Columns);
            CellRange? merge = _merges.Covering(cell.Ref.Row1, cell.Ref.Col1);

            // What a turned cell asks for is the box round its text, so an empty one asks for nothing. A merged range of
            // one row asks for a line whatever it holds, a turned one again for nothing, and so does one of several rows.
            if (merge is { } range && range.From.Row1 < range.To.Row1)
            {
                continue;
            }

            // Only text is divided into lines, and only what is turned stands higher than a line of its font.
            CellFormat format = _styles.Resolve(style);
            bool turned = IsTurned(style);
            IReadOnlyList<RichRun>? runs = RunsOf(cell);
            bool divided = runs is not null || (cell.Value is CellValue.Text && CellContentLayout.WrapApplies(format.Alignment));
            if (merge is null && CellContentLayout.TurnsIntoLines(format.Alignment, cell.Value) && !(format.CheckBox && cell.Value is CellValue.Boolean))
            {
                // That is laid out in the height the row stores.
                (inLines ??= []).Add((cell, style));
                continue;
            }

            AutoHeightCell? asked = (turned || divided) && cell.Value is not CellValue.Blank && merge is null
                ? Measured(entry, cell, format, grid)
                : null;
            if (asked is AutoHeightCell text)
            {
                row.Add(text);
            }

            // A text that wraps is as high as its parts, also in a cell of a larger font; any other counts beside a line of that
            // font (measured).
            if (turned
                ? merge is null && cell.Value is not CellValue.Blank
                : asked is null || !CellContentLayout.WrapApplies(format.Alignment))
            {
                row.Add(LineOf(style));
            }
        }

        AddRest(ref row, entry);
        return inLines is null ? new FittedRow(HeightPt(row, entry), HeightPx(row, entry)) : FitTurned(entry, grid, row, inLines);
    }

    /// <summary>Adds what is turned or stacked and wraps, which is laid out in the height the row stores first (measured).</summary>
    /// <param name="entry">The row.</param>
    /// <param name="grid">The area's grid at 100 %.</param>
    /// <param name="row">What the rest of the row asks for.</param>
    /// <param name="cells">The turned cells.</param>
    private FittedRow FitTurned(Row entry, SheetGrid grid, Tallest row, List<(Cell Cell, int Style)> cells)
    {
        double storedPt = entry.HeightPt is double stored ? _printed.RowHeightPt(GridMath.ClampStoredHeight(stored)) : 0.0;

        // A text at a right angle or in a stack has all the height it asks for where its own row states none and any other
        // does, an empty one too.
        double uprightPt = !StatesAnotherHeight(entry) && _aRowStatesAnotherHeight.Value ? _printed.FittedRowHeightPt(MaxRowPx) : storedPt;
        bool keeps = false;
        foreach ((Cell cell, int style) in cells)
        {
            bool slanted = IsSlanted(style);
            if (Measured(entry, cell, _styles.Resolve(style), grid, slanted ? storedPt : uprightPt) is AutoHeightCell text && text != AutoHeightCell.Nothing)
            {
                row.Add(text);
                if (slanted)
                {
                    row.Add(LineOf(style));
                }
            }
            else if (slanted)
            {
                // What has no room at a slant asks for nothing, and the row stays as high as it is stored.
                keeps = true;
            }
        }

        return new FittedRow(
            Math.Max(HeightPt(row, entry), keeps ? storedPt : 0.0),
            Math.Max(HeightPx(row, entry), keeps ? FirstWindow.RowPx(entry.HeightPt ?? 0.0) : 0));
    }

    private double HeightPt(Tallest row, Row entry) => _printed.FittedRowHeightPt(HeightPx(row, entry));

    private int HeightPx(Tallest row, Row entry) => Math.Min(MaxRowPx, AtLeastDefault(row).HeightPx + entry.ThickEdges);

    /// <summary>Whether a row stores a height other than the one its sheet gives every row.</summary>
    private bool StatesAnotherHeight(Row row) =>
        row.HeightPt is double own && !(_sheet.Format.DefaultRowHeightPt is double usual && Math.Abs(own - usual) <= LayoutConstants.Eps);

    private AutoHeightCell? Measured(Row entry, Cell cell, CellFormat format, SheetGrid grid, double? roomPt = null)
    {
        _columns ??= new SheetColumnWidths(_sheet, _printed);
        ColMetric column = _columns.At(cell.Ref.Col1);

        // A level text that is centred across columns is divided in the width of all of them (§8.2, measured). Any other site is
        // one column wide, which makes the measurement a property of the cell and not of the area that asked.
        int last = format.Alignment is { Horizontal: HorizontalAlignment.CenterContinuous, TextRotation: 0 }
            && CellContentLayout.WrapApplies(format.Alignment)
            && column.WidthPt > 0.0
            ? CenterContinuousRuns.LastColumn(
                _sheet, _styles, entry, cell, entry.Cells[^1].Ref.Col1, _merges, other => _columns.At(other).WidthPt <= 0.0)
            : column.Index;
        return _cells.Of(new CellSite(
            _sheet,
            entry,
            cell,
            format,
            column.WidthPt,
            roomPt ?? grid.DefaultRowHeightPt,
            column.Index,
            last,
            grid with
            {
                Cols = [.. Enumerable.Range(column.Index, last - column.Index + 1).Select(_columns.At)],
                Rows = [new RowMetric(entry.Index1, grid.DefaultRowHeightPt, Hidden: false, AutoGrown: false)],
            },
            _merges,
            _errors));
    }

    /// <summary>Adds the formats of what a row has no cell for: its own, or its columns'.</summary>
    private void AddRest(ref Tallest row, Row? entry)
    {
        if (entry is not { CustomFormat: true })
        {
            AddColumns(ref row, entry?.Cells ?? []);
        }
        else if (!IsTurned(entry.StyleXf))
        {
            row.Add(LineOf(entry.StyleXf));
        }
    }

    /// <summary>Adds the formats of the columns a row has no cell in.</summary>
    /// <param name="row">The row so far.</param>
    /// <param name="cells">The row's cells, ascending.</param>
    private void AddColumns(ref Tallest row, IReadOnlyList<Cell> cells)
    {
        if (_defaultFormatIsInUse)
        {
            row.Add(LineOf(StyleTable.DefaultStyleIndex));
        }

        // By line and not by column: a sheet may format thousands of columns, in a handful of fonts.
        foreach ((AutoHeightCell line, List<ColumnSpan> spans) in _columnLines)
        {
            if (row.Holds(line))
            {
                continue;
            }

            foreach (ColumnSpan span in spans)
            {
                if (FirstFrom(cells, span.Max + 1) - FirstFrom(cells, span.Min) <= span.Max - span.Min)
                {
                    row.Add(line);
                    break;
                }
            }
        }
    }

    /// <summary>The index of the first cell at or after a column; the cells are ascending (FS-01 §4.1).</summary>
    private static int FirstFrom(IReadOnlyList<Cell> cells, int column)
    {
        int low = 0;
        int high = cells.Count;
        while (low < high)
        {
            int middle = low + ((high - low) / 2);
            if (cells[middle].Ref.Col1 < column)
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

    /// <summary>The fonts something is written in, and the workbook's own, which the grid is made of.</summary>
    private static Dictionary<NumberKey, ReportLocation> DrawnFonts(Sheet sheet, StyleTable styles)
    {
        HashSet<NumberKey> seen = [StyleTable.DefaultStyleIndex];
        var fonts = new Dictionary<NumberKey, ReportLocation>
        {
            [styles.Resolve(StyleTable.DefaultStyleIndex).FontId] = ReportLocation.ForSheet(sheet.Name),
        };
        foreach (Row row in sheet.Rows)
        {
            foreach (Cell cell in row.Cells)
            {
                int style = cell.Value is CellValue.Blank ? StyleTable.DefaultStyleIndex : StyleTable.StyleIndexFor(cell, row, sheet.Columns);
                if (seen.Add(style))
                {
                    fonts.TryAdd(styles.Resolve(style).FontId, ReportLocation.ForCell(sheet.Name, cell.Ref.ToA1()));
                }
            }
        }

        return fonts;
    }

    /// <summary>One line of a format's font, on the row's baseline where the format puts its text there.</summary>
    private AutoHeightCell LineOf(int style)
    {
        if (!_lines.TryGetValue(style, out AutoHeightCell line))
        {
            CellFormat format = _styles.Resolve(style);
            ExcelLine font = _cells.Line(format.FontId, _drawnFonts.GetValueOrDefault(format.FontId)) ?? default;
            line = new AutoHeightCell(font.HeightPx, font.DescentPx, format.Alignment.Vertical == VerticalAlignment.Bottom);
            _lines.Add(style, line);
        }

        return line;
    }

    /// <summary>Whether a format turns its text: to an angle, or into a stack.</summary>
    private bool IsTurned(int style) => _styles.Resolve(style).Alignment.TextRotation != 0;

    private bool IsSlanted(int style) => CellContentLayout.IsSlanted(_styles.Resolve(style).Alignment);

    /// <summary>A row nothing asks a height for keeps the one of the default format.</summary>
    private Tallest AtLeastDefault(Tallest row)
    {
        if (row.HeightPx == 0)
        {
            row.Add(LineOf(StyleTable.DefaultStyleIndex));
        }

        return row;
    }

    private ReportLocation RowAt(CellRange range, int row) =>
        ReportLocation.ForCell(
            _sheet.Name,
            $"{new CellRef(row, range.From.Col1).ToA1()}:{new CellRef(row, range.To.Col1).ToA1()}");

    /// <summary>The height of a row that fits itself, in points on paper and in pixels of the display.</summary>
    private readonly record struct FittedRow(double HeightPt, int DisplayPx);

    /// <summary>The running maximum: the highest ascent and the deepest descent on the baseline, and the rest.</summary>
    private struct Tallest
    {
        private int _above;
        private int _below;
        private int _free;

        internal readonly int HeightPx => Math.Max(_above + _below, _free);

        /// <summary>The deepest descent on the baseline.</summary>
        internal readonly int DescentPx => _below;

        /// <summary>Whether a cell would leave the row as high as it is.</summary>
        internal readonly bool Holds(AutoHeightCell cell) => cell.OnBaseline
            ? cell.HeightPx - cell.DescentPx <= _above && cell.DescentPx <= _below
            : cell.HeightPx <= _free;

        internal void Add(AutoHeightCell cell)
        {
            if (cell.OnBaseline)
            {
                _above = Math.Max(_above, cell.HeightPx - cell.DescentPx);
                _below = Math.Max(_below, cell.DescentPx);
            }
            else
            {
                _free = Math.Max(_free, cell.HeightPx);
            }
        }
    }
}
