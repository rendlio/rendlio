using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §7.1: gradients, patterns and pictures in the elements of a chart. Every rule here is one that Excel's own
/// page showed; <c>CHT/rich-fills</c> holds most of them beside that page.
/// </summary>
public sealed partial class ChartRendererTests
{
    private static readonly Rgba FillRed = Rgba.FromRgb(200, 0, 0);
    private static readonly Rgba FillGold = Rgba.FromRgb(240, 190, 0);
    private static readonly Rgba FillBlue = Rgba.FromRgb(0, 30, 200);
    private static readonly Rgba FillGreen = Rgba.FromRgb(0, 160, 60);

    private static readonly GradientShading Down = new GradientShading.Linear(5_400_000, Scaled: false);

    /// <summary>Three stops, which run in straight lines, so that a place says how far along the gradient it lies.</summary>
    private static readonly (double, Rgba)[] RedGoldBlue = [(0.0, FillRed), (0.5, FillGold), (1.0, FillBlue)];

    [Fact]
    public void A_bar_has_every_colour_of_its_gradient_and_nothing_is_reported()
    {
        (IReadOnlyList<IrOp> ops, IrRect bar) = Bar(Banded(Down, RedGoldBlue));

        At(ops, bar, 0.5, 0.01).ShouldBeNear(FillRed, 10);
        At(ops, bar, 0.5, 0.25).ShouldBeNear(Between(FillRed, FillGold), 10);
        At(ops, bar, 0.5, 0.5).ShouldBeNear(FillGold, 10);
        At(ops, bar, 0.5, 0.75).ShouldBeNear(Between(FillGold, FillBlue), 10);
        At(ops, bar, 0.5, 0.99).ShouldBeNear(FillBlue, 10);

        // The gradient lies in the bar and nowhere beside it.
        At(ops, bar, -0.02, 0.5).ShouldBe(Rgba.White);
        At(ops, bar, 1.02, 0.5).ShouldBe(Rgba.White);

        CompatibilityReport report = Report();
        Status(report, Features.F_CHT_SeriesColors).ShouldBe(FeatureStatus.Rendered);
        report.Warnings.ShouldNotContain(static warning => warning.Code == ChartWarnings.FillApproximatedAsSolid);
    }

    /// <summary>
    /// Two stops at the two ends run as a shape's do (FS-19 §4): not in a straight line. Three do, also where two of
    /// them stand at one place and one of the two says nothing (measured).
    /// </summary>
    [Fact]
    public void Two_stops_alone_are_a_bell()
    {
        Rgba quarter = Between(FillRed, Between(FillRed, FillBlue));
        Rgba bell = DrawingMlColorTransforms.Bell(FillRed, FillBlue, 0.25);
        Math.Abs(bell.R - quarter.R).ShouldBeGreaterThan(12);

        (IReadOnlyList<IrOp> ops, IrRect bar) = Bar(Banded(Down, (0.0, FillRed), (1.0, FillBlue)));
        At(ops, bar, 0.5, 0.25).ShouldBeNear(bell, 4);

        (ops, bar) = Bar(Banded(Down, (0.0, FillGold), (0.0, FillRed), (1.0, FillBlue)));
        At(ops, bar, 0.5, 0.25).ShouldBeNear(quarter, 4);
    }

    /// <summary>
    /// Three stops of which the last has the first one's colour: from side to side the other colour lies in the
    /// middle, whatever its stop says, and a bell runs to it from either side (FS-19 §4). With its stop at an end it is
    /// one bell, although a stop of another colour is left out there, which makes the rest straight otherwise.
    /// </summary>
    [Fact]
    public void There_and_back_again_has_its_other_colour_in_the_middle()
    {
        (IReadOnlyList<IrOp> ops, IrRect bar) = Bar(Banded(Down, (0.0, FillRed), (0.8, FillBlue), (1.0, FillRed)));

        At(ops, bar, 0.5, 0.5).ShouldBeNear(FillBlue, 12);
        foreach (double at in (double[])[0.125, 0.25, 0.375])
        {
            Rgba bell = DrawingMlColorTransforms.Bell(FillRed, FillBlue, 2.0 * at);
            At(ops, bar, 0.5, at).ShouldBeNear(bell, 6);
            At(ops, bar, 0.5, 1.0 - at).ShouldBeNear(bell, 6);
        }

        (ops, bar) = Bar(Banded(new GradientShading.Path("rect", null), (0.0, FillRed), (0.8, FillBlue), (1.0, FillRed)));
        At(ops, bar, 0.5, 0.9).ShouldBeNear(FillBlue, 14);
        At(ops, bar, 0.5, 0.7).ShouldBeNear(DrawingMlColorTransforms.MixedAsLight(FillRed, FillBlue, 0.5), 8);

        (ops, bar) = Bar(Banded(Down, (0.0, FillBlue), (0.0, FillRed), (1.0, FillBlue)));
        At(ops, bar, 0.5, 0.25).ShouldBeNear(DrawingMlColorTransforms.Bell(FillRed, FillBlue, 0.25), 4);
        (ops, bar) = Bar(Banded(Down, (0.0, FillBlue), (0.0, FillRed), (1.0, FillGold)));
        At(ops, bar, 0.5, 0.5).ShouldBeNear(Between(FillRed, FillGold), 4);
    }

    /// <summary>Without an angle, and without an <c>a:lin</c> at all, it runs to the right.</summary>
    [Fact]
    public void A_gradient_that_says_not_how_it_runs_runs_to_the_right()
    {
        (IReadOnlyList<IrOp> ops, IrRect bar) = Bar(Banded(shading: null, RedGoldBlue));

        At(ops, bar, 0.02, 0.9).ShouldBeNear(FillRed, 14);
        At(ops, bar, 0.98, 0.1).ShouldBeNear(FillBlue, 14);
    }

    /// <summary>
    /// Of two stops at one place Excel's charts take one, so that there is no hard edge: the one written first, at
    /// the beginning the one written last, and at the end the last but one.
    /// </summary>
    /// <param name="twice">The place that has two stops, gold and green in this order.</param>
    /// <param name="gold">Whether gold is the one that counts.</param>
    [Theory]
    [InlineData(0.0, false)]
    [InlineData(0.5, true)]
    [InlineData(1.0, true)]
    public void Two_stops_at_one_place_are_one(double twice, bool gold)
    {
        (double, Rgba)[] stops =
        [
            .. twice > 0.0 ? [(0.0, FillRed)] : Array.Empty<(double, Rgba)>(),
            (twice, FillGold),
            (twice, FillGreen),
            .. twice < 1.0 ? [(1.0, FillBlue)] : Array.Empty<(double, Rgba)>(),
        ];
        (IReadOnlyList<IrOp> ops, IrRect bar) = Bar(Banded(Down, stops));

        foreach (double beside in (double[])[-0.01, 0.01])
        {
            if (twice + beside is > 0.0 and < 1.0)
            {
                At(ops, bar, 0.5, twice + beside).ShouldBeNear(gold ? FillGold : FillGreen, 12);
            }
        }

        // Two of them left over still run in a straight line, as three do: no bell.
        if (twice != 0.5)
        {
            At(ops, bar, 0.5, 0.5).ShouldBeNear(twice > 0.0 ? Between(FillRed, FillGold) : Between(FillGreen, FillBlue), 6);
        }
    }

    /// <summary>Of three at the end it is the second, and of three at the beginning the third.</summary>
    [Fact]
    public void Of_three_stops_at_an_end_the_middle_one_or_the_last_counts()
    {

        (IReadOnlyList<IrOp> ops, IrRect bar) = Bar(Banded(Down, (0.0, FillRed), (1.0, FillGold), (1.0, FillGreen), (1.0, FillBlue)));
        At(ops, bar, 0.5, 0.99).ShouldBeNear(FillGreen, 12);

        (ops, bar) = Bar(Banded(Down, (0.0, FillGold), (0.0, FillRed), (0.0, FillGreen), (1.0, FillBlue)));
        At(ops, bar, 0.5, 0.01).ShouldBeNear(FillGreen, 12);
    }

    /// <summary>Circles lie round the middle of the box whatever the <c>a:fillToRect</c> says, and of an <c>a:tileRect</c> where one is stated.</summary>
    [Fact]
    public void Circles_lie_round_the_middle_and_only_a_tile_moves_them()
    {
        var corner = new GradientShading.Path("circle", new GradientRectangle(100_000, 0, 0, 100_000));

        (IReadOnlyList<IrOp> ops, IrRect bar) = Bar(Banded(corner, RedGoldBlue));
        At(ops, bar, 0.5, 0.5).ShouldBeNear(FillRed, 12);
        At(ops, bar, 0.01, 0.01).ShouldBeNear(FillBlue, 12);
        At(ops, bar, 0.99, 0.01).ShouldBeNear(FillBlue, 12);

        // Twice as wide and as high: its middle is the bar's lower right corner.
        (ops, bar) = Bar(Banded(corner, RedGoldBlue, new GradientRectangle(0, 0, -100_000, -100_000)));
        At(ops, bar, 0.99, 0.99).ShouldBeNear(FillRed, 12);
        At(ops, bar, 0.01, 0.01).ShouldBeNear(FillBlue, 12);

        // A tile smaller than the bar leaves its last colour round it, and that is what Excel draws too.
        (ops, bar) = Bar(Banded(corner, RedGoldBlue, new GradientRectangle(40_000, 40_000, 40_000, 40_000)));
        At(ops, bar, 0.5, 0.5).ShouldBeNear(FillRed, 40);
        At(ops, bar, 0.1, 0.1).ShouldBeNear(FillBlue, 4);
        Report().Warnings.ShouldNotContain(static warning => warning.Code == ChartWarnings.FillApproximatedAsSolid);
    }

    /// <summary>Every other path begins at one point, which the four sides of the <c>a:fillToRect</c> divide the box at.</summary>
    /// <param name="sides">Its sides, in hundredths; empty for none.</param>
    /// <param name="x">The point across.</param>
    /// <param name="y">The point down.</param>
    [Theory]
    [InlineData("", 0.5, 0.5)]
    [InlineData("20 70 80 30", 0.2, 0.7)]
    [InlineData("80 20 60 60", 0.8, 0.25)]
    [InlineData("0 0 50 50", 0.0, 0.0)]
    [InlineData("0 0 0 0", 0.0, 0.0)]
    [InlineData("100 0 0 100", 1.0, 0.0)]
    public void Rectangles_begin_at_a_point(string sides, double x, double y)
    {
        int[] side = [.. sides.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(static one => 1000 * int.Parse(one, System.Globalization.CultureInfo.InvariantCulture))];
        var path = new GradientShading.Path("rect", side is [var l, var t, var r, var b] ? new GradientRectangle(l, t, r, b) : null);

        // The tile says nothing here.
        (IReadOnlyList<IrOp> ops, IrRect bar) = Bar(Banded(path, RedGoldBlue, new GradientRectangle(-100_000, 0, 0, 0)));

        double Inside(double at) => Math.Clamp(at, 0.01, 0.99);
        At(ops, bar, Inside(x), Inside(y)).ShouldBeNear(FillRed, 14);

        // Half way from the point to each corner of the box is half way through the colours.
        foreach ((double cornerX, double cornerY) in ((double, double)[])[(0, 0), (1, 0), (0, 1), (1, 1)])
        {
            if (cornerX != x && cornerY != y)
            {
                At(ops, bar, (x + cornerX) / 2.0, (y + cornerY) / 2.0).ShouldBeNear(FillGold, 14);
            }
        }
    }

    /// <summary>
    /// A bar under nought whose series states <c>c:invertIfNegative</c> has its gradient turned round, its pattern's
    /// two colours exchanged, and its picture as it is; one that does not state it has all three as they are.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_bar_under_nought_turns_its_fill_round_where_the_series_says_so(bool invert)
    {
        (IReadOnlyList<IrOp> ops, IrRect bar) = Bar(Banded(Down, RedGoldBlue), -10.0, invert);
        At(ops, bar, 0.5, 0.01).ShouldBeNear(invert ? FillBlue : FillRed, 10);
        At(ops, bar, 0.5, 0.99).ShouldBeNear(invert ? FillRed : FillBlue, 10);

        (ops, _) = Bar(Hatched("cross", FillRed, FillGold), -10.0, invert);
        IrFillRectOp hatched = ops.OfType<IrFillRectOp>().Single(static op => op.Tile is not null);
        (hatched.Rgba, hatched.Tile!.Rgba).ShouldBe(invert ? (FillGold.Value, FillRed.Value) : (FillRed.Value, FillGold.Value));

        (ops, bar) = Bar(Pictured(), -10.0, invert);
        Placed(ops).ShouldHaveSingleItem().ShouldBe(bar);
    }

    /// <summary>
    /// The dots of a pattern are of one size at every scale of the page, and lie on a grid that begins as far before
    /// the page's corner as the sheet's first corner lies after it.
    /// </summary>
    [Fact]
    public void A_pattern_is_its_picture_of_dots_on_a_grid_that_begins_with_the_sheet()
    {
        ChartSpace chart = OneBar(Hatched("cross", FillRed, FillGold), 10.0, invert: false);
        ChartPlan plan = Plan(chart).ShouldNotBeNull();

        IrTile Tile(ChartFrameTransform transform) => plan
            .Paint(transform, new IrRect(-2000.0, -2000.0, 5000.0, 5000.0))
            .OfType<IrFillRectOp>()
            .Single(static op => op.Tile is not null && op.Rgba == FillRed.Value)
            .Tile!;

        // One line across and one down in every eight.
        IrTile first = Tile(new ChartFrameTransform(0.0, 0.0, 1.0));
        (first.Rgba, first.SizePt, first.X, first.Y).ShouldBe((FillGold.Value, 6.0, 0.0, 0.0));
        System.Numerics.BitOperations.PopCount(first.Dots).ShouldBe(15);

        IrTile half = Tile(new ChartFrameTransform(50.4, 54.5, 0.5));
        half.SizePt.ShouldBe(6.0);
        half.X.ShouldBe(3.6, 1e-9);
        half.Y.ShouldBe(5.5, 1e-9);

        // On a page that begins farther down in the sheet, the sheet's corner lies before the page's.
        IrTile below = Tile(new ChartFrameTransform(50.4, -700.0, 1.0));
        below.Y.ShouldBe(4.0, 1e-9);

        Report().Warnings.ShouldNotContain(static warning => warning.Code == ChartWarnings.FillApproximatedAsSolid);
    }

    /// <summary>What is no rectangle has the pattern as well.</summary>
    [Theory]
    [InlineData("slice")]
    [InlineData("area")]
    [InlineData("marker")]
    [InlineData("round chart")]
    public void An_outline_takes_a_pattern(string element)
    {
        IReadOnlyList<IrOp> ops = Paint(Filled(element, Hatched("cross", FillRed, FillGold)));

        ops.OfType<IrFillPathOp>().Where(static op => op.Rgba == FillRed.Value).ShouldNotBeEmpty();
        ops.OfType<IrFillPathOp>().Where(static op => op.Rgba == FillRed.Value).ShouldAllBe(static op => op.Tile != null && op.Tile.Rgba == FillGold.Value);
    }

    [Fact]
    public void A_pattern_that_Excel_does_not_know_is_one_colour_and_reported()
    {
        (IReadOnlyList<IrOp> ops, IrRect bar) = Bar(Hatched("wool", FillRed, FillGold));

        ops.OfType<IrFillRectOp>().ShouldAllBe(static op => op.Tile == null);
        At(ops, bar, 0.5, 0.5).ShouldBe(FillRed);
        Report().Warnings.ShouldContain(static warning => warning.Code == ChartWarnings.FillApproximatedAsSolid);
    }

    /// <summary>A picture lies over the whole bar, or over what an <c>a:fillRect</c> leaves of it.</summary>
    [Fact]
    public void A_picture_is_stretched_over_the_bar()
    {
        (IReadOnlyList<IrOp> ops, IrRect bar) = Bar(Pictured());
        Placed(ops).ShouldHaveSingleItem().ShouldBe(bar);

        // A quarter off on the left, and a tenth more than the bar at the bottom, which is cut off.
        (ops, bar) = Bar(Pictured(static picture => picture with { FillRect = new GradientRectangle(25_000, 0, 0, -10_000) }));
        IrRect placed = Placed(ops).ShouldHaveSingleItem();
        placed.X.ShouldBe(bar.X + (bar.W / 4.0), 1e-9);
        placed.W.ShouldBe(bar.W * 0.75, 1e-9);
        placed.H.ShouldBe(bar.H * 1.1, 1e-9);
        ops.OfType<IrClipRectOp>().ShouldContain(clip => clip.Rect == bar);

        Report().Warnings.ShouldNotContain(static warning => warning.Code == ChartWarnings.FillApproximatedAsSolid);
    }

    /// <summary>
    /// Pictures pile up from the foot of the bar, each as wide as the bar and in its own shape, here half as high as
    /// wide; from the axis downwards under nought, and to the right in a bar on its side.
    /// </summary>
    [Fact]
    public void Pictures_pile_up_from_the_foot_of_a_bar()
    {
        FillStyle stack = Pictured(static picture => picture with { Format = "stack" });

        (IReadOnlyList<IrOp> ops, IrRect bar) = Bar(stack);
        List<IrRect> pile = [.. Placed(ops).OrderByDescending(static one => one.Y)];
        pile.Count.ShouldBe((int)Math.Ceiling(bar.H / (bar.W / 2.0)));
        for (int i = 0; i < pile.Count; i++)
        {
            (pile[i].X, pile[i].W, pile[i].H).ShouldBe((bar.X, bar.W, bar.W / 2.0));
            (pile[i].Y + pile[i].H).ShouldBe(bar.Y + bar.H - (i * bar.W / 2.0), 1e-6);
        }

        (ops, bar) = Bar(stack, -10.0);
        Placed(ops).Min(static one => one.Y).ShouldBe(bar.Y, 1e-6);

        (ops, bar) = Bar(stack, 10.0, direction: BarDirection.Bar);
        pile = [.. Placed(ops).OrderBy(static one => one.X)];
        pile[0].X.ShouldBe(bar.X, 1e-6);
        (pile[0].Y, pile[0].W, pile[0].H).ShouldBe((bar.Y, bar.H * 2.0, bar.H));

        // Under nought a bar on its side has its foot on the right.
        (ops, bar) = Bar(stack, -10.0, direction: BarDirection.Bar);
        Placed(ops).Max(static one => one.X + one.W).ShouldBe(bar.X + bar.W, 1e-6);
    }

    /// <summary>
    /// On a value axis from the other end a bar hangs from where it stood, and a pile in it begins at its end: at the lower
    /// edge of a column over nought and the left one of a bar on its side, as ever (measured).
    /// </summary>
    [Theory]
    [InlineData("stack", null)]
    [InlineData("stackScale", 3.0)]
    public void A_pile_begins_at_the_same_edge_on_an_axis_from_the_other_end(string format, double? unit)
    {
        FillStyle pictures = Pictured(picture => picture with { Format = format, StackUnit = unit });
        foreach (bool turned in (bool[])[false, true])
        {
            Edges(BarDirection.Column, 10.0, turned).ShouldBe((false, true), "over nought from below");
            Edges(BarDirection.Column, -10.0, turned).ShouldBe((true, false), "under nought from above");
            Edges(BarDirection.Bar, 10.0, turned).ShouldBe((true, false), "over nought from the left");
            Edges(BarDirection.Bar, -10.0, turned).ShouldBe((false, true), "under nought from the right");
        }

        // Whether the pile ends with the bar at its upper or left edge, and at the other one: the last picture goes beyond it.
        (bool Near, bool Far) Edges(BarDirection direction, double value, bool turned)
        {
            using var one = new ChartRendererTests();
            (IReadOnlyList<IrOp> ops, IrRect bar) = one.Bar(pictures, value, direction: direction, turned: turned);
            List<IrRect> pile = Placed(ops);
            pile.Count.ShouldBeGreaterThan(1);
            return direction is BarDirection.Column
                ? (Same(pile.Min(static one => one.Y), bar.Y), Same(pile.Max(static one => one.Y + one.H), bar.Y + bar.H))
                : (Same(pile.Min(static one => one.X), bar.X), Same(pile.Max(static one => one.X + one.W), bar.X + bar.W));
        }

        static bool Same(double one, double other) => Math.Abs(one - other) < 1e-6;
    }

    /// <summary>In a chart of 100 % a unit is one per cent, whatever part of the whole the axis shows (measured).</summary>
    /// <param name="direction">Which way the bars lie.</param>
    /// <param name="unit">What the file states.</param>
    /// <param name="end">Where the axis ends.</param>
    /// <param name="count">How many pictures a bar of 50 % takes, or what of it is on the axis.</param>
    [Theory]
    [InlineData(BarDirection.Column, 25.0, 1.0, 2)]
    [InlineData(BarDirection.Column, 20.0, 0.5, 3)]
    [InlineData(BarDirection.Bar, 20.0, 1.0, 3)]
    [InlineData(BarDirection.Bar, null, 0.25, 25)]
    public void A_unit_of_a_chart_of_100_per_cent_is_one_per_cent(BarDirection direction, double? unit, double end, int count)
    {
        var colour = Rgba.FromRgb(1, 2, 3);
        IrRect bar;
        using (var other = new ChartRendererTests())
        {
            bar = other.PaintWithPictures(Shares(Solid(colour))).OfType<IrFillRectOp>().Single(op => op.Rgba == colour.Value).Rect;
        }

        List<IrRect> placed = Placed(PaintWithPictures(Shares(Pictured(picture => picture with { Format = "stackScale", StackUnit = unit }))));

        placed.Count.ShouldBe(count);
        double share = (unit ?? 1.0) / (100.0 * Math.Min(end, 0.5));
        placed.ShouldAllBe(picture => direction == BarDirection.Bar
            ? Math.Abs(picture.W - (bar.W * share)) < 1e-6
            : Math.Abs(picture.H - (bar.H * share)) < 1e-6);

        // Two series that share their category evenly; the first one has the fill.
        ChartSpace Shares(FillStyle fill) => Chart(
            ColumnPlot() with
            {
                BarDir = direction,
                Grouping = Grouping.PercentStacked,
                Overlap = 100,
                Series = [Series(0, "one", [3.0]) with { Fill = fill }, Series(1, "other", [3.0]) with { Fill = Solid(Rgba.FromRgb(9, 9, 9)) }],
            },
            [
                Axes()[0] with { Position = direction is BarDirection.Bar ? AxisPosition.Left : AxisPosition.Bottom },
                Axes()[1] with
                {
                    Position = direction is BarDirection.Bar ? AxisPosition.Bottom : AxisPosition.Left,
                    Scaling = new AxisScaling(0.0, end, null, false),
                    MajorGridlines = false,
                },
            ]) with
        { AreaFill = Solid(Rgba.White) };
    }

    /// <summary>The legend's key is no bar: it holds one picture, over all of it.</summary>
    [Theory]
    [InlineData("stack")]
    [InlineData("stackScale")]
    public void A_key_in_the_legend_holds_one_picture(string format)
    {
        IReadOnlyList<IrOp> ops = PaintWithPictures(Filled("key", Pictured(picture => picture with { Format = format })));

        IrRect key = Placed(ops).ShouldHaveSingleItem();
        key.W.ShouldBe(key.H, 1e-6);
    }

    /// <summary>
    /// Scaled to the axis a picture is as long as the units it stands for, one where the file states none; and one
    /// that stands for nothing is not drawn.
    /// </summary>
    /// <param name="unit">What the file states.</param>
    /// <param name="count">How many of them a bar of 10 takes.</param>
    [Theory]
    [InlineData(4.0, 3)]
    [InlineData(null, 10)]
    [InlineData(0.0, 0)]
    public void Pictures_to_a_scale_are_as_long_as_what_they_stand_for(double? unit, int count)
    {
        (IReadOnlyList<IrOp> ops, IrRect bar) = Bar(Pictured(picture => picture with { Format = "stackScale", StackUnit = unit }));

        List<IrRect> placed = Placed(ops);
        placed.Count.ShouldBe(count);
        placed.ShouldAllBe(one => Math.Abs(one.H - (bar.H * (unit ?? 1.0) / 10.0)) < 1e-6 && one.W == bar.W);
        Report().Warnings.ShouldNotContain(static warning => warning.Code == ChartWarnings.FillApproximatedAsSolid);

        // As many on a page at half the size.
        using var half = new ChartRendererTests();
        (ops, bar) = half.Bar(Pictured(picture => picture with { Format = "stackScale", StackUnit = unit }), scale: 0.5);
        Placed(ops).Count.ShouldBe(count);
        Placed(ops).ShouldAllBe(one => Math.Abs(one.H - (bar.H * (unit ?? 1.0) / 10.0)) < 1e-6);
    }

    /// <summary>A number in a file that no picture is as long as: the bar shows the beginning of one, and every place is a number.</summary>
    [Theory]
    [InlineData(1e300, false)]
    [InlineData(double.PositiveInfinity, false)]
    [InlineData(1e-300, true)]
    [InlineData(-1.0, true)]
    [InlineData(double.NaN, true)]
    public void A_scale_that_cannot_be_is_one_picture(double unit, bool reported)
    {
        foreach (double value in (double[])[10.0, -10.0])
        {
            using var one = new ChartRendererTests();
            (IReadOnlyList<IrOp> ops, IrRect bar) = one.Bar(Pictured(picture => picture with { Format = "stackScale", StackUnit = unit }), value);

            IrRect placed = Placed(ops).ShouldHaveSingleItem();
            placed.H.ShouldBe(reported ? bar.H : PictureLayout.LongestPt);
            Math.Abs(placed.Y).ShouldBeLessThan(2.0 * PictureLayout.LongestPt);
            one.Report().Warnings.Any(static warning => warning.Code == ChartWarnings.FillApproximatedAsSolid).ShouldBe(reported);
        }
    }

    /// <summary>
    /// A tiled picture has its own size, here 24 × 12 pt times the <c>a:tile</c>'s own scale, lies from the corner or
    /// the middle that it names, and grows and shrinks with the page.
    /// </summary>
    /// <param name="alignment">What <c>@algn</c> says.</param>
    /// <param name="across">Where a tile's own middle lies on the bar's, or 0 for its corner on the bar's.</param>
    [Theory]
    [InlineData("tl", 0.0)]
    [InlineData(null, 0.0)]
    [InlineData("ctr", 0.5)]
    [InlineData("br", 1.0)]
    public void A_tiled_picture_has_its_own_size_and_lies_from_the_corner_it_names(string? alignment, double across)
    {
        FillStyle tiled = Pictured(picture => picture with { Tile = new ChartPictureTile(3.0, 2.0, 0.5, 1.0, alignment) });
        foreach (double scale in (double[])[1.0, 0.5])
        {
            (IReadOnlyList<IrOp> ops, IrRect bar) = Bar(tiled, scale: scale);
            List<IrRect> placed = Placed(ops);
            placed.ShouldAllBe(one => Math.Abs(one.W - (12.0 * scale)) < 1e-9 && Math.Abs(one.H - (12.0 * scale)) < 1e-9);

            // Some tile lies where the first one would, moved by what the file states.
            double x = bar.X + (across * (bar.W - (12.0 * scale))) + (3.0 * scale);
            double y = bar.Y + (across * (bar.H - (12.0 * scale))) + (2.0 * scale);
            placed.ShouldContain(one => Math.Abs(one.X - x) < 1e-6 && Math.Abs(one.Y - y) < 1e-6);

            // And they cover the bar.
            placed.Min(static one => one.X).ShouldBeLessThanOrEqualTo(bar.X);
            placed.Min(static one => one.Y).ShouldBeLessThanOrEqualTo(bar.Y);
            placed.Max(static one => one.X + one.W).ShouldBeGreaterThanOrEqualTo(bar.X + bar.W - 1e-6);
            placed.Max(static one => one.Y + one.H).ShouldBeGreaterThanOrEqualTo(bar.Y + bar.H - 1e-6);
        }
    }

    /// <summary>
    /// A picture that has been repeated larger before is drawn about twice as large as stated, where a dot of it is one
    /// and a half of the printer's (<see cref="RepeatedPictures"/>). One of them begins at the corner of the one that
    /// the file places, in a pile the one at the bar's foot; the others follow it to all sides, and the bar cuts them.
    /// </summary>
    [Theory]
    [InlineData("tl", 10.0, BarDirection.Column)]
    [InlineData("ctr", 10.0, BarDirection.Column)]
    [InlineData("br", 10.0, BarDirection.Column)]
    [InlineData("stack", 10.0, BarDirection.Column)]
    [InlineData("stack", -10.0, BarDirection.Column)]
    [InlineData("stack", 10.0, BarDirection.Bar)]
    [InlineData("stack", -10.0, BarDirection.Bar)]
    public void One_that_has_been_larger_grows_from_its_own_corner(string laid, double value, BarDirection direction)
    {
        FillStyle fill = Pictured(picture => laid == "stack"
            ? picture with { Format = "stack" }
            : picture with { Tile = new ChartPictureTile(0.0, 0.0, 1.0, 1.0, laid) });
        (IReadOnlyList<IrOp> ops, IrRect bar) = Bar(fill, value, direction: direction);
        IrRect stated = (laid, value, direction) switch
        {
            ("tl", _, _) or ("stack", < 0.0, BarDirection.Column) or ("stack", > 0.0, BarDirection.Bar) => Placed(ops).MinBy(static one => one.X + one.Y)!,
            ("ctr", _, _) => new IrRect(bar.X + ((bar.W - 24.0) / 2.0), bar.Y + ((bar.H - 12.0) / 2.0), 24.0, 12.0),
            ("br", _, _) => new IrRect(bar.X + bar.W - 24.0, bar.Y + bar.H - 12.0, 24.0, 12.0),
            _ => Placed(ops).MaxBy(static one => one.X + one.Y)!,
        };

        var image = new ChartImage(24.0, 12.0, static place => [new IrImageOp(1, place)])
        {
            DotsAcross = (int)(stated.W / RepeatedPictures.PrinterDotPt / 1.5),
            DotsDown = (int)(stated.H / RepeatedPictures.PrinterDotPt / 1.5),
        };
        ChartRenderContext context = Context() with { Pictures = _ => image };
        context.Fills.Repeated.Of(fill.Picture!, image)(10.0 * stated.W, 10.0 * stated.H);
        ops = ChartRenderer
            .Plan(OneBar(fill, value, invert: false, direction), new IrRect(10.0, 20.0, 360.0, 240.0), context, ReportLocation.ForObject("Sheet1", "Chart 1"))
            .ShouldNotBeNull()
            .Paint(new ChartFrameTransform(0.0, 0.0, 1.0), new IrRect(0.0, 0.0, 400.0, 300.0));

        List<IrRect> grown = Placed(ops);
        grown.ShouldAllBe(one => Math.Abs((one.W / stated.W) - 2.0) < 0.1 && Math.Abs((one.H / stated.H) - 2.0) < 0.1);
        grown.ShouldContain(one => Math.Abs(one.X - stated.X) < 1e-6 && Math.Abs(one.Y - stated.Y) < 1e-6);
        ops.OfType<IrClipRectOp>().ShouldContain(clip => clip.Rect == bar);
        grown.Min(static one => one.X).ShouldBeLessThanOrEqualTo(bar.X + 1e-6);
        grown.Min(static one => one.Y).ShouldBeLessThanOrEqualTo(bar.Y + 1e-6);
        grown.Max(static one => one.X + one.W).ShouldBeGreaterThanOrEqualTo(bar.X + bar.W - 1e-6);
        grown.Max(static one => one.Y + one.H).ShouldBeGreaterThanOrEqualTo(bar.Y + bar.H - 1e-6);
        Report().Warnings.ShouldNotContain(static warning => warning.Code == ChartWarnings.FillApproximatedAsSolid);
    }

    /// <summary>What is left out of a picture, or a picture that cannot be had, is said; the bar has the colour of its series then.</summary>
    [Fact]
    public void A_picture_that_cannot_be_drawn_as_it_is_is_reported()
    {
        (IReadOnlyList<IrOp> ops, _) = Bar(Pictured(static picture => picture with { OtherEffects = true }));
        Placed(ops).ShouldHaveSingleItem();
        Report().Warnings.Count(static warning => warning.Code == ChartWarnings.FillApproximatedAsSolid).ShouldBe(1);

        // Without a caller that has pictures to give.
        using var other = new ChartRendererTests();
        IReadOnlyList<IrOp> bare = other.Paint(OneBar(Pictured(), 10.0, invert: false));
        Placed(bare).ShouldBeEmpty();
        bare.OfType<IrFillRectOp>().ShouldContain(static op => op.Rgba == ThemeAccent1.Value);
        other.Report().Warnings.Count(static warning => warning.Code == ChartWarnings.FillApproximatedAsSolid).ShouldBe(1);
    }

    /// <summary>
    /// Whatever has a box is filled over it: a gradient shows its first and its last colour in the plot, the chart,
    /// the boxes of a title and of the legend, a legend's key, a slice, an area and a marker.
    /// </summary>
    /// <param name="element">Which of them.</param>
    [Theory]
    [InlineData("plot")]
    [InlineData("chart")]
    [InlineData("round chart")]
    [InlineData("title")]
    [InlineData("legend")]
    [InlineData("key")]
    [InlineData("slice")]
    [InlineData("point")]
    [InlineData("area")]
    [InlineData("marker")]
    public void Every_element_that_is_filled_takes_a_gradient(string element)
    {
        FillStyle fill = Banded(Down, RedGoldBlue);
        IReadOnlyList<IrOp> ops = Paint(Filled(element, fill));

        // More than the three colours stated: bands of what lies between them, too.
        HashSet<uint> colours = [.. ops.Select(static op => op is IrFillRectOp rect ? rect.Rgba : op is IrFillPathOp path ? path.Rgba : 0u)];
        colours.Count.ShouldBeGreaterThan(8);
        ops.OfType<IrFillPathOp>().Select(static op => op.Rgba).Concat(ops.OfType<IrFillRectOp>().Select(static op => op.Rgba))
            .ShouldContain(static rgba => Math.Abs((int)(rgba >> 24) - FillRed.R) < 25 && ((rgba >> 16) & 0xFF) < 30 && ((rgba >> 8) & 0xFF) < 12);
        Report().Warnings.ShouldNotContain(static warning => warning.Code == ChartWarnings.FillApproximatedAsSolid);
    }

    /// <summary>A picture fills a rectangle, and what is none has its one colour, or none, and says so.</summary>
    [Theory]
    [InlineData("plot", true)]
    [InlineData("chart", true)]
    [InlineData("title", true)]
    [InlineData("legend", true)]
    [InlineData("key", true)]
    [InlineData("point", true)]
    [InlineData("slice", false)]
    [InlineData("area", false)]
    [InlineData("marker", false)]
    [InlineData("round chart", false)]
    public void A_picture_fills_what_is_a_rectangle(string element, bool drawn)
    {
        (Placed(PaintWithPictures(Filled(element, Pictured()))).Count > 0).ShouldBe(drawn);
        Report().Warnings.Any(static warning => warning.Code == ChartWarnings.FillApproximatedAsSolid).ShouldBe(!drawn);
    }

    /// <summary>
    /// A gradient that something shows through has bands that do not lie under each other, each with its own alpha,
    /// and the lines this leaves between them are said.
    /// </summary>
    [Fact]
    public void A_gradient_that_fades_is_drawn_and_its_seams_are_reported()
    {
        (IReadOnlyList<IrOp> ops, IrRect bar) = Bar(Banded(Down, (0.0, FillRed), (1.0, new Rgba(FillRed.Value & 0xFFFF_FF00u))));

        List<IrFillRectOp> bands = [.. ops.OfType<IrFillRectOp>().Where(static op => op.Rgba >> 8 == FillRed.Value >> 8).OrderBy(static op => op.Rect.Y)];
        bands.Count.ShouldBeGreaterThan(20);
        bands.Sum(static band => band.Rect.H).ShouldBe(bar.H, 0.2 * bar.H);
        (bands[0].Rgba & 0xFF).ShouldBeGreaterThan(245u);
        (bands[^1].Rgba & 0xFF).ShouldBeLessThan(20u);
        for (int i = 1; i < bands.Count; i++)
        {
            bands[i].Rect.Y.ShouldBe(bands[i - 1].Rect.Y + bands[i - 1].Rect.H, 1e-6);
            (bands[i].Rgba & 0xFF).ShouldBeLessThan(bands[i - 1].Rgba & 0xFF);
        }

        Report().Warnings.Count(static warning => warning.Code == ChartWarnings.FillApproximatedAsSolid).ShouldBe(1);

        // One colour that something shows through is one band, which has no seams.
        using var other = new ChartRendererTests();
        var faint = new Rgba((FillRed.Value & 0xFFFF_FF00u) | 0x80u);
        (ops, bar) = other.Bar(Banded(Down, (0.0, faint), (1.0, faint)));
        ops.OfType<IrFillRectOp>().Where(op => op.Rgba == faint.Value).ShouldHaveSingleItem().Rect.H.ShouldBe(bar.H, 1e-6);
        other.Report().Warnings.ShouldNotContain(static warning => warning.Code == ChartWarnings.FillApproximatedAsSolid);
    }

    /// <summary>A stop that cannot be read is left out, and that is said.</summary>
    [Fact]
    public void A_gradient_with_a_stop_that_cannot_be_read_is_reported()
    {
        FillStyle fill = Banded(Down, RedGoldBlue);
        (IReadOnlyList<IrOp> ops, IrRect bar) = Bar(fill with { Gradient = fill.Gradient! with { Unread = true } });

        At(ops, bar, 0.5, 0.5).ShouldBeNear(FillGold, 10);
        Report().Warnings.Count(static warning => warning.Code == ChartWarnings.FillApproximatedAsSolid).ShouldBe(1);
    }

    /// <summary>Excel lays a linear gradient again and again where its tile is smaller than the bar; here it is laid once, and said.</summary>
    [Fact]
    public void A_linear_gradient_in_a_smaller_tile_is_laid_once_and_reported()
    {
        (IReadOnlyList<IrOp> ops, IrRect bar) = Bar(Banded(Down, RedGoldBlue, new GradientRectangle(0, 0, 0, 50_000)));

        At(ops, bar, 0.5, 0.25).ShouldBeNear(FillGold, 14);
        At(ops, bar, 0.5, 0.9).ShouldBeNear(FillBlue, 4);
        Report().Warnings.Count(static warning => warning.Code == ChartWarnings.FillApproximatedAsSolid).ShouldBe(1);

        // A larger one is all of it.
        using var other = new ChartRendererTests();
        (ops, bar) = other.Bar(Banded(Down, RedGoldBlue, new GradientRectangle(0, 0, 0, -100_000)));
        At(ops, bar, 0.5, 0.99).ShouldBeNear(FillGold, 14);
        other.Report().Warnings.ShouldNotContain(static warning => warning.Code == ChartWarnings.FillApproximatedAsSolid);
    }

    /// <summary>
    /// The gradients of one chart share what bands there are, and the charts of one document what it has: a chart of
    /// thousands of bars has coarser ones, and says so, and its file does not grow with bars times colours.
    /// </summary>
    [Fact]
    public void Thousands_of_gradients_share_their_bands()
    {
        ChartSpace chart = Many(4000, Banded(Down, RedGoldBlue));
        IReadOnlyList<IrOp> ops = Paint(chart);

        ops.Count.ShouldBeLessThan(ChartFillBudget.ChartBands + 10_000);
        ops.OfType<IrFillRectOp>().Count().ShouldBeGreaterThan(ChartFillBudget.ChartBands / 2);
        Report().Warnings.Count(static warning => warning.Code == ChartWarnings.FillApproximatedAsSolid).ShouldBe(1);

        // Once what the document has is used up, a bar has one band.
        ChartRenderContext context = Context();
        context.Fills.Bands.Take(int.MaxValue);
        ChartPlan last = ChartRenderer.Plan(OneBar(Banded(Down, RedGoldBlue), 10.0, invert: false), new IrRect(10.0, 20.0, 360.0, 240.0), context, ReportLocation.ForObject("Sheet1", "Chart 2"))
            .ShouldNotBeNull();
        IReadOnlyList<IrOp> one = last.Paint(new ChartFrameTransform(0.0, 0.0, 1.0), new IrRect(0, 0, 400, 300));
        one.OfType<IrFillRectOp>().Count(static op => op.Rgba == FillGold.Value).ShouldBe(1);
    }

    /// <summary>
    /// What a chart takes is no longer there for the next one of its document; and an area of tens of thousands of
    /// corners, each of which is written once for every band, has fewer bands.
    /// </summary>
    [Fact]
    public void What_a_chart_takes_is_gone_for_the_next_one()
    {
        ChartRenderContext context = Context() with { Pictures = static _ => new ChartImage(24.0, 12.0, static place => [new IrImageOp(1, place)]) };
        IReadOnlyList<IrOp> Ops(ChartSpace chart) => ChartRenderer
            .Plan(chart, new IrRect(10.0, 20.0, 360.0, 240.0), context, ReportLocation.ForObject("Sheet1", "Chart 1"))
            .ShouldNotBeNull()
            .Paint(new ChartFrameTransform(0.0, 0.0, 1.0), new IrRect(0.0, 0.0, 400.0, 300.0));

        ChartFillBudget rest = context.Fills;
        (int bands, int work, int pictures) = (rest.Bands.Share(int.MaxValue, 1), rest.Work.Share(int.MaxValue, 1), rest.Pictures.Share(int.MaxValue, 1));
        int drawn = Ops(OneBar(Banded(Down, RedGoldBlue), 10.0, invert: false)).OfType<IrFillRectOp>().Count();
        (bands - rest.Bands.Share(int.MaxValue, 1)).ShouldBeInRange(drawn - 2, drawn);
        rest.Work.Share(int.MaxValue, 1).ShouldBeLessThan(work);

        int placed = Placed(Ops(OneBar(Pictured(static picture => picture with { Format = "stackScale" }), 10.0, invert: false))).Count;
        rest.Pictures.Share(int.MaxValue, 1).ShouldBe(pictures - placed);

        double[] many = [.. Enumerable.Range(0, 60_000).Select(static at => 10.0 + (at * 7919 % 97))];
        Ops(Chart(AreaPlot(Series(0, "many", many) with { Fill = Banded(Down, RedGoldBlue) }), Axes()))
            .OfType<IrFillPathOp>()
            .Sum(static op => op.Path.Count)
            .ShouldBeLessThan(ChartFillBudget.ChartWork / 10);
    }

    /// <summary>A picture that would be repeated without end lies in the bar once.</summary>
    [Fact]
    public void Pictures_without_end_are_one()
    {
        FillStyle dust = Pictured(static picture => picture with { Tile = new ChartPictureTile(0.0, 0.0, 0.00001, 0.00001, null) });
        (IReadOnlyList<IrOp> ops, IrRect bar) = Bar(dust);

        Placed(ops).ShouldHaveSingleItem().ShouldBe(bar);
        Report().Warnings.Count(static warning => warning.Code == ChartWarnings.FillApproximatedAsSolid).ShouldBe(1);

        // The numbers of a broken file: none of them ends the run.
        foreach (ChartPictureTile odd in (ChartPictureTile[])
            [
                new(0.0, 0.0, 0.0, 1.0, null), new(0.0, 0.0, -1.0, 1.0, "ctr"), new(1e300, -1e300, 1.0, 1.0, "br"), new(0.0, 0.0, 1e9, 1e9, "ctr"),
            ])
        {
            using var other = new ChartRendererTests();
            (ops, _) = other.Bar(Pictured(picture => picture with { Tile = odd }));
            Placed(ops).Count.ShouldBeInRange(1, ChartFillBudget.ChartPictures);
            Placed(ops).ShouldAllBe(static one => double.IsFinite(one.X) && double.IsFinite(one.Y) && double.IsFinite(one.W) && double.IsFinite(one.H));
        }
    }

    /// <summary>One bar with a fill on the page, and the bar's rectangle.</summary>
    private (IReadOnlyList<IrOp> Ops, IrRect Bar) Bar(
        FillStyle fill,
        double value = 10.0,
        bool invert = false,
        BarDirection direction = BarDirection.Column,
        double scale = 1.0,
        bool turned = false)
    {
        // The same chart in one colour says where the bar lies.
        using var other = new ChartRendererTests();
        var one = Rgba.FromRgb(1, 2, 3);
        IrRect bar = other.PaintWithPictures(OneBar(Solid(one), value, invert: false, direction, turned), scale)
            .OfType<IrFillRectOp>()
            .Single(op => op.Rgba == one.Value)
            .Rect;

        return (PaintWithPictures(OneBar(fill, value, invert, direction, turned), scale), bar);
    }

    /// <summary>A chart of one bar over white, on an axis from 0 to its value.</summary>
    private static ChartSpace OneBar(FillStyle fill, double value, bool invert, BarDirection direction = BarDirection.Column, bool turned = false) =>
        Chart(
            ColumnPlot() with { BarDir = direction, Series = [Series(0, "only", [value]) with { Fill = fill, InvertIfNegative = invert }] },
            [
                Axes()[0] with { Position = direction is BarDirection.Bar ? AxisPosition.Left : AxisPosition.Bottom },
                Axes()[1] with
                {
                    Position = direction is BarDirection.Bar ? AxisPosition.Bottom : AxisPosition.Left,
                    Scaling = new AxisScaling(Math.Min(0.0, value), Math.Max(0.0, value), null, turned),
                    MajorGridlines = false,
                },
            ]) with
        { AreaFill = Solid(Rgba.White) };

    /// <summary>A chart of many bars of one fill.</summary>
    private static ChartSpace Many(int count, FillStyle fill) => Chart(
        ColumnPlot() with { Series = [Series(0, "many", [.. Enumerable.Repeat(10.0, count)]) with { Fill = fill }] },
        Axes());

    /// <summary>A chart one element of which has the fill.</summary>
    private static ChartSpace Filled(string element, FillStyle fill)
    {
        ChartSpace bars = Chart(ColumnPlot(), Axes()) with { AreaFill = Solid(Rgba.White) };
        ChartSeries filled = Series(0, "first", [10.0, 20.0, 30.0]) with { Fill = fill };
        return element switch
        {
            "plot" => bars with { PlotArea = bars.PlotArea with { Fill = fill } },
            "chart" => bars with { AreaFill = fill },
            "round chart" => bars with { AreaFill = fill, RoundedCorners = true },
            "title" => bars with { Title = StyledTitle("Title") with { Fill = fill }, AutoTitleDeleted = false },
            "legend" => bars with { Legend = RightLegend() with { Fill = fill } },
            // The bars themselves have no room on the axis: what is left of the fill is the key.
            "key" => Chart(
                ColumnPlot() with { Series = [filled] },
                [Axes()[0], Axes()[1] with { Scaling = new AxisScaling(100.0, 200.0, null, false) }]) with
            {
                Legend = RightLegend(),
            },
            "slice" => Chart(PiePlot(PieSeries(0, "share", [1.0, 2.0]) with { Points = [new DataPoint(1, fill, null, null, null)] })),
            "point" => Chart(
                ColumnPlot() with { Series = [Series(0, "first", [10.0, 20.0]) with { Points = [new DataPoint(1, fill, null, null, null)] }] },
                Axes()),
            "area" => Chart(AreaPlot(filled), Axes()),
            "marker" => Chart(LinePlot(Line(0, "first", [10.0, 20.0], new Marker("square", 40, fill, null))), Axes()),
            _ => throw new ArgumentOutOfRangeException(nameof(element), element, null),
        };
    }

    private static FillStyle Banded(GradientShading? shading, params (double Position, Rgba Colour)[] stops) =>
        Banded(shading, stops, tile: null);

    private static FillStyle Banded(GradientShading? shading, (double Position, Rgba Colour)[] stops, GradientRectangle? tile) =>
        new(FillKind.Gradient, null, stops[0].Colour, false, false)
        {
            Gradient = new ChartGradient([.. stops.Select(static stop => new GradientStop(stop.Position, stop.Colour))], shading, tile),
        };

    private static FillStyle Hatched(string preset, Rgba front, Rgba back) =>
        new(FillKind.Pattern, null, front, false, false) { Hatch = new ChartHatch(preset, front, back) };

    private static FillStyle Pictured(Func<ChartPicture, ChartPicture>? change = null)
    {
        var picture = new ChartPicture("xl/media/image1.png", null, null, null, null, OtherEffects: false);
        return new FillStyle(FillKind.Picture, null, null, false, false) { Picture = change?.Invoke(picture) ?? picture };
    }

    /// <summary>Paints with a caller that has the one picture, 24 × 12 pt, whose place on the page is an op of its own.</summary>
    private IReadOnlyList<IrOp> PaintWithPictures(ChartSpace chart, double scale = 1.0) => ChartRenderer.Plan(
            chart,
            new IrRect(10.0, 20.0, 360.0, 240.0),
            Context() with { Pictures = static _ => new ChartImage(24.0, 12.0, static place => [new IrImageOp(1, place)]) },
            ReportLocation.ForObject("Sheet1", "Chart 1"))
        .ShouldNotBeNull()
        .Paint(new ChartFrameTransform(0.0, 0.0, scale), new IrRect(0.0, 0.0, 400.0, 300.0));

    private static List<IrRect> Placed(IReadOnlyList<IrOp> ops) => [.. ops.OfType<IrImageOp>().Select(static op => op.Rect)];

    /// <summary>The colour a place of a rectangle has on the page: that of the last op over it.</summary>
    private static Rgba At(IReadOnlyList<IrOp> ops, IrRect box, double across, double down)
    {
        (double x, double y) = (box.X + (across * box.W), box.Y + (down * box.H));
        IrOp? top = ops.LastOrDefault(op => op switch
        {
            IrFillRectOp { Rect: var rect } => x >= rect.X && x < rect.X + rect.W && y >= rect.Y && y < rect.Y + rect.H,
            IrFillPathOp path => Winding(path.Path, x, y) != 0,
            _ => false,
        });

        return new Rgba(top switch
        {
            IrFillRectOp rect => rect.Rgba,
            IrFillPathOp path => path.Rgba,
            _ => throw new InvalidOperationException($"nothing is painted at {across}, {down}"),
        });

        // Of the straight sides alone, which is what a band has.
        static int Winding(IReadOnlyList<IrPathSeg> path, double x, double y)
        {
            int winding = 0;
            (double startX, double startY, double fromX, double fromY) = (0.0, 0.0, 0.0, 0.0);
            foreach (IrPathSeg segment in path)
            {
                (double toX, double toY) = segment.Cmd == 'Z' ? (startX, startY) : (segment.Args[^2], segment.Args[^1]);
                if (segment.Cmd == 'M')
                {
                    (startX, startY) = (toX, toY);
                }
                else if ((fromY > y) != (toY > y) && x < fromX + ((y - fromY) / (toY - fromY) * (toX - fromX)))
                {
                    winding += toY > fromY ? 1 : -1;
                }

                (fromX, fromY) = (toX, toY);
            }

            return winding;
        }
    }

    private static Rgba Between(Rgba one, Rgba other) =>
        Rgba.FromRgb((byte)((one.R + other.R) / 2), (byte)((one.G + other.G) / 2), (byte)((one.B + other.B) / 2));
}

/// <summary>Two colours that are the same but for a band's own step.</summary>
internal static class ColourAssertions
{
    internal static void ShouldBeNear(this Rgba colour, Rgba expected, int by) =>
        new[] { Math.Abs(colour.R - expected.R), Math.Abs(colour.G - expected.G), Math.Abs(colour.B - expected.B) }
            .Max()
            .ShouldBeLessThanOrEqualTo(by, $"{colour} beside {expected}");
}
