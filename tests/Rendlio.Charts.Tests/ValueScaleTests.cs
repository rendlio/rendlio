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
        ValueScale scale = ValueScaleFactory.Create(null, includeZero: true, null, null).Scale;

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
            null).Scale;

        scale.Min.ShouldBe(min, 1e-9);
        scale.Max.ShouldBe(max, 1e-9);
        scale.Unit.ShouldBe(unit, 1e-9);
    }

    /// <summary>Step 3: include-zero is the bar/column/area rule and nobody else's.</summary>
    [Fact]
    public void Step_3_pulls_the_floor_to_zero_for_a_bar_family_and_leaves_it_for_a_line()
    {
        var data = new ValueRange(95.0, 210.0);

        ValueScaleFactory.Create(data, includeZero: true, null, null).Scale.Min.ShouldBe(0.0);
        ValueScaleFactory.Create(data, includeZero: false, null, null).Scale.Min.ShouldBeGreaterThan(0.0);
    }

    /// <summary>Step 3's second arm: all-negative data has its ceiling pulled to zero.</summary>
    [Fact]
    public void Step_3_pulls_the_ceiling_to_zero_when_every_value_is_negative()
    {
        ValueScale scale = ValueScaleFactory.Create(
            new ValueRange(-50.0, -20.0),
            includeZero: true,
            null,
            null).Scale;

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
            null).Scale;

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
            null).Scale;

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
            .Scale.ShouldBe(new ValueScale(10.0, 90.0, 40.0, false));

        // Only the max stated: the min and the unit are still §5's.
        ValueScale partial = ValueScaleFactory.Create(
            data,
            includeZero: true,
            new AxisScaling(null, 90.0, null, false),
            null).Scale;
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
            null).Scale;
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
            30.0).Scale;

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

    /// <summary>
    /// Two <em>finite</em> numbers can name a span that is not one, by either of the routes that
    /// reach §5 — the cached values, and step 8's explicit bounds.
    /// </summary>
    /// <remarks>
    /// Every finiteness test in this module used to be over one number at a time, and the infinity
    /// is made by the subtraction: the ladder then walked to an infinite unit and the walk back down
    /// called <see cref="ChartMath.FloorLog10"/> of it, which throws by contract — the conversion
    /// ended at exit 5, with the report that names the deviation never written. FS-05 OPEN-26(q).
    /// </remarks>
    [Fact]
    public void A_span_that_is_not_a_finite_number_falls_back_to_step_1s_empty_scale()
    {
        // The cache route: two ordinary c:v values, no axis attribute anywhere.
        ScaleDecision cached = ValueScaleFactory.Create(
            new ValueRange(-1e308, 1e308),
            includeZero: true,
            null,
            null);

        cached.SpanNotFinite.ShouldBeTrue();
        cached.Scale.ShouldBe(new ValueScale(0.0, 1.0, 0.2, false));

        // Step 8's route: each bound is finite and their difference is not.
        ScaleDecision stated = ValueScaleFactory.Create(
            new ValueRange(10.0, 20.0),
            includeZero: true,
            new AxisScaling(-1e308, 1e308, null, false),
            null);

        stated.SpanNotFinite.ShouldBeTrue();
        stated.Scale.ShouldBe(new ValueScale(0.0, 1.0, 0.2, false));

        // c:orientation is about the axis's direction and survives: the empty scale is drawn the
        // way round the file asked for.
        ValueScaleFactory.Create(
            new ValueRange(-1e308, 1e308),
            includeZero: true,
            new AxisScaling(null, null, null, true),
            null)
            .Scale.MaxMin.ShouldBeTrue();
    }

    /// <summary>The control: bounds an order of magnitude smaller scale normally.</summary>
    /// <remarks>
    /// The fallback above is keyed on the span and not on the size of the numbers — an axis that
    /// runs from −1e300 to 1e300 is drawn, with §5's own ladder and its own labels.
    /// </remarks>
    [Fact]
    public void Bounds_whose_difference_is_finite_are_scaled_however_large_they_are()
    {
        ScaleDecision decision = ValueScaleFactory.Create(
            new ValueRange(-1e300, 1e300),
            includeZero: true,
            null,
            null);

        decision.SpanNotFinite.ShouldBeFalse();
        decision.Scale.Min.ShouldBeLessThan(0.0);
        decision.Scale.Max.ShouldBeGreaterThan(0.0);

        int divisions = decision.Scale.TickCount - 1;
        divisions.ShouldBeGreaterThanOrEqualTo(4);
        divisions.ShouldBeLessThanOrEqualTo(9);
    }

    /// <summary>
    /// <see cref="ValueScaleFactory.Coarsen"/> reaches the frame's capacity for every finite span,
    /// which is the property every tick loop in a plan is bounded by.
    /// </summary>
    /// <remarks>
    /// The renderer allocates one label per tick the axis HAS — <c>ValueLabels</c> — and the
    /// gridlines and the marks run to the same count, so nothing downstream re-bounds it. This is
    /// that bound, taken at the extremes of the double range rather than left to the argument in
    /// <see cref="ValueScaleFactory.Coarsen"/>'s remarks.
    /// </remarks>
    [Theory]
    [InlineData(0.0, 100.0, 25.0)]
    [InlineData(0.0, 100.0, 1e-9)]
    [InlineData(0.0, 100.0, double.Epsilon)]
    [InlineData(0.0, double.MaxValue, double.Epsilon)]
    [InlineData(-1e-320, 1e-320, double.Epsilon)]
    public void Coarsen_fits_every_finite_span_into_the_frames_capacity(double min, double max, double unit)
    {
        // 361 is a 360 pt frame's own capacity — ChartPlanBuilder.DrawableTicks over the fixtures'
        // frame, which is where the number a shipped run passes comes from.
        ValueScale coarsened = ValueScaleFactory.Coarsen(new ValueScale(min, max, unit, false), 361);

        coarsened.TickCount.ShouldBeLessThanOrEqualTo(361);
        coarsened.Unit.ShouldBeGreaterThanOrEqualTo(unit);

        // And every tick it names is a number FS-02 can format: the last one is what a count taken
        // from the frame rather than from the axis walked past.
        double.IsFinite(coarsened.Tick(coarsened.TickCount - 1)).ShouldBeTrue();
    }
}
