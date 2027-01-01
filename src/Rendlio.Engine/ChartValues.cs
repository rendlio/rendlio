using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Rendlio.Charts;
using Rendlio.Model;
using Rendlio.NumberFormats;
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
/// <para>What Excel 16.0.20625 writes into the copy (2026-12-30): cells of hidden rows and columns are left out
/// and the others move up, and so is the total row of a table; an empty cell is a point that is not there;
/// among values a text and every error but <c>#N/A</c> is 0; categories are numbers where every cell is one, and
/// texts as they stand in the cells where one is not.</para>
/// </remarks>
internal static class ChartValues
{
    /// <summary>The charts with their points taken from the cells.</summary>
    /// <param name="charts">The charts by the name of their part.</param>
    /// <param name="workbook">The calculated workbook.</param>
    /// <param name="styles">Its styles, for the formats of the numbers.</param>
    /// <param name="regional">The run's regional settings, for the formats that take their form from them.</param>
    /// <param name="governor">The run's governor, asked before each reference: one can be a million cells.</param>
    /// <returns>The same charts, those that read nothing from cells unchanged.</returns>
    internal static IReadOnlyDictionary<string, ChartSpace> FromCells(
        IReadOnlyDictionary<string, ChartSpace> charts,
        WorkbookModel workbook,
        StyleTable styles,
        RegionalComposition? regional,
        ResourceGovernor governor)
    {
        var sheets = new Dictionary<string, SheetCells?>(StringComparer.OrdinalIgnoreCase);
        return charts.ToDictionary(
            static chart => chart.Key,
            chart => chart.Value.IsOfPivotTable
                ? chart.Value
                : new ChartCells(sheets, chart.Value.PlotsVisibleOnly, workbook, styles, regional, governor).Fill(chart.Value),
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

    private sealed class ChartCells(
        Dictionary<string, SheetCells?> sheets,
        bool visibleOnly,
        WorkbookModel workbook,
        StyleTable styles,
        RegionalComposition? regional,
        ResourceGovernor governor)
    {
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
            Name = Text(series.NameReference) ?? series.Name,
            Categories = Points(series.Categories, areCategories: true),
            Values = Points(series.Values, areCategories: false),
            XValues = Points(series.XValues, areCategories: true),
            YValues = Points(series.YValues, areCategories: false),
        };

        private ChartTitle? Title(ChartTitle? title) =>
            title is not null && Text(title.Reference) is { } text
                ? title with { Runs = [title.Runs is [var run, ..] ? run with { Text = text } : new ChartTextRun(text, null) { HasParagraphDefaults = true }] }
                : title;

        /// <summary>What stands in the first cell of a reference, for a name or a title.</summary>
        private string? Text(string? reference) =>
            TryRead(reference, out IReadOnlyList<NameArea>? areas)
                && On(areas[0].Sheet)?.At(areas[0].Range.From) is { } cell
                    ? TextOf(cell.Value)
                    : null;

        private DataRef? Points(DataRef? data, bool areCategories)
        {
            if (data is null
                || !TryRead(data.Reference, out IReadOnlyList<NameArea>? areas)
                || areas.Sum(static area => Count(area.Range)) > CellRef.MaxRow
                || areas.Any(area => On(area.Sheet) is null))
            {
                return data;
            }

            governor.Checkpoint(PipelineStage.Recalc);
            bool leavesTotals = visibleOnly && areas.Count == 1;
            List<Cell?> cells = [];
            foreach (NameArea area in areas)
            {
                SheetCells sheet = On(area.Sheet)!;
                CellRange range = data.MultiLevel ? Leaves(area.Range) : area.Range;
                cells.AddRange(Shown(sheet, leavesTotals ? sheet.WithoutTotals(range) : range));
            }

            bool isNumeric = areCategories
                ? !data.MultiLevel && cells.All(static cell => cell?.Value is null or ModelValue.Blank or ModelValue.Number)
                : data.IsNumeric;

            string? format = isNumeric ? FormatOf(cells.Find(static cell => cell is not null)) : null;
            List<CachePoint> points = [];
            for (int i = 0; i < cells.Count; i++)
            {
                if (cells[i] is not { Value: not ModelValue.Blank } cell)
                {
                    continue;
                }

                string? own = isNumeric ? FormatOf(cell) : null;
                points.Add(isNumeric
                    ? new CachePoint(i, NumberOf(cell.Value), null, own == format ? null : own)
                    : new CachePoint(i, null, TextOf(cell.Value), null));
            }

            return data with
            {
                HasCache = true,
                IsNumeric = isNumeric,
                PtCount = cells.Count,
                FormatCode = format,
                Points = points,
            };
        }

        private IEnumerable<Cell?> Shown(SheetCells sheet, CellRange range)
        {
            int[] columns = [.. Enumerable.Range(range.From.Col1, range.To.Col1 - range.From.Col1 + 1)
                .Where(column => !visibleOnly || !sheet.IsHiddenColumn(column))];
            for (int row = range.From.Row1; row <= range.To.Row1; row++)
            {
                if (visibleOnly && sheet.IsHiddenRow(row))
                {
                    continue;
                }

                foreach (int column in columns)
                {
                    yield return sheet.At(new CellRef(row, column));
                }
            }
        }

        /// <summary>
        /// Of several levels of categories the one next to the axis is drawn: the last column of a list that
        /// goes down, and the last row of one that goes across.
        /// </summary>
        private static CellRange Leaves(CellRange range) =>
            range.To.Row1 - range.From.Row1 >= range.To.Col1 - range.From.Col1
                ? new CellRange(new CellRef(range.From.Row1, range.To.Col1), range.To)
                : new CellRange(new CellRef(range.To.Row1, range.From.Col1), range.To);

        private static long Count(CellRange range) =>
            (long)(range.To.Row1 - range.From.Row1 + 1) * (range.To.Col1 - range.From.Col1 + 1);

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

        private static string? TextOf(ModelValue value) => value switch
        {
            ModelValue.Text text => string.Concat(text.Value.Runs.Select(static run => run.Text)),
            ModelValue.Number number => number.Value.ToString("R", CultureInfo.InvariantCulture),
            ModelValue.Boolean truth => truth.Value ? "TRUE" : "FALSE",
            ModelValue.Error error => CellErrorLiterals.Of(error.Value),
            _ => null,
        };

        private string FormatOf(Cell? cell)
        {
            int id = cell?.XfIndex is { } index && index >= 0 && index < styles.CellFormats.Count
                ? styles.CellFormats[index].NumberFormatId
                : 0;
            return BuiltInFormatCodes.Resolve(styles.NumberFormats, id, regional).Code;
        }
    }
}
