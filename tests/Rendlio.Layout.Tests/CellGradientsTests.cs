using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-01 §6.5: how the stops of a cell's gradient are read and how its colours run over the cell. Every case is one
/// of <c>tools/oracle-probe/fs01-gradients.py</c>, with what Excel 16.0.20625 paints there.
/// </summary>
public sealed class CellGradientsTests
{
    private static readonly Rgba Red = Rgba.FromRgb(200, 0, 0);
    private static readonly Rgba Gold = Rgba.FromRgb(240, 192, 0);
    private static readonly Rgba Green = Rgba.FromRgb(0, 160, 64);

    /// <summary>A cell of 100 by 50 points.</summary>
    private static readonly IrRect Cell = new(0.0, 0.0, 100.0, 50.0);

    [Fact]
    public void Where_no_stop_stands_at_an_end_the_colour_there_is_black()
    {
        BandedGradient gradient = CellGradients.Banded(Linear(0.0, new(0.2, Red), new(0.8, Gold)));

        gradient.Ordered.Select(static stop => (stop.Position, stop.Color))
            .ShouldBe([(0.0, Rgba.Black), (0.2, Red), (0.8, Gold), (1.0, Rgba.Black)]);
    }

    [Fact]
    public void One_stop_runs_into_black_and_no_stop_is_black()
    {
        CellGradients.Banded(Linear(0.0, new GradientStop(0.0, Red))).Ordered.Select(static stop => stop.Color)
            .ShouldBe([Red, Rgba.Black]);
        CellGradients.Banded(Linear(0.0, new GradientStop(0.5, Red))).Ordered.Select(static stop => stop.Color)
            .ShouldBe([Rgba.Black, Red, Rgba.Black]);
        CellGradients.Banded(Linear(0.0)).Ordered.ShouldAllBe(static stop => stop.Color == Rgba.Black);
    }

    [Fact]
    public void Of_two_stops_at_one_place_the_last_one_ends_the_way_before_it()
    {
        // Written gold, then green, both at the middle: the left half runs into green and the right half out of gold.
        BandedGradient gradient = CellGradients.Banded(
            Linear(0.0, new(0.0, Red), new(0.5, Gold), new(0.5, Green), new(1.0, Red)));

        gradient.Ordered.Select(static stop => stop.Color).ShouldBe([Red, Green, Gold, Red]);
    }

    [Fact]
    public void The_order_in_the_file_does_not_matter_otherwise()
    {
        CellGradients.Banded(Linear(0.0, new(1.0, Gold), new(0.0, Red))).Ordered.Select(static stop => stop.Color)
            .ShouldBe([Red, Gold]);
    }

    [Fact]
    public void Between_two_stops_the_colour_runs_in_a_straight_line()
    {
        List<IrOp> ops = Painted(Linear(0.0, new(0.0, Rgba.Black), new(1.0, Rgba.White)), 4);

        ops.Cast<IrFillRectOp>().Select(static op => op.Rgba >> 24).ShouldBe([32u, 96u, 159u, 223u]);
    }

    [Fact]
    public void The_largest_angle_a_file_can_state_is_an_angle_too()
    {
        Painted(Linear(double.MaxValue, new(0.0, Red), new(1.0, Gold)), 10).Count.ShouldBe(10);
    }

    [Theory]
    [InlineData(0.0, 100.0, 0.0)]
    [InlineData(90.0, 0.0, 50.0)]
    [InlineData(-180.0, 0.0, 0.0)]
    [InlineData(270.0, 0.0, 0.0)]
    [InlineData(450.0, 0.0, 50.0)]
    public void At_right_angles_the_last_band_lies_at_the_far_side(double degree, double x, double y)
    {
        var last = (IrFillRectOp)Painted(Linear(degree, new(0.0, Red), new(1.0, Gold)), 10)[^1];

        (x == 0.0 ? last.Rect.X : last.Rect.X + last.Rect.W).ShouldBe(x, 1e-9);
        (y == 0.0 ? last.Rect.Y : last.Rect.Y + last.Rect.H).ShouldBe(y, 1e-9);
    }

    [Fact]
    public void At_45_degrees_the_line_of_one_colour_is_the_cells_own_diagonal()
    {
        // Two bands: the line between them runs from the top right to the bottom left corner, although the cell is no
        // square.
        var first = (IrFillPathOp)Painted(Linear(45.0, new(0.0, Red), new(1.0, Gold)), 2)[1];

        first.Path.Where(static segment => segment.Cmd != 'Z').Select(static segment => (Math.Round(segment.Args[0], 6), Math.Round(segment.Args[1], 6)))
            .ShouldBe([(100.0, 0.0), (100.0, 50.0), (0.0, 50.0)], ignoreOrder: true);
    }

    [Fact]
    public void A_path_begins_at_a_rectangle_whose_edges_are_measured_from_the_left_and_the_top()
    {
        // left .25, right .75, top .2, bottom .6: the first colour fills 25 to 75 by 10 to 30 points.
        FocusOf(0.25, 0.75, 0.2, 0.6).ShouldBe(new IrRect(25.0, 10.0, 50.0, 20.0));

        // An edge on the wrong side of its opposite one lies on it.
        FocusOf(0.75, 0.25, 0.6, 0.2).ShouldBe(new IrRect(75.0, 30.0, 0.0, 0.0));

        static IrRect FocusOf(double left, double right, double top, double bottom)
        {
            var fill = new Fill.Gradient(GradientType.Path, 0, left, right, top, bottom, [new(0.0, Red), new(1.0, Gold)]);
            IrRect focus = ((GradientBandLayout.Concentric)CellGradients.Banded(fill).Layout).Focus.Of(Cell)!.Value;
            return new IrRect(Math.Round(focus.X, 9), Math.Round(focus.Y, 9), Math.Round(focus.W, 9), Math.Round(focus.H, 9));
        }
    }

    [Theory]
    [InlineData(0.0, false, true)]
    [InlineData(180.0, false, true)]
    [InlineData(-360.0, false, true)]
    [InlineData(90.0, true, false)]
    [InlineData(-90.0, true, false)]
    [InlineData(45.0, false, false)]
    [InlineData(89.999, false, false)]
    public void Only_at_right_angles_do_whole_columns_or_rows_look_alike(double degree, bool down, bool across)
    {
        CellGradients.RunsDown(Linear(degree)).ShouldBe(down);
        CellGradients.RunsAcross(Linear(degree)).ShouldBe(across);
        CellGradients.RunsDown(Linear(degree) with { Type = GradientType.Path }).ShouldBeFalse();
        CellGradients.RunsAcross(Linear(degree) with { Type = GradientType.Path }).ShouldBeFalse();
    }

    [Theory]
    [InlineData(1e300)]
    [InlineData(double.Epsilon)]
    public void An_angle_of_any_size_is_an_angle(double degree)
    {
        Painted(Linear(degree, new(0.0, Red), new(1.0, Gold)), 8).Count.ShouldBeInRange(1, 8);
    }

    private static List<IrOp> Painted(Fill.Gradient fill, int count)
    {
        List<IrOp> ops = [];
        CellGradients.Paint(CellGradients.Banded(fill), Cell, CellGradients.Corners(Cell), count, ops);
        return ops;
    }

    private static Fill.Gradient Linear(double degree, params GradientStop[] stops) =>
        new(GradientType.Linear, degree, 0, 0, 0, 0, stops);
}
