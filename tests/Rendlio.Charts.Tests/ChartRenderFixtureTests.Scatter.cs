using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §11's scatter rows F1–F7 and the shared S-rows they lean on, over <c>CHT/scatter-styles</c>:
/// the style matrix, the ordinal fallback, §8's markers and a date-valued x axis — each read off a
/// whole conversion and checked against the README's hand arithmetic.
/// </summary>
public sealed partial class ChartRenderFixtureTests
{
    private const double Tolerance = 0.001;

    private const double SeriesWidth = ChartFixtureExpectations.SeriesLineWidthPt;

    private const double Pen = ChartFixtureExpectations.ThemeLineWidthPt;

    private static readonly uint AlphaColor = Rgba.FromRgb(0x44, 0x72, 0xC4).Value;

    private static readonly uint BetaColor = Rgba.FromRgb(0xED, 0x7D, 0x31).Value;

    private static readonly uint GammaColor = Rgba.FromRgb(0xA5, 0xA5, 0xA5).Value;

    /// <summary>§11 scatter F1: x from <c>c:xVal</c> and y from <c>c:yVal</c>, each on its own value scale.</summary>
    [Fact]
    public void F1_every_point_sits_at_its_x_and_its_y_on_the_two_value_scales()
    {
        IReadOnlyList<IrOp> page = ScatterPage("Marker");
        (double x, double y, double w, double h) = ChartFixtureExpectations.StylePlot;
        HasPlotClip(page, ChartFixtureExpectations.StylePlot).ShouldBeTrue("§4 step 5's rect_plot, to half a point Excel's own");

        // The diamonds are alpha's (size 9) and the squares beta's (§8's cycle at index 1): each is
        // centred on (x(v), y(v)) with x(v) = P.left + v/8·W and y(v) = P.bottom − v/7·H.
        List<(double X, double Y)> alpha = [.. MarkerCentres(page, AlphaColor, ChartFixtureExpectations.StylePlot)];
        List<(double X, double Y)> beta = [.. MarkerCentres(page, BetaColor, ChartFixtureExpectations.StylePlot)];

        alpha.Count.ShouldBe(5);
        beta.Count.ShouldBe(5);

        for (int at = 0; at < 5; at++)
        {
            alpha[at].X.ShouldBe(x + (ChartFixtureExpectations.Alpha[at].X / ChartFixtureExpectations.StyleTopX * w), Tolerance, $"alpha {at} x");
            alpha[at].Y.ShouldBe(y + h - (ChartFixtureExpectations.Alpha[at].Y / ChartFixtureExpectations.StyleTopY * h), Tolerance, $"alpha {at} y");
            beta[at].X.ShouldBe(x + (ChartFixtureExpectations.Beta[at].X / ChartFixtureExpectations.StyleTopX * w), Tolerance, $"beta {at} x");
            beta[at].Y.ShouldBe(y + h - (ChartFixtureExpectations.Beta[at].Y / ChartFixtureExpectations.StyleTopY * h), Tolerance, $"beta {at} y");
        }
    }

    /// <summary>
    /// §11 scatter F2: §5 step 3's include-zero on both axes — measured on both, §3.5 says — so data
    /// standing at 1 and above still starts each axis at 0.
    /// </summary>
    [Theory]
    [InlineData("Marker")]
    [InlineData("Line")]
    [InlineData("LineMarker")]
    [InlineData("Smooth")]
    [InlineData("SmoothMarker")]
    public void F2_both_axes_take_section_5s_forced_zero(string sheet)
    {
        IReadOnlyList<IrOp> page = ScatterPage(sheet);
        (double x, double y, double w, double h) = ChartFixtureExpectations.StylePlot;

        // The horizontal axis's labels sit below the plot, centred on their ticks; the vertical
        // axis's sit left of it. The horizontal one carries 0 … 8 at 2, the vertical one 0 … 7 at 1.
        List<IrTextOp> labels = [.. page.OfType<IrTextOp>().Where(static op => op.SizePt == ChartFixtureExpectations.TextSizePt)];

        List<string> below =
        [
            .. labels.Where(op => op.YBaselinePt > y + h + 5.0 && LabelCentre(op) > x - 0.5 && LabelCentre(op) < x + w + 0.5)
                .OrderBy(static op => op.XPt)
                .Select(static op => op.Unicode),
        ];
        List<string> left =
        [
            .. labels.Where(op => LabelCentre(op) < x - 1.0 && op.YBaselinePt < y + h + 5.0)
                .OrderByDescending(static op => op.YBaselinePt)
                .Select(static op => op.Unicode),
        ];

        below.ShouldBe(ChartFixtureExpectations.StyleLabelsAcross, $"{sheet}: the horizontal axis, 0 … 8");
        left.ShouldBe(ChartFixtureExpectations.StyleLabels, $"{sheet}: the vertical axis, 0 … 7");
    }

    /// <summary>§11 scatter F3: what each <c>c:scatterStyle</c> draws — the line, the markers, or both.</summary>
    [Theory]
    [InlineData("Marker", 0, 10)]
    [InlineData("Line", 3, 0)]
    [InlineData("LineMarker", 3, 10)]
    [InlineData("Smooth", 3, 0)]
    [InlineData("SmoothMarker", 3, 10)]
    public void F3_the_style_matrix(string sheet, int polylines, int markers)
    {
        IReadOnlyList<IrOp> page = ScatterPage(sheet);
        (double X, double Y, double W, double H) plot = ChartFixtureExpectations.StylePlot;

        // Three polylines where a style draws a line: alpha's one run and beta's two, broken by
        // §6's gap at its blank point. Ten markers where it draws markers: five a series.
        SeriesStrokes(page, plot).Count.ShouldBe(polylines, $"{sheet}: polylines");
        (MarkerCentres(page, AlphaColor, plot).Count() + MarkerCentres(page, BetaColor, plot).Count())
            .ShouldBe(markers, $"{sheet}: markers");
    }

    /// <summary>
    /// §11 scatter F3 for §3.5's sixth style: <c>none</c> draws markers and no line, as §3.5 reads —
    /// FS-05 <c>OPEN-39</c>(a) records that ECMA-376 defines it otherwise, and that desktop Excel
    /// refuses the workbook, which is why the style has a workbook of its own.
    /// </summary>
    [Fact]
    public void F3_the_none_style_draws_markers_and_no_line_as_section_3_5_reads()
    {
        ChartConversion run = ScatterNone();
        IReadOnlyList<IrOp> page = run.Page(0);
        (double X, double Y, double W, double H) plot = ChartFixtureExpectations.StylePlot;

        HasPlotClip(page, plot).ShouldBeTrue();
        SeriesStrokes(page, plot).ShouldBeEmpty("§3.5: none → markers only");

        // alpha's circles are filled; beta's plus signs, at c:size 7, are two stroked lines each.
        page.OfType<IrFillPathOp>().Count(op => op.Rgba == AlphaColor && Inside(op.Path, plot)).ShouldBe(5);
        List<IrStrokePathOp> plus = [.. page.OfType<IrStrokePathOp>().Where(op => op.Rgba == BetaColor && op.WidthPt == Pen && Inside(op.Path, plot))];
        plus.Count.ShouldBe(5);
        foreach (IrStrokePathOp mark in plus)
        {
            Extent(mark.Path).ShouldBe((7.0, 7.0), "§8: plus at c:size 7 — two lines, side 7");
        }
    }

    /// <summary>
    /// §11 scatter F4: the curve is <c>c:smooth</c>'s and not the style's — these series state 0, so
    /// both smooth styles draw the <c>Line</c> page's own segments, as desktop Excel does.
    /// </summary>
    [Fact]
    public void F4_a_smooth_style_over_series_that_state_c_smooth_0_draws_straight_segments()
    {
        ChartConversion run = Scatter();
        run.All(ChartWarnings.SmoothRenderedStraight).ShouldBeEmpty();
        run.Reports(Features.F_CHT_Smooth).ShouldBeFalse();

        (double X, double Y, double W, double H) plot = ChartFixtureExpectations.StylePlot;
        List<double[]> line = [.. SeriesStrokes(ScatterPage("Line"), plot).Select(Vertices)];
        List<double[]> smooth = [.. SeriesStrokes(ScatterPage("Smooth"), plot).Select(Vertices)];
        List<double[]> smoothMarker = [.. SeriesStrokes(ScatterPage("SmoothMarker"), plot).Select(Vertices)];

        smooth.Count.ShouldBe(line.Count);
        for (int at = 0; at < line.Count; at++)
        {
            smooth[at].ShouldBe(line[at]);
            smoothMarker[at].ShouldBe(line[at]);
        }
    }

    /// <summary>
    /// §11 scatter F5: a string <c>c:xVal</c> and a missing one take the ordinals 1 … n, with W4009
    /// once per series.
    /// </summary>
    [Fact]
    public void F5_string_and_missing_x_take_the_ordinals_with_W4009_each()
    {
        ChartConversion run = Scatter();
        IReadOnlyList<IrOp> page = ScatterPage("TextX");
        (double x, double y, double w, double h) = ChartFixtureExpectations.TextXPlot;
        HasPlotClip(page, ChartFixtureExpectations.TextXPlot).ShouldBeTrue();

        run.All(ChartWarnings.CategoriesCoercedToOrdinals).Count.ShouldBe(2, "alpha's string cache and beta's missing c:xVal");
        run.Feature(Features.F_CHT_Scatter).Status.ShouldBe(FeatureStatus.Approximated);

        // alpha's string x labels a … e become 1 … 5 on a 0 … 8 axis.
        IrStrokePathOp alpha = SeriesStrokes(page, ChartFixtureExpectations.TextXPlot)
            .Where(op => op.Rgba == AlphaColor)
            .ToList()
            .ShouldHaveSingleItem();

        double[] vertices = Vertices(alpha);
        for (int at = 0; at < 5; at++)
        {
            vertices[2 * at].ShouldBe(x + ((at + 1) / ChartFixtureExpectations.StyleTopX * w), Tolerance, $"alpha {at}: ordinal {at + 1}");
            vertices[(2 * at) + 1].ShouldBe(y + h - (ChartFixtureExpectations.Alpha[at].Y / ChartFixtureExpectations.StyleTopY * h), Tolerance);
        }
    }

    /// <summary>§11 scatter F6: the points are joined in document <c>idx</c> order, not in x order.</summary>
    [Fact]
    public void F6_the_points_are_joined_in_idx_order_not_x_order()
    {
        (double x, double _, double w, double _) = ChartFixtureExpectations.StylePlot;
        IrStrokePathOp alpha = SeriesStrokes(ScatterPage("Line"), ChartFixtureExpectations.StylePlot)
            .Where(op => op.Rgba == AlphaColor)
            .ToList()
            .ShouldHaveSingleItem();

        // x = 1, 3, 2, 5, 4 — doubling back twice. An x-sorted line would read 1, 2, 3, 4, 5.
        List<double> along = [.. Vertices(alpha).Where(static (_, at) => at % 2 == 0)];
        along.ShouldBe(
            [.. ChartFixtureExpectations.Alpha.Select(point => x + (point.X / ChartFixtureExpectations.StyleTopX * w))],
            Tolerance);
    }

    /// <summary>§11 scatter F7: §8's constructions — symbols, sizes, a point's override, the unknown name.</summary>
    [Fact]
    public void F7_every_marker_is_section_8s_construction()
    {
        ChartConversion run = Scatter();
        (double X, double Y, double W, double H) plot = ChartFixtureExpectations.StylePlot;

        // Marker: alpha's diamond at c:size 9; beta states no c:marker, so §3.5 takes §8's cycle at
        // index 1 — a square — at the default 5.
        IReadOnlyList<IrOp> marker = ScatterPage("Marker");
        ShapesAre(Fills(marker, AlphaColor, plot), 5, 5, 9.0, 9.0, "alpha's diamond, c:size 9");
        ShapesAre(Fills(marker, BetaColor, plot), 5, 5, 5.0, 5.0, "beta's square, §8's cycle at index 1");

        // LineMarker: alpha's triangle is equilateral at side 5, except idx 2, whose c:dPt asks for
        // a circle at 8; beta's `picture` is a name §8 does not list — a circle, and W4014.
        IReadOnlyList<IrOp> lineMarker = ScatterPage("LineMarker");
        List<IReadOnlyList<IrPathSeg>> alphaShapes = Fills(lineMarker, AlphaColor, plot);
        ShapesAre([.. alphaShapes.Where(static path => path.Count == 4)], 4, 4, 5.0, Math.Round(5.0 * Math.Sqrt(3.0) / 2.0, 4), "alpha's triangle");
        ShapesAre([.. alphaShapes.Where(static path => path.Count == 6)], 1, 6, 8.0, 8.0, "idx 2's c:dPt circle at c:size 8");
        ShapesAre(Fills(lineMarker, BetaColor, plot), 5, 6, 5.0, 5.0, "beta's picture, drawn as §8's circle");
        run.All(ChartWarnings.UnknownMarkerSymbol).ShouldHaveSingleItem().Message.ShouldContain("'picture'");
        run.Feature(Features.F_CHT_Markers).Status.ShouldBe(FeatureStatus.Approximated);

        // SmoothMarker: x is two crossed lines and star is x plus a vertical — stroked at the pen's width.
        IReadOnlyList<IrOp> smoothMarker = ScatterPage("SmoothMarker");
        ShapesAre(Strokes(smoothMarker, AlphaColor, plot), 5, 4, 5.0, 5.0, "alpha's x");
        ShapesAre(Strokes(smoothMarker, BetaColor, plot), 5, 6, 5.0, 5.0, "beta's star");

        // TextX: alpha's dot is a bar 0.5 × size long and 0.19 × size tall; beta's c:marker states a
        // size and no symbol, so it is §8's cycle at index 1 — a square — at 6.
        IReadOnlyList<IrOp> textX = ScatterPage("TextX");
        ShapesAre(Fills(textX, AlphaColor, ChartFixtureExpectations.TextXPlot), 5, 5, 2.5, 0.95, "alpha's dot");
        ShapesAre(Fills(textX, BetaColor, ChartFixtureExpectations.TextXPlot), 5, 5, 6.0, 6.0, "beta's cycle square at c:size 6");
    }
    /// <summary>§6's <c>gap</c>: beta's blank point breaks its line into two runs.</summary>
    [Fact]
    public void A_blank_point_breaks_the_line_under_section_6s_gap()
    {
        List<IrStrokePathOp> beta =
        [
            .. SeriesStrokes(ScatterPage("Line"), ChartFixtureExpectations.StylePlot).Where(op => op.Rgba == BetaColor),
        ];

        beta.Select(static op => op.Path.Count).ShouldBe([3, 2], "idx 0–2, then idx 4–5");
    }

    /// <summary>§11 S3: a scatter series' legend sample is §9's 19.20 pt line, with its marker centred on it.</summary>
    [Fact]
    public void S3_a_scatter_legend_sample_is_a_line_with_the_series_marker_on_it()
    {
        IReadOnlyList<IrOp> page = ScatterPage("LineMarker");
        (double X, double Y, double W, double H) plot = ChartFixtureExpectations.StylePlot;

        List<IrStrokePathOp> samples =
        [
            .. page.OfType<IrStrokePathOp>().Where(op => op.WidthPt == SeriesWidth && op.Path[0].Args[0] > plot.X + plot.W),
        ];

        samples.Select(static op => op.Rgba).ShouldBe([AlphaColor, BetaColor]);
        foreach (IrStrokePathOp sample in samples)
        {
            (sample.Path[1].Args[0] - sample.Path[0].Args[0]).ShouldBe(19.20, Tolerance);

            double midpoint = sample.Path[0].Args[0] + 9.6;
            page.OfType<IrFillPathOp>()
                .Count(op => op.Rgba == sample.Rgba && Math.Abs(Centre(op.Path).X - midpoint) < Tolerance)
                .ShouldBe(1, "the series marker, centred on the sample");
        }
    }

    /// <summary>§11 S7: <c>gamma</c> has no y cache — W4001, a legend entry, and nothing in the plot.</summary>
    [Fact]
    public void S7_a_series_with_no_y_cache_keeps_its_legend_entry_and_plots_nothing()
    {
        ChartConversion run = Scatter();
        IReadOnlyList<IrOp> page = ScatterPage("TextX");
        (double x, double _, double w, double _) = ChartFixtureExpectations.TextXPlot;

        run.All(ChartWarnings.SeriesHasNoCache).ShouldHaveSingleItem().Message.ShouldContain("'gamma'");

        // accent3 is gamma's slot — kept — and every op in it is right of the plot: the legend's.
        List<double> gamma =
        [
            .. page.Select(static op => op switch
                {
                    IrStrokePathOp stroke when stroke.Rgba == GammaColor => stroke.Path[0].Args[0],
                    IrFillPathOp fill when fill.Rgba == GammaColor => fill.Path[0].Args[0],
                    _ => double.NaN,
                })
                .Where(static at => !double.IsNaN(at)),
        ];

        gamma.ShouldNotBeEmpty("§2: a no-data series occupies a legend entry");
        foreach (double at in gamma)
        {
            at.ShouldBeGreaterThan(x + w, "every gamma op is the legend's, right of the plot");
        }
    }

    /// <summary>
    /// §5's axis number formats through FS-02: a date-valued x axis whose <c>c:numFmt</c> is
    /// <c>sourceLinked</c> takes the cache's <c>d-mmm</c>, on the workbook's own 1904 date system.
    /// </summary>
    [Fact]
    public void A_date_valued_x_axis_is_labelled_through_FS_02_on_the_1904_date_system()
    {
        IReadOnlyList<IrOp> page = ScatterPage("Dates");
        (double x, double y, double w, double h) = ChartFixtureExpectations.DatesPlot;
        HasPlotClip(page, ChartFixtureExpectations.DatesPlot).ShouldBeTrue();

        List<string> below =
        [
            .. page.OfType<IrTextOp>()
                .Where(op => op.SizePt == ChartFixtureExpectations.TextSizePt && op.YBaselinePt > y + h + 5.0 && op.YBaselinePt < y + h + 18.0
                    && LabelCentre(op) > x - 0.5 && LabelCentre(op) < x + w + 0.5)
                .OrderBy(static op => op.XPt)
                .Select(static op => op.Unicode),
        ];

        // Serial 0 is 1 January 1904 here; on the 1900 system the same ticks would read 0-Jan, 5-Jan.
        below.ShouldBe(ChartFixtureExpectations.DateLabels);
    }

    /// <summary>The <c>none</c> workbook owes a golden of its own, and two runs of it agree (§11 S8).</summary>
    [Fact]
    public void The_none_workbook_matches_its_golden_and_is_deterministic()
    {
        string golden = RepoPaths.FixtureFile(ChartRenderFixtures.ScatterStyles, ChartFixtureExpectations.ScatterNoneGolden);
        byte[] first = ScatterNone().Canonical;

        if (string.Equals(Environment.GetEnvironmentVariable("RENDLIO_WRITE_FIXTURES"), "1", StringComparison.Ordinal))
        {
            File.WriteAllBytes(golden, first);
        }

        File.Exists(golden).ShouldBeTrue(golden);
        File.ReadAllBytes(golden).ShouldBe(first, "none.xlsx: the golden and the conversion have parted");
        ScatterNone().Canonical.ShouldBe(first, "§11 S8");
    }

    private static ChartConversion Scatter() => ChartConversionRun.Convert(ChartRenderFixtures.ScatterStyles);

    private static ChartConversion ScatterNone() => ChartConversionRun.ConvertFile(
        RepoPaths.FixtureFile(ChartRenderFixtures.ScatterStyles, ChartFixtureExpectations.ScatterNoneWorkbook));

    /// <summary>One sheet's page — one chart per sheet and one page per sheet.</summary>
    private static IReadOnlyList<IrOp> ScatterPage(string sheet) =>
        Scatter().Page(ChartFixtureExpectations.ScatterSheets.ToList().IndexOf(sheet));

    private static bool HasPlotClip(IReadOnlyList<IrOp> page, (double X, double Y, double W, double H) plot) =>
        page.OfType<IrClipRectOp>().Any(op =>
            Math.Abs(op.Rect.X - plot.X) < Tolerance && Math.Abs(op.Rect.Y - plot.Y) < Tolerance
            && Math.Abs(op.Rect.W - plot.W) < Tolerance && Math.Abs(op.Rect.H - plot.H) < Tolerance);

    /// <summary>The series polylines inside the plot, in paint order — not the legend's samples.</summary>
    private static List<IrStrokePathOp> SeriesStrokes(IReadOnlyList<IrOp> page, (double X, double Y, double W, double H) plot) =>
    [
        .. page.OfType<IrStrokePathOp>().Where(op =>
            op.WidthPt == SeriesWidth && (op.Rgba == AlphaColor || op.Rgba == BetaColor) && Inside(op.Path, plot)),
    ];

    /// <summary>The centres of one colour's markers inside the plot — a filled one has an edge, so each is one stroke at the pen's width.</summary>
    private static IEnumerable<(double X, double Y)> MarkerCentres(
        IReadOnlyList<IrOp> page,
        uint color,
        (double X, double Y, double W, double H) plot) =>
        page.Select(op => op switch
            {
                IrStrokePathOp stroke when stroke.Rgba == color && stroke.WidthPt == Pen && Inside(stroke.Path, plot) => stroke.Path,
                _ => null,
            })
            .Where(static path => path is not null)
            .Select(static path => Centre(path!));

    private static List<IReadOnlyList<IrPathSeg>> Fills(IReadOnlyList<IrOp> page, uint color, (double X, double Y, double W, double H) plot) =>
        [.. page.OfType<IrFillPathOp>().Where(op => op.Rgba == color && Inside(op.Path, plot)).Select(static op => op.Path)];

    private static List<IReadOnlyList<IrPathSeg>> Strokes(IReadOnlyList<IrOp> page, uint color, (double X, double Y, double W, double H) plot) =>
        [.. page.OfType<IrStrokePathOp>().Where(op => op.Rgba == color && op.WidthPt == Pen && Inside(op.Path, plot)).Select(static op => op.Path)];

    private static bool Inside(IReadOnlyList<IrPathSeg> path, (double X, double Y, double W, double H) plot)
    {
        (double minX, double minY, double maxX, double maxY) = Bounds(path);
        return minX >= plot.X - 10.0 && maxX <= plot.X + plot.W + 0.5 && minY >= plot.Y - 10.0 && maxY <= plot.Y + plot.H + 10.0;
    }

    private static (double W, double H) Extent(IReadOnlyList<IrPathSeg> path)
    {
        (double minX, double minY, double maxX, double maxY) = Bounds(path);
        return (Math.Round(maxX - minX, 4), Math.Round(maxY - minY, 4));
    }

    private static (double X, double Y) Centre(IReadOnlyList<IrPathSeg> path)
    {
        (double minX, double minY, double maxX, double maxY) = Bounds(path);
        return ((minX + maxX) / 2.0, (minY + maxY) / 2.0);
    }

    private static (double MinX, double MinY, double MaxX, double MaxY) Bounds(IReadOnlyList<IrPathSeg> path)
    {
        double minX = double.MaxValue;
        double minY = double.MaxValue;
        double maxX = double.MinValue;
        double maxY = double.MinValue;
        foreach (IrPathSeg segment in path)
        {
            for (int at = 0; at + 1 < segment.Args.Length; at += 2)
            {
                minX = Math.Min(minX, segment.Args[at]);
                maxX = Math.Max(maxX, segment.Args[at]);
                minY = Math.Min(minY, segment.Args[at + 1]);
                maxY = Math.Max(maxY, segment.Args[at + 1]);
            }
        }

        return (minX, minY, maxX, maxY);
    }

    /// <summary>The x a text op is centred on — what §5 centres a horizontal axis's label at.</summary>
    private static double LabelCentre(IrTextOp op) => op.XPt + (op.Glyphs.Sum(static glyph => glyph.AdvPt) / 2.0);

    private static double[] Vertices(IrStrokePathOp op) => [.. op.Path.SelectMany(static segment => segment.Args)];

    /// <summary>Every shape is <paramref name="segments"/> segments long and spans exactly w × h.</summary>
    private static void ShapesAre(
        List<IReadOnlyList<IrPathSeg>> shapes,
        int count,
        int segments,
        double width,
        double height,
        string what)
    {
        shapes.Count.ShouldBe(count, what);
        foreach (IReadOnlyList<IrPathSeg> shape in shapes)
        {
            shape.Count.ShouldBe(segments, what);
            (double w, double h) = Extent(shape);
            w.ShouldBe(width, Tolerance, what);
            h.ShouldBe(height, Tolerance, what);
        }
    }
}
