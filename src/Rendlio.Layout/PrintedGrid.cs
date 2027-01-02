using Rendlio.Model;
using Rendlio.Text;

namespace Rendlio.Layout;

/// <summary>
/// The grid Excel prints (FS-03 §2.2 and §3.1): what a stored width or height becomes on paper.
/// </summary>
/// <remarks>
/// <para>
/// Excel sizes a grid twice. It first counts every column and row in whole pixels of the display, and then
/// carries the sheet over to the printer by the size of the <b>grid font</b> on the two devices: a column by
/// the ratio of its widest digit, a row by the ratio of its line. On paper every column and row is again a
/// whole number of printer pixels. All of it was read off Excel's own PDF export; every column of 378
/// workbooks and every one of 996 row heights comes out of these four expressions.
/// </para>
/// <para>
/// <b>The display is part of the answer, and Excel's output differs with it.</b> A file does not say which
/// display it was made on, so the engine takes one for all: the one the readings were made on.
/// </para>
/// </remarks>
/// <param name="DisplayDigitPx">The grid font's widest digit on the display (§2.1's MDW).</param>
/// <param name="PrintedDigitPx">The same digit on the printer.</param>
/// <param name="DisplayLinePx">The height of an empty row of the grid font on the display.</param>
/// <param name="PrintedLinePx">The height of the same row on the printer.</param>
internal sealed record PrintedGrid(int DisplayDigitPx, int PrintedDigitPx, int DisplayLinePx, int PrintedLinePx)
{
    /// <summary>The display every reading was taken at: 175 % scaling.</summary>
    internal const int DisplayDpi = 168;

    /// <summary>The resolution Excel lays a PDF out at: that of "Microsoft Print to PDF".</summary>
    internal const int PrinterDpi = 600;

    /// <summary>One printer pixel in points: 72 / 600.</summary>
    internal const double PrinterPixelPt = 0.12;

    /// <summary>Quarters of a pixel, the unit Excel keeps a row height in.</summary>
    private const int Quarters = 4;

    /// <summary>The pixels to the inch Excel counts a stated row height in on a sheet without a view (§3.1).</summary>
    private const int ViewlessDpi = 96;

    /// <summary>The pixels to the inch a stated row height is counted in.</summary>
    private int StatedDpi { get; init; } = DisplayDpi;

    /// <summary>How deep the line of an empty row of the grid font is below its baseline on the display.</summary>
    internal int DisplayDescentPx { get; init; }

    /// <summary>The grid of a workbook whose grid font is this one.</summary>
    /// <param name="face">The resolved grid font (<see cref="NormalFont"/>).</param>
    /// <param name="sizePt">Its size in points.</param>
    /// <returns>The grid.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="face"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="sizePt"/> is not a finite number above zero.</exception>
    internal static PrintedGrid For(ResolvedFont face, double sizePt)
    {
        ArgumentNullException.ThrowIfNull(face);
        if (!double.IsFinite(sizePt) || sizePt <= 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(sizePt), sizePt, "The font size must be a finite number of points above zero.");
        }

        ExcelFont font = ExcelFonts.Of(face);
        return new PrintedGrid(
            font.DigitPx(sizePt),
            font.PrintedDigitPx(sizePt),
            font.Line(sizePt).HeightPx,
            font.PrintedLinePx(sizePt))
        {
            DisplayDescentPx = font.Line(sizePt).DescentPx,
        };
    }

    /// <summary>The grid of one sheet of the workbook: its stated row heights are counted as Excel counts them.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <returns>This grid, or the one for a sheet without a <c>sheetView</c>.</returns>
    internal PrintedGrid On(Sheet sheet) => sheet.HasView ? this : this with { StatedDpi = ViewlessDpi };

    /// <summary>§2.2: a stored column width on paper.</summary>
    /// <param name="widthChars">The width in character units, already clamped (<see cref="GridMath.ClampStoredWidth"/>).</param>
    /// <returns>The width in points; a whole number of printer pixels.</returns>
    internal double ColumnWidthPt(double widthChars) =>
        PrintedColumnPt(GridMath.PixelsFromCharacters(widthChars, DisplayDigitPx));

    /// <summary>§2.3: the width of a column the sheet states none for.</summary>
    /// <param name="defaultColumnWidthChars"><c>@defaultColWidth</c>, or <see langword="null"/>.</param>
    /// <param name="baseColumnWidth"><c>@baseColWidth</c>, or <see langword="null"/>.</param>
    /// <returns>The width in points; a whole number of printer pixels.</returns>
    internal double DefaultColumnWidthPt(double? defaultColumnWidthChars, int? baseColumnWidth) =>
        PrintedColumnPt(GridMath.DefaultColumnWidthPx(defaultColumnWidthChars, baseColumnWidth, DisplayDigitPx));

    /// <summary>
    /// §3.2: how wide a line of a text may be when Excel fits a row, in display pixels: the column without the padding of
    /// the cell's font and without the indent, and without a further pixel for every four characters of the line, at least two.
    /// </summary>
    /// <remarks>
    /// Read to the pixel: 638 texts of fifteen fonts on ten grids, each in columns that grow pixel by pixel. The padding
    /// goes by the font of the cell, and the characters are counted in digits of the grid font.
    /// </remarks>
    /// <param name="columnPx">The width of the column on the display (<see cref="ColumnPx"/>), or of all a text is centred across.</param>
    /// <param name="cellDigitPx">The widest digit of the cell's font on the display.</param>
    /// <param name="indentPx">What the indent of the cell takes, on both sides where it has one on both.</param>
    /// <returns>The width; at least one pixel.</returns>
    internal int FittingWidthPx(int columnPx, int cellDigitPx, int indentPx)
    {
        int room = columnPx - GridMath.ColumnPaddingPx(cellDigitPx) - indentPx;

        // The widest n with n + max(2, (n - 1) / (4 digits)) <= room.
        return Math.Max(1, room - Math.Max(2, room / ((4 * DisplayDigitPx) + 1)));
    }

    /// <summary>The width of a printed column on the display, in its pixels.</summary>
    /// <param name="columnWidthPt">The printed width of the column.</param>
    /// <returns>The width.</returns>
    internal int ColumnPx(double columnWidthPt) =>
        (int)Math.Floor((columnWidthPt / PrinterPixelPt * DisplayDigitPx / PrintedDigitPx) + 0.5);

    /// <summary>The height of a printed row on the display, in its pixels.</summary>
    /// <param name="rowHeightPt">The printed height of the row.</param>
    /// <returns>The height.</returns>
    internal int RowPx(double rowHeightPt) =>
        (int)Math.Floor((rowHeightPt / PrinterPixelPt * DisplayLinePx / PrintedLinePx) + 0.5);

    /// <summary>§8.3: how high above the foot of its row a text of one line stands that is aligned with the bottom.</summary>
    /// <param name="descentPx">The deepest line of the row, below its baseline, in display pixels.</param>
    /// <returns>The height in points.</returns>
    /// <remarks>
    /// The one baseline of a row, whatever is written in it. The line of the grid font carries it over from the display to
    /// the printer. Read off rows of nine fonts and seven sizes, alone and mixed, under five grid fonts: within a pixel of
    /// the printer.
    /// </remarks>
    internal double BaselinePt(int descentPx)
    {
        double own = Math.Max(1, DisplayDescentPx);
        return Points(((descentPx + 1.0) * (own + 1.0) / own * PrintedLinePx / DisplayLinePx) + 1.0);
    }

    /// <summary>§3.1: a stated row height on paper.</summary>
    /// <param name="heightPt">The height in points; finite and never negative.</param>
    /// <returns>The height in points; a whole number of printer pixels.</returns>
    internal double RowHeightPt(double heightPt) =>
        PrintedRowPt(Math.Floor((heightPt * StatedDpi * Quarters / 72.0) + 0.5));

    /// <summary>§3.2: a row Excel fitted to its content, on paper.</summary>
    /// <param name="heightPx">The height in whole display pixels.</param>
    /// <returns>The height in points; a whole number of printer pixels.</returns>
    internal double FittedRowHeightPt(int heightPx) => PrintedRowPt((double)heightPx * Quarters);

    /// <summary>§11.5: the width of a picture in a header or footer on paper, before the scale.</summary>
    /// <param name="widthPt">Its width in points; finite and never negative.</param>
    /// <returns>The width in printer pixels, not rounded.</returns>
    internal double PictureWidthPx(double widthPt) => (double)PicturePx(widthPt) * PrintedDigitPx / DisplayDigitPx;

    /// <summary>§11.5: its height, likewise.</summary>
    /// <param name="heightPt">Its height in points; finite and never negative.</param>
    /// <returns>The height in printer pixels, not rounded.</returns>
    internal double PictureHeightPx(double heightPt) => (double)PicturePx(heightPt) * PrintedLinePx / DisplayLinePx;

    private static int PicturePx(double lengthPt) => ExcelFont.EmPx(lengthPt, DisplayDpi);

    /// <summary>§5.3: a printed width or height on a page printed at a scale.</summary>
    /// <remarks>
    /// Every column and every row is a whole number of printer pixels on a scaled page too: its pixels at 100 %
    /// times the scale, rounded. Read off 40 widths at 42 scales in two fonts, and off rows at 45 scales; none
    /// is a pixel off.
    /// </remarks>
    /// <param name="lengthPt">The width or height at 100 %, in points; a whole number of printer pixels.</param>
    /// <param name="scalePercent">The scale.</param>
    /// <returns>The length whose scaled value is a whole number of printer pixels, in points at 100 %.</returns>
    internal static double AtScale(double lengthPt, int scalePercent)
    {
        if (scalePercent == 100)
        {
            return lengthPt;
        }

        // In hundredths of a pixel, which are whole: half a pixel is a common case, and it goes up.
        double hundredths = Math.Round(lengthPt * PrinterDpi / 72.0 * scalePercent, 3);
        return Points(Math.Floor((hundredths + 50.0) / 100.0)) / (scalePercent / 100.0);
    }

    /// <summary>The same in printer pixels: a column's or a row's own at 100 %, on a page printed at a scale.</summary>
    /// <param name="printerPx">The pixels at 100 %.</param>
    /// <param name="scalePercent">The scale.</param>
    /// <returns>The pixels at that scale.</returns>
    internal static long ScaledPx(int printerPx, int scalePercent) => (((long)printerPx * scalePercent) + 50) / 100;

    private double PrintedColumnPt(double displayPx) =>
        Points(Math.Floor((displayPx * PrintedDigitPx / DisplayDigitPx) + 0.5));

    // To the nearest quarter of a printer pixel, and then down to the whole one.
    private double PrintedRowPt(double displayQuarters) =>
        Points(Math.Floor(Math.Floor((displayQuarters * PrintedLinePx / DisplayLinePx) + 0.5) / Quarters));

    // Multiplied first: the product is whole, so the length is the double nearest to it.
    private static double Points(double printerPx) => printerPx * 72.0 / PrinterDpi;
}
