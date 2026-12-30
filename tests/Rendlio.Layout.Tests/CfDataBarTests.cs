using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-04 §5.9's arithmetic: the bounds, the length of a bar under each axis position, its colours and
/// the strips of its gradient.
/// </summary>
/// <remarks>
/// The numbers are read off Excel's own export of <c>tools/oracle-probe/fs04-cf-paint-author.py</c>
/// (build 16.0.20625) and stated as parts of the bar's room, which is the cell less 1.44 pt on either
/// side: <see cref="Width"/> gives a room of 100 pt, so a part of a hundred is a point.
/// </remarks>
public sealed class CfDataBarTests
{
    private const double Width = 100 + (2 * CfDataBar.InsetPt);

    /// <summary>Half the axis line: a bar beside it starts at its edge.</summary>
    private const double Edge = CfDataBar.AxisWidthPt / 2;

    private static readonly Rgba Blue = Rgba.FromRgb(0x00_00FFu);
    private static readonly Rgba Red = Rgba.FromRgb(0xFF_0000u);

    private static DataBarSpec Classic { get; } = new(
        new Cfvo(CfvoType.Min, null, Gte: true, Formula: null),
        new Cfvo(CfvoType.Max, null, Gte: true, Formula: null),
        Blue,
        MinLength: 10,
        MaxLength: 90,
        ShowValue: true,
        Gradient: true,
        Border: false,
        BorderColor: null,
        NegativeFill: null,
        NegativeBorderColor: null,
        AxisColor: null,
        DataBarDirection.Context,
        DataBarAxisPosition.None,
        NegativeSameAsPositive: true,
        NegativeBorderSameAsPositive: true);

    /// <summary>The bar Excel writes: lengths 0 and 100, no gradient, its own negative colour.</summary>
    private static DataBarSpec Written(DataBarAxisPosition axis) => Classic with
    {
        MinLength = 0,
        MaxLength = 100,
        Gradient = false,
        AxisPosition = axis,
        AxisColor = Rgba.Black,
        NegativeFill = Red,
        NegativeSameAsPositive = false,
    };

    [Fact]
    public void The_bar_keeps_the_same_frame_free_whatever_the_cell_is()
    {
        foreach (double height in new[] { 9d, 15d, 100d })
        {
            CfDataBarGeometry bar = Build(Written(DataBarAxisPosition.None), 100, 0, 100, height);
            (bar.Start, bar.End, bar.Top, bar.Bottom).ShouldBe((1.44, 101.44, 1.44, height - 2.4));
        }
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(25, 30)]
    [InlineData(100, 90)]
    [InlineData(1000, 90)]
    public void Without_an_axis_a_bar_is_its_least_length_and_its_share_of_the_rest(double value, double length)
    {
        CfDataBarGeometry bar = Build(Classic, value, 0, 100);
        bar.Start.ShouldBe(CfDataBar.InsetPt);
        (bar.End - bar.Start).ShouldBe(length, 1e-9);
        bar.Axis.ShouldBeNull();
    }

    [Theory]
    [InlineData(DataBarAxisPosition.Automatic)]
    [InlineData(DataBarAxisPosition.Middle)]
    public void Beside_an_axis_a_bar_starts_at_the_line_and_is_cut_at_the_end_of_the_room(DataBarAxisPosition axis)
    {
        // −50 and 100 over −100…100: 25 and 50 of the room, away from a line at 50.
        CfDataBarGeometry negative = Build(Written(axis), -50, -100, 100);
        Span(negative).ShouldBe((25 - Edge, 50 - Edge));
        negative.Axis.ShouldNotBeNull().X.ShouldBe(CfDataBar.InsetPt + 50);
        negative.Bands.ShouldHaveSingleItem().Fill.ShouldBe(Red);

        Span(Build(Written(axis), 100, -100, 100)).ShouldBe((50 + Edge, 100));

        // A zero shows the line and no bar.
        CfDataBarGeometry zero = Build(Written(axis), 0, -100, 100);
        zero.Bands.ShouldBeEmpty();
        zero.Axis.ShouldNotBeNull();
    }

    [Theory]
    [InlineData(DataBarAxisPosition.Automatic, 0, 50, 55)]
    [InlineData(DataBarAxisPosition.Automatic, 50, 50, 75)]
    [InlineData(DataBarAxisPosition.Middle, 50, 50, 75)]
    [InlineData(DataBarAxisPosition.Middle, 100, 50, 95)]
    public void Beside_an_axis_half_of_the_least_length_goes_to_each_side(
        DataBarAxisPosition axis,
        double value,
        double from,
        double to)
    {
        DataBarSpec spec = Written(axis) with { MinLength = 10, MaxLength = 90 };
        Span(Build(spec, value, -100, 100)).ShouldBe((from + Edge, to + Edge));
    }

    [Fact]
    public void Automatic_draws_no_axis_when_no_value_is_below_zero()
    {
        DataBarSpec spec = Written(DataBarAxisPosition.Automatic);
        Span(Build(spec, 25, 0, 100)).ShouldBe((0, 25));
        Build(spec, 25, 0, 100).Axis.ShouldBeNull();

        // 10 and 90: 5 + 80 % of the share.
        Span(Build(spec with { MinLength = 10, MaxLength = 90 }, 25, 0, 100)).ShouldBe((0, 25));
        Span(Build(spec with { MinLength = 10, MaxLength = 90 }, 100, 0, 100)).ShouldBe((0, 85));
    }

    [Fact]
    public void Automatic_grows_from_the_right_end_when_no_value_is_above_zero()
    {
        DataBarSpec spec = Written(DataBarAxisPosition.Automatic) with { Gradient = true };
        CfDataBarGeometry bar = Build(spec, -75, -100, 0);

        Span(bar).ShouldBe((25, 100));
        bar.Axis.ShouldBeNull();

        // The undiluted end is the one the bar grows from.
        bar.Bands[0].Fill.ShouldBe(Red);
        bar.Bands[0].Right.ShouldBe(bar.End);

        // Lengths that leave room for a line have one: at 90 for 10 and 90.
        CfDataBarGeometry shorter = Build(spec with { MinLength = 10, MaxLength = 90 }, -100, -100, 0);
        Span(shorter).ShouldBe((Math.Round(5 + (0.4 * CfDataBar.AxisWidthPt) - Edge, 9), Math.Round(90 + (0.4 * CfDataBar.AxisWidthPt) - Edge, 9)));
        shorter.Axis.ShouldNotBeNull().X.ShouldBe(CfDataBar.InsetPt + 90 + (0.4 * CfDataBar.AxisWidthPt), 1e-9);
    }

    [Fact]
    public void Right_to_left_mirrors_the_bar_its_strips_and_its_axis()
    {
        DataBarSpec spec = Written(DataBarAxisPosition.Automatic) with
        {
            Direction = DataBarDirection.RightToLeft,
            Gradient = true,
        };
        CfDataBarGeometry bar = Build(spec, 20, -100, 20);

        // Zero is at five sixths of the room, and the line a third of its width further.
        bar.Axis.ShouldNotBeNull().X.ShouldBe(CfDataBar.InsetPt + (100d / 6) - (CfDataBar.AxisWidthPt / 3), 1e-9);
        bar.Start.ShouldBe(CfDataBar.InsetPt, 1e-9);
        bar.Bands[0].Fill.ShouldBe(Blue);
        bar.Bands[0].Right.ShouldBe(bar.End);
    }

    [Theory]
    [InlineData(5, 5, 5)]
    [InlineData(5, 10, 0)]
    [InlineData(-5, -5, -5)]
    [InlineData(0, 0, 0)]
    public void Bounds_that_coincide_or_cross_give_every_bar_half_its_room(double value, double low, double high)
    {
        DataBarSpec spec = Written(DataBarAxisPosition.None) with { Min = Number(low), Max = Number(high) };
        CfDataBarPlan plan = CfDataBar.Plan(CfTestRules.DataBar(spec), spec, value, CfTestRules.Statistics(value)).ShouldNotBeNull();

        CfDataBarGeometry bar = CfDataBar.Build(plan, Width, 15);
        (bar.End - bar.Start).ShouldBe(50, 1e-9);
    }

    [Fact]
    public void Bounds_further_apart_than_a_number_holds_have_no_bar()
    {
        DataBarSpec spec = Classic with { Min = Number(-1.7e308), Max = Number(1.7e308) };
        CfDataBar.Plan(CfTestRules.DataBar(spec), spec, 1, CfTestRules.Statistics(1)).ShouldBeNull();
    }

    [Fact]
    public void A_colour_the_file_does_not_state_is_white()
    {
        DataBarSpec spec = Written(DataBarAxisPosition.Automatic) with
        {
            Border = true,
            NegativeFill = null,
            NegativeBorderSameAsPositive = false,
            AxisColor = null,
        };

        CfDataBar.FillFor(spec, -1).ShouldBe(Rgba.White);
        CfDataBar.FillFor(spec, 1).ShouldBe(Blue);
        CfDataBar.OutlineFor(spec, -1).ShouldBe(Rgba.White);
        CfDataBar.OutlineFor(spec, 1).ShouldBe(Rgba.White);
        CfDataBar.AxisColorFor(spec).ShouldBe(Rgba.White);

        // A bar without a twin has the positive colour on both sides of zero.
        CfDataBar.FillFor(Classic, -1).ShouldBe(Blue);
    }

    [Theory]
    [InlineData(0x00_00FFu, 0xD8_D8FFu)]
    [InlineData(0x05_1933u, 0xD9_DCE0u)]
    [InlineData(0xFF_B628u, 0xFF_F4DEu)]
    [InlineData(0xFF_FFFFu, 0xFF_FFFFu)]
    public void The_far_end_of_a_gradient_is_85_percent_of_the_way_to_white_and_cut_off(uint fill, uint tip) =>
        CfDataBar.GradientTip(Rgba.FromRgb(fill)).ShouldBe(Rgba.FromRgb(tip));

    [Fact]
    public void A_gradient_is_strips_without_a_gap_from_the_fill_to_the_tip()
    {
        CfDataBarGeometry bar = Build(Classic, 100, 0, 100);

        bar.Bands.Count.ShouldBe(CfDataBar.MaxGradientBands);
        bar.Bands[0].ShouldSatisfyAllConditions(
            band => band.Left.ShouldBe(bar.Start),
            band => band.Fill.ShouldBe(Blue));
        bar.Bands[^1].ShouldSatisfyAllConditions(
            band => band.Right.ShouldBe(bar.End),
            band => band.Fill.ShouldBe(CfDataBar.GradientTip(Blue)));
        bar.Bands.Zip(bar.Bands.Skip(1)).ShouldAllBe(pair => pair.First.Right == pair.Second.Left);

        // A short bar has no strip narrower than one that shows.
        Build(Classic with { MinLength = 0 }, 5, 0, 100).Bands.Count.ShouldBeLessThan(11);
    }

    [Fact]
    public void A_cell_without_room_for_the_frame_draws_nothing()
    {
        CfDataBarGeometry bar = CfDataBar.Build(new CfDataBarPlan(CfTestRules.DataBar(Classic), Classic, 1, 0, 1), 2, 3);
        bar.Bands.ShouldBeEmpty();
        bar.Outline.ShouldBeNull();
        bar.Axis.ShouldBeNull();
    }

    private static Cfvo Number(double value) => new(CfvoType.Num, value, Gte: true, Formula: null);

    private static CfDataBarGeometry Build(DataBarSpec spec, double value, double low, double high, double height = 15) =>
        CfDataBar.Build(new CfDataBarPlan(CfTestRules.DataBar(spec), spec, value, low, high), Width, height);

    /// <summary>The bar's two ends as parts of its room.</summary>
    private static (double From, double To) Span(CfDataBarGeometry bar) =>
        (Math.Round(bar.Start - CfDataBar.InsetPt, 9), Math.Round(bar.End - CfDataBar.InsetPt, 9));
}
