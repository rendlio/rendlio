using System.Text;
using Rendlio.Charts;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
using ModelValue = Rendlio.Model.CellValue;

namespace Rendlio.Engine;

/// <summary>
/// The points of the charts of a workbook whose formulas were calculated (FS-11 §3.6).
/// </summary>
/// <remarks>
/// <para>A chart holds a copy of the cells it was drawn from, and FS-05 §2 plots that copy. It is as old as the
/// saved results, and a program that writes a workbook leaves it out as well. So it is made again from the
/// cells. The chart of a pivot table keeps the copy it has: its points are the table's, and nothing calculates
/// those.</para>
/// <para>What Excel 16.0.20625 writes into the copy (2026-12-30 and 31): cells of hidden rows and columns are
/// left out and the others move up, and so is the total row of a table; an empty cell is a point that is not
/// there; among values a text and every error but <c>#N/A</c> is 0; categories are numbers where every cell is
/// one, and texts where one is not. Such a text, a title and the name of a series are what the cell shows:
/// <c>Jan 2026</c>, not <c>46023</c>. Categories in several columns and rows are names of several levels, one
/// to a column beside values that go down and one to a row beside values that go across. The last of them is
/// the innermost (FS-05 §2). There are as many of them as the longest series has points. Where they are texts, a
/// column or a row in which no cell shows anything is no level, the last name of any level is the last category, and where
/// there is no name there is no copy (2027-01-02).</para>
/// <para>The cells can be named: <c>[0]!Sales</c>, <c>Data!Sales</c>, <c>Orders[Amount]</c>
/// (<see cref="NamedCells.Follow"/>). Of a name that is not there Excel keeps the copy. Of what is no reference, a
/// name without its sheet or cells that are gone, it keeps the values and the title and drops the categories and the
/// name of the series.</para>
/// <para>Labels that take their text from a list of cells show what each of them shows, one after the other like values,
/// and an empty cell is no label. One that is linked to cells, and a cell within its text, shows what they show with a
/// blank between them, hidden or not (2027-01-01). A part of a table is not followed by any of the three: Excel keeps
/// their copy.</para>
/// </remarks>
internal static class ChartValues
{
    /// <summary>
    /// How many cells the charts of a workbook read, all together: a file of a few kilobytes can name a million of them
    /// a thousand times. A long text counts as several.
    /// </summary>
    private const long MostCells = 4L * CellRef.MaxRow;

    /// <summary>How many levels of names are read round the innermost: one more than a chart draws, which then says so.</summary>
    private const int MostOuterLevels = 33;

    /// <summary>The charts with their points taken from the cells.</summary>
    /// <param name="charts">The charts by the name of their part.</param>
    /// <param name="workbook">The calculated workbook, for the sheets the charts are on.</param>
    /// <param name="cells">Its cells.</param>
    /// <param name="names">Where its names lead.</param>
    /// <param name="texts">What the cells show.</param>
    /// <param name="governor">The run's governor, asked before each reference: one can be a million cells.</param>
    /// <param name="report">The run's report, which names each chart that keeps a copy because its cells are not found.</param>
    /// <returns>The same charts, those that read nothing from cells unchanged.</returns>
    internal static IReadOnlyDictionary<string, ChartSpace> FromCells(
        IReadOnlyDictionary<string, ChartSpace> charts,
        WorkbookModel workbook,
        WorkbookCells cells,
        NamedCells names,
        CellTexts texts,
        ResourceGovernor governor,
        ReportBuilder report)
    {
        ILookup<string, CopyPlace> places = CopyPlace.OfCharts(workbook);
        var allowance = new Allowance(MostCells);
        var filled = new Dictionary<string, ChartSpace>(StringComparer.Ordinal);
        foreach ((string part, ChartSpace chart) in charts)
        {
            Sheet own = places[part].FirstOrDefault()?.Sheet ?? workbook.Sheets[0];
            var one = new ChartCells(own, cells, names, chart.PlotsVisibleOnly, texts, governor, allowance);
            filled[part] = chart.IsOfPivotTable ? one.FillLabels(chart) : one.Fill(chart);
            if (one.KeepsACopy)
            {
                foreach (CopyPlace place in places[part])
                {
                    place.ReportKept(report);
                }
            }
        }

        return filled;
    }

    /// <summary>What the charts of a workbook may still read.</summary>
    private sealed class Allowance(long cells)
    {
        private long _left = cells;

        internal bool Take(long cells)
        {
            bool isLeft = cells <= _left;
            _left -= isLeft ? cells : 0;
            return isLeft;
        }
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

        /// <summary>Every cell, column by column.</summary>
        internal IEnumerable<Cell?> Cells =>
            _columns.SelectMany(column => _rows.Select(row => _sheet.At(new CellRef(row, column))));

        /// <summary>How many names one category has here: one where the range is a single row or column.</summary>
        internal int Levels(bool goAcross) => !_isBlock ? 1 : goAcross ? _rows.Length : _columns.Length;

        /// <summary>One of the levels: a row for categories that go across, and else a column.</summary>
        /// <param name="level">Which one, counted from the last, which is the innermost.</param>
        /// <param name="goAcross">Whether the categories go across.</param>
        /// <returns>A cell for each category, and none of them where there are fewer levels here than in another range.</returns>
        internal IEnumerable<Cell?> Level(int level, bool goAcross) =>
            level > 0 && level >= Levels(goAcross) ? Level(0, goAcross).Select(static _ => (Cell?)null)
            : Levels(goAcross) <= 1 ? Cells
            : goAcross ? _columns.Select(column => _sheet.At(new CellRef(_rows[^(level + 1)], column)))
            : _rows.Select(row => _sheet.At(new CellRef(row, _columns[^(level + 1)])));
    }

    private sealed class ChartCells(
        Sheet own,
        WorkbookCells cells,
        NamedCells names,
        bool visibleOnly,
        CellTexts texts,
        ResourceGovernor governor,
        Allowance allowance)
    {
        /// <summary>How many characters of a cell are a title or the name of a series.</summary>
        private const int LongestName = 255;

        /// <summary>And how many are the name of a category.</summary>
        private const int LongestCategory = 256;

        /// <summary>Whether a reference leads to something that is not followed here, so that its copy stays.</summary>
        internal bool KeepsACopy { get; private set; }

        internal ChartSpace Fill(ChartSpace chart)
        {
            List<ChartPlot> plots = [.. chart.PlotArea.Plots.Select(plot => WithLabels(plot with { Series = [.. plot.Series.Select(Series)] }))];

            // The longest series says how many categories there are, and names beyond that are not drawn.
            int longest = plots.SelectMany(static plot => plot.Series)
                .Select(static one => one.Values is { } values ? values.PtCount ?? values.Points.Count : 0).DefaultIfEmpty().Max();
            return chart with
            {
                Title = Title(chart.Title),
                PlotArea = chart.PlotArea with
                {
                    Plots = longest == 0 ? plots
                        : [.. plots.Select(plot => plot with { Series = [.. plot.Series.Select(one => one with { Categories = Cut(one.Categories, longest) })] })],
                    Axes = [.. chart.PlotArea.Axes.Select(axis => axis with { Title = Title(axis.Title) })],
                },
            };
        }

        private static DataRef? Cut(DataRef? names, int longest) =>
            names is { PtCount: { } count } && count > longest
                ? names with
                {
                    PtCount = longest,
                    Points = Before(names.Points, longest),
                    OuterLevels = [.. names.OuterLevels.Select(level => Before(level, longest))],
                }
                : names;

        private static CachePoint[] Before(IReadOnlyList<CachePoint> points, int longest) =>
            [.. points.Where(point => point.Idx is null || point.Idx < longest)];

        /// <summary>The chart of a pivot table, whose points are the table's, with the cells that its labels name.</summary>
        internal ChartSpace FillLabels(ChartSpace chart) => chart with
        {
            PlotArea = chart.PlotArea with { Plots = [.. chart.PlotArea.Plots.Select(plot => WithLabels(plot with { Series = [.. plot.Series.Select(WithLabels)] }))] },
        };

        private ChartPlot WithLabels(ChartPlot plot) => plot with { Labels = Labels(plot.Labels) };

        private ChartSeries WithLabels(ChartSeries series) => series with { Labels = Labels(series.Labels), LabelRange = LabelRange(series.LabelRange) };

        private DataLabels? Labels(DataLabels? labels) => labels is null ? null : labels with
        {
            Link = Linked(labels.Link),
            Runs = labels.Runs is { } runs && runs.Any(static run => run.Cells is not null)
                ? [.. runs.Select(run => run with { Cells = Linked(run.Cells) })]
                : labels.Runs,
            Points = [.. labels.Points.Select(point => point with { Labels = Labels(point.Labels)! })],
        };

        /// <summary>What the cells show that a label is linked to, or a field of it.</summary>
        private DataRef? Linked(DataRef? cells) =>
            LeadsToCells(cells) && Name(cells!.Reference) is { } text
                ? Shown(cells, [new CachePoint(0, null, text, null)], count: 1)
                : cells;

        /// <summary>The texts that the labels of a series take from a list of cells.</summary>
        private DataRef? LabelRange(DataRef? range)
        {
            if (!LeadsToCells(range))
            {
                return range;
            }

            return Areas(range!.Reference) is { } areas ? Texts(range, [[.. areas.SelectMany(static area => area.Cells)]])
                : Follow(range.Reference) is { Kind: NameTargetKind.Error } ? Shown(range, [], count: 0)
                : range;
        }

        /// <summary>Whether labels follow a reference: it states a sheet, or the workbook of a name, which a part of a table does not.</summary>
        private static bool LeadsToCells(DataRef? cells) => cells?.Reference?.Contains('!') == true;

        private static DataRef Shown(DataRef cells, IReadOnlyList<CachePoint> points, int count) => cells with
        {
            HasCache = true,
            IsNumeric = false,
            MultiLevel = false,
            PtCount = count,
            FormatCode = null,
            Points = points,
        };

        private ChartSeries Series(ChartSeries series) => WithLabels(series) with
        {
            Name = NameOf(series),
            Categories = Categories(series.Categories, series.Values),
            Values = Values(series.Values),
            XValues = Categories(series.XValues, series.YValues),
            YValues = Values(series.YValues),
        };

        private string? NameOf(ChartSeries series)
        {
            NameTarget? target = Follow(series.NameReference);
            if (target?.Kind == NameTargetKind.NoReference)
            {
                return null;
            }

            // Of several cells of which the first is empty Excel makes a name that is written in none of them.
            if (target is { Areas: [var first, ..] }
                && (target.Areas.Count > 1 || first.Range.From != first.Range.To)
                && TextOf(cells.On(first.Sheet)!.At(first.Range.From), LongestName).Length == 0)
            {
                KeepsACopy = true;
                return series.Name;
            }

            return Name(series.NameReference) ?? series.Name;
        }

        private ChartTitle? Title(ChartTitle? title) =>
            title is not null && Name(title.Reference) is { } text
                ? title with { Runs = [title.Runs is [var run, ..] ? run with { Text = text } : new ChartTextRun(text, null) { HasParagraphDefaults = true }] }
                : title;

        /// <summary>
        /// What the cells of a reference show, for a name or a title: mostly one, and else all of them with a blank
        /// between them. <see langword="null"/> for a reference that is no cell of this workbook.
        /// </summary>
        private string? Name(string? reference)
        {
            NameTarget? target = Follow(reference);
            if (target is not { Kind: NameTargetKind.Cells, Areas: var areas })
            {
                // An error is written out, and which one it is is not known here.
                KeepsACopy |= target?.Kind is NameTargetKind.Error or NameTargetKind.ValuesOfCells;
                return null;
            }

            if (!MayRead(areas))
            {
                return null;
            }

            var name = new StringBuilder();
            foreach (NameArea area in areas)
            {
                SheetCells sheet = cells.On(area.Sheet)!;
                foreach (CellRef at in CellsOf(area.Range))
                {
                    if (name.Length > LongestName)
                    {
                        break;
                    }

                    if (TextOf(sheet.At(at), LongestName) is { Length: > 0 } text)
                    {
                        name.Append(name.Length > 0 ? " " : string.Empty).Append(text);
                    }
                }
            }

            return Cut(name.ToString(), LongestName);

            static IEnumerable<CellRef> CellsOf(CellRange range) =>
                Enumerable.Range(range.From.Row1, (int)Area.RowsOf(range)).SelectMany(
                    row => Enumerable.Range(range.From.Col1, (int)Area.ColumnsOf(range)).Select(column => new CellRef(row, column)));
        }

        private DataRef? Values(DataRef? data)
        {
            if (data is null || Areas(data.Reference) is not { } areas)
            {
                // A name whose formula gives an error is one point, and its value is 1.
                return data is not null && Follow(data.Reference) is { Kind: NameTargetKind.Error }
                    ? data with { HasCache = true, IsNumeric = true, MultiLevel = false, PtCount = 1, FormatCode = null, Points = [new CachePoint(0, 1, null, null)], OuterLevels = [] }
                    : data;
            }

            return data.IsNumeric ? Numbers(data, [.. areas.SelectMany(static area => area.Cells)])
                : Texts(data, [[.. areas.SelectMany(static area => area.Cells)]]);
        }

        /// <summary>The categories, whose levels are told apart by the direction of the values beside them.</summary>
        private DataRef? Categories(DataRef? data, DataRef? values)
        {
            if (data is null || Areas(data.Reference) is not { } areas)
            {
                return Follow(data?.Reference)?.Kind switch
                {
                    NameTargetKind.NoReference => null,
                    NameTargetKind.Error => Texts(data!, [[null]]),
                    _ => data,
                };
            }

            bool goAcross = GoesAcross(values?.Reference) ?? GoesAcross(data.Reference) ?? false;
            if (areas.TrueForAll(area => area.Levels(goAcross) <= 1)
                && LevelOf(0) is var only
                && Array.TrueForAll(only, static cell => cell?.Value is null or ModelValue.Blank or ModelValue.Number))
            {
                return Numbers(data, only);
            }

            // Of texts Excel writes no level in which nothing is named, no category after the last that a level names, and no
            // copy at all where there is no name.
            var named = new SortedSet<int>(areas
                .SelectMany(area => Enumerable.Range(0, area.Levels(goAcross)).Where(level => area.Level(level, goAcross).Any(IsNamed))));
            Cell?[][] levels = [.. named.Take(MostOuterLevels + 1).Select(LevelOf)];
            if (levels.Length == 0)
            {
                return data with { HasCache = false, IsNumeric = false, MultiLevel = true, PtCount = null, FormatCode = null, Points = [], OuterLevels = [] };
            }

            int count = levels.Max(level => Array.FindLastIndex(level, IsNamed)) + 1;
            return Texts(data, [.. levels.Select(level => level[..count])]);

            Cell?[] LevelOf(int level) => [.. areas.SelectMany(area => area.Level(level, goAcross))];

            bool IsNamed(Cell? cell) => TextOf(cell, LongestCategory).Length > 0;
        }

        /// <summary>Whether a list goes across the sheet, or <see langword="null"/> where it is as wide as high.</summary>
        private bool? GoesAcross(string? reference) =>
            Follow(reference) is { Areas: [var area, ..] }
                && Area.ColumnsOf(area.Range) - Area.RowsOf(area.Range) is not 0 and var more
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
                    points.Add(new CachePoint(i, NumberOf(cell.Value), null, own == format ? null : own)
                    {
                        NotAvailable = cell.Value is ModelValue.Error { Value: CellError.NA },
                    });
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
                OuterLevels = [],
            };
        }

        /// <summary>The same reference with the texts of its cells.</summary>
        /// <param name="data">The reference.</param>
        /// <param name="levels">The cells of each level of names, the innermost first; of a plain list one.</param>
        private DataRef Texts(DataRef data, Cell?[][] levels)
        {
            var found = new CachePoint[levels.Length][];
            for (int level = 0; level < levels.Length; level++)
            {
                if (TextsOf(levels[level]) is not { } points)
                {
                    KeepsACopy = true;
                    return data;
                }

                found[level] = points;
            }

            return data with
            {
                HasCache = true,
                IsNumeric = false,
                MultiLevel = levels.Length > 1,
                PtCount = levels[0].Length,
                FormatCode = null,
                Points = found[0],
                OuterLevels = found[1..],
            };
        }

        /// <summary>What cells show, or <see langword="null"/> where that is more than can still be read.</summary>
        private CachePoint[]? TextsOf(Cell?[] cells)
        {
            List<CachePoint> points = [];
            for (int i = 0; i < cells.Length; i++)
            {
                if (TextOf(cells[i], LongestCategory) is { Length: > 0 } text)
                {
                    if (!allowance.Take(text.Length / 32))
                    {
                        return null;
                    }

                    points.Add(new CachePoint(i, null, text, null));
                }
            }

            return [.. points];
        }

        /// <summary>The cells of a reference, or <see langword="null"/> for one whose points stay as they are.</summary>
        private List<Area>? Areas(string? reference)
        {
            if (Follow(reference) is not { Areas: [_, ..] named } || !MayRead(named))
            {
                return null;
            }

            bool leavesTotals = visibleOnly && named.Count == 1;
            List<Area> areas = [];
            foreach (NameArea area in named)
            {
                SheetCells sheet = cells.On(area.Sheet)!;
                areas.Add(new Area(sheet, leavesTotals ? sheet.WithoutTotals(area.Range) : area.Range, visibleOnly));
            }

            return areas;
        }

        /// <summary>Whether so many cells can still be read. Else their copy stays.</summary>
        private bool MayRead(IReadOnlyList<NameArea> areas)
        {
            bool isLeft = allowance.Take(CountOf(areas));
            KeepsACopy |= !isLeft;
            return isLeft;
        }

        private static long CountOf(IReadOnlyList<NameArea> areas) =>
            areas.Sum(static area => Area.RowsOf(area.Range) * Area.ColumnsOf(area.Range));

        /// <summary>
        /// Where a reference leads, <see langword="null"/> for none. It has areas only where all of them can be read:
        /// whole columns, which Excel ends somewhere below the last cell, are not, and neither are more cells than a
        /// column has.
        /// </summary>
        private NameTarget? Follow(string? reference)
        {
            string text = reference?.Trim() ?? string.Empty;
            text = text.StartsWith('=') ? text[1..] : text;
            text = text is ['(', .. var inner, ')'] ? inner : text;
            if (text.Length == 0)
            {
                return null;
            }

            governor.Checkpoint(PipelineStage.Recalc);
            NameTarget target = names.Follow(text, own);
            bool isRead = target.Kind is not (NameTargetKind.NotTold or NameTargetKind.Value)
                && target.Areas.All(area => area.Kind == NameAreaKind.Rectangle && cells.On(area.Sheet) is not null)
                && CountOf(target.Areas) <= CellRef.MaxRow;
            KeepsACopy |= !isRead;
            return isRead ? target : new NameTarget(NameTargetKind.NotTold, []);
        }

        private static double? NumberOf(ModelValue value) => value switch
        {
            ModelValue.Number number => number.Value,
            ModelValue.Boolean truth => truth.Value ? 1 : 0,
            ModelValue.Error { Value: CellError.NA } => null,
            _ => 0,
        };

        /// <summary>What a cell shows, no more of it than <paramref name="longest"/>, and never half a letter.</summary>
        private string TextOf(Cell? cell, int longest) => cell is null ? string.Empty : Cut(texts.Of(cell), longest);

        private static string Cut(string text, int longest) =>
            text.Length <= longest
                ? text
                : text[..(char.IsHighSurrogate(text[longest - 1]) ? longest - 1 : longest)];
    }
}
