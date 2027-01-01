namespace Rendlio.Layout;

/// <summary>
/// FS-03 §8.11: the button with which an item of a pivot table is folded. Paper has no use for it, and Excel keeps its
/// room before the label all the same.
/// </summary>
/// <remarks>
/// Counted in whole pixels of the printer, at every scale of the page. The button is half as high as the row, up to eleven
/// pixels of the screen, and has the margin of the label's font on either side. Read off eighteen sizes, five
/// faces and twenty heights of a row at six scales from 50 to 130 %.
/// </remarks>
internal static class FoldButton
{
    /// <summary>The most a button is high and wide: eleven pixels of the screen.</summary>
    private const int LargestPx = ((11 * PrintedGrid.PrinterDpi) + 48) / 96;

    /// <summary>The room before a label.</summary>
    /// <param name="font">The label's font as Excel measures it.</param>
    /// <param name="sizePt">The size it is drawn at, before the page's scale.</param>
    /// <param name="rowPt">The height of the cell.</param>
    /// <param name="scale">The page's scale.</param>
    /// <returns>The room in points of the sheet.</returns>
    internal static double RoomPt(ExcelFont font, double sizePt, double rowPt, double scale)
    {
        ArgumentNullException.ThrowIfNull(font);
        int margin = (font.PrintedDigitPx(sizePt * scale) + 3) / 4;
        return (SidePx(rowPt, scale) + (2 * margin)) * PrintedGrid.PrinterPixelPt / scale;
    }

    /// <summary>How much wider a step of the indent is in a pivot table whose fields stand one step apart.</summary>
    /// <param name="rowPt">The height of the cell.</param>
    /// <param name="scale">The page's scale.</param>
    /// <returns>The width in points of the sheet.</returns>
    internal static double StepPt(double rowPt, double scale) => SidePx(rowPt, scale) / 2 * PrintedGrid.PrinterPixelPt / scale;

    private static int SidePx(double rowPt, double scale) =>
        (int)Math.Clamp(Math.Round(rowPt * scale / PrintedGrid.PrinterPixelPt) / 2.0, 0.0, LargestPx);
}
