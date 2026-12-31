using Rendlio.Model;

namespace Rendlio.Ooxml;

/// <summary>
/// The part content types that tell one <see cref="SheetKind"/> from another.
/// </summary>
/// <remarks>
/// <para><b>FS-01 states no rule for this.</b> §4.1 declares all four kinds and §4.9 gives each
/// its rendering rule, but §2.1's part table listed only the <c>worksheet</c> relationship type —
/// so how a <c>sheet</c> entry becomes a chartsheet, a dialog sheet or a macro sheet was a gap, and
/// for a dialog or macro sheet still is.
/// The rule implemented here is the target part's declared content type, the only
/// mechanism that distinguishes all four. FS-01 <b>OPEN-17</b> records
/// the gap, the fallback below, and the discovery task.</para>
/// <para>Consequence worth stating plainly: because §2.1/§2.2 list no row for the
/// <c>dialogsheet</c> or <c>xlMacrosheet</c> relationship types, a package containing one also
/// takes W1009 for it from the part graph — the same shape as FS-01 OPEN-14's housekeeping parts,
/// and left as the FS literally reads. The <c>chartsheet</c> type has had a row since RE-1941.</para>
/// </remarks>
public static class SheetPartContentTypes
{
    /// <summary>An ordinary worksheet part.</summary>
    public const string Worksheet =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml";

    /// <summary>A chartsheet part — one page carrying its chart (FS-03 §4.3).</summary>
    public const string Chartsheet =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.chartsheet+xml";

    /// <summary>A dialog-sheet part. Never rendered (§4.9).</summary>
    public const string DialogSheet =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.dialogsheet+xml";

    /// <summary>An Excel 4.0 macro-sheet part. Never rendered (§4.9).</summary>
    public const string MacroSheet = "application/vnd.ms-excel.macrosheet+xml";

    /// <summary>Which kind of sheet a part's declared content type makes it.</summary>
    /// <param name="contentType">
    /// The content type from <c>[Content_Types].xml</c>, or <see langword="null"/> when the
    /// package declares none for the part.
    /// </param>
    /// <returns>The kind.</returns>
    /// <remarks>
    /// An unrecognised or absent content type reads as <see cref="SheetKind.Worksheet"/>. That is
    /// the documented fallback of OPEN-17, and it is the safe direction: a package whose
    /// <c>[Content_Types].xml</c> declares only its extension defaults still converts, whereas
    /// refusing the sheet would turn an incomplete content-types stream into a failed conversion.
    /// Media types fold case-insensitively (RFC 2045 §5.1) and these are pure ASCII, the same
    /// comparison <see cref="MainPartContentTypes"/> makes.
    /// </remarks>
    public static SheetKind KindOf(string? contentType)
    {
        if (contentType is null)
        {
            return SheetKind.Worksheet;
        }

        if (Is(contentType, Chartsheet))
        {
            return SheetKind.Chartsheet;
        }

        if (Is(contentType, DialogSheet))
        {
            return SheetKind.DialogSheet;
        }

        return Is(contentType, MacroSheet) ? SheetKind.MacroSheet : SheetKind.Worksheet;
    }

    private static bool Is(string contentType, string expected) =>
        string.Equals(contentType, expected, StringComparison.OrdinalIgnoreCase);
}
