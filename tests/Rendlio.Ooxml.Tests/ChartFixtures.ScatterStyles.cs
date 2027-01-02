namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <c>CHT/scatter-styles</c> — FS-05 §3.5's XY scatter: the six <c>c:scatterStyle</c> values over one
/// pair of series, §3.5's ordinal fallback, §8's markers, and a date-valued x axis in a workbook on
/// the 1904 date system. One chart per sheet, so each is read off a page of its own.
/// </summary>
/// <remarks>
/// <para>
/// <b>The six style sheets draw the same two series.</b> Only <c>c:scatterStyle</c> and the markers
/// differ, so a page that moves says the style matrix moved and not the data. <c>alpha</c>'s x values
/// double back (1, 3, 2, 5, 4): §3.5 joins the points in <c>idx</c> order, so its line zig-zags where
/// an x-sorted line would not. <c>beta</c> has no y at <c>idx</c> 3, so §6's <c>gap</c> breaks it.
/// </para>
/// <para>
/// <b>Two workbooks, because desktop Excel refuses one of the six styles.</b> A workbook whose chart
/// states <c>&lt;c:scatterStyle val="none"/&gt;</c> is refused outright — measured on the ledger probe,
/// where the same sheet with <c>marker</c> in its place opens — so <c>none</c> rides in
/// <see cref="ScatterNoneWorkbook"/>, declared refuses-by-design, and the other five and the two
/// fallback sheets stay in a <see cref="MainWorkbook"/> Excel opens: the same trade, and the same
/// reason, as <c>CHT/detect-families</c>' malformed and dialect workbooks.
/// </para>
/// <para>
/// <b>Every expected number is the README's</b>, computed by hand from §3.5, §5 and §8 rather than
/// read back off this generator.
/// </para>
/// </remarks>
internal static partial class ChartFixtures
{
    /// <summary>FS-05 §3.5 — the style matrix, the ordinal fallback, §8's markers and a date x axis.</summary>
    internal const string ScatterStyles = "CHT/scatter-styles";

    /// <summary><c>alpha</c>'s x values — out of order on purpose (§11 scatter F6).</summary>
    internal static IReadOnlyList<double?> AlphaX => [1.0, 3.0, 2.0, 5.0, 4.0];

    /// <summary><c>alpha</c>'s y values.</summary>
    internal static IReadOnlyList<double?> AlphaY => [2.0, 3.0, 5.0, 4.0, 6.0];

    /// <summary><c>beta</c>'s x values — every point has one.</summary>
    internal static IReadOnlyList<double?> BetaX => [1.5, 2.5, 3.5, 4.5, 5.5, 6.5];

    /// <summary><c>beta</c>'s y values — <c>idx</c> 3 is blank, so §6's <c>gap</c> breaks the line there.</summary>
    internal static IReadOnlyList<double?> BetaY => [1.0, 2.5, 1.5, null, 3.5, 2.0];

    /// <summary>The string x labels the <c>TextX</c> sheet gives <c>alpha</c> — §3.5's ordinal fallback.</summary>
    internal static IReadOnlyList<string> AlphaLabels => ["a", "b", "c", "d", "e"];

    /// <summary><c>alpha</c>'s x on the <c>Dates</c> sheet: day serials on the 1904 date system.</summary>
    internal static IReadOnlyList<double?> AlphaDates => [2.0, 10.0, 6.0, 18.0, 14.0];

    /// <summary><c>beta</c>'s x on the <c>Dates</c> sheet.</summary>
    internal static IReadOnlyList<double?> BetaDates => [4.0, 8.0, 12.0, 16.0, 20.0, 22.0];

    /// <summary>The date format the <c>Dates</c> sheet's x cache carries, and its axis links to.</summary>
    internal const string ScatterDateFormat = "d-mmm";

    /// <summary>
    /// The workbook carrying §3.5's <c>none</c> style alone, which desktop Excel refuses — measured on
    /// the ledger probe, the same sheet with <c>marker</c> in its place opens — so it cannot share
    /// <see cref="MainWorkbook"/> with the seven charts Excel does open.
    /// </summary>
    internal const string ScatterNoneWorkbook = "none.xlsx";

    /// <summary><see cref="MainWorkbook"/>'s sheets, in workbook order, each carrying one chart.</summary>
    private static IReadOnlyList<RenderSheet> ScatterStylesSheets =>
    [
        StyleSheet(
            "Marker",
            1,
            "marker",
            ScatterMarker("diamond", 9),
            betaMarker: string.Empty,
            xGridlines: true),
        StyleSheet("Line", 2, "line", string.Empty, string.Empty),
        StyleSheet(
            "LineMarker",
            3,
            "lineMarker",
            ScatterMarker("triangle"),
            ScatterMarker("picture"),
            alphaPoints: [ScatterPoint(2, ScatterMarker("circle", 8))]),
        StyleSheet("Smooth", 4, "smooth", string.Empty, string.Empty),
        StyleSheet("SmoothMarker", 5, "smoothMarker", ScatterMarker("x"), ScatterMarker("star")),
        TextXSheet(6),
        DatesSheet(7),
    ];

    /// <summary><see cref="ScatterNoneWorkbook"/>'s one sheet: the <c>none</c> style.</summary>
    private static IReadOnlyList<RenderSheet> ScatterNoneSheets =>
    [
        StyleSheet("None", 1, "none", ScatterMarker("circle"), ScatterMarker("plus", 7)),
    ];

    /// <summary>
    /// One of the six style sheets: <c>alpha</c> and <c>beta</c> on numeric x, a title naming the
    /// style, a legend on the right and gridlines across the vertical axis's ticks.
    /// </summary>
    private static RenderSheet StyleSheet(
        string sheet,
        int part,
        string style,
        string alphaMarker,
        string betaMarker,
        bool xGridlines = false,
        IReadOnlyList<string>? alphaPoints = null)
    {
        string chart = ScatterChartSpace(
            Title(sheet),
            ScatterPlot(
                style,
                [
                    ScatterSeries(0, "alpha", alphaMarker, alphaPoints ?? [], sheet, new ScatterX(AlphaX, null), AlphaY),
                    ScatterSeries(1, "beta", betaMarker, [], sheet, new ScatterX(BetaX, null), BetaY),
                ]),
            ScatterValueAxis(ScatterXAxisId, ScatterYAxisId, "b", xGridlines)
                + ScatterValueAxis(ScatterYAxisId, ScatterXAxisId, "l", gridlines: true),
            Legend("r"));

        return new RenderSheet(
            sheet,
            ScatterGrid([RenderCell.Label("alpha x"), RenderCell.Label("alpha"), RenderCell.Label("beta x"), RenderCell.Label("beta")], [AlphaX, AlphaY, BetaX, BetaY]),
            [new ChartSpec(ScatterPart(part), chart, sheet + " 1")]);
    }

    /// <summary>
    /// §3.5's ordinal fallback twice — <c>alpha</c>'s x is a string cache and <c>beta</c> has no
    /// <c>c:xVal</c> at all, W4009 each — and §2's no-data series, <c>gamma</c>, whose <c>c:yVal</c>
    /// carries no cache over formulas that nobody calculated (W4001).
    /// </summary>
    private static RenderSheet TextXSheet(int part)
    {
        const string Sheet = "TextX";
        string chart = ScatterChartSpace(
            Title(Sheet),
            ScatterPlot(
                "lineMarker",
                [
                    ScatterSeries(0, "alpha", ScatterMarker("dot"), [], Sheet, new ScatterX(null, AlphaLabels), AlphaY),
                    ScatterSeries(1, "beta", ScatterMarker(null, 6), [], Sheet, null, BetaY),
                    ScatterSeries(2, "gamma", string.Empty, [], Sheet, null, null),
                ]),
            ScatterValueAxis(ScatterXAxisId, ScatterYAxisId, "b", gridlines: false)
                + ScatterValueAxis(ScatterYAxisId, ScatterXAxisId, "l", gridlines: true),
            Legend("r"));

        IReadOnlyList<RenderCell> header =
        [
            RenderCell.Label("alpha x"),
            RenderCell.Label("alpha"),
            RenderCell.Label("beta x"),
            RenderCell.Label("beta"),
            RenderCell.Label("gamma x"),
            RenderCell.Label("gamma"),
        ];

        var rows = new List<IReadOnlyList<RenderCell>> { header };
        for (int at = 0; at < 6; at++)
        {
            rows.Add(
            [
                at < AlphaLabels.Count ? RenderCell.Label(AlphaLabels[at]) : default,
                Cell(AlphaY, at),
                default,
                Cell(BetaY, at),
                default,
                RenderCell.Uncalculated(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"D{at + 2}*2")),
            ]);
        }

        return new RenderSheet(Sheet, rows, [new ChartSpec(ScatterPart(part), chart, Sheet + " 1")]);
    }

    /// <summary>
    /// A date-valued x axis: day serials whose cache carries <c>d-mmm</c> and an axis
    /// <c>c:numFmt sourceLinked="1"</c>, in a workbook on the 1904 date system — so the labels are
    /// FS-02's, through the workbook's own epoch — and an axis title on each axis.
    /// </summary>
    private static RenderSheet DatesSheet(int part)
    {
        const string Sheet = "Dates";
        string chart = ScatterChartSpace(
            Title(Sheet),
            ScatterPlot(
                "lineMarker",
                [
                    ScatterSeries(0, "alpha", ScatterMarker("square", 7), [], Sheet, new ScatterX(AlphaDates, null, ScatterDateFormat), AlphaY),
                    ScatterSeries(1, "beta", ScatterMarker("diamond"), [], Sheet, new ScatterX(BetaDates, null, ScatterDateFormat), BetaY),
                ]),
            ScatterValueAxis(ScatterXAxisId, ScatterYAxisId, "b", gridlines: false, AxisTitle("day"), ScatterDateFormat)
                + ScatterValueAxis(ScatterYAxisId, ScatterXAxisId, "l", gridlines: true, AxisTitle("units"), "General"),
            Legend("r"),
            date1904: true);

        return new RenderSheet(
            Sheet,
            ScatterGrid(
                [RenderCell.Label("alpha day"), RenderCell.Label("alpha"), RenderCell.Label("beta day"), RenderCell.Label("beta")],
                [AlphaDates, AlphaY, BetaDates, BetaY],
                [ScatterDateFormat, null, ScatterDateFormat, null]),
            [new ChartSpec(ScatterPart(part), chart, Sheet + " 1")]);
    }

    /// <summary>The chart part a sheet's one chart is written to, numbered in its workbook's sheet order.</summary>
    private static string ScatterPart(int index) =>
        $"xl/charts/chart{index.ToString(System.Globalization.CultureInfo.InvariantCulture)}.xml";

    /// <summary>A header row and one row per point, a column per list, blanks left empty, each column in its number format.</summary>
    private static List<IReadOnlyList<RenderCell>> ScatterGrid(
        IReadOnlyList<RenderCell> header,
        IReadOnlyList<IReadOnlyList<double?>> columns,
        IReadOnlyList<string?>? formats = null)
    {
        var rows = new List<IReadOnlyList<RenderCell>> { header };
        int count = columns.Max(static column => column.Count);
        for (int at = 0; at < count; at++)
        {
            var row = new List<RenderCell>(columns.Count);
            for (int column = 0; column < columns.Count; column++)
            {
                row.Add(Cell(columns[column], at, formats?[column]));
            }

            rows.Add(row);
        }

        return rows;
    }

    /// <summary>One grid cell: the number at <paramref name="at"/>, or no cell at all for a gap.</summary>
    private static RenderCell Cell(IReadOnlyList<double?> column, int at, string? format = null) =>
        at < column.Count && column[at] is { } value ? RenderCell.Value(value, format) : default;
}
