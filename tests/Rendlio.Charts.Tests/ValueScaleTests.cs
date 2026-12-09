namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §5 steps 1–8, step by step, over inputs chosen so that each row turns on exactly one of
/// them.
/// </summary>
/// <remarks>
/// <b>Not a second copy of the fixtures' table.</b> <c>CHT/axis-autoscale-matrix</c> asserts the
/// ladder through a whole conversion, where a label is what a reader sees; this asserts the numbers
/// the ladder produced, which is what says <em>which step</em> was wrong when one of them moves.
/// </remarks>
public sealed class ValueScaleTests
{
    /// <summary>Step 1: no data at all.</summary>
    [Fact]
    public void Step_1_gives_an_axis_with_no_data_the_zero_to_one_scale()
    {
        ValueScale scale = ValueScaleFactory.Create(null, includeZero: true, null, null);

        scale.Min.ShouldBe(0.0);
        scale.Max.ShouldBe(1.0);
        scale.Unit.ShouldBe(0.2);
        scale.TickCount.ShouldBe(6);
    }

    /// <summary>Step 2: a single value expands by <c>max(|v|/2, 0.5)</c> each way.</summary>
    [Theory]
    [InlineData(42.0, 0.0, 80.0, 20.0)]
    [InlineData(0.0, -1.0, 1.0, 0.5)]
    public void Step_2_expands_a_single_value_around_itself(
        double value,
        double min,
        double max,
        double unit)
    {
        ValueScale scale = ValueScaleFactory.Create(
            new ValueRange(value, value),
            includeZero: true,
            null,
            null);

        scale.Min.ShouldBe(min, 1e-9);
        scale.Max.ShouldBe(max, 1e-9);
        scale.Unit.ShouldBe(unit, 1e-9);
    }

    /// <summary>Step 3: include-zero is the bar/column/area rule and nobody else's.</summary>
    [Fact]
    public void Step_3_pulls_the_floor_to_zero_for_a_bar_family_and_leaves_it_for_a_line()
    {
        var data = new ValueRange(95.0, 210.0);

        ValueScaleFactory.Create(data, includeZero: true, null, null).Min.ShouldBe(0.0);
        ValueScaleFactory.Create(data, includeZero: false, null, null).Min.ShouldBeGreaterThan(0.0);
    }

    /// <summary>Step 3's second arm: all-negative data has its ceiling pulled to zero.</summary>
    [Fact]
    public void Step_3_pulls_the_ceiling_to_zero_when_every_value_is_negative()
    {
        ValueScale scale = ValueScaleFactory.Create(
            new ValueRange(-50.0, -20.0),
            includeZero: true,
            null,
            null);

        scale.Max.ShouldBe(0.0);
        scale.Min.ShouldBe(-60.0, 1e-9);
        scale.Unit.ShouldBe(10.0, 1e-9);
    }

    /// <summary>Step 4: the pad is skipped at an end that is exactly zero, so the baseline stays put.</summary>
    [Fact]
    public void Step_4_does_not_pad_an_end_that_is_already_zero()
    {
        ValueScale scale = ValueScaleFactory.Create(
            new ValueRange(720.0, 1600.0),
            includeZero: true,
            null,
            null);

        scale.Min.ShouldBe(0.0);
        scale.Max.ShouldBe(2000.0, 1e-9);
        scale.Unit.ShouldBe(500.0, 1e-9);
        scale.TickCount.ShouldBe(5);
    }

    /// <summary>Steps 5–7 across six decades, which is the whole reason <see cref="ChartMath"/> exists.</summary>
    [Theory]
    [InlineData(0.001, 0.0025, 0.0, 0.003, 0.0005)]
    [InlineData(1000000.0, 2400000.0, 0.0, 3000000.0, 500000.0)]
    [InlineData(-15.0, 40.0, -20.0, 60.0, 20.0)]
    [InlineData(-400.0, 600.0, -600.0, 800.0, 200.0)]
    public void Steps_5_to_7_walk_the_one_two_five_ladder_into_the_four_to_nine_band(
        double dataMin,
        double dataMax,
        double min,
        double max,
        double unit)
    {
        ValueScale scale = ValueScaleFactory.Create(
            new ValueRange(dataMin, dataMax),
            includeZero: true,
            null,
            null);

        scale.Min.ShouldBe(min, Math.Abs(unit) * 1e-9);
        scale.Max.ShouldBe(max, Math.Abs(unit) * 1e-9);
        scale.Unit.ShouldBe(unit, Math.Abs(unit) * 1e-9);

        int divisions = scale.TickCount - 1;
        divisions.ShouldBeGreaterThanOrEqualTo(4);
        divisions.ShouldBeLessThanOrEqualTo(9);
    }

    /// <summary>Step 8: each explicit value replaces its computed one and the others stand.</summary>
    [Fact]
    public void Step_8_lets_an_explicit_min_max_and_unit_each_override_their_computed_value()
    {
        var data = new ValueRange(20.0, 80.0);

        ValueScaleFactory.Create(data, includeZero: true, new AxisScaling(10.0, 90.0, null, false), 40.0)
            .ShouldBe(new ValueScale(10.0, 90.0, 40.0, false));

        // Only the max stated: the min and the unit are still §5's.
        ValueScale partial = ValueScaleFactory.Create(
            data,
            includeZero: true,
            new AxisScaling(null, 90.0, null, false),
            null);
        partial.Max.ShouldBe(90.0);
        partial.Min.ShouldBe(0.0);
    }

    /// <summary>Step 8's <c>c:orientation maxMin</c>: the mapping mirrors and the bounds do not.</summary>
    [Fact]
    public void An_orientation_of_maxMin_mirrors_the_mapping_and_leaves_the_bounds_alone()
    {
        ValueScale forward = ValueScaleFactory.Create(
            new ValueRange(0.0, 100.0),
            includeZero: true,
            new AxisScaling(null, null, null, false),
            null);
        ValueScale mirrored = forward with { MaxMin = true };

        forward.Position(forward.Min).ShouldBe(0.0);
        forward.Position(forward.Max).ShouldBe(1.0);
        mirrored.Position(mirrored.Min).ShouldBe(1.0);
        mirrored.Position(mirrored.Max).ShouldBe(0.0);
    }

    /// <summary>
    /// The tick count is derived from the bounds and the unit, so an explicit unit that does not
    /// divide the span exactly still leaves every tick inside the axis.
    /// </summary>
    [Fact]
    public void A_major_unit_that_does_not_divide_the_span_leaves_no_tick_past_the_maximum()
    {
        ValueScale scale = ValueScaleFactory.Create(
            new ValueRange(0.0, 100.0),
            includeZero: true,
            new AxisScaling(0.0, 100.0, null, false),
            30.0);

        scale.TickCount.ShouldBe(4);
        scale.Tick(scale.TickCount - 1).ShouldBeLessThanOrEqualTo(scale.Max);
    }

    /// <summary>A non-finite cached value says nothing about where the axis should end (§6).</summary>
    [Fact]
    public void A_non_finite_value_is_not_part_of_the_range()
    {
        ValueRange.Of([double.NaN, double.PositiveInfinity]).ShouldBeNull();
        ValueRange.Of([double.NaN, 5.0, 9.0]).ShouldBe(new ValueRange(5.0, 9.0));
        ValueRange.Of([]).ShouldBeNull();
    }
}
