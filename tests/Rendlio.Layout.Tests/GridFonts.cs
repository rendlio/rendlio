using Rendlio.Ir;
using Rendlio.Text;

namespace Rendlio.Layout.Tests;

/// <summary>Resolved fonts for tests that build a grid, as FS-06 §1 would have produced them.</summary>
internal static class GridFonts
{
    /// <summary>
    /// The bundled Carlito Regular, read once: the face FS-06 §3 substitutes for Calibri.
    /// </summary>
    private static readonly Lazy<byte[]> CarlitoRegular = new(static () =>
        BundledFonts.Faces
            .Single(static face => face.Family == "Carlito" && !face.Bold && !face.Italic)
            .ReadBytes());

    /// <summary>
    /// A font with the family the workbook asked for, the family that was found, and the bytes of the face
    /// that will be drawn.
    /// </summary>
    /// <param name="requested">The family the workbook's grid font names.</param>
    /// <param name="used">The family FS-06 §1 resolved to.</param>
    /// <param name="bold">Whether both are bold.</param>
    /// <param name="italic">Whether both are italic.</param>
    /// <param name="bytes">The face's bytes, or null for the Carlito face a Calibri workbook resolves to.</param>
    /// <returns>The resolved font.</returns>
    internal static ResolvedFont Font(
        string requested,
        string used,
        bool bold = false,
        bool italic = false,
        byte[]? bytes = null) => new(
        IrFontId: 0,
        Requested: new FontKey(requested, bold, italic),
        UsedFamily: used,
        UsedBold: bold,
        UsedItalic: italic,
        Source: FontSource.Bundled,
        SubstitutionReason: null,
        FontBytes: bytes ?? CarlitoRegular.Value,
        SourceSha256: string.Empty,
        Synthetic: SyntheticStyle.None);
}

/// <summary>
/// What the lengths the LAY fixtures state are on paper, in points: every one of these workbooks has the grid
/// font Calibri 11 (FS-03 §2.2 and §3.1).
/// </summary>
internal static class OnPaper
{
    /// <summary>A column of the default width.</summary>
    internal const double DefaultColumnPt = 52.08;

    /// <summary>A column of <c>width="10.7109375"</c>.</summary>
    internal const double TenCharsPt = 60.36;

    /// <summary>A column of <c>width="20.7109375"</c>.</summary>
    internal const double TwentyCharsPt = 116.76;

    /// <summary>A row Excel fits to one line, whatever default height the sheet states.</summary>
    internal const double LinePt = 14.52;

    /// <summary>What a page keeps free of its printable width and height (FS-03 §6.3).</summary>
    internal const double ReservePt = LayoutConstants.PageReservePt;

    /// <summary>How far from the middle of the page a centred block stands, inset included (FS-03 §6.5): 0.42 pt before it.</summary>
    internal const double CentredShiftPt = InsetPt - (LayoutConstants.CentredBlockExtraPt / 2.0);

    /// <summary>The first column's left edge from the left margin, and the first row's top edge from the top one.</summary>
    internal const double InsetPt = LayoutConstants.BlockInsetPt;

    /// <summary>What a text in Calibri 11 keeps free on the left and on the right of its cell (FS-03 §8.1).</summary>
    internal const double TextInsetPt = 1.92;

    /// <summary>What it keeps free on the right of a cell that wraps.</summary>
    internal const double WrappedRightPt = 1.44;

    /// <summary>How far right of the middle of its cell a centred text stands that does not wrap.</summary>
    internal const double CentredTextShiftPt = 0.48;

    /// <summary>A length on a page printed at a scale: a whole number of printer pixels (FS-03 §5.3).</summary>
    /// <param name="lengthPt">The length at 100 %.</param>
    /// <param name="scalePercent">The scale.</param>
    /// <returns>The length on the scaled page, in points.</returns>
    internal static double At(double lengthPt, int scalePercent) =>
        Math.Floor((Math.Round(lengthPt / 0.12 * scalePercent, 3) + 50.0) / 100.0) * 0.12;

    /// <summary>A row that states a height with <c>customHeight</c>.</summary>
    /// <param name="heightPt">The stated height in points.</param>
    /// <returns>The printed one.</returns>
    internal static double Row(double heightPt) => new PrintedGrid(13, 47, 34, 121).RowHeightPt(heightPt);

    /// <summary>A column that states a width.</summary>
    /// <param name="widthChars">The stated width in characters.</param>
    /// <returns>The printed one, in points.</returns>
    internal static double Column(double widthChars) => new PrintedGrid(13, 47, 34, 121).ColumnWidthPt(widthChars);
}
