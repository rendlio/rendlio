namespace Rendlio.Model;

/// <summary>
/// The <b>set</b> of built-in <c>numFmtId</c> values — and nothing else about them (FS-01 §6.3).
/// </summary>
/// <remarks>
/// <para>FS-01 does "id plumbing only; the normative id → format-code mapping is FS-02 §16". This
/// type is that split made structural: it answers "does this id name a built-in format at all",
/// which is what decides <b>W2001</b>, and it carries no format codes, because a second copy of
/// FS-02's table living in the model would be a copy that can drift from the one that renders.</para>
/// <para><b>Where the range comes from.</b> FS-02 §16 opens "Ids 0–49 are implicit (no
/// <c>numFmt</c> element)" and closes "Ids 23–36 and 50–58 are reserved/locale-specific", and its
/// feature row is titled "Built-in numFmtId <b>0–58</b> table incl. reserved fallback". The set is
/// therefore 0–58 with no holes — the reserved ids are built-ins that render through a documented
/// fallback (FS-02 W2103), not ids that name nothing. §16's printed table has no rows for 41–44,
/// but its own prose puts them inside 0–49 and FS-01 §6.3 lists "37–44" among the locale-affected
/// built-ins, so the missing rows are a gap in FS-02's table rather than a gap in the set. Nothing
/// here depends on their codes.</para>
/// </remarks>
public static class BuiltInNumberFormats
{
    /// <summary>Id 0 — <c>General</c>, the format FS-01 §6.3 falls back to.</summary>
    public const int General = 0;

    /// <summary>The lowest built-in id.</summary>
    public const int MinId = General;

    /// <summary>The highest built-in id (FS-02 §16).</summary>
    public const int MaxId = 58;

    /// <summary>Whether an id names a built-in number format (FS-02 §16).</summary>
    /// <param name="id">The <c>numFmtId</c>.</param>
    /// <returns>
    /// <see langword="true"/> when the id is one of the built-ins. <see langword="false"/> is the
    /// <b>W2001</b> path once the workbook's own <c>numFmts</c> have been consulted first (§6.3).
    /// </returns>
    public static bool Contains(int id) => id is >= MinId and <= MaxId;
}
