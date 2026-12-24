using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// One vertical strip of a data bar's fill, in cell-local points (FS-04 §5.9).
/// </summary>
/// <remarks>
/// A gradient bar is sixteen of these and a solid one is a single band covering the whole bar, so
/// the paint site emits the same op for either and never branches on <c>Gradient</c> a second time.
/// The IR has no gradient operator, which is why the sixteen exist at all — and why a banded bar is
/// reported <c>approximated</c> with W2506.
/// </remarks>
/// <param name="Left">The band's leading edge, measured from the cell interior's left edge.</param>
/// <param name="Right">Its trailing edge, on the same axis.</param>
/// <param name="Fill">The colour to fill it with.</param>
internal readonly record struct CfBarBand(double Left, double Right, Rgba Fill);

/// <summary>
/// The vertical zero axis a data bar draws (FS-04 §5.9), in cell-local points.
/// </summary>
/// <remarks>
/// One record rather than two nullable members on <see cref="CfDataBarGeometry"/>, because §5.9
/// gives the line a position <em>and</em> a colour in the same breath and a bar either draws one or
/// does not: a null <c>Axis</c> is the whole of "no axis line", and there is no state in which an x
/// exists without a colour. The width and the dash are the same for every axis §5.9 states, so they
/// are constants on <see cref="CfDataBar"/> rather than members here.
/// </remarks>
/// <param name="X">
/// Where the line is drawn, measured from the cell interior's left edge — <c>p(0)</c> under
/// <c>automatic</c> and <c>0.5 × usable</c> under <c>middle</c>, both mirrored when the bar is
/// <c>rightToLeft</c>.
/// </param>
/// <param name="Color">
/// The stroke colour: §5.9's <c>AxisColor</c>, or sRGB(0,0,0) where the spec states none.
/// </param>
internal readonly record struct CfBarAxis(double X, Rgba Color);

/// <summary>
/// The geometry one data bar paints inside one cell (FS-04 §5.9), in points, relative to the
/// <b>cell interior's</b> top-left corner (FS-00 §6).
/// </summary>
/// <remarks>
/// <para><b>Cell-local, because page placement is not this section's.</b> FS-03 owns where a cell
/// sits on a page and how wide its interior is (§9, §12 layer 4); §5.9 owns what is drawn inside it
/// and states every one of its numbers as a fraction of <c>usable</c> or as an inset from the
/// interior's edges. Producing page coordinates here would fix a bar against a pagination this
/// module has not been given.</para>
/// <para><b>Every x is already mirrored.</b> §5.9's <c>rightToLeft</c> bullet says "mirror all x
/// within the cell", and this record is where that has happened — uniformly, to the bar, its bands,
/// its outline rectangle and its axis. Nothing downstream re-reads
/// <see cref="DataBarSpec.Direction"/>; a paint site that did would mirror twice.</para>
/// </remarks>
/// <param name="Start">
/// The bar's lower-x edge, and <see cref="End"/> its higher-x edge — so <c>Start ≤ End</c> for every
/// bar, which is what a rectangle needs. Under <c>leftToRight</c> that makes <c>Start</c> the
/// leading edge (zero on the <c>none</c> branch, which draws <c>[0, p(v)]</c> from it); under
/// <c>rightToLeft</c> the mirror swaps the two ends and the leading edge is <see cref="End"/>.
/// </param>
/// <param name="End">The bar's higher-x edge — see <see cref="Start"/>.</param>
/// <param name="Top">The band's top edge: §5.9's 0.75 pt inset from the interior's top.</param>
/// <param name="Bottom">Its bottom edge: the interior's height less the same inset.</param>
/// <param name="Bands">
/// The fill strips in §5.9's own order — strip <c>i</c> with <c>i = 0</c> at the axis/leading end —
/// tiling <c>[Start, End]</c> exactly. Sixteen for a gradient bar, one for a solid one. Each band's
/// own <c>Left ≤ Right</c>, so a mirrored bar's strips run from <see cref="End"/> back toward
/// <see cref="Start"/> and <c>Bands[0]</c> is then the <em>rightmost</em>.
/// </param>
/// <param name="Axis">
/// The vertical axis line, or <see langword="null"/> when the bar draws none. Always null on the
/// <c>none</c> branch — §5.9 says so for every value, including one that spans zero — and on
/// <c>automatic</c>'s two single-sign branches, which state no Line.
/// </param>
/// <param name="Outline">
/// The colour of §5.9's 0.75 pt <c>StrokePath</c> rectangle on the bar outline — the rectangle is
/// <c>[Start, End] × [Top, Bottom]</c> — or <see langword="null"/> when <c>Border</c> is clear and
/// no outline is drawn.
/// </param>
internal sealed record CfDataBarGeometry(
    double Start,
    double End,
    double Top,
    double Bottom,
    IReadOnlyList<CfBarBand> Bands,
    CfBarAxis? Axis,
    Rgba? Outline);

/// <summary>
/// FS-04 §5.9's data-bar mathematics: <c>barMin</c>/<c>barMax</c> through §4, the fraction and
/// length functions, the negative-fill ladder, the gradient's sixteen bands, and the cell-local
/// geometry they compose into.
/// </summary>
/// <remarks>
/// <para><b>Pure, and over the merged spec.</b> Every member here is a function of its arguments
/// alone — no clock, no culture, no ambient state (FS-00 §3 R3/R4) — and every one of them reads
/// §2's <see cref="DataBarSpec"/> as FS-04 §1's twin merge left it. §5.9 states that outright: "none
/// of them branches on whether an x14 twin existed", because the merge leaves every member with a
/// value. A bar with no twin renders through the <c>none</c> branch, on §1's <em>classic</em>
/// default column (Open 9, resolved) — <c>Gradient</c> true, <c>Border</c> false, <c>Direction</c>
/// context, <c>AxisPosition</c> none, <c>NegativeSameAsPositive</c> true — and there is no
/// classic-only code path here because §5.9 has no classic-only rule.</para>
/// <para><b>What a twinless bar therefore looks like</b>, since it is the shape almost every
/// assertion against this type is about: the classic 10/90 makes the <em>minimum</em> value's bar a
/// tenth of <c>usable</c> wide rather than zero-width, and no bar is inset from the leading edge.
/// x14's own 0/100 defaults never apply to an element that states no x14 attributes (§1's twin-merge
/// bullet: "an attribute the x14 element omits overrides nothing"). The <c>p(barMin)</c> anchoring
/// and the zero-width minimum belong to <c>automatic</c> alone, and that branch is not this type's.
/// </para>
/// <para><b>All of §5.9 is implemented here</b>, and <see cref="Build"/> refuses no spec: the three
/// axis positions, the <c>rightToLeft</c> mirror, the border and the negative colours are one
/// method over the merged record, so there is no shape of <see cref="DataBarSpec"/> this front
/// declines and none that FS-04 §3's collection pass has to leave out of the report.</para>
/// <para><b>The two probe mismatches are not fixed here.</b> FS-04 Open 9's probe recorded that
/// Excel's gradient tip for a pure-blue fill is sRGB(216,216,255) where
/// <see cref="GradientTipFraction"/> predicts 217, and that Excel's bar band is inset about 2 pt per
/// side where <see cref="BandInsetPt"/> says 0.75. Both are recorded in that write-up's §6 and filed
/// as separate work; the FS text is the requirement until it is amended, so the constants below are
/// §5.9's and not the probe's. Moving one to make a render look closer would replace a documented
/// number with an undocumented one.</para>
/// </remarks>
internal static class CfDataBar
{
    /// <summary>
    /// §5.9's vertical band: "cell interior height inset 0.75 pt top and bottom", in points.
    /// </summary>
    /// <remarks>
    /// FS-stated, and <b>provisional against a filed measurement</b>: FS-04 Open 9's probe §6 read
    /// Excel's inset at about 2 pt per side on the same workbook. That finding is recorded and filed
    /// rather than resolved, so this stays 0.75 until §5.9 says otherwise.
    /// </remarks>
    internal const double BandInsetPt = 0.75;

    /// <summary>§5.9's strip count: "render 16 equal vertical strips along the bar length".</summary>
    internal const int GradientBandCount = 16;

    /// <summary>
    /// §5.9's gradient tip: <c>tip.ch = fill.ch + (255 − fill.ch) × 0.85</c>, i.e. how far the tip
    /// travels from the fill toward white.
    /// </summary>
    /// <remarks>
    /// Also provisional against a filed measurement — Open 9's probe §6 read sRGB(216,216,255) off
    /// Excel's own shading function for a pure-blue fill where 0.85 predicts 217. Recorded, filed,
    /// not acted on here.
    /// </remarks>
    internal const double GradientTipFraction = 0.85;

    /// <summary>
    /// FS-09 §3 detail for a gradient bar. The geometry below has no caller in a conversion yet (FS-04
    /// §Scope, "State of the build"), so the sentence says what the page shows: no bar.
    /// </summary>
    internal const string GradientDetail =
        "the data bar is not drawn; the cell shows its value in its ordinary format";

    /// <summary>
    /// §5.9's axis stroke width, in points: "a vertical axis Line is drawn at <c>x = p(0)</c>
    /// (colour = <c>AxisColor</c>, null → sRGB(0,0,0), <b>width 0.75 pt</b>, dash [1.5,1.5])".
    /// </summary>
    internal const double AxisWidthPt = 0.75;

    /// <summary>
    /// §5.9's border stroke width, in points: "<c>StrokePath</c> rectangle on the bar outline,
    /// <b>0.75 pt</b>". The same number as <see cref="AxisWidthPt"/> and a separate constant,
    /// because the section states it in a separate bullet about a different stroke.
    /// </summary>
    internal const double BorderWidthPt = 0.75;

    /// <summary>§5.9's axis dash pattern, in points: <c>[1.5, 1.5]</c>.</summary>
    /// <remarks>
    /// A cached list rather than a collection expression at each call site: it is the same two
    /// numbers for every axis §5.9 draws, and one instance keeps a paint site from allocating per
    /// bar.
    /// </remarks>
    internal static IReadOnlyList<double> AxisDashPt { get; } = [1.5, 1.5];

    /// <summary>§5.9's fallback negative fill when no colour and no flag supplies one: sRGB(255,0,0).</summary>
    private static readonly Rgba NegativeFillFallback = Rgba.FromRgb(0xFF_0000u);

    /// <summary>
    /// §5.9's first sentence: <c>barMin</c> and <c>barMax</c> resolved through §4, with the
    /// <c>barMax ≤ barMin → barMax = barMin + 1</c> guard applied.
    /// </summary>
    /// <param name="bar">The merged spec, whose two <c>cfvo</c> are §4's input.</param>
    /// <param name="statistics">The rule's statistics over its own range union (§4, §7).</param>
    /// <returns>
    /// The bounds, or <see langword="null"/> where §4 resolves either <c>cfvo</c> to nothing — a
    /// domain holding no number, which leaves <c>min(V)</c> and <c>max(V)</c> undefined.
    /// </returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    /// <remarks>
    /// <para>The null is <see cref="CfCfvo.Resolve"/>'s and carries that method's reasoning: a bar is
    /// only ever built for a cell holding a number, and a numeric cell inside the rule's own ranges
    /// is inside its statistics domain by construction, so a rule that paints a bar somewhere always
    /// has a non-empty <c>V</c>. It is returned rather than thrown because "unreachable" is an
    /// argument about the caller and this method is not the place to enforce it.</para>
    /// <para><b>The guard is not a clamp on the data.</b> It moves <c>barMax</c>, never a value: §5.9
    /// states it as an assignment, and its only job is to keep <c>barMax − barMin</c> off zero so
    /// that <c>u(v)</c> is defined. Applied after both resolutions, so a file whose two cfvos cross —
    /// a <c>num 10</c> minimum against a <c>num 2</c> maximum — gets a one-unit span at the minimum
    /// and every value clamps to the top of it.</para>
    /// </remarks>
    /// <param name="prepared">
    /// The rule's §4 <c>formula</c> thresholds, resolved once through the external engine —
    /// positions 0 and 1, which is the order <c>CfCfvo.Of</c> gives a <c>dataBar</c>'s pair.
    /// </param>
    internal static (double Min, double Max)? Bounds(
        DataBarSpec bar,
        CfRangeStatistics statistics,
        CfPreparedRule? prepared = null)
    {
        ArgumentNullException.ThrowIfNull(bar);
        ArgumentNullException.ThrowIfNull(statistics);

        // Positions 0 and 1, because CfCfvo.Of gives a dataBar rule exactly [Min, Max] — the same
        // order the collector prepared this rule's formula thresholds in.
        if (CfCfvo.Resolve(bar.Min, statistics, prepared?.ThresholdAt(0)) is not double barMin
            || CfCfvo.Resolve(bar.Max, statistics, prepared?.ThresholdAt(1)) is not double barMax)
        {
            return null;
        }

        return (barMin, barMax <= barMin ? barMin + 1 : barMax);
    }

    /// <summary>
    /// The bar §3 step 5 gives a cell, with §5.9's bounds already resolved onto it.
    /// </summary>
    /// <param name="rule">The <c>dataBar</c> rule that won the cell.</param>
    /// <param name="bar">Its merged spec.</param>
    /// <param name="value">The cell's cached numeric value — §5.9's <c>v</c>.</param>
    /// <param name="statistics">The rule's statistics (§4).</param>
    /// <returns>The plan, or <see langword="null"/> when <see cref="Bounds"/> has no answer.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <remarks>
    /// The bounds are resolved here, where the statistics are, rather than at the paint site: FS-03
    /// consumes <see cref="CfResolvedFacets"/> and holds a cell rectangle, not a rule's range union,
    /// and asking it to reach back for §4's statistics would put a walk of the sheet behind a
    /// geometry call. Everything else §5.9 decides is a pure function of this record and the
    /// interior's size, which is what <see cref="Build"/> is.
    /// </remarks>
    /// <param name="prepared">The rule's §4 <c>formula</c> thresholds; see <see cref="Bounds"/>.</param>
    internal static CfDataBarPlan? Plan(
        CfRule rule,
        DataBarSpec bar,
        double value,
        CfRangeStatistics statistics,
        CfPreparedRule? prepared = null)
    {
        ArgumentNullException.ThrowIfNull(rule);

        return Bounds(bar, statistics, prepared) is (double barMin, double barMax)
            ? new CfDataBarPlan(rule, bar, value, barMin, barMax)
            : null;
    }

    /// <summary>
    /// §5.9's <c>u(v) = (clamp(v, barMin, barMax) − barMin) / (barMax − barMin)</c>.
    /// </summary>
    /// <param name="value">The cell's cached numeric value.</param>
    /// <param name="barMin">The lower bound, as <see cref="Bounds"/> resolved it.</param>
    /// <param name="barMax">The upper bound, guarded to be above <paramref name="barMin"/>.</param>
    /// <returns>The fraction, in <c>[0, 1]</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="barMax"/> is not above <paramref name="barMin"/>. That is
    /// <see cref="Bounds"/>' guard, which every caller has already been through; a zero span here
    /// would divide by zero and hand back a NaN nothing downstream could tell from a coordinate.
    /// </exception>
    internal static double Fraction(double value, double barMin, double barMax)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(barMax, barMin);

        return (Math.Clamp(value, barMin, barMax) - barMin) / (barMax - barMin);
    }

    /// <summary>
    /// §5.9's <c>p(v) = (MinLength + u(v) × (MaxLength − MinLength)) / 100 × usable</c>.
    /// </summary>
    /// <param name="minLength">§2's <c>MinLength</c>, as §1's twin merge left it.</param>
    /// <param name="maxLength">§2's <c>MaxLength</c>, likewise.</param>
    /// <param name="fraction"><c>u(v)</c>, from <see cref="Fraction"/>.</param>
    /// <param name="usable">The cell interior's width in points, inside the grid borders.</param>
    /// <returns>The bar's length in points.</returns>
    /// <remarks>
    /// <para>The two lengths are the file's, taken as §1 left them and not defaulted here. For a
    /// twinless bar that is the classic <b>10/90</b>, which is why <c>u = 0</c> gives a bar a tenth
    /// of <paramref name="usable"/> wide instead of nothing. x14's 0/100 are its element's own
    /// defaults and never reach a spec that has no twin.</para>
    /// <para>Spelled in §5.9's own order — the percentage first, scaled by <paramref name="usable"/>
    /// last — rather than algebraically rearranged, so a reader comparing this line with the section
    /// is comparing the same expression.</para>
    /// </remarks>
    internal static double Length(int minLength, int maxLength, double fraction, double usable) =>
        (minLength + (fraction * (maxLength - minLength))) / 100d * usable;

    /// <summary>
    /// §5.9's gradient tip: <c>tip.ch = fill.ch + (255 − fill.ch) × 0.85</c>, per channel.
    /// </summary>
    /// <param name="fill">The bar's own fill colour.</param>
    /// <returns>The colour at the far end of the gradient.</returns>
    /// <remarks>
    /// Expressed as an interpolation toward white because that is exactly what the formula is —
    /// white's channels are 255, so <c>lerp(fill, white, 0.85)</c> <em>is</em>
    /// <c>fill.ch + (255 − fill.ch) × 0.85</c> — and because
    /// <see cref="GradientFills.Interpolate"/> is the module-wide primitive for a per-channel sRGB
    /// blend and already carries a documented rounding mode. §5.9 states none of its own; see FS-04
    /// <b>OPEN-28</b>.
    /// </remarks>
    internal static Rgba GradientTip(Rgba fill) =>
        GradientFills.Interpolate(fill, Rgba.White, GradientTipFraction);

    /// <summary>
    /// §5.9's strip colour: <c>lerp(fill, tip, i/15)</c>, with <c>i = 0</c> at the leading end.
    /// </summary>
    /// <param name="fill">The bar's own fill colour.</param>
    /// <param name="index">The strip's index, <c>0</c> to <c>15</c>.</param>
    /// <returns>The strip's colour.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is outside 0–15.</exception>
    /// <remarks>
    /// The divisor is <c>15</c> and not <c>16</c>, which §5.9 states and which is what puts the fill
    /// exactly at strip 0 and the tip exactly at strip 15: the sixteen strips sample the ramp at its
    /// endpoints rather than at sixteen interior points.
    /// </remarks>
    internal static Rgba BandFill(Rgba fill, int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, GradientBandCount - 1);

        return GradientFills.Interpolate(fill, GradientTip(fill), index / (double)(GradientBandCount - 1));
    }

    /// <summary>
    /// The colour a bar is filled with for one value — §5.9's negative-fill ladder.
    /// </summary>
    /// <param name="bar">The merged spec.</param>
    /// <param name="value">The cell's cached numeric value.</param>
    /// <returns>The positive <c>Fill</c>, or the negative colour the ladder selects.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="bar"/> is null.</exception>
    /// <remarks>
    /// <para>"<c>v &lt; 0</c> uses the negative fill colour", and that colour is "<c>NegativeFill</c>
    /// when it is not null, else the positive <c>Fill</c> when <c>NegativeSameAsPositive</c> is set,
    /// else sRGB(255,0,0)" — the three rungs in §5.9's own order, so a stated colour wins over the
    /// flag rather than the other way round.</para>
    /// <para>A twinless bar never reaches the third rung and reaches the second for every negative
    /// value: §1's classic column sets <c>NegativeSameAsPositive</c> <b>true</b> and leaves
    /// <c>NegativeFill</c> null, so its negative bars are drawn in the positive colour. That is
    /// measured (Open 9) and is one of the two readings that reversed what had been implemented from
    /// x14's defaults — those would have painted them red.</para>
    /// <para><c>v == 0</c> takes the positive fill: §5.9's test is <c>v &lt; 0</c>, and negative zero
    /// compares as zero under it.</para>
    /// </remarks>
    internal static Rgba FillFor(DataBarSpec bar, double value)
    {
        ArgumentNullException.ThrowIfNull(bar);

        if (value >= 0)
        {
            return bar.Fill;
        }

        return bar.NegativeFill
            ?? (bar.NegativeSameAsPositive ? bar.Fill : NegativeFillFallback);
    }

    /// <summary>
    /// The colour a bar's outline is stroked in for one value — §5.9's <c>Border</c> bullet.
    /// </summary>
    /// <param name="bar">The merged spec.</param>
    /// <param name="value">The cell's cached numeric value.</param>
    /// <returns>The outline colour, whether or not <c>Border</c> is set.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="bar"/> is null.</exception>
    /// <remarks>
    /// <para>The bullet, taken apart. A positive bar's outline is "<c>BorderColor</c> — null → the
    /// bar's own fill colour". A negative bar's is "that same <c>BorderColor</c> when
    /// <c>NegativeBorderSameAsPositive</c> is set (its default, §1); otherwise it is
    /// <c>NegativeBorderColor</c>". So the flag chooses <em>which</em> member is read and the null
    /// fallback is the same sentence in either case.</para>
    /// <para><b>And "the bar's own fill colour" is the fill that bar actually uses</b>, which for a
    /// negative bar is <see cref="FillFor"/>'s answer and not the positive <c>Fill</c>. That is
    /// FS-04 Open 11's documented fallback stated in its own words — "§5.9's own 'null → the fill
    /// colour' applied to the fill the negative bar actually uses" — and it is written once here
    /// rather than only on the <c>NegativeBorderColor</c> rung, because the sentence it comes from
    /// is the bullet's general one and applies to a null <c>BorderColor</c> the same way. One
    /// consequence worth naming: a twin that sets <c>border</c>, states no <c>x14:borderColor</c>
    /// and leaves <c>NegativeBorderSameAsPositive</c> at its default outlines a positive bar in the
    /// positive fill and a negative one in the negative fill — "same as positive" selects the same
    /// <em>member</em>, and that member is null.</para>
    /// <para>Open 11's oracle variant is authored and queued to the FS-13 rig
    /// (<c>spec/fixtures/CF/open-11-negative-border-color-absent</c>) and may amend this; until it
    /// runs, §5.9's documented fallback is the requirement.</para>
    /// </remarks>
    internal static Rgba OutlineFor(DataBarSpec bar, double value)
    {
        ArgumentNullException.ThrowIfNull(bar);

        Rgba fill = FillFor(bar, value);

        return value >= 0 || bar.NegativeBorderSameAsPositive
            ? bar.BorderColor ?? fill
            : bar.NegativeBorderColor ?? fill;
    }

    /// <summary>§5.9's axis colour: "<c>AxisColor</c>, null → sRGB(0,0,0)".</summary>
    /// <param name="bar">The merged spec.</param>
    /// <returns>The stroke colour for the axis line.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="bar"/> is null.</exception>
    /// <remarks>
    /// §1 leaves <c>AxisColor</c> unset on a bar with no twin and gives the x14 element no default
    /// for it either, so black is reached by every bar that draws an axis without stating a colour
    /// — which, since a twinless bar renders through <c>none</c>, means every one that reaches it
    /// came from a twin that stated <c>@axisPosition</c> and no <c>x14:axisColor</c>.
    /// </remarks>
    internal static Rgba AxisColorFor(DataBarSpec bar)
    {
        ArgumentNullException.ThrowIfNull(bar);

        return bar.AxisColor ?? Rgba.Black;
    }

    /// <summary>
    /// §5.9's geometry for one cell: the bar, its bands and its vertical extent, in cell-local
    /// points.
    /// </summary>
    /// <param name="plan">The bar §3 step 5 gave the cell, with its bounds resolved.</param>
    /// <param name="interiorWidth">
    /// §5.9's <c>usable</c> — the cell interior's width in points, inside the grid borders. FS-03
    /// owns it; this front takes it as an input.
    /// </param>
    /// <param name="interiorHeight">The cell interior's height in points, for the 0.75 pt band.</param>
    /// <returns>The geometry.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="plan"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Either dimension is negative.</exception>
    /// <remarks>
    /// <para><b>One method over the merged spec, and no refusal.</b> §5.9's three axis positions,
    /// its mirror and its border are five clauses of the same construction rather than five
    /// entry points, which is what the section's own "none of them branches on whether an x14 twin
    /// existed" asks for: the <c>none</c> branch a twinless bar renders through is
    /// <see cref="Extent"/>'s <c>default</c> arm and not a separate path.</para>
    /// <para><b>The mirror is applied last and to everything.</b> "<c>Direction = rightToLeft</c> →
    /// mirror all x within the cell (<c>x → usable − x</c>)" — so <see cref="Extent"/> computes the
    /// branch in left-to-right coordinates and every x it produced, plus every band edge derived
    /// from them, goes through the same map. Doing it per clause would be five chances to miss one;
    /// <c>context</c> takes the identity map, which is §5.9's "LTR at M1" and not a gap.</para>
    /// <para><b>Nothing is clamped.</b> A short row gives <see cref="CfDataBarGeometry.Bottom"/>
    /// above <see cref="CfDataBarGeometry.Top"/> and the band inverts; §5.9 states the inset flatly
    /// and states no minimum height, and §5.10's measured answer for the same collision is to draw
    /// unclipped and let the ink overhang. Narrow bars are likewise drawn: §5.9's <c>automatic</c>
    /// bullet records Excel omitting a sub-point rectangle and says in the same breath that "nothing
    /// below licenses dropping a bar for being narrow".</para>
    /// </remarks>
    internal static CfDataBarGeometry Build(CfDataBarPlan plan, double interiorWidth, double interiorHeight)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentOutOfRangeException.ThrowIfNegative(interiorWidth);
        ArgumentOutOfRangeException.ThrowIfNegative(interiorHeight);

        DataBarSpec bar = plan.Bar;
        (double anchor, double tip, double? axisX) = Extent(plan, interiorWidth);

        bool mirror = bar.Direction == DataBarDirection.RightToLeft;
        double Mirrored(double x) => mirror ? interiorWidth - x : x;

        double from = Mirrored(anchor);
        double to = Mirrored(tip);

        return new CfDataBarGeometry(
            Start: Math.Min(from, to),
            End: Math.Max(from, to),
            Top: BandInsetPt,
            Bottom: interiorHeight - BandInsetPt,
            Bands: Bands(FillFor(bar, plan.Value), from, to, bar.Gradient),
            Axis: axisX is double at ? new CfBarAxis(Mirrored(at), AxisColorFor(bar)) : null,
            Outline: bar.Border ? OutlineFor(bar, plan.Value) : null);
    }

    /// <summary>
    /// §5.9's three <c>AxisPosition</c> bullets: the bar's two ends and the axis line's x, all in
    /// left-to-right cell-local points.
    /// </summary>
    /// <returns>
    /// The <c>Anchor</c> end — the axis where the branch draws one, the leading end where it does
    /// not, which is §5.9's "0 at the axis/leading end" for the gradient — the <c>Tip</c> end the
    /// bands run toward, and the axis line's x or <see langword="null"/>.
    /// </returns>
    /// <remarks>
    /// <para><b>Why the two ends are named rather than ordered.</b> The gradient runs from one
    /// specific end of the bar, and which end that is changes per branch: on <c>none</c> it is the
    /// leading edge, on <c>automatic</c>'s zero-spanning arm and on <c>middle</c> it is the axis,
    /// which sits at the bar's <em>higher</em> x for a negative value. <see cref="Build"/> orders
    /// them into <c>Start</c>/<c>End</c> after mirroring; the ordering cannot change the rectangle
    /// drawn, because an interval's two corners describe the same rectangle either way round.</para>
    /// <para><b><c>middle</c> is stated in <c>v</c>, not in <c>u(v)</c>.</b> §5.9 writes it as
    /// <c>v/M × 0.5×usable</c> with <c>M = max(barMax, −barMin)</c>, so — unlike the other two
    /// branches — it reads neither <c>MinLength</c>/<c>MaxLength</c> nor <c>u</c>'s clamp, and a
    /// value outside the cfvo span legitimately overhangs half the cell. Implemented as written.
    /// <c>M</c> is always positive: <see cref="Bounds"/>' guard leaves <c>barMax &gt; barMin</c>, so
    /// one of the two terms is above zero whatever the signs.</para>
    /// <para><b><c>automatic</c>'s <c>barMax ≤ 0</c> arm is FS-04 OPEN-31's subject.</b> There the
    /// bar is <c>[p(v), p(barMax)]</c>: it touches neither an axis nor the leading edge, so §5.9's
    /// "0 at the axis/leading end" names no end of it. The documented fallback implemented here is
    /// the end nearer the leading edge — <c>p(v)</c>, the lower x under LTR — which is the reading
    /// that keeps a gradient running toward the leading edge on every branch that draws no axis.
    /// Only a gradient bar can tell the two readings apart; the rectangle, the colours and the axis
    /// are the same either way.</para>
    /// </remarks>
    private static (double Anchor, double Tip, double? AxisX) Extent(CfDataBarPlan plan, double usable)
    {
        DataBarSpec bar = plan.Bar;
        double value = plan.Value;

        double P(double at) => Length(
            bar.MinLength,
            bar.MaxLength,
            Fraction(at, plan.BarMin, plan.BarMax),
            usable);

        switch (bar.AxisPosition)
        {
            case DataBarAxisPosition.Middle:
                {
                    // "axisX = 0.5×usable; M = max(barMax, −barMin); positive v → [axisX, axisX + v/M ×
                    // 0.5×usable]; negative v → [axisX − |v|/M × 0.5×usable, axisX]" — one expression
                    // for both, because `axisX + v/M × half` already subtracts for a negative v.
                    double axisX = 0.5 * usable;
                    double magnitude = Math.Max(plan.BarMax, -plan.BarMin);

                    return (axisX, axisX + (value / magnitude * 0.5 * usable), axisX);
                }

            case DataBarAxisPosition.Automatic when plan.BarMin >= 0:

                // "if barMin ≥ 0 → bar = [p(barMin), p(v)]" — no Line, and the minimum value's own
                // bar is zero-width because both ends are then p(barMin).
                return (P(plan.BarMin), P(value), null);

            case DataBarAxisPosition.Automatic when plan.BarMax <= 0:

                // "if barMax ≤ 0 → bar = [p(v), p(barMax)]" — no Line. See OPEN-31 above for which
                // of these two ends the gradient starts at.
                return (P(value), P(plan.BarMax), null);

            case DataBarAxisPosition.Automatic:

                // "else bar spans [min(p(0),p(v)), max(p(0),p(v))] and a vertical axis Line is drawn
                // at x = p(0)". Purely proportional and not capped — measured, Open 6 resolved — so
                // p(0) is the same expression as every other length and takes no clamp of its own.
                return (P(0), P(value), P(0));

            default:

                // "AxisPosition = none: bar = [0, p(v)] from leading edge … no axis line", which is
                // also §1's classic default column and so every twinless bar's branch.
                return (0d, P(value), null);
        }
    }

    /// <summary>
    /// The bar's fill as strips: §5.9's sixteen for a gradient, one covering the whole bar for a
    /// solid.
    /// </summary>
    /// <remarks>
    /// <para>Every edge is computed from <paramref name="from"/> and <paramref name="to"/> by the
    /// same expression, so band <c>i</c>'s far edge and band <c>i+1</c>'s near edge are the same
    /// double and the strips tile the bar with no seam — and the sixteenth's far edge is
    /// <paramref name="to"/> itself rather than a sixteen-step sum of it.</para>
    /// <para><paramref name="from"/> is the anchor end and <paramref name="to"/> the tip, so strip 0
    /// carries the fill and strip 15 the tip colour whichever way round the two sit on the x axis
    /// (§5.9: "strip i (0 at the axis/leading end)"). Each band's own corners are ordered, so a
    /// band is always a drawable rectangle even when the strips run right to left.</para>
    /// <para>The solid arm is the one §5.9 gives a bar whose twin clears <c>@gradient</c>: "one
    /// FillRect", and it is this one band.</para>
    /// </remarks>
    private static CfBarBand[] Bands(Rgba fill, double from, double to, bool gradient)
    {
        if (!gradient)
        {
            return [new CfBarBand(Math.Min(from, to), Math.Max(from, to), fill)];
        }

        var bands = new CfBarBand[GradientBandCount];
        for (int index = 0; index < GradientBandCount; index++)
        {
            double near = Edge(index);
            double far = Edge(index + 1);
            bands[index] = new CfBarBand(Math.Min(near, far), Math.Max(near, far), BandFill(fill, index));
        }

        return bands;

        double Edge(int at) => at == GradientBandCount
            ? to
            : from + ((to - from) * at / GradientBandCount);
    }
}
