using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Globalization;
using Rendlio.Text;

namespace Rendlio.Layout;

/// <summary>
/// How Excel measures one font: the widest digit its columns are counted in and the height it gives a
/// line (FS-03 §2.1 and §3.2).
/// </summary>
/// <remarks>
/// <para>
/// The design values are ratios of the em, as GDI states them: the ascent and descent of the
/// <c>OS/2</c> Windows pair, and the external leading. The two rules below turn them into whole pixels
/// and were fitted to Excel's own readings. They are exact for every measured font whose file carries no
/// <c>VDMX</c> table; the others (Arial, Times New Roman, Verdana, Segoe UI, Tahoma and their like) carry
/// the readings themselves for the sizes that were measured, and those win.
/// </para>
/// <para>
/// Nothing here rounds to 96 dpi. Excel measured at the display it ran on, and every reading was taken on
/// one at <see cref="PrintedGrid.DisplayDpi"/>.
/// </para>
/// </remarks>
/// <param name="Digit">The widest advance of U+0030..U+0039, in ems.</param>
/// <param name="Ascent">The Windows ascent, in ems.</param>
/// <param name="Descent">The Windows descent, in ems; positive.</param>
/// <param name="Leading">The external leading GDI derives, in ems; never negative.</param>
/// <param name="Lines">Measured line heights in display pixels, by <see cref="ExcelFonts.LineSizes"/>; empty when the rule is exact.</param>
/// <param name="Descents">Measured descents in display pixels, on the same terms.</param>
/// <param name="Printed">Measured heights of an empty printed row, in printer pixels, by <see cref="ExcelFonts.PrintedSizes"/>; 0 where nothing was measured.</param>
/// <param name="Digits">The widest digit in display pixels as the font's hinting makes it, by <see cref="ExcelFonts.LineSizes"/>; empty when rounding says the same.</param>
/// <param name="PrintedDigits">The same in printer pixels.</param>
/// <param name="Text">
/// By size, how far the display advances of U+0020..U+007E are from rounding the design value, for a font that
/// brings width tables of its own: the letter M is not at all, N one pixel more, L one less.
/// </param>
/// <param name="Advances">
/// The design advances of U+0020..U+007E in 1/2048 em; empty for a font that is measured from its own file.
/// </param>
/// <param name="Printer">How far the printer's advances are from rounding those; <see langword="null"/> where they are not.</param>
internal sealed record ExcelFont(
    double Digit,
    double Ascent,
    double Descent,
    double Leading,
    ImmutableArray<int> Lines,
    ImmutableArray<int> Descents,
    ImmutableArray<int> Printed,
    ImmutableArray<int> Digits,
    ImmutableArray<int> PrintedDigits,
    FrozenDictionary<double, string> Text,
    ImmutableArray<int> Advances,
    PrinterAdvances? Printer)
{
    private const char FirstCharacter = ' ';

    private const char NoDifference = 'M';

    /// <summary>The pixels Excel adds under and over an empty printed line: 1 pt at 600 dpi, truncated.</summary>
    private const int PrintedPaddingPx = 8;

    /// <summary>The size up to which Excel's line no longer follows the font; spacer rows use such sizes.</summary>
    private const double SmallestRegularSizePt = 3.0;

    /// <summary>The Maximum Digit Width of this font at a size, in whole display pixels.</summary>
    /// <param name="sizePt">The font size in points.</param>
    /// <returns>The width; at least 1, because the column rule divides by it.</returns>
    internal int DigitPx(double sizePt) => DigitPx(sizePt, PrintedGrid.DisplayDpi, Digits);

    /// <summary>The same width in whole printer pixels.</summary>
    /// <param name="sizePt">The font size in points.</param>
    /// <returns>The width; at least 1.</returns>
    internal int PrintedDigitPx(double sizePt)
    {
        // First what the table states for the size: the line of a bold that Windows thickens holds the pixel that
        // adds, and not the digits that are a pixel beside their design as well.
        if (Printer is null || (!PrintedDigits.IsEmpty && IndexOf(ExcelFonts.LineSizes, sizePt) >= 0))
        {
            return DigitPx(sizePt, PrintedGrid.PrinterDpi, PrintedDigits);
        }

        int widest = 1;
        for (int digit = '0'; digit <= '9'; digit++)
        {
            widest = Math.Max(widest, PrintedAdvancePx(digit, sizePt)!.Value);
        }

        return widest;
    }

    // The em is a whole number of pixels first, as CreateFont takes it.
    private int DigitPx(double sizePt, int dpi, ImmutableArray<int> hinted)
    {
        int at = hinted.IsEmpty ? -1 : IndexOf(ExcelFonts.LineSizes, sizePt);
        return Math.Max(1, at >= 0 ? hinted[at] : Round(Digit * EmPx(sizePt, dpi)));
    }

    /// <summary>The advance of one character on the display, as Excel counts it when it fits a row.</summary>
    /// <param name="codePoint">The character.</param>
    /// <param name="sizePt">The font size in points.</param>
    /// <returns>The advance in whole display pixels, or <see langword="null"/> for a character the table does not hold.</returns>
    internal int? AdvancePx(int codePoint, double sizePt)
    {
        int at = codePoint - FirstCharacter;
        return at < 0 || at >= Advances.Length
            ? null
            : Round(Advances[at] * EmPx(sizePt, PrintedGrid.DisplayDpi) / ExcelFonts.DesignUnits)
                + (Text.TryGetValue(sizePt, out string? differences) ? differences[at] - NoDifference : 0);
    }

    /// <summary>The advance of one character on the printer.</summary>
    /// <param name="codePoint">The character.</param>
    /// <param name="sizePt">The font size in points.</param>
    /// <returns>The advance in whole printer pixels, or <see langword="null"/> for a character the table does not hold.</returns>
    /// <remarks>
    /// The design value rounded to a pixel, unless the font brings widths of its own (<see cref="Printer"/>): in Times New
    /// Roman every fourth character is off by one or more at 5 to 10 pt, and a line of it at 8 pt 1 % shorter.
    /// </remarks>
    internal int? PrintedAdvancePx(int codePoint, double sizePt)
    {
        int at = codePoint - FirstCharacter;
        if (at < 0 || at >= Advances.Length)
        {
            return null;
        }

        int em = EmPx(sizePt, PrintedGrid.PrinterDpi);
        int wider = Printer?.WiderPx ?? 0;
        return Round((Advances[at] - wider) * em / ExcelFonts.DesignUnits) + wider + (Printer?.OffPx(at, em) ?? 0);
    }

    /// <summary>One line of this font on the display.</summary>
    /// <param name="sizePt">The font size in points.</param>
    /// <returns>The line's height and the part of it below the baseline, in whole display pixels.</returns>
    internal ExcelLine Line(double sizePt)
    {
        int measured = Lines.IsEmpty ? -1 : IndexOf(ExcelFonts.LineSizes, sizePt);
        if (measured >= 0)
        {
            return new ExcelLine(Lines[measured], Descents[measured]);
        }

        // Excel gives the text its em and not its ascent: a line is em + descent + 1 pixel. Only a font
        // that stands higher than its em (Segoe UI) or states a leading (SimSun) gets more, and gets it
        // twice: above, and below the baseline.
        int em = EmPx(sizePt, PrintedGrid.DisplayDpi);
        int descent = Round(Descent * em);
        if (sizePt <= SmallestRegularSizePt)
        {
            // A font this small is not measured but given a line: 7, 9 and 11 pixels for 1, 2 and 3 pt.
            return new ExcelLine(5 + Round(2.0 * sizePt), Math.Min(descent, 5));
        }

        int extra = Math.Max(0, Math.Max(Round(Ascent * em) - em, (Round(Leading * em) - 1) / 2));
        return new ExcelLine(em + descent + (2 * extra) + 1, descent + extra);
    }

    /// <summary>How far a printed line of this font reaches above its baseline, in whole printer pixels.</summary>
    /// <param name="sizePt">The font size in points.</param>
    /// <returns>The ascent.</returns>
    /// <remarks>
    /// The design value, but for a font whose own height tables make the line higher than the design does. Of
    /// such a line everything that <see cref="PrintedLinePx"/> puts below the baseline is taken off, the leading
    /// by half: within two pixels of Excel's for the families and sizes that were read, four for Times New Roman
    /// in bold.
    /// </remarks>
    internal int PrintedAscentPx(double sizePt)
    {
        int em = EmPx(sizePt, PrintedGrid.PrinterDpi);
        int ascent = Round(Ascent * em);
        return MeasuredPrintedLinePx(sizePt) is { } line
            ? line - PrintedPaddingPx - Round((Descent + (Leading / 2.0)) * em) - Math.Max(0, ascent - em)
            : ascent;
    }

    /// <summary>The height of an empty printed row of this font, in whole printer pixels.</summary>
    /// <param name="sizePt">The font size in points.</param>
    /// <returns>The height; at least <see cref="PrintedPaddingPx"/>.</returns>
    internal int PrintedLinePx(double sizePt)
    {
        if (MeasuredPrintedLinePx(sizePt) is { } line)
        {
            return line;
        }

        return StatedPrintedLinePx(sizePt);
    }

    /// <summary>The advance of a character of <see cref="Advances"/> in 1/2048 em.</summary>
    /// <param name="codePoint">A character of ASCII; <see cref="Advances"/> must not be empty.</param>
    /// <returns>The advance.</returns>
    internal int DesignAdvance(int codePoint) => Advances[codePoint - FirstCharacter];

    /// <summary>How much of <see cref="PrintedLinePx"/> lies above the baseline.</summary>
    /// <param name="sizePt">The font size in points.</param>
    /// <returns>
    /// The font's ascent and leading and half of the padding, less half of what the printed line falls short of the
    /// font's own numbers. Read off the first line of cells set at the top, in nine fonts and seven sizes: within a pixel.
    /// </returns>
    internal int PrintedUpPx(double sizePt)
    {
        int em = EmPx(sizePt, PrintedGrid.PrinterDpi);
        int missing = StatedPrintedLinePx(sizePt) - PrintedLinePx(sizePt);
        return Round(Ascent * em) + Round(Leading * em) + (PrintedPaddingPx / 2) - (int)Math.Ceiling(missing / 2.0);
    }

    private int StatedPrintedLinePx(double sizePt)
    {
        int em = EmPx(sizePt, PrintedGrid.PrinterDpi);
        return Round(Ascent * em) + Round(Descent * em) + Round(Leading * em) + PrintedPaddingPx + PrintedOverhangPx(sizePt);
    }

    /// <summary>What a line gets below its text because the font stands higher than its em (Segoe UI).</summary>
    /// <param name="sizePt">The font size in points.</param>
    /// <returns>The printer pixels; 0 for most fonts.</returns>
    internal int PrintedOverhangPx(double sizePt)
    {
        int em = EmPx(sizePt, PrintedGrid.PrinterDpi);
        return Math.Max(0, Round(Ascent * em) - em);
    }

    private int? MeasuredPrintedLinePx(double sizePt)
    {
        int measured = Printed.IsEmpty ? -1 : IndexOf(ExcelFonts.PrintedSizes, sizePt);
        return measured >= 0 && Printed[measured] > 0 ? Printed[measured] : null;
    }

    /// <summary>The em in whole pixels, at least one.</summary>
    /// <param name="sizePt">The font size in points.</param>
    /// <param name="dpi">The device's resolution.</param>
    /// <returns>The em; capped, because a file may state any positive size.</returns>
    /// <remarks>
    /// Excel counts a size in twentieths of a point: 11 pt on a page of 66 % are 7.25 pt, and 60 pixels of the printer
    /// and not 61 (read off the lines of 5,000 wrapped cells).
    /// </remarks>
    internal static int EmPx(double sizePt, int dpi) =>
        (int)Math.Clamp(Math.Floor(((Math.Floor((sizePt * 20.0) + 0.5 + Rounding) * dpi) + 720.0) / 1440.0), 1.0, 100_000.0);

    /// <summary>What the product of a size and a scale may be off by: 11 times 0.9 is 9.9 and a little less or more.</summary>
    private const double Rounding = 1e-9;

    private static int Round(double value) => (int)Math.Floor(value + 0.5);

    private static int IndexOf(ImmutableArray<double> sizes, double sizePt)
    {
        for (int index = 0; index < sizes.Length; index++)
        {
            if (Math.Abs(sizes[index] - sizePt) <= LayoutConstants.Eps)
            {
                return index;
            }
        }

        return -1;
    }
}

/// <summary>One line of text as Excel measures it on the display.</summary>
/// <param name="HeightPx">The line's whole height, in display pixels.</param>
/// <param name="DescentPx">The part of it below the baseline.</param>
internal readonly record struct ExcelLine(int HeightPx, int DescentPx);

/// <summary>
/// The fonts Excel was asked about: <c>spec/fonts/excel-line-metrics.txt</c>, which
/// <c>tools/oracle-probe/fs03-printed-grid.py</c> writes from Excel's own answers.
/// </summary>
/// <remarks>
/// <para>
/// <b>Keyed on the family the workbook names.</b> Excel keys on the face it found, so its grid moves with
/// the fonts of the machine that prints. FS-00 §3 R4 forbids that here: the grid is a function of the file.
/// A Calibri workbook gets Calibri's columns also where Carlito draws the glyphs.
/// </para>
/// <para>
/// A family nobody measured is read out of its own file when the run resolved exactly that family, and is
/// Arial otherwise: that is what Excel itself falls back to for a name Windows does not know (measured,
/// with a made-up name and with "Geneva" and "Frutiger 45 Light").
/// </para>
/// </remarks>
internal static class ExcelFonts
{
    /// <summary>The embedded resource's name; the project file spells it too.</summary>
    internal const string ResourceName = "Rendlio.Layout.excel-line-metrics.txt";

    /// <summary>The units of the em the table is written in.</summary>
    internal const double DesignUnits = 2048.0;

    private const string FallbackFamily = "Arial";

    /// <summary>U+0020..U+007E.</summary>
    private const int CharacterCount = 95;

    private static readonly FrozenDictionary<double, string> NoText = FrozenDictionary<double, string>.Empty;

    private static readonly Lazy<Data> Table = new(Load);

    /// <summary>The sizes a font's measured lines are stated at, in points.</summary>
    internal static ImmutableArray<double> LineSizes => Table.Value.LineSizes;

    /// <summary>The sizes a font's measured printed rows are stated at, in points.</summary>
    internal static ImmutableArray<double> PrintedSizes => Table.Value.PrintedSizes;

    /// <summary>Every family of the table, without the aliases.</summary>
    internal static IEnumerable<string> Families => Table.Value.Fonts.Keys.Select(static key => key.Family).Distinct();

    /// <summary>The font a workbook names, or Arial where nobody measured it.</summary>
    /// <param name="key">The family and the two toggles the font record states.</param>
    /// <returns>The font's measures.</returns>
    internal static ExcelFont Of(FontKey key) =>
        TryGet(key, out ExcelFont? font) ? font! : Fallback(key);

    /// <summary>The font a workbook names, measured from the resolved face where the table has no row for it.</summary>
    /// <param name="face">The face the run resolved, with the request it was resolved for.</param>
    /// <returns>The font's measures.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="face"/> is <see langword="null"/>.</exception>
    internal static ExcelFont Of(ResolvedFont face)
    {
        ArgumentNullException.ThrowIfNull(face);

        if (TryGet(face.Requested, out ExcelFont? font))
        {
            return font!;
        }

        if (!IsItself(face))
        {
            return Fallback(face.Requested);
        }

        WindowsFontMetrics own = FontMeasurement.ReadWindowsMetrics(face);
        return new ExcelFont(own.MaxDigitAdvance, own.Ascent, own.Descent, own.ExternalLeading, [], [], [], [], [], NoText, [], Printer: null);
    }

    /// <summary>The name the table has a family under: an East Asian Windows gives some of them another one.</summary>
    /// <param name="family">The family as a file states it.</param>
    /// <returns>The table's name for it, or the name itself.</returns>
    internal static string NameOf(string family)
    {
        string name = family.Trim();
        return Table.Value.Aliases.TryGetValue(name, out string? named) ? named : name;
    }

    /// <summary>Looks one font up under its own name or the name an East Asian Windows gives it.</summary>
    /// <param name="key">The family and the two toggles.</param>
    /// <param name="font">The font, when the table has it.</param>
    /// <returns><see langword="true"/> when the table has a row for it.</returns>
    internal static bool TryGet(FontKey key, out ExcelFont? font)
    {
        ArgumentNullException.ThrowIfNull(key);

        return Table.Value.Fonts.TryGetValue(new Style(NameOf(key.Family).ToUpperInvariant(), key.Bold, key.Italic), out font);
    }

    /// <summary>Whether the numbers for a face are those of the font the workbook names, and not Arial's in its place.</summary>
    /// <param name="face">The face the font resolved to.</param>
    /// <returns><see langword="true"/> for a font of the table and for one that is drawn itself.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="face"/> is <see langword="null"/>.</exception>
    internal static bool IsMeasured(ResolvedFont face)
    {
        ArgumentNullException.ThrowIfNull(face);
        return TryGet(face.Requested, out _) || IsItself(face);
    }

    private static bool IsItself(ResolvedFont face) =>
        string.Equals(face.UsedFamily, face.Requested.Family.Trim(), StringComparison.OrdinalIgnoreCase)
        && face.FontBytes is { Length: > 0 };

    private static ExcelFont Fallback(FontKey key) =>
        TryGet(key with { Family = FallbackFamily }, out ExcelFont? arial)
            ? arial!
            : throw new InvalidOperationException("excel-line-metrics.txt has no Arial.");

    private static Data Load()
    {
        using Stream stream = typeof(ExcelFonts).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException(ResourceName + " is not embedded.");
        using var reader = new StreamReader(stream);

        ImmutableArray<double> lineSizes = [];
        ImmutableArray<double> printedSizes = [];
        Dictionary<Style, ExcelFont> fonts = [];
        Dictionary<Style, Dictionary<double, string>> text = [];
        Dictionary<string, string> aliases = new(StringComparer.OrdinalIgnoreCase);
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            if (line.StartsWith("display ", StringComparison.Ordinal))
            {
                if (Whole(line["display ".Length..]) != PrintedGrid.DisplayDpi)
                {
                    throw new InvalidOperationException("excel-line-metrics.txt was measured on another display.");
                }
            }
            else if (line.StartsWith("sizes ", StringComparison.Ordinal))
            {
                lineSizes = Sizes(line["sizes ".Length..]);
            }
            else if (line.StartsWith("printed ", StringComparison.Ordinal))
            {
                printedSizes = Sizes(line["printed ".Length..]);
            }
            else if (line.StartsWith("printer;", StringComparison.Ordinal))
            {
                // The last part may hold a semicolon: it is a character too.
                string[] cells = line.Split(';', 5);
                Style style = StyleOf(cells[1], cells[2]);
                fonts[style] = fonts[style] with { Printer = new PrinterAdvances(Whole(cells[3]), cells[4]) };
            }
            else
            {
                string[] cells = line.Split(';');
                if (cells[0] == "alias")
                {
                    aliases.Add(cells[1], cells[2]);
                    continue;
                }

                if (cells[0] == "advances")
                {
                    ImmutableArray<int> advances = Pixels(cells[3], CharacterCount);
                    foreach (string slope in cells[2].Split(' '))
                    {
                        Style style = StyleOf(cells[1], slope);
                        fonts[style] = fonts[style] with { Advances = advances };
                    }

                    continue;
                }

                if (cells[0] == "text")
                {
                    Style own = StyleOf(cells[1], cells[2]);
                    if (!text.TryGetValue(own, out Dictionary<double, string>? sizes))
                    {
                        text.Add(own, sizes = []);
                    }

                    sizes.Add(double.Parse(cells[3], NumberStyles.Float, CultureInfo.InvariantCulture), cells[4]);
                    continue;
                }

                ExcelFont font = new(
                    Whole(cells[2]) / DesignUnits,
                    Whole(cells[3]) / DesignUnits,
                    Whole(cells[4]) / DesignUnits,
                    Whole(cells[5]) / DesignUnits,
                    Pixels(cells[6], lineSizes.Length),
                    Pixels(cells[7], lineSizes.Length),
                    Pixels(cells[8], printedSizes.Length),
                    Pixels(cells[9], lineSizes.Length),
                    Pixels(cells[10], lineSizes.Length),
                    NoText,
                    [],
                    Printer: null);
                foreach (string style in cells[1].Split(' '))
                {
                    fonts.Add(StyleOf(cells[0], style), font);
                }
            }
        }

        foreach ((Style style, Dictionary<double, string> sizes) in text)
        {
            fonts[style] = fonts[style] with { Text = sizes.ToFrozenDictionary() };
        }

        return new Data(fonts.ToFrozenDictionary(), aliases.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase), lineSizes, printedSizes);
    }

    private static Style StyleOf(string family, string slope) => new(
        family.ToUpperInvariant(),
        slope.Contains('b', StringComparison.Ordinal),
        slope.Contains('i', StringComparison.Ordinal));

    private static ImmutableArray<double> Sizes(string text) =>
        [.. text.Split(' ').Select(static size => double.Parse(size, NumberStyles.Float, CultureInfo.InvariantCulture))];

    private static ImmutableArray<int> Pixels(string text, int count)
    {
        if (text.Length == 0)
        {
            return [];
        }

        ImmutableArray<int> pixels = [.. text.Split(' ').Select(Whole)];
        return pixels.Length == count
            ? pixels
            : throw new InvalidOperationException("excel-line-metrics.txt states a list that is not one reading per size: " + text);
    }

    private static int Whole(string text) => int.Parse(text, NumberStyles.None, CultureInfo.InvariantCulture);

    private readonly record struct Style(string Family, bool Bold, bool Italic);

    private sealed record Data(
        FrozenDictionary<Style, ExcelFont> Fonts,
        FrozenDictionary<string, string> Aliases,
        ImmutableArray<double> LineSizes,
        ImmutableArray<double> PrintedSizes);
}
