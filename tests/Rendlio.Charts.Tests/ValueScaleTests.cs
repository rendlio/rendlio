namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §5 steps 1–8, step by step, over inputs chosen so that each row turns on exactly one of
/// them.
/// </summary>
/// <remarks>
/// <para>
/// <b>Not a second copy of the fixtures' table.</b> <c>CHT/axis-autoscale-matrix</c> asserts the
/// ladder through a whole conversion, where a label is what a reader sees; this asserts the numbers
/// the ladder produced, which is what says <em>which step</em> was wrong when one of them moves.
/// </para>
/// <para>
/// <b>Nor a second copy of <see cref="Fs05Section5MeasuredScaleTests"/>.</b> That suite replays the
/// nine <c>(dMin, dMax) → (axisMin, axisMax, unit)</c> triples §5 states in its own prose, each one
/// measured on the FS-13 rig, and its expectations are transcribed from the section. These rows are
/// chosen to isolate a step instead, so a drift shows up as "step 4 stopped skipping the zero end"
/// rather than as eight failing triples with one cause.
/// </para>
/// </remarks>
public sealed class ValueScaleTests
{
    /// <summary>
    /// Step 1: an axis without a number is that of 0 … 1, padded like any other, and under a stated greatest value that
    /// of the one below it. Each row is Excel's own axis over a column of empty cells.
    /// </summary>
    [Theory]
    [InlineData(null, null, null, 0.0, 1.2, 0.2)]
    [InlineData(null, null, 0.5, 0.0, 1.5, 0.5)]
    [InlineData(null, null, 10.0, 0.0, 10.0, 10.0)]
    [InlineData(0.0, 100.0, null, 0.0, 100.0, 10.0)]
    [InlineData(null, 1.0, null, 0.0, 1.0, 0.1)]
    [InlineData(null, 0.2, null, -1.0, 0.2, 0.2)]
    [InlineData(null, 0.5, null, -0.7, 0.5, 0.2)]
    [InlineData(null, 1.5, 0.5, 0.0, 1.5, 0.5)]
    [InlineData(null, 0.0, null, -1.2, 0.0, 0.2)]
    [InlineData(null, 7.0, 3.0, 4.0, 7.0, 3.0)]
    [InlineData(null, 10.0, null, 8.4, 10.0, 0.2)]
    [InlineData(null, 10.0, 0.25, 8.25, 10.0, 0.25)]
    [InlineData(null, 10.0, 0.5, 8.0, 10.0, 0.5)]
    [InlineData(null, 2500.0, null, 2498.4, 2500.0, 0.2)]
    [InlineData(null, -0.5, 0.1, -1.7, -0.5, 0.1)]
    [InlineData(null, -5.0, null, -6.2, -5.0, 0.2)]
    [InlineData(null, -10.0, 0.5, -11.5, -10.0, 0.5)]
    [InlineData(0.0, null, null, 0.0, 1.0, 0.1)]
    [InlineData(0.3, null, null, 0.3, 0.6, 0.05)]
    [InlineData(5.0, null, null, 5.0, 10.0, 0.5)]
    [InlineData(150.0, null, null, 150.0, 310.0, 20.0)]
    [InlineData(-10.0, null, null, -10.0, 0.0, 1.0)]
    [InlineData(20.0, null, 7.0, 20.0, 27.0, 7.0)]
    public void Step_1_gives_an_axis_without_a_number_the_one_excel_draws(
        double? statedMin,
        double? statedMax,
        double? statedUnit,
        double min,
        double max,
        double unit)
    {
        ValueScale scale = ValueScaleFactory.Create(null, new AxisScaling(statedMin, statedMax, null, false), statedUnit).Scale;

        scale.Min.ShouldBe(min, 1e-9);
        scale.Max.ShouldBe(max, 1e-9);
        scale.Unit.ShouldBe(unit, 1e-9);
    }

    /// <summary>
    /// Step 2's axis with nothing on it — zeros, or every number beyond the one end the file states — is as long as that
    /// end is far from zero, and with a stated unit one of them long, a little more towards zero. Each row is Excel's.
    /// </summary>
    [Theory]
    [InlineData(0.0, 0.0, 5.0, null, null, 5.0, 10.0, 0.5)]
    [InlineData(0.0, 0.0, -3.0, null, null, -3.0, 0.0, 0.5)]
    [InlineData(0.0, 0.0, null, 0.5, null, 0.0, 0.5, 0.05)]
    [InlineData(0.0, 0.0, null, 10.0, null, 0.0, 10.0, 1.0)]
    [InlineData(0.0, 0.0, null, 0.0, null, -1.0, 0.0, 0.1)]
    [InlineData(0.0, 0.0, null, -30.0, null, -60.0, -30.0, 5.0)]
    [InlineData(0.0, 0.0, null, null, 0.3, 0.0, 1.2, 0.3)]
    [InlineData(0.0, 0.0, 20.0, null, 2.0, 20.0, 22.0, 2.0)]
    [InlineData(3.0, 7.0, 10.0, null, null, 10.0, 20.0, 1.0)]
    [InlineData(3.0, 7.0, null, 2.0, null, 0.0, 2.0, 0.2)]
    [InlineData(3.0, 7.0, null, -3.0, null, -6.0, -3.0, 0.5)]
    [InlineData(-7.0, -3.0, 0.0, null, null, 0.0, 1.0, 0.1)]
    [InlineData(3.0, 7.0, null, 2.0, 0.33, 1.34, 2.0, 0.33)]
    [InlineData(3.0, 7.0, null, 2.0, 0.34, -0.04, 2.0, 0.34)]
    [InlineData(13.0, 17.0, null, 10.0, 1.0, 8.0, 10.0, 1.0)]
    [InlineData(13.0, 17.0, null, 10.0, 2.0, 0.0, 10.0, 2.0)]
    [InlineData(-17.0, -13.0, -10.0, null, 1.0, -10.0, -8.0, 1.0)]
    [InlineData(3.0, 7.0, null, -10.0, 1.0, -11.0, -10.0, 1.0)]
    public void Step_2_gives_an_axis_with_nothing_on_it_the_length_of_its_stated_end(
        double dataMin,
        double dataMax,
        double? statedMin,
        double? statedMax,
        double? statedUnit,
        double min,
        double max,
        double unit)
    {
        ValueScale scale = ValueScaleFactory.Create(
            new ValueRange(dataMin, dataMax),
            new AxisScaling(statedMin, statedMax, null, false),
            statedUnit).Scale;

        scale.Min.ShouldBe(min, 1e-9);
        scale.Max.ShouldBe(max, 1e-9);
        scale.Unit.ShouldBe(unit, 1e-9);
    }

    /// <summary>Step 7 is for an axis of zeros too: in a chart 90 pt high Excel cuts it twice.</summary>
    [Theory]
    [InlineData(10, 0.1)]
    [InlineData(9, 0.2)]
    [InlineData(4, 0.5)]
    [InlineData(1, 1.0)]
    public void Step_7_cuts_an_axis_of_zeros_into_as_many_parts_as_there_is_room_for(int room, double unit)
    {
        ValueScaleFactory.Create(new ValueRange(0.0, 0.0), null, null, maxDivisions: room).Scale.ShouldBe(new ValueScale(0.0, 1.0, unit, false));
    }

    /// <summary>The tick at zero is zero, also where the units are counted from an end and miss it in the last digits: no −2E-16.</summary>
    [Fact]
    public void A_tick_at_zero_is_zero()
    {
        ValueScale scale = ValueScaleFactory.Create(null, new AxisScaling(null, 0.2, null, false), null).Scale;

        (scale.Min + (5 * scale.Unit)).ShouldNotBe(0.0);
        scale.Tick(5).ShouldBe(0.0);
    }

    /// <summary>Whatever ends and unit a file states for an axis without a number or of zeros, its scale is one of finite numbers.</summary>
    [Fact]
    public void An_axis_with_nothing_on_it_is_finite_whatever_the_file_states()
    {
        double?[] ends = [null, 0.0, double.Epsilon, 1.0, 1e17, 1e308, double.MaxValue, -double.Epsilon, -1e17, -1e308, -double.MaxValue, double.NaN];
        double?[] units = [null, double.Epsilon, 1e-300, 3.0, 1e308, double.MaxValue, -1.0];
        ValueRange?[] data = [null, new ValueRange(0.0, 0.0)];

        foreach ((ValueRange? range, double? low, double? high, double? unit) in
            from range in data from low in ends from high in ends from unit in units select (range, low, high, unit))
        {
            ValueScale scale = ValueScaleFactory.Create(range, new AxisScaling(low, high, null, false), unit).Scale;

            double.IsFinite(scale.Max - scale.Min).ShouldBeTrue($"{low} {high} {unit}");
            double.IsFinite(scale.Unit).ShouldBeTrue($"{low} {high} {unit}");
            scale.Unit.ShouldBeGreaterThan(0.0, $"{low} {high} {unit}");
            scale.TickCount.ShouldBeGreaterThan(0, $"{low} {high} {unit}");
        }
    }

    /// <summary>Step 1 on a short axis: the scale is the same and has as many parts as there is room for, as Excel's has.</summary>
    [Theory]
    [InlineData(10, 0.1)]
    [InlineData(9, 0.2)]
    [InlineData(5, 0.2)]
    [InlineData(4, 0.5)]
    [InlineData(1, 1.0)]
    public void Step_1_fits_the_empty_scale_to_its_room(int divisions, double unit)
    {
        foreach (ValueRange? data in (ValueRange?[])[null, new ValueRange(0.0, 0.0)])
        {
            ValueScale scale = ValueScaleFactory.Create(data, null, null, divisions).Scale;

            (scale.Min, scale.Max, scale.Unit).ShouldBe((0.0, 1.0, unit));
        }
    }

    /// <summary>
    /// A radar's axis ends at its data: step 4 leaves them no room (§3.8). Every row is the axis of a radar in Excel's own
    /// export (1 January 2027, build 16.0.20625), 240 pt high, which has room for eight parts.
    /// </summary>
    [Theory]
    [InlineData(-50.0, 50.0, -60.0, 60.0, 20.0)]
    [InlineData(-50.0, -10.0, -50.0, 0.0, 10.0)]
    [InlineData(20.0, 49.9, 0.0, 50.0, 10.0)]
    [InlineData(20.0, 50.0, 0.0, 50.0, 10.0)]
    [InlineData(20.0, 50.1, 0.0, 60.0, 10.0)]
    [InlineData(95.0, 100.0, 92.0, 100.0, 1.0)]
    [InlineData(-100.0, -95.0, -100.0, -92.0, 1.0)]
    [InlineData(41.0, 50.0, 0.0, 50.0, 10.0)]
    [InlineData(42.0, 50.0, 38.0, 50.0, 2.0)]
    [InlineData(-7.0, -7.0, -7.0, 0.0, 1.0)]
    [InlineData(0.3, 1.0, 0.0, 1.0, 0.2)]
    [InlineData(80.0, 100.0, 0.0, 100.0, 20.0)]
    [InlineData(1.0, 5.0, 0.0, 5.0, 1.0)]
    [InlineData(3.0, 10.0, 0.0, 10.0, 2.0)]
    public void A_radars_scale_has_no_room_over_its_data(double least, double most, double min, double max, double unit)
    {
        ValueScale scale = ValueScaleFactory.Create(new ValueRange(least, most), null, null, 8, radar: true).Scale;

        scale.Min.ShouldBe(min, 1e-9);
        scale.Max.ShouldBe(max, 1e-9);
        scale.Unit.ShouldBe(unit, 1e-9);
    }

    /// <summary>
    /// Step 2: a single value is expanded <em>to zero</em> — <c>dMin = min(0, v)</c>,
    /// <c>dMax = max(0, v)</c> — and never symmetrically about itself.
    /// </summary>
    /// <remarks>
    /// The 42 row is §5 step 2's own worked example, and it is the one that tells the two readings
    /// apart at a glance: expanding to zero gives 0 … 45 at unit 5, expanding by <c>|v|/2</c> each
    /// way gives 0 … 80 at unit 20 — a scale on which the single bar reaches barely half the plot.
    /// </remarks>
    [Theory]
    [InlineData(42.0, 0.0, 45.0, 5.0)]
    [InlineData(-42.0, -45.0, 0.0, 5.0)]
    public void Step_2_expands_a_single_value_to_zero(
        double value,
        double min,
        double max,
        double unit)
    {
        ValueScale scale = ValueScaleFactory.Create(new ValueRange(value, value), null, null).Scale;

        scale.Min.ShouldBe(min, 1e-9);
        scale.Max.ShouldBe(max, 1e-9);
        scale.Unit.ShouldBe(unit, 1e-9);
    }

    /// <summary>
    /// Step 2's <c>v = 0</c>: expanding to zero leaves no span at all, and the axis is 0 … 1, which is
    /// not padded.
    /// </summary>
    /// <remarks>
    /// The one arm of step 2 with no extent of its own, and the reason it cannot be left to the
    /// finiteness guard further down: zero is a perfectly finite span. Measured on the rig as part
    /// of the same matrix — data that is all zeros gives 0 … 1 at unit 0.1 on all three families.
    /// </remarks>
    [Fact]
    public void Step_2_gives_zeros_an_axis_of_0_to_1()
    {
        ValueScaleFactory.Create(new ValueRange(0.0, 0.0), null, null)
            .Scale.ShouldBe(new ValueScale(0.0, 1.0, 0.1, false));
    }

    /// <summary>
    /// Step 3: include-zero applies on <em>every</em> family, which is why this method takes no
    /// family argument to get wrong.
    /// </summary>
    /// <remarks>
    /// The "bar/column/area only; line/scatter never" reading was measured false: withholding the
    /// step from line and scatter reproduces 33 of the rig's 45 readings where applying it to all
    /// three reproduces 42 (the unpublished oracle-probe record FS-05-open-1-13 §8). The strongest
    /// pin available for a rule with no flag is the signature itself, so this row asserts the
    /// number and <see cref="ValueScaleFactory.Create"/>'s parameter list asserts the rest.
    /// </remarks>
    [Fact]
    public void Step_3_pulls_the_floor_to_zero_whatever_family_is_being_drawn()
    {
        ValueScale scale = ValueScaleFactory.Create(new ValueRange(95.0, 210.0), null, null).Scale;

        scale.Min.ShouldBe(0.0);
        scale.Max.ShouldBe(250.0, 1e-9);
        scale.Unit.ShouldBe(50.0, 1e-9);
    }

    /// <summary>Step 3's second arm: all-negative data has its ceiling pulled to zero.</summary>
    [Fact]
    public void Step_3_pulls_the_ceiling_to_zero_when_every_value_is_negative()
    {
        ValueScale scale = ValueScaleFactory.Create(new ValueRange(-50.0, -20.0), null, null).Scale;

        scale.Max.ShouldBe(0.0);
        scale.Min.ShouldBe(-60.0, 1e-9);
        scale.Unit.ShouldBe(10.0, 1e-9);
    }

    /// <summary>
    /// §5 step 3's limit: data whose span is at most a sixth of its larger end is not pulled to zero. Every
    /// row is what desktop Excel's own object model answered for a column, a line and an area chart, and
    /// for the two axes of a scatter, over the same two numbers.
    /// </summary>
    [Theory]
    [InlineData(833.0, 1000.0, 0.0, 1200.0, 200.0, 0.0, 1200.0, 200.0)]
    [InlineData(834.0, 1000.0, 750.0, 1050.0, 50.0, 820.0, 1020.0, 20.0)]
    [InlineData(870.0, 1000.0, 800.0, 1050.0, 50.0, 860.0, 1020.0, 20.0)]
    [InlineData(920.0, 1000.0, 880.0, 1020.0, 20.0, 910.0, 1010.0, 10.0)]
    [InlineData(970.0, 1000.0, 955.0, 1005.0, 5.0, 965.0, 1005.0, 5.0)]
    [InlineData(995.0, 1000.0, 992.0, 1001.0, 1.0, 994.0, 1001.0, 1.0)]
    [InlineData(1010.0, 1040.0, 995.0, 1045.0, 5.0, 1005.0, 1045.0, 5.0)]
    [InlineData(41.0, 50.0, 0.0, 60.0, 10.0, 0.0, 60.0, 10.0)]
    [InlineData(42.0, 50.0, 38.0, 52.0, 2.0, 41.0, 51.0, 1.0)]
    [InlineData(125.0, 150.0, 110.0, 155.0, 5.0, 120.0, 155.0, 5.0)]
    [InlineData(98.2, 99.7, 97.0, 100.0, 0.5, 98.0, 99.8, 0.2)]
    [InlineData(43000.0, 43100.0, 42940.0, 43120.0, 20.0, 42980.0, 43120.0, 20.0)]
    [InlineData(-1000.0, -820.0, -1200.0, 0.0, 200.0, -1200.0, 0.0, 200.0)]
    [InlineData(-1000.0, -840.0, -1050.0, -750.0, 50.0, -1020.0, -820.0, 20.0)]
    [InlineData(-1040.0, -1010.0, -1045.0, -995.0, 5.0, -1045.0, -1005.0, 5.0)]
    public void Step_3_leaves_data_far_from_zero_where_it_stands(
        double lowest,
        double highest,
        double min,
        double max,
        double unit,
        double scatterMin,
        double scatterMax,
        double scatterUnit)
    {
        ValueScale scale = ValueScaleFactory.Create(new ValueRange(lowest, highest), null, null).Scale;
        ValueScale scatter = ValueScaleFactory.Create(new ValueRange(lowest, highest), null, null, scatter: true).Scale;

        scale.Min.ShouldBe(min, 1e-9);
        scale.Max.ShouldBe(max, 1e-9);
        scale.Unit.ShouldBe(unit, 1e-9);
        scatter.Min.ShouldBe(scatterMin, 1e-9);
        scatter.Max.ShouldBe(scatterMax, 1e-9);
        scatter.Unit.ShouldBe(scatterUnit, 1e-9);
    }

    /// <summary>Step 4: the pad is skipped at an end that is exactly zero, so the baseline stays put.</summary>
    [Fact]
    public void Step_4_does_not_pad_an_end_that_is_already_zero()
    {
        ValueScale scale = ValueScaleFactory.Create(new ValueRange(720.0, 1600.0), null, null).Scale;

        scale.Min.ShouldBe(0.0);
        scale.Max.ShouldBe(1800.0, 1e-9);
        scale.Unit.ShouldBe(200.0, 1e-9);
        scale.TickCount.ShouldBe(10);
    }

    /// <summary>Steps 5–7 across six decades, which is the whole reason <see cref="ChartMath"/> exists.</summary>
    [Theory]
    [InlineData(0.001, 0.0025, 0.0, 0.003, 0.0005)]
    [InlineData(1000000.0, 2400000.0, 0.0, 3000000.0, 500000.0)]
    [InlineData(-15.0, 40.0, -20.0, 50.0, 10.0)]
    [InlineData(-400.0, 600.0, -600.0, 800.0, 200.0)]
    public void Steps_5_to_7_walk_the_one_two_five_ladder_into_the_five_to_ten_band(
        double dataMin,
        double dataMax,
        double min,
        double max,
        double unit)
    {
        ValueScale scale = ValueScaleFactory.Create(new ValueRange(dataMin, dataMax), null, null).Scale;

        scale.Min.ShouldBe(min, Math.Abs(unit) * 1e-9);
        scale.Max.ShouldBe(max, Math.Abs(unit) * 1e-9);
        scale.Unit.ShouldBe(unit, Math.Abs(unit) * 1e-9);

        int divisions = scale.TickCount - 1;
        divisions.ShouldBeGreaterThanOrEqualTo(5);
        divisions.ShouldBeLessThanOrEqualTo(10);
    }

    /// <summary>
    /// Step 7 on an axis with room for one division: the unit grows until one of them holds the padded data. Zero inside
    /// them is a tick all the same, so −20 … 30 is drawn from −100 to 100 — Excel's own on a chart 70 pt high. Where the
    /// file states an end, the units are counted from it.
    /// </summary>
    [Theory]
    [InlineData(12.0, 20.0, null, 0.0, 50.0, 50.0)]
    [InlineData(-20.0, -12.0, null, -50.0, 0.0, 50.0)]
    [InlineData(-20.0, 30.0, null, -100.0, 100.0, 100.0)]
    [InlineData(-3.0, 900.0, null, -1000.0, 1000.0, 1000.0)]
    [InlineData(-5.0, 15.0, -20.0, -20.0, 30.0, 50.0)]
    public void Step_7_goes_on_until_one_unit_holds_the_data(
        double lowest,
        double highest,
        double? statedMin,
        double min,
        double max,
        double unit)
    {
        ValueScaleFactory.Create(
            new ValueRange(lowest, highest),
            new AxisScaling(statedMin, null, null, false),
            null,
            maxDivisions: 1).Scale.ShouldBe(new ValueScale(min, max, unit, false));
    }

    /// <summary>Step 6: an end that is counted back from a stated one is 0 where the arithmetic of doubles only just misses it.</summary>
    [Theory]
    [InlineData(1.2, 0.2)]
    [InlineData(0.3, 0.1)]
    public void Step_6_ends_an_axis_at_nothing_and_not_beside_it(double greatest, double unit) =>
        ValueScaleFactory.Create(new ValueRange(0.1 * greatest, 0.9 * greatest), new AxisScaling(null, greatest, null, false), unit).Scale.Min.ShouldBe(0.0);

    /// <summary>Step 8: each explicit value replaces its computed one.</summary>
    [Fact]
    public void Step_8_lets_an_explicit_min_max_and_unit_each_override_their_computed_value()
    {
        var data = new ValueRange(20.0, 80.0);

        ValueScaleFactory.Create(data, new AxisScaling(10.0, 90.0, null, false), 40.0)
            .Scale.ShouldBe(new ValueScale(10.0, 90.0, 40.0, false));

        // Only the max stated: the min is still step 3's zero, and the unit the ladder gives 0 … 90.
        ValueScale partial = ValueScaleFactory.Create(
            data,
            new AxisScaling(null, 90.0, null, false),
            null).Scale;
        partial.Max.ShouldBe(90.0);
        partial.Min.ShouldBe(0.0);
    }

    /// <summary>
    /// Step 8's "others recomputed around them": steps 5–7 run again over the span the stated values
    /// make, each stated value held as stated — FS-05 <c>OPEN-36</c>(a)'s reading.
    /// </summary>
    /// <remarks>
    /// Over 20 … 80, whose steps 1–4 leave 0 … 84 and steps 5–7 0 … 90 at 10 — <c>CHT/axis-explicit</c>'s
    /// data. Each row needs the recomputation to come out right: kept as computed, a <c>c:min</c> of
    /// −40 would have drawn fourteen labels at 10, a <c>c:max</c> of 200 twenty-one, a unit of 25 an
    /// axis whose top (90) is no tick of 25, and the stated pair −100 … 150 twenty-six labels at 10.
    /// </remarks>
    [Theory]
    [InlineData(-40.0, null, null, -40.0, 100.0, 20.0)]
    [InlineData(null, 200.0, null, 0.0, 200.0, 20.0)]
    [InlineData(null, null, 25.0, 0.0, 100.0, 25.0)]
    [InlineData(-100.0, 150.0, null, -100.0, 150.0, 50.0)]
    public void Step_8_recomputes_what_the_file_does_not_state_around_what_it_does(
        double? statedMin,
        double? statedMax,
        double? statedUnit,
        double min,
        double max,
        double unit)
    {
        ValueScaleFactory.Create(
            new ValueRange(20.0, 80.0),
            new AxisScaling(statedMin, statedMax, null, false),
            statedUnit).Scale.ShouldBe(new ValueScale(min, max, unit, false));
    }

    /// <summary>
    /// The clauses of <c>OPEN-36</c>(a)'s reading the rows above cannot tell apart: a stated bound is
    /// held even where it is no multiple of the unit, and the units are counted from it, a stated unit is
    /// never stepped, and a unit the file leaves out is walked up step 7's ladder when it cuts the span
    /// into more than ten.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Every bound stated above is already a multiple of the unit it ends up with, and every unit
    /// step 5 recomputes there lands inside the band at its first rung — so snapping a stated bound,
    /// stepping a stated unit and skipping step 7's walk each leave all four of those rows green.
    /// </para>
    /// <para>
    /// <c>c:min −35</c> over 20 … 80: a twentieth of what is between −35 and 80 over it makes 85.75, step 5
    /// gives 20, and −35 is held where a snap would make it −40; the top is seven units above it, 105.
    /// <c>c:min −40</c> with <c>c:majorUnit 25</c>: 86, six of them, 110. <c>c:majorUnit 2</c> alone: 0 … 84
    /// at 2 is forty-two divisions, kept, because step 7 walks a computed unit and this one is the file's. Over
    /// −0.25 … 4.75 a <c>c:max</c> of 100 puts the low end at −5.2625: eleven parts of 10, so step 7 walks to 20.
    /// And from −26 to 85.3 is 111.3, twelve parts of 10.
    /// </para>
    /// </remarks>
    [Theory]
    [InlineData(20.0, 80.0, -35.0, null, null, -35.0, 105.0, 20.0)]
    [InlineData(20.0, 80.0, -40.0, null, 25.0, -40.0, 110.0, 25.0)]
    [InlineData(20.0, 80.0, null, null, 2.0, 0.0, 84.0, 2.0)]
    [InlineData(-0.25, 4.75, null, 100.0, null, -20.0, 100.0, 20.0)]
    [InlineData(20.0, 80.0, -26.0, null, null, -26.0, 94.0, 20.0)]
    public void Step_8_holds_what_the_file_states_and_walks_only_a_unit_it_does_not(
        double dataMin,
        double dataMax,
        double? statedMin,
        double? statedMax,
        double? statedUnit,
        double min,
        double max,
        double unit)
    {
        ValueScaleFactory.Create(
            new ValueRange(dataMin, dataMax),
            new AxisScaling(statedMin, statedMax, null, false),
            statedUnit).Scale.ShouldBe(new ValueScale(min, max, unit, false));
    }

    /// <summary>
    /// A stated end stands in the place of the data's own from step 3 on: the other is padded by a twentieth of what
    /// is between them, and data are far from zero, or not, by what the file says of them. Each row is Excel's own axis.
    /// </summary>
    [Theory]
    [InlineData(41.06, 42.75, 34.0, null, 34.0, 44.0, 1.0)]
    [InlineData(60.0, 97.0, 50.0, null, 50.0, 100.0, 5.0)]
    [InlineData(60.0, 97.0, null, null, 0.0, 120.0, 20.0)]
    [InlineData(60.0, 94.0, -100.0, null, -100.0, 150.0, 50.0)]
    [InlineData(60.0, 94.0, null, null, 0.0, 100.0, 10.0)]
    [InlineData(-94.0, 10.0, null, 50.0, -110.0, 50.0, 20.0)]
    [InlineData(90.0, 95.0, null, 120.0, 0.0, 120.0, 20.0)]
    [InlineData(90.0, 95.0, null, 95.0, 87.0, 95.0, 1.0)]
    [InlineData(90.0, 95.0, 80.0, null, 80.0, 96.0, 2.0)]
    [InlineData(350.0, 390.0, 300.0, null, 300.0, 400.0, 10.0)]
    [InlineData(1200.0, 1950.0, 1000.0, null, 1000.0, 2000.0, 100.0)]
    public void A_stated_end_stands_in_the_place_of_the_datas_own(
        double dataMin,
        double dataMax,
        double? statedMin,
        double? statedMax,
        double min,
        double max,
        double unit)
    {
        ValueScale scale = ValueScaleFactory.Create(new ValueRange(dataMin, dataMax), new AxisScaling(statedMin, statedMax, null, false), null).Scale;

        (scale.Min, scale.Max, scale.Unit).ShouldBe((min, max, unit));
    }

    /// <summary>Step 8's recomputation keeps the <c>c:orientation</c> the file states.</summary>
    [Fact]
    public void A_recomputed_scale_keeps_a_maxMin_orientation()
    {
        ValueScaleFactory.Create(
            new ValueRange(20.0, 80.0),
            new AxisScaling(-40.0, null, null, true),
            null).Scale.ShouldBe(new ValueScale(-40.0, 100.0, 20.0, true));
    }

    /// <summary>
    /// Step 8's crossed pair: a <c>c:min</c> above the <c>c:max</c> is used as stated rather than
    /// reordered, and every position along it is still a finite number.
    /// </summary>
    /// <remarks>
    /// <see cref="ValueScaleFactory"/>'s step-8 remarks give the reason — reordering would draw an
    /// axis the file did not ask for — and <see cref="ValueScale.Position"/>'s guard is what keeps a
    /// negative span from producing NaN coordinates. The tick count is the one tick at the stated
    /// min: a negative division count is clamped there rather than wrapped.
    /// </remarks>
    [Fact]
    public void A_crossed_stated_pair_is_used_as_stated_and_still_maps_to_finite_positions()
    {
        ValueScale scale = ValueScaleFactory.Create(
            new ValueRange(20.0, 80.0),
            new AxisScaling(90.0, 10.0, null, false),
            null).Scale;

        scale.Min.ShouldBe(90.0);
        scale.Max.ShouldBe(10.0);
        scale.TickCount.ShouldBe(1);
        scale.Position(90.0).ShouldBe(0.0);
        scale.Position(10.0).ShouldBe(1.0);
        scale.Position(50.0).ShouldBe(0.5);
    }

    /// <summary>Step 8's <c>c:orientation maxMin</c>: the mapping mirrors and the bounds do not.</summary>
    [Fact]
    public void An_orientation_of_maxMin_mirrors_the_mapping_and_leaves_the_bounds_alone()
    {
        ValueScale forward = ValueScaleFactory.Create(
            new ValueRange(0.0, 100.0),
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
    /// ended at exit 5, with the report that names the deviation never written. FS-05 OPEN-32(q).
    /// </remarks>
    [Fact]
    public void A_span_that_is_not_a_finite_number_falls_back_to_the_scale_of_zeros()
    {
        // The cache route: two ordinary c:v values, no axis attribute anywhere.
        ScaleDecision cached = ValueScaleFactory.Create(new ValueRange(-1e308, 1e308), null, null);

        cached.SpanNotFinite.ShouldBeTrue();
        cached.Scale.ShouldBe(new ValueScale(0.0, 1.0, 0.1, false));

        // Step 8's route: each bound is finite and their difference is not.
        ScaleDecision stated = ValueScaleFactory.Create(
            new ValueRange(10.0, 20.0),
            new AxisScaling(-1e308, 1e308, null, false),
            null);

        stated.SpanNotFinite.ShouldBeTrue();
        stated.Scale.ShouldBe(new ValueScale(0.0, 1.0, 0.1, false));

        // c:orientation is about the axis's direction and survives: the scale is drawn the
        // way round the file asked for.
        ValueScaleFactory.Create(
            new ValueRange(-1e308, 1e308),
            new AxisScaling(null, null, null, true),
            null)
            .Scale.MaxMin.ShouldBeTrue();
    }

    /// <summary>
    /// An axis with room for fewer parts than the largest unit there is would cut it into — a small chart that ends at
    /// 1.7e308 — keeps that unit: the next one is no number.
    /// </summary>
    [Fact]
    public void The_unit_ladder_ends_at_the_last_number()
    {
        ScaleDecision stated = ValueScaleFactory.Create(new ValueRange(0.0, 10.0), new AxisScaling(null, 1.7e308, null, false), null, maxDivisions: 1);
        ScaleDecision cached = ValueScaleFactory.Create(new ValueRange(0.0, 1.6e308), null, null, maxDivisions: 1);

        (stated.Scale.Min, stated.Scale.Max, stated.Scale.TickCount).ShouldBe((0.0, 1.7e308, 2));
        double.IsFinite(stated.Scale.Unit).ShouldBeTrue();
        double.IsFinite(cached.Scale.Unit).ShouldBeTrue();
    }

    /// <summary>The control: bounds an order of magnitude smaller scale normally.</summary>
    /// <remarks>
    /// The fallback above is keyed on the span and not on the size of the numbers — an axis that
    /// runs from −1e300 to 1e300 is drawn, with §5's own ladder and its own labels.
    /// </remarks>
    [Fact]
    public void Bounds_whose_difference_is_finite_are_scaled_however_large_they_are()
    {
        ScaleDecision decision = ValueScaleFactory.Create(new ValueRange(-1e300, 1e300), null, null);

        decision.SpanNotFinite.ShouldBeFalse();
        decision.Scale.Min.ShouldBeLessThan(0.0);
        decision.Scale.Max.ShouldBeGreaterThan(0.0);

        int divisions = decision.Scale.TickCount - 1;
        divisions.ShouldBeGreaterThanOrEqualTo(5);
        divisions.ShouldBeLessThanOrEqualTo(10);
    }

    /// <summary>
    /// §5 step 5: a number so small that a tenth of it is none is as good as zero, and is drawn on a zero's axis —
    /// also when the file states it as an end.
    /// </summary>
    [Theory]
    [InlineData(double.Epsilon)]
    [InlineData(1e-310)]
    [InlineData(-3e-305)]
    public void A_number_too_small_to_divide_has_an_axis(double value)
    {
        ValueScale scale = ValueScaleFactory.Create(new ValueRange(value, value), null, null).Scale;
        (scale.Min, scale.Max, scale.Unit).ShouldBe((0.0, 1.0, 0.1));

        ValueScale stated = ValueScaleFactory.Create(new ValueRange(0.0, 5.0), new AxisScaling(0.0, Math.Abs(value), null, false), null).Scale;
        stated.TickCount.ShouldBe(1);
        double.IsFinite(stated.Position(0.0)).ShouldBeTrue();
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
