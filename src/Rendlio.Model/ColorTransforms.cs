namespace Rendlio.Model;

/// <summary>
/// A colour in HSL, the space FS-01 §6.7.2's tint algorithm works in: hue in degrees over
/// <c>[0, 360)</c>, saturation and luminance over <c>[0, 1]</c>.
/// </summary>
/// <param name="Hue">Hue in degrees, <c>0</c> for an achromatic colour.</param>
/// <param name="Saturation">Saturation, <c>0</c> for an achromatic colour.</param>
/// <param name="Luminance">Luminance.</param>
/// <remarks>
/// Internal on purpose. The public contract of §6.7.2 is the mapping from an sRGB colour and a
/// <c>@tint</c> to another sRGB colour; the intermediate space is how that mapping is computed,
/// not something a caller chooses. Keeping it internal means the arithmetic is exercised through
/// <see cref="ColorTransforms.ApplyTint(Rgba, double)"/> and
/// <see cref="DrawingMlColorTransforms"/>, which is what the FS specifies.
/// </remarks>
internal readonly record struct Hsl(double Hue, double Saturation, double Luminance);

/// <summary>
/// FS-01 §6.7.2's SpreadsheetML <c>@tint</c> algorithm, implemented exactly as the section writes
/// it.
/// </summary>
/// <remarks>
/// Not to be confused with <see cref="DrawingMlColorTransforms"/>. SpreadsheetML's <c>@tint</c> is
/// a signed luminance transform in HSL; DrawingML's <c>a:tint</c> is an unsigned blend in
/// linearised light. They share a name in the format and nothing else, and conflating them is the
/// trap this split exists to close.
/// </remarks>
public static class ColorTransforms
{
    /// <summary>
    /// Applies a SpreadsheetML <c>@tint</c> to a colour (FS-01 §6.7.2).
    /// </summary>
    /// <param name="color">The theme slot's colour.</param>
    /// <param name="tint">
    /// The <c>@tint</c> attribute value, <c>t ∈ [−1, 1]</c>. Zero returns the colour unchanged,
    /// negative darkens, positive lightens.
    /// </param>
    /// <returns>The tinted colour, opaque.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="tint"/> is outside <c>[−1, 1]</c> or is not a number. §6.7.2 declares the
    /// domain; a value outside it is the caller's to report (<see cref="ColorResolver"/> does, with
    /// W2010) rather than something to silently clamp here.
    /// </exception>
    /// <remarks>
    /// The four steps are §6.7.2's, in its order and with its formulas: RGB→HSL, the luminance
    /// transform, HSL→RGB by sextant, then <c>round(255·x)</c> half away from zero. Hue and
    /// saturation are carried through untouched — only luminance moves.
    /// </remarks>
    public static Rgba ApplyTint(Rgba color, double tint)
    {
        if (double.IsNaN(tint) || tint < -1.0 || tint > 1.0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(tint),
                tint,
                "FS-01 §6.7.2 declares @tint over [-1, 1].");
        }

        if (tint == 0.0)
        {
            // Step 2's t = 0 arm. Short-circuited rather than computed, because a round trip
            // through HSL is not the identity for every colour once the channels are re-rounded,
            // and "0 = unchanged" is what §6.7.2 says.
            return color.ToOpaque();
        }

        Hsl hsl = ToHsl(color);

        // Step 2: t < 0 darkens towards black, t > 0 lightens towards white.
        double luminance = tint < 0.0
            ? hsl.Luminance * (1.0 + tint)
            : (hsl.Luminance * (1.0 - tint)) + tint;

        return FromHsl(hsl with { Luminance = luminance });
    }

    /// <summary>Step 1 of §6.7.2: sRGB channels over <c>[0, 1]</c> to HSL.</summary>
    /// <param name="color">The colour.</param>
    /// <returns>The colour in HSL.</returns>
    internal static Hsl ToHsl(Rgba color)
    {
        double red = color.R / 255.0;
        double green = color.G / 255.0;
        double blue = color.B / 255.0;

        double max = Math.Max(red, Math.Max(green, blue));
        double min = Math.Min(red, Math.Min(green, blue));
        double chroma = max - min;
        double luminance = (max + min) / 2.0;

        if (chroma == 0.0)
        {
            return new Hsl(0.0, 0.0, luminance);
        }

        // The denominator is positive whenever chroma is: L reaches 0 or 1 only when max == min,
        // which is the achromatic branch above.
        double saturation = chroma / (1.0 - Math.Abs((2.0 * luminance) - 1.0));

        // §6.7.2 tests max against r, then g, then b, so a tie takes the first — which is the
        // same hue either way, since two equal maxima put the colour on a sextant boundary.
        double hue = max == red ? 60.0 * Modulo((green - blue) / chroma, 6.0)
            : max == green ? 60.0 * (((blue - red) / chroma) + 2.0)
            : 60.0 * (((red - green) / chroma) + 4.0);

        return new Hsl(hue, saturation, luminance);
    }

    /// <summary>Steps 3 and 4 of §6.7.2: HSL back to an opaque sRGB colour.</summary>
    /// <param name="hsl">The colour in HSL.</param>
    /// <returns>The colour, opaque.</returns>
    internal static Rgba FromHsl(Hsl hsl)
    {
        double luminance = hsl.Luminance;
        double chroma = (1.0 - Math.Abs((2.0 * luminance) - 1.0)) * hsl.Saturation;
        double sextant = hsl.Hue / 60.0;
        double second = chroma * (1.0 - Math.Abs(Modulo(sextant, 2.0) - 1.0));
        double offset = luminance - (chroma / 2.0);

        (double red, double green, double blue) = sextant switch
        {
            >= 0.0 and < 1.0 => (chroma, second, 0.0),
            >= 1.0 and < 2.0 => (second, chroma, 0.0),
            >= 2.0 and < 3.0 => (0.0, chroma, second),
            >= 3.0 and < 4.0 => (0.0, second, chroma),
            >= 4.0 and < 5.0 => (second, 0.0, chroma),

            // [5,6) is §6.7.2's last sextant. It is also the arm a hue that floating-point
            // arithmetic pushed to exactly 6.0 lands in, which is the same colour as hue 0 on the
            // other side of the wrap.
            _ => (chroma, 0.0, second),
        };

        return Rgba.FromRgb(Channel(red + offset), Channel(green + offset), Channel(blue + offset));
    }

    /// <summary>Step 4 of §6.7.2: <c>round(255·x)</c>, half away from zero.</summary>
    /// <param name="value">The channel over <c>[0, 1]</c>.</param>
    /// <returns>The channel byte.</returns>
    /// <remarks>
    /// The clamp is a floating-point guard, not a rule. §6.7.2's algebra keeps every channel
    /// inside <c>[0, 1]</c> for any <c>t ∈ [−1, 1]</c> — the offset <c>L' − C'/2</c> and the peak
    /// <c>L' + C'/2</c> are bounded by 0 and 1 on both halves of the luminance range — so the
    /// clamp can only ever absorb a last-bit rounding error, never a genuine out-of-range value.
    /// Without it a <c>-1e-17</c> channel would cast to 255 rather than 0.
    /// </remarks>
    internal static byte Channel(double value) =>
        (byte)Math.Clamp(Math.Round(255.0 * value, MidpointRounding.AwayFromZero), 0.0, 255.0);

    // The mathematical modulo, not C#'s remainder: (g-b)/C is negative for a third of the hue
    // circle, and `%` would return a negative hue there.
    private static double Modulo(double value, double divisor)
    {
        double remainder = value % divisor;
        return remainder < 0.0 ? remainder + divisor : remainder;
    }
}
