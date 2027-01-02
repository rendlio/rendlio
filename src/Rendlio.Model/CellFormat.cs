namespace Rendlio.Model;

/// <summary>
/// One <c>xf</c> record — an entry of <c>cellXfs</c> or of <c>cellStyleXfs</c> (FS-01 §6.1), and
/// at the same time the <b>effective format</b> §6.2 resolves a style index to.
/// </summary>
/// <remarks>
/// <para>One type rather than two, because since FS-01 <b>OPEN-1</b> was resolved there is nothing
/// between the record and the resolved format. §6.2: "Effective format = <c>cellXfs[s]</c> alone.
/// There is no merge over <c>cellStyleXfs[cellXfs[s].@xfId]</c>, and the six <c>apply*</c> flags do
/// not take part in resolution." Each group is therefore the attribute the <c>xf</c> carries or the
/// schema default, both of which are decided while the element is read — so a second "resolved"
/// type would hold the same six values under different names.</para>
/// <para><b>The six <c>apply*</c> flags are deliberately not members.</b> §6.2 measured them
/// against Excel 16.0.20228.20190 over a 36-cell matrix and none of them changed any outcome, and
/// the section explicitly warns against modelling a distinction the format cannot express. Six
/// booleans nothing reads would be exactly that. They are parsed over and dropped; the fixture
/// <c>spec/fixtures/STY/xf-apply-flags</c> is what holds the reading in place.</para>
/// <para><see cref="StyleXfId"/> is the one member that is <em>not</em> part of the effective
/// format: §6.2 makes <c>@xfId</c> a style-membership back-pointer that "Rendlio parses, keeps on
/// the xf record for reporting, and never resolves through".</para>
/// </remarks>
/// <param name="NumberFormatId">
/// <c>@numFmtId</c>. An id, not a code: FS-01 does id plumbing only and the code strings are
/// FS-02 §16's (§6.3). Resolve it through <see cref="StyleTable.TryGetNumberFormatCode"/> and
/// <see cref="StyleTable.IsKnownNumberFormatId"/>.
/// </param>
/// <param name="FontId">
/// <c>@fontId</c>, an index into the <c>fonts</c> table (<see cref="StyleTable.FontCount"/>).
/// </param>
/// <param name="FillId">
/// <c>@fillId</c>, an index into the <c>fills</c> table (<see cref="StyleTable.Fills"/>).
/// </param>
/// <param name="BorderId">
/// <c>@borderId</c>, an index into the <c>borders</c> table (<see cref="StyleTable.BorderCount"/>).
/// </param>
/// <param name="Alignment">The <c>alignment</c> child, or <see cref="CellAlignment.Default"/> (§6.2).</param>
/// <param name="Protection">The <c>protection</c> child, or <see cref="CellProtection.Default"/> (§6.2).</param>
/// <param name="StyleXfId">
/// <c>@xfId</c>: which <c>cellStyles</c> entry the cell format is based on, or
/// <see langword="null"/> when the element states none. Reporting only — it never changes the
/// resolved format, and an out-of-range value is <b>W2007</b> with no rendering effect (§6.2); but
/// in a workbook that names no cell style it tells a format from the first one, which prints plain.
/// </param>
public sealed record CellFormat(
    int NumberFormatId,
    int FontId,
    int FillId,
    int BorderId,
    CellAlignment Alignment,
    CellProtection Protection,
    int? StyleXfId)
{
    /// <summary>
    /// The format every group's schema default composes to: <c>numFmtId</c> 0 (<c>General</c>),
    /// <c>fontId</c> 0, <c>fillId</c> 0, <c>borderId</c> 0, default alignment and default
    /// protection (FS-01 §6.2).
    /// </summary>
    /// <remarks>
    /// This is also what §6.1's synthetic <c>xf</c> 0 is for a workbook with no <c>styles.xml</c>,
    /// and what <see cref="StyleTable.Resolve(int)"/> returns for a style index that addresses no
    /// <c>cellXfs</c> entry (FS-01 OPEN-28).
    /// </remarks>
    public static CellFormat Default { get; } = new(
        NumberFormatId: 0,
        FontId: 0,
        FillId: 0,
        BorderId: 0,
        CellAlignment.Default,
        CellProtection.Default,
        StyleXfId: null);

    /// <summary>Whether a cell of this format shows TRUE and FALSE as a check box (FS-01 §6.11).</summary>
    public bool CheckBox { get; init; }

    /// <inheritdoc/>
    public override int GetHashCode() => KeyHash.Of(
        NumberFormatId,
        FontId,
        FillId,
        BorderId,
        Alignment.GetHashCode(),
        Protection.GetHashCode(),
        StyleXfId ?? -1,
        CheckBox ? 1 : 0);
}

/// <summary>
/// One <c>cellStyles/cellStyle</c> entry: a named style and the <c>cellStyleXfs</c> record it is
/// (FS-01 §6.1).
/// </summary>
/// <remarks>
/// Named styles have no effect on how a cell renders — §6.2 makes <c>cellStyleXfs</c> unreachable
/// from cell formatting entirely. Two things still need them: §6.1's workbook-default-font rule,
/// which is keyed on <c>@builtinId="0"</c>, and reporting which named styles a workbook uses.
/// </remarks>
/// <param name="Name">
/// <c>@name</c>, as written, or <see langword="null"/> when the element states none.
/// </param>
/// <param name="StyleXfId">
/// <c>@xfId</c>: the <c>cellStyleXfs</c> entry this style is, or <see langword="null"/> when the
/// element states none readable.
/// </param>
/// <param name="BuiltInId">
/// <c>@builtinId</c>, or <see langword="null"/> for a user-defined style.
/// <see cref="StyleTable.NormalBuiltInId"/> is <em>Normal</em>.
/// </param>
/// <remarks>
/// <para>Both <see cref="Name"/> and <see cref="StyleXfId"/> are nullable because §6.1's rule keys
/// on <b>neither</b>: it looks for <c>@builtinId="0"</c>. An entry with no <c>@name</c> is still the
/// <em>Normal</em> style if it says so, and dropping it for want of a name would send the
/// default-font rule down its absent branch and silently change the MDW column metrics FS-03 §2
/// measures (FS-01 OPEN-28). A <c>@xfId</c> that is absent or outside its lexical space likewise
/// states no membership, which is the same reading <see cref="CellFormat.StyleXfId"/> takes for the
/// same attribute name on an <c>xf</c>.</para>
/// </remarks>
public sealed record NamedCellStyle(string? Name, int? StyleXfId, int? BuiltInId);
