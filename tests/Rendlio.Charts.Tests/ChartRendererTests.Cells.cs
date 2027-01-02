using Rendlio.Ir;

namespace Rendlio.Charts.Tests;

/// <summary>
/// What a chart makes of the cells it shows: the format of its axes, the names of its points, its title and the reach of its
/// curves. Measured on some four hundred charts that openpyxl, XlsxWriter and Excel itself wrote (Excel 16.0.20625, 2027-01-01).
/// </summary>
public sealed partial class ChartRendererTests
{
    /// <summary>§5: a linked axis takes the format of the first cell, be it empty, and not of the first that has a value.</summary>
    [Theory]
    [InlineData("0.0%", 0, null, "40.0%")]
    [InlineData("0.0%", 1, "0.00", "40.0%")]
    [InlineData("0.0%", 0, "0.00", "0.40")]
    [InlineData(null, 1, "0.00", "0.40")]
    public void An_axis_has_the_format_of_its_first_cell(string? cells, int first, string? own, string label)
    {
        ChartSeries series = Series(0, "only", [0.1, 0.2, 0.4]);
        series = series with
        {
            Values = series.Values! with
            {
                FormatCode = cells,
                Points = [.. series.Values.Points.Skip(first).Select((point, at) => at == 0 ? point with { FormatCode = own } : point)],
            },
        };

        Text(Paint(Chart(ColumnPlot() with { Series = [series] }, Axes())), label).ShouldNotBeNull();
    }

    /// <summary>
    /// §5.2: an axis of values has the format of the first cell over dates too, and not that of the earliest day (2027-01-02, seven
    /// charts over dates that are listed newest first or mixed).
    /// </summary>
    [Theory]
    [InlineData(new[] { 2, 1, 0 }, null, "40.0%")]
    [InlineData(new[] { 1, 2, 0 }, null, "40.0%")]
    [InlineData(new[] { 0, 1, 2 }, null, "40.0%")]
    [InlineData(new[] { 2, 1, 0 }, "0.000", "0.400")]
    public void The_first_cell_stays_the_first_over_dates(int[] days, string? first, string label)
    {
        ChartSpace chart = DatedChart(days, [0.1, 0.2, 0.4], "d mmm");
        ChartPlot plot = chart.PlotArea.Plots[0];
        DataRef values = plot.Series[0].Values!;
        ChartSeries series = plot.Series[0] with
        {
            Values = values with { FormatCode = "0.0%", Points = [.. values.Points.Select((point, at) => point with { FormatCode = at == 0 ? first : "0.00" })] },
        };

        Text(Paint(chart with { PlotArea = chart.PlotArea with { Plots = [plot with { Series = [series] }] } }), label).ShouldNotBeNull();
    }

    /// <summary>§5.2: on an axis of months a point is named by the first day of its month, and on one of days by its own.</summary>
    [Theory]
    [InlineData(new[] { 14, 50, 80 }, "1 Jan", "1 Feb", "1 Mar")]
    [InlineData(new[] { 14, 15, 80 }, "15 Jan", "16 Jan", "21 Mar")]
    [InlineData(new[] { 14, 500, 900 }, "1 Jan", "1 Jan", "1 Jan")]
    public void A_point_is_named_as_its_slot_is(int[] days, params string[] names)
    {
        ChartSpace chart = DatedChart(days, [10.0, 20.0, 30.0], "d mmm");
        ChartPlot plot = chart.PlotArea.Plots[0];
        DataRef dates = plot.Series[0].Categories!;
        ChartSeries series = plot.Series[0] with
        {
            Labels = Off with { ShowCategoryName = true, Position = "t" },
            Categories = dates with { Points = [.. dates.Points.Select(static point => point with { Text = null })] },
        };
        chart = chart with
        {
            PlotArea = chart.PlotArea with
            {
                Plots = [plot with { Series = [series] }],
                Axes = [chart.PlotArea.Axes[0] with { Deleted = true }, chart.PlotArea.Axes[1]],
            },
        };

        Paint(chart).OfType<IrTextOp>().Select(static op => op.Unicode).Where(static text => text.Any(char.IsLetter)).ShouldBe(names);
    }

    /// <summary>
    /// §9: the points of a scatter in several colours are listed by their x as its cell shows it, a point without one by
    /// nothing, and by their numbers where the x values are texts.
    /// </summary>
    [Theory]
    [InlineData(false, "25%", "75%")]
    [InlineData(true, "1", "2", "3")]
    public void A_scatters_points_are_listed_as_their_cells_show_them(bool isOfTexts, params string[] expected)
    {
        ChartSeries series = ScatterSeriesOf(0, [0.25, null, 0.75], [3, 4, 5], null);
        series = series with
        {
            XValues = isOfTexts
                ? series.XValues! with { IsNumeric = false, Points = [new(0, null, "a", null), new(1, null, "b", null), new(2, null, "c", null)] }
                : series.XValues! with { FormatCode = "0%" },
        };
        ChartPlot plot = ScatterPlotOf(ScatterStyle.LineMarker, series) with { VaryColors = true };

        IReadOnlyList<IrOp> ops = Paint(ScatterChart([plot]) with { Legend = RightLegend() });

        double right = PlotRect(ops).X + PlotRect(ops).W;
        ops.OfType<IrTextOp>().Where(op => op.XPt > right).Select(static op => op.Unicode).ShouldBe(expected);
    }

    /// <summary>§5.2: an axis of dates has the format of the first cell too, be it General and the others dates.</summary>
    [Theory]
    [InlineData("d mmm", null, "1 Jan")]
    [InlineData("General", "d mmm", "45292")]
    public void An_axis_of_dates_has_the_format_of_its_first_cell(string first, string? others, string label)
    {
        ChartSpace chart = DatedChart([0, 1, 2], [10.0, 20.0, 30.0], first);
        ChartPlot plot = chart.PlotArea.Plots[0];
        DataRef dates = plot.Series[0].Categories!;
        ChartSeries series = plot.Series[0] with
        {
            Categories = dates with { Points = [.. dates.Points.Select((point, at) => point with { Text = null, FormatCode = at == 0 ? null : others })] },
        };

        Text(Paint(chart with { PlotArea = chart.PlotArea with { Plots = [plot with { Series = [series] }] } }), label).ShouldNotBeNull();
    }

    /// <summary>§4 step 2: a chart is named after its series where it has one, and not after the one of several that has a name.</summary>
    [Theory]
    [InlineData(new[] { "Sales" }, false, "Sales")]
    [InlineData(new[] { "Sales" }, true, "Sales")]
    [InlineData(new[] { "Sales", null }, false, null)]
    [InlineData(new[] { "Sales", null }, true, "Chart Title")]
    [InlineData(new string?[] { null }, false, null)]
    [InlineData(new string?[] { null }, true, "Chart Title")]
    public void A_chart_is_named_after_its_only_series(string?[] names, bool stated, string? title)
    {
        ChartPlot plot = ColumnPlot() with { Series = [.. names.Select(static (name, at) => Series(at, "x", [1.0, 2.0]) with { Name = name })] };
        ChartSpace chart = Chart(plot, Axes()) with
        {
            AutoTitleDeleted = false,
            Title = stated ? new ChartTitle(null, Overlay: false, Layout: null, TxPr: null) : null,
        };

        Paint(chart).OfType<IrTextOp>().Select(static op => op.Unicode).Where(static text => text.Any(char.IsLetter) && !text.StartsWith("cat", StringComparison.Ordinal))
            .ShouldBe(title is null ? [] : [title]);
    }

    /// <summary>§4.9: a title whose cell is empty writes nothing and keeps the room of its line, over the chart and beside an axis.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_title_without_a_letter_keeps_its_room(bool hasRun)
    {
        ChartTitle empty = StyledTitle("x") with { Runs = hasRun ? [new ChartTextRun(string.Empty, null) { HasParagraphDefaults = true }] : [] };

        PlotRect(Paint(Titled(empty))).ShouldBe(PlotRect(Other(Titled(StyledTitle("x")))));
        Words(Titled(empty)).ShouldBe(Words(Titled(StyledTitle("x"))).Where(static text => text != "x"));
        PlotRect(Other(Titled(empty with { Overlay = true }))).ShouldBe(PlotRect(Other(Titled(null))));

        static ChartSpace Titled(ChartTitle? title) =>
            Chart(ColumnPlot(), [Axes()[0] with { Title = title }, Axes()[1] with { Title = title }]) with { Title = title };

        static IEnumerable<string> Words(ChartSpace chart) =>
            Other(chart).OfType<IrTextOp>().Select(static op => op.Unicode).Where(static text => text.Trim().Length > 0);

        static IReadOnlyList<IrOp> Other(ChartSpace chart)
        {
            using var other = new ChartRendererTests();
            return other.Paint(chart);
        }
    }

    /// <summary>
    /// §3.6: a smoothed curve counts for its axis a third and two thirds of the way between two points. The first of these
    /// comes back from below zero just before the first third and the second just behind it; the third is highest halfway.
    /// </summary>
    [Theory]
    [InlineData(new[] { 189.7924, 0.0, 50.0, 50.0, 50.0 }, "0", "200")]
    [InlineData(new[] { 230.0, 0.0, 50.0, 50.0, 50.0 }, "-50", "250")]
    [InlineData(new[] { 50.0, 50.0, 50.0, 0.0, 189.7924 }, "0", "200")]
    [InlineData(new[] { 50.0, 50.0, 50.0, 0.0, 230.0 }, "-50", "250")]
    [InlineData(new[] { 2008.726, 2795.257, 0.0 }, "0", "3000")]
    public void A_curve_counts_at_the_thirds_of_its_way(double[] values, string least, string greatest)
    {
        ChartSeries series = Line(0, "curve", [.. values.Select(static value => (double?)value)], NoMarker()) with { Smooth = true };

        IReadOnlyList<IrOp> ops = Paint(Chart(LinePlot(series), [Axes()[0] with { Deleted = true }, Axes()[1]]));

        string[] labels = [.. ops.OfType<IrTextOp>().OrderByDescending(static op => op.YBaselinePt).Select(static op => op.Unicode)];
        labels[0].ShouldBe(least);
        labels[^1].ShouldBe(greatest);
    }
}
