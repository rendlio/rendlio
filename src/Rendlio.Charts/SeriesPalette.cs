using Rendlio.Model;

namespace Rendlio.Charts;

/// <summary>
/// FS-05 §7's series colour cycle: <c>k = j mod 6</c> over the theme accents, with the darker and
/// lighter luminance variants of <c>r = floor(j/6) mod 3</c> above them.
/// </summary>
/// <remarks>
/// <para>
/// <b>The cycle's period is eighteen</b> — six accents by three variants — and §7's <b>Open 3</b>,
/// which asked for the two variants' factors, is struck: an 18-series line chart was drawn on the
/// rig at build 16.0.20326 and all twelve variant colours reproduce exactly
/// (the unpublished oracle-probe record FS-05-open-1-13 §6). The rule that fits them is
/// <b>DrawingML's own <c>a:lumMod</c>/<c>a:lumOff</c></b> — convert to HSL, scale the luminance,
/// keep hue and saturation, convert back — which is why this type calls FS-01 §6.7.2's
/// implementation of that step rather than carrying arithmetic of its own. §7's table gives the
/// markup beside the transform for the same reason: the two are one operation.
/// </para>
/// <para>
/// <b>Darker comes before lighter, and the transform is not per-channel.</b> Both were the other way
/// round here until the rig ran, and both were wrong by more than a rounding: §7's superseded
/// formulas applied to accent1 <c>#156082</c> give <c>#73A0B4</c> and <c>#104862</c> where Excel
/// draws <c>#0D3A4E</c> and <c>#1F8EC0</c>. The measurement is also, in passing, a data point FS-01
/// <b>OPEN-3</b> does not have: the fit is computed directly on the sRGB byte values with no
/// linearisation, and had Excel linearised, accent2's <c>r = 1</c> would not be <c>#994010</c>.
/// </para>
/// <para>
/// <b>A workbook with no theme is FS-05 <c>OPEN-32</c>.</b> §7 names the accents and FS-05 states no
/// fallback for a package that declares no theme part — <c>spec/fixtures/CHT/detect-families</c> is
/// one, and FS-01 §6.7 rule 5 answers only for a <em>colour</em> that references a slot, not for a
/// rule whose whole input is the scheme. The documented fallback, implemented here: the cycle keeps
/// its shape and loses its accents, so every <c>k</c> resolves to §7's own text colour
/// sRGB(89, 89, 89) and the <c>r</c> variants still separate three bands of it. The chart draws,
/// deterministically, in grey; <see cref="ChartRenderer"/> reports <c>F-CHT-series-colors</c>
/// <c>approximated</c> for it rather than leaving the deviation silent (FS-00 §7). Nothing is
/// invented: every colour on that path is a colour §7 itself states.
/// </para>
/// </remarks>
internal static class SeriesPalette
{
    /// <summary>The accent slots §7 cycles, in <c>k</c> order.</summary>
    private static readonly ThemeColorSlot[] Accents =
    [
        ThemeColorSlot.Accent1,
        ThemeColorSlot.Accent2,
        ThemeColorSlot.Accent3,
        ThemeColorSlot.Accent4,
        ThemeColorSlot.Accent5,
        ThemeColorSlot.Accent6,
    ];

    /// <summary>
    /// The colour §7 gives index <paramref name="index"/> of <paramref name="count"/> in a part with no
    /// chart-style part: every group of six accents at its own step between dark and light.
    /// </summary>
    /// <param name="index">§7's <c>j</c>.</param>
    /// <param name="count">How many series — or, where colours vary, points — the chart has.</param>
    /// <param name="theme">The workbook's theme, or <see langword="null"/>.</param>
    /// <returns>The resolved sRGB colour.</returns>
    /// <remarks>
    /// Fewer than six take the accents themselves. From six on, group <c>c</c> of <c>g = floor(count / 6)</c>
    /// stands at <c>1.4 · (c + 1) / (g + 2) − 0.7</c>: below zero an <c>a:shade</c> by that much, above it an
    /// <c>a:tint</c>. Measured on 14 charts of 5 to 24 series and points, every colour of them (FS-05 §7).
    /// </remarks>
    internal static Rgba Color(int index, int count, ResolvedTheme? theme)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        return Step(Accent(index, theme), index / ChartDefaults.AccentCount, count / ChartDefaults.AccentCount);
    }

    /// <summary>The accent index <paramref name="index"/> of the cycle takes, before it is made darker or lighter.</summary>
    internal static Rgba Accent(int index, ResolvedTheme? theme) =>
        theme?.Color(Accents[index % ChartDefaults.AccentCount]) ?? Rgba.FromRgb(89, 89, 89);

    /// <summary>A colour of the cycle at the step its group of six stands at; the colour itself in a chart with no whole group.</summary>
    /// <param name="color">The colour.</param>
    /// <param name="group">The group, from 0.</param>
    /// <param name="groups">How many whole groups the chart has.</param>
    internal static Rgba Step(Rgba color, int group, int groups) =>
        groups < 1 ? color : Shaded(color, Reach(Math.Min(group, groups), groups));

    /// <summary>How far from its colour group <paramref name="group"/> of <paramref name="groups"/> and one stands: below zero darker, above it lighter.</summary>
    internal static double Reach(double group, int groups) =>
        (ChartDefaults.CycleReach * 2.0 * (group + 1.0) / (groups + 2.0)) - ChartDefaults.CycleReach;

    /// <summary>A colour made darker or lighter by that much, by an <c>a:shade</c> or an <c>a:tint</c>.</summary>
    internal static Rgba Shaded(Rgba color, double step)
    {
        int kept = (int)Math.Round((1.0 - Math.Abs(step)) * DrawingMlColorTransforms.PercentageScale, MidpointRounding.AwayFromZero);
        return step < 0.0
            ? DrawingMlColorTransforms.Shade(color, kept)
            : DrawingMlColorTransforms.Tint(color, kept);
    }

    /// <summary>
    /// The colour §7 gives index <paramref name="index"/> of the cycle a chart-style part carries — what
    /// Excel 2013 and later write beside every chart of their own.
    /// </summary>
    /// <param name="index">§7's <c>j</c> — the series index, or the point index when varyColors applies.</param>
    /// <param name="theme">The workbook's theme, or <see langword="null"/>.</param>
    /// <returns>The resolved sRGB colour.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative.</exception>
    internal static Rgba Color(int index, ResolvedTheme? theme)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);

        int accent = index % ChartDefaults.AccentCount;
        int variant = (index / ChartDefaults.AccentCount) % ChartDefaults.VariantCount;

        Rgba baseColor = theme?.Color(Accents[accent]) ?? Rgba.FromRgb(89, 89, 89);

        return variant switch
        {
            0 => baseColor,
            1 => Darker(baseColor),
            _ => Lighter(baseColor),
        };
    }

    /// <summary>Whether §7's cycle has accents to take a base from at all.</summary>
    /// <param name="theme">The workbook's theme, or <see langword="null"/>.</param>
    /// <returns>
    /// <see langword="false"/> when the theme is absent or declares no accent the cycle reaches —
    /// the <c>OPEN-32</c> arm the type's remarks describe, and the condition
    /// <see cref="ChartRenderer"/> reports on.
    /// </returns>
    internal static bool HasAccents(ResolvedTheme? theme)
    {
        if (theme is null)
        {
            return false;
        }

        foreach (ThemeColorSlot slot in Accents)
        {
            if (theme.Color(slot) is null)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>§7's <c>r = 1</c>, series 7–12: <c>L' = 0.60 × L</c>, an <c>a:lumMod</c> of 60%.</summary>
    private static Rgba Darker(Rgba color) => DrawingMlColorTransforms.LuminanceModulation(
        color,
        ChartDefaults.DarkerLuminanceModulation,
        luminanceOffset: null);

    /// <summary>§7's <c>r = 2</c>, series 13–18: <c>L' = 0.80 × L + 0.20</c>, <c>a:lumMod</c> 80% with <c>a:lumOff</c> 20%.</summary>
    private static Rgba Lighter(Rgba color) => DrawingMlColorTransforms.LuminanceModulation(
        color,
        ChartDefaults.LighterLuminanceModulation,
        ChartDefaults.LighterLuminanceOffset);
}
