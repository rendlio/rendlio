using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="BorderStroke"/> against the numbers read off Excel's own PDF (FS-03 §9.2,
/// <c>tools/oracle-probe/fs03-borders.py</c>, sheets <c>S100</c> to <c>S10</c> and <c>Phase</c>).
/// </summary>
public sealed class BorderStrokeTests
{
    private const uint Ink = 0x112233FF;

    /// <summary>
    /// The width of a thin, a medium and a thick line, and the distance between the two of a double one, in
    /// points at a print scale. The lines of <c>double</c> are as wide as a thin one.
    /// </summary>
    [Theory]
    [InlineData(200, 1.92, 3.84, 5.76, 3.84)]
    [InlineData(150, 1.44, 2.88, 4.32, 2.88)]
    [InlineData(100, 0.96, 1.92, 2.88, 1.92)]
    [InlineData(90, 0.84, 1.68, 2.64, 1.80)]
    [InlineData(75, 0.72, 1.44, 2.16, 1.44)]
    [InlineData(60, 0.60, 1.20, 1.68, 1.08)]
    [InlineData(50, 0.48, 0.96, 1.44, 0.96)]
    [InlineData(30, 0.24, 0.60, 0.84, 0.60)]
    [InlineData(10, 0.12, 0.24, 0.24, 0.12)]
    public void The_lines_are_as_wide_as_Excels_at_every_print_scale(
        int percent, double thin, double medium, double thick, double apart)
    {
        foreach (BorderStyle style in Enum.GetValues<BorderStyle>().Where(static style => style != BorderStyle.None))
        {
            var stroke = BorderStroke.Of(style, percent / 100.0);
            stroke.LinePt.ShouldBe(
                (style, BorderPrecedence.WeightPx(style)) switch
                {
                    (BorderStyle.Hair, _) => 0.12,
                    (BorderStyle.Double, _) or (_, 1) => thin,
                    (_, 2) => medium,
                    _ => thick,
                },
                tolerance: 1e-9,
                style.ToString());
            stroke.IsDouble.ShouldBe(style == BorderStyle.Double);
            (2.0 * stroke.OffsetPt).ShouldBe(stroke.IsDouble ? apart : 0.0, tolerance: 1e-9, style.ToString());
        }
    }

    /// <summary>
    /// A side that leans, read off sheet <c>Leaning</c> of <c>tools/oracle-probe/fs03-turned-text.py</c>: its width, the
    /// distance between the lines of <c>double</c>, and its dashes for a side that is twice as long as its row is high.
    /// </summary>
    [Theory]
    [InlineData(BorderStyle.Hair, 60, 0.12, 0.0, new double[0])]
    [InlineData(BorderStyle.Thin, 60, 0.96, 0.0, new double[0])]
    [InlineData(BorderStyle.Thin, 200, 1.92, 0.0, new double[0])]
    [InlineData(BorderStyle.Medium, 60, 0.96, 0.0, new double[0])]
    [InlineData(BorderStyle.Medium, 100, 1.92, 0.0, new double[0])]
    [InlineData(BorderStyle.Thick, 60, 1.92, 0.0, new double[0])]
    [InlineData(BorderStyle.Double, 60, 0.96, 1.92, new double[0])]
    [InlineData(BorderStyle.Double, 149, 0.96, 1.92, new double[0])]
    [InlineData(BorderStyle.Double, 200, 1.92, 1.92, new double[0])]
    [InlineData(BorderStyle.Dotted, 60, 0.96, 0.0, new[] { 1.2, 1.2 })]
    [InlineData(BorderStyle.Dotted, 200, 1.92, 0.0, new[] { 3.84, 3.84 })]
    [InlineData(BorderStyle.Dashed, 60, 0.96, 0.0, new[] { 1.68, 0.6 })]
    [InlineData(BorderStyle.Dashed, 200, 1.92, 0.0, new[] { 5.76, 1.92 })]
    [InlineData(BorderStyle.MediumDashed, 60, 1.2, 0.0, new[] { 10.32, 3.6 })]
    public void A_side_that_leans_is_drawn_otherwise_than_an_upright_one(
        BorderStyle style, int percent, double width, double apart, double[] dash)
    {
        ArgumentNullException.ThrowIfNull(dash);
        var stroke = BorderStroke.Leaning(style, percent / 100.0, stretch: 2.0);
        stroke.LinePt.ShouldBe(width, tolerance: 1e-9);
        (2.0 * stroke.OffsetPt).ShouldBe(apart, tolerance: 1e-9);

        List<IrOp> ops = [];
        var track = BorderTrack.Between(0.0, 0.0, 100.0, 0.0, out double length);
        stroke.Draw(ops, track, _ => (0.0, length), Ink);
        ops.Count.ShouldBe(apart > 0.0 ? 2 : 1);
        IReadOnlyList<double> drawn = ops[0].ShouldBeOfType<IrLineOp>().Dash ?? [];
        drawn.Count.ShouldBe(dash.Length);
        drawn.Zip(dash).ShouldAllBe(static pair => Math.Abs(pair.First - pair.Second) < 1e-9);
    }

    /// <summary>
    /// A side that leans on a page that is printed small: where the scale leaves less than half of its weight, Excel draws it
    /// with its thinnest pen, as a hair line.
    /// </summary>
    /// <remarks>Measured 2027-01-01, build 16.0.20625: all styles at 45 degrees and 29 scales from 10 to 200 %.</remarks>
    [Theory]
    [InlineData(BorderStyle.Thin, 50, 0.96)]
    [InlineData(BorderStyle.Thin, 49, 0.12)]
    [InlineData(BorderStyle.Thin, 10, 0.12)]
    [InlineData(BorderStyle.Medium, 25, 0.96)]
    [InlineData(BorderStyle.Medium, 24, 0.12)]
    [InlineData(BorderStyle.Thick, 20, 0.96)]
    [InlineData(BorderStyle.Thick, 15, 0.12)]
    [InlineData(BorderStyle.Double, 50, 0.96)]
    [InlineData(BorderStyle.Double, 49, 0.12)]
    [InlineData(BorderStyle.Dotted, 49, 0.12)]
    [InlineData(BorderStyle.Dashed, 49, 0.12)]
    public void A_side_that_leans_is_as_thin_as_a_hair_on_a_page_that_is_printed_small(BorderStyle style, int percent, double width) =>
        BorderStroke.Leaning(style, percent / 100.0, stretch: 2.0).LinePt.ShouldBe(width, tolerance: 1e-9);

    /// <summary>Dash, gap, dash, gap … in points, and where on the page the first dash begins.</summary>
    [Theory]
    [InlineData(BorderStyle.Dotted, 100, 0.0, new[] { 0.48, 0.48 })]
    [InlineData(BorderStyle.Dotted, 150, 0.0, new[] { 1.44, 1.44 })]
    [InlineData(BorderStyle.Dotted, 60, 0.0, new[] { 0.60, 0.60 })]
    [InlineData(BorderStyle.Dashed, 100, 0.48, new[] { 2.88, 0.96 })]
    [InlineData(BorderStyle.Dashed, 90, 0.0, new[] { 2.64, 0.84 })]
    [InlineData(BorderStyle.Dashed, 30, 0.0, new[] { 0.84, 0.36 })]
    [InlineData(BorderStyle.MediumDashed, 100, 0.0, new[] { 8.64, 2.88 })]
    [InlineData(BorderStyle.MediumDashed, 90, 0.0, new[] { 7.80, 2.52 })]
    [InlineData(BorderStyle.MediumDashed, 60, 0.0, new[] { 5.16, 1.80 })]
    [InlineData(BorderStyle.DashDot, 100, 0.0, new[] { 8.64, 2.88, 2.88, 2.88 })]
    [InlineData(BorderStyle.DashDot, 60, 0.0, new[] { 5.16, 1.68, 1.68, 1.68 })]
    [InlineData(BorderStyle.MediumDashDot, 90, 0.0, new[] { 7.80, 2.64, 2.64, 2.64 })]
    [InlineData(BorderStyle.DashDotDot, 100, 0.0, new[] { 8.64, 2.88, 2.88, 2.88, 2.88, 2.88 })]
    [InlineData(BorderStyle.MediumDashDotDot, 10, 0.0, new[] { 0.84, 0.24, 0.24, 0.24, 0.24, 0.24 })]
    public void The_dashes_are_Excels_at_every_print_scale(BorderStyle style, int percent, double phase, double[] dash)
    {
        // A line that begins exactly where the pattern does is one op.
        double begin = phase + (3 * dash.Sum());
        IrLineOp line = Draw(style, percent / 100.0, begin, begin + 100.0).ShouldHaveSingleItem().ShouldBeOfType<IrLineOp>();

        line.X1.ShouldBe(begin, tolerance: 1e-9);
        line.X2.ShouldBe(begin + 100.0, tolerance: 1e-9);
        line.Dash!.Count.ShouldBe(dash.Length);
        line.Dash.Zip(dash).ShouldAllBe(static pair => Math.Abs(pair.First - pair.Second) < 1e-9);
    }

    [Fact]
    public void The_dashes_of_a_line_that_begins_elsewhere_stay_where_the_page_has_them()
    {
        // Sheet Phase: dashDot repeats every 17.28 pt from the page's corner on. This line begins 3 pt into
        // the pattern: 5.64 pt are left of the long dash, then the short one comes, and the pattern begins anew.
        const double period = 17.28;
        IReadOnlyList<IrOp> ops = Draw(BorderStyle.DashDot, 1.0, period + 3.0, 100.0);

        ops.Cast<IrLineOp>().Select(static op => (Math.Round(op.X1, 6), Math.Round(op.X2, 6), op.Dash is null)).ShouldBe(
        [
            (period + 3.0, period + 8.64, true),
            (period + 11.52, period + 14.40, true),
            (2 * period, 100.0, false),
        ]);

        // One that ends inside a gap or a dash has no more than that.
        Draw(BorderStyle.DashDot, 1.0, period + 9.0, period + 11.0).ShouldBeEmpty();
        Draw(BorderStyle.DashDot, 1.0, period + 9.0, period + 13.0).Cast<IrLineOp>().Single().X2.ShouldBe(period + 13.0);
    }

    [Fact]
    public void Solid_lines_carry_no_dash_array_at_all_and_a_hair_line_is_solid()
    {
        // FS-08 §7 refuses an empty array in the place of none.
        foreach (BorderStyle style in (BorderStyle[])
            [BorderStyle.Hair, BorderStyle.Thin, BorderStyle.Medium, BorderStyle.Thick, BorderStyle.Double])
        {
            Draw(style, 1.0, 1.0, 50.0).Cast<IrLineOp>().ShouldAllBe(static op => op.Dash == null, style.ToString());
        }
    }

    [Fact]
    public void The_dashes_of_slantDashDot_lean_and_are_cut_off_square_where_the_line_ends()
    {
        // Sheet S100. The lower side of a dash is where dashDot has it, and the upper one is as much further
        // along as the line is wide.
        IrFillPathOp path = Draw(BorderStyle.SlantDashDot, 1.0, 17.28, 17.28 + 13.0).ShouldHaveSingleItem().ShouldBeOfType<IrFillPathOp>();

        path.Rgba.ShouldBe(Ink);
        List<List<(double, double)>> dashes = Corners(path);
        dashes.Count.ShouldBe(2);
        dashes[0].ShouldBe([(17.28, 0.96), (25.92, 0.96), (27.84, -0.96), (19.20, -0.96)]);
        dashes[1].ShouldBe([(28.80, 0.96), (30.28, 0.96), (30.28, -0.52)], ignoreOrder: true);

        // Down a page the side on the right is the one that begins the pattern.
        List<IrOp> down = [];
        BorderStroke.Of(BorderStyle.SlantDashDot, 1.0).Draw(down, BorderTrack.Vertical(5.0), static _ => (0.0, 10.7), Ink);
        Corners(down.ShouldHaveSingleItem().ShouldBeOfType<IrFillPathOp>())[0]
            .ShouldBe([(5.96, 0.0), (5.96, 8.64), (4.04, 10.56), (4.04, 1.92)]);
    }

    [Fact]
    public void The_dashes_of_a_diagonal_begin_at_its_left_end_and_slanted_ones_lean_to_the_right_above_it()
    {
        // Sheet Diagonal. On an edge at 100 % the pattern of dashed begins 0.48 pt into the page; a diagonal has
        // the whole first dash wherever on the page it is.
        var track = BorderTrack.Between(10.0, 20.0, 50.0, 50.0, out double length);
        length.ShouldBe(50.0, tolerance: 1e-9);

        List<IrOp> dashed = [];
        BorderStroke.Of(BorderStyle.Dashed, 1.0).Draw(dashed, track, _ => (0.0, length), Ink);
        IrLineOp line = dashed.ShouldHaveSingleItem().ShouldBeOfType<IrLineOp>();
        (line.X1, line.Y1).ShouldBe((10.0, 20.0));
        (Math.Round(line.X2, 6), Math.Round(line.Y2, 6)).ShouldBe((50.0, 50.0));
        line.Dash.ShouldBe([2.88, 0.96]);

        // The side above the line is the one further along, as on a horizontal edge.
        List<IrOp> slanted = [];
        BorderStroke.Of(BorderStyle.SlantDashDot, 1.0)
            .Draw(slanted, BorderTrack.Between(0.0, 0.0, 40.0, 30.0, out _), _ => (0.0, length), Ink);
        Corners(slanted.ShouldHaveSingleItem().ShouldBeOfType<IrFillPathOp>())[0]
            .ShouldBe([(-0.58, 0.77), (6.34, 5.95), (9.02, 5.57), (2.11, 0.38)]);
    }

    [Fact]
    public void The_dash_arrays_cannot_be_written_through_by_a_consumer()
    {
        // One array per style reaches every line of a page, and IrLineOp is public surface.
        var line = (IrLineOp)Draw(BorderStyle.Dashed, 1.0, 0.48, 50.0)[0];
        (line.Dash as double[]).ShouldBeNull();
        (line.Dash as IList<double>)!.IsReadOnly.ShouldBeTrue();
    }

    [Fact]
    public void A_style_that_draws_nothing_has_no_stroke()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => BorderStroke.Of(BorderStyle.None, 1.0));
        Should.Throw<ArgumentOutOfRangeException>(() => BorderStroke.Of((BorderStyle)99, 1.0));
    }

    private static List<IrOp> Draw(BorderStyle style, double scale, double from, double to)
    {
        List<IrOp> ops = [];
        BorderStroke.Of(style, scale).Draw(ops, BorderTrack.Horizontal(0.0), _ => (from, to), Ink);
        return ops;
    }

    /// <summary>The polygons of a path.</summary>
    private static List<List<(double X, double Y)>> Corners(IrFillPathOp path)
    {
        List<List<(double, double)>> polygons = [];
        foreach (IrPathSeg segment in path.Path.Where(static segment => segment.Cmd != 'Z'))
        {
            if (segment.Cmd == 'M')
            {
                polygons.Add([]);
            }

            polygons[^1].Add((Math.Round(segment.Args[0], 2), Math.Round(segment.Args[1], 2)));
        }

        return polygons;
    }
}
