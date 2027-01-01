using Rendlio.Model;

namespace Rendlio.Ooxml;

/// <summary>
/// The part content types that tell one <see cref="SheetKind"/> from another.
/// </summary>
/// <remarks>
/// The rule is the target part's declared content type (FS-01 §4.1). The four were read off workbooks that Excel
/// 16.0.20625 saved on 1 January 2027 with a dialog sheet and an Excel 4.0 macro sheet, and off public ones with a
/// chart sheet.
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
    /// An unrecognised or absent content type reads as <see cref="SheetKind.Worksheet"/>, which
    /// is the safe direction: a package whose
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
