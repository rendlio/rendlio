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
/// the bar's room, the axis x and the gradient strips are computed at paint time from this plus the
/// cell rectangle (<see cref="CfDataBar.Build"/>). Putting a point
/// value here would fix a geometry against a cell size this module does not know.</para>
/// <para><b>Why the bounds are members and the rest is not.</b> §4 resolves them against the rule's
/// range statistics, which the paint site does not hold and could not obtain without a walk of the
/// sheet behind a geometry call — so they are resolved once, here, where §7's lazy slot already is.
/// Everything else §5.9 decides is a pure function of this record and the cell's size: the
/// fraction, the length, the negative-fill ladder and the band colours all live on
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
/// The icon one cell renders (FS-04 §5.10, FS-03 §12 layer 6): which glyph.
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
/// <para><b>What to paint, not where or how big.</b> The size follows the cell's font and the place its
/// rectangle and its alignment, none of which a rule knows (<see cref="CfIconBox"/>).</para>
/// <para><b>W2507 leaves no mark here.</b> FS-04 §1's twin merge reports the <c>x14:cfIcon</c> list and
/// the rule renders from its built-in <c>@iconSet</c> unchanged.</para>
/// </remarks>
public sealed record CfIconPlan(
    CfRule Rule,
    IconSetSpec Icons,
    double Value,
    int Index,
    string IconId);

/// <summary>
/// Everything conditional formatting decides about one cell (FS-04 §7's <c>EmitResolved</c>) —
/// the record FS-03 consumes at §7, §9.1 and §12 layers 3, 4 and 6.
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

    /// <summary>The claim on one facet, or <see langword="null"/> when no rule claimed it.</summary>
    /// <param name="facet">The facet to look up.</param>
    /// <returns>The claim, or <see langword="null"/>.</returns>
    public CfFacetClaim? Claim(CfFacet facet) =>
        Claims.FirstOrDefault(claim => claim.Facet == facet);
}
