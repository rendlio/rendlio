using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Globalization;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// The measured tables FS-19 states as data rather than as arithmetic: §2.1's four path shading modes and
/// §4.1's fifty-four pattern coverages; §5.1's eleven dash arrays are in <see cref="DrawingMlDashes"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>They are readings off desktop Excel and none is derivable.</b> §4.1's own warning is the
/// clearest case — "a `pctN` preset is NOT `N/100`, and only two of the twelve are at their nominal
/// value" — so a reader that computed a coverage from a preset's name would be wrong for ten of the
/// twelve `pctN`s and would have nothing at all to say about the other forty-two. They live in one
/// file because each is a transcription with a record behind it
/// (the unpublished oracle-probe record <c>FS-19-open-rows</c>), and a transcription is worth keeping
/// where a reader can count it against the document it came from.
/// </para>
/// <para>
/// Pure and allocation-free per call after the first: every table is a static ordinal-keyed
/// dictionary built once. No clock, no culture, no
/// randomness (FS-00 §3 R4); the one place a culture could reach in is
/// <see cref="CoverageText"/>, which formats invariantly for the report.
/// </para>
/// </remarks>
internal static class ShapeStyleTables
{
    /// <summary>§4.1's unit: the coverages are counted in 64ths of Excel's own 8 × 8 logical cell.</summary>
    private const double Sixtyfourths = 64.0;

    /// <summary>
    /// §4.1's fifty-four measured foreground coverages, by <c>ST_PresetPatternVal</c> value.
    /// </summary>
    /// <remarks>
    /// Three are stated as a decimal rather than as a fraction of 64 and that is §4.1's own
    /// decision, not a rounding here: <c>dnDiag</c>, <c>upDiag</c> and <c>diagCross</c> have no
    /// fully-covered sample at all, so their <c>c</c> is the tile's mean foreground fraction — the
    /// quantity the blend consumes — and a reader counting covered samples would report 0.0 for all
    /// three.
    /// </remarks>
    private static readonly Dictionary<string, double> Coverages = new(StringComparer.Ordinal)
    {
        ["pct5"] = 2.0 / Sixtyfourths,
        ["pct10"] = 4.0 / Sixtyfourths,
        ["pct20"] = 8.0 / Sixtyfourths,
        ["pct25"] = 16.0 / Sixtyfourths,
        ["pct30"] = 24.0 / Sixtyfourths,
        ["pct40"] = 30.0 / Sixtyfourths,
        ["pct50"] = 32.0 / Sixtyfourths,
        ["pct60"] = 40.0 / Sixtyfourths,
        ["pct70"] = 48.0 / Sixtyfourths,
        ["pct75"] = 56.0 / Sixtyfourths,
        ["pct80"] = 60.0 / Sixtyfourths,
        ["pct90"] = 62.0 / Sixtyfourths,
        ["horz"] = 8.0 / Sixtyfourths,
        ["vert"] = 8.0 / Sixtyfourths,
        ["ltHorz"] = 16.0 / Sixtyfourths,
        ["ltVert"] = 16.0 / Sixtyfourths,
        ["dkHorz"] = 32.0 / Sixtyfourths,
        ["dkVert"] = 32.0 / Sixtyfourths,
        ["narHorz"] = 32.0 / Sixtyfourths,
        ["narVert"] = 32.0 / Sixtyfourths,
        ["dashHorz"] = 8.0 / Sixtyfourths,
        ["dashVert"] = 8.0 / Sixtyfourths,
        ["cross"] = 15.0 / Sixtyfourths,
        ["dnDiag"] = 0.1775,
        ["upDiag"] = 0.1775,
        ["ltDnDiag"] = 16.0 / Sixtyfourths,
        ["ltUpDiag"] = 16.0 / Sixtyfourths,
        ["dkDnDiag"] = 32.0 / Sixtyfourths,
        ["dkUpDiag"] = 32.0 / Sixtyfourths,
        ["wdDnDiag"] = 24.0 / Sixtyfourths,
        ["wdUpDiag"] = 24.0 / Sixtyfourths,
        ["dashDnDiag"] = 8.0 / Sixtyfourths,
        ["dashUpDiag"] = 8.0 / Sixtyfourths,
        ["diagCross"] = 0.3235,
        ["smCheck"] = 32.0 / Sixtyfourths,
        ["lgCheck"] = 32.0 / Sixtyfourths,
        ["smGrid"] = 28.0 / Sixtyfourths,
        ["lgGrid"] = 15.0 / Sixtyfourths,
        ["dotGrid"] = 7.0 / Sixtyfourths,
        ["smConfetti"] = 8.0 / Sixtyfourths,
        ["lgConfetti"] = 24.0 / Sixtyfourths,
        ["horzBrick"] = 22.0 / Sixtyfourths,
        ["diagBrick"] = 12.0 / Sixtyfourths,
        ["solidDmnd"] = 25.0 / Sixtyfourths,
        ["openDmnd"] = 14.0 / Sixtyfourths,
        ["dotDmnd"] = 6.0 / Sixtyfourths,
        ["plaid"] = 32.0 / Sixtyfourths,
        ["sphere"] = 38.0 / Sixtyfourths,
        ["weave"] = 19.0 / Sixtyfourths,
        ["divot"] = 6.0 / Sixtyfourths,
        ["shingle"] = 13.0 / Sixtyfourths,
        ["wave"] = 14.0 / Sixtyfourths,
        ["trellis"] = 48.0 / Sixtyfourths,
        ["zigZag"] = 16.0 / Sixtyfourths,
    };

    /// <summary>§4.1's coverage for one preset pattern.</summary>
    /// <param name="preset">The <c>a:pattFill/@prst</c> value, or <see langword="null"/>.</param>
    /// <param name="coverage">The measured foreground fraction in [0, 1].</param>
    /// <returns><see langword="false"/> for a value outside <c>ST_PresetPatternVal</c>.</returns>
    internal static bool TryCoverage(string? preset, out double coverage)
    {
        coverage = 0.0;
        return preset is not null && Coverages.TryGetValue(preset, out coverage);
    }

    /// <summary>§5.1's array for one dash preset, in multiples of the drawn width.</summary>
    /// <param name="preset">The <c>a:prstDash/@val</c> value, or <see langword="null"/>.</param>
    /// <param name="multiples">The array; empty for <c>solid</c>.</param>
    /// <returns><see langword="false"/> for a value outside <c>ST_PresetLineDashVal</c>.</returns>
    internal static bool TryDash(string? preset, out ImmutableArray<double> multiples) =>
        DrawingMlDashes.TryPattern(preset, out multiples);

    /// <summary>
    /// §2.1's path shading modes, applied per sRGB channel to the fill a path would otherwise take.
    /// </summary>
    /// <param name="color">The shape's fill colour.</param>
    /// <param name="mode">The path's <c>@fill</c>.</param>
    /// <returns>The modulated colour; the argument unchanged for <c>norm</c> and <c>none</c>.</returns>
    /// <remarks>
    /// <para>
    /// The four factors are measured rather than named by the standard — §2.1, <b>OPEN-5</b>
    /// resolved, twenty-four channel readings over six base colours with residual zero. The
    /// modulation is per channel in sRGB and <b>not</b> on HSL luminance, which the two saturated
    /// non-primary bases are what establish, and <c>k = 0.804</c> is a reading rather than a
    /// rounding of <c>0.8</c>.
    /// </para>
    /// <para>
    /// The alpha channel is not modulated: §2.1's rule is stated over the sRGB channels
    /// <c>c</c> in [0, 255] and a shading mode is a light, not a transparency.
    /// <see cref="MidpointRounding.AwayFromZero"/> is the engine's own rounding for a channel
    /// (<c>ShapeColor</c> takes it too), so the two agree wherever a file reaches both.
    /// </para>
    /// </remarks>
    internal static Rgba Shaded(Rgba color, GeometryPathFill mode) => mode switch
    {
        GeometryPathFill.Lighten => Modulate(color, 0.6, 0.4),
        GeometryPathFill.LightenLess => Modulate(color, 0.804, 0.196),
        GeometryPathFill.Darken => Modulate(color, 0.6, 0.0),
        GeometryPathFill.DarkenLess => Modulate(color, 0.804, 0.0),
        _ => color,
    };

    /// <summary>The coverage as W4203's second argument reads it — invariant, and short.</summary>
    /// <param name="coverage">A coverage from <see cref="TryCoverage"/>.</param>
    /// <returns>The number, formatted invariantly.</returns>
    /// <remarks>
    /// Formatted here rather than at the call site so the report says the same thing under every
    /// <c>--culture</c>: <c>ReportBuilder.Warn</c> takes the arguments as objects and formats them
    /// with the run's own formatter, and a <see cref="double"/> reaching that under a comma-decimal
    /// culture would print <c>0,5</c>.
    /// </remarks>
    internal static string CoverageText(double coverage) =>
        coverage.ToString("0.####", CultureInfo.InvariantCulture);

    /// <summary>
    /// Whether the corners of a line around one preset run to a point where the line names no join or a round one
    /// (§5): Excel gives these a line of its own making, and every other shape round corners.
    /// </summary>
    /// <param name="preset">The preset's name.</param>
    internal static bool IsPointed(string preset) => Pointed.Contains(preset);

    // Each preset of the standard in Excel's own export, its line 3 pt wide and without a join (31 December 2026,
    // 16.0 build 20625).
    private static readonly FrozenSet<string> Pointed = new[]
    {
        "bentUpArrow", "chevron", "cube", "downArrow", "ellipseRibbon", "ellipseRibbon2", "leftArrowCallout",
        "leftRightArrowCallout", "leftUpArrow", "mathEqual", "mathMinus", "mathMultiply", "mathNotEqual", "mathPlus",
        "moon", "notchedRightArrow", "plus", "quadArrowCallout", "rightArrow", "star10", "star12", "star16", "star24",
        "star32", "star4", "star5", "star8", "stripedRightArrow", "upArrow", "upDownArrow", "upDownArrowCallout",
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary><c>c' = round(k × c + lift × 255)</c> on each of the three colour channels.</summary>
    private static Rgba Modulate(Rgba color, double factor, double lift)
    {
        byte r = Channel(color.R, factor, lift);
        byte g = Channel(color.G, factor, lift);
        byte b = Channel(color.B, factor, lift);
        return new Rgba(((uint)r << 24) | ((uint)g << 16) | ((uint)b << 8) | color.A);
    }

    private static byte Channel(byte value, double factor, double lift) => (byte)Math.Clamp(
        Math.Round((factor * value) + (lift * 255.0), MidpointRounding.AwayFromZero),
        0.0,
        255.0);
}
