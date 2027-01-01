using Rendlio.Ir;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §4.9: what lies over what. The markers of a series without a line come after everything between the series, and
/// the words of the axes after everything in the plot.
/// </summary>
public sealed partial class ChartRendererTests
{
    /// <summary>
    /// The numbers and the names of the axes are painted over bars, areas, lines and their labels, the numbers first; the
    /// axes' titles come after those, and the chart's own title and its legend last.
    /// </summary>
    [Theory]
    [InlineData("columns")]
    [InlineData("bars")]
    [InlineData("line")]
    [InlineData("area")]
    [InlineData("stock")]
    [InlineData("radar")]
    [InlineData("scatter")]
    [InlineData("dates")]
    public void The_words_of_the_axes_come_after_everything_in_the_plot(string kind)
    {
        ChartSpace chart = kind switch
        {
            "scatter" => ScatterChart([ScatterPlotOf(ScatterStyle.LineMarker, ScatterSeriesOf(0, [1.0, 2.0, 3.0], [10.0, 20.0, 30.0], Circle()) with { Name = "only", Line = RedLine(1.0), Labels = Values })]),
            "dates" => DatedChart([0, 1, 2], [10.0, 20.0, 30.0], "d-mmm"),
            _ => OfKind(kind, Series(0, "only", [10.0, 20.0, 30.0]) with { Line = RedLine(1.0), Labels = Values }),
        };
        if (kind == "dates")
        {
            chart = chart with { PlotArea = chart.PlotArea with { Plots = [chart.PlotArea.Plots[0] with { Series = [chart.PlotArea.Plots[0].Series[0] with { Line = RedLine(1.0), Labels = Values }] }] } };
        }

        chart = chart with
        {
            AutoTitleDeleted = false,
            Title = AxisTitleOf("Above"),
            Legend = RightLegend(),
            PlotArea = chart.PlotArea with { Axes = [.. chart.PlotArea.Axes.Select(static axis => axis with { Title = AxisTitleOf("Beside") })] },
        };

        IReadOnlyList<IrOp> ops = Paint(chart);

        int title = FirstIndex(ops, static op => op is IrTextOp { Unicode: "Above" });
        int label = LastIndex(ops, static op => op is IrTextOp { Unicode: var text } && text.EndsWith(".00", StringComparison.Ordinal));
        int series = LastIndex([.. ops.Take(title)], static op => op is IrStrokePathOp { Rgba: 0xFF0000FF } or IrFillPathOp { Rgba: Accent1 } or IrFillRectOp { Rgba: Accent1 });
        int number = FirstIndex(ops, static op => op is IrTextOp { Unicode: "10" or "20" or "0" or "0.5" });
        label.ShouldBeGreaterThan(0);
        series.ShouldBeGreaterThan(0);
        number.ShouldBeGreaterThan(label);
        if (kind is not ("scatter" or "line" or "dates" or "stock"))
        {
            number.ShouldBeGreaterThan(series);
        }

        title.ShouldBeGreaterThan(number);
        FirstIndex(ops, op => op is IrTextOp { Unicode: var text } && text == (kind == "dates" ? "dated" : "only")).ShouldBeGreaterThan(title);
        if (kind is not "scatter")
        {
            string first = kind == "dates" ? "1-Jan" : "cat0";
            FirstIndex(ops, op => op is IrTextOp { Unicode: var text } && text == first)
                .ShouldBeInRange(LastIndex(ops, static op => op is IrTextOp { Unicode: "10" or "20" or "30" }), title);
        }

        if (kind is "columns" or "line" or "area" or "stock" or "scatter" or "dates")
        {
            FirstIndex(ops, static op => op is IrTextOp { Unicode: "Beside" }).ShouldBeInRange(number, title, "under the plot");
        }
    }

    /// <summary>The numbers of the second value axis come before those of the first.</summary>
    [Fact]
    public void The_numbers_of_a_second_axis_are_painted_first()
    {
        ChartPlot line = LinePlot(Line(2, "line", [500.0, 800.0, 650.0], NoMarker()));

        IReadOnlyList<IrOp> ops = Paint(TwoPairs(ColumnPlot(), line, SecondAxes()));

        FirstIndex(ops, static op => op is IrTextOp { Unicode: "900" }).ShouldBeLessThan(FirstIndex(ops, static op => op is IrTextOp { Unicode: "35" }));
    }

    /// <summary>
    /// The markers of a series without a line lie over the high-low lines and the up and down bars, as a close that is a
    /// mark on its bar needs it; those of a series with a line are under them.
    /// </summary>
    [Theory]
    [InlineData("stockChart", false)]
    [InlineData("stockChart", true)]
    [InlineData("lineChart", false)]
    [InlineData("lineChart", true)]
    public void A_mark_without_a_line_lies_over_what_stands_between_the_series(string element, bool lined)
    {
        ChartSeries[] series = Quotes;
        series[3] = series[3] with { Marker = Circle(), Line = lined ? RedLine(1.0) : NoEdge };
        ChartPlot plot = Stock([.. HighLow, .. UpDown, .. Drop], series) with
        {
            Element = element,
            UpDownBars = new UpDownBars(150, Solid(0x00FF00), NoEdge, Solid(0x0000FF), NoEdge),
        };

        IReadOnlyList<IrOp> ops = Paint(Chart(plot, Axes()));

        IrRect inside = PlotRect(ops);
        int bar = LastIndex(ops, static op => op is IrFillRectOp { Rgba: 0x0000FFFF });
        int line = LastIndex(ops, op => op is IrLineOp upright && upright.X1 == upright.X2 && upright.X1 > inside.X + 1.0 && upright.Y2 <= inside.Y + inside.H + 0.001);
        (int first, int last) = (FirstIndex(ops, static op => op is IrFillPathOp), LastIndex(ops, static op => op is IrFillPathOp));
        ops.OfType<IrFillPathOp>().Count().ShouldBe(3);
        if (lined)
        {
            last.ShouldBeLessThan(Math.Min(bar, line));
        }
        else
        {
            first.ShouldBeGreaterThan(Math.Max(bar, line));
        }
    }

    /// <summary>In every chart of lines the markers of a series without one come after the series that have one, whatever their order.</summary>
    [Theory]
    [InlineData("line")]
    [InlineData("scatter")]
    [InlineData("radar")]
    public void Marks_without_a_line_come_after_the_lines(string kind)
    {
        ChartSeries[] pair = kind == "scatter"
            ?
            [
                ScatterSeriesOf(0, [1.0, 2.0, 3.0], [10.0, 20.0, 30.0], Circle()) with { Line = NoEdge },
                ScatterSeriesOf(1, [1.0, 2.0, 3.0], [30.0, 20.0, 10.0], Circle()) with { Line = RedLine(1.0) },
            ]
            :
            [
                Line(0, "bare", [10.0, 20.0, 30.0], Circle()) with { Line = NoEdge },
                Line(1, "lined", [30.0, 20.0, 10.0], Circle()) with { Line = RedLine(1.0) },
            ];
        ChartSpace chart = kind switch
        {
            "scatter" => ScatterChart([ScatterPlotOf(ScatterStyle.LineMarker, pair)]),
            "radar" => Chart(Radar(pair), RadarAxes()),
            _ => Chart(LinePlot(pair), Axes()),
        };

        IReadOnlyList<IrOp> ops = Paint(chart);

        int bare = FirstIndex(ops, static op => op is IrFillPathOp { Rgba: Accent1 });
        bare.ShouldBeGreaterThan(LastIndex(ops, static op => op is IrStrokePathOp { Rgba: 0xFF0000FF }), "the line");
        bare.ShouldBeGreaterThan(LastIndex(ops, static op => op is IrFillPathOp { Rgba: Accent2 }), "and its marks");
        Circles(ops, Accent1).Count.ShouldBe(3);
        Unbalanced(ops).ShouldBe(0);
    }
}
