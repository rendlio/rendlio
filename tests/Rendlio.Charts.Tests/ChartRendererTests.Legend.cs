using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §9 on hand-built charts: which entries a legend has, in which order, and where its own layout puts
/// them. The numbers are transcribed from §9 and §4.9.
/// </summary>
public sealed partial class ChartRendererTests
{
    // ------------------------------------------------------------ the order ---

    /// <summary>
    /// §9: a legend runs the way the series do on the plot. Clustered horizontal bars are listed from the last,
    /// unless their categories run backwards; stacked ones from the first, always; a stack that grows upwards —
    /// columns, areas or lines — from the last beside a legend that is a column and from the first in one that
    /// is a row; and everything else as it is written.
    /// </summary>
    [Theory]
    [InlineData("bar", Grouping.Clustered, false, false, LegendPosition.Right, false)]
    [InlineData("bar", Grouping.Clustered, false, true, LegendPosition.Right, false)]
    [InlineData("bar", Grouping.Clustered, true, false, LegendPosition.Right, true)]
    [InlineData("bar", Grouping.Clustered, true, true, LegendPosition.Right, true)]
    [InlineData("bar", Grouping.Clustered, false, false, LegendPosition.Bottom, false)]
    [InlineData("bar", Grouping.Stacked, false, false, LegendPosition.Right, true)]
    [InlineData("bar", Grouping.PercentStacked, true, false, LegendPosition.Bottom, true)]
    [InlineData("column", Grouping.Clustered, false, false, LegendPosition.Right, true)]
    [InlineData("column", Grouping.Clustered, true, false, LegendPosition.Right, true)]
    [InlineData("column", Grouping.Stacked, false, false, LegendPosition.Right, false)]
    [InlineData("column", Grouping.Stacked, false, false, LegendPosition.TopRight, false)]
    [InlineData("column", Grouping.Stacked, false, false, LegendPosition.Bottom, true)]
    [InlineData("area", Grouping.Stacked, false, false, LegendPosition.Left, false)]
    [InlineData("area", Grouping.Stacked, false, false, LegendPosition.Top, true)]
    [InlineData("line", Grouping.Stacked, false, false, LegendPosition.Right, false)]
    [InlineData("line", Grouping.Standard, false, false, LegendPosition.Right, true)]
    public void A_legend_lists_the_series_the_way_they_stand(
        string family,
        Grouping grouping,
        bool categoriesBackwards,
        bool valuesBackwards,
        LegendPosition position,
        bool firstFirst)
    {
        ChartPlot plot = family switch
        {
            "bar" => ColumnPlot() with { BarDir = BarDirection.Bar },
            "area" => AreaPlot(Series(0, "first", [1.0, 2.0]), Series(1, "second", [2.0, 1.0])),
            "line" => LinePlot(Series(0, "first", [1.0, 2.0]), Series(1, "second", [2.0, 1.0])),
            _ => ColumnPlot(),
        };
        IReadOnlyList<ChartAxis> axes =
        [
            Axes()[0] with { Scaling = new AxisScaling(null, null, null, categoriesBackwards) },
            Axes()[1] with { Scaling = new AxisScaling(null, null, null, valuesBackwards) },
        ];

        IReadOnlyList<IrOp> ops = Paint(Chart(plot with { Grouping = grouping }, axes) with { Legend = LegendAt(position) });

        string[] listed = [.. ops.OfType<IrTextOp>().Select(static op => op.Unicode).Where(static text => text is "first" or "second")];
        listed.ShouldBe(firstFirst ? ["first", "second"] : ["second", "first"]);
    }

    /// <summary>
    /// §9: a <c>c:legendEntry</c> that states <c>c:delete</c> takes out the entry at that place of the legend as
    /// it is listed — beside clustered horizontal bars, the first is the last series.
    /// </summary>
    [Fact]
    public void A_deleted_entry_is_counted_in_the_order_the_legend_is_listed()
    {
        ChartLegend legend = RightLegend() with { DeletedEntries = [0] };

        IReadOnlyList<IrOp> columns = Paint(Chart(ColumnPlot(), Axes()) with { Legend = legend });
        columns.OfType<IrTextOp>().ShouldNotContain(static op => op.Unicode == "first");
        Text(columns, "second").ShouldNotBeNull();

        using var other = new ChartRendererTests();
        IReadOnlyList<IrOp> bars = other.Paint(Chart(ColumnPlot() with { BarDir = BarDirection.Bar }, Axes()) with { Legend = legend });
        bars.OfType<IrTextOp>().ShouldNotContain(static op => op.Unicode == "second");
        Text(bars, "first").ShouldNotBeNull();
    }

    /// <summary>
    /// §9: the legend of one series lists its points once one of them has a look of its own — in the points'
    /// order, whichever way the bars run — and of two series the series.
    /// </summary>
    [Fact]
    public void One_point_with_a_look_of_its_own_makes_the_legend_list_the_points()
    {
        var red = Rgba.FromRgb(192, 0, 0);
        ChartSeries odd = Series(0, "only", [10.0, 20.0, 30.0]) with { Points = [new DataPoint(1, Solid(red), null, null, null)] };
        ChartPlot bars = ColumnPlot() with { BarDir = BarDirection.Bar, Series = [odd] };

        IReadOnlyList<IrOp> ops = Paint(Chart(bars, Axes()) with { Legend = RightLegend() });
        double right = PlotRect(ops).X + PlotRect(ops).W;
        string[] listed = [.. ops.OfType<IrTextOp>().Where(op => op.XPt > right).Select(static op => op.Unicode)];
        listed.ShouldBe(["cat0", "cat1", "cat2"]);
        ops.OfType<IrFillRectOp>().Where(static op => op.Rect is { W: 5.5, H: 5.5 }).Select(static op => op.Rgba)
            .ShouldBe([Accent1, red.Value, Accent1]);

        using var two = new ChartRendererTests();
        ops = two.Paint(Chart(bars with { Series = [odd, Series(1, "other", [1.0, 2.0, 3.0])] }, Axes()) with { Legend = RightLegend() });
        Text(ops, "only").ShouldNotBeNull();
        Text(ops, "other").ShouldNotBeNull();
    }

    /// <summary>
    /// §9: a chart of one series whose colours vary is listed point by point although its own fill leaves them all
    /// alike — a fill of nothing too — and a line of its own colour keeps that while its markers vary (measured).
    /// </summary>
    [Fact]
    public void A_varied_series_of_one_colour_is_listed_point_by_point()
    {
        var grey = Rgba.FromRgb(217, 217, 217);
        ChartPlot bars = ColumnPlot() with { VaryColors = true, Series = [Series(0, "only", [10.0, 20.0]) with { Fill = Solid(grey) }] };
        IReadOnlyList<IrOp> ops = Paint(Chart(bars, Axes()) with { Legend = RightLegend() });
        ops.OfType<IrTextOp>().Count(static op => op.Unicode == "cat1").ShouldBe(2, "under the plot and in the legend");
        ops.OfType<IrFillRectOp>().Count(op => op.Rgba == grey.Value).ShouldBe(4);

        using var none = new ChartRendererTests();
        ChartSeries empty = Series(0, "only", [10.0, 20.0]) with { Fill = new FillStyle(FillKind.None, null, null, false, false) };
        ops = none.Paint(Chart(bars with { Series = [empty] }, Axes()) with { Legend = RightLegend() });
        ops.OfType<IrTextOp>().Count(static op => op.Unicode == "cat1").ShouldBe(2);
        ops.OfType<IrFillRectOp>().Count().ShouldBe(2, "the chart's and the plot's own backgrounds alone");

        using var line = new ChartRendererTests();
        ChartSeries stroke = Line(0, "only", [10.0, 20.0], Circle()) with { Line = RedLine() };
        ops = line.Paint(Chart(LinePlot(stroke) with { VaryColors = true }, Axes()) with { Legend = RightLegend() });
        RedStrokes(ops).Count.ShouldBe(3, "one line, and a sample a point");
        Circles(ops, Accent1).Count.ShouldBe(2);
        Circles(ops, Accent2).Count.ShouldBe(2);
    }

    /// <summary>
    /// §7 and §9: one series is the chart's only one. Bars beside a line keep their colour whatever
    /// <c>c:varyColors</c> says, and the legend lists the two series.
    /// </summary>
    [Fact]
    public void A_second_plot_ends_the_varying_of_the_first()
    {
        ChartPlot bars = ColumnPlot() with { VaryColors = true, Series = [Series(0, "bars", [10.0, 20.0, 30.0])] };
        ChartSpace chart = Chart(bars, Axes());
        chart = chart with
        {
            PlotArea = chart.PlotArea with { Plots = [bars, LinePlot(Line(1, "line", [5.0, 6.0, 7.0]))] },
            Legend = RightLegend(),
        };

        IReadOnlyList<IrOp> ops = Paint(chart);

        Bars(ops).Count(static bar => bar.W != 19.20).ShouldBe(3, "all in the first accent");
        Text(ops, "bars").ShouldNotBeNull();
        Text(ops, "line").ShouldNotBeNull();
    }

    /// <summary>
    /// §9: a sample's marker is the series', at most 6 pt — or 0.6 of the legend's text, where that is more: 8 pt are
    /// drawn whole beside text of 16 pt, and 12 are not.
    /// </summary>
    [Theory]
    [InlineData(10.0, 5, 5.0)]
    [InlineData(10.0, 8, 6.0)]
    [InlineData(8.0, 8, 6.0)]
    [InlineData(16.0, 8, 8.0)]
    [InlineData(16.0, 12, 9.6)]
    public void A_samples_marker_is_as_large_as_the_text_beside_it_allows(double textPt, int markerPt, double drawnPt)
    {
        ChartLegend legend = RightLegend() with { TxPr = new TextProps(null, textPt, null, null, null, null, false, false) };
        ChartSeries series = Line(0, "marked", [10.0, 20.0], new Marker("circle", markerPt, null, null));

        IReadOnlyList<IrOp> ops = Paint(Chart(LinePlot(series), Axes()) with { Legend = legend });

        double[] across = [.. Circles(ops, Accent1).Select(static circle => circle.Path[0].Args[0] - circle.Path[2].Args[4])];
        across.ShouldBe([markerPt, markerPt, drawnPt], 1e-9, "two points as stated, and the sample");
    }

    // ------------------------------------------------------------ the place ---

    /// <summary>
    /// §4.5 and §9: a legend with a layout of its own stands there — in its automatic shape when the layout has
    /// no size, in one row when it has the width for it, and in a grid of equal columns otherwise — with the box
    /// the file states, and the plot as if it had not moved.
    /// </summary>
    [Fact]
    public void A_legend_stands_where_its_own_layout_puts_it()
    {
        var edge = Rgba.FromRgb(0, 96, 0);
        ChartSpace chart = Chart(ColumnPlot(), Axes());
        ChartLegend legend = RightLegend() with
        {
            Line = new LineStyle(edge, 1.0, false, false, false),
            Fill = Solid(Rgba.FromRgb(250, 250, 200)),
        };
        double plot = PlotRect(Paint(chart with { Legend = legend })).W;

        (IrRect Box, List<IrRect> Samples, double PlotWidth) At(ManualLayout layout)
        {
            using var one = new ChartRendererTests();
            IReadOnlyList<IrOp> ops = one.Paint(chart with { Legend = legend with { Layout = layout } });
            double[] corner = ops.OfType<IrStrokePathOp>().Single(op => op.Rgba == edge.Value).Path[0].Args;
            double[] across = ops.OfType<IrStrokePathOp>().Single(op => op.Rgba == edge.Value).Path[2].Args;
            return (
                new IrRect(corner[0], corner[1], across[0] - corner[0], across[1] - corner[1]),
                [.. ops.OfType<IrFillRectOp>().Select(static op => op.Rect).Where(static rect => rect is { W: 5.5, H: 5.5 })],
                PlotRect(ops).W);
        }

        // No size: the column it would have been, its box at the corner and the samples 5 pt inside it.
        var bare = new ManualLayout(null, 0.2, 0.3, null, null, LayoutMode.Edge, LayoutMode.Edge, null, null);
        (IrRect box, List<IrRect> samples, double width) = At(bare);
        (box.X, box.Y).ShouldBe((FrameLeft + 72.0, FrameTop + 72.0));
        samples[0].X.ShouldBe(box.X + 5.0, 0.001);
        (samples[1].Y - samples[0].Y).ShouldBe(18.077, 0.001);
        width.ShouldBe(plot, 0.001);

        // A width with room for both: one row, in the middle of the box, the spare width shared out.
        (box, samples, width) = At(bare with { W = 0.5, H = 0.2 });
        box.W.ShouldBe(180.0, 0.001);
        samples[1].Y.ShouldBe(samples[0].Y, 0.001);
        (samples[0].Y + 2.75).ShouldBe(box.Y + 24.0, 0.001);
        width.ShouldBe(plot, 0.001);

        // One without: a column, its rows as high as the box has room for.
        (box, samples, _) = At(bare with { W = 0.15, H = 0.4 });
        samples[1].X.ShouldBe(samples[0].X, 0.001);
        (samples[1].Y - samples[0].Y).ShouldBe(box.H / 2.0, 0.001);
    }

    /// <summary>
    /// §9: an entry that wraps makes every row of the column as high as its own, and the column is as wide as
    /// its widest line.
    /// </summary>
    [Fact]
    public void A_wrapped_entry_gives_every_entry_its_height()
    {
        ChartPlot plot = ColumnPlot() with
        {
            Series = [Series(0, "Payments received from all the customers", [1.0]), Series(1, "Costs", [2.0]), Series(2, "Net", [3.0])],
        };

        IReadOnlyList<IrOp> ops = Paint(Chart(plot, Axes()) with { Legend = RightLegend() });

        double[] rows = [.. ops.OfType<IrFillRectOp>().Where(static op => op.Rect is { W: 5.5, H: 5.5 }).Select(static op => op.Rect.Y)];
        rows.Length.ShouldBe(3);
        (rows[1] - rows[0]).ShouldBe((2.0 * Line10) + 5.87, 0.001);
        (rows[2] - rows[1]).ShouldBe((2.0 * Line10) + 5.87, 0.001);
        double widest = ops.OfType<IrTextOp>().Where(static op => op.Unicode.Contains(' ', StringComparison.Ordinal)).Max(Advance);
        IrTextOp first = ops.OfType<IrTextOp>().First(static op => op.Unicode.StartsWith("Payments", StringComparison.Ordinal));
        (first.XPt + widest).ShouldBe(FrameRight - 10.1, 0.001);
    }

    /// <summary>
    /// §9: entries that need more than nine tenths of the chart's width in one row stand in a grid of equal
    /// columns, in as few rows as hold them and as few columns as those rows need.
    /// </summary>
    [Fact]
    public void A_legend_too_long_for_one_row_is_a_grid()
    {
        string[] names = ["Northern region", "Southern region", "Eastern region", "Western region", "Head office"];
        ChartPlot plot = ColumnPlot() with { Series = [.. names.Select(static (name, at) => Series(at, name, [1.0, 2.0]))] };

        IReadOnlyList<IrOp> ops = Paint(Chart(plot, Axes()) with { Legend = LegendAt(LegendPosition.Bottom) });

        List<IrTextOp> texts = [.. names.Select(name => Text(ops, name))];
        double cell = texts.Max(Advance) + 8.0 + 3.15;
        texts[1].XPt.ShouldBe(texts[0].XPt + cell, 0.001);
        texts[2].XPt.ShouldBe(texts[1].XPt + cell, 0.001);
        texts[3].XPt.ShouldBe(texts[0].XPt, 0.001, "three to a row although four would fit: five need two rows either way");
        texts[4].XPt.ShouldBe(texts[1].XPt, 0.001);
        (texts[3].YBaselinePt - texts[0].YBaselinePt).ShouldBe(18.077, 0.001);
        texts[0].XPt.ShouldBe(FrameLeft + ((360.0 - (3.0 * cell)) / 2.0) + 3.5 + 8.0, 0.001);
        IrRect rect = PlotRect(ops);
        (rect.Y + rect.H).ShouldBe(FrameBottom - UnderBand - (2.0 * 18.077) - 4.4, 0.01);
    }

    /// <summary>
    /// A legend in the corner has the plot under it while three of it have room over each other, with 5.85 pt to spare.
    /// A longer one has the plot beside it, and both begin 6 pt lower than they would (measured).
    /// </summary>
    [Theory]
    [InlineData(false, true)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public void A_corner_legend_stands_over_the_plot_or_beside_it(bool titled, bool over)
    {
        ChartPlot plot = ColumnPlot() with { Series = [.. Enumerable.Range(0, 3).Select(static at => Series(at, "S" + (char)('a' + at), [1.0, 2.0]))] };
        ChartSpace chart = Chart(plot, Axes());
        if (titled)
        {
            chart = chart with { AutoTitleDeleted = false, Title = AxisTitleOf("Above") };
        }

        // Three rows of 18.077 pt, three times, and what is to spare: half a point more or less than that.
        using var bare = new ChartRendererTests();
        using var high = new ChartRendererTests();
        double title = PlotOf(high.PaintIn(300.0, 300.0, chart)).Y - PlotOf(bare.PaintIn(300.0, 300.0, Chart(plot, Axes()))).Y;
        double height = (9.0 * 18.077) + 5.85 + title + (over ? 0.5 : -0.5);
        IrRect alone = PlotOf(PaintIn(300.0, height, chart));
        using var one = new ChartRendererTests();
        IReadOnlyList<IrOp> ops = one.PaintIn(300.0, height, chart with { Legend = LegendAt(LegendPosition.TopRight) });
        using var beside = new ChartRendererTests();
        IReadOnlyList<IrOp> lower = beside.PaintIn(300.0, 100.0, chart with { Legend = LegendAt(LegendPosition.TopRight) });

        IrRect rect = PlotOf(ops);
        rect.Y.ShouldBe(alone.Y + (over ? 3.0 * 18.077 : 6.0), 0.01);
        (rect.Y + rect.H).ShouldBe(alone.Y + alone.H - (over ? 5.98 : 0.0), 0.01);
        rect.W.ShouldBeLessThan(alone.W - 20.0);

        // The legend of a low chart is beside its plot in any case, and begins as far from the title as this one's or 6 pt lower.
        (Text(lower, "Sa").YBaselinePt - Text(ops, "Sa").YBaselinePt).ShouldBe(over ? 6.0 : 0.0, 0.01);
    }

    /// <summary>A title that is laid over the plot moves the legend beside it no more than it moves the plot.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_legend_beside_the_plot_stands_in_the_middle_of_what_the_title_leaves(bool overlay)
    {
        ChartSpace chart = Chart(ColumnPlot(), Axes()) with { Legend = RightLegend() };
        double middle = Text(Paint(chart), "first").YBaselinePt;

        using var titled = new ChartRendererTests();
        IReadOnlyList<IrOp> ops = titled.Paint(chart with { AutoTitleDeleted = false, Title = AxisTitleOf("Above") with { Overlay = overlay } });

        double lower = Text(ops, "first").YBaselinePt - middle;
        if (overlay)
        {
            lower.ShouldBe(0.0, 0.001);
        }
        else
        {
            lower.ShouldBeGreaterThan(8.0);
        }
    }

    private static ChartLegend LegendAt(LegendPosition position) =>
        new(position, Overlay: false, Layout: null, Fill: null, Line: null, TxPr: null);
}
