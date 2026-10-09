namespace Rendlio.Model;

/// <summary>
/// The <b>set</b> of built-in <c>numFmtId</c> values — and nothing else about them (FS-01 §6.3).
/// </summary>
/// <remarks>
/// <para>FS-01 does "id plumbing only; the normative id → format-code mapping is FS-02 §16". This
/// type is that split made structural: it answers "does this id name a built-in format at all",
/// which is what decides <b>W2001</b>, and it carries no format codes, because a second copy of
/// FS-02's table living in the model would be a copy that can drift from the one that renders.
/// The codes themselves live in <c>Rendlio.NumberFormats.BuiltInFormatCodes</c>, beside FS-02's own
/// warning table and inside the module that owns §16; §6.3's full ladder — custom table, then those
/// codes, else W2001 — is <c>BuiltInFormatCodes.Resolve</c>, which this project cannot call because
/// that library is a reference-free leaf (FS-00 §4). The two agreeing about the id *range* is
/// therefore a test's job, not the compiler's:
/// <c>BuiltInFormatCodesTests.The_models_id_set_and_this_table_answer_the_same_range</c>.</para>
/// <para><b>Where the range comes from.</b> FS-02 §16 opens "Ids 0–49 are implicit (no
/// <c>numFmt</c> element)", declares itself "the complete index for the id space 0–58", and closes
/// "Ids 23–36 and 50–58 are reserved/locale-specific"; its feature row is titled "Built-in
/// numFmtId <b>0–58</b> table incl. reserved fallback". The set is therefore 0–58 with no holes —
/// the reserved ids are built-ins that render through a documented fallback (FS-02 W2103), not ids
/// that name nothing.</para>
/// <para><b>Ids 41–44 print no code, and that is decided rather than missing.</b> §16 gives them
/// the reserved block's fallback — <c>General</c> + W2103 + <c>approximated</c> — and tracks the
/// ECMA-376 §18.8.30 transcription as <b>FS-02 OPEN-12</b>. They are inside the set on §16's own
/// authority as the complete 0–58 index, so no inference from FS-01 §6.3's "37–44" is needed to
/// place them. Do not fill the four codes in from memory: that is the error OPEN-12 and the
/// clean-room rule exist to prevent. Nothing here depends on their codes.</para>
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
