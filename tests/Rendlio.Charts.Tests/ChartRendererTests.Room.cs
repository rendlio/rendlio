using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §4 and §5 on charts with little room, which a chart gets as soon as the columns under it are narrow or
/// hidden: none of them ends the conversion, and each keeps what Excel keeps of it.
/// </summary>
public sealed partial class ChartRendererTests
{
    /// <summary>Category names whose first words are one to six letters long.</summary>
    private static readonly string[] Names = ["A 2024", "El Paso", "New York", "July 2024", "April 2024", "August 2024", "Total", ""];

    // -------------------------------------------------------- every width ---

    /// <summary>
    /// A bar chart of any width is drawn, with a legend and an axis title and without: its categories are cut, one
    /// letter to a line where no more fits, and an ellipsis never stands alone.
    /// </summary>
    [Fact]
    public void A_bar_chart_of_any_width_is_drawn()
    {
        ChartPlot bars = ColumnPlot() with { BarDir = BarDirection.Bar, Series = [Named(Names, [1, 2, 3, 4, 5, 6, 7, 8])] };
        ChartSpace bare = Chart(bars, Axes());
        ChartSpace full = Chart(bars, [Axes()[0] with { Title = StyledTitle("Region") }, Axes()[1]]) with { Legend = RightLegend() };

        for (double width = 4.0; width <= 150.0; width += 2.0)
        {
            foreach (ChartSpace chart in new[] { bare, full })
            {
                IReadOnlyList<IrOp> ops = PaintIn(width, 216.0, chart);
                ops.ShouldNotBeEmpty();
                ops.OfType<IrTextOp>().ShouldAllBe(static op => op.Unicode != "…");
            }
        }
    }

    /// <summary>The same for numbers at the ends of what a cell can hold, whose labels are left out where they do not fit.</summary>
    [Theory]
    [InlineData(1.5e308)]
    [InlineData(-1.5e308)]
    [InlineData(1e-308)]
    [InlineData(double.Epsilon)]
    public void A_bar_chart_of_any_number_is_drawn(double value)
    {
        ChartPlot bars = ColumnPlot() with { BarDir = BarDirection.Bar, Series = [Named(["A", "B"], [value, value / 3.0])] };
        foreach (double width in new[] { 30.0, 60.0, 120.0, 360.0 })
        {
            foreach (IrOp op in PaintIn(width, 120.0, Chart(bars, Axes())))
            {
                if (op is IrLineOp line)
                {
                    double.IsFinite(line.X1 + line.X2 + line.Y1 + line.Y2).ShouldBeTrue();
                }

                if (op is IrTextOp text)
                {
                    double.IsFinite(text.XPt + text.YBaselinePt).ShouldBeTrue();
                }
            }
        }
    }

    /// <summary>
    /// The same for categories under the plot, in charts of any height: a turned label with no room for its first
    /// letter keeps that letter, and one that begins with a blank or a line break is not drawn at all (measured).
    /// </summary>
    [Theory]
    [InlineData(" Northern region of the country")]
    [InlineData("\nNorthern region of the country")]
    [InlineData("Donaudampfschifffahrtsgesellschaft")]
    public void A_chart_of_any_height_is_drawn(string label)
    {
        ChartSeries series = Named([label, "Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul"], [1, 2, 3, 4, 5, 6, 7, 8]);
        ChartSpace chart = Chart(ColumnPlot() with { Series = [series] }, Axes());

        for (double height = 4.0; height <= 150.0; height += 2.0)
        {
            PaintIn(300.0, height, chart).ShouldNotBeEmpty();
        }
    }

    /// <summary>A turned label of a blank and a word too long for it is nothing on the page, not a lone ellipsis.</summary>
    [Fact]
    public void A_cut_label_that_begins_with_a_blank_is_not_drawn()
    {
        int Outlines(string first)
        {
            using var one = new ChartRendererTests();
            ChartSeries series = Named(
                [first, .. Enumerable.Repeat("Donaudampfschifffahrt", 7)],
                [1, 2, 3, 4, 5, 6, 7, 8]);
            return one.PaintIn(300.0, 144.0, Chart(ColumnPlot() with { Series = [series] }, Axes())).OfType<IrFillPathOp>().Count();
        }

        Outlines("Kraftfahrzeughaftpflichtversicherung").ShouldBe(8);
        Outlines(" Kraftfahrzeughaftpflichtversicherung").ShouldBe(7);
    }

    /// <summary>
    /// §5: one letter a line where a line has room for no more, and an ellipsis after the last: a chart of
    /// 100 × 216 pt with a legend and an axis title, as Excel draws it.
    /// </summary>
    [Fact]
    public void Labels_with_room_for_one_letter_have_one_letter_a_line()
    {
        ChartPlot bars = ColumnPlot() with { BarDir = BarDirection.Bar, Series = [Named(["Q1 2024", "Jan 2024", "July 2024"], [1, 2, 3])] };
        IReadOnlyList<ChartAxis> axes = [Axes()[0] with { Title = StyledTitle("Region") }, Axes()[1]];

        IReadOnlyList<IrOp> ops = PaintIn(70.0, 120.0, Chart(bars, axes) with { Legend = RightLegend() });

        string[] lines = [.. ops.OfType<IrTextOp>().Select(static op => op.Unicode)];
        lines.ShouldContain("Q");
        lines.ShouldContain("1…");
        lines.ShouldContain("J");
        lines.ShouldContain("a…");
        lines.ShouldContain("u…");
    }

    /// <summary>§4 step 4: a chart with no room for a plot keeps a line of one, 0.12 pt wide or high, with its axes.</summary>
    [Fact]
    public void A_chart_too_small_for_a_plot_keeps_a_line_of_one()
    {
        IReadOnlyList<IrOp> narrow = PaintIn(36.0, 216.0, Chart(ColumnPlot(), Axes()));
        PlotOf(narrow).W.ShouldBe(0.12, 1e-9);
        Text(narrow, "0").ShouldNotBeNull();

        using var other = new ChartRendererTests();
        IReadOnlyList<IrOp> low = other.PaintIn(200.0, 24.0, Chart(ColumnPlot(), Axes()));
        PlotOf(low).H.ShouldBe(0.12, 1e-9);
        Status(other.Report(), Features.F_CHT_AxisValue).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>
    /// §4 step 4: in a low chart the plot keeps half of what is under the title, less 3.52 pt, and its labels
    /// slide out under it: 7.24 pt of 40, 2.24 of 30, and what the labels leave from 47 on.
    /// </summary>
    [Theory]
    [InlineData(40.0, 7.24)]
    [InlineData(30.0, 2.24)]
    [InlineData(60.0, 23.842)]
    public void A_low_chart_keeps_half_its_height_for_the_plot(double height, double plot)
    {
        PlotOf(PaintIn(360.0, height, Chart(ColumnPlot(), Axes()))).H.ShouldBe(plot, 0.001);
    }

    // ------------------------------------------------- how many are drawn ---

    /// <summary>
    /// §5: every n-th label, n the least at which one way of setting them fits — level when n slots hold the
    /// widest, on end when they hold a line. Numbers from 1 are thinned and stay level; years are set on end
    /// while a slot holds a line, thinned when two hold one of them, and both past that.
    /// </summary>
    [Theory]
    [InlineData(1, 60, 2, true)]
    [InlineData(1, 75, 3, true)]
    [InlineData(1, 100, 4, false)]
    [InlineData(1, 200, 8, false)]
    [InlineData(2001, 24, 1, false)]
    [InlineData(2001, 30, 2, true)]
    [InlineData(2001, 40, 2, false)]
    [InlineData(2001, 90, 4, false)]
    public void Labels_are_thinned_before_they_are_turned_where_that_is_enough(int from, int count, int every, bool level)
    {
        string[] labels = [.. Enumerable.Range(from, count).Select(static number => number.ToString(System.Globalization.CultureInfo.InvariantCulture))];
        ChartSeries series = Named(labels, [.. Enumerable.Repeat(10.0, count)]);
        IReadOnlyList<ChartAxis> axes = [Axes()[0], Axes()[1] with { TickLabelPosition = TickLabelPosition.None }];

        // A plot of the width Excel's had: 323 pt.
        IReadOnlyList<IrOp> ops = PaintIn(345.0, 216.0, Chart(ColumnPlot() with { Series = [series] }, axes));

        string[] drawn = [.. ops.OfType<IrTextOp>().Select(static op => op.Unicode)];
        int expected = (count + every - 1) / every;
        if (level)
        {
            drawn.ShouldBe([.. labels.Where((_, at) => at % every == 0)]);
        }
        else
        {
            drawn.ShouldBeEmpty("set on end");
            ops.OfType<IrFillPathOp>().Count().ShouldBe(expected);
        }
    }

    /// <summary>§5: names of two words are wrapped at every second slot rather than turned there, and an axis with no room for two has its first label alone.</summary>
    [Fact]
    public void Two_words_wrap_over_two_slots_and_one_label_may_be_all_there_is()
    {
        string[] months = [.. "Jan Feb Mar Apr Jun Jul Aug Sep Oct Nov".Split(' ').Select(static month => month + " 24")];
        ChartSpace Of(string[] labels) => Chart(
            ColumnPlot() with { Series = [Named(labels, [.. labels.Select(static _ => 10.0)])] },
            [Axes()[0], Axes()[1] with { TickLabelPosition = TickLabelPosition.None }]);

        string[] wrapped = [.. PaintIn(125.0, 216.0, Of(months)).OfType<IrTextOp>().Select(static op => op.Unicode)];
        wrapped.ShouldBe(["Jan", "24", "Mar", "24", "Jun", "24", "Aug", "24", "Oct", "24"]);

        using var one = new ChartRendererTests();
        one.PaintIn(44.0, 216.0, Of(["Q1", "Q2", "Q3", "Q4"])).OfType<IrTextOp>().Select(static op => op.Unicode).ShouldBe(["Q1"]);
    }

    /// <summary>
    /// §5 step 7: an upright axis steps down to one division, and a level one whose labels are wider than they are
    /// apart has every n-th of them alone, with its gridline — the ends stay (measured).
    /// </summary>
    [Fact]
    public void Value_labels_never_stand_on_each_other()
    {
        IReadOnlyList<IrOp> low = PaintIn(200.0, 40.0, Chart(OneSeries([12.0, 20.0]), Axes()));
        low.OfType<IrTextOp>().Select(static op => op.Unicode).Where(IsNumber).ShouldBe(["0", "50"]);

        ChartPlot bars = ColumnPlot() with { BarDir = BarDirection.Bar };
        using var narrow = new ChartRendererTests();
        IReadOnlyList<IrOp> ops = narrow.PaintIn(44.0, 120.0, Chart(bars with { Series = [Named(["A", "B"], [6.0, 3.0])] }, Axes()));
        ops.OfType<IrTextOp>().Select(static op => op.Unicode).Where(IsNumber).ShouldBe(["0"]);
        IrRect plot = PlotOf(ops);
        ops.OfType<IrFillRectOp>().First(static op => op.Rgba == Accent1).Rect.W.ShouldBe(0.6 * plot.W, 0.001, "the axis still ends at ten");

        using var wide = new ChartRendererTests();
        ops = wide.PaintIn(280.0, 120.0, Chart(bars with { Series = [Named(["A", "B"], [95_000_000.0, 47_500_000.0])] }, Axes()));
        ops.OfType<IrTextOp>().Select(static op => op.Unicode).Where(IsNumber).ShouldBe(["0", "40000000", "80000000"]);
        Status(wide.Report(), Features.F_CHT_AxisValue).ShouldBe(FeatureStatus.Rendered, "Excel leaves the same numbers out");
        Status(narrow.Report(), Features.F_CHT_AxisValue).ShouldBe(FeatureStatus.Rendered, "one division is what Excel has there");
        plot = PlotOf(ops);
        ops.OfType<IrLineOp>().Where(static op => op.X1 == op.X2 && op.Y2 - op.Y1 > 50.0).Select(static op => op.X1).Distinct()
            .ShouldBe([plot.X, plot.X + (0.4 * plot.W), plot.X + (0.8 * plot.W)], 0.001);
    }

    /// <summary>
    /// §5: the General format writes a billion and more with an exponent on an axis, where a cell would not; a
    /// stated format writes what it says (measured).
    /// </summary>
    [Fact]
    public void Billions_on_an_axis_are_written_with_an_exponent()
    {
        ChartSpace Of(ChartPlot plot, string? code) => Chart(
            plot,
            [Axes()[0], Axes()[1] with { NumberFormat = code is null ? null : new NumberFormat(code, SourceLinked: false) }]);
        string[] Labels(ChartSpace chart, double width)
        {
            using var one = new ChartRendererTests();
            return [.. one.PaintIn(width, 160.0, chart).OfType<IrTextOp>().Select(static op => op.Unicode).Where(static text => !text.StartsWith("cat", StringComparison.Ordinal))];
        }

        ChartPlot columns = OneSeries([2.2e9, 1.1e9]);
        Labels(Of(columns, null), 240.0).ShouldBe(["0", "500000000", "1E+09", "1.5E+09", "2E+09", "2.5E+09"]);
        Labels(Of(columns, "General"), 240.0)[^1].ShouldBe("2.5E+09");
        Labels(Of(columns, "0"), 240.0)[^1].ShouldBe("2500000000");
        Labels(Of(columns with { BarDir = BarDirection.Bar }, null), 360.0).ShouldBe(["0", "500000000", "1E+09", "1.5E+09", "2E+09", "2.5E+09"]);
        Labels(Of(OneSeries([2.2e8, 1.1e8]), null), 240.0)[^1].ShouldBe("250000000");
    }

    /// <summary>
    /// §9: how many rows a side legend has. Five need 98 pt of a chart without a title and two 38, though they
    /// are drawn 18.08 apart: 97 pt hold four, 99 all five (measured).
    /// </summary>
    [Theory]
    [InlineData(97.0, 4)]
    [InlineData(99.0, 5)]
    public void A_side_legend_has_as_many_rows_as_excels(double height, int rows)
    {
        ChartPlot plot = ColumnPlot() with { Series = [.. Enumerable.Range(0, 5).Select(static at => Series(at, "S" + (char)('a' + at), [1.0, 2.0]))] };

        IReadOnlyList<IrOp> ops = PaintIn(300.0, height, Chart(plot, Axes()) with { Legend = RightLegend() });

        ops.OfType<IrTextOp>().Count(static op => op.Unicode.StartsWith('S')).ShouldBe(rows);
    }

    /// <summary>§5: a label of a cell's 32,767 characters is what its beginning is, and costs no more.</summary>
    [Theory]
    [InlineData(BarDirection.Bar)]
    [InlineData(BarDirection.Column)]
    public void A_label_of_thousands_of_letters_is_drawn_as_its_beginning(BarDirection direction)
    {
        IReadOnlyList<IrOp> Of(int repeats)
        {
            using var one = new ChartRendererTests();
            string label = string.Concat(Enumerable.Repeat("Payments received from customers ", repeats));
            ChartSeries series = Named([label, "B", "C", "D", "E", "F", "G", "H"], [1, 2, 3, 4, 5, 6, 7, 8]);
            return one.Paint(Chart(ColumnPlot() with { BarDir = direction, Series = [series] }, Axes()));
        }

        IReadOnlyList<IrOp> begun = Of(40);
        IReadOnlyList<IrOp> whole = Of(990);

        whole.Count.ShouldBe(begun.Count);
        whole.OfType<IrTextOp>().Select(static op => op.Unicode).ShouldBe(begun.OfType<IrTextOp>().Select(static op => op.Unicode));
        PlotRect(whole).ShouldBe(PlotRect(begun));
    }

    /// <summary>
    /// A small negative value puts the names of horizontal bars inside the plot, and the plot gives way for what the
    /// longest of them needs beyond the axis: it begins where Excel's does, 4 to 6 pt from the chart's edge, and nothing
    /// is cut. Beside an axis title they stand as far from it as names outside the plot do, less the plot's part of what
    /// is beside it at both sides.
    /// </summary>
    [Fact]
    public void Names_beside_an_axis_inside_the_plot_have_their_room()
    {
        const string Longest = "Northern region of the country";
        ChartPlot Bars(double second) => ColumnPlot() with { BarDir = BarDirection.Bar, Series = [Named([Longest, "South"], [60, second])] };

        // Where the name begins, how far up the plot zero stands, and what is left of the chart right of the plot.
        (double Name, double Share, double Beside) Drawn(double second, bool titled)
        {
            using var one = new ChartRendererTests();
            IReadOnlyList<IrOp> ops = one.PaintIn(480.0, 240.0, Chart(Bars(second), [Axes()[0] with { Title = titled ? StyledTitle("Region") : null }, Axes()[1]]));
            IrRect plot = PlotOf(ops);
            IrTextOp name = Text(ops, Longest);
            return (name.XPt - FrameLeft, (name.XPt + Advance(name) + SideGap - plot.X) / plot.W, FrameLeft + 480.0 - plot.X - plot.W);
        }

        (double name, double share, double beside) = Drawn(-10, titled: false);
        share.ShouldBe(20.0 / 90.0, 0.001, "zero on an axis from -20 to 70");
        name.ShouldBe(6.5 - (share * (beside - 5.2)), 0.001);
        name.ShouldBeInRange(4.0, 6.0);

        // A title takes this much beside labels that stand outside the plot, and as much beside these: 6.05 pt more than
        // beside a plot without labels.
        double title = Drawn(10, titled: true).Name - Drawn(10, titled: false).Name;
        (name, share, beside) = Drawn(-10, titled: true);
        share.ShouldBe(20.0 / 90.0, 0.001);
        name.ShouldBe(title + 6.5 - (share * (beside + title - 6.05)), 0.001);
    }

    /// <summary>
    /// The same under columns: turned names that need more than there is between the axis and the chart's edge push the
    /// plot up by the rest, as much as they need outside it; short ones push nothing.
    /// </summary>
    [Fact]
    public void Names_under_an_axis_inside_the_plot_have_their_room()
    {
        // How much of the chart is left under the plot.
        double Under(string name, double second)
        {
            using var one = new ChartRendererTests();
            double[] values = [60, second, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30];
            IrRect plot = PlotOf(one.Paint(Chart(ColumnPlot() with { Series = [Named([.. values.Select((_, at) => $"{name}{at}")], values)] }, Axes())));
            return FrameBottom - plot.Y - plot.H;
        }

        const double Share = 20.0 / 90.0;
        double needed = Under("Northernmost region ", 10) - 11.0;
        needed.ShouldBeGreaterThan(60.0, "slanted under the plot");
        Under("Northernmost region ", -10).ShouldBe(11.0 + ((needed - (Share * (240.0 - 22.0 + 5.8))) / (1.0 - Share)), 0.001);
        Under("N", -10).ShouldBe(EndLabelInset, 0.001, "half of the lowest number");
    }

    /// <summary>
    /// A value axis that is deleted or shows no numbers has the same ends as one that shows them: Excel's bars of 7.7 to
    /// 11.4 in a chart of 200 by 170 pt are drawn on 0 to 15.
    /// </summary>
    [Theory]
    [InlineData(false, TickLabelPosition.NextTo)]
    [InlineData(false, TickLabelPosition.None)]
    [InlineData(true, TickLabelPosition.NextTo)]
    public void An_axis_without_numbers_has_the_ends_of_one_with_them(bool deleted, TickLabelPosition labels)
    {
        ChartPlot bars = ColumnPlot() with { BarDir = BarDirection.Bar, Series = [Named(["A", "B", "C"], [7.7, 11.4, 9.9])] };

        IReadOnlyList<IrOp> ops = PaintIn(200.0, 170.0, Chart(bars, [Axes()[0], Axes()[1] with { Deleted = deleted, TickLabelPosition = labels }]));

        IrRect plot = PlotOf(ops);
        Rects(ops, Accent1).Max(static bar => bar.W).ShouldBe(plot.W * 11.4 / 15.0, 0.001);
    }

    /// <summary>The plot area, whose background is the second thing painted.</summary>
    private static IrRect PlotOf(IReadOnlyList<IrOp> ops) => ops.OfType<IrFillRectOp>().Skip(1).First().Rect;

    private IReadOnlyList<IrOp> PaintIn(double width, double height, ChartSpace chart) => ChartRenderer.Plan(
            chart,
            new IrRect(10.0, 20.0, width, height),
            Context(),
            ReportLocation.ForObject("Sheet1", "Chart 1"))
        .ShouldNotBeNull()
        .Paint(new ChartFrameTransform(0.0, 0.0, 1.0), new IrRect(0, 0, 1000, 1000));
}
