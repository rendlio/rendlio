using Rendlio.Model;

namespace Rendlio.Charts;

/// <summary>
/// Every number FS-05 §3.1, §4, §5, §7, §9 and §10 state as a default, in one place.
/// </summary>
/// <remarks>
/// <para>
/// <b>One class, deliberately.</b> FS-05's Open decisions 1, 3, 4, 6 and 7 each carry a discovery
/// task whose outcome is "this constant is not the number Excel uses" — the pie radius fraction, the
/// axis padding, the tint/shade factors, the legend metrics, the <c>c:overlap</c> default. When one
/// of those lands, the amendment has to be one line here plus a golden re-baseline, and not a
/// search through the renderer for a literal. So no geometry file below writes a number FS-05 states;
/// it names the member here, and the member's own documentation quotes the section that states it.
/// </para>
/// <para>
/// <b>These are the requirement as written today.</b> CONTRIBUTING.md's hard rule is that the FS text is
/// the requirement and Excel's behaviour is never inferred: where §5's ladder says "5" and §4 says
/// "6 pt", those are the values, whatever a later measurement turns out to show.
/// </para>
/// </remarks>
internal static class ChartDefaults
{
    // ---------------------------------------------------------------- §3.1 ---

    /// <summary>§3.1: <c>gapWidth</c> when the element is absent, as a percentage.</summary>
    /// <remarks>FS-05 <b>Open 1</b> is about <see cref="Overlap"/>, not this one.</remarks>
    internal const int GapWidth = 150;

    /// <summary>§3.1: <c>overlap</c> when the element is absent, as a percentage.</summary>
    /// <remarks>
    /// 0 per ECMA, which is what §3.1 states — "Excel writes −27 explicitly for new charts" is the
    /// observation FS-05 <b>Open 1</b> exists to settle, and until it does the section's number is
    /// the requirement.
    /// </remarks>
    internal const int Overlap = 0;

    // ------------------------------------------------------------------ §4 ---

    /// <summary>§4 step 1: the chart area's border width, in points.</summary>
    internal const double FrameBorderWidthPt = 0.75;

    /// <summary>§4 step 1: the chart area's border colour — sRGB(217, 217, 217).</summary>
    internal static Rgba FrameBorder { get; } = Rgba.FromRgb(217, 217, 217);

    /// <summary>§4 step 1: the inset from the chart area to the inner rect, on all sides, in points.</summary>
    internal const double InnerInsetPt = 6.0;

    /// <summary>§4 step 2 and §7: the title's font size, in points.</summary>
    internal const double TitleSizePt = 14.0;

    /// <summary>§4 step 2: what the title band adds to the wrapped text height, in points.</summary>
    internal const double TitleBandPadPt = 6.0;

    /// <summary>
    /// §4 step 4: the multiple of the font size FS-05 calls a font line height.
    /// </summary>
    /// <remarks>
    /// Stated parenthetically where §4 step 4 reserves the category band — "font line height = 1.2 ×
    /// size" — and read here as FS-05's <em>definition</em> of the quantity rather than as a number
    /// local to that band, because §4 step 2's "wrappedTextHeight" and §4 step 4's axis-title "one
    /// line height" both need one and the section defines it once. §9's legend is the one place
    /// FS-05 states a different multiple, and it states it explicitly
    /// (<see cref="LegendLineHeightFactor"/>).
    /// </remarks>
    internal const double LineHeightFactor = 1.2;

    /// <summary>§4 step 3 / step 4: the fraction of the inner rect a legend reserve may not exceed.</summary>
    internal const double LegendReserveCap = 0.30;

    /// <summary>§4 step 3: what a left/right legend reserve adds to the widest entry, in points.</summary>
    internal const double LegendWidthPadPt = 8.0;

    /// <summary>§4 step 3: what a top/bottom legend reserve adds to the rows' height, in points.</summary>
    internal const double LegendHeightPadPt = 4.0;

    /// <summary>§4 step 4 and §5: the gap between an axis label and its tick, in points.</summary>
    internal const double AxisLabelGapPt = 2.0;

    /// <summary>§5: the length of an outward major tick mark, in points.</summary>
    internal const double TickLengthPt = 2.25;

    /// <summary>§4 step 4: what an axis title adds beside its one line height, in points.</summary>
    internal const double AxisTitleGapPt = 2.0;

    // ------------------------------------------------------------------ §5 ---

    /// <summary>§5 step 1: <c>axisMin</c> when no series has plotted numeric data.</summary>
    internal const double EmptyAxisMin = 0.0;

    /// <summary>§5 step 1: <c>axisMax</c> for the same case.</summary>
    internal const double EmptyAxisMax = 1.0;

    /// <summary>§5 step 1: the major unit for the same case.</summary>
    internal const double EmptyAxisUnit = 0.2;

    /// <summary>§5 step 2: the floor on half the single-value expansion.</summary>
    internal const double SingleValueHalfSpanFloor = 0.5;

    /// <summary>§5 step 4: the padding fraction of the data span. FS-05 <b>Open 6</b>.</summary>
    internal const double PadFraction = 0.05;

    /// <summary>§5 step 5: the division count <c>rough = span/DivisionTarget</c> aims at.</summary>
    internal const int DivisionTarget = 5;

    /// <summary>§5 step 7: the upper end of the division band the ladder walks up out of.</summary>
    internal const int MaxDivisions = 9;

    /// <summary>§5 step 7: the lower end of the division band the ladder walks down toward.</summary>
    internal const int MinDivisions = 4;

    /// <summary>
    /// The most category slots §2's <c>n</c> may reach — the format's own column height.
    /// </summary>
    /// <remarks>
    /// <b>A bound on a count the file DECLARES, not on one it pays for.</b> §2 states none, and
    /// FS-05 <b>Open 15</b> records that FS-12 §5 caps nothing in a chart; a <c>c:ptCount</c> of two
    /// hundred million is two kilobytes of markup. 1,048,576 is the number of rows a worksheet
    /// column has, which is the most cells a <c>c:numRef</c> range can address, so no cache a
    /// producer wrote can reach it — the same shape of justification
    /// <c>RENDLIO_MAX_STYLES</c> takes from "the format's own cap". A clamp is reported rather than
    /// swallowed (FS-05 <c>OPEN-26</c>(n)), and Open 15's discovery task is where a real FS-12
    /// registry row for chart cache points would land.
    /// </remarks>
    internal const int MaxCategorySlots = 1_048_576;

    /// <summary>§5: a major gridline's width, in points.</summary>
    internal const double GridlineWidthPt = 0.75;

    /// <summary>§5 / §7: a major gridline's colour — sRGB(217, 217, 217).</summary>
    internal static Rgba Gridline { get; } = Rgba.FromRgb(217, 217, 217);

    /// <summary>§7: an axis line's width, in points.</summary>
    internal const double AxisLineWidthPt = 0.75;

    /// <summary>§7: an axis line's colour — sRGB(217, 217, 217).</summary>
    internal static Rgba AxisLine { get; } = Rgba.FromRgb(217, 217, 217);

    /// <summary>
    /// §5's category-label skipping: what <c>maxLabelWidth</c> adds to the widest label, in points.
    /// </summary>
    internal const double CategoryLabelPadPt = 4.0;

    // ------------------------------------------------------------------ §7 ---

    /// <summary>§7: the length of the accent cycle before the tint/shade variants begin.</summary>
    internal const int AccentCount = 6;

    /// <summary>§7: how many tint/shade bands the cycle has — base, lighter, darker.</summary>
    internal const int VariantCount = 3;

    /// <summary>§7: <c>r = 1</c>'s lightening factor, <c>c' = round(c + (255 − c) × 0.40)</c>.</summary>
    internal const double LighterFactor = 0.40;

    /// <summary>§7: <c>r = 2</c>'s darkening factor, <c>c' = round(c × 0.75)</c>.</summary>
    internal const double DarkerFactor = 0.75;

    /// <summary>§7: every chart text that is not the title, in points.</summary>
    internal const double TextSizePt = 10.0;

    /// <summary>§7: every chart text's colour — sRGB(89, 89, 89).</summary>
    internal static Rgba Text { get; } = Rgba.FromRgb(89, 89, 89);

    /// <summary>§7: a series line's width, in points.</summary>
    internal const double SeriesLineWidthPt = 2.25;

    // ------------------------------------------------------------------ §9 ---

    /// <summary>§9: the side of a bar/area/pie legend sample square, in points.</summary>
    internal const double LegendSampleSizePt = 7.5;

    /// <summary>§9: the gap between a legend sample and its text, in points.</summary>
    internal const double LegendSampleGapPt = 3.0;

    /// <summary>§9: an entry's line height as a multiple of the font size.</summary>
    internal const double LegendLineHeightFactor = 1.3;

    /// <summary>§9: the vertical padding above and below a legend's entries, in points.</summary>
    internal const double LegendPaddingPt = 2.0;

    /// <summary>§9: the gap between entries in a top/bottom legend's row, in points.</summary>
    internal const double LegendRowGapPt = 10.0;

    /// <summary>§9: the fraction of the inner width an entry's text is truncated at.</summary>
    internal const double LegendTextCap = 0.30;

    /// <summary>§9: what an ellipsis-truncated legend entry ends with.</summary>
    /// <remarks>
    /// U+2026 HORIZONTAL ELLIPSIS, one character rather than three periods: §9 says
    /// "ellipsis-truncated" and names no spelling, and one code point is what a text engine shapes
    /// as the mark the word denotes. Written as an escape so no editor can normalise it into
    /// something that renders alike and measures differently.
    /// </remarks>
    internal const string LegendEllipsis = "…";

    // ----------------------------------------------------------------- §10 ---

    /// <summary>§10: the vertical stack's baseline pitch as a multiple of the font size.</summary>
    internal const double VerticalStackPitchFactor = 1.1;
}
