using System.Globalization;

namespace Rendlio.Model.Tests;

/// <summary>
/// FS-01 §6.7.2's SpreadsheetML <c>@tint</c> algorithm.
/// </summary>
/// <remarks>
/// The expected bytes below were computed from §6.7.2's four steps by a second, independent
/// implementation rather than read back from Rendlio, so these are comparisons and not
/// tautologies. Two of them are corroborated from outside the FS as well: <c>4472C4</c> at
/// <c>t = −0.25</c> is <c>2F5597</c> and at <c>t = −0.5</c> is <c>203864</c>, which are the values
/// Excel's own colour picker publishes for "Blue, Accent 1, Darker 25 %/50 %".
/// </remarks>
public sealed class ColorTransformsTests
{
    [Theory]
    [InlineData("FF0000", -0.5, "800000")]
    [InlineData("FF0000", -0.25, "BF0000")]
    [InlineData("FF0000", 0.25, "FF4040")]
    [InlineData("FF0000", 0.5, "FF8080")]
    [InlineData("00FF00", -0.5, "008000")]
    [InlineData("00FF00", 0.5, "80FF80")]
    [InlineData("0000FF", -0.5, "000080")]
    [InlineData("0000FF", 0.5, "8080FF")]
    [InlineData("808080", -0.5, "404040")]
    [InlineData("808080", 0.5, "C0C0C0")]
    [InlineData("4472C4", -0.5, "203864")]
    [InlineData("4472C4", -0.25, "2F5597")]
    [InlineData("4472C4", 0.25, "7395D3")]
    [InlineData("4472C4", 0.5, "A2B9E2")]
    public void A_tint_moves_luminance_and_nothing_else(string source, double tint, string expected)
    {
        // All three primaries and one achromatic value: the hue formula has three arms selected by
        // which channel is the maximum, plus the C = 0 short circuit, and a bug in any one of them
        // is invisible from a single colour.
        Tint(source, tint).ShouldBe(expected);
    }

    [Fact]
    public void A_tint_of_zero_is_the_colour_unchanged()
    {
        // §6.7.2 step 2's "t = 0 → L' = L". Asserted across a spread rather than one value,
        // because a round trip through HSL is not the identity for every colour once the channels
        // are re-rounded — which is why the implementation short-circuits instead of computing it.
        string[] sources = ["FF0000", "4472C4", "010203", "FEFDFC", "808080", "000000", "FFFFFF"];

        foreach (string source in sources)
        {
            Tint(source, 0.0).ShouldBe(source, source);
        }
    }

    [Theory]
    [InlineData("FF0000")]
    [InlineData("4472C4")]
    [InlineData("808080")]
    [InlineData("FFFFFF")]
    public void A_tint_of_minus_one_is_black(string source) => Tint(source, -1.0).ShouldBe("000000");

    [Theory]
    [InlineData("FF0000")]
    [InlineData("4472C4")]
    [InlineData("808080")]
    [InlineData("000000")]
    public void A_tint_of_plus_one_is_white(string source) => Tint(source, 1.0).ShouldBe("FFFFFF");

    [Theory]
    [InlineData("000000", -0.5, "000000")]
    [InlineData("FFFFFF", 0.5, "FFFFFF")]
    [InlineData("FFFFFF", -0.5, "808080")]
    [InlineData("000000", 0.5, "808080")]
    public void The_achromatic_short_circuit_keeps_a_grey_grey(string source, double tint, string expected)
    {
        // C = 0 sets S = 0 and H = 0, so the sextant arithmetic must return the luminance in all
        // three channels. Black and white are the two values where a division by chroma would
        // otherwise produce a NaN.
        Tint(source, tint).ShouldBe(expected);
    }

    [Fact]
    public void Every_tinted_colour_is_opaque()
    {
        // §6.7: "alpha forced FF". The tint path builds a new colour from three channels, so it is
        // the one place the alpha could be lost — and the source below is deliberately transparent.
        double[] tints = [-1.0, -0.5, -0.25, 0.0, 0.25, 0.5, 1.0];

        foreach (double tint in tints)
        {
            ColorTransforms.ApplyTint(new Rgba(0x4472_C400u), tint)
                .IsOpaque.ShouldBeTrue(tint.ToString(CultureInfo.InvariantCulture));
        }
    }

    [Fact]
    public void The_same_input_tints_to_the_same_bytes_twice()
    {
        // FS-00 §3 R4. Nothing here reads a clock or a culture, and this pins that the arithmetic
        // carries no state between calls either.
        var source = Rgba.FromRgb(0x44, 0x72, 0xC4);

        for (int repeat = 0; repeat < 2; repeat++)
        {
            ColorTransforms.ApplyTint(source, -0.25).ShouldBe(Rgba.FromRgb(0x2F, 0x55, 0x97));
            ColorTransforms.ApplyTint(source, 0.5).ShouldBe(Rgba.FromRgb(0xA2, 0xB9, 0xE2));
        }
    }

    [Theory]
    [InlineData(-1.0000001)]
    [InlineData(1.0000001)]
    [InlineData(2.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void A_tint_outside_the_declared_domain_is_refused(double tint)
    {
        // §6.7.2 gives the algorithm over [-1, 1] only. Outside it the luminance transform leaves
        // the unit interval and step 3's `1 - |2L' - 1|` goes negative, so the arithmetic has no
        // meaning — clamping would invent one. The reported fallback is the caller's: the resolver
        // reads such a value as tint 0 and flags it (W2010).
        Should.Throw<ArgumentOutOfRangeException>(() => ColorTransforms.ApplyTint(Rgba.Black, tint));
    }

    private static string Tint(string source, double tint)
    {
        Rgba.TryParseRgb(source, out Rgba color).ShouldBeTrue(source);

        Rgba tinted = ColorTransforms.ApplyTint(color, tint);
        return FormattableString.Invariant($"{tinted.R:X2}{tinted.G:X2}{tinted.B:X2}");
    }
}
