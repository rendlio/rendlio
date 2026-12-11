using System.Globalization;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <c>CHT/series-color-cycle</c> — FS-05 §7's colour cycle over its whole period: eighteen line
/// series, no <c>c:spPr</c> on any of them, and §9's right-hand legend past one column.
/// </summary>
/// <remarks>
/// <b>What each part of it is for</b> is the fixture README's business; what is here is the markup.
/// Two things are load-bearing and worth saying twice. No series states a colour, so every one the
/// golden holds is §7's cycle — the six accents, then six darker, then six lighter. And the frame is
/// ten rows rather than sixteen, so that §9's single column holds eight entries: the legend takes a
/// second column and still clips, which is the one arm of §9 a taller frame would not reach.
/// </remarks>
internal static partial class ChartFixtures
{
    /// <summary>How many series this fixture carries — §7's period.</summary>
    internal const int ColorCycleSeries = 18;

    /// <summary>How many default rows tall its chart frame is.</summary>
    internal const int ColorCycleFrameRows = 10;

    /// <summary>The categories every series shares.</summary>
    internal static IReadOnlyList<string> ColorCycleCategories => ["Q1", "Q2", "Q3", "Q4"];

    /// <summary>The series' names — "1" to "18", short enough that two legend columns fit the cap.</summary>
    internal static IReadOnlyList<string> ColorCycleSeriesNames =>
    [
        .. Enumerable.Range(1, ColorCycleSeries).Select(static j => j.ToString(CultureInfo.InvariantCulture)),
    ];

    /// <summary>Series <c>j</c> (1-based) plots <c>j, j + 1, j + 0.5, j + 2</c> — one unit apart per series.</summary>
    internal static IReadOnlyList<IReadOnlyList<double?>> ColorCycleValues =>
    [
        .. Enumerable.Range(1, ColorCycleSeries)
            .Select(static j => (IReadOnlyList<double?>)[j, j + 1.0, j + 0.5, j + 2.0]),
    ];

    private static IReadOnlyList<RenderSheet> SeriesColorCycleSheets =>
    [
        new(
            "Cycle",
            Grid(ColorCycleCategories, ColorCycleSeriesNames, ColorCycleValues),
            [new("xl/charts/chart1.xml", SeriesColorCycleChart(), "Cycle 1")],
            ColorCycleFrameRows),
    ];

    /// <summary>
    /// Eighteen series, each with a <c>c:marker</c> that names no symbol — §8's cycle, wrapping at
    /// eight — and none with a colour of its own.
    /// </summary>
    private static string SeriesColorCycleChart()
    {
        var series = new List<string>(ColorCycleSeries);
        for (int at = 0; at < ColorCycleSeries; at++)
        {
            series.Add(LineSeries(
                "Cycle",
                at,
                ColorCycleSeriesNames[at],
                ColorCycleCategories,
                ColorCycleValues[at],
                new LineMarkerSpec(null, 5),
                [],
                smooth: false));
        }

        return LineChartSpace(
            NoTitle,
            LinePlot(series, showMarkers: true),
            RenderCategoryAxis("b") + RenderValueAxis("l", gridlines: true),
            Legend("r"),
            "gap");
    }
}
