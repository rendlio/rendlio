using System.Globalization;
using Rendlio.Text;

namespace Rendlio.Layout;

/// <summary>
/// FS-03 §7: how much of every page the printed row numbers and column letters take
/// (<c>printOptions/@headings</c>).
/// </summary>
/// <remarks>
/// <para>
/// Excel sets them in the font the columns are measured in, at the size it has on the page, and measures the two
/// bands with that font: a sheet printed at 60 % does not get 60 % of the bands, but the bands of a font of 6.6 pt.
/// </para>
/// <para>
/// The band of numbers is as wide on every page of the sheet: it has room for the number of
/// <see cref="SheetPrintRegions.LastRow"/>, which need not be a row that prints, and for three digits at least.
/// </para>
/// </remarks>
internal sealed class PrintHeadings
{
    private const int FewestDigits = 3;

    private readonly ExcelFont _font;
    private readonly double _sizePt;
    private readonly int _digits;

    private PrintHeadings(ExcelFont font, double sizePt, int digits)
    {
        _font = font;
        _sizePt = sizePt;
        _digits = digits;
    }

    /// <summary>The headings of one sheet.</summary>
    /// <param name="setup">The sheet's resolved page setup.</param>
    /// <param name="regions">What the sheet prints, and the row the numbers keep room for.</param>
    /// <param name="normalFace">The font the columns are measured in (§2.1).</param>
    /// <param name="normalSizePt">Its size, in points.</param>
    /// <returns>The headings, or <see langword="null"/> for a sheet that prints none.</returns>
    /// <exception cref="ArgumentNullException">A reference argument is <see langword="null"/>.</exception>
    internal static PrintHeadings? For(ResolvedPageSetup setup, SheetPrintRegions regions, ResolvedFont normalFace, double normalSizePt)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(regions);
        ArgumentNullException.ThrowIfNull(normalFace);
        if (!setup.PrintHeadings || regions.Areas.Count == 0)
        {
            return null;
        }

        int digits = regions.LastRow.ToString(CultureInfo.InvariantCulture).Length;
        return new PrintHeadings(ExcelFonts.Of(normalFace), normalSizePt, Math.Max(FewestDigits, digits));
    }

    /// <summary>The width of the band of row numbers on the page, in printer pixels.</summary>
    /// <param name="scalePercent">The scale of the page.</param>
    /// <returns>The width.</returns>
    internal int WidthPx(int scalePercent)
    {
        int digit = _font.PrintedDigitPx(SizePt(scalePercent));
        return (digit * _digits) + (2 * (((digit + 3) / 4) + 4));
    }

    /// <summary>The height of the band of column letters on the page, in printer pixels.</summary>
    /// <param name="scalePercent">The scale of the page.</param>
    /// <returns>The height.</returns>
    internal int HeightPx(int scalePercent) => _font.PrintedLinePx(SizePt(scalePercent));

    // Excel's fonts have whole twentieths of a point: 11 pt at 66 % are 7.25 pt and not 7.26.
    private double SizePt(int scalePercent) => Math.Floor((_sizePt * scalePercent / 5.0) + 0.5) / 20.0;
}
