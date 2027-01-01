using System.Diagnostics.CodeAnalysis;
using Rendlio.Charts;
using Rendlio.Model;
using Rendlio.Ooxml;
using ModelValue = Rendlio.Model.CellValue;

namespace Rendlio.Engine;

/// <summary>
/// The points of the charts of a workbook whose formulas were calculated (FS-11 §3.6).
/// </summary>
/// <remarks>
/// <para>A chart holds a copy of the cells it was drawn from, and FS-05 §2 plots that copy. It is as old as the
/// saved results, and a program that writes a workbook leaves it out as well. So it is made again from the
/// cells. A reference that is no plain range, a name for one, keeps the copy it has, and so does a chart of
/// a pivot table: its points are the table's, and nothing calculates those.</para>
/// <para>What Excel 16.0.20625 writes into the copy (2026-12-30 and 31): cells of hidden rows and columns are
/// left out and the others move up, and so is the total row of a table; an empty cell is a point that is not
/// there; among values a text and every error but <c>#N/A</c> is 0; categories are numbers where every cell is
/// one, and texts where one is not. Such a text, a title and the name of a series are what the cell shows:
/// <c>Jan 2026</c>, not <c>46023</c>. Categories in several columns and rows are names of several levels, one
/// to a column beside values that go down and one to a row beside values that go across. The last of them is
/// the innermost, which is the one that is drawn (FS-05 §2).</para>
/// </remarks>
internal static class ChartValues
{
    /// <summary>The charts with their points taken from the cells.</summary>
    /// <param name="charts">The charts by the name of their part.</param>
    /// <param name="workbook">The calculated workbook.</param>
    /// <param name="texts">What its cells show.</param>
    /// <param name="governor">The run's governor, asked before each reference: one can be a million cells.</param>
    /// <returns>The same charts, those that read nothing from cells unchanged.</returns>
    internal static IReadOnlyDictionary<string, ChartSpace> FromCells(
        IReadOnlyDictionary<string, ChartSpace> charts,
        WorkbookModel workbook,
        CellTexts texts,
        ResourceGovernor governor)
    {
        var sheets = new Dictionary<string, SheetCells?>(StringComparer.OrdinalIgnoreCase);
        return charts.ToDictionary(
            static chart => chart.Key,
            chart => chart.Value.IsOfPivotTable
                ? chart.Value
                : new ChartCells(sheets, chart.Value.PlotsVisibleOnly, workbook, texts, governor).Fill(chart.Value),
            StringComparer.Ordinal);
    }

    /// <summary>The cells of one sheet by their place, and which of its rows and columns are hidden.</summary>
    private sealed class SheetCells(Sheet sheet)
    {
        private readonly Dictionary<CellRef, Cell> _cells =
            sheet.Rows.SelectMany(static row => row.Cells).ToDictionary(static cell => cell.Ref);

        private readonly HashSet<int> _hiddenRows =
            [.. sheet.Rows.Where(static row => row.Hidden).Select(static row => row.Index1)];

        internal Cell? At(CellRef at) => _cells.GetValueOrDefault(at);

        internal bool IsHiddenRow(int row) => _hiddenRows.Contains(row);

        internal bool IsHiddenColumn(int column) =>
            sheet.Columns.Any(span => span.Hidden && span.Min <= column && column <= span.Max);

        /// <summary>
        /// A range without the total row of a table, if that is its last one, it has others and the table holds
        /// all of it. Excel plots the row where the range goes on below it, is that row alone, or stands beside
        /// the table.
        /// </summary>
        internal CellRange WithoutTotals(CellRange range) =>
            range.From.Row1 < range.To.Row1 && sheet.Tables.Any(table =>
                table.TotalRow
                && table.Range.To.Row1 == range.To.Row1
                && table.Range.From.Row1 <= range.From.Row1
                && table.Range.From.Col1 <= range.From.Col1
                && range.To.Col1 <= table.Range.To.Col1)
                ? new CellRange(range.From, new CellRef(range.To.Row1 - 1, range.To.Col1))
                : range;
    }

    /// <summary>One range of a reference, without what is hidden.</summary>
    private sealed class Area
    {
        private readonly SheetCells _sheet;
        private readonly int[] _rows;
        private readonly int[] _columns;
        private readonly bool _isBlock;

        internal Area(SheetCells sheet, CellRange range, bool visibleOnly)
        {
            _sheet = sheet;
            _rows = [.. Enumerable.Range(range.From.Row1, (int)RowsOf(range))
                .Where(row => !visibleOnly || !sheet.IsHiddenRow(row))];
            _columns = [.. Enumerable.Range(range.From.Col1, (int)ColumnsOf(range))
                .Where(column => !visibleOnly || !sheet.IsHiddenColumn(column))];
            _isBlock = RowsOf(range) > 1 && ColumnsOf(range) > 1;
        }

        internal static long RowsOf(CellRange range) => range.To.Row1 - range.From.Row1 + 1;

        internal static long ColumnsOf(CellRange range) => range.To.Col1 - range.From.Col1 + 1;

        /// <summary>Every cell, row by row.</summary>
        internal IEnumerable<Cell?> Cells =>
            _rows.SelectMany(row => _columns.Select(column => _sheet.At(new CellRef(row, column))));

        /// <summary>How many names one category has here: one where the range is a single row or column.</summary>
        internal int Levels(bool goAcross) => !_isBlock ? 1 : goAcross ? _rows.Length : _columns.Length;

        /// <summary>The last of the levels: a row for categories that go across, and else a column.</summary>
        internal IEnumerable<Cell?> Innermost(bool goAcross) => goAcross
            ? _columns.Select(column => _sheet.At(new CellRef(_rows[^1], column)))
            : _rows.Select(row => _sheet.At(new CellRef(row, _columns[^1])));
    }

    private sealed class ChartCells(
        Dictionary<string, SheetCells?> sheets,
        bool visibleOnly,
        WorkbookModel workbook,
        CellTexts texts,
        ResourceGovernor governor)
    {
        /// <summary>How many characters of a cell are a title or the name of a series.</summary>
        private const int LongestName = 255;

        /// <summary>And how many are the name of a category.</summary>
        private const int LongestCategory = 256;

        internal ChartSpace Fill(ChartSpace chart) => chart with
        {
            Title = Title(chart.Title),
            PlotArea = chart.PlotArea with
            {
                Plots = [.. chart.PlotArea.Plots.Select(plot => plot with { Series = [.. plot.Series.Select(Series)] })],
                Axes = [.. chart.PlotArea.Axes.Select(axis => axis with { Title = Title(axis.Title) })],
            },
        };

        private ChartSeries Series(ChartSeries series) => series with
        {
            Name = Name(series.NameReference) ?? series.Name,
            Categories = Categories(series.Categories, series.Values),
            Values = Values(series.Values),
            XValues = Categories(series.XValues, series.YValues),
            YValues = Values(series.YValues),
        };

        private ChartTitle? Title(ChartTitle? title) =>
            title is not null && Name(title.Reference) is { } text
                ? title with { Runs = [title.Runs is [var run, ..] ? run with { Text = text } : new ChartTextRun(text, null) { HasParagraphDefaults = true }] }
                : title;

        /// <summary>
        /// What the first cell of a reference shows, for a name or a title, and nothing but an empty text where
        /// that is empty. <see langword="null"/> for a reference that is no cell of this workbook.
        /// </summary>
        private string? Name(string? reference) =>
            TryRead(reference, out IReadOnlyList<NameArea>? areas) && On(areas[0].Sheet) is { } sheet
                ? TextOf(sheet.At(areas[0].Range.From), LongestName)
                : null;

        private DataRef? Values(DataRef? data) =>
            data is null || Areas(data.Reference) is not { } areas ? data
                : data.IsNumeric ? Numbers(data, [.. areas.SelectMany(static area => area.Cells)])
                : Texts(data, [.. areas.SelectMany(static area => area.Cells)], hasLevels: false);

        /// <summary>The categories, whose levels are told apart by the direction of the values beside them.</summary>
        private DataRef? Categories(DataRef? data, DataRef? values)
        {
            if (data is null || Areas(data.Reference) is not { } areas)
            {
                return data;
            }

            bool goAcross = GoesAcross(values?.Reference) ?? GoesAcross(data.Reference) ?? false;
            bool hasLevels = areas.Any(area => area.Levels(goAcross) > 1);
            Cell?[] cells = [.. areas.SelectMany(area => area.Levels(goAcross) > 1 ? area.Innermost(goAcross) : area.Cells)];
            return !hasLevels && cells.All(static cell => cell?.Value is null or ModelValue.Blank or ModelValue.Number)
                ? Numbers(data, cells)
                : Texts(data, cells, hasLevels);
        }

        /// <summary>Whether a list goes across the sheet, or <see langword="null"/> where it is as wide as high.</summary>
        private static bool? GoesAcross(string? reference) =>
            TryRead(reference, out IReadOnlyList<NameArea>? areas)
                && Area.ColumnsOf(areas[0].Range) - Area.RowsOf(areas[0].Range) is not 0 and var more
                    ? more > 0
                    : null;

        private DataRef Numbers(DataRef data, Cell?[] cells)
        {
            string format = texts.FormatOf(Array.Find(cells, static cell => cell is not null));
            List<CachePoint> points = [];
            for (int i = 0; i < cells.Length; i++)
            {
                if (cells[i] is { Value: not ModelValue.Blank } cell)
                {
                    string own = texts.FormatOf(cell);
                    points.Add(new CachePoint(i, NumberOf(cell.Value), null, own == format ? null : own));
                }
            }

            return data with
            {
                HasCache = true,
                IsNumeric = true,
                MultiLevel = false,
                PtCount = cells.Length,
                FormatCode = format,
                Points = points,
            };
        }

        private DataRef Texts(DataRef data, Cell?[] cells, bool hasLevels)
        {
            List<CachePoint> points = [];
            for (int i = 0; i < cells.Length; i++)
            {
                if (TextOf(cells[i], LongestCategory) is { Length: > 0 } text)
                {
                    points.Add(new CachePoint(i, null, text, null));
                }
            }

            return data with
            {
                HasCache = true,
                IsNumeric = false,
                MultiLevel = hasLevels,
                PtCount = cells.Length,
                FormatCode = null,
                Points = points,
            };
        }

        /// <summary>The cells of a reference, or <see langword="null"/> for one whose points stay as they are.</summary>
        private List<Area>? Areas(string? reference)
        {
            if (!TryRead(reference, out IReadOnlyList<NameArea>? named)
                || named.Sum(static area => Area.RowsOf(area.Range) * Area.ColumnsOf(area.Range)) > CellRef.MaxRow)
            {
                return null;
            }

            governor.Checkpoint(PipelineStage.Recalc);
            bool leavesTotals = visibleOnly && named.Count == 1;
            List<Area> areas = [];
            foreach (NameArea area in named)
            {
                if (On(area.Sheet) is not { } sheet)
                {
                    return null;
                }

                areas.Add(new Area(sheet, leavesTotals ? sheet.WithoutTotals(area.Range) : area.Range, visibleOnly));
            }

            return areas;
        }

        private static bool TryRead(string? reference, [NotNullWhen(true)] out IReadOnlyList<NameArea>? areas)
        {
            areas = null;
            string text = reference?.Trim() ?? string.Empty;
            return text.Length > 0
                && DefinedNameGrammar.TryParse(text is ['(', .. var inner, ')'] ? inner : text, out areas)
                && areas.All(static area => area.Kind == NameAreaKind.Rectangle);
        }

        private SheetCells? On(string name)
        {
            if (!sheets.TryGetValue(name, out SheetCells? cells))
            {
                Sheet? sheet = workbook.Sheets.FirstOrDefault(
                    one => string.Equals(one.Name, name, StringComparison.OrdinalIgnoreCase));
                cells = sheet is null ? null : new SheetCells(sheet);
                sheets[name] = cells;
            }

            return cells;
        }

        private static double? NumberOf(ModelValue value) => value switch
        {
            ModelValue.Number number => number.Value,
            ModelValue.Boolean truth => truth.Value ? 1 : 0,
            ModelValue.Error { Value: CellError.NA } => null,
            _ => 0,
        };

        /// <summary>What a cell shows, no more of it than <paramref name="longest"/>, and never half a letter.</summary>
        private string TextOf(Cell? cell, int longest)
        {
            string text = cell is null ? string.Empty : texts.Of(cell);
            return text.Length <= longest
                ? text
                : text[..(char.IsHighSurrogate(text[longest - 1]) ? longest - 1 : longest)];
        }
    }
}
