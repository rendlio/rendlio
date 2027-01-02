namespace Rendlio.Layout;

/// <summary>FS-03 §8.1: what upright text leaves free beside it in its cell.</summary>
/// <remarks>
/// <para>
/// Excel counts in whole pixels of the printer. A quarter of the digit of the cell's own font and two more are the
/// side a number has to keep free (<see cref="NumberRoom"/>). A text begins two pixels further in, ends two further in
/// on the right, and in the middle stands four to the right.
/// </para>
/// <para>
/// A cell that wraps ends four pixels nearer to the right edge, and in the middle stands two to the right. One whose text is
/// centred across columns (§8.2), one column too, ends three nearer than that: read off 7,333 cells in five fonts, over one,
/// two and three columns, at 100 and 60 %. With two pixels more or less, forty of them are divided otherwise than in Excel.
/// </para>
/// <para>
/// Read off seven sizes of nine fonts at 100 and 60 %, and off four at 90, 70, 50 and 40 %: within a pixel. The pixels
/// are the page's at every scale.
/// </para>
/// </remarks>
/// <param name="LeftPt">Between the left edge and the text, in points of the sheet.</param>
/// <param name="RightPt">Between the text and the right edge.</param>
/// <param name="CenterShiftPt">How far right of the middle between the two a centred text stands.</param>
internal readonly record struct CellMargins(double LeftPt, double RightPt, double CenterShiftPt)
{
    private const int TextPx = 2;

    private const int CenterShiftPx = 4;

    private const int AcrossPx = 3;

    /// <summary>What a turned or stacked text leaves free, whatever its font.</summary>
    internal static CellMargins Turned { get; } = new(LayoutConstants.HorizontalTextInsetPt, LayoutConstants.HorizontalTextInsetPt, 0.0);

    /// <summary>The margins of one cell.</summary>
    /// <param name="font">The cell's font as Excel measures it.</param>
    /// <param name="sizePt">The size it is drawn at, before the page's scale.</param>
    /// <param name="scale">The page's scale.</param>
    /// <param name="divided">Whether the cell wraps.</param>
    /// <param name="across">Whether its alignment is <c>centerContinuous</c>.</param>
    /// <returns>The margins.</returns>
    internal static CellMargins Of(ExcelFont font, double sizePt, double scale, bool divided, bool across = false)
    {
        double pixel = PrintedGrid.PrinterPixelPt / scale;
        int side = SidePx(font, sizePt * scale);
        return new CellMargins(
            (side + TextPx) * pixel,
            (!divided ? side + TextPx : across ? side - TextPx - AcrossPx : side - TextPx) * pixel,
            divided ? 0.0 : CenterShiftPx * pixel);
    }

    /// <summary>What a number keeps free on either side, in printer pixels.</summary>
    /// <param name="font">The cell's font as Excel measures it.</param>
    /// <param name="printedSizePt">Its size on paper.</param>
    /// <returns>The pixels.</returns>
    internal static int SidePx(ExcelFont font, double printedSizePt)
    {
        ArgumentNullException.ThrowIfNull(font);
        return ((font.PrintedDigitPx(printedSizePt) + 3) / 4) + 2;
    }
}
