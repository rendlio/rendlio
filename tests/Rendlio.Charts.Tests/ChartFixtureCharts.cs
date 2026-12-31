using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Charts.Tests;

/// <summary>
/// What each <c>CHT/</c> render fixture's README states about its charts, as
/// <see cref="ChartExpectation"/>s — the inputs <see cref="ChartFixtureAssertions"/> holds every
/// conversion to.
/// </summary>
/// <remarks>
/// <para>
/// <b>Transcribed from the READMEs, not read back off a run.</b> Every rectangle, scale and colour
/// here is derived in the fixture's README from the FS-05 section that states it — §4 steps 1–5 for
/// the rectangles, §5 steps 1–8 for the scales, §7 for the colours — and copied here. A number that
/// disagrees with the conversion is a defect in one of the two, and the README's arithmetic is what
/// says which.
/// </para>
/// <para>
/// <b>Page points.</b> Every fixture's frames are anchored where a Letter page holds them whole at
/// scale 1 — but those of <c>CHT/category-label-skip</c>, which end one column past it — so a frame's page rectangle is its sheet rectangle moved by the page's 50.4 pt and 54 pt
/// margins.
/// </para>
/// </remarks>
internal static class ChartFixtureCharts
{
    /// <summary>The render fixtures S1–S8 run over, each with the charts its README states.</summary>
    internal static IReadOnlyList<string> Fixtures =>
    [
        ChartRenderFixtures.ColumnClusteredBasic,
        ChartRenderFixtures.BarClusteredNegative,
        ChartRenderFixtures.AxisAutoscaleMatrix,
        ChartRenderFixtures.NoCacheDetect,
        ChartRenderFixtures.LineMarkersGaps,
        ChartRenderFixtures.SeriesColorCycle,
        ChartRenderFixtures.AxisExplicit,
        ChartRenderFixtures.CategoryLabelSkip,
        ChartRenderFixtures.LegendPositions,
        ChartRenderFixtures.NumFmtSourceLinked,
        ChartRenderFixtures.TitleLegendText,
        ChartRenderFixtures.UnsupportedDetect,
        ChartRenderFixtures.AreaBasic,
        ChartRenderFixtures.PieFirstSliceAng,
        ChartRenderFixtures.ScatterStyles,
        ChartRenderFixtures.ChartsheetChart,
    ];

    /// <summary>§7's chart text colour, which every title here is drawn in unless a run says otherwise.</summary>
    private static readonly Rgba Black = ChartFixtureExpectations.TextColor;

    /// <summary>The render theme's six accents, in §7's <c>k</c> order.</summary>
    private static readonly Rgba[] Accent =
    [
        Rgba.FromRgb(0x44, 0x72, 0xC4),
        Rgba.FromRgb(0xED, 0x7D, 0x31),
        Rgba.FromRgb(0xA5, 0xA5, 0xA5),
        Rgba.FromRgb(0xFF, 0xC0, 0x00),
        Rgba.FromRgb(0x5B, 0x9B, 0xD5),
        Rgba.FromRgb(0x70, 0xAD, 0x47),
    ];

    /// <summary>
    /// §7's cycle for series 7–16 over that theme: the darker band (<c>L' = 0.60 × L</c>) for 7–12,
    /// then the lighter one (<c>L' = 0.80 × L + 0.20</c>) — derived in
    /// <c>CHT/legend-positions</c>' README.
    /// </summary>
    private static readonly Rgba[] Variant =
    [
        Rgba.FromRgb(0x26, 0x44, 0x78),
        Rgba.FromRgb(0x9E, 0x48, 0x0E),
        Rgba.FromRgb(0x63, 0x63, 0x63),
        Rgba.FromRgb(0x99, 0x73, 0x00),
        Rgba.FromRgb(0x25, 0x5E, 0x91),
        Rgba.FromRgb(0x43, 0x68, 0x2B),
        Rgba.FromRgb(0x69, 0x8E, 0xD0),
        Rgba.FromRgb(0xF1, 0x97, 0x5A),
        Rgba.FromRgb(0xB7, 0xB7, 0xB7),
        Rgba.FromRgb(0xFF, 0xCD, 0x33),
    ];

    /// <summary>
    /// A frame six default columns wide and — unless <paramref name="h"/> says otherwise — sixteen
    /// default rows tall, at a page origin.
    /// </summary>
    private static IrRect Frame(double x, double y, double h = 232.32) => new(x, y, 312.48, h);

    /// <summary>
    /// The plot rectangle a frame holds, from how far it stands from the frame's four sides.
    /// </summary>
    /// <remarks>
    /// <b>The four distances are Excel's, not this engine's.</b> They were read from desktop Excel itself at
    /// build 16.0.20625.20254 — <c>PlotArea.InsideLeft</c> and its three siblings, of these very workbooks,
    /// on the day the layout was calibrated — and they hold whatever the frame's own size is, which is why
    /// they are stated instead of a rectangle. Where a line below says "ours", Excel's own number answers a different question and the line says which.
    /// </remarks>
    private static IrRect Inside(IrRect frame, double left, double top, double right, double bottom) =>
        new(frame.X + left, frame.Y + top, frame.W - left - right, frame.H - top - bottom);

    /// <summary>One title run at §7's 18 pt in §7's colour.</summary>
    private static IReadOnlyList<TitleRun> Plain(string text) => [new TitleRun(text, 18.0, Black)];

    /// <summary>Labels as their invariant text.</summary>
    private static string[] Labels(params string[] labels) => labels;

    /// <summary>The charts the README of <paramref name="fixture"/> states.</summary>
    /// <param name="fixture">One of <see cref="Fixtures"/>.</param>
    /// <returns>The charts, in workbook order.</returns>
    /// <exception cref="ArgumentOutOfRangeException">No such fixture.</exception>
    internal static IReadOnlyList<ChartExpectation> For(string fixture) => fixture switch
    {
        ChartRenderFixtures.ColumnClusteredBasic => ColumnClusteredBasic,
        ChartRenderFixtures.BarClusteredNegative => BarClusteredNegative,
        ChartRenderFixtures.AxisAutoscaleMatrix => AxisAutoscaleMatrix,
        ChartRenderFixtures.NoCacheDetect => NoCacheDetect,
        ChartRenderFixtures.LineMarkersGaps => LineMarkersGaps,
        ChartRenderFixtures.SeriesColorCycle => SeriesColorCycle,
        ChartRenderFixtures.AxisExplicit => AxisExplicit,
        ChartRenderFixtures.CategoryLabelSkip => CategoryLabelSkip,
        ChartRenderFixtures.LegendPositions => LegendPositions,
        ChartRenderFixtures.NumFmtSourceLinked => NumFmtSourceLinked,
        ChartRenderFixtures.TitleLegendText => TitleLegendText,
        ChartRenderFixtures.UnsupportedDetect => UnsupportedDetect,
        ChartRenderFixtures.AreaBasic => AreaBasic,
        ChartRenderFixtures.PieFirstSliceAng => PieFirstSliceAng,
        ChartRenderFixtures.ScatterStyles => ScatterStyles,
        ChartRenderFixtures.ChartsheetChart => ChartsheetChart,
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "No README expectations for this fixture."),
    };

    // ------------------------------------------- CHT/column-clustered-basic ---

    private static IReadOnlyList<ChartExpectation> ColumnClusteredBasic =>
    [
        new("Revenue", "Revenue 1", 0, Frame(50.4, 141.12), Inside(Frame(50.4, 141.12), 68.3, 40.8, 54.3, 25.1))
        {
            Title = Plain(ChartFixtureExpectations.ColumnTitle),
            Legend = new LegendExpectation(
                LegendSide.Right,
                [new("2024", Accent[0]), new("2025", Accent[1]), new("2026", Accent[2])]),
            ValueAxis = new ValueAxisExpectation(0.0, 1800.0, 200.0, ChartFixtureExpectations.ColumnValueLabels),
            Gridlines = true,
            Series = [new("2024", Accent[0], 4), new("2025", Accent[1], 4), new("2026", Accent[2], 4)],
        },
    ];

    // ---------------------------------------------- CHT/chartsheet-chart ---

    /// <summary>The sibling's chart on a chart sheet: its frame is the anchor's own 648 × 432 pt at the body's corner.</summary>
    private static IReadOnlyList<ChartExpectation> ChartsheetChart =>
    [
        ColumnClusteredBasic[0] with
        {
            Sheet = "Chart",
            FrameName = "Chart 1",
            Page = 1,
            Frame = ChartsheetFrame,
            Plot = Inside(ChartsheetFrame, 68.3, 40.8, 54.3, 25.1),
        },
    ];

    private static IrRect ChartsheetFrame => new(50.4, 54.0, 648.0, 432.0);

    // ------------------------------------------- CHT/bar-clustered-negative ---

    private static IReadOnlyList<ChartExpectation> BarClusteredNegative =>
    [
        new("Variance", "Variance 1", 0, Frame(50.4, 141.12), Inside(Frame(50.4, 141.12), 18.6, 40.8, 34.7, 49.1), Transposed: true)
        {
            Title = Plain(ChartFixtureExpectations.BarTitle),
            Legend = new LegendExpectation(LegendSide.Bottom, [new("Actual", Accent[1]), new("Plan", Accent[0])]),
            ValueAxis = new ValueAxisExpectation(-600.0, 800.0, 200.0, ChartFixtureExpectations.BarValueLabels, MaxMin: true),
            Series = [new("Plan", Accent[0], 2), new("Actual", Accent[1], 2)],
            HollowBars = 4,
        },
    ];

    // ------------------------------------------- CHT/axis-autoscale-matrix ---

    private static IReadOnlyList<ChartExpectation> AxisAutoscaleMatrix =>
    [
        Autoscale(0, "Single", 25.9, 25.1, new(0.0, 45.0, 5.0, Labels("0", "5", "10", "15", "20", "25", "30", "35", "40", "45")), 1),
        Autoscale(1, "Negatives", 29.0, 11.1, new(-60.0, 0.0, 10.0, Labels("-60", "-50", "-40", "-30", "-20", "-10", "0")), 0, hollow: 3),
        Autoscale(2, "Crossing", 29.0, 11.1, new(-20.0, 50.0, 10.0, Labels("-20", "-10", "0", "10", "20", "30", "40", "50")), 2, hollow: 1),
        Autoscale(3, "Tiny", 43.7, 25.1, new(0.0, 0.003, 0.0005, Labels("0", "0.0005", "0.001", "0.0015", "0.002", "0.0025", "0.003")), 3),
        Autoscale(4, "Huge", 51.3, 25.1, new(0.0, 3e6, 5e5, Labels("0", "500000", "1000000", "1500000", "2000000", "2500000", "3000000")), 3),
        Autoscale(5, "Explicit", 25.9, 25.1, new(10.0, 90.0, 40.0, Labels("10", "50", "90")), 3),
        Autoscale(6, "Logarithmic", 31.0, 25.1, new(0.0, 120.0, 20.0, Labels("0", "20", "40", "60", "80", "100", "120")), 3),

        // A cache stating ptCount 0 is a grid of one header row, so this frame sits three rows
        // higher than the others' and its plot is §4 step 1's empty scale's.
        new("NoData", "NoData 1", 7, Frame(50.4, 83.04), Inside(Frame(50.4, 83.04), 28.4, 40.8, 11.0, 25.1))
        {
            Title = Plain("NoData"),
            ValueAxis = new ValueAxisExpectation(0.0, 1.0, 0.1, ChartFixtureExpectations.EmptyChartLabels),
            Gridlines = true,
            Series = [new(ChartFixtureExpectations.AutoscaleSeriesName, Accent[0], 0)],
        },
    ];

    private static ChartExpectation Autoscale(int page, string sheet, double left, double bottom, ValueAxisExpectation axis, int bars, int hollow = 0) =>
        new(sheet, sheet + " 1", page, Frame(50.4, 126.60), Inside(Frame(50.4, 126.60), left, 40.8, 11.0, bottom))
        {
            Title = Plain(sheet),
            ValueAxis = axis,
            Gridlines = true,
            Series = [new(ChartFixtureExpectations.AutoscaleSeriesName, Accent[0], bars)],
            HollowBars = hollow,
        };

    // ------------------------------------------------- CHT/no-cache-detect ---

    private static IReadOnlyList<ChartExpectation> NoCacheDetect =>
    [
        new("NoCache", "NoCache 1", 0, Frame(50.4, 126.60), Inside(Frame(50.4, 126.60), 31.0, 11.1, 74.6, 25.1))
        {
            Legend = new LegendExpectation(LegendSide.Right, [new("measured", Accent[0]), new("forecast", Accent[1])]),
            ValueAxis = new ValueAxisExpectation(0.0, 250.0, 50.0, Labels("0", "50", "100", "150", "200", "250")),
            Series = [new("measured", Accent[0], 3), new(ChartFixtureExpectations.NoCacheSeriesName, Accent[1], 0)],
            NoCacheSeries = [ChartFixtureExpectations.NoCacheSeriesName],
        },
        new("Empty", "Empty 1", 1, Frame(50.4, 83.04), new IrRect(0.0, 0.0, 0.0, 0.0)),
    ];

    // ------------------------------------------------- CHT/line-markers-gaps ---

    /// <summary>The line fixture's three series, as §9's samples and §7's colours.</summary>
    private static readonly IReadOnlyList<LegendEntryExpectation> NorthSouthEast =
        [new("north", Accent[0]), new("south", Accent[1]), new("east", Accent[2])];

    /// <summary>
    /// One page per §6 rule. A line series' marks are its polylines — one per run of numeric
    /// points — and its markers, one per point drawn, as the README's §6 table counts them:
    /// <c>Gap</c>'s north is two runs and five circles, its south one run and four squares, and
    /// under <c>zero</c> every substituted 0 is a point with a marker of its own. A filled marker is two
    /// marks, its fill and its edge in the series' colour; east's x is one.
    /// </summary>
    private static IReadOnlyList<ChartExpectation> LineMarkersGaps =>
    [
        LineRule(0, "Gap", north: 2 + (2 * 5), south: 1 + (2 * 4), east: 1 + 6),
        LineRule(1, "Zero", north: 1 + (2 * 6), south: 1 + (2 * 6), east: 1 + 6),
        LineRule(2, "Span", north: 1 + (2 * 5), south: 1 + (2 * 4), east: 1 + 6),
    ];

    private static ChartExpectation LineRule(int page, string sheet, int north, int south, int east) =>
        new(sheet, sheet + " 1", page, Frame(50.4, 170.16), Inside(Frame(50.4, 170.16), 25.9, 11.1, 70.0, 25.1))
        {
            Legend = new LegendExpectation(LegendSide.Right, NorthSouthEast, LineSamples: true),
            ValueAxis = new ValueAxisExpectation(0.0, 25.0, 5.0, ChartFixtureExpectations.LineValueLabels),
            Gridlines = true,
            Series = [new("north", Accent[0], north), new("south", Accent[1], south), new("east", Accent[2], east)],
        };

    // -------------------------------------------------------- CHT/area-basic ---

    private static IReadOnlyList<ChartExpectation> AreaBasic =>
    [
        new("Regions", "Regions 1", 0, Frame(50.4, 184.68), Inside(Frame(50.4, 184.68), 29.0, 40.8, 59.7, 11.1))
        {
            Title = Plain("Plan and actual"),
            Legend = new LegendExpectation(LegendSide.Right, [new("Plan", Accent[0]), new("Actual", Accent[1])]),
            ValueAxis = new ValueAxisExpectation(-20.0, 60.0, 10.0, Labels("-20", "-10", "0", "10", "20", "30", "40", "50", "60")),
            Gridlines = true,

            // One polygon per run of numeric points: Plan's one, Actual's Jan-Feb and Apr-May.
            Series = [new("Plan", Accent[0], 1), new("Actual", Accent[1], 2)],
        },
        new("Combo", "Combo 1", 1, Frame(50.4, 155.64), Inside(Frame(50.4, 155.64), 25.9, 40.8, 11.0, 25.1))
        {
            Title = Plain("Capacity and demand"),
            ValueAxis = new ValueAxisExpectation(0.0, 40.0, 5.0, Labels("0", "5", "10", "15", "20", "25", "30", "35", "40")),
            Gridlines = true,
            Series = [new("Capacity", Accent[0], 1), new("Demand", Accent[1], 1)],
        },
    ];

    // ------------------------------------------------ CHT/pie-firstsliceang ---

    /// <summary>
    /// Three pies. Excel reports a pie's plot as the square it fills; these are the rectangle that square is
    /// centred in, so its two sides differ from Excel's by one and the same amount. A pie has no value axis and its marks are its slices, so S6's row is one wedge per
    /// drawn point, in that point's colour.
    /// </summary>
    private static IReadOnlyList<ChartExpectation> PieFirstSliceAng =>
    [
        new("Angles", "Angles 1", 0, Frame(50.4, 141.12), Inside(Frame(50.4, 141.12), 11.0, 40.7, 57.8, 11.0))
        {
            Title = Plain(ChartFixtureExpectations.PieAngleTitle),
            Legend = new LegendExpectation(
                LegendSide.Right,
                [
                    .. ChartFixtureExpectations.PieAngleCategories
                        .Zip(ChartFixtureExpectations.PieAngleColours, static (name, color) => new LegendEntryExpectation(name, color)),
                ]),
            Series =
            [
                .. ChartFixtureExpectations.PieAngleCategories
                    .Zip(ChartFixtureExpectations.PieAngleColours, static (name, color) => new SeriesExpectation(name, color, 1)),
            ],
        },
        new("Signs", "Signs 1", 1, Frame(50.4, 155.64), Inside(Frame(50.4, 155.64), 11.0, 11.0, 11.0, 35.1))
        {
            Legend = new LegendExpectation(
                LegendSide.Bottom,
                [
                    .. ChartFixtureExpectations.PieSignCategories
                        .Zip(ChartFixtureExpectations.Accents, static (name, color) => new LegendEntryExpectation(name, color)),
                ]),
            Series = [new("Alpha", Accent[0], 1), new("Beta", Accent[1], 1), new("Epsilon", Accent[4], 1)],
        },
        new("Whole", "Whole 1", 2, Frame(50.4, 97.56), Inside(Frame(50.4, 97.56), 11.0, 11.0, 11.0, 11.0))
        {
            Series = [new("Only", Accent[0], 1)],
        },
    ];

    // --------------------------------------------------- CHT/scatter-styles ---

    /// <summary>
    /// Seven scatters over two series. Whatever the style, alpha is one polyline and beta two (its blank is
    /// at idx 3), and each has five markers.
    /// </summary>
    private static IReadOnlyList<ChartExpectation> ScatterStyles =>
    [
        Scatter(0, "Marker", 71.9),
        Scatter(1, "Line", 71.9),
        Scatter(2, "LineMarker", 71.9),
        Scatter(3, "Smooth", 71.9),
        Scatter(4, "SmoothMarker", 71.9),
        Scatter(5, "TextX", 79.8) with
        {
            Legend = new LegendExpectation(
                LegendSide.Right,
                [new("alpha", Accent[0]), new("beta", Accent[1]), new("gamma", Accent[2])],
                LineSamples: true),
            NoCacheSeries = ["gamma"],
        },
        // Ours on the right: Excel labels this axis from the cells, which carry no date format.
        Scatter(6, "Dates", 83.0, left: 50.5, bottom: 54.8),
    ];

    /// <summary>A filled marker is a fill and an edge; the x and the star of <c>SmoothMarker</c> are strokes alone.</summary>
    private static int MarksPerMarker(string sheet) => sheet == "SmoothMarker" ? 1 : 2;

    private static ChartExpectation Scatter(
        int page,
        string sheet,
        double right,
        double left = 20.8,
        double bottom = 25.1) =>
        new(sheet, sheet + " 1", page, Frame(50.4, 170.16), Inside(Frame(50.4, 170.16), left, 40.8, right, bottom))
        {
            Title = Plain(sheet),
            Legend = new LegendExpectation(
                LegendSide.Right,
                [new("alpha", Accent[0]), new("beta", Accent[1])],
                LineSamples: true),
            ValueAxis = new ValueAxisExpectation(0.0, 7.0, 1.0, [.. ChartFixtureExpectations.StyleLabels]),
            Gridlines = true,
            Series =
            [
                new("alpha", Accent[0], 1 + (5 * MarksPerMarker(sheet))),
                new("beta", Accent[1], 2 + (5 * MarksPerMarker(sheet))),
            ],
        };

    // ------------------------------------------------ CHT/series-color-cycle ---

    /// <summary>
    /// Eighteen series in a ten-row frame: the legend's one column holds the first seven entries and the
    /// rest are clipped; each series is one run of four vertices and four markers.
    /// </summary>
    private static IReadOnlyList<ChartExpectation> SeriesColorCycle =>
    [
        new("Cycle", "Cycle 1", 0, Frame(50.4, 141.12, 145.2), Inside(Frame(50.4, 141.12, 145.2), 25.9, 11.1, 57.1, 25.1))
        {
            Legend = new LegendExpectation(
                LegendSide.Right,
                [
                    .. Enumerable.Range(0, ChartFixtureExpectations.CycleLegendEntriesDrawn)
                        .Select(static at => new LegendEntryExpectation(Number(at + 1), ChartFixtureExpectations.CycleColors[at])),
                ],
                LineSamples: true),
            ValueAxis = new ValueAxisExpectation(0.0, 25.0, 5.0, ChartFixtureExpectations.LineValueLabels),
            Gridlines = true,
            Series =
            [
                .. Enumerable.Range(0, ChartFixtureExpectations.CycleColors.Count)
                    .Select(static at => new SeriesExpectation(Number(at + 1), ChartFixtureExpectations.CycleColors[at], 1 + CycleMarks(at))),
            ],
        },
    ];

    /// <summary>
    /// How many marks four of series <paramref name="at"/>'s markers are: §8's cycle, whose x, star and
    /// plus (the fourth, fifth and seventh) are strokes alone and whose others are a fill and an edge.
    /// </summary>
    private static int CycleMarks(int at) => at % 8 is 3 or 4 or 6 ? 4 : 8;

    private static string Number(int value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);

    // --------------------------------------------------- CHT/axis-explicit ---

    private static IReadOnlyList<ChartExpectation> AxisExplicit =>
    [
        Explicit(0, "Bounds", 1, 126.60, 31.0, 40.8, 11.1, "min -40", new(-40.0, 100.0, 20.0, Labels("-40", "-20", "0", "20", "40", "60", "80", "100"))),
        Explicit(0, "Bounds", 2, 373.44, 31.0, 40.8, 25.1, "max 200", new(0.0, 200.0, 20.0, Labels("0", "20", "40", "60", "80", "100", "120", "140", "160", "180", "200"))),
        Explicit(1, "Units", 1, 126.60, 31.0, 40.8, 25.1, "majorUnit 25", new(0.0, 100.0, 25.0, Labels("0", "25", "50", "75", "100"))),
        Explicit(1, "Units", 2, 373.44, 34.0, 40.8, 11.1, "min -100, max 150", new(-100.0, 150.0, 50.0, Labels("-100", "-50", "0", "50", "100", "150"))),
        Explicit(2, "Stated", 1, 126.60, 25.9, 40.8, 25.1, "min 10, max 95, majorUnit 15", new(10.0, 95.0, 15.0, Labels("10", "25", "40", "55", "70", "85"))),
        Explicit(2, "Stated", 2, 373.44, 25.9, 54.8, 11.1, "maxMin", new(0.0, 90.0, 10.0, Labels("0", "10", "20", "30", "40", "50", "60", "70", "80", "90"), MaxMin: true)),
        Explicit(3, "Furniture", 1, 126.60, 11.0, 40.7, 25.1, "deleted value axis", new(0.0, 90.0, 10.0, Labels("0", "10", "20", "30", "40", "50", "60", "70", "80", "90"), Deleted: true)),

        // Ours: Excel draws this axis logarithmic, so its labels are other ones and 5 pt wider.
        Explicit(3, "Furniture", 2, 373.44, 31.0, 40.8, 25.1, "logBase 10", new(0.0, 600.0, 100.0, Labels("0", "100", "200", "300", "400", "500", "600")), series: "log value"),
    ];

    private static ChartExpectation Explicit(
        int page,
        string sheet,
        int number,
        double frameY,
        double left,
        double top,
        double bottom,
        string title,
        ValueAxisExpectation axis,
        string series = "value") =>
        new(sheet, sheet + " " + number.ToString(System.Globalization.CultureInfo.InvariantCulture), page, Frame(50.4, frameY), Inside(Frame(50.4, frameY), left, top, 11.0, bottom))
        {
            Title = Plain(title),
            ValueAxis = axis,
            Gridlines = true,
            Series = [new(series, Accent[0], 3)],
        };

    // --------------------------------------------- CHT/category-label-skip ---

    private static IReadOnlyList<ChartExpectation> CategoryLabelSkip =>
    [
        LabelSkip(1, 68.52, 25.9, 11.0, 61.7, "computed skip"),
        LabelSkip(2, 315.36, 32.9, 32.9, 25.1, "tickLblSkip 15, tickMarkSkip 6"),
    ];

    private static ChartExpectation LabelSkip(int number, double frameY, double left, double right, double bottom, string title) =>
        new("Labels", "Labels " + number.ToString(System.Globalization.CultureInfo.InvariantCulture), 0, Frame(258.72, frameY), Inside(Frame(258.72, frameY), left, 40.8, right, bottom))
        {
            Title = Plain(title),
            ValueAxis = new ValueAxisExpectation(0.0, 60.0, 10.0, Labels("0", "10", "20", "30", "40", "50", "60")),
            Gridlines = true,
            Series = [new("units", Accent[0], 60)],
        };

    // ------------------------------------------------- CHT/legend-positions ---

    private static readonly IReadOnlyList<LegendEntryExpectation> Abc =
        [new("Alpha", Accent[0]), new("Beta", Accent[1]), new("Gamma", Accent[2])];

    private static readonly IReadOnlyList<SeriesExpectation> AbcBars =
        [new("Alpha", Accent[0], 4), new("Beta", Accent[1], 4), new("Gamma", Accent[2], 4)];

    private static IReadOnlyList<ChartExpectation> LegendPositions =>
    [
        Legend(0, "Sides", 1, 141.12, 25.9, 40.8, 65.9, 25.1, "legend r", LegendSide.Right),
        Legend(0, "Sides", 2, 387.96, 80.8, 40.8, 11.0, 25.1, "legend l", LegendSide.Left),
        Legend(1, "Rows", 1, 141.12, 25.9, 64.9, 11.0, 25.1, "legend t", LegendSide.Top),
        Legend(1, "Rows", 2, 387.96, 25.9, 40.8, 11.0, 49.1, "legend b", LegendSide.Bottom),
        Legend(2, "Corner", 1, 141.12, 25.9, 95.1, 65.9, 31.1, "legend tr", LegendSide.TopRight),
        Legend(2, "Corner", 2, 387.96, 25.9, 40.8, 11.0, 25.1, "legend r, overlay", LegendSide.Overlay),

        // Ours on the right, for a legend whose names wrap: Excel keeps 122.9.
        new("Long", "Long 1", 3, Frame(50.4, 141.12), Inside(Frame(50.4, 141.12), 25.9, 40.8, 124.3, 25.1))
        {
            Title = Plain("long names"),
            Legend = new LegendExpectation(
                LegendSide.Right,
                [
                    new("Northern region, all channels", Accent[0]),
                    new("Southern region, retail only", Accent[1]),
                    new("Eastern region, online and retail", Accent[2]),
                ]),
            ValueAxis = new ValueAxisExpectation(0.0, 60.0, 10.0, Labels("0", "10", "20", "30", "40", "50", "60")),
            Gridlines = true,
            Series =
            [
                new("Northern region, all channels", Accent[0], 4),
                new("Southern region, retail only", Accent[1], 4),
                new("Eastern region, online and retail", Accent[2], 4),
            ],
        },
        new("Overflow", "Overflow 1", 4, Frame(50.4, 315.36), Inside(Frame(50.4, 315.36), 25.9, 40.8, 102.5, 25.1))
        {
            Title = Plain("sixteen entries"),
            Legend = new LegendExpectation(LegendSide.Right, [.. Enumerable.Range(0, 10).Select(at => new LegendEntryExpectation(Store(at), ChartFixtureExpectations.SixteenColors[at]))]),
            ValueAxis = new ValueAxisExpectation(0.0, 80.0, 10.0, Labels("0", "10", "20", "30", "40", "50", "60", "70", "80")),
            Gridlines = true,
            Series = [.. Enumerable.Range(0, 16).Select(at => new SeriesExpectation(Store(at), ChartFixtureExpectations.SixteenColors[at], 4))],
        },
    ];

    private static ChartExpectation Legend(
        int page,
        string sheet,
        int number,
        double frameY,
        double left,
        double top,
        double right,
        double bottom,
        string title,
        LegendSide side) =>
        new(sheet, sheet + " " + number.ToString(System.Globalization.CultureInfo.InvariantCulture), page, Frame(50.4, frameY), Inside(Frame(50.4, frameY), left, top, right, bottom))
        {
            Title = Plain(title),
            Legend = new LegendExpectation(side, Abc),
            ValueAxis = new ValueAxisExpectation(0.0, 60.0, 10.0, Labels("0", "10", "20", "30", "40", "50", "60")),
            Gridlines = true,
            Series = AbcBars,
        };

    private static string Store(int at) => "Store number " + (at + 1).ToString("00", System.Globalization.CultureInfo.InvariantCulture);

    // --------------------------------------------- CHT/numfmt-sourcelinked ---

    private static IReadOnlyList<ChartExpectation> NumFmtSourceLinked =>
    [
        // Ours: the cached code is a currency one and the cells carry none, which is what Excel re-reads.
        NumFmt(0, "Linked", 1, 126.60, 56.3, "linked to the cache", "revenue", 3, new(0.0, 3500.0, 500.0, Labels("$0.00", "$500.00", "$1,000.00", "$1,500.00", "$2,000.00", "$2,500.00", "$3,000.00", "$3,500.00"))),
        NumFmt(0, "Linked", 2, 373.44, 40.7, "explicit 0.0%", "share", 3, new(0.0, 0.9, 0.1, Labels("0.0%", "10.0%", "20.0%", "30.0%", "40.0%", "50.0%", "60.0%", "70.0%", "80.0%", "90.0%"))),
        NumFmt(1, "Dates", 1, 141.12, 28.4, "no numFmt anywhere", "ratio", 4, new(0.0, 1.4, 0.2, Labels("0", "0.2", "0.4", "0.6", "0.8", "1", "1.2", "1.4"))),
        NumFmt(1, "Dates", 2, 387.96, 31.0, "dates on the category axis", "orders", 4, new(0.0, 160.0, 20.0, Labels("0", "20", "40", "60", "80", "100", "120", "140", "160"))),
    ];

    private static ChartExpectation NumFmt(int page, string sheet, int number, double frameY, double left, string title, string series, int bars, ValueAxisExpectation axis) =>
        new(sheet, sheet + " " + number.ToString(System.Globalization.CultureInfo.InvariantCulture), page, Frame(50.4, frameY), Inside(Frame(50.4, frameY), left, 40.8, 11.0, 25.1))
        {
            Title = Plain(title),
            ValueAxis = axis,
            Gridlines = true,
            Series = [new(series, Accent[0], bars)],
        };

    // ------------------------------------------------ CHT/title-legend-text ---

    private static IReadOnlyList<ChartExpectation> TitleLegendText =>
    [
        new("Text", "Text 1", 0, Frame(50.4, 141.12), Inside(Frame(50.4, 141.12), 60.7, 40.8, 63.5, 54.9))
        {
            Title =
            [
                new TitleRun("Quarterly ", 18.0, Rgba.FromRgb(0xC0, 0x00, 0x00)),
                new TitleRun("results", 12.0, Rgba.FromRgb(0x2E, 0x75, 0xB6)),
            ],
            Legend = new LegendExpectation(LegendSide.Right, [new("Plan", Accent[0]), new("Actual", Accent[1])]) { SamplePt = 6.05 },
            ValueAxis = new ValueAxisExpectation(0.0, 180.0, 20.0, Labels("0", "20", "40", "60", "80", "100", "120", "140", "160", "180")),
            Gridlines = true,
            Series = [new("Plan", Accent[0], 4), new("Actual", Accent[1], 4)],
        },
    ];

    // ----------------------------------------------- CHT/unsupported-detect ---

    private static IReadOnlyList<ChartExpectation> UnsupportedDetect =>
    [
        // Ours in all three: Excel also draws the doughnut, the stacks and the second axis, and lays them out.
        new("Combo", "Combo 1", 0, Frame(50.4, 141.12), Inside(Frame(50.4, 141.12), 25.9, 40.8, 59.8, 25.1))
        {
            Title = Plain("column + doughnut"),
            Legend = new LegendExpectation(LegendSide.Right, [new("Plan", Accent[0]), new("Actual", Accent[1])]),
            ValueAxis = new ValueAxisExpectation(0.0, 60.0, 10.0, Labels("0", "10", "20", "30", "40", "50", "60")),
            Gridlines = true,
            Series = [new("Plan", Accent[0], 4), new("Actual", Accent[1], 4)],
        },
        // §5 scales "the union over all rendered series on the axis", and W4003's series are not
        // rendered — so a chart whose only plot is stacked takes step 1's empty scale.
        new("Combo", "Combo 2", 0, Frame(50.4, 387.96), Inside(Frame(50.4, 387.96), 39.6, 40.8, 62.3, 25.1), Transposed: true)
        {
            Title = Plain("stacked bar"),
            Legend = new LegendExpectation(LegendSide.Right, [new("Plan", Accent[0]), new("Actual", Accent[1]), new("Share", Accent[2])]),
            ValueAxis = new ValueAxisExpectation(0.0, 1.0, 0.1, ChartFixtureExpectations.EmptyChartLabels),
            Gridlines = true,
            Series = [new("Plan", Accent[0], 0), new("Actual", Accent[1], 0), new("Share", Accent[2], 0)],
        },
        new("Families", "Families 1", 1, Frame(50.4, 141.12), new IrRect(0.0, 0.0, 0.0, 0.0))
        {
            Painted = false,
        },
        new("Families", "Families 2", 1, Frame(50.4, 387.96), Inside(Frame(50.4, 387.96), 25.9, 40.8, 55.3, 25.1))
        {
            Title = Plain("secondary axis"),
            Legend = new LegendExpectation(LegendSide.Right, [new("Units", Accent[0])]),
            ValueAxis = new ValueAxisExpectation(0.0, 20.0, 2.0, Labels("0", "2", "4", "6", "8", "10", "12", "14", "16", "18", "20")),
            Gridlines = true,
            Series = [new("Units", Accent[0], 4)],
        },
    ];
}
