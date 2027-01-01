using System.Collections.Frozen;
using System.Collections.Immutable;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// The measured tables FS-19 states as data rather than as arithmetic: §2.1's four path shading modes, which presets a
/// gradient follows (§4) and whose corners are pointed (§5). §4.1's patterns are in <see cref="PatternTiles"/>, §5.1's
/// eleven dash arrays in <see cref="DrawingMlDashes"/>.
/// </summary>
/// <remarks>
/// They are readings off desktop Excel and none is derivable. They live in one file because each is a transcription,
/// and a transcription is worth keeping where a reader can count it against the document it came from.
/// </remarks>
internal static class ShapeStyleTables
{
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

    /// <summary>What a gradient <c>a:path/@path="shape"</c> runs along in a preset (§4).</summary>
    /// <param name="preset">The preset's name.</param>
    /// <returns>The way Excel paints it.</returns>
    internal static GradientWay GradientAlong(string preset) => preset switch
    {
        "can" => GradientWay.FirstRun,
        "cube" or "foldedCorner" => GradientWay.Bounds,
        _ => Circled.Contains(preset) ? GradientWay.Circles : GradientWay.Outline,
    };

    /// <summary>
    /// Whether the contours of a preset are a circle pressed into its box (§4): its colours then go by the rules of
    /// circles.
    /// </summary>
    /// <param name="preset">The preset's name.</param>
    /// <remarks>
    /// Each preset of the standard filled along the shape in Excel's own export (1 January 2027, 16.0 build 20625): these
    /// four are round shadings there, and every other outline is a picture.
    /// </remarks>
    internal static bool IsRound(string preset) =>
        preset is "ellipse" or "flowChartConnector" or "flowChartOr" or "flowChartSummingJunction";

    // Each preset of the standard filled along the shape and in circles, one beside the other in Excel's own export
    // (31 December 2026, 16.0 build 20625): these come out alike.
    private static readonly FrozenSet<string> Circled = new[]
    {
        "bentArrow", "bentConnector2", "bentConnector3", "bentConnector4", "bentConnector5", "bentUpArrow", "blockArc",
        "bracePair", "chevron", "circularArrow", "cloudCallout", "cornerTabs", "curvedConnector2", "curvedConnector3",
        "curvedConnector4", "curvedConnector5", "curvedDownArrow", "curvedLeftArrow", "curvedRightArrow", "curvedUpArrow",
        "donut", "doubleWave", "downArrow", "downArrowCallout", "ellipseRibbon", "ellipseRibbon2", "flowChartDisplay",
        "flowChartDocument", "flowChartMagneticDisk", "flowChartMultidocument", "flowChartPunchedTape", "funnel",
        "horizontalScroll", "leftArrow", "leftArrowCallout", "leftBrace", "leftCircularArrow", "leftRightArrow",
        "leftRightArrowCallout", "leftRightCircularArrow", "leftRightRibbon", "leftRightUpArrow", "leftUpArrow",
        "lightningBolt", "line", "lineInv", "mathDivide", "mathNotEqual", "moon", "noSmoking", "notchedRightArrow",
        "plaqueTabs", "quadArrow", "quadArrowCallout", "ribbon", "ribbon2", "rightArrow", "rightArrowCallout",
        "rightBrace", "smileyFace", "squareTabs", "straightConnector1", "stripedRightArrow", "sun", "swooshArrow",
        "upArrow", "upArrowCallout", "upDownArrow", "upDownArrowCallout", "uturnArrow", "verticalScroll", "wave",
        "wedgeEllipseCallout", "wedgeRectCallout", "wedgeRoundRectCallout",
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
