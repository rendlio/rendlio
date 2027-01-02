using System.Text;
using Rendlio.Charts;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Ooxml;
using Rendlio.Report;
using ModelValue = Rendlio.Model.CellValue;

namespace Rendlio.Engine;

/// <summary>
/// The points, names, titles and formats of the charts of a workbook, taken from its cells (FS-11 §3.6).
/// </summary>
/// <remarks>
/// <para>A chart holds a copy of the cells it was drawn from. Excel never draws that copy: it reads the cells again
/// whenever it opens a workbook, whoever saved it and whether or not it calculates (some four hundred charts,
/// 2027-01-01). openpyxl leaves the copy out, XlsxWriter writes it without the formats of the cells, and in a workbook
/// whose formulas are calculated it is as old as the last results. So it is made again here. The chart of a pivot table
/// keeps the copy it has: its points are the table's. So does one over a formula whose result is not known
/// (<see cref="CellCopies.IsWithoutResult"/>).</para>
/// <para>What Excel 16.0.20625 writes into the copy (2026-12-30 and 31): cells of hidden rows and columns are
/// left out and the others move up, and so is the total row of a table; an empty cell is a point that is not
/// there; <c>TRUE</c> is 1, and every error but <c>#N/A</c> is 0, and so is a text among values. Among categories one
/// text makes names of them all: what their cells show. Without one they are numbers, <c>TRUE</c> and the errors too
/// (2027-01-02), and dates stay dates where only texts without a letter follow them. A title and the name of a series are what the cell shows as well: <c>Jan 2026</c>, not <c>46023</c>.
/// Categories in several columns and rows are names of several levels, one
/// to a column beside values that go down and one to a row beside values that go across. The last of them is
/// the innermost (FS-05 §2). There are as many of them as the longest series has points. Where they are texts, a
/// column or a row in which no cell shows anything is no level, the last name of any level is the last category, and where
/// there is no name there is no copy (2027-01-02).</para>
/// <para>The cells can be named: <c>[0]!Sales</c>, <c>Data!Sales</c>, <c>Orders[Amount]</c>
/// (<see cref="NamedCells.Follow"/>). Of a name that is not there Excel keeps the copy. Of what is no reference, a
/// name without its sheet or cells that are gone, it keeps the values and the title. It drops the categories where those
/// of no series of the chart lead anywhere, and the names of the series in the same way.</para>
/// <para>Labels that take their text from a list of cells show what each of them shows, one after the other like values,
/// and an empty cell is no label. One that is linked to cells, and a cell within its text, shows what they show with a
/// blank between them, hidden or not (2027-01-01). A part of a table is not followed by any of the three: Excel keeps
/// their copy.</para>
/// </remarks>
internal static class ChartValues
{
    /// <summary>
    /// How many cells the charts of a workbook read, all together: a file of a few kilobytes can name a million of them
    /// a thousand times. A cell that holds something counts as several, for it is a point to be drawn, and a long text again.
    /// </summary>
    private const long MostCells = 4L * CellRef.MaxRow;

    /// <summary>How many levels of names are read round the innermost: one more than a chart draws, which then says so.</summary>
    private const int MostOuterLevels = 33;

    /// <summary>As how many empty cells one with something in it counts.</summary>
    private const long CellsToAPoint = 8;

    /// <summary>The charts with their points taken from the cells.</summary>
    /// <param name="charts">The charts by the name of their part.</param>
    /// <param name="workbook">The workbook, with the results that are printed, for the sheets the charts are on.</param>
    /// <param name="cells">Its cells.</param>
    /// <param name="names">Where its names lead.</param>
    /// <param name="texts">What the cells show.</param>
    /// <param name="governor">The run's governor, asked before each reference: one can be a million cells.</param>
    /// <param name="report">The run's report, which names each chart that keeps a copy because its cells are not found.</param>
    /// <param name="copies">What is known of the copies that the charts hold.</param>
    /// <returns>The same charts, those that read nothing from cells unchanged.</returns>
    internal static IReadOnlyDictionary<string, ChartSpace> FromCells(
        IReadOnlyDictionary<string, ChartSpace> charts,
        WorkbookModel workbook,
        WorkbookCells cells,
        NamedCells names,
        CellTexts texts,
        ResourceGovernor governor,
        ReportBuilder report,
        CellCopies copies)
    {
        if (charts.Count == 0)
        {
            return charts;
        }

        ILookup<string, CopyPlace> places = CopyPlace.OfCharts(workbook);
        var allowance = new Allowance(MostCells);
        var filled = new Dictionary<string, ChartSpace>(StringComparer.Ordinal);
        foreach ((string part, ChartSpace chart) in charts)
        {
            Sheet own = places[part].FirstOrDefault()?.Sheet ?? workbook.Sheets[0];
            var one = new ChartCells(own, cells, names, chart.PlotsVisibleOnly, texts, governor, allowance, copies);
            filled[part] = chart.IsOfPivotTable ? one.FillLabels(chart) : one.Fill(chart);
            if (one.KeepsACopy && copies.MayBeOld)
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

        /// <summary>The cell format of the first place, whether a cell is there or not, or <see langword="null"/> where all are hidden.</summary>
        internal int? FirstStyle => _rows.Length > 0 && _columns.Length > 0 ? _sheet.StyleAt(new CellRef(_rows[0], _columns[0])) : null;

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
        Allowance allowance,
        CellCopies copies)
    {
        /// <summary>How many characters of a cell are a title or the name of a series.</summary>
        private const int LongestName = 255;

        /// <summary>And how many are the name of a category.</summary>
        private const int LongestCategory = 256;

        /// <summary>Cells of a sheet that is not in the workbook.</summary>
        private static readonly NameTarget OfNoSheet = new(NameTargetKind.Nowhere, []);

        /// <summary>Whether a reference leads to something that is not followed here, so that its copy stays.</summary>
        internal bool KeepsACopy { get; private set; }

        internal ChartSpace Fill(ChartSpace chart)
        {
            List<ChartSeries> all = [.. chart.PlotArea.Plots.SelectMany(static plot => plot.Series)];
            bool hasNames = all.Exists(one => one.NameReference is { } name ? LeadsSomewhere(name) : one.Name is not null);
            bool hasCategories = all.Exists(static one => one.Categories is { Reference: null }) || all.Exists(one => LeadsSomewhere(one.Categories?.Reference));
            List<ChartPlot> plots =
            [
                .. chart.PlotArea.Plots.Select(plot => WithLabels(plot with
                {
                    Series = [.. plot.Series.Select(one => Series(one, hasNames, hasCategories)).Where(one => !IsLeftOut(one.Values ?? one.YValues))],
                    Decorations = Between(plot),
                })),
            ];

            // The longest series says how many categories there are, and names beyond that are not drawn.
            int longest = plots.SelectMany(static plot => plot.Series)
                .Select(static one => one.Values is { } values ? values.PtCount ?? values.Points.Count : 0).DefaultIfEmpty().Max();
            AxisKind? scale = ScaleOf(plots);
            return chart with
            {
                Title = Title(chart.Title),
                PlotArea = chart.PlotArea with
                {
                    Plots = longest == 0 ? plots
                        : [.. plots.Select(plot => plot with { Series = [.. plot.Series.Select(one => one with { Categories = Cut(one.Categories, longest) })] })],
                    Axes = [.. Written(chart.PlotArea).Select(axis => Scaled(axis, scale) with { Title = Title(axis.Title) })],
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

            if (Areas(range!.Reference) is not { } areas)
            {
                return Follow(range.Reference) is { Kind: NameTargetKind.Error } ? Shown(range, [], count: 0) : range;
            }

            Cell?[] cells = [.. areas.SelectMany(static area => area.Cells)];
            return Stays(range, cells) || !MayDraw(cells) ? range : Texts(range, [cells]);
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

        /// <summary>
        /// What a plot has between its series. Its drop lines and high-low lines Excel draws only where the file holds a copy of
        /// the values of one series of the plot, be it an empty one, and then over the cells like everything else.
        /// </summary>
        private static IReadOnlyList<string> Between(ChartPlot plot) =>
            plot.Decorations.Count == 0 || plot.Series.Any(static one => one.Values is { HasCache: true })
                ? plot.Decorations
                : [.. plot.Decorations.Where(static one => one is not ("dropLines" or "hiLowLines"))];

        private bool LeadsSomewhere(string? reference) => Follow(reference) is { Kind: not NameTargetKind.NoReference };

        /// <summary>
        /// Whether Excel leaves a series out, in the legend as well: all cells of its values are hidden, or they lead nowhere
        /// and the file holds no copy of them.
        /// </summary>
        private bool IsLeftOut(DataRef? values) => Follow(values?.Reference) is { } target
            && (target.Areas.Count > 0
                ? values!.PtCount == 0
                : !values!.HasCache && target.Kind is NameTargetKind.Nowhere or NameTargetKind.NoReference);

        /// <summary>
        /// The axes, the first one of categories with the number format that Excel gives it where the file states none. It is
        /// not that of the cells where the file holds a copy of them: of the series of the axis's first plot, the first one
        /// with a copy of its values says so, if it has one of its categories too, and the format is the one in that copy.
        /// NPOI writes such files, and Excel none that has a copy of the categories (2027-01-02, some seventy charts).
        /// </summary>
        private static IEnumerable<ChartAxis> Written(PlotArea area)
        {
            ChartAxis? first = area.Axes.FirstOrDefault(static axis => axis.Kind != AxisKind.Value);
            DataRef? copy = first is not { NumberFormat: null } ? null
                : area.Plots.FirstOrDefault(plot => plot.AxisIds.Contains(first.Id)) is { Element: not "radarChart" } plot
                    ? plot.Series.FirstOrDefault(static one => one.Values is { HasCache: true })?.Categories
                    : null;
            return copy is { HasCache: true, PtCount: > 0 }
                ? area.Axes.Select(axis => ReferenceEquals(axis, first)
                    ? axis with { NumberFormat = new NumberFormat(copy.FormatCode ?? BuiltInFormatCodes.General, SourceLinked: false) }
                    : axis)
                : area.Axes;
        }

        /// <summary>
        /// The scale of the axes of categories that the file leaves to them (<c>c:auto</c>): that of time where the first series
        /// of the chart stands over dates, and else none, whichever element the file wrote. <see langword="null"/> where the
        /// element stays: over what is not read here, and in a radar chart, which has none.
        /// </summary>
        private AxisKind? ScaleOf(List<ChartPlot> plots)
        {
            if (plots.Exists(static plot => plot.Element == "radarChart"))
            {
                return null;
            }

            DataRef? first = plots.SelectMany(static plot => plot.Series).FirstOrDefault()?.Categories;
            return first is null ? AxisKind.Category
                : Follow(first.Reference) is not { Areas: [_, ..] } ? null
                : AreDates(first) ? AxisKind.Date
                : AxisKind.Category;
        }

        /// <summary>An axis on that scale. The names that one of categories passes over are days, months or years on that of time.</summary>
        private static ChartAxis Scaled(ChartAxis axis, AxisKind? scale) =>
            axis.Kind == AxisKind.Value || axis.Auto == false || scale is not { } kind || axis.Kind == kind ? axis
                : kind == AxisKind.Date ? axis with { Kind = kind, MajorUnit = axis.TickLabelSkip }
                : axis with { Kind = kind };

        /// <summary>Whether categories are numbers that are all written as dates. An empty cell and <c>#N/A</c> are none of them.</summary>
        private bool AreDates(DataRef categories) =>
            categories is { IsNumeric: true, MultiLevel: false }
            && categories.Points.Any(static point => point.Number is not null)
            && categories.Points.All(point => point.Number is null || texts.WritesDays(point.FormatCode ?? categories.FormatCode ?? string.Empty));

        private ChartSeries Series(ChartSeries series, bool hasNames, bool hasCategories) => WithLabels(series) with
        {
            Name = NameOf(series, hasNames),
            Categories = Categories(series.Categories, series.Values, hasCategories, canEndEarly: true),
            Values = Values(series.Values),
            XValues = Places(Categories(series.XValues, series.YValues, hasCategories: true, canEndEarly: false)),
            YValues = Values(series.YValues),
        };

        private string? NameOf(ChartSeries series, bool hasNames)
        {
            NameTarget? target = Follow(series.NameReference);
            if (target?.Kind == NameTargetKind.NoReference)
            {
                return hasNames ? series.Name : null;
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

                    Cell? cell = sheet.At(at);
                    if (copies.IsWithoutResult(cell))
                    {
                        return null;
                    }

                    if (TextOf(cell, LongestName) is { Length: > 0 } text)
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
                // A name whose formula gives an error is one point, and its value is 1. Of a sheet that is not there nothing is drawn.
                return data is null || Follow(data.Reference) is not { } target ? data
                    : target.Kind == NameTargetKind.Error ? One(new CachePoint(0, 1, null, null))
                    : ReferenceEquals(target, OfNoSheet) ? One()
                    : data;

                DataRef One(params CachePoint[] points) =>
                    data with { HasCache = true, IsNumeric = true, MultiLevel = false, PtCount = 1, FormatCode = null, Points = points, OuterLevels = [] };
            }

            Cell?[] cells = [.. areas.SelectMany(static area => area.Cells).Select(copies.InAChart)];
            return Stays(data, cells) || !MayDraw(cells) ? data
                : data.IsNumeric ? Numbers(data, areas, cells)
                : Texts(data, [cells]);
        }

        /// <summary>
        /// The categories, whose levels are told apart by the direction of the values beside them. Dates can end before the list
        /// does (<see cref="DaysOf"/>), and the x values of a scatter cannot.
        /// </summary>
        private DataRef? Categories(DataRef? data, DataRef? values, bool hasCategories, bool canEndEarly)
        {
            if (data is null || Areas(data.Reference) is not { } areas)
            {
                return Follow(data?.Reference)?.Kind switch
                {
                    NameTargetKind.NoReference when !hasCategories => null,
                    NameTargetKind.Error => Texts(data!, [[null]]),
                    _ => data,
                };
            }

            bool goAcross = GoesAcross(values?.Reference) ?? GoesAcross(data.Reference) ?? false;
            Cell?[] cells = [.. areas.SelectMany(static area => area.Cells).Select(copies.InAChart)];
            if (Stays(data, cells) || !MayDraw(cells))
            {
                return data;
            }

            if (areas.TrueForAll(area => area.Levels(goAcross) <= 1))
            {
                if (!Array.Exists(cells, static cell => cell is { Value: ModelValue.Text }))
                {
                    return Numbers(data, areas, cells);
                }

                if (canEndEarly && DaysOf(cells) is { } days)
                {
                    return Numbers(data, areas, days);
                }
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

            Cell?[] LevelOf(int level) => [.. areas.SelectMany(area => area.Level(level, goAcross)).Select(copies.InAChart)];

            bool IsNamed(Cell? cell) => TextOf(cell, LongestCategory).Length > 0;
        }

        /// <summary>
        /// The dates of a list that goes on in texts without a letter, which a formula gives for the rows that are still empty:
        /// Excel ends the list at the last cell that shows something. <see langword="null"/> where a cell before that is no date, be
        /// it an empty one or <c>#N/A</c>: then the texts make names of all (2027-01-02, some hundred and ten charts).
        /// </summary>
        private Cell?[]? DaysOf(Cell?[] cells)
        {
            int count = Array.FindLastIndex(cells, static cell => cell is { Value: not ModelValue.Blank } && !IsWithoutALetter(cell)) + 1;
            Cell?[] days = cells[..count];
            return count > 0 && Array.TrueForAll(days, cell => cell is { Value: ModelValue.Number } && texts.WritesDays(texts.FormatOf(cell))) ? days : null;

            static bool IsWithoutALetter(Cell cell) =>
                cell.Value is ModelValue.Text text && text.Value.Runs.All(static run => run.Text.Length == 0);
        }

        /// <summary>The x values of a scatter, and none where all their cells are hidden: then its points stand at 1, 2, 3 and so on.</summary>
        private static DataRef? Places(DataRef? values) =>
            values is { PtCount: 0 } ? values with { HasCache = false } : values;

        /// <summary>Whether a list goes across the sheet, or <see langword="null"/> where it is as wide as high.</summary>
        private bool? GoesAcross(string? reference) =>
            Follow(reference) is { Areas: [var area, ..] }
                && Area.ColumnsOf(area.Range) - Area.RowsOf(area.Range) is not 0 and var more
                    ? more > 0
                    : null;

        /// <summary>
        /// Whether a reference keeps what the file has of its cells, a copy or none: one of them is a formula without a
        /// result, and there is a copy, or no other cell has anything to show.
        /// </summary>
        private bool Stays(DataRef copy, Cell?[] cells) =>
            Array.Exists(cells, copies.IsWithoutResult)
            && (copy.Points.Count > 0 || !Array.Exists(cells, cell => cell is { Value: not ModelValue.Blank } && !copies.IsWithoutResult(cell)));

        /// <summary>The points of cells of numbers, in the number format of the first place, be it empty or without a cell.</summary>
        private DataRef Numbers(DataRef data, List<Area> areas, Cell?[] cells)
        {
            string format = texts.FormatOf(areas.Select(static area => area.FirstStyle).FirstOrDefault(static style => style is not null)
                ?? StyleTable.DefaultStyleIndex);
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

        /// <summary>Whether so many points can still be drawn: each costs far more than the reading of its cell.</summary>
        private bool MayDraw(Cell?[] cells)
        {
            bool isLeft = allowance.Take((CellsToAPoint - 1) * cells.LongCount(static cell => cell is { Value: not ModelValue.Blank }));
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

            // A text or a list that is written out, which Excel takes as it is. No program is known to write one.
            if (text[0] is '"' or '{')
            {
                KeepsACopy = true;
                return new NameTarget(NameTargetKind.NotTold, []);
            }

            governor.Checkpoint(PipelineStage.Recalc);
            NameTarget target = names.Follow(text, own);
            if (target.Areas.Any(area => cells.On(area.Sheet) is null))
            {
                return OfNoSheet;
            }

            bool isRead = target.Kind is not (NameTargetKind.NotTold or NameTargetKind.Value)
                && target.Areas.All(static area => area.Kind == NameAreaKind.Rectangle)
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
