using Rendlio.Ir;
using Rendlio.Report;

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
    /// §6: a line runs on over <c>#N/A</c> as if the cell were not there, whatever stands for an empty one, and draws no
    /// marker at it; beside an empty cell it is broken as that says. Where the file states that <c>#N/A</c> is an empty
    /// cell, it is one. Each row is Excel's line over the same twelve cells, and its markers.
    /// </summary>
    /// <param name="rule">The chart's <c>c:dispBlanksAs</c>.</param>
    /// <param name="asBlank">Its <c>c16r3:dispNaAsBlank</c>, or null for a part without one.</param>
    /// <param name="runs">The points each stroke goes through.</param>
    [Theory]
    [InlineData("gap", null, "1 2 4 | 9 10")]
    [InlineData("gap", "0", "1 2 4 | 9 10")]
    [InlineData("gap", "1", "1 2 | 9 10")]
    [InlineData("zero", null, "1 2 4 5 6 8 9 10")]
    [InlineData("zero", "0", "1 2 4 5 6 8 9 10")]
    [InlineData("zero", "1", "0 1 2 3 4 5 6 7 8 9 10 11")]
    [InlineData("span", null, "1 2 4 6 9 10")]
    [InlineData("span", "1", "1 2 4 6 9 10")]
    public void A_line_runs_on_over_NA(string rule, string? asBlank, string runs)
    {
        string[] cells = ["#N/A", "30", "40", "#N/A", "50", "", "45", "#N/A", "", "35", "20", "#N/A"];
        string values = $"""
            <c:numRef><c:numCache><c:ptCount val="12"/>{string.Concat(cells.Select(static (cell, at) => cell.Length == 0 ? string.Empty : $"<c:pt idx=\"{at}\"><c:v>{cell}</c:v></c:pt>"))}</c:numCache></c:numRef>
            """;
        string places = $"""
            <c:numRef><c:numCache><c:ptCount val="12"/>{string.Concat(Enumerable.Range(0, 12).Select(static at => $"<c:pt idx=\"{at}\"><c:v>{at + 1}</c:v></c:pt>"))}</c:numCache></c:numRef>
            """;
        string extension = asBlank is null ? string.Empty : $"""
            <c:extLst><c:ext uri="x" xmlns:c16r3="http://schemas.microsoft.com/office/drawing/2017/03/chart"><c16r3:dataDisplayOptions16><c16r3:dispNaAsBlank val="{asBlank}"/></c16r3:dataDisplayOptions16></c:ext></c:extLst>
            """;

        foreach (string family in new[] { "line", "scatter", "scatter of names" })
        {
            string series = $"""<c:varyColors val="0"/><c:ser><c:idx val="0"/><c:order val="0"/><c:marker><c:symbol val="circle"/><c:size val="5"/></c:marker>""";
            string plot = family == "line"
                ? $"""<c:lineChart><c:grouping val="standard"/>{series}<c:val>{values}</c:val><c:smooth val="0"/></c:ser><c:axId val="1"/><c:axId val="2"/></c:lineChart>"""
                : $"""<c:scatterChart><c:scatterStyle val="lineMarker"/>{series}{(family == "scatter" ? $"<c:xVal>{places}</c:xVal>" : string.Empty)}<c:yVal>{values}</c:yVal><c:smooth val="0"/></c:ser><c:axId val="1"/><c:axId val="2"/></c:scatterChart>""";
            string across = family == "line" ? "catAx" : "valAx";
            ChartSpace chart = ChartRun.Model($"""
                <c:chartSpace xmlns:c="{ChartParts.ChartNamespace}"><c:chart><c:autoTitleDeleted val="1"/><c:plotArea>{plot}
                <c:{across}><c:axId val="1"/><c:delete val="0"/><c:axPos val="b"/><c:crossAx val="2"/></c:{across}>
                <c:valAx><c:axId val="2"/><c:delete val="0"/><c:axPos val="l"/><c:crossAx val="1"/></c:valAx>
                </c:plotArea><c:dispBlanksAs val="{rule}"/>{extension}</c:chart></c:chartSpace>
                """).ShouldNotBeNull();

            using var one = new ChartRendererTests();
            IReadOnlyList<IrOp> ops = one.Paint(chart);
            IrRect area = PlotRect(ops);
            double end = family == "line" ? 12.5 : Number(ops.OfType<IrTextOp>().Where(op => op.YBaselinePt > area.Y + area.H).MaxBy(static op => op.XPt)!.Unicode)!.Value;
            double start = family == "line" ? 0.5 : 0.0;
            string PointAt(double x) => $"{Math.Round(start + ((x - area.X) / area.W * (end - start)), 6) - 1.0:0.###}";

            string.Join(" | ", Polylines(ops, Accent1).Select(run => string.Join(' ', run.Path.Select(segment => PointAt(segment.Args[0]))))).ShouldBe(runs, family);
            string.Join(' ', Circles(ops, Accent1).Select(static circle => Box(circle.Path).CentreX).Order().Select(PointAt)).ShouldBe(
                rule == "gap" ? "1 2 4 6 9 10" : runs, $"the markers of the {family}");
            one.Report().Features.ShouldNotContain(static entry => entry.Id == Features.F_CHT_Markers && entry.Status == FeatureStatus.Approximated, "no marker that Excel draws is left out");
        }
    }

    /// <summary>§6: what points of <c>#N/A</c> leave of a stretch of empty cells, whose ends a line at zero is drawn between.</summary>
    [Theory]
    [InlineData(2, 8, "2-2 4-6 8-8")]
    [InlineData(3, 7, "4-6")]
    [InlineData(4, 6, "4-6")]
    [InlineData(7, 7, "")]
    public void Points_passed_over_leave_the_stretches_between_them(int from, int to, string stretches) =>
        string.Join(' ', new PassedPoints([7, 3, 7]).Between(from, to).Select(static one => $"{one.First}-{one.Last}")).ShouldBe(stretches);

    /// <summary>§6: under <c>zero</c> an <c>#N/A</c> that a line runs on over counts on the axis all the same.</summary>
    [Theory]
    [InlineData(DisplayBlanks.Zero, "0", "1200")]
    [InlineData(DisplayBlanks.Gap, "1020", "1055")]
    public void An_NA_a_line_runs_on_over_is_a_zero_on_the_axis_where_blanks_are(DisplayBlanks blanks, string low, string high)
    {
        ChartSeries series = Sparse(0, "sales", [1030.0, null, 1050.0, 1045.0]);
        DataRef values = series.Values! with { Points = [.. series.Values.Points, new CachePoint(1, null, null, null) { NotAvailable = true }] };
        ChartSpace line = Chart(LinePlot(series with { Values = values, Marker = NoMarker() }), Axes()) with { DispBlanksAs = blanks };
        ChartSpace scatter = ScatterChart([ScatterPlotOf(ScatterStyle.Line, ScatterSeriesOf(0, [1, 2, 3, 4], [], null) with { YValues = values })]) with { DispBlanksAs = blanks };

        string[] labels = ValueLabelsOf(Paint(line));
        (labels[0], labels[^1]).ShouldBe((low, high));
        using var other = new ChartRendererTests();
        IReadOnlyList<IrOp> ops = other.Paint(scatter);
        labels = [.. LabelsBeside(ops, PlotRect(ops), right: false).Where(label => blanks == DisplayBlanks.Zero || label != "0")];
        (labels[0], labels[^1]).ShouldBe((blanks == DisplayBlanks.Zero ? low : "1025", high));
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

        // A cache of no points at all is of one cell: the axis has a mark at each end.
        IReadOnlyList<IrOp> bare = Paint(Chart(ColumnPlot() with { Series = [Sparse(1, "bare", []) with { Categories = Texts() }] }, Axes()));
        IrRect area = PlotRect(bare);
        bare.OfType<IrLineOp>().Where(op => op.X1 == op.X2 && Math.Max(op.Y1, op.Y2) > area.Y + area.H + 1.0).Select(static op => Math.Round(op.X1, 3)).Order()
            .ShouldBe([Math.Round(area.X, 3), Math.Round(area.X + area.W, 3)]);

        ChartSeries pie = PieSeries(0, "share", [3.0, 5.0, 4.0]) with { Categories = some with { Points = [some.Points[0]] } };
        IReadOnlyList<IrOp> round = Paint(Chart(PiePlot(pie)) with { Legend = RightLegend() });
        round.OfType<IrTextOp>().Select(static op => op.Unicode).ShouldBe(["North"]);
    }
}
