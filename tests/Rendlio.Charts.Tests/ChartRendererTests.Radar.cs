using System.Globalization;

using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §3.8 on hand-built charts: how large a radar's circle is, what stands round it, its rings and spokes, its lines
/// and its fills, and what becomes of blanks and of a second pair of axes.
/// </summary>
/// <remarks>
/// The chart is 360 × 240 pt at (10, 20), which leaves a room of 338 × 218 about (190, 140). The scale is stated as 0 to 40
/// by 10 wherever a test does not ask about it.
/// </remarks>
public sealed partial class ChartRendererTests
{
    /// <summary>The circle of a radar without names: half of the room's height less a tenth of a point.</summary>
    private const double BareRadius = 108.9;

    /// <summary>The circle of a radar whose names have one line: that line and a third of its ascent, less 5.25 pt.</summary>
    private const double NamedRadius = 109.0 - Line10 - (Ascent10 / 3.0) + 5.25;

    /// <summary>What a name of 10 pt reaches over its baseline, and under it.</summary>
    private const double Ascent10 = 0.9521484375 * 10.0;
    private const double Descent10 = 0.2685546875 * 10.0;

    // ------------------------------------------------------------- the circle ---

    /// <summary>A point stands on its category's spoke, clockwise from the top, as far out as its value says.</summary>
    [Theory]
    [InlineData(false, NamedRadius)]
    [InlineData(true, BareRadius)]
    public void A_radars_points_stand_on_spokes_round_the_middle(bool deleted, double radius)
    {
        ChartAxis[] axes = RadarAxes();
        axes[0] = axes[0] with { Deleted = deleted };

        IReadOnlyList<IrOp> ops = Paint(Chart(Radar(Line(0, "only", [10.0, 20.0, 30.0, 40.0])), axes));

        IReadOnlyList<IrPathSeg> line = Polylines(ops, Accent1).ShouldHaveSingleItem().Path;
        Corners(line).ShouldBe(
        [
            RoundX, RoundY - (radius / 4.0),
            RoundX + (radius / 2.0), RoundY,
            RoundX, RoundY + (radius * 0.75),
            RoundX - radius, RoundY,
            RoundX, RoundY - (radius / 4.0),
        ], 0.001);
        ops.OfType<IrTextOp>().Count(static op => op.Unicode.StartsWith("cat", StringComparison.Ordinal)).ShouldBe(deleted ? 0 : 4);
        Status(Report(), Features.F_CHT_Radar).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>The plot area is the square round the circle.</summary>
    [Fact]
    public void A_radars_plot_area_is_the_square_round_it()
    {
        ChartSpace chart = Chart(Radar(Line(0, "only", [10.0, 20.0, 30.0])), RadarAxes());

        IReadOnlyList<IrOp> ops = Paint(chart with { PlotArea = chart.PlotArea with { Fill = Solid(Red) } });

        IrRect back = Rects(ops, Red.Value).ShouldHaveSingleItem();
        new[] { back.X, back.Y, back.W, back.H }.ShouldBe([RoundX - NamedRadius, RoundY - NamedRadius, 2.0 * NamedRadius, 2.0 * NamedRadius], 0.001);
    }

    /// <summary>A wide name beside the plot takes its width from the circle, where that leaves less than the height does.</summary>
    [Fact]
    public void A_wide_name_beside_a_radar_makes_it_smaller()
    {
        ChartSeries series = Named(["A", "Unbreakableword", "C", "D"], [10.0, 20.0, 30.0, 40.0]);

        IReadOnlyList<IrOp> ops = Paint(Chart(Radar(series), RadarAxes()));

        IrTextOp name = Text(ops, "Unbreakableword");
        double radius = 169.0 - Advance(name) - 0.1;
        radius.ShouldBeLessThan(NamedRadius);
        Spokes(ops).ShouldAllBe(spoke => Math.Abs(Length(spoke) - radius) < 0.001);
        name.XPt.ShouldBe(RoundX + (1.04 * radius), 0.001);
    }

    /// <summary>
    /// Over and under the plot room is kept for as many lines as a name takes where it may be as wide as two neighbours are
    /// apart; the drawing of it is broken at a quarter of the room's width.
    /// </summary>
    [Fact]
    public void A_radar_keeps_room_for_the_lines_of_its_names()
    {
        const string name = "Payments received from customers in the north";
        ChartSeries series = Named([name, "B", "C", "D", "E", "F"], [10.0, 20.0, 30.0, 40.0, 30.0, 20.0]);

        IReadOnlyList<IrOp> ops = Paint(Chart(Radar(series), RadarAxes()));

        // 2 · 0.296 · 338 · sin 30° is 100 pt, in which the name has two lines; 84.5 pt is the quarter, in which it has three.
        double radius = NamedRadius - Line10;
        Spokes(ops).ShouldAllBe(spoke => Math.Abs(Length(spoke) - radius) < 0.001);
        IrTextOp[] lines = [.. ops.OfType<IrTextOp>().Where(static op => op.YBaselinePt < 60.0 && op.Unicode.Length > 2)];
        string.Join(' ', lines.Select(static line => line.Unicode.Trim())).ShouldBe(name);
        lines.Length.ShouldBe(3);
        lines.ShouldAllBe(static line => Advance(line) <= 84.5);
        lines.ShouldAllBe(static line => Math.Abs(line.XPt + (Advance(line) / 2.0) - RoundX) < 1.5);
    }

    /// <summary>
    /// Where a word is wider than two neighbours are apart, room is kept for the lines that the names have on a wider one;
    /// and never for more than a quarter of the height holds.
    /// </summary>
    [Theory]
    [InlineData("Donaudampfschifffahrt ltd", 0)]
    [InlineData(null, 3)]
    public void A_radar_keeps_no_room_for_lines_a_wider_name_has_not_got(string? stated, int more)
    {
        string name = stated ?? string.Join(' ', Enumerable.Repeat("Donaudampfschifffahrt and", 30));
        ChartSeries series = Named(["A", "B", "C", "D", "E", name], [10.0, 20.0, 30.0, 40.0, 30.0, 20.0]);
        ChartAxis[] axes = RadarAxes();

        IReadOnlyList<IrOp> ops = Paint(Chart(Radar(series), axes));

        double widest = ops.OfType<IrTextOp>().Where(static op => op.XPt < RoundX - 50.0).Max(Advance);
        double radius = Math.Min(NamedRadius - (more * Line10), 169.0 - widest - 0.1);
        Spokes(ops).ShouldAllBe(spoke => Math.Abs(Length(spoke) - radius) < 0.001);
    }

    /// <summary>A name is drawn in as many lines as its neighbours on the circle leave it, and cut there.</summary>
    [Fact]
    public void A_radars_name_is_cut_where_its_neighbour_begins()
    {
        string[] names = [.. Enumerable.Range(0, 12).Select(static at => at == 2 ? "Payments received from customers in the north" : "N")];

        IReadOnlyList<IrOp> ops = Paint(Chart(Radar(Named(names, [.. Enumerable.Repeat(20.0, 12)])), RadarAxes()));

        // 2 · 0.68 · 98.9 · sin 15° is 34.8 pt, and a line takes 12.2; a quarter of the width breaks the name into three.
        string[] lines = [.. ops.OfType<IrTextOp>().Where(static op => op.Unicode.Length > 2).Select(static op => op.Unicode)];
        lines.Length.ShouldBe(2);
        lines[^1].ShouldEndWith("\u2026");
    }

    /// <summary>Names that are numbers are written as the axis states it, and as their cells are where it states nothing.</summary>
    [Theory]
    [InlineData(null, "7.5")]
    [InlineData("0.000", "7.500")]
    public void A_radars_numbers_for_names_follow_the_format_of_its_axis(string? code, string name)
    {
        ChartSeries series = Line(0, "only", [10.0, 20.0, 30.0]);
        ChartAxis[] axes = RadarAxes();
        axes[0] = axes[0] with { NumberFormat = code is null ? null : new NumberFormat(code, SourceLinked: false) };

        IReadOnlyList<IrOp> ops = Paint(Chart(
            Radar(series with { Categories = series.Categories! with { IsNumeric = true, Points = [new CachePoint(0, 7.5, null, null)] } }),
            axes));

        Text(ops, name).YBaselinePt.ShouldBeLessThan(RoundY - NamedRadius);
    }

    /// <summary>Names stand over the first spoke, under the one opposite, and beside the others from there outwards.</summary>
    [Fact]
    public void A_radars_names_stand_round_its_spokes()
    {
        IReadOnlyList<IrOp> ops = Paint(Chart(Radar(Line(0, "only", [10.0, 20.0, 30.0, 40.0])), RadarAxes()));

        const double reach = 1.04 * NamedRadius;
        IrTextOp[] names = [.. Enumerable.Range(0, 4).Select(at => Text(ops, $"cat{at}"))];
        (names[0].XPt + (Advance(names[0]) / 2.0)).ShouldBe(RoundX, 0.001);
        names[0].YBaselinePt.ShouldBe(RoundY - reach - Descent10 - ((Line10 - 10.0) / 2.0), 0.001);
        names[1].XPt.ShouldBe(RoundX + reach, 0.001);
        (names[2].XPt + (Advance(names[2]) / 2.0)).ShouldBe(RoundX, 0.001);
        names[2].YBaselinePt.ShouldBe(RoundY + reach + Ascent10, 0.001);
        (names[3].XPt + Advance(names[3])).ShouldBe(RoundX - reach, 0.001);
        names[1].YBaselinePt.ShouldBe(names[3].YBaselinePt, 0.001);
        names[1].YBaselinePt.ShouldBeInRange(RoundY + 2.0, RoundY + 5.0);
    }

    /// <summary>A stated inner rectangle is the plot; a stated outer one holds the names too, with 6 pt round them.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_radar_fills_the_rectangle_the_file_states(bool inner)
    {
        ManualLayout layout = new(
            inner ? LayoutTarget.Inner : LayoutTarget.Outer, 0.25, 0.25, 0.5, 0.5, LayoutMode.Edge, LayoutMode.Edge, null, null);

        IReadOnlyList<IrOp> ops = Paint(WithPlotLayout(Chart(Radar(Line(0, "only", [10.0, 20.0, 30.0, 40.0])), RadarAxes()), layout));

        double radius = inner ? 60.0 : 60.0 - (109.0 - NamedRadius) - 6.0;
        IrLineOp[] spokes = Spokes(ops);
        spokes.Length.ShouldBe(4);
        spokes.ShouldAllBe(spoke => Math.Abs(Length(spoke) - radius) < 0.001 && spoke.X1 == RoundX && spoke.Y1 == RoundY);
    }

    // ------------------------------------------------------------- the scale ---

    /// <summary>The greatest value may stand on the rim: a radar's scale leaves no room over it, where a chart of lines does.</summary>
    [Fact]
    public void A_radars_scale_ends_at_its_greatest_value()
    {
        ChartAxis[] axes = RadarAxes();
        axes[1] = Axes()[1];
        ChartSeries series = Line(0, "only", [10.0, 20.0, 30.0, 40.0]);

        ValueLabelsOf(Paint(Chart(Radar(series), axes)))[^1].ShouldBe("40");

        // A curve would swing over its points, and a radar's line is none, whatever its series says.
        using var bent = new ChartRendererTests();
        ValueLabelsOf(bent.Paint(Chart(Radar(Line(0, "only", [10.0, 40.0, 40.0, 10.0]) with { Smooth = true }), axes)))[^1].ShouldBe("40");

        using var lines = new ChartRendererTests();
        ValueLabelsOf(lines.Paint(Chart(LinePlot(series), Axes())))[^1].ShouldBe("45");
    }

    /// <summary>The numbers end two zeros left of the first spoke, each in the middle of its ring.</summary>
    [Fact]
    public void A_radars_numbers_stand_left_of_the_first_spoke()
    {
        IReadOnlyList<IrOp> ops = Paint(Chart(Radar(Line(0, "only", [10.0, 20.0, 30.0, 40.0])), RadarAxes()));

        IrTextOp[] numbers = [.. ops.OfType<IrTextOp>().Where(static op => Number(op.Unicode) is not null)];
        numbers.Select(static op => op.Unicode).ShouldBe(["0", "10", "20", "30", "40"]);
        double zero = Advance(numbers[0]);
        for (int at = 0; at < numbers.Length; at++)
        {
            (numbers[at].XPt + Advance(numbers[at])).ShouldBe(RoundX - (2.0 * zero), 0.001);
            numbers[at].YBaselinePt.ShouldBe(RoundY - (at * NamedRadius / 4.0) + ((Ascent10 - Descent10) / 2.0), 0.001);
        }
    }

    /// <summary>
    /// A radar has no more parts than nine tenths of half the room, with 6 pt more, have lines of its numbers, and the
    /// names round it have no part in that.
    /// </summary>
    [Theory]
    [InlineData(281.0, "cat", "20")]
    [InlineData(282.5, "cat", "10")]
    [InlineData(281.0, "An unusually long name", "20")]
    [InlineData(282.5, "An unusually long name", "10")]
    public void A_radar_has_as_many_rings_as_its_room_has_lines_of_numbers(double side, string name, string second)
    {
        ChartAxis[] axes = RadarAxes();
        axes[1] = Axes()[1];

        IReadOnlyList<IrOp> ops = PaintIn(side, side, Chart(Radar(Named([name, name, name, name], [10.0, 35.0, 60.0, 100.0])), axes));

        ValueLabelsOf(ops)[1].ShouldBe(second);
        ValueLabelsOf(ops)[^1].ShouldBe("100");
    }

    /// <summary>
    /// The label of the value axis's display units stands level at the upper left of the plot, left of where the numbers
    /// would be, and the plot is centred in what it leaves. A deleted axis has none, and a stated turn is not taken.
    /// </summary>
    [Theory]
    [InlineData(false, null, true)]
    [InlineData(false, 45.0, true)]
    [InlineData(false, null, false)]
    [InlineData(true, null, true)]
    public void A_radars_display_units_stand_at_its_upper_left(bool deleted, double? turn, bool numbers)
    {
        var words = new ChartTitle(null, false, null, null) { TurnDeg = turn };
        ChartAxis[] axes = RadarAxes();
        axes[1] = axes[1] with
        {
            Deleted = deleted,
            TickLabelPosition = numbers ? TickLabelPosition.NextTo : TickLabelPosition.None,
            DisplayUnits = new DisplayUnits(10.0, "Tens", words),
        };
        ChartSpace chart = Chart(Radar(Line(0, "only", [10.0, 20.0, 30.0, 40.0])), axes);

        IReadOnlyList<IrOp> ops = Paint(chart with { PlotArea = chart.PlotArea with { Fill = Solid(Red) } });

        IrRect square = Rects(ops, Red.Value).ShouldHaveSingleItem();
        if (deleted)
        {
            Words(ops).ShouldNotContain("Tens");
            (square.X + (square.W / 2.0)).ShouldBe(RoundX, 0.001);
            return;
        }

        IrTextOp label = Text(ops, "Tens");
        (square.X + (square.W / 2.0)).ShouldBe(RoundX + ((Advance(label) + 12.2) / 2.0), 0.001);
        square.W.ShouldBe(2.0 * NamedRadius, 0.001, "its height is the chart's");
        double digit = numbers ? Advance(Text(ops, "4")) : 0.0;
        (label.XPt + Advance(label)).ShouldBe(square.X - 3.05 - (numbers ? (3.0 * digit) + 0.6 : 0.0), 0.001);
        label.YBaselinePt.ShouldBeInRange(square.Y + 8.0, square.Y + 14.0);
        ValueLabelsOf(ops).ShouldBe(numbers ? ["0", "1", "2", "3", "4"] : []);
        Report().Warnings.ShouldNotContain(static warning => warning.Code == ChartWarnings.RotatedTextApproximated);
    }

    /// <summary>Two value axes with units have a label each, the second left of the first.</summary>
    [Fact]
    public void Each_value_axis_of_a_radar_has_its_display_units()
    {
        var words = new ChartTitle(null, false, null, null);
        ChartPlot first = Radar(Line(0, "first", [10.0, 20.0, 30.0, 40.0]));
        ChartPlot second = Radar(Line(1, "second", [400.0, 100.0, 200.0, 300.0])) with { AxisIds = [3, 4] };
        ChartAxis[] own = [.. SecondAxes()];
        ChartAxis[] axes = RadarAxes();
        axes[1] = axes[1] with { DisplayUnits = new DisplayUnits(10.0, "Tens", words) };
        own[1] = own[1] with { DisplayUnits = new DisplayUnits(100.0, "Hundreds", words) };

        IReadOnlyList<IrOp> ops = Paint(Chart(first, axes) with
        {
            PlotArea = new PlotArea(Layout: null, [first, second], [.. axes, .. own], Fill: null, Line: null),
        });

        (IrTextOp near, IrTextOp far) = (Text(ops, "Tens"), Text(ops, "Hundreds"));
        (far.XPt + Advance(far)).ShouldBeLessThan(near.XPt);
        far.YBaselinePt.ShouldBe(near.YBaselinePt, 0.001);

        // Each takes 12.2 pt and its width of what is beside the radar, which has them on its left alone.
        using var bare = new ChartRendererTests();
        double middle = SpokesIn(ops);
        double plain = SpokesIn(bare.Paint(Chart(first, RadarAxes()) with
        {
            PlotArea = new PlotArea(Layout: null, [first, second], [.. RadarAxes(), .. SecondAxes()], Fill: null, Line: null),
        }));
        (middle - plain).ShouldBe((Advance(near) + Advance(far) + 24.4) / 2.0, 0.001);

        static double SpokesIn(IReadOnlyList<IrOp> ops) => ops.OfType<IrLineOp>()
            .GroupBy(static line => Math.Round(line.X1, 4))
            .Single(static group => group.Count() >= 4)
            .Key;
    }

    // ------------------------------------------------- every n-th of its names ---

    /// <summary>
    /// <c>c:tickLblSkip</c> names every n-th category and <c>c:tickMarkSkip</c> draws every n-th spoke. The rings keep a
    /// corner for each category, and the line a point.
    /// </summary>
    [Theory]
    [InlineData(null, null, 12, 12)]
    [InlineData(3, null, 4, 12)]
    [InlineData(null, 4, 12, 3)]
    [InlineData(3, 4, 4, 3)]
    [InlineData(5, 40, 3, 1)]
    public void A_radar_names_and_draws_every_nth_spoke_the_file_asks_for(int? names, int? marks, int named, int drawn)
    {
        ChartAxis[] axes = RadarAxes();
        axes[0] = axes[0] with { TickLabelSkip = names, TickMarkSkip = marks };
        ChartSeries series = Line(0, "only", [.. Enumerable.Range(0, 12).Select(static at => (double?)(10.0 + at))], NoMarker());

        IReadOnlyList<IrOp> ops = Paint(Chart(Radar(series), axes));

        Words(ops).Count(static text => text.StartsWith("cat", StringComparison.Ordinal)).ShouldBe(named);
        Spokes(ops).Length.ShouldBe(drawn);
        ops.OfType<IrStrokePathOp>().Count(static op => op.Path.Count == 13 && op.Path[^1].Cmd == 'Z').ShouldBe(4, "the rings");
        Polylines(ops, Accent1).ShouldHaveSingleItem().Path.Count.ShouldBe(13);

        // Without rings there are marks, on the spokes that are drawn.
        axes[1] = axes[1] with { MajorGridlines = false };
        using var bare = new ChartRendererTests();
        ops = bare.Paint(Chart(Radar(series), axes));
        ops.OfType<IrLineOp>().Except(Spokes(ops)).Count().ShouldBe(4 * drawn);
    }

    /// <summary>
    /// An axis that says nothing of it names as many as leave a hundred names or fewer, whatever room there is; what has no
    /// name is not counted.
    /// </summary>
    [Theory]
    [InlineData(100, 1, 100)]
    [InlineData(101, 1, 51)]
    [InlineData(250, 1, 84)]
    [InlineData(300, 3, 100)]
    [InlineData(150, 3, 50)]
    public void A_radar_has_a_hundred_names_at_the_most(int categories, int apart, int named)
    {
        string?[] names = [.. Enumerable.Range(0, categories).Select(at => at % apart == 0 ? "N" : null)];

        IReadOnlyList<IrOp> ops = Paint(Chart(Radar(Over(names, [.. Enumerable.Repeat(10.0, categories)]) with { Marker = NoMarker() }), RadarAxes()));

        Words(ops).Count(static text => text == "N").ShouldBe(named);
    }

    /// <summary>
    /// The room for the lines of a name goes by how far the named neighbours are apart. A longer word may be 5.34 such
    /// distances wide before it is broken.
    /// </summary>
    [Theory]
    [InlineData("Payments received", 9, 0)]
    [InlineData("Payments received", null, 1)]
    [InlineData("Payments", null, 0)]
    public void A_radars_named_neighbours_decide_how_many_lines_have_room(string name, int? skip, int more)
    {
        // Thirty-six spokes are 2 · 0.296 · 338 · sin 5° = 17.4 pt apart on that circle, 93 pt are 5.34 of these, and every
        // ninth of them are 141 pt apart. The long name has 122 pt at 15 pt of type.
        ChartAxis[] axes = RadarAxes();
        axes[0] = axes[0] with { TickLabelSkip = skip, TxPr = new TextProps(null, 15.0, null, null, null, null, false, false) };
        string[] names = [.. Enumerable.Range(0, 36).Select(at => at == 0 ? name : "N")];

        IReadOnlyList<IrOp> ops = Paint(Chart(Radar(Named(names, [.. Enumerable.Repeat(10.0, 36)])), axes));

        double radius = 109.0 - ((1 + more) * 1.5 * Line10) - (1.5 * Ascent10 / 3.0) + 5.25;
        Spokes(ops)[0].ShouldNotBeNull();
        Length(Spokes(ops)[0]).ShouldBe(radius, 0.01);
    }

    /// <summary>A name that is not drawn has no room kept for its lines, however long it is.</summary>
    [Fact]
    public void A_name_that_a_radar_leaves_out_takes_no_room()
    {
        ChartAxis[] axes = RadarAxes();
        axes[0] = axes[0] with { TickLabelSkip = 3 };
        string[] names = [.. Enumerable.Range(0, 12).Select(static at => at % 3 == 0 ? "N" : "An unusually long name of a category that nobody sees")];

        RadiusIn(360.0, 240.0, Chart(Radar(Named(names, [.. Enumerable.Repeat(10.0, 12)])), axes)).ShouldBe(109.0 - Line10 - (Ascent10 / 3.0) + 5.25, 0.01);
    }

    /// <summary>
    /// No two names are farther apart than two that are opposite each other: the third of four spokes has no less room than
    /// the second. The name has 300 pt on one line, and 0.592 of the width of 578 pt are 342.
    /// </summary>
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void A_radars_name_has_the_room_of_two_that_are_opposite(int skip)
    {
        ChartAxis[] axes = RadarAxes();
        axes[0] = axes[0] with { TickLabelSkip = skip };
        string[] names = Times(4, "A name of a category that has a line to itself round any radar");

        RadiusIn(600.0, 240.0, Chart(Radar(Named(names, [10.0, 20.0, 30.0, 40.0])), axes)).ShouldBe(109.0 - Line10 - (Ascent10 / 3.0) + 5.25, 0.01);
    }

    /// <summary>
    /// A word is broken that is wider than √2 widths of the room, 648 pt here, also where 5.34 distances of two neighbours are
    /// more, which is so round a radar of up to six.
    /// </summary>
    [Theory]
    [InlineData(70, 1)]
    [InlineData(100, 2)]
    public void A_radars_word_is_no_wider_than_the_diagonal_of_its_room(int letters, int lines)
    {
        string[] names = Times(4, new string('M', letters));

        RadiusIn(480.0, 200.0, Chart(Radar(Named(names, [10.0, 20.0, 30.0, 40.0])), RadarAxes()))
            .ShouldBe(89.0 - (lines * Line10) - (Ascent10 / 3.0) + 5.25, 0.01);
    }

    private double RadiusIn(double width, double height, ChartSpace chart) =>
        Rects(PaintIn(width, height, chart with { PlotArea = chart.PlotArea with { Fill = Solid(Red) } }), Red.Value).ShouldHaveSingleItem().W / 2.0;

    // --------------------------------------------------- rings, spokes, marks ---

    /// <summary>
    /// A ring is a polygon through the spokes, one for every unit but the lowest. Minor ones stand at the major units too
    /// where those have none of their own.
    /// </summary>
    [Theory]
    [InlineData(true, false, 4)]
    [InlineData(true, true, 8)]
    [InlineData(false, true, 8)]
    [InlineData(false, false, 0)]
    public void A_radars_gridlines_are_polygons(bool major, bool minor, int count)
    {
        ChartAxis[] axes = RadarAxes();
        axes[1] = axes[1] with { MajorGridlines = major, MinorGridlines = minor, MinorUnit = 5.0, Line = RedLine(1.0) };

        IReadOnlyList<IrOp> ops = Paint(Chart(Radar(Line(0, "only", [10.0, 20.0, 30.0])), axes));

        IrStrokePathOp[] rings = [.. ops.OfType<IrStrokePathOp>().Where(static op => op.Path.Count == 4 && op.Path[3].Cmd == 'Z')];
        double[] reached = [.. rings.Select(static ring => (RoundY - ring.Path[0].Args[1]) / NamedRadius * 40.0).Select(static value => Math.Round(value, 3)).Order()];
        reached.ShouldBe(count switch { 0 => [], 4 => [10.0, 20.0, 30.0, 40.0], _ => [5.0, 10.0, 15.0, 20.0, 25.0, 30.0, 35.0, 40.0] });
        foreach (IrStrokePathOp ring in rings)
        {
            ring.Path.Take(3).ShouldAllBe(corner => Math.Abs(Distance(corner.Args, new[] { RoundX, RoundY }) - (RoundY - ring.Path[0].Args[1])) < 0.001);
        }
    }

    /// <summary>
    /// The spokes are the value axis's line. They are there when it states one, or when the category axis has gridlines; a
    /// line that is switched off or an axis that is deleted has none.
    /// </summary>
    [Theory]
    [InlineData(true, null, false, 3)]
    [InlineData(false, null, false, 0)]
    [InlineData(false, false, false, 3)]
    [InlineData(true, true, false, 0)]
    [InlineData(true, false, true, 0)]
    public void A_radars_spokes_are_its_value_axiss_line(bool gridlines, bool? noLine, bool deleted, int count)
    {
        ChartAxis[] axes = RadarAxes();
        axes[0] = axes[0] with { MajorGridlines = gridlines, MajorGridlineLine = new LineStyle(Rgba.FromRgb(0, 255, 0), 3.0, false, false, false) };
        axes[1] = axes[1] with { Line = noLine is { } none ? RedLine(1.5) with { NoLine = none } : null, Deleted = deleted };

        IrLineOp[] spokes = Spokes(Paint(Chart(Radar(Line(0, "only", [10.0, 20.0, 30.0])), axes)));

        spokes.Length.ShouldBe(count);
        if (noLine is false && count > 0)
        {
            spokes.ShouldAllBe(static spoke => spoke.Rgba == Red.Value && spoke.WidthPt == 1.5);
        }
    }

    /// <summary>The value axis's marks stand across every spoke, out to the side of the numbers, where no ring shows the same.</summary>
    [Fact]
    public void A_radars_marks_are_there_where_it_has_no_rings()
    {
        ChartAxis[] axes = RadarAxes();
        ChartPlot plot = Radar(Line(0, "only", [10.0, 20.0, 30.0, 40.0]));
        Paint(Chart(plot, axes)).OfType<IrLineOp>().Count().ShouldBe(4, "the spokes");

        axes[1] = axes[1] with { MajorGridlines = false };
        using var one = new ChartRendererTests();
        IReadOnlyList<IrOp> ops = one.Paint(Chart(plot, axes));

        IrLineOp[] marks = [.. ops.OfType<IrLineOp>().Except(Spokes(ops))];
        marks.Length.ShouldBe(16, "four values on four spokes, and none in the middle");
        marks[0].X1.ShouldBe(RoundX - 3.15, 0.001, "left of the first spoke, where the numbers are");
        marks[0].X2.ShouldBe(RoundX, 0.001);
        marks[0].Y1.ShouldBe(marks[0].Y2, 0.001);
        marks[1].X1.ShouldBe(marks[1].X2, 0.001, "it goes round with the spoke");
        marks[1].Y1.ShouldBe(RoundY - 3.15, 0.001);
    }

    // ------------------------------------------------------------- the series ---

    /// <summary>
    /// Blanks that are gaps open the line, the way back included; blanks that are spanned are passed over between two points
    /// and after the last, and not before the first; blanks that are zero are points in the middle.
    /// </summary>
    [Theory]
    [InlineData(DisplayBlanks.Gap, new[] { 10, -1, 30, 40 }, new[] { 30, 40, 10 })]
    [InlineData(DisplayBlanks.Gap, new[] { 10, 20, 30, -1 }, new[] { 10, 20, 30 })]
    [InlineData(DisplayBlanks.Span, new[] { 10, -1, 30, 40 }, new[] { 10, 30, 40, 10 })]
    [InlineData(DisplayBlanks.Span, new[] { 10, 20, 30, -1 }, new[] { 10, 20, 30, 10 })]
    [InlineData(DisplayBlanks.Span, new[] { -1, 20, 30, 40 }, new[] { 20, 30, 40 })]
    [InlineData(DisplayBlanks.Zero, new[] { 10, -1, 30, 40 }, new[] { 10, 0, 30, 40, 10 })]
    public void A_blank_opens_a_radars_line_or_is_passed_over(DisplayBlanks blanks, int[] values, int[] drawn)
    {
        ChartSeries series = Line(0, "only", [.. values.Select(static value => value < 0 ? (double?)null : value)]);

        IReadOnlyList<IrOp> ops = Paint(Chart(Radar(series), RadarAxes()) with { DispBlanksAs = blanks });

        Polylines(ops, Accent1).ShouldHaveSingleItem().Path
            .Select(static segment => (int)Math.Round(Distance(segment.Args, new[] { RoundX, RoundY }) / NamedRadius * 40.0))
            .ShouldBe(drawn);
    }

    /// <summary>
    /// A filled radar paints each series' polygon over the rings and under the spokes, with no edge of its own, and a blank
    /// is a zero in it unless blanks are spanned.
    /// </summary>
    [Theory]
    [InlineData(DisplayBlanks.Gap, 4)]
    [InlineData(DisplayBlanks.Span, 3)]
    public void A_filled_radar_lies_between_its_rings_and_its_spokes(DisplayBlanks blanks, int corners)
    {
        ChartPlot plot = Radar(Line(0, "first", [40.0, null, 30.0, 20.0]), Line(1, "second", [10.0, 10.0, 10.0, 10.0])) with { RadarStyle = RadarStyle.Filled };

        IReadOnlyList<IrOp> ops = Paint(Chart(plot, RadarAxes()) with { DispBlanksAs = blanks });

        IrFillPathOp[] fills = [.. ops.OfType<IrFillPathOp>()];
        fills.Select(static fill => fill.Rgba).ShouldBe([Accent1, Accent2]);
        fills[0].Path.Count(static segment => segment.Cmd != 'Z').ShouldBe(corners);
        fills[0].Path[^1].Cmd.ShouldBe('Z');
        LastIndex(ops, static op => op is IrStrokePathOp).ShouldBeLessThan(FirstIndex(ops, static op => op is IrFillPathOp), "the rings, and no edge");
        LastIndex(ops, static op => op is IrFillPathOp).ShouldBeLessThan(FirstIndex(ops, static op => op is IrLineOp), "the spokes");
    }

    /// <summary>
    /// A filled radar goes through its centre at a blank, be the axis as far from zero as it may, and the blank is not on
    /// the axis. As a zero it is; and so it is where the first series has no number at all.
    /// </summary>
    [Theory]
    [InlineData(DisplayBlanks.Gap, false, "984")]
    [InlineData(DisplayBlanks.Gap, true, "0")]
    [InlineData(DisplayBlanks.Zero, false, "0")]
    public void A_blank_in_a_filled_radar_stands_in_the_middle(DisplayBlanks blanks, bool before, string least)
    {
        ChartSeries one = Line(1, "one", [990.0, null, 1000.0, 995.0]);
        ChartPlot plot = Radar(before ? [Line(0, "nothing", [null, null, null, null]), one] : [one, Line(0, "nothing", [null, null, null, null])]);

        ChartAxis[] axes = RadarAxes();
        axes[1] = axes[1] with { Scaling = new AxisScaling(null, null, null, false), MajorUnit = null };

        IReadOnlyList<IrOp> ops = Paint(Chart(plot with { RadarStyle = RadarStyle.Filled }, axes) with { DispBlanksAs = blanks });

        ops.OfType<IrTextOp>().Select(static op => op.Unicode).Where(static text => char.IsDigit(text[0])).MinBy(static text => double.Parse(text, CultureInfo.InvariantCulture))
            .ShouldBe(least);
        IrPathSeg blank = ops.OfType<IrFillPathOp>().Single(static op => op.Rgba == Accent2).Path[1];
        Distance(blank.Args, [RoundX, RoundY]).ShouldBe(0.0, 0.001);
    }

    /// <summary>On a reversed axis the centre is its end, and a blank stands at its beginning: on the rim, at twelve o'clock.</summary>
    [Fact]
    public void A_blank_in_a_filled_radar_with_a_reversed_axis_stands_at_the_top()
    {
        ChartAxis[] axes = RadarAxes();
        axes[1] = axes[1] with { Scaling = new AxisScaling(0.0, 40.0, null, MaxMin: true) };
        ChartPlot plot = Radar(Line(0, "only", [40.0, 10.0, null, 20.0])) with { RadarStyle = RadarStyle.Filled };

        IReadOnlyList<IrOp> ops = Paint(Chart(plot, axes) with { DispBlanksAs = DisplayBlanks.Gap });

        double[] blank = ops.OfType<IrFillPathOp>().ShouldHaveSingleItem().Path[2].Args.ToArray();
        blank[0].ShouldBe(RoundX, 0.001);
        blank[1].ShouldBe(RoundY - NamedRadius, 0.001);
    }

    /// <summary>A gradient fills a radar in its first colour, and the report says so once for each fill (§7.1).</summary>
    [Fact]
    public void A_gradient_in_a_filled_radar_is_one_colour_and_reported()
    {
        ChartSeries rich = Line(0, "first", [40.0, 10.0, 30.0]) with { Fill = Banded(Down, RedGoldBlue) };

        Paint(Chart(Radar(rich) with { RadarStyle = RadarStyle.Filled }, RadarAxes()))
            .OfType<IrFillPathOp>().ShouldHaveSingleItem().Rgba.ShouldBe(FillRed.Value);

        CompatibilityReport report = Report();
        report.Warnings.Where(static warning => warning.Code == ChartWarnings.FillApproximatedAsSolid).ShouldHaveSingleItem();
        Status(report, Features.F_CHT_SeriesColors).ShouldBe(FeatureStatus.Approximated);
    }

    /// <summary>
    /// A line has the markers its series states; <c>c:radarStyle</c> <c>standard</c> and <c>marker</c> are one thing, and a
    /// curve is drawn straight.
    /// </summary>
    [Theory]
    [InlineData(RadarStyle.Marker)]
    [InlineData(RadarStyle.Standard)]
    [InlineData(null)]
    public void A_radars_line_has_the_markers_its_series_states(RadarStyle? style)
    {
        ChartPlot plot = Radar(
            Line(0, "dots", [10.0, 20.0, 30.0], Circle()) with { Smooth = true },
            Line(1, "bare", [30.0, 20.0, 10.0], NoMarker())) with
        { RadarStyle = style };

        IReadOnlyList<IrOp> ops = Paint(Chart(plot, RadarAxes()));

        Circles(ops, Accent1).Count.ShouldBe(3);
        Markers(ops, Accent2).ShouldBeEmpty();
        Polylines(ops, Accent1).ShouldHaveSingleItem().Path.Count.ShouldBe(4);
        Polylines(ops, Accent2).ShouldHaveSingleItem().Path.Count.ShouldBe(4);
        Report().Features.ShouldNotContain(static entry => entry.Id == Features.F_CHT_Radar && entry.Status != FeatureStatus.Rendered);
    }

    /// <summary>A single line whose colours vary has one for each of its pieces; one that is filled has one colour.</summary>
    [Theory]
    [InlineData(RadarStyle.Marker, 3)]
    [InlineData(RadarStyle.Filled, 1)]
    public void A_radars_colours_vary_along_a_line_and_not_in_a_fill(RadarStyle style, int colours)
    {
        ChartPlot plot = Radar(Line(0, "only", [10.0, 20.0, 30.0], Circle())) with { RadarStyle = style, VaryColors = true };

        IReadOnlyList<IrOp> ops = Paint(Chart(plot, RadarAxes()));

        ops.OfType<IrFillPathOp>().Select(static op => op.Rgba).Distinct().Count().ShouldBe(colours);
    }

    /// <summary>
    /// An axis in reverse order sends the categories round against the clock, or puts the greatest value into the middle.
    /// </summary>
    [Fact]
    public void A_radars_axes_can_run_the_other_way()
    {
        ChartPlot plot = Radar(Line(0, "only", [10.0, 20.0, 30.0]));
        ChartAxis[] axes = RadarAxes();
        axes[0] = axes[0] with { Scaling = new AxisScaling(0.0, 40.0, null, MaxMin: true) };

        IReadOnlyList<IrPathSeg> back = Polylines(Paint(Chart(plot, axes)), Accent1).ShouldHaveSingleItem().Path;
        back[1].Args[0].ShouldBeLessThan(RoundX);
        back[2].Args[0].ShouldBeGreaterThan(RoundX);

        axes = RadarAxes();
        axes[1] = axes[1] with { Scaling = axes[1].Scaling with { MaxMin = true } };
        using var one = new ChartRendererTests();
        Polylines(one.Paint(Chart(plot, axes)), Accent1).ShouldHaveSingleItem().Path
            .Select(static segment => Math.Round(Distance(segment.Args, new[] { RoundX, RoundY }) / NamedRadius * 40.0, 3))
            .ShouldBe([30.0, 20.0, 10.0, 30.0]);
    }

    /// <summary>A value under the axis's end stands on the other side of the middle, and what is over it is cut at the plot.</summary>
    [Fact]
    public void A_radars_values_beyond_its_scale_run_out_of_it()
    {
        ChartAxis[] axes = RadarAxes();
        axes[1] = axes[1] with { Scaling = new AxisScaling(20.0, 40.0, null, false) };

        IReadOnlyList<IrOp> ops = Paint(Chart(Radar(Line(0, "only", [10.0, 50.0, 30.0, 30.0])), axes));

        IReadOnlyList<IrPathSeg> line = Polylines(ops, Accent1).ShouldHaveSingleItem().Path;
        line[0].Args.ShouldBe([RoundX, RoundY + (NamedRadius / 2.0)], 0.001);
        line[1].Args.ShouldBe([RoundX + (1.5 * NamedRadius), RoundY], 0.001);
        IrRect cut = ops.OfType<IrClipRectOp>().Last().Rect;
        new[] { cut.X, cut.W }.ShouldBe([RoundX - NamedRadius, 2.0 * NamedRadius], 0.001);
    }

    /// <summary>A label's middle is a fifth of the radius farther out than its point; <c>outEnd</c> is that place's name.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("outEnd")]
    [InlineData("ctr")]
    public void A_radars_labels_stand_outwards_of_their_points(string? place)
    {
        ChartSeries series = Line(0, "only", [10.0, 20.0, 30.0, 20.0]) with { Labels = Values with { Position = place } };

        IReadOnlyList<IrOp> ops = Paint(Chart(Radar(series), RadarAxes()));

        IrTextOp[] labels = [.. ops.OfType<IrTextOp>().Where(static op => op.Unicode.EndsWith(".00", StringComparison.Ordinal))];
        labels.Select(static label => label.Unicode).ShouldBe(["10.00", "20.00", "30.00", "20.00"]);
        labels[1].YBaselinePt.ShouldBe(RoundY + LabelBaseline, 0.001);
        (labels[1].XPt + (Advance(labels[1]) / 2.0)).ShouldBe(RoundX + (0.7 * NamedRadius), 0.001);
        labels[0].YBaselinePt.ShouldBe(RoundY - (0.45 * NamedRadius) + LabelBaseline, 0.001);
        Status(Report(), Features.F_CHT_DataLabels).ShouldBe(place == "ctr" ? FeatureStatus.Approximated : FeatureStatus.Rendered);
    }

    /// <summary>A point outside the plot has a label only where the file asks for those, as in every other chart.</summary>
    [Theory]
    [InlineData(false, 3)]
    [InlineData(true, 4)]
    public void A_radars_point_beyond_the_rim_has_a_label_where_the_file_says_so(bool over, int count)
    {
        ChartSeries series = Line(0, "only", [10.0, 50.0, 30.0, 20.0]) with { Labels = Values };

        IReadOnlyList<IrOp> ops = Paint(Chart(Radar(series), RadarAxes()) with { LabelsOverMax = over });

        ops.OfType<IrTextOp>().Count(static op => op.Unicode.EndsWith(".00", StringComparison.Ordinal)).ShouldBe(count);
    }

    // ------------------------------------------------------------- the others ---

    /// <summary>
    /// A second pair of axes has a scale of its own round the same middle. Where its categories are deleted they go round
    /// one short of the turn, so that the last stands on the first.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_second_pair_of_a_radar_goes_round_the_same_middle(bool scaleDeleted)
    {
        ChartPlot second = Radar(Line(1, "second", [400.0, 100.0, 200.0, 300.0]));
        IReadOnlyList<ChartAxis> axes = SecondAxes();

        IReadOnlyList<IrOp> ops = Paint(TwoPairs(Radar(Line(0, "first", [10.0, 20.0, 30.0, 40.0])), second, [axes[0], axes[1] with { Deleted = scaleDeleted }]) with
        {
            PlotArea = new PlotArea(
                Layout: null,
                [Radar(Line(0, "first", [10.0, 20.0, 30.0, 40.0])), second with { AxisIds = [3, 4] }],
                [.. RadarAxes(), axes[0], axes[1] with { Deleted = scaleDeleted }],
                Fill: null,
                Line: null),
        });

        double[] angles = [.. Polylines(ops, Accent2).ShouldHaveSingleItem().Path.Select(static segment => Around(segment.Args))];
        angles.ShouldBe([0.0, 120.0, 240.0, 0.0, 0.0], 0.001);
        double first = Distance(Polylines(ops, Accent2)[0].Path[0].Args, [RoundX, RoundY]);
        double radius = Spokes(ops).Max(static spoke => Length(spoke));
        first.ShouldBe(scaleDeleted ? 10.0 * radius : radius, 0.01, "on a scale of 0 to 400, or on the first one's");
        ops.OfType<IrTextOp>().Count(static op => op.Unicode == "400").ShouldBe(scaleDeleted ? 0 : 1);
        CompatibilityReport report = Report();
        Status(report, Features.F_CHT_Radar).ShouldBe(FeatureStatus.Rendered);
        Status(report, Features.F_CHT_SecondaryAxis).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>
    /// A second pair that shows its names takes their lines and 0.7 pt from the circle, goes all the way round, and goes
    /// its own way round.
    /// </summary>
    [Fact]
    public void A_second_pair_of_a_radar_may_have_names_of_its_own()
    {
        ChartPlot first = Radar(Line(0, "first", [10.0, 20.0, 30.0, 40.0]));
        ChartPlot second = Radar(Line(1, "second", [400.0, 100.0, 200.0, 300.0])) with { AxisIds = [3, 4] };
        ChartAxis[] own = [.. SecondAxes()];
        own[0] = own[0] with { Deleted = false, Scaling = new AxisScaling(0.0, 40.0, null, MaxMin: true) };

        IReadOnlyList<IrOp> ops = Paint(Chart(first, RadarAxes()) with
        {
            PlotArea = new PlotArea(Layout: null, [first, second], [.. RadarAxes(), .. own], Fill: null, Line: null),
        });

        double radius = NamedRadius - Line10 - (Ascent10 / 3.0) - 0.7;
        Spokes(ops).Select(static spoke => Length(spoke)).ShouldAllBe(length => Math.Abs(length - radius) < 0.001);
        Polylines(ops, Accent2).ShouldHaveSingleItem().Path.Select(static segment => Math.Round(Around(segment.Args), 3))
            .ShouldBe([0.0, 270.0, 180.0, 90.0, 0.0]);
        Polylines(ops, Accent1).ShouldHaveSingleItem().Path.Select(static segment => Math.Round(Around(segment.Args), 3))
            .ShouldBe([0.0, 90.0, 180.0, 270.0, 0.0]);
    }

    /// <summary>A second pair whose categories are deleted has no marks on its value axis.</summary>
    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 4)]
    public void A_second_pair_of_a_radar_without_names_has_no_marks(bool deleted, int marked)
    {
        ChartPlot first = Radar(Line(0, "first", [10.0, 20.0, 30.0, 40.0]));
        ChartPlot second = Radar(Line(1, "second", [400.0, 100.0, 200.0, 300.0])) with { AxisIds = [3, 4] };
        ChartAxis[] own = [.. SecondAxes()];
        own[0] = own[0] with { Deleted = deleted };
        own[1] = own[1] with { Scaling = new AxisScaling(0.0, 400.0, null, false), MajorUnit = 400.0 };

        IReadOnlyList<IrOp> ops = Paint(Chart(first, RadarAxes()) with
        {
            PlotArea = new PlotArea(Layout: null, [first, second], [.. RadarAxes(), .. own], Fill: null, Line: null),
        });

        ops.OfType<IrLineOp>().Except(Spokes(ops)).Count().ShouldBe(marked, "the first pair has rings in their place");
    }

    /// <summary>The first plot that can be drawn decides whether the chart is a radar, and the other one is named.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_radar_and_columns_are_not_drawn_together(bool radarFirst)
    {
        ChartPlot radar = Radar(Line(5, "round", [10.0, 20.0, 30.0]));
        ChartPlot[] plots = radarFirst ? [radar, ColumnPlot()] : [ColumnPlot(), radar];

        IReadOnlyList<IrOp> ops = Paint(Combo(RadarAxes(), plots));

        (ops.OfType<IrFillRectOp>().Count() > 2).ShouldBe(!radarFirst, "columns");
        CompatibilityReport report = Report();
        Status(report, Features.F_CHT_Radar).ShouldBe(radarFirst ? FeatureStatus.Rendered : FeatureStatus.Unsupported);
        Status(report, Features.F_CHT_ColumnClustered).ShouldBe(radarFirst ? FeatureStatus.Unsupported : FeatureStatus.Rendered);
        report.Warnings.ShouldContain(static warning => warning.Code == ChartWarnings.ChartTypeNotSupported);
    }

    /// <summary>Excel prints no title of a radar's axes, so none is drawn and none is missed.</summary>
    [Fact]
    public void A_title_of_a_radars_axis_is_not_drawn()
    {
        ChartAxis[] axes = [.. RadarAxes().Select(static axis => axis with { Title = AxisTitleOf("unseen") })];

        IReadOnlyList<IrOp> ops = Paint(Chart(Radar(Line(0, "only", [10.0, 20.0, 30.0])), axes));

        ops.OfType<IrTextOp>().ShouldAllBe(static op => op.Unicode != "unseen");
        Spokes(ops).ShouldAllBe(static spoke => Math.Abs(Length(spoke) - NamedRadius) < 0.001);
        Report().Features.ShouldNotContain(static entry => entry.Status == FeatureStatus.Unsupported);
    }

    /// <summary>A radar of no points at all, and one of one category, are charts like any other.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void A_radar_of_hardly_any_categories_is_drawn(int categories)
    {
        foreach (RadarStyle style in (RadarStyle[])[RadarStyle.Marker, RadarStyle.Filled])
        {
            using var one = new ChartRendererTests();
            ChartPlot plot = Radar(Line(0, "only", [.. Enumerable.Repeat<double?>(7.0, categories)], Circle())) with { RadarStyle = style };

            IReadOnlyList<IrOp> ops = one.Paint(Chart(plot, RadarAxes()));

            Spokes(ops).Length.ShouldBe(Math.Max(1, categories), "names are of one cell at least");
            Unbalanced(ops).ShouldBe(0);
            Status(one.Report(), Features.F_CHT_Radar).ShouldBe(FeatureStatus.Rendered);
        }
    }

    /// <summary>Of more categories than the circle has points of length every n-th is drawn, and the report says so.</summary>
    [Fact]
    public void A_radar_of_thousands_of_categories_leaves_some_out_and_says_so()
    {
        IReadOnlyList<IrOp> ops = Paint(Chart(Radar(Line(0, "only", [.. Enumerable.Range(0, 3_000).Select(static at => (double?)(at % 40))])), RadarAxes()));

        Spokes(ops).Length.ShouldBe(600, "every fifth: the circle in 218 pt is 685 long");
        Status(Report(), Features.F_CHT_AxisCategory).ShouldBe(FeatureStatus.Approximated);
    }

    /// <summary>
    /// A radar without room sets none of its names, however many categories the part declares: with them one plan of
    /// this chart took forty seconds.
    /// </summary>
    [Theory]
    [InlineData(3.0, 3.0)]
    [InlineData(700.0, 3.0)]
    [InlineData(700.0, 240.0)]
    public void A_radars_cost_does_not_grow_with_the_categories_it_declares(double width, double height)
    {
        Cost(1_000);
        long few = Cost(1_000);
        long many = Cost(1_000_000);

        many.ShouldBeLessThan(few + 20_000_000, "a name takes a hundred bytes at the least");

        long Cost(int declared)
        {
            ChartSeries series = Line(0, "declared", [1.0, 2.0, 3.0]);
            ChartSpace chart = Chart(
                Radar(series with { Categories = null, Values = series.Values! with { PtCount = declared } }),
                RadarAxes());
            using var one = new ChartRendererTests();
            long before = GC.GetAllocatedBytesForCurrentThread();
            ChartRenderer.Plan(chart, new IrRect(0.0, 0.0, width, height), one.Context(), ReportLocation.ForObject("Sheet1", "radar")).ShouldNotBeNull();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
    }

    /// <summary>
    /// Lines along the radius times spokes round the rim are held as a product: a file of six kilobytes can ask for five
    /// hundred rings of three thousand corners. The page shows as much without them, and the report says it.
    /// </summary>
    [Theory]
    [InlineData("major")]
    [InlineData("minor")]
    [InlineData("marks")]
    public void A_radars_rings_and_marks_are_held_as_a_product(string which)
    {
        ChartAxis[] axes = RadarAxes();
        axes[1] = axes[1] with
        {
            Scaling = new AxisScaling(0.0, 10.0, null, false),
            MajorUnit = which == "major" ? 0.04 : 1.0,
            MinorUnit = 0.04,
            MajorGridlines = which == "major",
            MinorGridlines = which == "minor",
            MajorTickMark = TickMark.None,
            MinorTickMark = which == "marks" ? TickMark.Cross : TickMark.None,
        };
        ChartSeries series = Line(0, "declared", [1.0, 2.0, 3.0], NoMarker());
        ChartSpace chart = Chart(Radar(series with { Categories = null, Values = series.Values! with { PtCount = 1_000_000 } }), axes);
        PaintIn(1_000.0, 1_000.0, chart);

        using var one = new ChartRendererTests();
        long before = GC.GetAllocatedBytesForCurrentThread();
        IReadOnlyList<IrOp> ops = one.PaintIn(1_000.0, 1_000.0, chart);
        long taken = GC.GetAllocatedBytesForCurrentThread() - before;

        int parts = ops.OfType<IrStrokePathOp>().Sum(static op => op.Path.Count) + ops.OfType<IrLineOp>().Count();
        parts.ShouldBeInRange(40_000, 70_000);
        taken.ShouldBeLessThan(60_000_000, "two hundred and fifty rings of three thousand corners take a hundred million and more");
        int[] rings = [.. ops.OfType<IrStrokePathOp>().Where(static op => op.Path[^1].Cmd == 'Z' && op.Path.Count != 5).Select(static op => op.Path.Count)];
        rings.Length.ShouldBe(which == "marks" ? 0 : 250, "every ring is there, and the frame has five");
        rings.ShouldAllBe(static corners => corners > 24);
        Status(one.Report(), Features.F_CHT_AxisValue).ShouldBe(FeatureStatus.Approximated);
        Detail(one.Report(), Features.F_CHT_AxisValue).ShouldContain("every n-th corner");
    }

    // ----------------------------------------------------------------- helpers ---

    private static ChartPlot Radar(params ChartSeries[] series) => LinePlot(series) with
    {
        Element = "radarChart",
        Grouping = null,
        RadarStyle = RadarStyle.Marker,
    };

    /// <summary>The axes Excel gives a radar: gridlines on both, here with a scale of 0 to 40 by 10.</summary>
    private static ChartAxis[] RadarAxes() =>
    [
        Axes()[0] with { MajorGridlines = true },
        Axes()[1] with { Scaling = new AxisScaling(0.0, 40.0, null, false), MajorUnit = 10.0 },
    ];

    /// <summary>The lines from the middle outwards.</summary>
    private static IrLineOp[] Spokes(IReadOnlyList<IrOp> ops) => [.. ops.OfType<IrLineOp>().Where(static op => op.X1 == RoundX && op.Y1 == RoundY)];

    private static double Length(IrLineOp line) => Distance([line.X1, line.Y1], [line.X2, line.Y2]);

    private static double[] Corners(IReadOnlyList<IrPathSeg> path) => [.. path.SelectMany(static segment => segment.Args)];

    /// <summary>The direction of a place from the middle, in degrees clockwise from the top.</summary>
    private static double Around(double[] place)
    {
        double degrees = Math.Atan2(place[0] - RoundX, RoundY - place[1]) * 180.0 / Math.PI;
        return degrees < -1e-6 ? degrees + 360.0 : Math.Abs(degrees);
    }
}
