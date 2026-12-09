using Rendlio.Model;

namespace Rendlio.Charts;

/// <summary>
/// FS-05 §7's series colour cycle: <c>k = j mod 6</c> over the theme accents, with the lighter and
/// darker variants of <c>r = floor(j/6) mod 3</c> above them.
/// </summary>
/// <remarks>
/// <para>
/// <b>The cycle's period is eighteen</b> — six accents by three variants — and §7's <b>Open 3</b>
/// carries the factors, which are assumed at 0.40 lighter and 0.75 darker until an 18-series chart
/// is eyedropped in Excel. Both live on <see cref="ChartDefaults"/> so that ruling is one line.
/// </para>
/// <para>
/// <b>A workbook with no theme is FS-05 <c>OPEN-26</c>.</b> §7 names the accents and FS-05 states no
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

    /// <summary>The colour §7 gives index <paramref name="index"/> of the cycle.</summary>
    /// <param name="index">§7's <c>j</c> — the series index, or the point index when varyColors applies.</param>
    /// <param name="theme">The workbook's theme, or <see langword="null"/>.</param>
    /// <returns>The resolved sRGB colour.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative.</exception>
    internal static Rgba Color(int index, ResolvedTheme? theme)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);

        int accent = index % ChartDefaults.AccentCount;
        int variant = (index / ChartDefaults.AccentCount) % ChartDefaults.VariantCount;

        Rgba baseColor = theme?.Color(Accents[accent]) ?? ChartDefaults.Text;

        return variant switch
        {
            0 => baseColor,
            1 => Lighter(baseColor),
            _ => Darker(baseColor),
        };
    }

    /// <summary>Whether §7's cycle has accents to take a base from at all.</summary>
    /// <param name="theme">The workbook's theme, or <see langword="null"/>.</param>
    /// <returns>
    /// <see langword="false"/> when the theme is absent or declares no accent the cycle reaches —
    /// the <c>OPEN-26</c> arm the type's remarks describe, and the condition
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

    /// <summary>§7's <c>r = 1</c>: <c>c' = round(c + (255 − c) × 0.40)</c> per channel.</summary>
    private static Rgba Lighter(Rgba color) => Rgba.FromRgb(
        Channel(color.R, static c => c + ((255.0 - c) * ChartDefaults.LighterFactor)),
        Channel(color.G, static c => c + ((255.0 - c) * ChartDefaults.LighterFactor)),
        Channel(color.B, static c => c + ((255.0 - c) * ChartDefaults.LighterFactor)));

    /// <summary>§7's <c>r = 2</c>: <c>c' = round(c × 0.75)</c> per channel.</summary>
    private static Rgba Darker(Rgba color) => Rgba.FromRgb(
        Channel(color.R, static c => c * ChartDefaults.DarkerFactor),
        Channel(color.G, static c => c * ChartDefaults.DarkerFactor),
        Channel(color.B, static c => c * ChartDefaults.DarkerFactor));

    /// <summary>One channel through one of §7's two transforms, rounded and clamped to a byte.</summary>
    /// <remarks>
    /// Away-from-zero rather than banker's: §7 says "round", and a half-up reading is the one a
    /// hand-computation of the table in a fixture README will produce. The clamp cannot fire for
    /// either factor over a byte input and is there so a later factor cannot make this a wrapping
    /// cast.
    /// </remarks>
    private static byte Channel(byte channel, Func<double, double> transform)
    {
        double value = Math.Round(transform(channel), MidpointRounding.AwayFromZero);
        return (byte)Math.Clamp(value, 0.0, 255.0);
    }
}
