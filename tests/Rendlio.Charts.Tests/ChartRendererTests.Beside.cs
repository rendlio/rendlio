using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §5: how many names have room beside each other under a plot, level, aslant and on end, and how far the outermost
/// of them may reach. Each asks for the narrowest chart in which that many are drawn, and holds the axis it has there.
/// </summary>
public sealed partial class ChartRendererTests
{
    private const double Slanted = 1.4142135623730951 * Line10;

    /// <summary>A chart of columns over that many names, whose axis may have a turn and name every n-th.</summary>
    private static ChartSpace Columns(string[] names, double? turn = null, int? skip = null)
    {
        ChartSpace chart = OfKind("columns", Over(names, [.. names.Select(static _ => 10.0)]));
        chart = chart with { PlotArea = chart.PlotArea with { Axes = [chart.PlotArea.Axes[0] with { TickLabelSkip = skip }, chart.PlotArea.Axes[1]] } };
        return turn is { } degrees ? Turned(chart, degrees) : chart;
    }

    private static string[] Times(int count, string name) => [.. Enumerable.Repeat(name, count)];

    /// <summary>The names that stand under a plot: each level one is its first line, and a turned one an outline.</summary>
    private static int NamesUnder(IReadOnlyList<IrOp> ops)
    {
        double floor = PlotOf(ops).Y + PlotOf(ops).H;
        IrTextOp[] level = [.. ops.OfType<IrTextOp>().Where(op => op.YBaselinePt > floor + 5.0)];
        return level.Length == 0
            ? ops.OfType<IrFillPathOp>().Count(op => op.Path.All(seg => seg.Cmd == 'Z' || seg.Args[^1] > floor))
            : level.Count(op => op.YBaselinePt < level.Min(static one => one.YBaselinePt) + 1.0);
    }

    /// <summary>How long the axis is, in a chart of that width, before the outermost names take anything of it.</summary>
    private double AxisIn(double width) => PlotOf(PaintIn(width, 240.0, Columns(["N", "N", "N"]))).W;

    /// <summary>The narrowest chart of which something is so, between two widths.</summary>
    private static double Narrowest(double from, double to, Func<double, bool> holds)
    {
        holds(from).ShouldBeFalse();
        holds(to).ShouldBeTrue();
        while (to - from > 0.01)
        {
            double middle = (from + to) / 2.0;
            (from, to) = holds(middle) ? (from, middle) : (middle, to);
        }

        return to;
    }

    /// <summary>
    /// Level names and those on end have the axis divided by how many are drawn. Every second of seven is four names, and four
    /// shares are more than three and a half slots.
    /// </summary>
    [Theory]
    [InlineData(7, 4, -90.0, 4.0)]
    [InlineData(7, 4, null, 4.0)]
    [InlineData(10, 4, -90.0, 4.0)]
    [InlineData(11, 6, -90.0, 6.0)]
    [InlineData(8, 4, -90.0, 4.0)]
    public void Names_on_end_share_the_axis(int count, int drawn, double? turn, double lines)
    {
        ChartSpace chart = Columns(Times(count, "Indivisible words"), turn);

        double width = Narrowest(40.0, 160.0, at => NamesUnder(PaintIn(at, 240.0, chart)) >= drawn);

        AxisIn(width).ShouldBe(lines * Line10, 0.05);
    }

    /// <summary>The same for level names, which are as wide as their longest word.</summary>
    [Theory]
    [InlineData(9, 5)]
    [InlineData(10, 4)]
    [InlineData(7, 7)]
    public void Level_names_share_the_axis(int count, int drawn)
    {
        ChartSpace chart = Columns(Times(count, "Words"), 0.0);
        double word = PaintIn(900.0, 240.0, chart).OfType<IrTextOp>().Where(static op => op.Unicode == "Words").Max(Advance);

        double width = Narrowest(70.0, 400.0, at => NamesUnder(PaintIn(at, 240.0, chart)) >= drawn);

        AxisIn(width).ShouldBe(drawn * (word - 0.05), 0.05, "a twentieth of a point is none");
    }

    /// <summary>
    /// Aslant all of them, and every second, have their slots, and every third or more its share of the axis.
    /// </summary>
    [Theory]
    [InlineData(4, 4, 4.0)]
    [InlineData(7, 4, 3.5)]
    [InlineData(11, 6, 5.5)]
    [InlineData(10, 4, 4.0)]
    [InlineData(13, 4, 4.0)]
    public void Names_aslant_have_their_slots_or_share_the_axis(int count, int drawn, double lines)
    {
        ChartSpace chart = Columns(Times(count, "Indivisible words"), -45.0);

        double width = Narrowest(70.0, 260.0, at => NamesUnder(PaintIn(at, 240.0, chart)) >= drawn);

        AxisIn(width).ShouldBe(lines * Slanted, 0.05);
    }

    /// <summary>The chart's own choice between the two, for as many of them as stand on end: aslant once they have the room for it.</summary>
    [Theory]
    [InlineData(4, 4.0, 92.0, 130.0)]
    [InlineData(7, 3.5, 85.0, 112.0)]
    [InlineData(11, 5.5, 115.0, 150.0)]
    public void Names_are_set_aslant_from_the_width_that_holds_their_lines(int count, double lines, double from, double to)
    {
        ChartSpace chart = Columns(Times(count, "Indivisible words"));

        // On end the plot has the whole axis, and aslant the first name takes some of it.
        double width = Narrowest(from, to, at => PlotOf(PaintIn(at, 240.0, chart)).W < AxisIn(at) - 1.0);

        AxisIn(width).ShouldBe(lines * Slanted, 0.05);
    }

    /// <summary>
    /// Where the file names every n-th, only those that are drawn are asked for their length: a long one between them stands
    /// on no page, and makes the others neither turn nor wrap.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData(0.0)]
    public void A_name_that_is_not_drawn_takes_no_part(double? turn)
    {
        string[] brief = ["Ann", "Bob", "Cid", "Dot", "Eve", "Fay"];
        string[] broad = ["Ann", "An unusually long name of a category", "Cid", "Incomprehensibilities\nof all kinds", "Eve", "The longest name of all there are in this chart"];

        IReadOnlyList<IrOp> expected = PaintIn(200.0, 240.0, Columns(brief, turn, 2));

        PaintIn(200.0, 240.0, Columns(broad, turn, 2)).OfType<IrTextOp>().Select(static op => (op.Unicode, op.XPt, op.YBaselinePt))
            .ShouldBe(expected.OfType<IrTextOp>().Select(static op => (op.Unicode, op.XPt, op.YBaselinePt)));
        Words(expected).ShouldContain("Eve");
    }

    /// <summary>
    /// The same of categories that are only counted: of a hundred every twenty-fifth is 1, 26, 51 and 76, of two digits, and
    /// the hundredth is not asked for its third.
    /// </summary>
    [Fact]
    public void A_count_that_is_not_drawn_takes_no_part()
    {
        ChartSpace chart = Columns(Times(100, "N"), null, 25);
        chart = chart with { PlotArea = chart.PlotArea with { Plots = [ColumnPlot() with { Series = [chart.PlotArea.Plots[0].Series[0] with { Categories = null }] }] } };
        double digits = PaintIn(900.0, 240.0, chart).OfType<IrTextOp>().Where(static op => op.Unicode == "76").Max(Advance);

        double width = Narrowest(70.0, 200.0, at => Words(PaintIn(at, 240.0, chart)).Contains("76"));

        AxisIn(width).ShouldBe(4.0 * (digits - 0.05), 0.05);
    }

    /// <summary>
    /// Names of which the file draws every third stay whole and level past their share of the axis, as long as the slots that
    /// the last one has too few make up for it: of ten names four are drawn, and each may be a third of the axis long. Of
    /// eleven the last lacks one alone, and is a quarter.
    /// </summary>
    [Theory]
    [InlineData(10, 3.0)]
    [InlineData(11, 4.0)]
    public void Every_third_name_stays_level_while_the_slots_behind_the_last_make_up_for_it(int count, double shares)
    {
        ChartSpace chart = Columns(Times(count, "Indivisible"), null, 3);
        double word = PaintIn(900.0, 240.0, chart).OfType<IrTextOp>().Where(static op => op.Unicode == "Indivisible").Max(Advance);

        double width = Narrowest(100.0, 400.0, at => Words(PaintIn(at, 240.0, chart)).Contains("Indivisible"));

        AxisIn(width).ShouldBe(shares * (word - 0.05), 0.05);
        NamesUnder(PaintIn(width, 240.0, chart)).ShouldBe(4);
    }

    /// <summary>
    /// The first name that reaches past half of its slot pushes the plot to the right, whether it has one line or more, and the
    /// last that is drawn pushes it to the left. Half a slot is that of the chart without its frame's two pads, which are 5.98 pt.
    /// </summary>
    [Theory]
    [InlineData("Incomprehensibilities", false)]
    [InlineData("Incomprehensibilities and more", false)]
    [InlineData("Incomprehensibilities", true)]
    public void The_outermost_names_reach_half_a_slot_past_the_plot(string name, bool last)
    {
        string[] names = [.. Times(7, "N")];
        names[last ? 6 : 0] = name;

        IReadOnlyList<IrOp> ops = PaintIn(360.0, 240.0, Columns(names, 0.0));

        IrRect plot = PlotOf(ops);
        double reach = (ops.OfType<IrTextOp>().Where(static op => op.Unicode.StartsWith("Incomp", StringComparison.Ordinal)).Max(Advance) / 2.0) - ((360.0 - 22.0 + 11.96) / 14.0);
        reach.ShouldBeGreaterThan(18.0);
        if (last)
        {
            (370.0 - plot.X - plot.W).ShouldBe(11.0 + reach, 0.05);
        }
        else
        {
            (plot.X - 10.0).ShouldBe(11.0 + reach, 0.05);
        }
    }

    /// <summary>The same for the first name aslant, whose length counts as far as it reaches to the left.</summary>
    [Fact]
    public void The_first_name_aslant_reaches_half_a_slot_past_the_plot()
    {
        double Left(string name) => PlotOf(PaintIn(360.0, 240.0, Columns(Times(7, name), -45.0))).X;
        double word = PaintIn(900.0, 240.0, Columns(["Indivisible words", "N"])).OfType<IrTextOp>().Where(static op => op.Unicode == "Indivisible words").Max(Advance);

        (Left("Indivisible words") - 10.0).ShouldBe(11.0 + (word / Math.Sqrt(2.0)) - ((360.0 - 22.0 + 11.96) / 14.0), 0.05);
    }

    /// <summary>A name aslant has a box no wider than the axis is long: in a narrower chart it is cut at a word, with three dots.</summary>
    [Fact]
    public void A_name_aslant_is_no_wider_than_its_axis()
    {
        ChartSpace chart = Columns(Times(3, "Indivisible words"), -45.0);
        double word = PaintIn(900.0, 240.0, Columns(["Indivisible words", "N"])).OfType<IrTextOp>().Where(static op => op.Unicode == "Indivisible words").Max(Advance);
        double Floor(double at) => PlotOf(PaintIn(at, 240.0, chart)) is var plot ? plot.Y + plot.H : 0.0;
        double whole = Floor(300.0);

        double width = Narrowest(70.0, 300.0, at => Math.Abs(Floor(at) - whole) < 0.001);

        AxisIn(width).ShouldBe((word + Line10) / Math.Sqrt(2.0), 0.05);
        Floor(width - 1.0).ShouldBeGreaterThan(whole + 10.0, "the shorter name leaves the plot more");
    }

    /// <summary>
    /// Names of more lines than half of the chart holds are turned, but not where the file keeps them level: every n-th stays
    /// then, over the lines it has room for, and under a stated skip all of them over every line they have.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData(1)]
    public void Names_of_many_lines_stay_level_where_the_file_says_so(int? skip)
    {
        string[] names = Times(9, "alpha beta gamma delta epsilon zeta theta iota kappa lambda omicron sigma");

        string[] words = Words(Paint(Columns(names, 0.0, skip)));

        words.Count(static word => word.StartsWith("alpha", StringComparison.Ordinal)).ShouldBe(skip is null ? 5 : 9);
        words.Count(static word => word.EndsWith("sigma", StringComparison.Ordinal)).ShouldBe(skip is null ? 5 : 9);
        words.ShouldNotContain(names[0]);
        Status(Report(), Features.F_CHT_AxisCategory).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>A turn of less than half a degree, as of a file that means degrees and writes their sixty-thousandths, is none.</summary>
    [Theory]
    [InlineData(-90.0 / 60_000.0)]
    [InlineData(45.0 / 60_000.0)]
    public void A_turn_too_small_to_see_is_level(double turn)
    {
        string[] names = Times(6, "Indivisible words");

        Words(Paint(Columns(names, turn))).ShouldBe(Words(Paint(Columns(names, 0.0))));
    }
}
