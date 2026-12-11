namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <c>CHT/line-markers-gaps</c> — FS-05 §3.2's line family with §8's markers, the same chart three
/// times, once under each of §6's blank rules.
/// </summary>
/// <remarks>
/// <b>What each part of it is for</b> is the fixture README's business; what is here is the markup.
/// The one thing worth saying twice: the three charts differ in <c>c:dispBlanksAs</c> and in nothing
/// else, so every difference between the three pages is §6's.
/// </remarks>
internal static partial class ChartFixtures
{
    /// <summary>The categories every series of this fixture shares.</summary>
    internal static IReadOnlyList<string> LineCategories => ["Mon", "Tue", "Wed", "Thu", "Fri", "Sat"];

    /// <summary>The three series' names, in document order.</summary>
    internal static IReadOnlyList<string> LineSeriesNames => ["north", "south", "east"];

    /// <summary>
    /// The three series' cached values, in document order; <see langword="null"/> is a point the cache
    /// does not state — a blank.
    /// </summary>
    internal static IReadOnlyList<IReadOnlyList<double?>> LineValues =>
    [
        [12.0, 15.0, null, 18.0, 16.0, 20.0],
        [8.0, null, 10.0, null, 9.0, 11.0],
        [5.0, 7.0, 6.0, 9.0, 8.0, 10.0],
    ];

    /// <summary>The three sheets, one per §6 rule, each naming the <c>c:dispBlanksAs</c> token it carries.</summary>
    internal static IReadOnlyList<(string Sheet, string Blanks)> LineBlankRules =>
    [
        ("Gap", "gap"),
        ("Zero", "zero"),
        ("Span", "span"),
    ];

    private static IReadOnlyList<RenderSheet> LineMarkersGapsSheets =>
    [
        .. LineBlankRules.Select(static (rule, at) => new RenderSheet(
            rule.Sheet,
            Grid(LineCategories, LineSeriesNames, LineValues),
            [new($"xl/charts/chart{at + 1}.xml", LineMarkersGapsChart(rule.Sheet, rule.Blanks), rule.Sheet + " 1")])),
    ];

    /// <summary>
    /// One chart: north with explicit circles and one point overridden to a larger diamond, south with
    /// a <c>c:marker</c> that names no symbol (§8's cycle), east with stroked x markers and
    /// <c>c:smooth val="1"</c>.
    /// </summary>
    private static string LineMarkersGapsChart(string sheet, string blanks)
    {
        string[] series =
        [
            LineSeries(
                sheet,
                0,
                LineSeriesNames[0],
                LineCategories,
                LineValues[0],
                new LineMarkerSpec("circle", 5),
                [new LinePointSpec(5, new LineMarkerSpec("diamond", 8))],
                smooth: false),
            LineSeries(
                sheet,
                1,
                LineSeriesNames[1],
                LineCategories,
                LineValues[1],
                new LineMarkerSpec(null, 5),
                [],
                smooth: false),
            LineSeries(
                sheet,
                2,
                LineSeriesNames[2],
                LineCategories,
                LineValues[2],
                new LineMarkerSpec("x", 5),
                [],
                smooth: true),
        ];

        return LineChartSpace(
            NoTitle,
            LinePlot(series, showMarkers: true),
            RenderCategoryAxis("b") + RenderValueAxis("l", gridlines: true),
            Legend("r"),
            blanks);
    }
}
