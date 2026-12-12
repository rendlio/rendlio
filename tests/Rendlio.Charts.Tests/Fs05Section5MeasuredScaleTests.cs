namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §5's own measured readings, replayed through <see cref="ValueScaleFactory"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why this exists beside <see cref="ValueScaleTests"/>.</b> That class asserts the numbers the
/// ladder produces, chosen so each row turns on one step; every one of its expectations was written
/// by reading the code's own arithmetic back. This class takes its expectations from **FS-05 §5's
/// prose alone** — every row below is a `(dMin, dMax) → (axisMin, axisMax, unit)` triple the section
/// states in words, each of which RE-1240 measured on the FS-13 rig at build 16.0.20326 and recorded
/// in `the unpublished oracle-probe record FS-05-open-1-13` §8. A constant that drifts from the section
/// it cites cannot move both, so this is the pin that catches it.
/// </para>
/// <para>
/// <b>Not a transcription of the fixtures' tables either.</b> `CHT/axis-autoscale-matrix` asserts
/// labels off a rendered page and its README works the same steps by hand; both are derived from
/// the implementation's reading of §5, so neither can witness that the reading is the section's.
/// The rows here are quoted, sentence by sentence, in each case's comment.
/// </para>
/// </remarks>
public sealed class Fs05Section5MeasuredScaleTests
{
    /// <summary>
    /// The triples §5 states. Column order: dMin, dMax, axisMin, axisMax, unit, the sentence.
    /// </summary>
    /// <remarks>
    /// A <see langword="null"/> data range is step 1's "no data" arm; every other row is a range.
    /// </remarks>
    public static TheoryData<double?, double?, double, double, double, string> MeasuredReadings => new()
    {
        // §5 step 1: "No data → axisMin 0, axisMax 1, unit 0.1; go to step 8."
        { null, null, 0.0, 1.0, 0.1, "step 1, no data at all" },

        // §5 step 1's parenthetical: "Measured: data that is all zeros gives 0 … 1 at unit 0.1 on
        // all three families" — and step 2's list ends "v = 0 → step 1's empty scale".
        { 0.0, 0.0, 0.0, 1.0, 0.1, "step 1, data that is all zeros" },

        // §5 step 2: "Measured: v = 7 → 0 … 8 at unit 1".
        { 7.0, 7.0, 0.0, 8.0, 1.0, "step 2, a single 7" },

        // §5 step 2: "v = 1500 → 0 … 1600 at unit 200".
        { 1500.0, 1500.0, 0.0, 1600.0, 200.0, "step 2, a single 1500" },

        // §5 step 2: "a single point of 42 → 0 … 45 at unit 5". This is `CHT/axis-autoscale-matrix`'s
        // own `Single` sheet, whose data is 42.
        { 42.0, 42.0, 0.0, 45.0, 5.0, "step 2, a single 42" },

        // §5 step 4: "data of 10 … 40 pads from the zero step 3 forced, 40 → 42 → 45 at unit 5".
        { 10.0, 40.0, 0.0, 45.0, 5.0, "steps 3-7, data of 10 to 40" },

        // §5 step 3: "it is this step that puts 0 … 45 under data of 10 … 40 and −45 … 0 over data
        // of −40 … −10".
        { -40.0, -10.0, -45.0, 0.0, 5.0, "step 3's second arm, data of -40 to -10" },

        // §5 step 4: "480 000 → 504 000 → 600 000 at unit 100 000". The section names the maximum
        // only; step 3 forces the floor to zero, so any positive minimum gives the same axis.
        { 120000.0, 480000.0, 0.0, 600000.0, 100000.0, "steps 3-7, six decades up" },

        // §5 step 4: "0.004 → 0.0042 → 0.0045 at unit 0.0005", read the same way.
        { 0.001, 0.004, 0.0, 0.0045, 0.0005, "steps 3-7, three decades down" },
    };

    [Theory]
    [MemberData(nameof(MeasuredReadings))]
    public void The_scale_is_the_one_section_5_states_for_this_data(
        double? dataMin,
        double? dataMax,
        double min,
        double max,
        double unit,
        string because)
    {
        ValueRange? data = dataMin is { } low && dataMax is { } high ? new ValueRange(low, high) : null;

        // §5 step 3 as it now reads — "Include-zero, on every family" — so there is no family flag
        // to pass, and the scatter and line rows the section's own sentence covers take the same
        // call as the bar ones.
        ValueScale scale = ValueScaleFactory.Create(data, null, null).Scale;

        double tolerance = Math.Abs(unit) * 1e-9;
        scale.Unit.ShouldBe(unit, tolerance, because);
        scale.Min.ShouldBe(min, tolerance, because);
        scale.Max.ShouldBe(max, tolerance, because);
    }

    /// <summary>
    /// §5 step 7: "the measured band 5–10 … falls out of step 5 rather than being imposed here",
    /// and "There is no lower clause".
    /// </summary>
    /// <remarks>
    /// Asserted over the same rows rather than over invented ones, because the band is a property of
    /// step 5's divisor: a divisor of five leaves `span/u > 2` and hence a count that can fall to
    /// three, which is what a walk-down clause would then be needed to rescue.
    /// </remarks>
    [Theory]
    [MemberData(nameof(MeasuredReadings))]
    public void The_division_count_is_inside_section_5_step_7s_band(
        double? dataMin,
        double? dataMax,
        double min,
        double max,
        double unit,
        string because)
    {
        _ = min;
        _ = max;
        _ = unit;

        ValueRange? data = dataMin is { } low && dataMax is { } high ? new ValueRange(low, high) : null;
        ValueScale scale = ValueScaleFactory.Create(data, null, null).Scale;

        int divisions = scale.TickCount - 1;
        divisions.ShouldBeGreaterThanOrEqualTo(5, because);
        divisions.ShouldBeLessThanOrEqualTo(10, because);
    }
}
