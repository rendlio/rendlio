namespace Rendlio.Model;

/// <summary>
/// The DrawingML colour transforms FS-01 §6.7.2's last paragraph specifies, as a helper for the
/// charts and drawings modules: <c>a:tint</c>, <c>a:shade</c>, <c>a:lumMod</c> and <c>a:lumOff</c>.
/// </summary>
/// <remarks>
/// <para><b>Distinct from <see cref="ColorTransforms"/>.</b> SpreadsheetML's <c>@tint</c> is a
/// signed luminance transform in HSL (§6.7.2 steps 1–4); DrawingML's <c>a:tint</c> is an unsigned
/// blend towards white in linearised light. The format gives the two the same name and nothing
/// else, so they live in separate types and neither calls the other's tint.</para>
/// <para><b>The 2.2 exponent is FS-01 OPEN-3 and is implemented as written.</b> §6.7.2 specifies
/// "linearise each channel <c>lin = (c/255)^2.2</c> … re-encode <c>c' = 255·lin'^(1/2.2)</c>", and
/// records that whether that fixed exponent or the piecewise sRGB transfer curve matches Excel is
/// undecided (discovery task: render themed chart fills, sample the oracle PDF, pick the formula
/// within ΔE &lt; 1). This type implements 2.2 exactly as the FS writes it and carries no fixture
/// obligation until OPEN-3 closes; when it does, <see cref="GammaExponent"/> is the one constant
/// that moves.</para>
/// <para>FS-01 §6.7.2 also names <c>a:satMod</c> and <c>a:alpha</c> in its list of transforms but
/// gives no formula for either, so neither is implemented here — writing one would be inventing a
/// rule the FS does not state.</para>
/// </remarks>
public static class DrawingMlColorTransforms
{
    /// <summary>
    /// The denominator of DrawingML's percentage attributes: <c>@val</c> is in thousandths of a
    /// percent, so <c>100000</c> is 100 % (ECMA-376 <c>ST_Percentage</c>).
    /// </summary>
    public const int PercentageScale = 100_000;

    /// <summary>
    /// The gamma exponent of §6.7.2's linearise/re-encode pair. <b>FS-01 OPEN-3</b>: the fixed
    /// 2.2 the FS writes may not be what Excel uses, and this constant is the single place a
    /// resolution would change.
    /// </summary>
    public const double GammaExponent = 2.2;

    /// <summary>Applies an <c>a:tint</c> — a blend towards white in linearised light (§6.7.2).</summary>
    /// <param name="color">The colour to transform.</param>
    /// <param name="value">
    /// The <c>@val</c> attribute in thousandths of a percent, <c>0</c>–<see cref="PercentageScale"/>
    /// (<c>ST_PositiveFixedPercentage</c>). <see cref="PercentageScale"/> leaves the colour where
    /// it is; <c>0</c> takes it to white.
    /// </param>
    /// <returns>The transformed colour, opaque.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="value"/> is outside <c>ST_PositiveFixedPercentage</c>.
    /// </exception>
    public static Rgba Tint(Rgba color, int value)
    {
        double factor = FixedPercentage(value, nameof(value));
        return PerChannelInLinearLight(color, linear => (linear * factor) + (1.0 - factor));
    }

    /// <summary>Applies an <c>a:shade</c> — a scale towards black in linearised light (§6.7.2).</summary>
    /// <param name="color">The colour to transform.</param>
    /// <param name="value">
    /// The <c>@val</c> attribute in thousandths of a percent, <c>0</c>–<see cref="PercentageScale"/>
    /// (<c>ST_PositiveFixedPercentage</c>). <see cref="PercentageScale"/> leaves the colour where
    /// it is; <c>0</c> takes it to black.
    /// </param>
    /// <returns>The transformed colour, opaque.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="value"/> is outside <c>ST_PositiveFixedPercentage</c>.
    /// </exception>
    public static Rgba Shade(Rgba color, int value)
    {
        double factor = FixedPercentage(value, nameof(value));
        return PerChannelInLinearLight(color, linear => linear * factor);
    }

    /// <summary>
    /// Applies <c>a:lumMod</c> and <c>a:lumOff</c>, which §6.7.2 puts on the HSL luminance:
    /// <c>L' = L·mod + off</c>.
    /// </summary>
    /// <param name="color">The colour to transform.</param>
    /// <param name="luminanceModulation">
    /// <c>a:lumMod/@val</c> in thousandths of a percent, or <see langword="null"/> when the element
    /// is absent — which is <see cref="PercentageScale"/>, leaving luminance scaled by 1.
    /// </param>
    /// <param name="luminanceOffset">
    /// <c>a:lumOff/@val</c> in thousandths of a percent, or <see langword="null"/> when the element
    /// is absent — which is 0.
    /// </param>
    /// <returns>The transformed colour, opaque.</returns>
    /// <remarks>
    /// The resulting luminance is clamped into <c>[0, 1]</c>. That is not an approximation of a
    /// rendering decision but the domain of the space: <c>ST_Percentage</c> admits a
    /// <c>mod</c>/<c>off</c> pair whose product leaves the unit interval, and a luminance outside
    /// it does not name a colour for §6.7.2's step 3 to convert back.
    /// </remarks>
    public static Rgba LuminanceModulation(Rgba color, int? luminanceModulation, int? luminanceOffset)
    {
        double modulation = (luminanceModulation ?? PercentageScale) / (double)PercentageScale;
        double offset = (luminanceOffset ?? 0) / (double)PercentageScale;

        var hsl = ColorTransforms.ToHsl(color);
        double luminance = Math.Clamp((hsl.Luminance * modulation) + offset, 0.0, 1.0);
        return ColorTransforms.FromHsl(hsl with { Luminance = luminance });
    }

    // Linearise, apply, re-encode — §6.7.2's three steps, once per channel. The channel rounding
    // is §6.7.2 step 4's (round(255·x), half away from zero); the section states no separate
    // rounding rule for the DrawingML re-encode, and FS-01 gives no second one to choose from.
    private static Rgba PerChannelInLinearLight(Rgba color, Func<double, double> transform) =>
        Rgba.FromRgb(
            Reencode(transform(Linearise(color.R))),
            Reencode(transform(Linearise(color.G))),
            Reencode(transform(Linearise(color.B))));

    private static double Linearise(byte channel) => Math.Pow(channel / 255.0, GammaExponent);

    private static byte Reencode(double linear) =>
        ColorTransforms.Channel(Math.Pow(Math.Clamp(linear, 0.0, 1.0), 1.0 / GammaExponent));

    private static double FixedPercentage(int value, string parameterName)
    {
        if (value is < 0 or > PercentageScale)
        {
            throw new ArgumentOutOfRangeException(
                parameterName,
                value,
                $"ST_PositiveFixedPercentage runs 0-{PercentageScale} (FS-01 §6.7.2).");
        }

        return value / (double)PercentageScale;
    }
}
