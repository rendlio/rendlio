namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <c>CHT/no-cache-detect</c> — FS-05 §2's no-data series and its chart without a series, one sheet each.
/// </summary>
/// <remarks>
/// <b>The two cases look alike and are not.</b> A series whose <c>c:val</c> carries a <c>c:f</c> and
/// no cache, over formulas that nobody calculated, is §2's no-data series: it occupies a legend entry and
/// a colour slot, plots nothing, and raises W4001. A chart with no <c>c:ser</c> at all has nothing to raise W4001 about — its chart
/// area is all there is. Keeping both in one fixture is what stops one being read as the other.
/// </remarks>
internal static partial class ChartFixtures
{
    /// <summary>The categories the no-cache sheet's plotted series states.</summary>
    internal static IReadOnlyList<string> NoCacheCategories => ["Alpha", "Beta", "Gamma"];

    /// <summary>The names of the two series on the no-cache sheet, in document order.</summary>
    internal static IReadOnlyList<string> NoCacheSeriesNames => ["measured", "forecast"];

    /// <summary>The first series' cached values. The second series has none — that is the fixture.</summary>
    internal static IReadOnlyList<double?> NoCacheValues => [140.0, 95.0, 210.0];

    /// <summary>The sheet holding §2's no-data series beside a plotted one.</summary>
    internal const string NoCacheSheet = "NoCache";

    /// <summary>The sheet holding the chart with no series at all.</summary>
    internal const string EmptyChartSheet = "Empty";

    /// <summary>The two sheets, one case each.</summary>
    private static IReadOnlyList<RenderSheet> NoCacheDetectSheets =>
    [
        new(
            NoCacheSheet,
            NoCacheGrid(),
            [new("xl/charts/chart1.xml", NoCacheChart(), "NoCache 1")]),
        new(
            EmptyChartSheet,
            [[RenderCell.Label("no series")]],
            [new("xl/charts/chart2.xml", EmptyChart(), "Empty 1")]),
    ];

    /// <summary>The grid, whose second series is calculated from the first, and has no result in the file.</summary>
    private static IReadOnlyList<IReadOnlyList<RenderCell>> NoCacheGrid() =>
    [
        .. Grid(NoCacheCategories, NoCacheSeriesNames, [NoCacheValues, [null, null, null]]).Select(static (row, at) => at == 0
            ? row
            : [row[0], row[1], RenderCell.Uncalculated(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"B{at + 1}*1.1"))]),
    ];

    private static string NoCacheChart() => BarChartSpace(
        NoTitle,
        BarPlot(
            "col",
            [
                BarSeries(0, NoCacheSeriesNames[0], NoCacheCategories, NoCacheValues),
                BarSeries(1, NoCacheSeriesNames[1], NoCacheCategories, values: null),
            ]),
        RenderCategoryAxis("b") + RenderValueAxis("l"),
        Legend("r"));

    private static string EmptyChart() => BarChartSpace(
        NoTitle,
        BarPlot("col", []),
        RenderCategoryAxis("b") + RenderValueAxis("l"));
}
