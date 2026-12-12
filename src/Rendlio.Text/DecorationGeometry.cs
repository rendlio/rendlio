using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Text;

/// <summary>
/// Where one styled run's glyphs were drawn — everything FS-06 §8's table needs about a run in order
/// to place a rectangle beside it.
/// </summary>
/// <remarks>
/// <para>
/// The four geometric members are the FS's own symbols: <see cref="XPt"/> and
/// <see cref="AdvancePt"/> are the run's origin and its <c>wRun</c>, <see cref="SizePt"/> is the
/// <c>sizePt</c> every ratio in §8 is multiplied by and <see cref="YBaselinePt"/> is <c>yB</c>.
/// </para>
/// <para>
/// <b>The last two are FS-06 §7's, not the styled run's.</b> §7's closing bullet says decoration
/// geometry for a super/subscript run "uses the reduced size's metrics at the shifted baseline", so
/// <see cref="SizePt"/> is <see cref="RunPlacement.EffectiveSizePt"/> and
/// <see cref="YBaselinePt"/> is <see cref="RunPlacement.YBaselinePt"/> — a decoration built from
/// <see cref="StyledRun.SizePt"/> and the segment baseline instead would draw a full-size rule
/// through the empty space above a subscript. There is therefore no <c>vertAlign</c> branch in this
/// file at all: the branch is <c>VertAlignGeometry.PlacementOf</c>'s, once per styled run, and §8
/// reads one pair whatever it decided.
/// </para>
/// </remarks>
/// <param name="XPt">The run's origin — the pen position its first glyph was drawn at, in points.</param>
/// <param name="AdvancePt">
/// FS-06 §8's <c>wRun</c>: the run's advance width in points, interior and trailing spaces included
/// (<see cref="DecorationGeometry.SpanIncludesTrailingSpace"/>).
/// </param>
/// <param name="SizePt">FS-06 §7's effective size for this run, in points.</param>
/// <param name="YBaselinePt">FS-06 §8's <c>yB</c>: the run's baseline, in the segment's own coordinates.</param>
/// <param name="Rgba">
/// The run's colour as <c>0xRRGGBBAA</c>. FS-06 §8: "all decoration rects use the run's rgba".
/// </param>
/// <param name="ContentSpan">The accounting span for the segment (FS-06 §8, <see cref="CellContentSpan"/>).</param>
internal readonly record struct DecoratedRun(
    double XPt,
    double AdvancePt,
    double SizePt,
    double YBaselinePt,
    uint Rgba,
    CellContentSpan ContentSpan);

/// <summary>
/// Which kinds of rule FS-06 §8 actually drew — what §8's report is a claim about.
/// </summary>
/// <remarks>
/// <para>
/// <b>Drawn, and not asked for.</b> The two are different facts about one run, and neither stands in
/// for the other: a rule that would paint nothing is not emitted
/// (<see cref="DecorationGeometry.Append"/>), and the two halves of a run's request are dropped
/// independently — a face stating <c>OS/2.yStrikeoutSize</c> 0 draws the run's underline and no
/// strike, and an accounting kind over a <see cref="CellContentSpan.Unavailable"/> span draws the
/// run's strike and no underline. So the answer is one flag per kind, taken in the branch that
/// appended the rectangle: a count of the ops a run added cannot say <em>which</em> of the two
/// survived, and what the run asked for cannot say either. FS-09 §6's <c>rendered</c> is the claim
/// that a feature was drawn at a location, so either substitute makes that claim about a cell where
/// the feature drew nothing.
/// </para>
/// <para>
/// <see cref="Or"/> because the unit widens on the way to the report — rule, run, segment, cell —
/// while the claim does not: a cell is underlined if any run of any of its segments drew an
/// underline (<see cref="TextDecorator"/>).
/// </para>
/// </remarks>
/// <param name="Underline">Whether an underline rule was emitted.</param>
/// <param name="Strike">Whether a strikethrough rule was emitted.</param>
internal readonly record struct DrawnKinds(bool Underline, bool Strike)
{
    /// <summary>Nothing drawn — where an accumulation over runs or segments starts.</summary>
    internal static DrawnKinds None => default;

    /// <summary>The kinds either of two units drew.</summary>
    /// <param name="other">The other unit's kinds.</param>
    /// <returns>The union of the two.</returns>
    internal DrawnKinds Or(DrawnKinds other) =>
        new(Underline || other.Underline, Strike || other.Strike);
}

/// <summary>
/// FS-06 §8's geometry table: the rectangles one decorated run becomes, in the segment's own
/// coordinates and in the y-down convention FS-00 §6 fixes.
/// </summary>
/// <remarks>
/// <para>
/// <b>The table, restated once.</b> With <c>pos = |UnderlinePos| × sizePt</c>,
/// <c>t = max(UnderlineThickness × sizePt, 0.5pt)</c>, baseline <c>yB</c> and run advance width
/// <c>wRun</c>:
/// </para>
/// <list type="table">
/// <listheader><term>kind</term><description>rect(s), y-down, and span</description></listheader>
/// <item>
/// <term><c>single</c></term>
/// <description><c>y = yB + pos</c>, height <c>t</c>, span <c>wRun</c></description>
/// </item>
/// <item>
/// <term><c>double</c></term>
/// <description><c>y₁ = yB + pos</c>, <c>y₂ = y₁ + 2t</c>, each height <c>t</c>, span <c>wRun</c></description>
/// </item>
/// <item>
/// <term><c>singleAccounting</c></term>
/// <description><c>y = yB + pos + t</c> (provisional, OPEN-5), span the full cell content width</description>
/// </item>
/// <item>
/// <term><c>doubleAccounting</c></term>
/// <description>the accounting <c>y</c>, and a second line at <c>+2t</c>, same span</description>
/// </item>
/// <item>
/// <term>strikethrough</term>
/// <description>
/// <c>y = yB − StrikePos × sizePt</c>, height <c>StrikeThickness × sizePt</c>, span <c>wRun</c>
/// </description>
/// </item>
/// </list>
/// <para>
/// <b>Only the underline thickness has a floor.</b> §8 states the 0.5 pt minimum inside <c>t</c> and
/// states the strikethrough's height as <c>StrikeThickness × sizePt</c> with no minimum beside it, so
/// a small enough size gives a floored rule under a sub-half-point strike. That asymmetry is the
/// FS's; it is implemented as written and pinned by
/// <c>spec/fixtures/TXT/underline-variants</c>, because the tempting "fix" — one floor for both —
/// would be a rule about Excel's rendering that FS-06 does not state.
/// </para>
/// <para>
/// <b>Nothing here reads a font.</b> The metrics arrive as FS-06 §5's <see cref="FontMetrics"/>, so
/// this file is the table and only the table: it can be exercised against a hand-built
/// <see cref="FontMetrics"/> at any size, and the question of <em>which</em> face's metrics a run
/// takes is <see cref="TextDecorator"/>'s (FS-06 OPEN-15).
/// </para>
/// <para>
/// <b>Internal, and in one place only</b>, for the reason <c>VertAlignGeometry</c> is: two of the
/// numbers below are provisional under FS-06 OPEN-5, and a provisional constant with two spellings is
/// a constant the change that finally settles it moves in one of them.
/// </para>
/// </remarks>
internal static class DecorationGeometry
{
    /// <summary>
    /// FS-06 §8's floor on the underline thickness: <c>t = max(UnderlineThickness × sizePt, 0.5pt)</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Normative, not provisional.</b> §8 states it flat, with no OPEN row against it — unlike the
    /// two accounting constants below — so it is not a number to be tuned either. What it is for is
    /// visible on the bundled faces: Carlito states <c>post.underlineThickness</c> 194 over an em of
    /// 2048, so its underline is 0.0947 em and falls below half a point at any size under
    /// 5.28 pt, where a rule thinner than this would round to nothing at 96 dpi and the text would
    /// come out undecorated rather than faintly decorated.
    /// </para>
    /// <para>
    /// It applies to the underline alone. See the type's remarks for why the strikethrough has no
    /// floor.
    /// </para>
    /// </remarks>
    internal const double MinimumUnderlineThicknessPt = 0.5;

    /// <summary>
    /// FS-06 §8's offset of an accounting rule below the ordinary underline position, in multiples of
    /// the thickness <c>t</c>: the table's <c>y = yB + pos + t</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Provisional under FS-06 OPEN-5, and it may not be tuned.</b> OPEN-5's discovery task is a
    /// measurement — an Excel workbook carrying accounting underlines at several sizes and column
    /// widths, read at 400% zoom on the oracle rig — and no automated run can drive it. Until it has
    /// been taken, this number moved for any other reason is a guess about Excel's behaviour, which
    /// CONTRIBUTING.md's first hard rule forbids outright: moving it to make a rendered page look better
    /// would replace a documented provisional number with an undocumented invented one. When the rig
    /// has reported, it moves here, in one change, with FS-06 §8's prose and the fixture's golden
    /// beside it. What the rig has to measure, and the table its readings go in, is
    /// the unpublished oracle-probe record <c>FS-06-open-5-accounting-underline</c>.
    /// </para>
    /// <para>
    /// In multiples of <c>t</c> rather than in points because that is how §8's table writes it, and
    /// the two are not the same claim: a fixed point offset would not follow the font, and the
    /// measurement OPEN-5 asks for is at several sizes precisely so that which of the two it is can
    /// be seen.
    /// </para>
    /// </remarks>
    internal const double AccountingOffsetThicknesses = 1.0;

    /// <summary>
    /// FS-06 §8's gap between an accounting rule and the edges of the cell content box, in points:
    /// none, because the table says the span is the full content width.
    /// </summary>
    /// <remarks>
    /// <b>Provisional under FS-06 OPEN-5</b>, whose row names "exact vertical position and edge
    /// gaps" — so the zero is this front's reading of "full cell content width" and not a measured
    /// number. Named rather than left implicit for exactly that reason: a gap the FS does not
    /// mention is still a decision, and an unnamed zero is a decision nobody can find. Same
    /// no-tuning rule as <see cref="AccountingOffsetThicknesses"/>.
    /// </remarks>
    internal const double AccountingEdgeGapPt = 0.0;

    /// <summary>
    /// FS-06 §8's offset of a second rule below the first, in multiples of the thickness <c>t</c>:
    /// the table's <c>y₂ = y₁ + 2t</c>, which leaves a gap of exactly one <c>t</c> between them.
    /// </summary>
    /// <remarks>
    /// One constant for both double kinds, because §8 writes one number for both — <c>double</c>'s
    /// "<c>y₂ = y₁ + 2t</c>" and <c>doubleAccounting</c>'s "second line +2t". For <c>double</c> the FS
    /// states it flat; for <c>doubleAccounting</c> it is part of the vertical position FS-06 OPEN-5
    /// has yet to measure. So the two spellings part company if and when the rig says they do, and
    /// not before: inventing a second constant now would assert a difference nothing has observed.
    /// </remarks>
    internal const double SecondLineOffsetThicknesses = 2.0;

    /// <summary>
    /// FS-06 §8's <c>wRun</c> includes interior <b>and trailing</b> spaces, and whether Excel's
    /// underline does is FS-06 OPEN-6.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The one named place that decision lives.</b> The inclusion is not a branch in this file —
    /// <see cref="DecoratedRun.AdvancePt"/> arrives already summed over the run's glyphs, and a space
    /// is a glyph with an advance like any other, so nothing here has to add a trailing space and
    /// nothing here could drop one. That is precisely why the decision needs a name: it is made by
    /// not being made, and a reader looking for where FS-06 §8 chose to span the trailing space would
    /// otherwise find no line of code to look at. If OPEN-6's Excel fixture shows that Excel's rule
    /// stops at the last non-space glyph, this is the constant that flips and
    /// <see cref="TextDecorator"/> is where the trim would go — one place, named, referenced from
    /// the FS row.
    /// </para>
    /// <para>
    /// <see langword="true"/> is FS-06 §8's own reading ("including interior and trailing spaces"),
    /// so this is the FS implemented rather than a guess; OPEN-6 verifies it against Excel and is
    /// also what settles §6.1's tab replacement.
    /// </para>
    /// </remarks>
    internal const bool SpanIncludesTrailingSpace = true;

    /// <summary>
    /// FS-06 §8 for one decorated run: appends its rectangles, in paint order, to
    /// <paramref name="into"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Underline rules first, then the strikethrough.</b> §8 lists the four underline kinds in a
    /// table and states the strikethrough in the sentence after it, and that reading order is the one
    /// taken here — but nothing observable turns on it, which is worth saying because a golden pins
    /// the order and a reader could mistake the pin for a claim. Both rules carry
    /// <see cref="DecoratedRun.Rgba"/>, one colour per run by §8's own last sentence, and alpha
    /// compositing of one source colour over itself is commutative — so even the pathological face
    /// whose strike overlaps its own underline rasterises identically either way round. The order is
    /// fixed for determinism (FS-00 §3 R4), not for appearance.
    /// </para>
    /// <para>
    /// <b>A rectangle that would paint nothing is not emitted.</b> Zero width — an accounting kind
    /// over a <see cref="CellContentSpan.Unavailable"/> span, or a run whose glyphs all had zero
    /// advance — and zero height, which a face stating <c>yStrikeoutSize</c> 0 produces, are both
    /// reachable and both draw nothing at all. Emitting them would put a line in every golden that
    /// says only that something was not drawn, which is the stance <c>TextShaper.ShapeSegment</c>
    /// already takes for a shaped run that came back with no glyphs. Negative width or height cannot
    /// arise: <see cref="CellContentSpan"/> and the advance are non-negative at the boundary, and
    /// <c>t</c> has a positive floor.
    /// </para>
    /// <para>
    /// <b>Which of them survived is the return value</b>, and it is returned rather than inferred
    /// because this switch is the only place that knows: the caller's report is about what was drawn
    /// (<see cref="DrawnKinds"/>), and from outside, a run that asked for an underline and a strike
    /// and appended one rectangle is indistinguishable from one that appended the other.
    /// </para>
    /// </remarks>
    /// <param name="into">The op list to append to, already carrying the run's <c>text</c> ops.</param>
    /// <param name="decoration">What the run asks for.</param>
    /// <param name="metrics">FS-06 §5's metrics of the face the rules are measured from.</param>
    /// <param name="run">Where and at what size the run's glyphs were drawn.</param>
    /// <returns>Which kinds of rule were emitted — not which were asked for.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="decoration"/>'s <see cref="RunDecoration.Underline"/> is not one of the five
    /// <c>ST_UnderlineValues</c>.
    /// </exception>
    internal static DrawnKinds Append(
        List<IrOp> into,
        RunDecoration decoration,
        FontMetrics metrics,
        DecoratedRun run)
    {
        // pos and t, once — §8's two derived quantities, and the only place either is computed. The
        // magnitude is taken explicitly because FontMetrics.UnderlinePos is negative below the
        // baseline while the IR's y grows downwards, so the two signs would cancel the offset away.
        double pos = Math.Abs(metrics.UnderlinePos) * run.SizePt;
        double t = Math.Max(metrics.UnderlineThickness * run.SizePt, MinimumUnderlineThicknessPt);

        // Each branch answers for itself whether it drew: |= and not `underlined || Rule(…)`, which
        // would stop calling Rule — and so stop appending the second rule — the moment the first
        // one had drawn.
        bool underlined = false;
        switch (decoration.Underline)
        {
            case UnderlineKind.None:
                break;

            case UnderlineKind.Single:
                underlined = Rule(into, run, run.XPt, run.AdvancePt, run.YBaselinePt + pos, t);
                break;

            case UnderlineKind.Double:
                underlined = Rule(into, run, run.XPt, run.AdvancePt, run.YBaselinePt + pos, t);
                underlined |= Rule(
                    into,
                    run,
                    run.XPt,
                    run.AdvancePt,
                    run.YBaselinePt + pos + (SecondLineOffsetThicknesses * t),
                    t);
                break;

            case UnderlineKind.SingleAccounting:
                underlined = Rule(
                    into,
                    run,
                    AccountingXPt(run),
                    AccountingWidthPt(run),
                    AccountingYPt(run, pos, t),
                    t);
                break;

            case UnderlineKind.DoubleAccounting:
                underlined = Rule(
                    into,
                    run,
                    AccountingXPt(run),
                    AccountingWidthPt(run),
                    AccountingYPt(run, pos, t),
                    t);
                underlined |= Rule(
                    into,
                    run,
                    AccountingXPt(run),
                    AccountingWidthPt(run),
                    AccountingYPt(run, pos, t) + (SecondLineOffsetThicknesses * t),
                    t);
                break;

            default:
                throw new ArgumentOutOfRangeException(
                    nameof(decoration),
                    decoration.Underline,
                    "A run's underline must be one of the five ST_UnderlineValues (FS-01 §5).");
        }

        bool struck = false;
        if (decoration.Strike)
        {
            // §8's strikethrough: above the baseline, which in a y-down system is a subtraction, and
            // with no floor on the height — see the type's remarks. So this is the one rule that a
            // face can drop on its own, at any size, by stating a zero strikeout.
            struck = Rule(
                into,
                run,
                run.XPt,
                run.AdvancePt,
                run.YBaselinePt - (metrics.StrikePos * run.SizePt),
                metrics.StrikeThickness * run.SizePt);
        }

        return new DrawnKinds(underlined, struck);
    }

    /// <summary>
    /// FS-06 §8's accounting <c>y</c>: <c>yB + pos + t</c>, with the <c>t</c> multiple named because
    /// OPEN-5 has yet to measure it.
    /// </summary>
    /// <param name="run">The run.</param>
    /// <param name="pos">§8's <c>pos</c>.</param>
    /// <param name="t">§8's <c>t</c>.</param>
    /// <returns>The top of the first accounting rule, in the segment's own coordinates.</returns>
    private static double AccountingYPt(DecoratedRun run, double pos, double t) =>
        run.YBaselinePt + pos + (AccountingOffsetThicknesses * t);

    /// <summary>The left edge of an accounting rule: the content box's, plus OPEN-5's edge gap.</summary>
    /// <param name="run">The run.</param>
    /// <returns>The left edge, in the segment's own coordinates.</returns>
    private static double AccountingXPt(DecoratedRun run) => run.ContentSpan.XPt + AccountingEdgeGapPt;

    /// <summary>
    /// The width of an accounting rule: the content box's, less OPEN-5's edge gap at each end, and
    /// never negative.
    /// </summary>
    /// <remarks>
    /// The clamp is not a rule about Excel: it is what keeps a rect a rect if OPEN-5's measurement
    /// ever puts a gap wider than half a very narrow cell's content box. With the gap at zero it can
    /// never fire, which is why it is a <c>Max</c> here rather than a refusal at the boundary — a
    /// caller has done nothing wrong.
    /// </remarks>
    /// <param name="run">The run.</param>
    /// <returns>The width in points.</returns>
    private static double AccountingWidthPt(DecoratedRun run) =>
        Math.Max(run.ContentSpan.WidthPt - (2.0 * AccountingEdgeGapPt), 0.0);

    /// <summary>One decoration rule, appended unless it would paint nothing.</summary>
    /// <param name="into">The op list.</param>
    /// <param name="run">The run whose colour the rule carries.</param>
    /// <param name="xPt">Left edge.</param>
    /// <param name="widthPt">Width.</param>
    /// <param name="yPt">Top edge, y-down.</param>
    /// <param name="heightPt">Height.</param>
    /// <returns><see langword="true"/> if a rect was appended — the one fact the report needs.</returns>
    private static bool Rule(
        List<IrOp> into,
        DecoratedRun run,
        double xPt,
        double widthPt,
        double yPt,
        double heightPt)
    {
        if (widthPt <= 0.0 || heightPt <= 0.0)
        {
            return false;
        }

        into.Add(new IrFillRectOp(new IrRect(xPt, yPt, widthPt, heightPt), run.Rgba));
        return true;
    }
}
