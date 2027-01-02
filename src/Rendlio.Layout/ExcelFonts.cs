using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Globalization;
using Rendlio.Model;
using Rendlio.Text;

namespace Rendlio.Layout;

/// <summary>
/// How Excel measures one font: the widest digit its columns are counted in and the height it gives a
/// line (FS-03 §2.1 and §3.2).
/// </summary>
/// <remarks>
/// <para>
/// The design values are ratios of the em, as GDI states them: the ascent and descent of the
/// <c>OS/2</c> Windows pair, and the external leading. Rounded to whole pixels they are what Windows gives a program,
/// but for a font whose file states them for every em by itself (Arial, Times New Roman, Verdana, Gill Sans MT and their
/// like): there <see cref="Heights"/> says how far off they are. The two rules below make a line of them on the display
/// and a row on the printer, and were fitted to Excel's own readings.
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
/// <param name="Lines">Excel's line heights in display pixels, by <see cref="ExcelFonts.LineSizes"/>; empty where the rule gives them, which it does in all but three fonts of East Asia.</param>
/// <param name="Descents">Measured descents in display pixels, on the same terms.</param>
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
    ImmutableArray<int> Digits,
    ImmutableArray<int> PrintedDigits,
    FrozenDictionary<double, string> Text,
    ImmutableArray<int> Advances,
    PrinterAdvances? Printer)
{
    private const char FirstCharacter = ' ';

    /// <summary>The underline of the font, and what raised, lowered and underlined text adds to a line.</summary>
    internal FontMarks Marks { get; init; } = FontMarks.Usual;

    /// <summary>Where the font's own height tables say otherwise than its design; <see langword="null"/> where they never do.</summary>
    internal FontHeights? Heights { get; init; }

    /// <summary>The advances of the characters beside ASCII; <see langword="null"/> where the table has none for the font.</summary>
    internal SignAdvances? Signs { get; init; }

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
    internal int? AdvancePx(int codePoint, double sizePt) =>
        Find(codePoint) is not (int design, int at)
            ? null
            : Round(design * EmPx(sizePt, PrintedGrid.DisplayDpi) / ExcelFonts.DesignUnits)
                + (at >= 0 && Text.TryGetValue(sizePt, out string? differences) ? differences[at] - NoDifference : 0);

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
        if (Find(codePoint) is not (int design, int at))
        {
            return null;
        }

        int em = EmPx(sizePt, PrintedGrid.PrinterDpi);
        int wider = Printer?.WiderPx ?? 0;
        return Round((design - wider) * em / ExcelFonts.DesignUnits) + wider + (at >= 0 ? Printer?.OffPx(at, em) ?? 0 : 0);
    }

    /// <summary>
    /// The design advance of a character, and its place in <see cref="Advances"/>, which an accented letter shares with the
    /// one it is as wide as; below zero for a character that has none.
    /// </summary>
    private (int Design, int At)? Find(int codePoint)
    {
        int at = codePoint - FirstCharacter;
        if (at < 0 || at >= Advances.Length)
        {
            if (Signs?.Of(codePoint) is not SignAdvance sign || sign.Design == 0)
            {
                return null;
            }

            if (sign.Like is not int letter)
            {
                return (sign.Design, -1);
            }

            at = letter - FirstCharacter;
        }

        return (Advances[at], at);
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
        (int ascent, int descent, int leading) = HeightsPx(em);
        if (sizePt <= SmallestRegularSizePt)
        {
            // A font this small is not measured but given a line: 7, 9 and 11 pixels for 1, 2 and 3 pt.
            return new ExcelLine(5 + Round(2.0 * sizePt), Math.Min(descent, 5));
        }

        int extra = Math.Max(0, Math.Max(ascent - em + (leading / 2), (leading - 1) / 2));
        return new ExcelLine(em + descent + (2 * extra) + 1, descent + extra);
    }

    /// <summary>One line of this font on the display that holds raised, lowered or underlined text.</summary>
    /// <param name="sizePt">The font size in points.</param>
    /// <param name="raised">Whether the text stands above the line or below it, two thirds as large.</param>
    /// <param name="underline">Its underline: an accounting one needs room below the text, and no other does.</param>
    /// <returns>The line: raised text makes it higher, lowered and underlined text deeper.</returns>
    /// <remarks>
    /// Excel's own numbers, to the pixel, in 20 fonts of four styles at 26 sizes, and in 14 fonts at every size up to 50 pt.
    /// </remarks>
    internal ExcelLine Line(double sizePt, VertAlignKind raised, UnderlineKind underline)
    {
        ExcelLine line = Line(sizePt);
        int em = EmPx(sizePt, PrintedGrid.DisplayDpi);
        int below = underline switch
        {
            UnderlineKind.SingleAccounting => Measured(Marks.Single, sizePt) ?? RuleOf(em, Round(Descent * em), twice: false).RoomPx,
            UnderlineKind.DoubleAccounting => Measured(Marks.Double, sizePt) ?? RuleOf(em, Round(Descent * em), twice: true).RoomPx,
            _ => 0,
        };
        int above = 0;
        if (raised == VertAlignKind.Superscript)
        {
            // With such an underline Excel raises the text as though its font were higher by the room of the line.
            above = below > 0 ? RaisedPx(em, below) : Measured(Marks.Raised, sizePt) ?? RaisedPx(em);
        }
        else if (raised == VertAlignKind.Subscript && below == 0)
        {
            // As much above the line as below it. The underline of lowered text needs no more than that of other text.
            above = below = sizePt > SmallestRegularSizePt ? (Measured(Marks.Lowered, sizePt) ?? LoweredPx(em)) / 2 : 0;
        }

        return new ExcelLine(line.HeightPx + above + below, line.DescentPx + below);
    }

    /// <summary>What an accounting underline adds below a printed line, in printer pixels.</summary>
    /// <param name="sizePt">The font size in points.</param>
    /// <param name="underline">The underline.</param>
    /// <returns>The pixels; 0 for every other underline.</returns>
    internal int PrintedUnderlinePx(double sizePt, UnderlineKind underline) =>
        underline is UnderlineKind.SingleAccounting or UnderlineKind.DoubleAccounting ? PrintedRule(sizePt, underline).RoomPx : 0;

    /// <summary>The accounting underline of a printed line, in printer pixels.</summary>
    /// <param name="sizePt">The font size in points.</param>
    /// <param name="underline">The underline, one of the two accounting ones.</param>
    /// <returns>
    /// Where it lies and what it needs: of 162 in nine fonts at 8 to 36 pt, 144 within a pixel of Excel's. The furthest, in
    /// Courier New and Times New Roman at 18 and 24 pt, are five away.
    /// </returns>
    internal AccountingRule PrintedRule(double sizePt, UnderlineKind underline) => RuleOf(
        EmPx(sizePt, PrintedGrid.PrinterDpi),
        PrintedLinePx(sizePt) - PrintedUpPx(sizePt) - PrintedOverhangPx(sizePt) - (PrintedPaddingPx / 2),
        underline == UnderlineKind.DoubleAccounting);

    private static int SmallEmPx(int em) => Round(2.0 * em / 3.0);

    // How far letters of two thirds that stand half an em up reach above those of the line.
    private int RaisedPx(int em, int underline = 0) =>
        Math.Max(0, ((em + underline) / 2) + Round(Ascent * SmallEmPx(em + underline)) - Round(Ascent * em));

    // Twice how far those that stand a fifth of an em down reach below it.
    private int LoweredPx(int em)
    {
        int over = Math.Max(0, Round(Ascent * em) - em + (Round(Leading * em) / 2));
        return 2 * Math.Max(0, (em / 5) + Round(Descent * SmallEmPx(em)) - Round(Descent * em) - over);
    }

    // One or two lines below the text begin where the letters of the font end. They are as thick as its underline, or share
    // the depth of the letters where that underline lies close to the end of them.
    private AccountingRule RuleOf(int em, int descent, bool twice)
    {
        int thick = Math.Max(1, Round(Marks.Thickness * em));
        int place = Round(Marks.Place * em);
        int free = descent - place;
        int below = thick + ((place + thick + 1) / 2);
        int share = Math.Max(1, descent / 4);
        return below > 3 * thick && (!twice || free >= thick) ? new AccountingRule(descent, thick, below - thick - 1, below)
            : twice && free < 3 * thick ? new AccountingRule(descent, share, 2 * share, 3 * share)
            : new AccountingRule(descent, thick, 2 * thick, free < thick ? 3 * share : 3 * thick);
    }

    private static int? Measured(ImmutableArray<int> readings, double sizePt)
    {
        int at = readings.IsEmpty ? -1 : IndexOf(ExcelFonts.LineSizes, sizePt);
        return at >= 0 ? readings[at] : null;
    }

    /// <summary>How far a printed line of this font reaches above its baseline, in whole printer pixels.</summary>
    /// <param name="sizePt">The font size in points.</param>
    /// <returns>The ascent and the leading, as far as <see cref="PrintedLinePx"/> has room for them.</returns>
    internal int PrintedAscentPx(double sizePt) => PrintedUpPx(sizePt) - (PrintedPaddingPx / 2);

    /// <summary>The height of an empty printed row of this font, in whole printer pixels.</summary>
    /// <param name="sizePt">The font size in points.</param>
    /// <returns>The height; more than <see cref="PrintedPaddingPx"/>.</returns>
    /// <remarks>
    /// Ascent, descent and leading, but not more than the em and the descent, and two pixels more than the em at the least.
    /// A font that stands higher than its em with half of its leading (Segoe UI, Yu Gothic) gets what is over twice, above and
    /// below. Excel's own row in every font that was asked (FS-03 §3.2).
    /// </remarks>
    internal int PrintedLinePx(double sizePt)
    {
        int em = EmPx(sizePt, PrintedGrid.PrinterDpi);
        (int ascent, int descent, int leading) = HeightsPx(em);
        int over = PrintedOverhangPx(sizePt);
        return PrintedPaddingPx + (over > 0
            ? em + descent + (2 * over)
            : Math.Min(Math.Max(ascent + descent + leading, em + 2), em + descent));
    }

    /// <summary>The advance of a character of <see cref="Advances"/> in 1/2048 em.</summary>
    /// <param name="codePoint">A character of ASCII; <see cref="Advances"/> must not be empty.</param>
    /// <returns>The advance.</returns>
    internal int DesignAdvance(int codePoint) => Advances[codePoint - FirstCharacter];

    /// <summary>How much of <see cref="PrintedLinePx"/> lies above the baseline.</summary>
    /// <param name="sizePt">The font size in points.</param>
    /// <returns>
    /// Half of the padding, the ascent and the leading, less half of what the printed line falls short of the font's own
    /// numbers; of a font that reaches its em with half of its leading (Yu Gothic, Seaford) that half alone.
    /// </returns>
    internal int PrintedUpPx(double sizePt)
    {
        int em = EmPx(sizePt, PrintedGrid.PrinterDpi);
        (int ascent, int descent, int leading) = HeightsPx(em);
        int up = ascent + (PrintedPaddingPx / 2);
        return ascent + (leading / 2) >= em
            ? up + (leading / 2)
            : up + leading - (int)Math.Ceiling((ascent + descent + leading + PrintedPaddingPx - PrintedLinePx(sizePt)) / 2.0);
    }

    /// <summary>What a line gets above and below its text because the font stands higher than its em with half of its leading (Segoe UI).</summary>
    /// <param name="sizePt">The font size in points.</param>
    /// <returns>The printer pixels; 0 for most fonts.</returns>
    internal int PrintedOverhangPx(double sizePt)
    {
        int em = EmPx(sizePt, PrintedGrid.PrinterDpi);
        (int ascent, _, int leading) = HeightsPx(em);
        return Math.Max(0, ascent - em + (leading / 2));
    }

    // As Windows gives them for an em in whole pixels: what Excel's lines are made of, on the display and on the printer.
    private (int Ascent, int Descent, int Leading) HeightsPx(int em)
    {
        (int ascent, int descent, int leading) = Heights?.OffPx(em) ?? default;
        return (Round(Ascent * em) + ascent, Round(Descent * em) + descent, Round(Leading * em) + leading);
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

/// <summary>The underline of a font, and what marked text adds to one of its lines (FS-03 §3.2).</summary>
/// <param name="Place">How far the underline lies below the baseline, in ems.</param>
/// <param name="Thickness">How thick it is, in ems.</param>
/// <param name="Raised">What raised text adds, in display pixels, by <see cref="ExcelFonts.LineSizes"/>; empty when the rule is exact.</param>
/// <param name="Lowered">The same of lowered text.</param>
/// <param name="Single">The same of one accounting underline.</param>
/// <param name="Double">The same of two.</param>
internal sealed record FontMarks(
    double Place,
    double Thickness,
    ImmutableArray<int> Raised,
    ImmutableArray<int> Lowered,
    ImmutableArray<int> Single,
    ImmutableArray<int> Double)
{
    /// <summary>The underline of a font that states none: Arial's.</summary>
    internal static FontMarks Usual { get; } = new(217 / ExcelFonts.DesignUnits, 150 / ExcelFonts.DesignUnits, [], [], [], []);
}

/// <summary>The accounting underline of a font, in the pixels of the device it was asked for.</summary>
/// <param name="TopPx">How far its upper edge lies below the baseline.</param>
/// <param name="HeightPx">How high the line is, and each of two.</param>
/// <param name="StepPx">How far below the first of two the second begins.</param>
/// <param name="RoomPx">What it adds to the height of a line of text, all of it below.</param>
internal readonly record struct AccountingRule(int TopPx, int HeightPx, int StepPx, int RoomPx);

/// <summary>One line of text as Excel measures it on the display.</summary>
/// <param name="HeightPx">The line's whole height, in display pixels.</param>
/// <param name="DescentPx">The part of it below the baseline.</param>
internal readonly record struct ExcelLine(int HeightPx, int DescentPx)
{
    /// <summary>The line that holds both: as far above the baseline as one of them reaches, and as far below it as one does.</summary>
    /// <param name="other">Another text of the line.</param>
    /// <returns>The line; higher than either where one reaches up and the other down (measured, 705 pairs of fonts and marks).</returns>
    internal ExcelLine With(ExcelLine other)
    {
        int descent = Math.Max(DescentPx, other.DescentPx);
        return new ExcelLine(Math.Max(HeightPx - DescentPx, other.HeightPx - other.DescentPx) + descent, descent);
    }
}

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
        FontMetrics drawn = FontMeasurement.ReadMetrics(face);
        return new ExcelFont(own.MaxDigitAdvance, own.Ascent, own.Descent, own.ExternalLeading, [], [], [], [], NoText, [], Printer: null)
        {
            Marks = new FontMarks(Math.Abs(drawn.UnderlinePos), drawn.UnderlineThickness, [], [], [], []),
        };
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
        Dictionary<Style, ExcelFont> fonts = [];
        Dictionary<Style, Dictionary<double, string>> text = [];
        Dictionary<string, string> aliases = new(StringComparer.OrdinalIgnoreCase);
        ImmutableArray<int> signs = [];
        Dictionary<int, int> like = [];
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
            else if (line.StartsWith("printer;", StringComparison.Ordinal))
            {
                // The last part may hold a semicolon: it is a character too.
                string[] cells = line.Split(';', 5);
                Style style = StyleOf(cells[1], cells[2]);
                fonts[style] = fonts[style] with { Printer = new PrinterAdvances(Whole(cells[3]), cells[4]) };
            }
            else if (line.StartsWith("characters ", StringComparison.Ordinal))
            {
                signs = SignAdvances.Characters(line["characters ".Length..]);
            }
            else
            {
                string[] cells = line.Split(';');
                if (cells[0] == "like")
                {
                    foreach (string letter in cells[2].Split(' '))
                    {
                        like.Add(SignAdvances.CodePoint(letter), SignAdvances.CodePoint(cells[1]));
                    }

                    continue;
                }

                if (cells[0] == "marks")
                {
                    FontMarks marks = new(
                        Whole(cells[3]) / DesignUnits,
                        Whole(cells[4]) / DesignUnits,
                        Pixels(cells[5], lineSizes.Length),
                        Pixels(cells[6], lineSizes.Length),
                        Pixels(cells[7], lineSizes.Length),
                        Pixels(cells[8], lineSizes.Length));
                    foreach (string slope in cells[2].Split(' '))
                    {
                        Style style = StyleOf(cells[1], slope);
                        fonts[style] = fonts[style] with { Marks = marks };
                    }

                    continue;
                }

                if (cells[0] == "heights")
                {
                    FontHeights heights = new(cells[3], cells[4], cells[5]);
                    foreach (string slope in cells[2].Split(' '))
                    {
                        Style style = StyleOf(cells[1], slope);
                        fonts[style] = fonts[style] with { Heights = heights };
                    }

                    continue;
                }

                if (cells[0] == "signs")
                {
                    SignAdvances own = new(signs, like, cells[3], cells[4]);
                    foreach (string slope in cells[2].Split(' '))
                    {
                        Style style = StyleOf(cells[1], slope);
                        fonts[style] = fonts[style] with { Signs = own };
                    }

                    continue;
                }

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
                    Pixels(cells[8], lineSizes.Length),
                    Pixels(cells[9], lineSizes.Length),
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

        return new Data(fonts.ToFrozenDictionary(), aliases.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase), lineSizes);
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
        ImmutableArray<double> LineSizes);
}
