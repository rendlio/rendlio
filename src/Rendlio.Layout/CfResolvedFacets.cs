using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// The data bar one cell renders, with no geometry in it (FS-04 §5.9, FS-03 §12 layer 4).
/// </summary>
/// <param name="Rule">
/// The <c>dataBar</c> rule that won the cell — §3 step 5's "the first matching rule of each kind
/// in priority order wins".
/// </param>
/// <param name="Bar">
/// The bar's spec as FS-04 §1's twin merge left it, so §5.9 reads every attribute off one record
/// and never branches on whether an x14 twin existed.
/// </param>
/// <param name="Value">The cell's cached numeric value — §5.9's <c>v</c>.</param>
/// <param name="BarMin">
/// §5.9's <c>barMin</c>: the spec's lower <c>cfvo</c> resolved through §4 against the rule's own
/// statistics.
/// </param>
/// <param name="BarMax">
/// §5.9's <c>barMax</c>, resolved the same way and then guarded — "if <c>barMax ≤ barMin</c> →
/// <c>barMax = barMin + 1</c>" — so it is always strictly above <see cref="BarMin"/> and
/// <c>u(v)</c>'s divisor is never zero.
/// </param>
/// <remarks>
/// <para><b>What to paint, not where.</b> FS-03 owns cell geometry (FS-00 §6, FS-03 §9), so
/// <c>usable</c>, the 0.75 pt band inset, the axis x and the sixteen gradient strips are computed
/// at paint time from this plus the cell rectangle (<see cref="CfDataBar.Build"/>). Putting a point
/// value here would fix a geometry against a cell size this module does not know.</para>
/// <para><b>Why the bounds are members and the rest is not.</b> §4 resolves them against the rule's
/// range statistics, which the paint site does not hold and could not obtain without a walk of the
/// sheet behind a geometry call — so they are resolved once, here, where §7's lazy slot already is.
/// Everything else §5.9 decides is a pure function of this record and the interior's size: the
/// fraction, the length, the negative-fill ladder and the sixteen band colours all live on
/// <see cref="CfDataBar"/> and are recomputable, so storing any of them would be a second copy that
/// a later edit could move on its own.</para>
/// <para>W2506 is neither: whether a bar is banded follows from <c>Gradient</c> alone, which makes
/// it a fact about the <em>rule</em>, and FS-04 §3's collection pass reports it there once — the
/// cadence W2503 and W2504 already use, and the reason a rule covering ten thousand cells does not
/// owe the report ten thousand entries.</para>
/// </remarks>
public sealed record CfDataBarPlan(
    CfRule Rule,
    DataBarSpec Bar,
    double Value,
    double BarMin,
    double BarMax);

/// <summary>
/// The icon one cell renders (FS-04 §5.10, FS-03 §12 layer 6): which glyph, and the constants
/// §5.10 places it by.
/// </summary>
/// <param name="Rule">The <c>iconSet</c> rule that won the cell (§3 step 5).</param>
/// <param name="Icons">The set as the file states it — <c>@iconSet</c>, its cfvos, and the flags.</param>
/// <param name="Value">The cell's cached numeric value — §5.10's <c>v</c>.</param>
/// <param name="Index">
/// §5.10's <c>idx</c>: the position the threshold walk selected, in <c>[0, n−1]</c> and counted
/// lowest → highest. <b>Before <c>@reverse</c></b>, which §5.10 applies to the glyph lookup and
/// not to the thresholds — so this is the cell's standing among the rule's bands whichever way the
/// icons were ordered, and <see cref="IconId"/> is what gets drawn.
/// </param>
/// <param name="IconId">
/// The glyph, as an id of FS-04 §5.10's table and of <c>spec/icons/cf-icons.json</c> — the set's
/// <see cref="Index"/>th icon, or its <c>n−1−idx</c>th when the rule states <c>@reverse</c>.
/// </param>
/// <remarks>
/// <para><b>What to paint, and how big — but not where.</b> FS-03 owns the cell rectangle (FS-00
/// §6, FS-03 §9), so the box is a function of it rather than a value here: call
/// <see cref="BoxIn"/> with the cell's rect and its resolved <c>@vertical</c>. The three constants
/// below are on the plan because §5.10 states them for the glyph, and the paint site holds the
/// plan — reading them off a second table is how one of them comes to move in only one place.</para>
/// <para><b>W2508 and Open 30's count mismatch never reach here.</b> Both are facts about the rule,
/// settled when the sheet's rules are collected, and both leave it not applied — so a plan exists
/// only for a rule §5.10 does apply. W2507's <c>x14:cfIcon</c> is the opposite case and does reach
/// here: FS-04 §1's twin merge reports it and the rule renders from its built-in <c>@iconSet</c>
/// unchanged, which is why nothing on this record marks it.</para>
/// </remarks>
public sealed record CfIconPlan(
    CfRule Rule,
    IconSetSpec Icons,
    double Value,
    int Index,
    string IconId)
{
    /// <summary>
    /// FS-04 §5.10's icon box width in points, <b>12 pt</b> — it does not clamp, so a row too short
    /// for the glyph compresses it vertically rather than narrowing it.
    /// </summary>
    internal static double BoxWidthPt => CfIconBox.SidePt;

    /// <summary>FS-04 §5.10's leading inset in points, <b>0.9 pt</b> from the cell's leading edge.</summary>
    internal static double LeadingInsetPt => CfIconBox.LeadingInsetPt;

    /// <summary>
    /// How far FS-04 §5.10 shifts <b>left-aligned</b> cell text right in points when an icon shares
    /// the cell — the box width plus 1.5 pt. Centre and right alignment are unchanged, and a cell
    /// whose rule clears <c>@showValue</c> has no text to shift
    /// (<see cref="CfResolvedFacets.SuppressTextOps"/>).
    /// </summary>
    /// <remarks>
    /// That 1.5 pt gap is the one constant of §5.10's rendering paragraph the Open 7 probe did not
    /// measure — it suppressed the value in every cell — so it is the section's documented fallback
    /// under <b>Open 18</b> rather than a reading.
    /// </remarks>
    internal static double TextShiftPt => CfIconBox.TextShiftPt;

    /// <summary>Where this glyph is drawn in a cell of a given rectangle and vertical alignment.</summary>
    /// <param name="cell">The cell's rectangle in points, top-left origin.</param>
    /// <param name="vertical">The cell's resolved <c>alignment/@vertical</c>.</param>
    /// <returns>The box, which §5.10 draws unclipped and which may overhang a short cell.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="cell"/> has a non-finite corner or a negative or non-finite side, or
    /// <paramref name="vertical"/> is not one of FS-01 §6.8's five values.
    /// </exception>
    internal static IrRect BoxIn(IrRect cell, VerticalAlignment vertical) => CfIconBox.Of(cell, vertical);

    /// <summary>The fill ops that draw this plan's glyph in a cell, in paint order.</summary>
    /// <param name="cell">The cell's rectangle in points, top-left origin.</param>
    /// <param name="vertical">The cell's resolved <c>alignment/@vertical</c>.</param>
    /// <returns>One <see cref="IrFillPathOp"/> per layer of the glyph.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="cell"/> has a non-finite corner or a negative or non-finite side, or
    /// <paramref name="vertical"/> is not one of FS-01 §6.8's five values.
    /// </exception>
    /// <remarks>
    /// The one call FS-03 §12's layer 6 needs: <see cref="BoxIn"/> composed with the asset's own
    /// placement of the glyph in it. Both halves stay reachable on their own because the box is
    /// also what FS-03's text placement measures its shift against, and a paint site that wanted
    /// the ops would otherwise have to spell the composition itself.
    /// </remarks>
    internal IReadOnlyList<IrFillPathOp> FillOps(IrRect cell, VerticalAlignment vertical) =>
        CfIconSelection.Glyph(IconId).ToFillPathOps(BoxIn(cell, vertical));
}

/// <summary>
/// Everything conditional formatting decides about one cell (FS-04 §7's <c>EmitResolved</c>) —
/// the record FS-03 consumes at §4.2(d), §9.1 and §12 layers 4 and 6.
/// </summary>
/// <param name="Matched">
/// §6 step 1's <c>matched</c>: the rules that matched the cell, in priority order, truncated after
/// the first match carrying <c>stopIfTrue</c> (§3 step 4). A rule that matched but claimed nothing
/// — an unresolvable <c>@dxfId</c> (§3 step 6), or the second <c>dataBar</c> of a cell (§3 step 5)
/// — is still here, because it matched.
/// </param>
/// <param name="Claims">
/// §6 step 2's <c>claimed</c> set, in the order the facets were claimed, which is priority order.
/// At most one claim per <see cref="CfFacet"/>.
/// </param>
/// <param name="DataBar">The data bar to paint, or <see langword="null"/> when none matched.</param>
/// <param name="Icon">The icon to paint, or <see langword="null"/> when none matched.</param>
/// <param name="SuppressTextOps">
/// Whether the cell's <c>TextRun</c> ops are suppressed — §5.9's and §5.10's <c>showValue=0</c>,
/// read off whichever bar and icon actually won the cell. A later rule's <c>@showValue</c> never
/// reaches this flag, because a later rule of that kind is ignored for the cell entirely.
/// </param>
public sealed record CfResolvedFacets(
    IReadOnlyList<CfRule> Matched,
    IReadOnlyList<CfFacetClaim> Claims,
    CfDataBarPlan? DataBar,
    CfIconPlan? Icon,
    bool SuppressTextOps)
{
    /// <summary>
    /// The answer for a cell no rule's range covers, and for one every candidate declined.
    /// </summary>
    public static CfResolvedFacets None { get; } = new(
        Matched: [],
        Claims: [],
        DataBar: null,
        Icon: null,
        SuppressTextOps: false);

    /// <summary>Whether any rule matched the cell at all.</summary>
    public bool IsEmpty => Matched.Count == 0;

    /// <summary>
    /// FS-03 §4.2(d)'s question: does an evaluated CF rule "currently apply a fill, border, icon,
    /// or data bar" to this cell, making it significant for used-range trimming?
    /// </summary>
    /// <remarks>
    /// Exactly §4.2(d)'s four, and deliberately not the other seven facets: a cell whose only CF
    /// claim is <c>font.bold</c> or <c>numFmt</c> has nothing to show while it is empty, and §4.2's
    /// own (b) makes the same distinction for a cell's base style ("font-only or
    /// number-format-only styling does <b>not</b> count").
    /// </remarks>
    public bool AppliesVisibleFormatting =>
        DataBar is not null
        || Icon is not null
        || Claims.Any(static claim => claim.Facet
            is CfFacet.Fill
            or CfFacet.BorderLeft
            or CfFacet.BorderRight
            or CfFacet.BorderTop
            or CfFacet.BorderBottom);

    /// <summary>The claim on one facet, or <see langword="null"/> when no rule claimed it.</summary>
    /// <param name="facet">The facet to look up.</param>
    /// <returns>The claim, or <see langword="null"/>.</returns>
    public CfFacetClaim? Claim(CfFacet facet) =>
        Claims.FirstOrDefault(claim => claim.Facet == facet);
}
