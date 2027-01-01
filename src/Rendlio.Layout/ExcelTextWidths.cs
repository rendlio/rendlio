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
/// the size at which its digits are as wide as the named font's. A tab and a line feed count as a
/// character the font does not have.
/// </remarks>
/// <param name="fonts">The cell fonts of the conversion.</param>
/// <param name="shaper">Counts the letters that are measured here with those it shapes, for the run's limits (FS-12 §6).</param>
internal sealed class ExcelTextWidths(CellFonts fonts, TextShaper shaper)
{
    /// <summary>
    /// How much wider than the drawn face the named font may be, and how much narrower: letters may stand apart, but not
    /// one over the other. Verdana's bold is the widest that was looked at, 1.36 times as wide as Carlito's.
    /// </summary>
    private const double Widest = 1.4;

    private const double Narrowest = 0.9;

    private const int DesignEm = 2048;

    private readonly Dictionary<int, (WindowsTextWidths Text, double Digit)> _drawn = [];
    private readonly Dictionary<FontKey, bool> _follows = [];

    /// <summary>
    /// Whether the letters of a face can stand where Excel sets those of the font the workbook names. A face that is much
    /// wider keeps its own advances, and so does one that stands for a font nobody measured.
    /// </summary>
    /// <param name="face">The face the font resolved to.</param>
    /// <returns><see langword="true"/> where the words are drawn as wide as Excel prints them.</returns>
    internal bool Follows(ResolvedFont face)
    {
        ArgumentNullException.ThrowIfNull(face);
        if (!_follows.TryGetValue(face.Requested, out bool follows))
        {
            follows = ExcelFonts.IsMeasured(face);
            ExcelFont named = ExcelFonts.Of(face);
            if (follows && !named.Advances.IsEmpty)
            {
                var drawn = WindowsTextWidths.Read(face);
                int own = 0;
                int asked = 0;
                for (int letter = 'a'; letter <= 'z'; letter++)
                {
                    own += drawn.AdvancePx(letter, DesignEm);
                    asked += named.DesignAdvance(letter);
                }

                follows = asked >= own * Narrowest && asked <= own * Widest;
            }

            _follows.Add(face.Requested, follows);
        }

        return follows;
    }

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

    /// <summary>The width of a text in ems, by the font's own advances: rounded on no device.</summary>
    /// <param name="text">The text, of printable ASCII.</param>
    /// <param name="font">The font.</param>
    /// <param name="location">The place, for the font resolution.</param>
    /// <returns>The width.</returns>
    internal double Ems(string text, FontKey font, ReportLocation location)
    {
        ResolvedFont face = fonts.Resolve(font, location);
        ExcelFont named = ExcelFonts.Of(face);
        WindowsTextWidths drawn = Drawn(face).Text;
        return text.Sum(character => named.Advances.IsEmpty
            ? drawn.AdvancePx(character, DesignEm)
            : named.DesignAdvance(character)) / (double)DesignEm;
    }

    private (WindowsTextWidths Text, double Digit) Drawn(ResolvedFont face)
    {
        if (!_drawn.TryGetValue(face.IrFontId, out (WindowsTextWidths Text, double Digit) drawn))
        {
            drawn = (WindowsTextWidths.Read(face), FontMeasurement.ReadWindowsMetrics(face).MaxDigitAdvance);
            _drawn.Add(face.IrFontId, drawn);
        }

        return drawn;
    }

    private int Width(StyledRun run, ReportLocation location, int dpi, Func<ExcelFont, int, double, int?> advance)
    {
        shaper.Count(run.Text.Length);
        ResolvedFont face = fonts.Resolve(run.Font, location);
        ExcelFont named = ExcelFonts.Of(face);
        (WindowsTextWidths Text, double Digit) drawn = Drawn(face);
        double sizePt = RunPlacement.Of(run.VertAlign, run.SizePt).EffectiveSizePt;
        double em = ExcelFont.EmPx(sizePt, dpi);
        double scaled = drawn.Digit > 0.0 ? em * named.Digit / drawn.Digit : em;
        int width = 0;
        foreach (Rune character in run.Text.EnumerateRunes())
        {
            // Excel has no sign for a tab and a line feed: they count like a character the font does not have (measured).
            width += character.Value is CellLines.HardBreak or CellLines.Tab
                ? drawn.Text.MissingAdvancePx(em)
                : Advance(character.Value == CellLines.SoftHyphen ? '-' : character.Value);
        }

        return width;

        int Advance(int character) => advance(named, character, sizePt) ?? drawn.Text.AdvancePx(character, scaled);
    }
}
