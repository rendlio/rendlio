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
/// The geometry one data bar paints inside one cell (FS-04 §5.9), in points, relative to the
/// <b>cell interior's</b> top-left corner (FS-00 §6).
/// </summary>
/// <remarks>
/// <para><b>Cell-local, because page placement is not this section's.</b> FS-03 owns where a cell
/// sits on a page and how wide its interior is (§9, §12 layer 4); §5.9 owns what is drawn inside it
/// and states every one of its numbers as a fraction of <c>usable</c> or as an inset from the
/// interior's edges. Producing page coordinates here would fix a bar against a pagination this
/// module has not been given.</para>
/// <para><b>What is deliberately absent.</b> There is no border rectangle and no axis colour, width
/// or dash: FS-04 §5.9's <c>Border</c> bullet and its <c>automatic</c>/<c>middle</c> axis bullets
/// are the x14 child's, and <see cref="CfDataBar.Renders"/> refuses to build geometry for a bar that
/// needs them rather than let a caller read a silent zero. <see cref="AxisX"/> is here because the
/// <c>none</c> branch has a positive answer for it — there is no axis line, even for data spanning
/// zero — and an assertion needs somewhere to read that.</para>
/// </remarks>
/// <param name="Start">
/// The bar's leading edge. Zero on the <c>none</c> branch, which draws <c>[0, p(v)]</c> from the
/// interior's leading edge.
/// </param>
/// <param name="End">Its trailing edge — <c>p(v)</c> on the <c>none</c> branch.</param>
/// <param name="Top">The band's top edge: §5.9's 0.75 pt inset from the interior's top.</param>
/// <param name="Bottom">Its bottom edge: the interior's height less the same inset.</param>
/// <param name="Bands">
/// The fill strips, leading end first, tiling <c>[Start, End]</c> exactly. Sixteen for a gradient
/// bar, one for a solid one.
/// </param>
/// <param name="AxisX">
/// Where the vertical axis line is drawn, or <see langword="null"/> when the bar draws none. Always
/// null on the <c>none</c> branch — §5.9 says so for every value, including one that spans zero.
/// </param>
internal sealed record CfDataBarGeometry(
    double Start,
    double End,
    double Top,
    double Bottom,
    IReadOnlyList<CfBarBand> Bands,
    double? AxisX);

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
/// <para><b>Half of §5.9 is deliberately not implemented here</b> — see
/// <see cref="Renders"/>. <see cref="Build"/> refuses rather than approximating, on the precedent
/// <see cref="CfMatcher"/> sets for a section whose child has not landed: the alternative is a
/// silently wrong rectangle, which FS-00 §7 forbids more strongly than it forbids a gap.</para>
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

    /// <summary>FS-09 §3 detail for a gradient bar drawn as sixteen bands.</summary>
    internal const string GradientDetail =
        "a gradient data bar is drawn as 16 equal-width bands because the IR has no gradient "
        + "operator (FS-04 §5.9); the bar is rendered, its fill is a stepped approximation";

    /// <summary>§5.9's fallback negative fill when no colour and no flag supplies one: sRGB(255,0,0).</summary>
    private static readonly Rgba NegativeFillFallback = Rgba.FromRgb(0xFF_0000u);

    /// <summary>
    /// Whether this front can draw the bar a spec describes — the one predicate that decides both
    /// what <see cref="Build"/> accepts and what the report claims was rendered.
    /// </summary>
    /// <param name="bar">The merged spec (FS-04 §1, §2).</param>
    /// <returns>Whether §5.9's <c>none</c> branch, left-to-right and unbordered, covers it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="bar"/> is null.</exception>
    /// <remarks>
    /// <para>Three of §5.9's bullets are the x14 child's and this one names all three: the
    /// <c>automatic</c> and <c>middle</c> axis positions, the <c>rightToLeft</c> mirror, and the
    /// <c>Border</c> outline. Each is reachable only from an x14 twin — §1's classic default column
    /// gives a twinless bar <c>none</c>, <c>context</c> and <c>false</c> — so a workbook holding no
    /// <c>x14:dataBar</c> is covered whole.</para>
    /// <para><b>One predicate, two call sites, deliberately.</b> <see cref="Build"/> throws for a
    /// bar this returns false for, and FS-04 §3's collection pass reports nothing for one — because
    /// a rule counted <c>rendered</c> that this front cannot draw would be the module claiming to
    /// have honoured a rule it declines. Written once so the two cannot drift as the x14 child lands
    /// its bullets: it deletes clauses here and both sides follow.</para>
    /// <para><c>Direction.Context</c> is <em>not</em> a gap: §5.9 resolves it to LTR at M1 and defers
    /// RTL to M5, so a bar carrying it is fully specified and takes the same geometry as
    /// <c>leftToRight</c>.</para>
    /// </remarks>
    internal static bool Renders(DataBarSpec bar)
    {
        ArgumentNullException.ThrowIfNull(bar);

        return bar.AxisPosition == DataBarAxisPosition.None
            && bar.Direction != DataBarDirection.RightToLeft
            && !bar.Border;
    }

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
    internal static (double Min, double Max)? Bounds(DataBarSpec bar, CfRangeStatistics statistics)
    {
        ArgumentNullException.ThrowIfNull(bar);
        ArgumentNullException.ThrowIfNull(statistics);

        if (CfCfvo.Resolve(bar.Min, statistics) is not double barMin
            || CfCfvo.Resolve(bar.Max, statistics) is not double barMax)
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
    internal static CfDataBarPlan? Plan(
        CfRule rule,
        DataBarSpec bar,
        double value,
        CfRangeStatistics statistics)
    {
        ArgumentNullException.ThrowIfNull(rule);

        return Bounds(bar, statistics) is (double barMin, double barMax)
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
    /// <exception cref="NotSupportedException">
    /// The bar needs a §5.9 bullet the x14 child owns — see <see cref="Renders"/>.
    /// </exception>
    /// <remarks>
    /// <para><b>The <c>none</c> branch, whole:</b> "bar = <c>[0, p(v)]</c> from leading edge;
    /// <c>v &lt; 0</c> uses the negative fill colour; no axis line". All three are here, and the
    /// third is a positive answer rather than an omission — data spanning zero draws no axis under
    /// this branch, which is what separates it from <c>automatic</c>.</para>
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
        if (!Renders(bar))
        {
            throw NotLanded(bar);
        }

        double length = Length(
            bar.MinLength,
            bar.MaxLength,
            Fraction(plan.Value, plan.BarMin, plan.BarMax),
            interiorWidth);

        return new CfDataBarGeometry(
            Start: 0d,
            End: length,
            Top: BandInsetPt,
            Bottom: interiorHeight - BandInsetPt,
            Bands: Bands(FillFor(bar, plan.Value), start: 0d, end: length, bar.Gradient),
            AxisX: null);
    }

    /// <summary>
    /// The bar's fill as strips: §5.9's sixteen for a gradient, one covering the whole bar for a
    /// solid.
    /// </summary>
    /// <remarks>
    /// <para>Every edge is computed from <paramref name="start"/> and <paramref name="end"/> by the
    /// same expression, so band <c>i</c>'s right edge and band <c>i+1</c>'s left edge are the same
    /// double and the strips tile the bar with no seam — and the sixteenth's right edge is
    /// <paramref name="end"/> itself rather than a sixteen-step sum of it.</para>
    /// <para>The solid arm is the seam the x14 child shares: a bar whose twin clears
    /// <c>@gradient</c> is "one FillRect", and it is this one band.</para>
    /// </remarks>
    private static CfBarBand[] Bands(Rgba fill, double start, double end, bool gradient)
    {
        if (!gradient)
        {
            return [new CfBarBand(start, end, fill)];
        }

        var bands = new CfBarBand[GradientBandCount];
        for (int index = 0; index < GradientBandCount; index++)
        {
            bands[index] = new CfBarBand(Edge(index), Edge(index + 1), BandFill(fill, index));
        }

        return bands;

        double Edge(int at) => at == GradientBandCount
            ? end
            : start + ((end - start) * at / GradientBandCount);
    }

    /// <summary>
    /// The refusal for a bar whose §5.9 bullet belongs to the x14 child, naming which bullet.
    /// </summary>
    /// <remarks>
    /// Shaped like <see cref="CfMatcher"/>'s <c>NotLanded</c>, and reachable for the same reason it
    /// is: FS-04 §3's collection pass reports nothing for a bar <see cref="Renders"/> declines, so no
    /// conversion asks this type for geometry it cannot produce.
    /// </remarks>
    private static NotSupportedException NotLanded(DataBarSpec bar) => new(
        $"FS-04 §5.9's '{Missing(bar)}' bullet is the x14 data-bar child's and has not landed. "
        + "A twinless bar takes §1's classic default column and never reaches it.");

    /// <summary>Which of the three unlanded bullets a spec needs, in the order §5.9 states them.</summary>
    private static string Missing(DataBarSpec bar) => bar.AxisPosition switch
    {
        DataBarAxisPosition.Automatic => "AxisPosition = automatic",
        DataBarAxisPosition.Middle => "AxisPosition = middle",
        _ when bar.Direction == DataBarDirection.RightToLeft => "Direction = rightToLeft",
        _ => "Border",
    };
}
