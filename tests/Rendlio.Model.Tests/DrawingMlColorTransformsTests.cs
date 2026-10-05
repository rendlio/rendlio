namespace Rendlio.Model.Tests;

/// <summary>
/// FS-01 §6.7.2's last paragraph: the DrawingML transforms the charts module needs —
/// <c>a:tint</c>, <c>a:shade</c>, <c>a:lumMod</c> and <c>a:lumOff</c>.
/// </summary>
/// <remarks>
/// <para>Expected bytes computed independently from the FS formulas, as in
/// <see cref="ColorTransformsTests"/>. The <c>lumMod</c>/<c>lumOff</c> pairs are corroborated from
/// outside the FS: <c>4472C4</c> at <c>lumMod 60 %/lumOff 40 %</c> is <c>8FAADC</c> and at
/// <c>20 %/80 %</c> is <c>DAE3F3</c>, which are the values Excel publishes for "Blue, Accent 1,
/// Lighter 40 %" and "Lighter 80 %".</para>
/// <para>The gamma exponent these tests pin is 2.2, which is FS-01 <b>OPEN-3</b> — whether Excel
/// uses that or the piecewise sRGB curve is undecided, and §6.7.2 says 2.2. When OPEN-3 closes, the
/// tint and shade expectations here move with
/// <see cref="DrawingMlColorTransforms.GammaExponent"/>; the <c>lumMod</c>/<c>lumOff</c> ones do
/// not, because that pair never leaves HSL.</para>
/// </remarks>
public sealed class DrawingMlColorTransformsTests
{
    [Theory]
    [InlineData("4472C4", 50_000, "BFC8E4")]
    [InlineData("FF0000", 50_000, "FFBABA")]
    [InlineData("808080", 50_000, "CCCCCC")]
    public void A_tint_blends_towards_white_in_linearised_light(string source, int value, string expected) =>
        Hex(DrawingMlColorTransforms.Tint(Parse(source), value)).ShouldBe(expected);

    [Theory]
    [InlineData("4472C4")]
    [InlineData("FF0000")]
    [InlineData("000000")]
    public void A_tint_of_a_hundred_percent_leaves_the_colour_where_it_is(string source)
    {
        // lin' = lin·1 + (1 − 1) = lin. Unlike SpreadsheetML's @tint, DrawingML's identity is the
        // MAXIMUM of its range, not zero — which is the confusion this type's split exists to stop.
        Hex(DrawingMlColorTransforms.Tint(Parse(source), DrawingMlColorTransforms.PercentageScale))
            .ShouldBe(source);
    }

    [Theory]
    [InlineData("4472C4")]
    [InlineData("000000")]
    public void A_tint_of_zero_is_white(string source) =>
        DrawingMlColorTransforms.Tint(Parse(source), 0).ShouldBe(Rgba.White);

    [Theory]
    [InlineData("4472C4", 50_000, "32538F")]
    [InlineData("FF0000", 50_000, "BA0000")]
    [InlineData("808080", 50_000, "5D5D5D")]
    public void A_shade_scales_towards_black_in_linearised_light(string source, int value, string expected) =>
        Hex(DrawingMlColorTransforms.Shade(Parse(source), value)).ShouldBe(expected);

    [Theory]
    [InlineData("4472C4")]
    [InlineData("FFFFFF")]
    public void A_shade_of_a_hundred_percent_leaves_the_colour_where_it_is(string source) =>
        Hex(DrawingMlColorTransforms.Shade(Parse(source), DrawingMlColorTransforms.PercentageScale))
            .ShouldBe(source);

    [Theory]
    [InlineData("4472C4")]
    [InlineData("FFFFFF")]
    public void A_shade_of_zero_is_black(string source) =>
        DrawingMlColorTransforms.Shade(Parse(source), 0).ShouldBe(Rgba.Black);

    [Theory]
    [InlineData("4472C4", 60_000, 40_000, "8FAADC")]
    [InlineData("4472C4", 20_000, 80_000, "DAE3F3")]
    [InlineData("FF0000", 60_000, 40_000, "FF6666")]
    [InlineData("FF0000", 20_000, 80_000, "FFCCCC")]
    public void Luminance_modulation_scales_then_offsets_the_HSL_luminance(
        string source,
        int modulation,
        int offset,
        string expected) =>
        Hex(DrawingMlColorTransforms.LuminanceModulation(Parse(source), modulation, offset)).ShouldBe(expected);

    [Fact]
    public void Absent_lumMod_and_lumOff_are_a_hundred_percent_and_zero()
    {
        // The elements are optional, and their absence must be the identity rather than a
        // multiply-by-nothing that collapses the colour to black.
        Rgba source = Parse("4472C4");

        DrawingMlColorTransforms.LuminanceModulation(source, null, null).ShouldBe(source);
        DrawingMlColorTransforms.LuminanceModulation(source, DrawingMlColorTransforms.PercentageScale, 0)
            .ShouldBe(source);
    }

    [Theory]
    [InlineData(0, 0, "000000")]
    [InlineData(100_000, 100_000, "FFFFFF")]
    [InlineData(100_000, 200_000, "FFFFFF")]
    [InlineData(-100_000, 0, "000000")]
    public void A_luminance_that_leaves_the_unit_interval_is_clamped_into_it(
        int modulation,
        int offset,
        string expected)
    {
        // Not an approximation of a rendering decision: ST_Percentage admits a pair whose product
        // leaves [0, 1], and a luminance outside it does not name a colour for §6.7.2 step 3 to
        // convert back.
        Hex(DrawingMlColorTransforms.LuminanceModulation(Parse("4472C4"), modulation, offset))
            .ShouldBe(expected);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(100_001)]
    [InlineData(int.MaxValue)]
    public void A_tint_or_shade_outside_the_schema_range_is_refused(int value)
    {
        // ST_PositiveFixedPercentage runs 0-100000. Outside it the linear-light blend would push a
        // channel past white or below black, so the value is refused at the boundary.
        Should.Throw<ArgumentOutOfRangeException>(() => DrawingMlColorTransforms.Tint(Rgba.Black, value));
        Should.Throw<ArgumentOutOfRangeException>(() => DrawingMlColorTransforms.Shade(Rgba.Black, value));
    }

    [Fact]
    public void Every_transformed_colour_is_opaque()
    {
        Rgba transparent = new(0x4472_C400u);

        DrawingMlColorTransforms.Tint(transparent, 50_000).IsOpaque.ShouldBeTrue();
        DrawingMlColorTransforms.Shade(transparent, 50_000).IsOpaque.ShouldBeTrue();
        DrawingMlColorTransforms.LuminanceModulation(transparent, 60_000, 40_000).IsOpaque.ShouldBeTrue();
    }

    [Fact]
    public void The_gamma_exponent_is_the_one_FS_01_writes()
    {
        // FS-01 OPEN-3's single point of change. Pinned so a silent switch to the piecewise sRGB
        // curve cannot happen without this test and the expectations above moving together.
        DrawingMlColorTransforms.GammaExponent.ShouldBe(2.2);
        DrawingMlColorTransforms.PercentageScale.ShouldBe(100_000);
    }

    private static Rgba Parse(string source)
    {
        Rgba.TryParseRgb(source, out Rgba color).ShouldBeTrue(source);
        return color;
    }

    private static string Hex(Rgba color) =>
        FormattableString.Invariant($"{color.R:X2}{color.G:X2}{color.B:X2}");
}
