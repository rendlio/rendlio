using Rendlio.Model;

namespace Rendlio.Charts.Tests;

/// <summary>The four <c>CHT/</c> render fixtures, by id.</summary>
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

    /// <summary>§2's no-data series and §5 step 1's empty chart.</summary>
    internal const string NoCacheDetect = "CHT/no-cache-detect";
}

/// <summary>
/// What FS-05 says the four render fixtures should come back as, computed by hand from the sections
/// that state the rules.
/// </summary>
/// <remarks>
/// <b>Hand-computed, not read back.</b> Every number here is derived in the fixture's own README
/// from §3.1 steps 1–4 and §5 steps 1–8, and copied here; nothing in this file is produced by
/// running the engine. A value that disagrees with the engine is a defect in one of them, and which
/// one is a question the README's arithmetic answers.
/// </remarks>
internal static class ChartFixtureExpectations
{
    /// <summary>§4 step 1's chart-area border colour.</summary>
    internal static Rgba FrameBorder { get; } = Rgba.FromRgb(217, 217, 217);

    /// <summary>§5's major-gridline colour.</summary>
    internal static Rgba Gridline { get; } = Rgba.FromRgb(217, 217, 217);

    /// <summary>§7's chart text colour.</summary>
    internal static Rgba TextColor { get; } = Rgba.FromRgb(89, 89, 89);

    /// <summary>§7's size for every chart text that is not the title, in points.</summary>
    internal const double TextSizePt = 9.0;

    /// <summary>§9's legend sample square, in points.</summary>
    /// <remarks>
    /// Stated here as well as in the renderer because it is the discriminator these assertions read
    /// a chart by: a legend sample and a plotted bar are both a filled rectangle in the series'
    /// colour, and the sample is the one whose side is this. 4.94 pt is §9's measured swatch, so a
    /// row below that still said 7.5 would silently stop matching anything and count zero bars.
    /// </remarks>
    internal const double LegendSamplePt = 4.94;

    // ------------------------------------------- CHT/column-clustered-basic ---

    /// <summary>The column fixture's chart title.</summary>
    internal const string ColumnTitle = "Regional revenue";

    /// <summary>Its value-axis title — §10's upright stack.</summary>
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
    /// Its value-axis labels: §5 over −400…600 gives <c>axisMin −600</c>, <c>axisMax 800</c>,
    /// <c>unit 200</c>, through General.
    /// </summary>
    internal static IReadOnlyList<string> BarValueLabels =>
        ["-600", "-400", "-200", "0", "200", "400", "600", "800"];

    // ------------------------------------------- CHT/axis-autoscale-matrix ---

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
        { "NoData", ["0", "0.1", "0.2", "0.3", "0.4", "0.5", "0.6", "0.7", "0.8", "0.9", "1"] },
    };

    // ------------------------------------------------- CHT/no-cache-detect ---

    /// <summary>The name of the series §2 reads as no-data.</summary>
    internal const string NoCacheSeriesName = "forecast";

    /// <summary>The empty chart's value-axis labels — §5 step 1's 0…1 at 0.1.</summary>
    internal static IReadOnlyList<string> EmptyChartLabels =>
        ["0", "0.1", "0.2", "0.3", "0.4", "0.5", "0.6", "0.7", "0.8", "0.9", "1"];
}
