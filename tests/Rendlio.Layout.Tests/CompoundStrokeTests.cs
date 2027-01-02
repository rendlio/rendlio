using System.Collections.Immutable;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-19 §5's lines of several strips: how wide each is, on which side the thick one lies, and what becomes of them at a
/// corner, at an end and in a dash. Excel's pages of them are <c>LAY/shape-relief</c>'s.
/// </summary>
public sealed class CompoundStrokeTests
{
    /// <summary>Counted from the left edge of the line, seen along its way: above one that runs to the right.</summary>
    /// <param name="compound">The <c>@cmpd</c>.</param>
    /// <param name="edges">Where the strips of a line thirty units wide begin and end.</param>
    [Theory]
    [InlineData(LineCompound.DoubleLine, new[] { 0.0, 10.0, 20.0, 30.0 })]
    [InlineData(LineCompound.ThickThin, new[] { 0.0, 18.0, 24.0, 30.0 })]
    [InlineData(LineCompound.ThinThick, new[] { 0.0, 6.0, 12.0, 30.0 })]
    [InlineData(LineCompound.Triple, new[] { 0.0, 5.0, 10.0, 20.0, 25.0, 30.0 })]
    public void A_line_has_the_strips_its_kind_states(LineCompound compound, double[] edges)
    {
        (double X, double Y)[][] strips = Strips(compound, 30.0, [(10.0, 100.0), (60.0, 100.0)]);

        strips.Length.ShouldBe(edges.Length / 2);
        strips.SelectMany(static strip => strip.Select(static corner => Math.Round(corner.Y - 85.0, 6)).Distinct().Order())
            .ShouldBe(edges);
        strips.SelectMany(static strip => strip.Select(static corner => corner.X)).Distinct().Order().ShouldBe([10.0, 60.0]);

        // The other way along, the thick one of the two lies below.
        Strips(compound, 30.0, [(60.0, 100.0), (10.0, 100.0)])
            .SelectMany(static strip => strip.Select(static corner => Math.Round(115.0 - corner.Y, 6)).Distinct().Order())
            .ShouldBe(edges);
    }

    [Fact]
    public void A_single_line_has_no_strips()
    {
        StrokeBand.Of(LineCompound.SingleLine).ShouldBeEmpty();
        StrokeBand.Of(null).ShouldBeEmpty();
        Strips(LineCompound.DoubleLine, 4.0, [(10.0, 10.0), (10.0, 10.0)]).ShouldBeEmpty();
    }

    /// <summary>A line of no width prints as the thinnest there is, and that one has no strips (measured on 1 January 2027).</summary>
    [Fact]
    public void A_line_without_a_width_has_no_strips()
    {
        Bands(25_400).ShouldBe(StrokeBand.Of(LineCompound.DoubleLine));
        Bands(0).ShouldBeEmpty();

        static ImmutableArray<StrokeBand> Bands(int width) => PaintedShape.Painted(
                ShapeEffects.None,
                change: content => content with { Line = content.Line! with { Width = width, Compound = LineCompound.DoubleLine } })
            .OfType<ShapeStrokeOp>().ShouldHaveSingleItem().Style.Bands;
    }

    /// <summary>
    /// On the inner side of a round corner the strips meet in one point down to 39 degrees between the two sides, and run
    /// past each other in a sharper one; those of a cut corner always do. On the outer side a corner that asks for a point
    /// has one down to 14.4 degrees. All four were measured on either side of the limit.
    /// </summary>
    /// <param name="join">What the line states of its corners.</param>
    /// <param name="degrees">The angle between the two sides.</param>
    /// <param name="inner">How many points the corner has on its inner side.</param>
    /// <param name="outer">How many on its outer side, or 0 where that is an arc.</param>
    [Theory]
    [InlineData(IrLineJoin.Round, 42.0, 1, 0)]
    [InlineData(IrLineJoin.Round, 36.0, 2, 0)]
    [InlineData(IrLineJoin.Bevel, 42.0, 2, 2)]
    [InlineData(IrLineJoin.Bevel, 120.0, 2, 2)]
    [InlineData(IrLineJoin.Miter, 42.0, 1, 1)]
    [InlineData(IrLineJoin.Miter, 16.0, 1, 1)]
    [InlineData(IrLineJoin.Miter, 13.0, 2, 2)]
    public void Strips_meet_at_a_corner_or_run_past_each_other(IrLineJoin join, double degrees, int inner, int outer)
    {
        // To a corner and back beside where it came from: the way turns to the right, and the left is outside.
        double turn = degrees * Math.PI / 180.0;
        (double X, double Y)[] way = [(0.0, 0.0), (100.0, 0.0), (100.0 - (100.0 * Math.Cos(turn)), 100.0 * Math.Sin(turn))];
        (double X, double Y)[][] strips = Strips(LineCompound.DoubleLine, 6.0, way, join);

        // A strip is its left edge forwards and its right one back, each with the two ends and the corner.
        int onTheLeft = strips[0].Length - 4 - inner;
        strips.Length.ShouldBe(2);
        if (outer == 0)
        {
            strips[0].Length.ShouldBeGreaterThan(12, "the outer edges of both strips are arcs about the corner");
            strips[0].Count(corner => Math.Abs(Distance(corner, way[1]) - 3.0) < 1e-6).ShouldBeGreaterThan(4);
            strips[1].Length.ShouldBe(4 + (2 * inner), "both edges of the other strip lie on the inner side");
        }
        else
        {
            onTheLeft.ShouldBe((2 * outer) - inner);
            strips[1].Length.ShouldBe(4 + (2 * inner));
        }
    }

    /// <summary>A dash is cut out of the whole line and then divided, so that its strips begin and end together.</summary>
    [Fact]
    public void The_strips_of_a_dash_begin_and_end_together()
    {
        (double X, double Y)[][] strips = Strips(LineCompound.DoubleLine, 3.0, [(0.0, 50.0), (40.0, 50.0)], dash: [10.0, 20.0]);

        strips.Select(static strip => (strip.Min(static corner => corner.X), strip.Max(static corner => corner.X)))
            .ShouldBe([(0.0, 10.0), (0.0, 10.0), (30.0, 40.0), (30.0, 40.0)]);
    }

    /// <summary>A round end is one half disc over all the strips; a square one makes each of them longer.</summary>
    [Fact]
    public void An_end_is_one_for_all_strips()
    {
        (double X, double Y)[][] round = Strips(LineCompound.Triple, 6.0, [(0.0, 50.0), (40.0, 50.0)], cap: IrLineCap.Round);
        round.Length.ShouldBe(5);
        round[3].ShouldAllBe(static corner => Math.Abs(corner.X - 40.0) < 3.0 + 1e-6);
        round[3].Concat(round[4]).Select(static corner => Distance(corner, (corner.X > 20.0 ? 40.0 : 0.0, 50.0)))
            .ShouldAllBe(static away => Math.Abs(away - 3.0) < 1e-6);
        round[3].Concat(round[4]).Max(static corner => corner.X).ShouldBe(43.0, 1e-6);
        round[3].Concat(round[4]).Min(static corner => corner.X).ShouldBe(-3.0, 1e-6);

        (double X, double Y)[][] square = Strips(LineCompound.Triple, 6.0, [(0.0, 50.0), (40.0, 50.0)], cap: IrLineCap.Square);
        square.Length.ShouldBe(3);
        square.ShouldAllBe(static strip => strip.Min(static corner => corner.X) == -3.0 && strip.Max(static corner => corner.X) == 43.0);
    }

    /// <summary>A closed line has an outer and an inner run for each strip, which turn opposite ways round.</summary>
    [Fact]
    public void A_closed_line_is_rings()
    {
        (double X, double Y)[][] rings = Strips(LineCompound.ThinThick, 10.0, [(10.0, 10.0), (60.0, 10.0), (60.0, 40.0), (10.0, 40.0)], IrLineJoin.Miter, closes: true);

        rings.Length.ShouldBe(4);
        rings.Select(static ring => ring.Min(static corner => corner.X)).ShouldBe([5.0, 7.0, 9.0, 15.0], 1e-6);
        rings.Select(static ring => Math.Sign(Area(ring))).ShouldBe([1, -1, 1, -1]);

        static double Area((double X, double Y)[] ring) =>
            ring.Zip(ring.Skip(1).Append(ring[0]), static (one, other) => (one.X * other.Y) - (one.Y * other.X)).Sum();
    }

    /// <summary>
    /// A line that goes over many pages is made anew for each of them, out of the parts that it shows: every place of the page
    /// has the ink that the whole line has there, whatever the line's corners, ends and dashes.
    /// </summary>
    /// <param name="join">What the line states of its corners.</param>
    /// <param name="cap">What it states of its ends.</param>
    /// <param name="closes">Whether it is closed.</param>
    /// <param name="dash">Its dashes, or null.</param>
    [Theory]
    [InlineData(IrLineJoin.Round, IrLineCap.Butt, true, null)]
    [InlineData(IrLineJoin.Miter, IrLineCap.Butt, true, null)]
    [InlineData(IrLineJoin.Bevel, IrLineCap.Round, false, null)]
    [InlineData(IrLineJoin.Miter, IrLineCap.Square, false, new[] { 60.0, 25.0 })]
    [InlineData(IrLineJoin.Round, IrLineCap.Round, true, new[] { 90.0, 31.0, 0.0 })]
    public void A_page_has_the_strips_of_its_own_part(IrLineJoin join, IrLineCap cap, bool closes, double[]? dash)
    {
        // A star of fourteen points round a wide middle: long sides, sharp corners and sides far from each other.
        (double X, double Y)[] star =
        [
            .. Enumerable.Range(0, 28).Select(static at => (
                1000.0 + ((at % 2 == 0 ? 980.0 : 300.0) * Math.Cos(at * Math.PI / 14.0)),
                1000.0 + ((at % 2 == 0 ? 980.0 : 300.0) * Math.Sin(at * Math.PI / 14.0)))),
        ];
        (double X, double Y)[][] whole = Strips(LineCompound.ThickThin, 12.0, star, join, cap, dash, closes);

        int inked = 0;
        foreach (IrRect page in new IrRect[] { new(0.0, 940.0, 120.0, 120.0), new(1240.0, 940.0, 90.0, 190.0), new(1900.0, 980.0, 90.0, 40.0), new(700.0, 300.0, 200.0, 200.0), new(980.0, 980.0, 40.0, 40.0) })
        {
            (double X, double Y)[][] part = Strips(LineCompound.ThickThin, 12.0, star, join, cap, dash, closes, page);

            part.Sum(static strip => strip.Length).ShouldBeLessThan(whole.Sum(static strip => strip.Length));
            for (double x = page.X + 0.37; x < page.X + page.W; x += 3.7)
            {
                for (double y = page.Y + 0.41; y < page.Y + page.H; y += 3.7)
                {
                    bool covered = Covers(whole, x, y);
                    Covers(part, x, y).ShouldBe(covered, $"at {x}, {y}");
                    inked += covered ? 1 : 0;
                }
            }
        }

        inked.ShouldBeGreaterThan(250);
    }

    /// <summary>
    /// A shape can be as wide as a file likes, and its line have more dashes than memory holds: a page makes those it shows,
    /// where they stand when all are made.
    /// </summary>
    [Fact]
    public void A_page_makes_the_dashes_it_shows_and_no_others()
    {
        (double X, double Y)[][] strips = Strips(
            LineCompound.DoubleLine, 3.0, [(0.0, 50.0), (3e9, 50.0)], dash: [10.0, 20.0], within: new IrRect(1_200_000_000.0, 0.0, 600.0, 800.0));

        strips.Length.ShouldBeInRange(40, 46);
        strips.ShouldAllBe(static strip => strip.Min(static corner => corner.X) % 30.0 == 0.0);
        Strips(LineCompound.DoubleLine, 3.0, [(0.0, 50.0), (3e9, 50.0)], dash: [10.0, 20.0], within: new IrRect(0.0, 400.0, 600.0, 800.0)).ShouldBeEmpty();
    }

    /// <summary>
    /// What a line counts: its corners and its dashes on every page that cuts out strips of it, here two corners and a dash and a gap
    /// of five points each. A side that runs over ten pages has on each of them no more dashes than fit across it.
    /// </summary>
    /// <param name="from">Where the line begins; it runs to the right.</param>
    /// <param name="length">How long it is.</param>
    /// <param name="pages">How many pages of 100 by 100 points show the sheet, or none where nobody counts them.</param>
    /// <param name="repeated">Whether all of them show the same part, or one lies beside the other.</param>
    /// <param name="moved">How far to the right the line is drawn.</param>
    /// <param name="pieces">What it counts.</param>
    [Theory]
    [InlineData(10.0, 50.0, 0, true, 0.0, 7.0)]
    [InlineData(10.0, 50.0, 1, true, 0.0, 7.0)]
    [InlineData(10.0, 50.0, 10, true, 0.0, 61.0)]
    [InlineData(10.0, 50.0, 10, false, 0.0, 7.0)]
    [InlineData(0.0, 1_000.0, 10, false, 0.0, 237.0)]
    [InlineData(107.9, 50.0, 10, true, 0.0, 61.0)]
    [InlineData(108.1, 50.0, 10, true, 0.0, 7.0)]
    [InlineData(10.0, 50.0, 10, true, 300.0, 7.0)]
    [InlineData(-290.0, 50.0, 10, true, 300.0, 61.0)]
    public void A_line_counts_its_corners_and_dashes_on_every_page(double from, double length, int pages, bool repeated, double moved, double pieces)
    {
        SheetWindows? windows = pages == 0 ? null
            : new SheetWindows([.. Enumerable.Range(0, pages).Select(page => new IrRect(repeated ? 0.0 : page * 100.0, 0.0, 100.0, 100.0))]);
        ImmutableArray<IrPathSeg> line = [new IrPathSeg('M', [from, 50.0]), new IrPathSeg('L', [from + length, 50.0])];

        StrokeOutline.Pieces(line, [5.0, 5.0], windows, widthPt: 2.0, (moved, 0.0)).ShouldBe(pieces, 1e-6);
    }

    /// <summary>
    /// The strips of a compound line are cut out anew for every page, and a shadow without a blur has them where it is moved to: so a
    /// small shape with many dashes can ask for more than memory holds where many pages repeat it. It has a single line then.
    /// </summary>
    /// <param name="pages">How many pages show the shape.</param>
    /// <param name="thrown">How many show the place that its shadow is moved to, or none where it has no shadow.</param>
    /// <param name="blur">The shadow's blur, in EMU.</param>
    /// <param name="stripped">Whether the line has its strips.</param>
    [Theory]
    [InlineData(20, 0, 0, true)]
    [InlineData(50, 0, 0, false)]
    [InlineData(1, 20, 0, true)]
    [InlineData(1, 50, 0, false)]
    [InlineData(1, 50, 12_700, true)]
    public void Strips_count_on_every_page_that_repeats_them(int pages, int thrown, int blur, bool stripped)
    {
        // Three thousand dashes around a shape at (10, 20), and its shadow a thousand points to the right.
        IrRect[] windows =
        [
            .. Enumerable.Repeat(new IrRect(0.0, 0.0, 500.0, 500.0), pages),
            .. Enumerable.Repeat(new IrRect(1_000.0, 0.0, 500.0, 500.0), thrown),
        ];
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        ShapePaintOp[] painted = PaintedShape.Painted(
            thrown == 0 ? ShapeEffects.None : ShapeEffects.None with { Shadow = new ShapeShadow(ShapeColor.Of(Rgba.Black), blur, 1_000 * 12_700L, 0) },
            lined: false,
            content => content with
            {
                Fill = Model.ShapeFill.Nothing,
                Line = Model.ShapeLine.Empty with { Width = 635, Fill = PaintedShape.Blue, Compound = LineCompound.DoubleLine, Dash = new LineDash.Preset("sysDot") },
            },
            TestPictures.None with { Windows = new Lazy<SheetWindows>(() => new SheetWindows(windows)) },
            reports: report);

        painted.OfType<ShapeStrokeOp>().ShouldNotBeEmpty();
        painted.OfType<ShapeStrokeOp>().ShouldAllBe(stroke => stroke.Style.Bands.IsEmpty != stripped && !stroke.Style.DashPt.IsEmpty);
        LayoutReport.Seal(report).Warnings.Count(static warning => warning.Code == ShapeWarnings.LineApproximated).ShouldBe(stripped ? 0 : 1);
    }

    /// <summary>Whether a place is inside under the nonzero rule.</summary>
    private static bool Covers((double X, double Y)[][] runs, double x, double y)
    {
        int turns = 0;
        foreach ((double X, double Y)[] run in runs)
        {
            for (int at = 0; at < run.Length; at++)
            {
                (double X, double Y) one = run[at];
                (double X, double Y) other = run[(at + 1) % run.Length];
                if (one.Y <= y == other.Y > y && one.X + ((y - one.Y) * (other.X - one.X) / (other.Y - one.Y)) > x)
                {
                    turns += other.Y > one.Y ? 1 : -1;
                }
            }
        }

        return turns != 0;
    }

    private static double Distance((double X, double Y) one, (double X, double Y) other) =>
        Math.Sqrt(((one.X - other.X) * (one.X - other.X)) + ((one.Y - other.Y) * (one.Y - other.Y)));

    private static (double X, double Y)[][] Strips(
        LineCompound compound,
        double width,
        (double X, double Y)[] corners,
        IrLineJoin join = IrLineJoin.Round,
        IrLineCap cap = IrLineCap.Butt,
        double[]? dash = null,
        bool closes = false,
        IrRect? within = null)
    {
        IrPathSeg[] path =
        [
            .. corners.Select(static (corner, at) => new IrPathSeg(at == 0 ? 'M' : 'L', [corner.X, corner.Y])),
            .. closes ? [new IrPathSeg('Z', [])] : Array.Empty<IrPathSeg>(),
        ];
        ImmutableArray<IrPathSeg> strips = StrokeOutline.Strips(new IrStrokePathOp(path, 0xFFu, width, dash, cap, join), StrokeBand.Of(compound), within);

        List<List<(double X, double Y)>> runs = [];
        foreach (IrPathSeg segment in strips)
        {
            if (segment.Cmd == 'M')
            {
                runs.Add([]);
            }

            if (segment.Args.Length == 2)
            {
                runs[^1].Add((segment.Args[0], segment.Args[1]));
            }
        }

        return [.. runs.Select(static run => run.ToArray())];
    }
}
