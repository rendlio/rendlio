using Rendlio.Model;

namespace Rendlio.Charts.Tests;

/// <summary>The <c>CHT/</c> render fixtures, by id.</summary>
/// <remarks>
/// Spelled here as well as in <c>Rendlio.Ooxml.Tests.ChartFixtures</c> because the generator and the
/// expectations are in different assemblies by design — that project owns how a package is put
/// together and this one owns what FS-05 says it should come back as. The ids are held together by
/// <c>gen-features validate</c>'s REG003, which fails when a registry row lists a directory that is
/// not on disk, and by <c>ChartRenderFixtureTests</c>, which opens each of these by name.
/// </remarks>
internal static class ChartRenderFixtures
{
    /// <summary>FS-05 §3.1 steps 1–4 with an explicit <c>gapWidth</c> and <c>overlap</c>.</summary>
    internal const string ColumnClusteredBasic = "CHT/column-clustered-basic";

    /// <summary>§3.1's transposed half, with negatives and a <c>maxMin</c> value axis.</summary>
    internal const string BarClusteredNegative = "CHT/bar-clustered-negative";

    /// <summary>§5 steps 1–8, one chart per case.</summary>
    internal const string AxisAutoscaleMatrix = "CHT/axis-autoscale-matrix";

    /// <summary>§2's no-data series and a chart with none at all.</summary>
    internal const string NoCacheDetect = "CHT/no-cache-detect";

    /// <summary>§3.2's line family over §6's three blank rules, with §8's markers.</summary>
    internal const string LineMarkersGaps = "CHT/line-markers-gaps";

    /// <summary>§7's eighteen-series cycle, and §9's legend past one column.</summary>
    internal const string SeriesColorCycle = "CHT/series-color-cycle";

    /// <summary>§5 step 8 one override at a time and together, <c>maxMin</c>, a deleted axis, W4016.</summary>
    internal const string AxisExplicit = "CHT/axis-explicit";

    /// <summary>§5's category-label skipping, computed and explicit.</summary>
    internal const string CategoryLabelSkip = "CHT/category-label-skip";

    /// <summary>§4 step 3 and §9 at every position, overlay, wrapping and W4012.</summary>
    internal const string LegendPositions = "CHT/legend-positions";

    /// <summary>§5's axis number formats through FS-02.</summary>
    internal const string NumFmtSourceLinked = "CHT/numfmt-sourcelinked";

    /// <summary>§7's text overrides and §10's two rotation arms.</summary>
    internal const string TitleLegendText = "CHT/title-legend-text";

    /// <summary>The render-time statuses of what this milestone does not draw.</summary>
    internal const string UnsupportedDetect = "CHT/unsupported-detect";

    /// <summary>§3.4's area family, and an area plot beside a line plot on one axis pair.</summary>
    internal const string AreaBasic = "CHT/area-basic";

    /// <summary>§3.3's pie: sweeps, start angle, point colours, the explosion arm, the full circle.</summary>
    internal const string PieFirstSliceAng = "CHT/pie-firstsliceang";

    /// <summary>FS-05 §3.5's XY scatter — the style matrix, the ordinal fallback, §8's markers, a date x axis.</summary>
    internal const string ScatterStyles = "CHT/scatter-styles";
    /// <summary>
    /// <c>CHT/column-clustered-basic</c>'s chart hosted on a chartsheet: FS-05 reached through FS-01
    /// §2.1's chartsheet relationship, on FS-03 §4.3's page.
    /// </summary>
    internal const string ChartsheetChart = "CHT/chartsheet-chart";
}

/// <summary>
/// What FS-05 says the render fixtures named below should come back as, computed by hand from the sections
/// that state the rules.
/// </summary>
/// <remarks>
/// Every scale, label, colour and size here is derived by hand from §3.1 steps 1–4, §3.2 to §3.5, §5
/// steps 1–8, §7 and §9. The plot rectangles are not: §4's bands depend on the width of each label in
/// the bundled font, so they are the engine's own, and what they are held to is the four margins desktop
/// Excel leaves around the same plot — <see cref="ChartFixtureCharts"/> states those, to half a point.
/// </remarks>
internal static class ChartFixtureExpectations
{
    /// <summary>§4 step 1's chart-area border colour.</summary>
    internal static Rgba FrameBorder { get; } = Rgba.FromRgb(137, 137, 137);

    /// <summary>§5's major-gridline colour.</summary>
    internal static Rgba Gridline { get; } = Rgba.Black;

    /// <summary>§7's chart text colour.</summary>
    internal static Rgba TextColor { get; } = Rgba.Black;

    /// <summary>§7's size for every chart text that is not the title, in points.</summary>
    internal const double TextSizePt = 10.0;

    /// <summary>§9's legend sample square, in points.</summary>
    /// <remarks>
    /// Stated here as well as in the renderer because it is the discriminator these assertions read
    /// a chart by: a legend sample and a plotted bar are both a filled rectangle in the series'
    /// colour, and the sample is the one whose side is this.
    /// </remarks>
    internal const double LegendSamplePt = 5.5;

    /// <summary>§7's title size, in points.</summary>
    internal const double TitleSizePt = 18.0;

    /// <summary>The first line width of the render fixtures' theme — §7's border, axis and marker edge.</summary>
    internal const double ThemeLineWidthPt = 0.5;

    // ------------------------------------------- CHT/column-clustered-basic ---

    /// <summary>The column fixture's chart title.</summary>
    internal const string ColumnTitle = "Regional revenue";

    /// <summary>Its value-axis title — §10's quarter turn, drawn as an outline.</summary>
    internal const string ColumnValueAxisTitle = "revenue";

    /// <summary>Its four categories, in document order.</summary>
    internal static IReadOnlyList<string> ColumnCategories => ["North", "South", "East", "West"];

    /// <summary>Its three series names, in document order.</summary>
    internal static IReadOnlyList<string> ColumnSeriesNames => ["2024", "2025", "2026"];

    /// <summary>
    /// Its value-axis labels: §5 over 720…1600 gives <c>axisMin 0</c>, <c>axisMax 1800</c>,
    /// <c>unit 200</c>, formatted through the axis's own <c>#,##0</c>.
    /// </summary>
    internal static IReadOnlyList<string> ColumnValueLabels =>
        ["0", "200", "400", "600", "800", "1,000", "1,200", "1,400", "1,600", "1,800"];

    // ------------------------------------------- CHT/bar-clustered-negative ---

    /// <summary>The bar fixture's chart title.</summary>
    internal const string BarTitle = "Quarterly variance";

    /// <summary>Its four categories, in document order — the first is drawn at the BOTTOM.</summary>
    internal static IReadOnlyList<string> BarCategories => ["Q1", "Q2", "Q3", "Q4"];

    /// <summary>
    /// Its value-axis labels: §5 over −400…600 gives −600 … 800 at 200, and step 7 has room for the six divisions
    /// its padded data take between the frame's edges, less the line of the axis title. Through General.
    /// </summary>
    internal static IReadOnlyList<string> BarValueLabels => ["-600", "-400", "-200", "0", "200", "400", "600", "800"];

    // ------------------------------------------- CHT/axis-autoscale-matrix ---

    /// <summary>The one series name every chart of the matrix shares.</summary>
    internal const string AutoscaleSeriesName = "measure";

    /// <summary>The matrix's sheets, in workbook order — one §5 case each.</summary>
    internal static IReadOnlyList<string> AutoscaleSheets =>
        ["Single", "Negatives", "Crossing", "Tiny", "Huge", "Explicit", "Logarithmic", "NoData"];

    /// <summary>
    /// §5's <c>axisMin</c>/<c>axisMax</c>/<c>unit</c> table as tick labels, one row per case. The
    /// arithmetic behind each row is in <c>spec/fixtures/CHT/axis-autoscale-matrix/README.md</c>.
    /// </summary>
    internal static TheoryData<string, string[]> AutoscaleTable => new()
    {
        // Step 2's expansion TO ZERO: 42 → [0, 42], step 3 is then a no-op, step 4 pads the
        // non-zero end to 44.1, step 5 gives u = 5 and step 6 snaps to 0…45 at d = 9. This is §5
        // step 2's own worked example, and the row that tells the two expansions apart: the
        // superseded symmetric one gave 0…80 at 20.
        { "Single", ["0", "5", "10", "15", "20", "25", "30", "35", "40", "45"] },

        // Step 3's second arm: dMax < 0 → 0. rough = 5.25 puts u on the ladder's 10 directly.
        { "Negatives", ["-60", "-50", "-40", "-30", "-20", "-10", "0"] },

        // Data on both sides of zero: step 3 changes nothing and step 6 snaps to −20…50 at 10.
        { "Crossing", ["-20", "-10", "0", "10", "20", "30", "40", "50"] },

        // Step 5's ladder three decades down: u = 5e-4, 0…0.003.
        { "Tiny", ["0", "0.0005", "0.001", "0.0015", "0.002", "0.0025", "0.003"] },

        // And six decades up: u = 5e5, 0…3,000,000.
        { "Huge", ["0", "500000", "1000000", "1500000", "2000000", "2500000", "3000000"] },

        // Step 8's three overrides, each replacing its computed value.
        { "Explicit", ["10", "50", "90"] },

        // Step 8's c:logBase: a LINEAR scale over the same data, W4016, unsupported.
        { "Logarithmic", ["0", "20", "40", "60", "80", "100", "120"] },

        // Step 1: a cache that states ptCount 0 is a cache with no points.
        { "NoData", ["0", "0.2", "0.4", "0.6", "0.8", "1", "1.2"] },
    };

    // ------------------------------------------------------ CHT/area-basic ---

    /// <summary>The area chart's title.</summary>
    internal const string AreaTitle = "Plan and actual";

    /// <summary>Its seven categories, in document order.</summary>
    internal static IReadOnlyList<string> AreaCategories => ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul"];

    /// <summary>Its two series names, in document order.</summary>
    internal static IReadOnlyList<string> AreaSeriesNames => ["Plan", "Actual"];

    /// <summary>
    /// Its two series' cached values; <see langword="null"/> is a blank. Plan is one run; Actual is
    /// two runs either side of March and a lone July point.
    /// </summary>
    internal static IReadOnlyList<IReadOnlyList<double?>> AreaValues =>
    [
        [30.0, 45.0, 20.0, 35.0, 50.0, 40.0, 25.0],
        [-15.0, 25.0, null, 40.0, -10.0, null, 20.0],
    ];

    /// <summary>
    /// Its value-axis labels: §5 over −15…50 gives <c>axisMin −20</c>, <c>axisMax 60</c>,
    /// <c>unit 10</c>, through General.
    /// </summary>
    internal static IReadOnlyList<string> AreaValueLabels =>
        ["-20", "-10", "0", "10", "20", "30", "40", "50", "60"];

    /// <summary>The combo chart's title.</summary>
    internal const string AreaComboTitle = "Capacity and demand";

    /// <summary>The combo's five categories.</summary>
    internal static IReadOnlyList<string> AreaComboCategories => ["W1", "W2", "W3", "W4", "W5"];

    /// <summary>The combo's area series' values — every one positive, so §5 step 3 forces the zero.</summary>
    internal static IReadOnlyList<double> AreaComboValues => [24.0, 30.0, 36.0, 30.0, 33.0];

    /// <summary>The combo's line series' values — inside the area's range, so they move no axis.</summary>
    internal static IReadOnlyList<double> AreaComboLineValues => [18.0, 27.0, 34.0, 26.0, 31.0];

    /// <summary>
    /// The combo's value-axis labels: §5 over 24…36 forces the zero, pads 36 to 37.8 and snaps to
    /// <c>0 … 40</c> at <c>unit 5</c> — and the line's 18…34 inside that range moves none of it.
    /// </summary>
    internal static IReadOnlyList<string> AreaComboValueLabels =>
        ["0", "5", "10", "15", "20", "25", "30", "35", "40"];

    // ------------------------------------------------- CHT/no-cache-detect ---

    /// <summary>The name of the series §2 reads as no-data.</summary>
    internal const string NoCacheSeriesName = "forecast";

    /// <summary>The value-axis labels of a chart without a number — §5 step 1's 0 … 1.2 by 0.2.</summary>
    internal static IReadOnlyList<string> EmptyChartLabels =>
        ["0", "0.2", "0.4", "0.6", "0.8", "1", "1.2"];

    // ------------------------------------------------- CHT/line-markers-gaps ---

    /// <summary>§3.2's polyline width, in points.</summary>
    internal const double SeriesLineWidthPt = 1.5;

    /// <summary>§9's line sample length, in points.</summary>
    internal const double LegendLineSamplePt = 19.20;

    /// <summary>The line fixture's three sheets, in workbook order — one per §6 rule.</summary>
    internal static IReadOnlyList<string> LineSheets => ["Gap", "Zero", "Span"];

    /// <summary>
    /// The line fixture's cached values; <see langword="null"/> is a blank. The README derives every
    /// vertex below from these.
    /// </summary>
    internal static IReadOnlyList<IReadOnlyList<double?>> LineValues =>
    [
        [12.0, 15.0, null, 18.0, 16.0, 20.0],
        [8.0, null, 10.0, null, 9.0, 11.0],
        [5.0, 7.0, 6.0, 9.0, 8.0, 10.0],
    ];

    /// <summary>
    /// Its value-axis labels: §5 over 5…20 — and over 0…20 on the zero sheet, which comes to the same
    /// — gives <c>axisMin 0</c> (step 3's include-zero, §11's line F7), <c>axisMax 25</c>,
    /// <c>unit 5</c>.
    /// </summary>
    internal static IReadOnlyList<string> LineValueLabels => ["0", "5", "10", "15", "20", "25"];

    /// <summary>The line fixture's value-axis maximum, for <c>y(v)</c>.</summary>
    internal const double LineAxisMax = 25.0;

    // ------------------------------------------------ CHT/series-color-cycle ---

    /// <summary>
    /// §7's colours for eighteen series in a part with no chart-style part, in series order: four steps
    /// between dark and light for the three groups, worked out from the theme's six accents. Each is the
    /// colour Excel draws.
    /// </summary>
    internal static IReadOnlyList<Rgba> CycleColors =>
    [
        Rgba.FromRgb(0x33, 0x58, 0x99),
        Rgba.FromRgb(0xBA, 0x61, 0x24),
        Rgba.FromRgb(0x81, 0x81, 0x81),
        Rgba.FromRgb(0xC8, 0x96, 0x00),
        Rgba.FromRgb(0x46, 0x79, 0xA7),
        Rgba.FromRgb(0x56, 0x87, 0x36),
        Rgba.FromRgb(0x3F, 0x6A, 0xB7),
        Rgba.FromRgb(0xDE, 0x75, 0x2D),
        Rgba.FromRgb(0x9A, 0x9A, 0x9A),
        Rgba.FromRgb(0xEF, 0xB3, 0x00),
        Rgba.FromRgb(0x55, 0x91, 0xC7),
        Rgba.FromRgb(0x68, 0xA2, 0x42),
        Rgba.FromRgb(0x79, 0x91, 0xCE),
        Rgba.FromRgb(0xF0, 0x99, 0x71),
        Rgba.FromRgb(0xB5, 0xB5, 0xB5),
        Rgba.FromRgb(0xFF, 0xCA, 0x69),
        Rgba.FromRgb(0x84, 0xAE, 0xDC),
        Rgba.FromRgb(0x90, 0xBB, 0x7A),
    ];

    /// <summary>The same for sixteen series, whose groups stand one step dark, on the accent, one step light.</summary>
    internal static IReadOnlyList<Rgba> SixteenColors =>
    [
        Rgba.FromRgb(0x37, 0x5D, 0xA1),
        Rgba.FromRgb(0xC4, 0x66, 0x27),
        Rgba.FromRgb(0x88, 0x88, 0x88),
        Rgba.FromRgb(0xD3, 0x9E, 0x00),
        Rgba.FromRgb(0x4A, 0x7F, 0xB0),
        Rgba.FromRgb(0x5B, 0x8E, 0x39),
        Rgba.FromRgb(0x44, 0x72, 0xC4),
        Rgba.FromRgb(0xED, 0x7D, 0x31),
        Rgba.FromRgb(0xA5, 0xA5, 0xA5),
        Rgba.FromRgb(0xFF, 0xC0, 0x00),
        Rgba.FromRgb(0x5B, 0x9B, 0xD5),
        Rgba.FromRgb(0x70, 0xAD, 0x47),
        Rgba.FromRgb(0xA7, 0xB5, 0xDB),
        Rgba.FromRgb(0xF4, 0xB9, 0xA4),
        Rgba.FromRgb(0xCB, 0xCB, 0xCB),
        Rgba.FromRgb(0xFF, 0xD9, 0xA0),
    ];

    /// <summary>
    /// How many of the eighteen entries §9 draws: the ten-row frame's one column holds seven — the rest
    /// clipped, W4012.
    /// </summary>
    internal const int CycleLegendEntriesDrawn = 7;

    // ------------------------------------------------ CHT/pie-firstsliceang ---

    /// <summary>The theme accents every render fixture's theme declares, in §7's <c>k</c> order.</summary>
    internal static IReadOnlyList<Rgba> Accents =>
    [
        Rgba.FromRgb(0x44, 0x72, 0xC4),
        Rgba.FromRgb(0xED, 0x7D, 0x31),
        Rgba.FromRgb(0xA5, 0xA5, 0xA5),
        Rgba.FromRgb(0xFF, 0xC0, 0x00),
        Rgba.FromRgb(0x5B, 0x9B, 0xD5),
        Rgba.FromRgb(0x70, 0xAD, 0x47),
    ];

    /// <summary>Chart A's title.</summary>
    internal const string PieAngleTitle = "Share by region";

    /// <summary>Chart A's categories, in point order — the legend's entries, top to bottom.</summary>
    internal static IReadOnlyList<string> PieAngleCategories => ["North", "East", "South", "West"];

    /// <summary>
    /// Chart A's slice colours, in point order: the cycle at points 0 and 2, the two <c>c:dPt</c>
    /// fills at 1 and 3.
    /// </summary>
    internal static IReadOnlyList<Rgba> PieAngleColours =>
    [
        Rgba.FromRgb(0x44, 0x72, 0xC4),
        Rgba.FromRgb(0x70, 0x30, 0xA0),
        Rgba.FromRgb(0xA5, 0xA5, 0xA5),
        Rgba.FromRgb(0x00, 0xB0, 0x50),
    ];

    /// <summary>
    /// Chart A's slice boundaries, clockwise from 12 o'clock: <c>A0 = 90</c>, then sweeps of
    /// <c>40/100 × 360 = 144</c>, 72, 90 and 54 — the last boundary 450, which is 90 again.
    /// </summary>
    internal static IReadOnlyList<double> PieAngleBoundaries => [90.0, 234.0, 306.0, 36.0, 90.0];

    /// <summary>Chart A's segment count per slice: <c>⌈θ / 90°⌉</c> — 144° is two, 90° exactly is one.</summary>
    internal static IReadOnlyList<int> PieAngleSegments => [2, 1, 1, 1];

    /// <summary>Chart A's one exploded slice, the third.</summary>
    internal const int PieAngleExploded = 2;

    /// <summary>How far it moves: a quarter of the radius.</summary>
    internal const double PieAngleExplosion = 22.58;

    /// <summary>Chart A's plot top: the frame's 141.12 and the 40.7 pt the title takes.</summary>
    internal const double PieAnglePlotTop = 181.8182;

    /// <summary>Chart A's plot height: the frame's bottom edge less §4 step 1's 11 pt, less that top.</summary>
    internal const double PieAnglePlotHeight = 180.6218;

    /// <summary>Chart A's centre, which its legend moves to the left.</summary>
    internal const double PieAngleCentreX = 183.1808;

    /// <summary>Chart A's radius: half the plot's height, its shorter side.</summary>
    internal const double PieAngleRadius = 90.3109;

    /// <summary>Chart B's categories, in point order.</summary>
    internal static IReadOnlyList<string> PieSignCategories => ["Alpha", "Beta", "Gamma", "Delta", "Epsilon"];

    /// <summary>
    /// Chart B's three slices' colours, in point order — points 0, 1 and 4, so the cycle's
    /// accents 1, 2 and 5: the zero and the error kept the two between.
    /// </summary>
    internal static IReadOnlyList<Rgba> PieSignSliceColours =>
    [
        Rgba.FromRgb(0x44, 0x72, 0xC4),
        Rgba.FromRgb(0xED, 0x7D, 0x31),
        Rgba.FromRgb(0x5B, 0x9B, 0xD5),
    ];

    /// <summary>Chart B's boundaries: <c>A0 = 0</c>, then 30, |−20| and 50 of 100 — 108°, 72° and 180°.</summary>
    internal static IReadOnlyList<double> PieSignBoundaries => [0.0, 108.0, 180.0, 0.0];

    /// <summary>Chart B's centre: the plot <c>(61.4, 166.64) 290.48 × 186.263</c> over a one-row bottom legend.</summary>
    internal static (double X, double Y) PieSignCentre => (206.64, 259.7715);

    /// <summary>Chart B's radius: <c>186.263/2</c>.</summary>
    internal const double PieSignRadius = 93.1315;

    /// <summary>Chart C's centre: no title and no legend, so the frame's own.</summary>
    internal static (double X, double Y) PieWholeCentre => (206.64, 213.72);

    /// <summary>Chart C's radius: half the frame's 232.32 less §4 step 1's 11 pt on both sides.</summary>
    internal const double PieWholeRadius = 105.16;

    // ------------------------------------------------- CHT/scatter-styles ---

    /// <summary>The workbook carrying §3.5's <c>none</c> style alone, which desktop Excel refuses.</summary>
    internal const string ScatterNoneWorkbook = "none.xlsx";

    /// <summary>Its golden, beside <c>expected.ir.json</c>.</summary>
    internal const string ScatterNoneGolden = "none.expected.ir.json";

    /// <summary><c>input.xlsx</c>'s sheets, one chart and one page each, in workbook order.</summary>
    internal static IReadOnlyList<string> ScatterSheets =>
        ["Marker", "Line", "LineMarker", "Smooth", "SmoothMarker", "TextX", "Dates"];

    /// <summary><c>alpha</c>'s points on the style sheets, in <c>idx</c> order — x doubles back.</summary>
    internal static IReadOnlyList<(double X, double Y)> Alpha => [(1, 2), (3, 3), (2, 5), (5, 4), (4, 6)];

    /// <summary><c>beta</c>'s plotted points on the style sheets — <c>idx</c> 3 has no y and is not one.</summary>
    internal static IReadOnlyList<(double X, double Y)> Beta => [(1.5, 1), (2.5, 2.5), (3.5, 1.5), (5.5, 3.5), (6.5, 2)];

    /// <summary>
    /// The style sheets' <c>rect_plot</c>: §4 steps 1–5 over a 312.48 × 232.32 pt frame at (50.4, 170.16) — the
    /// four margins desktop Excel itself leaves, to a tenth of a point.
    /// </summary>
    internal static (double X, double Y, double W, double H) StylePlot => (71.2457, 210.9618, 219.6673, 166.4636);

    /// <summary>
    /// The top of the style sheets' horizontal scale: §5 over x 1 … 6.5 pads to 6.825, and the room the
    /// 220 pt wide plot has for its labels makes the unit 2 — 0 … 8.
    /// </summary>
    internal const double StyleTopX = 8.0;

    /// <summary>The top of their vertical scale: §5 over y 1 … 6 pads to 6.3, unit 1 — 0 … 7.</summary>
    internal const double StyleTopY = 7.0;

    /// <summary>The style sheets' labels on the vertical axis.</summary>
    internal static IReadOnlyList<string> StyleLabels => ["0", "1", "2", "3", "4", "5", "6", "7"];

    /// <summary>The style sheets' labels on the horizontal axis.</summary>
    internal static IReadOnlyList<string> StyleLabelsAcross => ["0", "2", "4", "6", "8"];

    /// <summary>The <c>TextX</c> sheet's <c>rect_plot</c> — narrower: its legend holds <c>gamma</c>.</summary>
    internal static (double X, double Y, double W, double H) TextXPlot => (71.2457, 210.9618, 211.7864, 166.4636);

    /// <summary>The <c>Dates</c> sheet's <c>rect_plot</c> — both axis titles take a band.</summary>
    internal static (double X, double Y, double W, double H) DatesPlot => (100.9939, 210.9618, 179.2380, 136.7153);

    /// <summary>
    /// The <c>Dates</c> sheet's horizontal labels: §5 over 2 … 22 with room for five divisions gives 0 … 25 at
    /// 5, formatted <c>d-mmm</c> through FS-02 on the workbook's 1904 date system, whose serial 0 is 1 January 1904.
    /// </summary>
    internal static IReadOnlyList<string> DateLabels => ["1-Jan", "6-Jan", "11-Jan", "16-Jan", "21-Jan", "26-Jan"];
}
