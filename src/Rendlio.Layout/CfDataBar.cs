using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// One vertical strip of a data bar's fill, in cell-local points (FS-04 §5.9).
/// </summary>
/// <remarks>
/// A gradient bar is a row of these and a solid one is a single band covering the whole bar, so the
/// paint site emits the same op for either and never branches on <c>Gradient</c> a second time. The
/// IR has no gradient operator, which is why the strips exist — and why such a bar is reported
/// <c>approximated</c> with W2506.
/// </remarks>
/// <param name="Left">The band's left edge, measured from the cell's left edge.</param>
/// <param name="Right">Its right edge, on the same axis.</param>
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
/// The line's centre, measured from the cell's left edge — where zero falls between the bar's two
/// bounds under <c>automatic</c>, the middle of the bar's room under <c>middle</c>, both mirrored
/// when the bar is <c>rightToLeft</c>.
/// </param>
/// <param name="Color">
/// The stroke colour: §5.9's <c>AxisColor</c>, or white where the spec states none.
/// </param>
internal readonly record struct CfBarAxis(double X, Rgba Color);

/// <summary>
/// The geometry one data bar paints inside one cell (FS-04 §5.9), in points, relative to the
/// <b>cell's</b> top-left corner (FS-00 §6).
/// </summary>
/// <remarks>
/// <para><b>Cell-local, because page placement is not this section's.</b> FS-03 owns where a cell sits
/// on a page and how large it is (§9, §12 layer 4); §5.9 owns what is drawn inside it.</para>
/// <para><b>Every x is already mirrored.</b> §5.9's <c>rightToLeft</c> bullet says "mirror all x within
/// the cell", and this record is where that has happened — to the bar, its bands, its outline and its
/// axis. Nothing downstream re-reads <see cref="DataBarSpec.Direction"/>; a paint site that did would
/// mirror twice.</para>
/// </remarks>
/// <param name="Start">
/// The bar's lower-x edge, and <see cref="End"/> its higher-x edge. The two are equal for a bar of no
/// length, which draws nothing but its axis.
/// </param>
/// <param name="End">The bar's higher-x edge — see <see cref="Start"/>.</param>
/// <param name="Top">The bar's top edge.</param>
/// <param name="Bottom">Its bottom edge; never above <see cref="Top"/>.</param>
/// <param name="Bands">
/// The fill strips in §5.9's own order — the undiluted colour first, at the end the bar grows from —
/// tiling <c>[Start, End]</c> exactly. One for a solid bar, none for a bar of no length.
/// </param>
/// <param name="Axis">
/// The vertical axis line, or <see langword="null"/> when the bar draws none: always on the
/// <c>none</c> branch, and on <c>automatic</c> when the bounds do not lie on both sides of zero.
/// </param>
/// <param name="Outline">
/// The colour of §5.9's outline, or <see langword="null"/> when <c>Border</c> is clear and none is
/// drawn. It lies inside the bar: its outer edge is <c>[Start, End] × [Top, Bottom]</c>.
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
/// length functions, the negative-fill ladder, the gradient's strips, and the cell-local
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
/// <para><b>What a twinless bar therefore looks like</b>: the classic 10/90 makes the <em>minimum</em>
/// value's bar a tenth of the room wide rather than zero-width, and it starts at the leading end.
/// Beside an axis the two lengths work differently, and <see cref="Extent"/> has them.</para>
/// <para><b>All of §5.9 is implemented here</b>, and <see cref="Build"/> refuses no spec: the three
/// axis positions, the <c>rightToLeft</c> mirror, the border and the negative colours are one
/// method over the merged record.</para>
/// <para><b>Every constant below is read off Excel's own export</b> (build 16.0.20625, workbook
/// <c>tools/oracle-probe/fs04-cf-paint-author.py</c>): eight row heights from 9 to 100 pt and seven
/// column widths give the same four insets, so the bar's room is the cell less a constant frame.
/// Excel's lengths are whole multiples of 0.12 pt, which is the accuracy of all of them.</para>
/// </remarks>
internal static class CfDataBar
{
    /// <summary>What §5.9 keeps free between the cell's edge and the bar, left, right and top: 1.44 pt.</summary>
    internal const double InsetPt = 1.44;

    /// <summary>The same at the bottom, <b>2.4 pt</b>.</summary>
    internal const double BottomInsetPt = 2.4;

    /// <summary>§5.9's most strips of a gradient bar.</summary>
    /// <remarks>
    /// The two ends of a gradient are at most 216 steps of a channel apart, so 64 strips are at most
    /// four steps each — under what an eye or a raster comparison tells from a ramp.
    /// </remarks>
    internal const int MaxGradientBands = 64;

    /// <summary>§5.9's narrowest strip, in points: a pixel at 150 dpi.</summary>
    internal const double MinBandWidthPt = 0.48;

    /// <summary>
    /// §5.9's gradient tip: <c>tip.ch = fill.ch + ⌊(255 − fill.ch) × 0.85⌋</c>, i.e. how far the tip
    /// travels from the fill toward white. Exact on ten fills, thirty channels.
    /// </summary>
    internal const double GradientTipFraction = 0.85;

    /// <summary>FS-09 §3 detail for a gradient bar.</summary>
    internal const string GradientDetail =
        "a gradient data bar is drawn as up to 64 strips of one colour each, because the IR has no "
        + "gradient operator (FS-04 §5.9); its place, its length and its two end colours are exact";

    /// <summary>FS-09 §3 detail for a bar whose bounds are too far apart to be subtracted.</summary>
    internal const string SpanOverflowDetail =
        "the data bar is not drawn: its lowest and its highest value are further apart than a number "
        + "can hold, so no length can be computed (FS-04 §5.9)";

    /// <summary>§5.9's axis stroke width, in points.</summary>
    internal const double AxisWidthPt = 0.96;

    /// <summary>
    /// §5.9's border stroke width, in points. The same number as <see cref="AxisWidthPt"/> and a
    /// separate constant, because the section states it in a separate bullet about a different stroke.
    /// </summary>
    internal const double BorderWidthPt = 0.96;

    /// <summary>§5.9's axis dash pattern, in points: 2.88 on, 0.96 off.</summary>
    /// <remarks>
    /// The pattern belongs to the page and not to the cell: its dashes begin at whole periods from the
    /// top of the paper and <see cref="AxisDashPhasePt"/>, so the line runs through a column of cells
    /// whatever their heights are.
    /// </remarks>
    internal static IReadOnlyList<double> AxisDashPt { get; } = [2.88, 0.96];

    /// <summary>Where the first dash of <see cref="AxisDashPt"/> begins, in points from the top of the paper.</summary>
    internal const double AxisDashPhasePt = 0.48;

    /// <summary>What Excel draws a colour in that the file asks for and does not state: white.</summary>
    private static readonly Rgba Unstated = Rgba.White;

    /// <summary>
    /// §5.9's first sentence: <c>barMin</c> and <c>barMax</c> resolved through §4.
    /// </summary>
    /// <param name="bar">The merged spec, whose two <c>cfvo</c> are §4's input.</param>
    /// <param name="statistics">The rule's statistics over its own range union (§4, §7).</param>
    /// <returns>
    /// The bounds, or <see langword="null"/> where §4 resolves either <c>cfvo</c> to nothing — a
    /// domain holding no number, which leaves <c>min(V)</c> and <c>max(V)</c> undefined — and where
    /// the two are further apart than a double holds (FS-04 §5.9; reported by <see cref="CfRuleCollection.ReportBarSpan"/>).
    /// </returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    /// <remarks>
    /// <para>The null is <see cref="CfCfvo.Resolve"/>'s and carries that method's reasoning: a bar is
    /// only ever built for a cell holding a number, and a numeric cell inside the rule's own ranges
    /// is inside its statistics domain by construction, so a rule that paints a bar somewhere always
    /// has a non-empty <c>V</c>. It is returned rather than thrown because "unreachable" is an
    /// argument about the caller and this method is not the place to enforce it.</para>
    /// <para><b>Two bounds that coincide or cross are not moved here.</b> §5.9 gives every bar of such a
    /// rule half its room, whatever the values are; <see cref="Plan"/> puts the value in the middle of a
    /// span of its own, so that nothing downstream has a case for it.</para>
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

        return double.IsFinite(barMax - barMin) ? (barMin, barMax) : null;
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
    /// geometry call. Everything else §5.9 decides is a pure function of this record and the cell's
    /// size, which is what <see cref="Build"/> is.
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

        if (Bounds(bar, statistics, prepared) is not (double barMin, double barMax))
        {
            return null;
        }

        if (barMax <= barMin)
        {
            // §5.9: a scale with no extent gives every bar half its room — measured where all values are
            // equal, where both bounds are one number, and where the lower one is above the higher. A
            // span from half the value to one and a half times it says so and keeps the value's sign,
            // which the axis is placed by; a zero has none and gets a span of either sign.
            double half = value == 0d ? 1d : Math.Abs(value) / 2d;
            (barMin, barMax) = (value - half, value + half);
            if (!double.IsFinite(barMax - barMin) || barMax <= barMin)
            {
                return null;
            }
        }

        return new CfDataBarPlan(rule, bar, value, barMin, barMax);
    }

    /// <summary>
    /// §5.9's <c>u(v) = (clamp(v, barMin, barMax) − barMin) / (barMax − barMin)</c>.
    /// </summary>
    /// <param name="value">The cell's cached numeric value.</param>
    /// <param name="barMin">The lower bound, as <see cref="Bounds"/> resolved it.</param>
    /// <param name="barMax">The upper bound, above <paramref name="barMin"/>.</param>
    /// <returns>The fraction, in <c>[0, 1]</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="barMax"/> is not above <paramref name="barMin"/>. That is
    /// <see cref="Plan"/>'s guard, which every caller has already been through; a zero span here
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

    /// <summary>§5.9's gradient tip: <c>tip.ch = fill.ch + ⌊(255 − fill.ch) × 0.85⌋</c>, per channel.</summary>
    /// <param name="fill">The bar's own fill colour.</param>
    /// <returns>The colour at the far end of the gradient.</returns>
    /// <remarks>The floor is Excel's: 5 becomes 217 and not 218, 25 becomes 220 and not 221.</remarks>
    internal static Rgba GradientTip(Rgba fill)
    {
        static byte Channel(byte channel) => (byte)(channel + Math.Floor((255 - channel) * GradientTipFraction));

        return Rgba.FromRgb(Channel(fill.R), Channel(fill.G), Channel(fill.B));
    }

    /// <summary>
    /// §5.9's strip colour: <c>lerp(fill, tip, i / (n − 1))</c>, with <c>i = 0</c> at the end the bar
    /// grows from.
    /// </summary>
    /// <param name="fill">The bar's own fill colour.</param>
    /// <param name="index">The strip's index.</param>
    /// <param name="count">How many strips the bar has.</param>
    /// <returns>The strip's colour.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is outside the strips.</exception>
    /// <remarks>
    /// The divisor is <c>n − 1</c>, which is what puts the fill exactly at the first strip and the tip
    /// exactly at the last.
    /// </remarks>
    internal static Rgba BandFill(Rgba fill, int index, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, count);

        return count == 1 ? fill : GradientFills.Interpolate(fill, GradientTip(fill), index / (double)(count - 1));
    }

    /// <summary>
    /// The colour a bar is filled with for one value — §5.9's negative-fill ladder.
    /// </summary>
    /// <param name="bar">The merged spec.</param>
    /// <param name="value">The cell's cached numeric value.</param>
    /// <returns>The positive <c>Fill</c>, or the negative colour the ladder selects.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="bar"/> is null.</exception>
    /// <remarks>
    /// <para>A negative value's colour is <c>NegativeFill</c>, or the positive <c>Fill</c> when
    /// <c>NegativeSameAsPositive</c> is set, or white: a flag that asks for a colour of its own and a file
    /// that states none leave a bar of the paper's colour (measured).</para>
    /// <para>A twinless bar takes the second for every negative value: §1's classic column sets
    /// <c>NegativeSameAsPositive</c> <b>true</b> and leaves <c>NegativeFill</c> null, so its negative bars
    /// are drawn in the positive colour (measured, Open 9).</para>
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
            ?? (bar.NegativeSameAsPositive ? bar.Fill : Unstated);
    }

    /// <summary>
    /// The colour a bar's outline is stroked in for one value — §5.9's <c>Border</c> bullet.
    /// </summary>
    /// <param name="bar">The merged spec.</param>
    /// <param name="value">The cell's cached numeric value.</param>
    /// <returns>The outline colour, whether or not <c>Border</c> is set.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="bar"/> is null.</exception>
    /// <remarks>
    /// A positive bar's outline is <c>BorderColor</c>. A negative bar's is that same colour when
    /// <c>NegativeBorderSameAsPositive</c> is set, which is its default, and otherwise
    /// <c>NegativeBorderColor</c>. The one of the two that the file leaves out is white (measured; an
    /// earlier reading of Open 11 took it for black, from a file whose axis colour was).
    /// </remarks>
    internal static Rgba OutlineFor(DataBarSpec bar, double value)
    {
        ArgumentNullException.ThrowIfNull(bar);

        return (value >= 0 || bar.NegativeBorderSameAsPositive ? bar.BorderColor : bar.NegativeBorderColor) ?? Unstated;
    }

    /// <summary>§5.9's axis colour, white when the file states none.</summary>
    /// <param name="bar">The merged spec.</param>
    /// <returns>The stroke colour for the axis line.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="bar"/> is null.</exception>
    internal static Rgba AxisColorFor(DataBarSpec bar)
    {
        ArgumentNullException.ThrowIfNull(bar);

        return bar.AxisColor ?? Unstated;
    }

    /// <summary>
    /// §5.9's geometry for one cell: the bar, its bands and its axis, in cell-local points.
    /// </summary>
    /// <param name="plan">The bar §3 step 5 gave the cell, with its bounds resolved.</param>
    /// <param name="cellWidth">
    /// The cell's width on the page, in points; a merged range's when the cell anchors one.
    /// </param>
    /// <param name="cellHeight">Its height on the page.</param>
    /// <returns>The geometry.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="plan"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Either dimension is negative.</exception>
    /// <remarks>
    /// <para><b>One method over the merged spec, and no refusal.</b> §5.9's three axis positions, its
    /// mirror and its border are clauses of one construction, which is what the section's own "none of
    /// them branches on whether an x14 twin existed" asks for.</para>
    /// <para><b>The mirror is applied last and to everything</b>: "<c>Direction = rightToLeft</c> →
    /// mirror all x within the cell". <c>context</c> takes the identity map, which is §5.9's "LTR at
    /// M1" and not a gap.</para>
    /// <para><b>The frame round the bar does not take part in the print scale.</b> A sheet printed at half
    /// size keeps the four insets, the outline's width and the bar's distance from the axis (measured,
    /// build 16.0.20625), so this method is given the cell as the page has it and scales nothing.</para>
    /// <para>A cell smaller than the frame round the bar has no room for one: the bar is then of no
    /// length, or of no height, and nothing of it is drawn.</para>
    /// </remarks>
    internal static CfDataBarGeometry Build(CfDataBarPlan plan, double cellWidth, double cellHeight)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentOutOfRangeException.ThrowIfNegative(cellWidth);
        ArgumentOutOfRangeException.ThrowIfNegative(cellHeight);

        DataBarSpec bar = plan.Bar;
        double room = Math.Max(0d, cellWidth - (2d * InsetPt));
        (double anchor, double tip, double? axisX) = Extent(plan, room);

        bool mirror = bar.Direction == DataBarDirection.RightToLeft;
        double Placed(double x) => InsetPt + (mirror ? room - x : x);

        double from = Placed(anchor);
        double to = Placed(tip);
        double bottom = Math.Max(InsetPt, cellHeight - BottomInsetPt);
        bool drawn = from != to && bottom > InsetPt;

        return new CfDataBarGeometry(
            Start: Math.Min(from, to),
            End: Math.Max(from, to),
            Top: InsetPt,
            Bottom: bottom,
            Bands: drawn ? Bands(FillFor(bar, plan.Value), from, to, bar.Gradient) : [],
            Axis: axisX is double at && room > 0d ? new CfBarAxis(Placed(at), AxisColorFor(bar)) : null,
            Outline: drawn && bar.Border ? OutlineFor(bar, plan.Value) : null);
    }

    /// <summary>
    /// §5.9's three <c>AxisPosition</c> bullets: the bar's two ends and the axis line's x, in points
    /// from the left edge of the bar's room, before any mirroring.
    /// </summary>
    /// <returns>
    /// The <c>Anchor</c> end, which the bar grows from and where a gradient is undiluted, the
    /// <c>Tip</c> end, and the axis line's centre or <see langword="null"/>.
    /// </returns>
    /// <remarks>
    /// <para><b>A bar beside an axis starts at the line's edge and keeps its length.</b> The line is
    /// <see cref="AxisWidthPt"/> wide and centred on zero; the bar goes from the edge of the line outward
    /// and is cut off at the end of the room. So the longest bar loses the half line and the others do
    /// not, which is what Excel's rectangles show. The line itself moves by its own width over the
    /// room: its left edge would stand at the left end for a zero there, less the line, and stands at the
    /// right end for a zero at the other.</para>
    /// <para><b>Beside an axis half of <c>MinLength</c> goes to each side</b>: a bar is
    /// <c>MinLength ÷ 2</c> long and the value's share of <c>MaxLength − MinLength</c> longer, and the
    /// axis keeps the same distance from both ends. Measured at 0/100, 10/90 and 20/60 for each axis
    /// position; a zero has a bar as soon as <c>MinLength</c> is not zero.</para>
    /// <para><b>The all-negative arm grows from the far end</b> (Open 31, resolved): its bar is
    /// <c>[p(v), room]</c> and the undiluted end of its gradient is the room's end. It has an axis only
    /// when the lengths leave room for one.</para>
    /// </remarks>
    private static (double Anchor, double Tip, double? AxisX) Extent(CfDataBarPlan plan, double room)
    {
        DataBarSpec bar = plan.Bar;
        double value = Math.Clamp(plan.Value, plan.BarMin, plan.BarMax);
        double share = Fraction(value, plan.BarMin, plan.BarMax);

        // The two lengths beside an axis, as parts of the room.
        double least = bar.MinLength / 200d;
        double range = (bar.MaxLength - bar.MinLength) / 100d;

        switch (bar.AxisPosition)
        {
            case DataBarAxisPosition.Middle:

                // "M = max(barMax, −barMin)", and each side has half the room.
                double magnitude = Math.Max(plan.BarMax, -plan.BarMin);
                return FromAxis(0.5, least + (Math.Abs(value) / magnitude * 0.5 * range));

            case DataBarAxisPosition.Automatic when plan.BarMin >= 0:
                return (0d, (least + (share * range)) * room, null);

            case DataBarAxisPosition.Automatic when plan.BarMax <= 0:
                double axis = 0.5 + (0.5 * range);
                return axis >= 1d
                    ? (room, share * room, null)
                    : FromAxis(axis, least + ((1d - share) * range));

            case DataBarAxisPosition.Automatic:

                // Purely proportional and not capped — measured, Open 6 resolved.
                return FromAxis(
                    0.5 + ((Fraction(0d, plan.BarMin, plan.BarMax) - 0.5) * range),
                    least + (Math.Abs(value) / (plan.BarMax - plan.BarMin) * range));

            default:

                // "AxisPosition = none: bar = [0, p(v)] from the leading end … no axis line", which is
                // also §1's classic default column and so every twinless bar's branch.
                return (0d, Length(bar.MinLength, bar.MaxLength, share, room), null);
        }

        (double, double, double?) FromAxis(double at, double length)
        {
            double line = (at * room) + (AxisWidthPt * (at - 0.5));
            double side = length <= 0d ? 0d : value < 0d ? -1d : 1d;
            double anchor = Math.Clamp(line + (side * AxisWidthPt / 2d), 0d, room);
            return (anchor, Math.Clamp(anchor + (side * length * room), 0d, room), line);
        }
    }

    /// <summary>
    /// The bar's fill as strips: a row of them for a gradient, one covering the whole bar for a solid.
    /// </summary>
    /// <remarks>
    /// Every edge is computed from <paramref name="from"/> and <paramref name="to"/> by the same
    /// expression, so one band's far edge and the next one's near edge are the same double and the
    /// strips tile the bar with no seam. Each band's own corners are ordered, so a band is a drawable
    /// rectangle even when the strips run right to left.
    /// </remarks>
    private static CfBarBand[] Bands(Rgba fill, double from, double to, bool gradient)
    {
        int count = gradient
            ? Math.Clamp((int)Math.Ceiling(Math.Abs(to - from) / MinBandWidthPt), 1, MaxGradientBands)
            : 1;

        var bands = new CfBarBand[count];
        for (int index = 0; index < count; index++)
        {
            double near = Edge(index);
            double far = Edge(index + 1);
            bands[index] = new CfBarBand(Math.Min(near, far), Math.Max(near, far), BandFill(fill, index, count));
        }

        return bands;

        double Edge(int at) => at == count ? to : from + ((to - from) * at / count);
    }
}
