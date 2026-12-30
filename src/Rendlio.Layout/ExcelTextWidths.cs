using System.Text;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Layout;

/// <summary>
/// The width of a text as Excel counts it: the advance of each character in whole pixels of a device, one after
/// the other.
/// </summary>
/// <remarks>
/// The advances are the named font's (<see cref="ExcelFont"/>), whatever font is drawn, so that a row gets the
/// lines and a page the columns Excel gives them. A character outside the table is taken from the drawn font, in
/// the size at which its digits are as wide as the named font's. A line feed is nothing.
/// </remarks>
/// <param name="fonts">The cell fonts of the conversion.</param>
internal sealed class ExcelTextWidths(CellFonts fonts)
{
    private readonly Dictionary<int, (WindowsTextWidths Text, double Digit)> _drawn = [];

    /// <summary>The width on the display, where Excel fits rows (§3.2).</summary>
    /// <param name="run">The text and its font.</param>
    /// <param name="location">The cell, for the font resolution.</param>
    /// <returns>The width in display pixels.</returns>
    internal int DisplayPx(StyledRun run, ReportLocation location) =>
        Width(run, location, PrintedGrid.DisplayDpi, static (font, character, size) => font.AdvancePx(character, size));

    /// <summary>The width on the printer, where Excel counts the columns a text touches (§4.2).</summary>
    /// <param name="run">The text and its font.</param>
    /// <param name="location">The cell, for the font resolution.</param>
    /// <returns>The width in printer pixels.</returns>
    internal int PrintedPx(StyledRun run, ReportLocation location) =>
        Width(run, location, PrintedGrid.PrinterDpi, static (font, character, size) => font.PrintedAdvancePx(character, size));

    private int Width(StyledRun run, ReportLocation location, int dpi, Func<ExcelFont, int, double, int?> advance)
    {
        ResolvedFont face = fonts.Resolve(run.Font, location);
        ExcelFont named = ExcelFonts.Of(face);
        if (!_drawn.TryGetValue(face.IrFontId, out (WindowsTextWidths Text, double Digit) drawn))
        {
            drawn = (WindowsTextWidths.Read(face), FontMeasurement.ReadWindowsMetrics(face).MaxDigitAdvance);
            _drawn.Add(face.IrFontId, drawn);
        }

        double em = ExcelFont.EmPx(run.SizePt, dpi);
        double scaled = drawn.Digit > 0.0 ? em * named.Digit / drawn.Digit : em;
        int width = 0;
        foreach (Rune character in run.Text.EnumerateRunes())
        {
            width += character.Value == CellLines.HardBreak
                ? 0
                : advance(named, character.Value, run.SizePt) ?? drawn.Text.AdvancePx(character.Value, scaled);
        }

        return width;
    }
}
