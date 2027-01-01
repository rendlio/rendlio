using Rendlio.Ir;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §2, §5 and §6: what an axis makes of cells that are empty or hold <c>#N/A</c>. Every expectation is Excel's own
/// axis over the same cells.
/// </summary>
public sealed partial class ChartRendererTests
{
    /// <summary>§5 step 1: a chart over a range nobody has filled in has Excel's axis in every family, on a scatter both of them.</summary>
    [Theory]
    [InlineData("bar")]
    [InlineData("line")]
    [InlineData("area")]
    [InlineData("scatter")]
    public void A_chart_without_a_number_is_labelled_from_0_to_1_2(string family)
    {
        // A cache that states no point at all is the same as one of empty cells: it is how Excel saves the first.
        foreach (IReadOnlyList<double?> values in new IReadOnlyList<double?>[] { [null, null, null], [] })
        {
            using var one = new ChartRendererTests();
            string[] labels = ValueLabelsOf(one.Paint(family switch
            {
                "bar" => Chart(ColumnPlot() with { Series = [Sparse(0, "plan", values)] }, Axes()),
                "line" => Chart(LinePlot(Line(0, "plan", values, NoMarker())), Axes()),
                "area" => Chart(AreaPlot(Sparse(0, "plan", values)), Axes()),
                _ => ScatterChart([ScatterPlotOf(ScatterStyle.LineMarker, ScatterSeriesOf(0, [.. values], [.. values], null))]),
            }));

            string[] scale = ["0", "0.2", "0.4", "0.6", "0.8", "1", "1.2"];
            labels.Order(StringComparer.Ordinal).ShouldBe(family == "scatter" ? [.. scale.SelectMany(static label => new[] { label, label })] : scale);
        }
    }

    /// <summary>
    /// §5 step 3: where the values stand far from zero, a column of <c>#N/A</c> is one of zero, and a column over an empty
    /// cell is none. In a stack and on a line neither takes the axis down to it.
    /// </summary>
    [Theory]
    [InlineData("bar", true, "0", "1200")]
    [InlineData("bar", false, "984", "1002")]
    [InlineData("stack", true, "984", "1002")]
    [InlineData("line", true, "984", "1002")]
    public void A_column_of_NA_counts_as_zero_on_the_axis(string family, bool notAvailable, string low, string high)
    {
        ChartSeries series = Sparse(0, "sales", [990.0, null, 1000.0, 995.0]);
        if (notAvailable)
        {
            series = series with { Values = series.Values! with { Points = [.. series.Values.Points, new CachePoint(1, null, null, null) { NotAvailable = true }] } };
        }

        string[] labels = ValueLabelsOf(Paint(family switch
        {
            "line" => Chart(LinePlot(series with { Marker = NoMarker() }), Axes()),
            "stack" => Chart(ColumnPlot() with { Grouping = Grouping.Stacked, Overlap = 100, Series = [series] }, Axes()),
            _ => Chart(ColumnPlot() with { Series = [series] }, Axes()),
        }));

        (labels[0], labels[^1]).ShouldBe((low, high));
    }

    /// <summary>
    /// §6: a stacked area runs through an empty cell at the height of what is under it, whatever the file says of blanks,
    /// so its axis begins at zero; stacked columns begin there only where the file shows blanks as zero.
    /// </summary>
    [Theory]
    [InlineData("area", DisplayBlanks.Gap, "0")]
    [InlineData("area", DisplayBlanks.Zero, "0")]
    [InlineData("bar", DisplayBlanks.Gap, "1020")]
    [InlineData("bar", DisplayBlanks.Zero, "0")]
    public void A_blank_in_a_stack_is_a_zero_of_an_area_and_of_columns_that_show_it_as_one(string family, DisplayBlanks blanks, string low)
    {
        ChartSeries series = Sparse(0, "sales", [1030.0, null, 1050.0, 1045.0]);
        ChartPlot plot = family == "area"
            ? AreaPlot(series) with { Grouping = Grouping.Stacked }
            : ColumnPlot() with { Grouping = Grouping.Stacked, Overlap = 100, Series = [series] };

        ValueLabelsOf(Paint(Chart(plot, Axes()) with { DispBlanksAs = blanks }))[0].ShouldBe(low);
    }

    /// <summary>
    /// §5: the two axes of a scatter reach over all the numbers of their own column, those without a partner too: a list
    /// of dates with the first two readings entered is drawn over all the dates.
    /// </summary>
    [Fact]
    public void A_scatters_axes_reach_over_every_number_of_their_columns()
    {
        IReadOnlyList<IrOp> ops = Paint(ScatterChart(
            [ScatterPlotOf(ScatterStyle.LineMarker, ScatterSeriesOf(0, [10, 20, 30, 400, null], [3, 5, null, null, 70], null))]));

        IrRect plot = PlotRect(ops);
        IrTextOp[] labels = [.. ops.OfType<IrTextOp>().Where(static op => Number(op.Unicode) is not null)];
        labels.Where(op => op.XPt > plot.X - 1.0 && op.YBaselinePt > plot.Y + plot.H).Select(static op => Number(op.Unicode)!.Value).Max().ShouldBeGreaterThan(400.0);
        LabelsBeside(ops, plot, right: false)[^1].ShouldBe("80");
    }

    /// <summary>
    /// §2: a category whose cell is empty has no name — on the axis, in a pie's legend and beside its slices — and where
    /// none has one the axis keeps no line for them. Only a chart that names no categories at all counts them.
    /// </summary>
    [Fact]
    public void An_empty_category_cell_gives_no_name_and_no_number()
    {
        ChartSeries series = Series(0, "only", [3.0, 5.0, 4.0]);
        ChartSpace Over(DataRef? categories) => Chart(ColumnPlot() with { Series = [series with { Categories = categories }] }, Axes());

        (string[] Names, double Foot) Axis(ChartSpace chart)
        {
            using var one = new ChartRendererTests();
            IReadOnlyList<IrOp> ops = one.Paint(chart);
            IrRect plot = PlotRect(ops);
            return ([.. ops.OfType<IrTextOp>().Where(op => op.YBaselinePt > plot.Y + plot.H && op.XPt > plot.X).Select(static op => op.Unicode)], plot.Y + plot.H);
        }

        DataRef some = Texts("North", "South", "East");
        (string[] all, double foot) = Axis(Over(some));
        all.ShouldBe(["North", "South", "East"]);
        Axis(Over(some with { Points = [some.Points[0], some.Points[2]] })).Names.ShouldBe(["North", "East"]);
        Axis(Over(null)).Names.ShouldBe(["1", "2", "3"]);

        foreach (DataRef empty in new[] { some with { Points = [] }, Texts(string.Empty, string.Empty, string.Empty) })
        {
            (string[] none, double lower) = Axis(Over(empty));
            none.ShouldBeEmpty();
            lower.ShouldBe(foot + Line10, 0.5, "no line is kept for the names");
        }

        ChartSeries pie = PieSeries(0, "share", [3.0, 5.0, 4.0]) with { Categories = some with { Points = [some.Points[0]] } };
        IReadOnlyList<IrOp> round = Paint(Chart(PiePlot(pie)) with { Legend = RightLegend() });
        round.OfType<IrTextOp>().Select(static op => op.Unicode).ShouldBe(["North"]);
    }
}
