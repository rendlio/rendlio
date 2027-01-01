using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §3.9 on hand-built charts: the drop lines, the high-low lines and the up/down bars, what they reach from and to,
/// what they are drawn with, and what becomes of blanks.
/// </summary>
public sealed partial class ChartRendererTests
{
    private static readonly string[] HighLow = ["hiLowLines"];
    private static readonly string[] UpDown = ["upDownBars"];
    private static readonly string[] Drop = ["dropLines"];

    private static LineStyle NoEdge => new(null, null, NoLine: true, false, false);

    /// <summary>Three quotations: the first rises, the second falls, the third ends where it began.</summary>
    private static ChartSeries[] Quotes =>
    [
        Quote(0, "open", [10.0, 30.0, 20.0]),
        Quote(1, "high", [40.0, 35.0, 30.0]),
        Quote(2, "low", [5.0, 15.0, 10.0]),
        Quote(3, "close", [25.0, 20.0, 20.0]),
    ];

    /// <summary>A high-low line goes from the greatest to the least value of its category, whichever series they are of.</summary>
    [Theory]
    [InlineData("stockChart", Features.F_CHT_Stock)]
    [InlineData("lineChart", Features.F_CHT_Line)]
    public void A_high_low_line_spans_all_values_of_its_category(string element, string id)
    {
        ChartSeries[] series = [.. Enumerable.Reverse(Quotes).Select(static (one, at) => one with { Idx = at })];

        IReadOnlyList<IrOp> ops = Paint(Chart(Stock(HighLow, series) with { Element = element }, Axes()));

        IrLineOp[] lines = Uprights(ops);
        lines.Select(line => (ValueAt(ops, line.Y1), ValueAt(ops, line.Y2))).ShouldBe([(40.0, 5.0), (35.0, 15.0), (30.0, 10.0)]);
        IrRect plot = PlotRect(ops);
        for (int at = 0; at < 3; at++)
        {
            lines[at].X1.ShouldBe(plot.X + (((2 * at) + 1) * plot.W / 6.0), 0.001);
        }

        lines.ShouldAllBe(static line => line.Rgba == Rgba.Black.Value);
        Status(Report(), id).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>
    /// A bar goes from the first series' value to the last one's. One that rises is an up bar; one that stays is an up bar
    /// too, of which only the edge is there. All up bars are drawn before all down bars, and both over the lines.
    /// </summary>
    [Fact]
    public void An_up_or_down_bar_goes_from_the_first_series_to_the_last()
    {
        ChartPlot plot = Stock([.. HighLow, .. UpDown], Quotes) with
        {
            UpDownBars = new UpDownBars(100, Solid(0x00FF00), RedLine(1.0), Solid(0x0000FF), RedLine(1.0)),
        };

        IReadOnlyList<IrOp> ops = Paint(Chart(plot, Axes()));

        double slot = PlotRect(ops).W / 3.0;
        IrRect up = Rects(ops, 0x00FF00FF).ShouldHaveSingleItem();
        IrRect down = Rects(ops, 0x0000FFFF).ShouldHaveSingleItem();
        Ends(ops, [up, down]).ShouldBe([(10.0, 25.0), (20.0, 30.0)]);
        new[] { up.W, down.W }.ShouldBe([slot / 2.0, slot / 2.0], 0.001);
        (up.X + (up.W / 2.0)).ShouldBe(PlotRect(ops).X + (slot / 2.0), 0.001);

        // The edges in the order they are painted: the two up bars, of which one has no height, and the down bar.
        RedStrokes(ops).Select(edge => Heights(ops, edge)).Select(static heights => (heights.Min(), heights.Max()))
            .ShouldBe([(10.0, 25.0), (20.0, 20.0), (20.0, 30.0)]);
        LastIndex(ops, static op => op is IrLineOp { Rgba: 0x000000FF } line && line.X1 == line.X2)
            .ShouldBeLessThan(FirstIndex(ops, static op => op is IrFillRectOp { Rgba: 0x00FF00FF }));
    }

    /// <summary>A gradient fills an up bar in its first colour and a picture leaves it empty; the report says so of each that is there (§7.1).</summary>
    [Fact]
    public void A_gradient_in_an_up_bar_is_one_colour_and_reported()
    {
        ChartPlot plot = Stock(UpDown, Quotes) with { UpDownBars = new UpDownBars(100, Banded(Down, RedGoldBlue), NoEdge, Solid(0x0000FF), NoEdge) };

        Rects(Paint(Chart(plot, Axes())), FillRed.Value).ShouldHaveSingleItem();
        Report().Warnings.ShouldContain(static warning => warning.Code == ChartWarnings.FillApproximatedAsSolid);

        using var pictured = new ChartRendererTests();
        pictured.Paint(Chart(plot with { UpDownBars = plot.UpDownBars! with { UpFill = Pictured() } }, Axes()));
        pictured.Report().Warnings.ShouldContain(static warning => warning.Code == ChartWarnings.FillApproximatedAsSolid);

        using var falling = new ChartRendererTests();
        falling.Paint(Chart(Stock(UpDown, Quote(0, "first", [30.0]), Quote(1, "last", [10.0])) with { UpDownBars = plot.UpDownBars }, Axes()));
        falling.Report().Warnings.ShouldNotContain(static warning => warning.Code == ChartWarnings.FillApproximatedAsSolid, "no bar goes up");
    }

    /// <summary>A gap is a percentage of the bar; one that is absent or that the format does not allow is 150.</summary>
    [Theory]
    [InlineData(null, 2.5)]
    [InlineData(0, 1.0)]
    [InlineData(500, 6.0)]
    [InlineData(501, 2.5)]
    [InlineData(-1, 2.5)]
    [InlineData(int.MaxValue, 2.5)]
    public void The_gap_of_up_and_down_bars_is_a_part_of_their_width(int? gap, double parts)
    {
        ChartPlot plot = Stock(UpDown, Quotes) with { UpDownBars = new UpDownBars(gap, Solid(0x00FF00), null, null, null) };

        IReadOnlyList<IrOp> ops = Paint(Chart(plot, Axes()));

        Rects(ops, 0x00FF00FF).ShouldHaveSingleItem().W.ShouldBe(PlotRect(ops).W / 3.0 / parts, 0.001);
    }

    /// <summary>A drop line goes from the value farthest from the category axis to that axis, on lines and on areas.</summary>
    [Theory]
    [InlineData("stockChart", null, 40.0, 0.0)]
    [InlineData("lineChart", null, 40.0, 0.0)]
    [InlineData("areaChart", null, 40.0, 0.0)]
    [InlineData("stockChart", 50.0, 50.0, 5.0)]
    [InlineData("stockChart", 20.0, 40.0, 5.0)]
    public void A_drop_line_goes_to_the_category_axis(string element, double? crosses, double top, double foot)
    {
        ChartAxis[] axes = [Axes()[0] with { CrossesAt = crosses }, Axes()[1] with { Scaling = new AxisScaling(0.0, 50.0, null, false) }];
        ChartPlot plot = Stock(Drop, Quotes) with { Element = element, DropLine = RedLine(2.0) };

        IReadOnlyList<IrOp> ops = Paint(Chart(plot, axes));

        IrLineOp[] lines = [.. ops.OfType<IrLineOp>().Where(static line => line.Rgba == Red.Value)];
        lines.Length.ShouldBe(3);
        (ValueAt(ops, lines[0].Y1), ValueAt(ops, lines[0].Y2)).ShouldBe((top, foot));
        lines.ShouldAllBe(static line => line.WidthPt == 2.0);
    }

    /// <summary>High-low lines and bars stand between lines: an area chart that states them has neither.</summary>
    [Fact]
    public void An_area_chart_has_drop_lines_and_nothing_else_of_these()
    {
        ChartPlot plot = Stock([.. HighLow, .. UpDown], Quotes) with { Element = "areaChart", UpDownBars = new UpDownBars(150, Solid(0x00FF00), null, null, null) };

        IReadOnlyList<IrOp> ops = Paint(Chart(plot, Axes()));

        Uprights(ops).ShouldBeEmpty();
        Rects(ops, 0x00FF00FF).ShouldBeEmpty();
    }

    /// <summary>
    /// A line spans the values that are there, and a bar needs both of its ends; blanks that are shown as zero are values.
    /// </summary>
    [Theory]
    [InlineData(DisplayBlanks.Gap)]
    [InlineData(DisplayBlanks.Span)]
    [InlineData(DisplayBlanks.Zero)]
    public void A_blank_takes_no_part_in_a_stock_chart_unless_it_is_zero(DisplayBlanks blanks)
    {
        ChartSeries[] series = [Quote(0, "first", [null, 30.0, null]), Quote(1, "second", [20.0, 40.0, null]), Quote(2, "third", [10.0, 20.0, null])];
        ChartPlot plot = Stock([.. HighLow, .. UpDown], series) with { UpDownBars = new UpDownBars(null, Solid(0x00FF00), NoEdge, Solid(0x0000FF), NoEdge) };

        IReadOnlyList<IrOp> ops = Paint(Chart(plot, Axes()) with { DispBlanksAs = blanks });

        bool zero = blanks == DisplayBlanks.Zero;
        Uprights(ops).Select(line => (ValueAt(ops, line.Y1), ValueAt(ops, line.Y2) + 0.0)).ShouldBe([(20.0, zero ? 0.0 : 10.0), (40.0, 20.0)]);
        Ends(ops, Rects(ops, 0x00FF00FF)).ShouldBe(zero ? [(0.0, 10.0)] : []);
        Ends(ops, Rects(ops, 0x0000FFFF)).ShouldBe([(20.0, 30.0)]);
    }

    /// <summary>A bar whose last series is blank reaches down to zero where blanks are shown as zero.</summary>
    [Fact]
    public void A_blank_end_of_a_bar_is_zero_where_blanks_are()
    {
        ChartPlot plot = Stock(UpDown, Quote(0, "first", [30.0]), Quote(1, "last", [null])) with { UpDownBars = new UpDownBars(null, Solid(0x00FF00), NoEdge, Solid(0x0000FF), NoEdge) };

        IReadOnlyList<IrOp> ops = Paint(Chart(plot, Axes()) with { DispBlanksAs = DisplayBlanks.Zero });

        Ends(ops, Rects(ops, 0x0000FFFF)).ShouldBe([(0.0, 30.0)]);
    }

    /// <summary>
    /// What a bar is drawn with when the file says nothing follows <c>c:style</c>: greys, the darkest and the lightest of
    /// black, or an accent; and the edge is black, the accent's shade, or none.
    /// </summary>
    [Theory]
    [InlineData(null, 0xF9F9F9, 0x3F3F3F, 0x000000)]
    [InlineData(2, 0xF9F9F9, 0x3F3F3F, 0x000000)]
    [InlineData(1, 0xE1E1E1, 0x6C6C6C, 0x000000)]
    [InlineData(18, 0xF9F9F9, 0x3F3F3F, null)]
    [InlineData(34, 0xFFFFFF, 0x3F3F3F, 0x000000)]
    public void Bars_that_state_nothing_follow_the_charts_style(int? style, int up, int down, int? edge)
    {
        ChartPlot plot = Stock(UpDown, Quotes) with { UpDownBars = new UpDownBars(null, null, null, null, null) };

        IReadOnlyList<IrOp> ops = Paint(Chart(plot, Axes()) with { Style = style });

        uint[] bars = [.. ops.OfType<IrFillRectOp>().Where(static op => op.Rect.W < 60.0).Select(static op => op.Rgba)];
        bars.ShouldBe([Rgba.FromRgb((uint)up).Value, Rgba.FromRgb((uint)down).Value]);
        uint[] edges = [.. ops.OfType<IrStrokePathOp>().Skip(1).Where(static op => op.Path.Count == 5).Select(static op => op.Rgba)];
        edges.ShouldBe(edge is { } color ? [.. Enumerable.Repeat(Rgba.FromRgb((uint)color).Value, 3)] : []);
    }

    /// <summary>In a style of one accent the bars are its tint and its shade, or white and its shade with an edge of that.</summary>
    [Theory]
    [InlineData(3, false)]
    [InlineData(35, true)]
    public void Bars_of_a_style_of_one_accent_are_its_tint_and_its_shade(int style, bool edged)
    {
        ChartPlot plot = Stock(UpDown, Quotes) with { UpDownBars = new UpDownBars(null, null, null, null, null) };

        IReadOnlyList<IrOp> ops = Paint(Chart(plot, Axes()) with { Style = style });

        uint[] bars = [.. ops.OfType<IrFillRectOp>().Where(op => op.Rect.W < 60.0).Select(static op => op.Rgba)];
        Rgba shade = DrawingMlColorTransforms.Shade(ThemeAccent1, 50_000);
        bars.ShouldBe([edged ? Rgba.FromRgb(0xFFFFFF).Value : DrawingMlColorTransforms.Tint(ThemeAccent1, 25_000).Value, shade.Value]);
        ops.OfType<IrStrokePathOp>().Count(op => op.Path.Count == 5 && op.Rgba == shade.Value).ShouldBe(edged ? 3 : 0);
    }

    /// <summary>A line that states no colour is black where the axes are grey, and white in a style on black.</summary>
    [Theory]
    [InlineData(2, 0x000000)]
    [InlineData(42, 0xFFFFFF)]
    public void A_high_low_line_that_states_nothing_has_the_colour_of_the_charts_text(int style, int color)
    {
        IReadOnlyList<IrOp> ops = Paint(Chart(Stock(HighLow, Quotes), Axes()) with { Style = style, StatesStyle2010 = true });

        ops.OfType<IrLineOp>().Count(op => op.X1 == op.X2 && op.Rgba == Rgba.FromRgb((uint)color).Value).ShouldBe(3);
    }

    /// <summary>An edge that is switched off is none, and one that states a width alone keeps the colour it would have had.</summary>
    [Fact]
    public void A_bars_edge_that_states_only_a_width_keeps_its_colour()
    {
        LineStyle wide = new(null, 3.0, false, false, false) { FillUnstated = true };
        ChartPlot plot = Stock(UpDown, Quotes) with { UpDownBars = new UpDownBars(null, null, wide, null, NoEdge) };

        IReadOnlyList<IrOp> ops = Paint(Chart(plot, Axes()));

        IrStrokePathOp[] edges = [.. ops.OfType<IrStrokePathOp>().Skip(1).Where(static op => op.Path.Count == 5)];
        edges.Length.ShouldBe(2, "the two up bars");
        edges.ShouldAllBe(static edge => edge.Rgba == Rgba.Black.Value && edge.WidthPt == 3.0);
    }

    /// <summary>A line that is switched off is not drawn.</summary>
    [Fact]
    public void A_high_low_line_without_a_line_is_not_drawn()
    {
        ChartPlot plot = Stock([.. HighLow, .. Drop], Quotes) with { HighLowLine = NoEdge, DropLine = NoEdge };

        Uprights(Paint(Chart(plot, Axes()))).ShouldBeEmpty();
    }

    /// <summary>
    /// A stock chart has no <c>c:varyColors</c>, and one series of it keeps one colour, where a chart of one line that
    /// leaves the element out varies them.
    /// </summary>
    [Theory]
    [InlineData("stockChart", 1)]
    [InlineData("lineChart", 3)]
    public void A_stock_charts_colours_do_not_vary(string element, int colours)
    {
        ChartPlot plot = Stock(HighLow, Line(0, "only", [10.0, 20.0, 30.0], Circle())) with { Element = element, VaryColors = null };

        IReadOnlyList<IrOp> ops = Paint(Chart(plot, Axes()));

        ops.OfType<IrFillPathOp>().Select(static op => op.Rgba).Distinct().Count().ShouldBe(colours);
        Report().Features.ShouldNotContain(static entry => entry.Status != FeatureStatus.Rendered && entry.Id != Features.F_CHT_Markers);
    }

    /// <summary>A series of a stock chart that shows its line and says nothing of curves is one, as in a chart of lines (§3.6).</summary>
    [Theory]
    [InlineData(null, true)]
    [InlineData(false, false)]
    public void A_stock_charts_line_is_a_curve_unless_it_says_otherwise(bool? smooth, bool curved)
    {
        ChartPlot plot = Stock(HighLow, Line(0, "only", [10.0, 30.0, 20.0], NoMarker()) with { Line = RedLine(1.0), Smooth = smooth });

        IReadOnlyList<IrOp> ops = Paint(Chart(plot, Axes()));

        RedStrokes(ops).ShouldHaveSingleItem().Path.Any(static segment => segment.Cmd == 'C').ShouldBe(curved);
    }

    /// <summary>The volume stands on a pair of axes of its own, and both are drawn.</summary>
    [Fact]
    public void A_stock_chart_beside_its_volume_has_two_scales()
    {
        ChartPlot volume = ColumnPlot() with { Series = [Series(0, "volume", [1000.0, 2000.0, 1500.0])] };
        ChartSeries[] quotes = [.. Quotes.Select(static one => one with { Idx = one.Idx + 1, Order = one.Order + 1 })];

        IReadOnlyList<IrOp> ops = Paint(TwoPairs(volume, Stock(HighLow, quotes), SecondAxes()));

        IrRect plot = PlotRect(ops);
        Rects(ops, Accent1).Length.ShouldBe(3);
        LabelsBeside(ops, plot, right: false)[^1].ShouldBe("2500");
        LabelsBeside(ops, plot, right: true)[^1].ShouldBe("45");
        IrLineOp first = ops.OfType<IrLineOp>().First(line => line.X1 == line.X2 && line.X1 > plot.X + 1.0 && line.X1 < plot.X + plot.W - 1.0 && line.Y1 < plot.Y + plot.H - 5.0);
        ((first.Y2 - first.Y1) / plot.H * 45.0).ShouldBe(35.0, 0.001);
        CompatibilityReport report = Report();
        Status(report, Features.F_CHT_Stock).ShouldBe(FeatureStatus.Rendered);
        Status(report, Features.F_CHT_SecondaryAxis).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>
    /// What stands between the series costs four values a category and not one for each series: a file of a megabyte names
    /// thousands of series over categories by the hundred thousand.
    /// </summary>
    [Fact]
    public void A_stock_charts_lines_and_bars_do_not_cost_more_for_more_series()
    {
        ChartSeries first = Quote(0, "first", [.. Enumerable.Range(0, 5_000).Select(static at => (double?)(at % 7))]);
        ChartPlot Of(int count) => Stock([.. HighLow, .. UpDown], [first, .. Enumerable.Range(1, count - 1).Select(static at => Quote(at, "one", [1.0]))]) with
        {
            UpDownBars = new UpDownBars(150, null, null, null, null),
        };

        Cost(50);
        long few = Cost(50);
        long many = Cost(1_050);

        // A row of a thousand values for each of five thousand categories is eighty million bytes.
        (many - few).ShouldBeLessThan(40_000_000);

        long Cost(int count)
        {
            ChartSpace chart = Chart(Of(count), [Axes()[0] with { Deleted = true }, Axes()[1]]);
            using var one = new ChartRendererTests();
            long before = GC.GetAllocatedBytesForCurrentThread();
            one.Plan(chart).ShouldNotBeNull();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
    }

    // ----------------------------------------------------------------- helpers ---

    private static ChartPlot Stock(string[] decorations, params ChartSeries[] series) => LinePlot(series) with
    {
        Element = "stockChart",
        Grouping = null,
        Decorations = decorations,
    };

    /// <summary>A series without a line and without markers, as Excel writes one into a stock chart.</summary>
    private static ChartSeries Quote(int index, string name, IReadOnlyList<double?> values) =>
        Line(index, name, values, NoMarker()) with { Line = NoEdge };

    /// <summary>The upright lines inside the plot, from the left.</summary>
    private static IrLineOp[] Uprights(IReadOnlyList<IrOp> ops)
    {
        IrRect plot = PlotRect(ops);
        return [.. ops.OfType<IrLineOp>().Where(line => line.X1 == line.X2 && line.X1 > plot.X + 1.0 && line.Y1 >= plot.Y - 0.001 && line.Y2 <= plot.Y + plot.H + 0.001)];
    }
}
