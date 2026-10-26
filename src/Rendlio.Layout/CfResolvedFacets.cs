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
/// <remarks>
/// <para><b>What to paint, not where.</b> FS-03 owns cell geometry (FS-00 §6, FS-03 §9), so
/// <c>usable</c>, the 0.75 pt band inset, the axis x and the sixteen gradient strips are computed
/// at paint time from this plus the cell rectangle. Putting a point value here would fix a
/// geometry against a cell size this module does not know.</para>
/// <para>§5.9's own arithmetic — <c>barMin</c>/<c>barMax</c> resolution through §4, the
/// <c>barMax ≤ barMin</c> guard, the negative-fill ladder and W2506 — belongs to the §5.9 child
/// and lands as further members here. This front produces the slot and the two facts §3 step 5
/// decides: which rule won, and the value it won for.</para>
/// </remarks>
public sealed record CfDataBarPlan(CfRule Rule, DataBarSpec Bar, double Value);

/// <summary>
/// The icon one cell renders, with no geometry in it (FS-04 §5.10, FS-03 §12 layer 6).
/// </summary>
/// <param name="Rule">The <c>iconSet</c> rule that won the cell (§3 step 5).</param>
/// <param name="Icons">The set as the file states it — <c>@iconSet</c>, its cfvos, and the flags.</param>
/// <param name="Value">The cell's cached numeric value — §5.10's <c>v</c>.</param>
/// <remarks>
/// §5.10's threshold walk, <c>@reverse</c>, the glyph id it selects out of
/// <c>spec/icons/cf-icons.json</c> and W2508/W2507 belong to the §5.10 child and land as further
/// members here; the icon square's side and inset are FS-03 geometry. This front produces the slot
/// and §3 step 5's two facts.
/// </remarks>
public sealed record CfIconPlan(CfRule Rule, IconSetSpec Icons, double Value);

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
