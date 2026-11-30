using System.Globalization;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-04 §5.8's ramp, driven directly: the shapes the section refuses, the clamp read as an
/// expression rather than through a fixture's data, and the two branches a workbook cannot reach.
/// </summary>
/// <remarks>
/// <c>ColorScaleFixtureTests</c> asserts §5.8 against committed bytes, which is where the section's
/// answers are pinned. This class covers what a workbook cannot put a value on: a
/// <c>colorScale</c> outside §5.8's <c>m</c> (FS-04 OPEN-30), a domain with no number in it, and
/// step 2's equal-threshold guard — which step 1 answers for every value that would otherwise
/// reach it.
/// </remarks>
public sealed class CfColorScaleTests
{
    private static readonly Rgba Low = Rgba.FromRgb(255, 0, 0);
    private static readonly Rgba Mid = Rgba.FromRgb(0, 255, 0);
    private static readonly Rgba High = Rgba.FromRgb(0, 0, 255);

    [Theory]
    [InlineData(1, 1, "one stop is not a scale")]
    [InlineData(4, 4, "§5.8 defines m as 2 or 3, and states nothing for a fourth")]
    [InlineData(0, 0, "an element stating neither")]
    [InlineData(3, 2, "three thresholds against two colours")]
    [InlineData(2, 3, "two thresholds against three colours")]
    public void A_cfvo_or_colour_count_section_5_8_has_no_m_for_is_refused(
        int valueObjects,
        int colors,
        string what)
    {
        // FS-04 OPEN-30. FS-01's reader keeps these shapes deliberately — ColorScaleSpec holds
        // lists — and hands the decision here, where every way of proceeding would invent a scale
        // the file does not state. Refused, and reported unsupported when the rules are collected.
        var scale = new ColorScaleSpec(
            [.. Enumerable.Repeat(new Cfvo(CfvoType.Min, null, true, null), valueObjects)],
            [.. Enumerable.Repeat(Low, colors)]);

        CfColorScaleRamp.IsApplicable(scale).ShouldBeFalse(what);
        CfColorScaleRamp.Build(scale, Statistics([1d, 2d])).ShouldBeNull(what);
    }

    [Fact]
    public void A_colorScale_element_the_rule_does_not_state_is_refused_on_the_same_terms()
    {
        // A `colorScale` rule whose child element is absent altogether states no cfvo either, so it
        // is the count case with a count of zero rather than a shape of its own.
        CfColorScaleRamp.IsApplicable(null).ShouldBeFalse();
    }

    [Fact]
    public void A_domain_holding_no_number_builds_no_ramp()
    {
        // §4's min and max are undefined over an empty domain, so `min`/`max` cfvos resolve to
        // nothing. That is a rule which was never going to fill a cell — §5.8 fills numeric cells
        // only and a numeric cell the rule covers is inside its own domain — so the null is the
        // absence of a question, not a colour this module declined to compute.
        CfColorScaleRamp.Build(TwoColour(CfvoType.Min, CfvoType.Max), Statistics([])).ShouldBeNull();
    }

    [Theory]

    // §5.8: t_i = clamp(t_i, t_{i−1}, t_{m−1}), ascending. The mid is the only threshold it can
    // move: a 2-colour scale's only clamped index IS m−1, whose clamp is an identity.
    [InlineData(0d, 50d, 100d, new[] { 0d, 50d, 100d }, "already monotone")]
    [InlineData(0d, 500d, 100d, new[] { 0d, 100d, 100d }, "a mid above the max is pulled onto it")]
    [InlineData(10d, -5d, 100d, new[] { 10d, 10d, 100d }, "a mid below the min is pushed onto it")]
    [InlineData(100d, 50d, 10d, new[] { 100d, 10d, 10d }, "a reversed scale leaves the mid on the last")]
    [InlineData(100d, 200d, 10d, new[] { 100d, 10d, 10d }, "reversed, mid above both")]
    public void The_clamp_is_monotone_in_ascending_index(
        double first,
        double second,
        double third,
        double[] expected,
        string what)
    {
        Ramp(first, second, third).Thresholds.ShouldBe(expected, customMessage: what);
    }

    [Fact]
    public void A_two_colour_scale_is_left_alone_by_the_clamp()
    {
        // clamp(t1, t0, t1) is t1 whatever t0 is, so a reversed 2-colour scale keeps both
        // thresholds — and step 1 then answers every value from the max test.
        CfColorScaleRamp ramp = Ramp(100d, 0d);

        ramp.Thresholds.ShouldBe([100d, 0d]);
        ramp.ColorFor(50d).ShouldBe(High, "50 >= t1 = 0");
        ramp.ColorFor(-1d).ShouldBe(Low, "below both");
    }

    [Theory]

    // Step 1's order, on a ramp no clamp touched: the maximum test runs first, so a value that
    // satisfies both — which only a collapsed scale produces — takes c(m−1). FS-04 Open 8.
    [InlineData(5d, 5d, "every threshold equal")]
    [InlineData(5d, 6d, "at the maximum")]
    public void Step_1_answers_the_maximum_before_the_minimum(double lower, double value, string what)
    {
        Ramp(lower, 5d).ColorFor(value).ShouldBe(High, customMessage: what);
    }

    [Fact]
    public void Step_2s_equal_threshold_guard_takes_the_upper_colour()
    {
        // §5.8 step 2: "If t_{i+1} == t_i → use c_{i+1}". Step 1 answers every value that would
        // otherwise reach this — past it, t_i < v <= t_{i+1} — so the guard is exercised through
        // the interval seam rather than through ColorFor, which is the only way to show it does
        // what the section says instead of arguing that it would.
        CfColorScaleRamp ramp = Ramp(0d, 0d, 0d);

        ramp.Between(0, 0d).ShouldBe(Mid, "c_{i+1} of the first interval");
        ramp.Between(1, 0d).ShouldBe(High, "and of the second");
    }

    [Fact]
    public void The_interval_index_is_bounded_by_the_thresholds_it_has()
    {
        // The seam is internal, not unchecked: `lower + 1` has to be an index, so the last
        // threshold is not a lower bound and there is no negative one.
        CfColorScaleRamp ramp = Ramp(0d, 10d, 20d);

        Should.Throw<ArgumentOutOfRangeException>(() => ramp.Between(2, 15d));
        Should.Throw<ArgumentOutOfRangeException>(() => ramp.Between(-1, 15d));
    }

    [Theory]

    // §5.8 step 3, one channel at a time over a black-to-white ramp so the fraction IS the channel
    // value. The three midpoints are where the mode shows: 0.5 lands on 127.5 for a 0..255 pair,
    // which both modes send to 128, so the discriminating pairs are the odd-width ones below.
    [InlineData(0d, 0, "f = 0")]
    [InlineData(1d, 255, "f = 1")]
    [InlineData(0.5d, 128, "127.5, where the two modes agree")]
    [InlineData(0.2d, 51, "51 exactly")]
    [InlineData(0.001d, 0, "rounds down to nothing")]
    [InlineData(0.999d, 255, "rounds up to everything")]
    public void The_interpolation_is_per_channel_in_8_bit_sRGB(double fraction, byte expected, string what)
    {
        // A 0..1 ramp between black and white, so v IS f and the expected channel is the whole
        // answer; all three channels move together, which is what makes a per-channel mistake a
        // difference in one of them.
        Build([0d, 1d], [Rgba.FromRgb(0, 0, 0), Rgba.FromRgb(255, 255, 255)])
            .Between(0, fraction)
            .ShouldBe(Rgba.FromRgb(expected, expected, expected), customMessage: what);
    }

    [Theory]

    // The midpoint mode, isolated: an odd-width channel pair puts f = 0.5 on x.5 with an EVEN
    // floor, which is exactly where half-to-even — .NET's default — and half-away-from-zero part.
    [InlineData(0, 253, 127, "126.5")]
    [InlineData(0, 249, 125, "124.5")]
    [InlineData(2, 255, 129, "128.5")]
    [InlineData(0, 1, 1, "0.5")]
    public void A_channel_landing_on_a_half_rounds_away_from_zero(
        byte from,
        byte to,
        byte expected,
        string what)
    {
        Build([0d, 2d], [Rgba.FromRgb(from, 0, 0), Rgba.FromRgb(to, 0, 0)])
            .Between(0, 1d)
            .R
            .ShouldBe(expected, customMessage: what);
    }

    [Fact]
    public void An_interpolated_colour_is_opaque_whatever_the_endpoints_carry()
    {
        // §5.8 states "alpha 255" for the interpolation. FS-01 §6.7 has already resolved every
        // stated colour opaque, so the two readings agree on any real workbook — but the section
        // says it, and this is where it is said.
        Build([0d, 2d], [new Rgba(0xFF000000u), new Rgba(0x00FF0000u)])
            .Between(0, 1d)
            .IsOpaque
            .ShouldBeTrue();
    }

    [Fact]
    public void Build_refuses_a_null_argument()
    {
        Should.Throw<ArgumentNullException>(
            () => CfColorScaleRamp.Build(null!, Statistics([1d])));
        Should.Throw<ArgumentNullException>(
            () => CfColorScaleRamp.Build(TwoColour(CfvoType.Min, CfvoType.Max), null!));
    }

    /// <summary>
    /// A ramp over literal thresholds, coloured so that <c>c0</c> is always <see cref="Low"/> and
    /// <c>c(m−1)</c> always <see cref="High"/> whichever arity it has.
    /// </summary>
    private static CfColorScaleRamp Ramp(params double[] thresholds) =>
        Build(thresholds, thresholds.Length == 2 ? [Low, High] : [Low, Mid, High]);

    /// <summary>A ramp over literal thresholds and stated colours.</summary>
    /// <remarks>
    /// Built through <see cref="CfColorScaleRamp.Build"/> over <c>num</c> cfvos rather than through
    /// a constructor of its own: §4 resolves a <c>num</c> to its <c>@val</c> unchanged, so the
    /// thresholds are the literals below and the clamp is still the section's rather than the
    /// test's.
    /// </remarks>
    private static CfColorScaleRamp Build(double[] thresholds, Rgba[] colors) =>
        CfColorScaleRamp
            .Build(
                new ColorScaleSpec(
                    [.. thresholds.Select(static value => new Cfvo(CfvoType.Num, value, true, null))],
                    colors),
                Statistics([]))
            .ShouldNotBeNull();

    /// <summary>A two-stop scale over the two cfvo types named, coloured Low then High.</summary>
    private static ColorScaleSpec TwoColour(CfvoType first, CfvoType second) => new(
        [new Cfvo(first, null, true, null), new Cfvo(second, null, true, null)],
        [Low, High]);

    /// <summary>§4 statistics over one column holding the given numbers, and one cell that is not.</summary>
    /// <remarks>
    /// Hand-built for the reason <see cref="CfSheet"/> gives: §5.8 reads a threshold and nothing
    /// about where the number came from. The text cell at A1 is what gives an <em>empty</em>
    /// argument a domain at all — §4 clips to the sheet's used range, and a sheet with no cell in
    /// it has none — so "V is empty" is stated as the section states it, values excluded rather
    /// than cells absent.
    /// </remarks>
    private static CfRangeStatistics Statistics(double[] values) => CfSheet.Over(
        CfSheet.Of(
        [
            ("A1", new CellValue.Text(RichText.Plain("not a number"))),
            .. values.Select(static (value, index) => (
                string.Create(CultureInfo.InvariantCulture, $"A{index + 2}"),
                (CellValue)new CellValue.Number(value))),
        ]),
        CfSheet.Range("A1", "A100"));
}
