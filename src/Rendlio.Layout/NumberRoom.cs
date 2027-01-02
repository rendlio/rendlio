using System.Text;
using Rendlio.NumberFormats;

namespace Rendlio.Layout;

/// <summary>
/// FS-03 §8.1: the room a column leaves a number, or its row a turned one, and whether the number fits it or
/// prints as <c>####</c>.
/// </summary>
/// <remarks>
/// <para>
/// Excel decides on the printer, in whole pixels: the column without a margin that follows the cell's own
/// font, against the advance of each character there (<see cref="ExcelFont.PrintedAdvancePx"/>), and the indent.
/// Read off numbers in columns one display pixel apart, in seven fonts: at full size not one of 9,000 falls on
/// the other side, and on pages of 79, 66, 45 and 25 % 89 of 31,920 do, all in Calibri 11 at 66 %.
/// </para>
/// <para>
/// An italic number needs more, for the overhang of its last character. Excel's share of the em differs a little by
/// font, from 0.17 to 0.21 in seven of them; one share for all puts the edge within two printer pixels.
/// </para>
/// </remarks>
/// <param name="Font">The cell's font as Excel measures it.</param>
/// <param name="SizePt">Its size on paper: the font's, times the page's scale.</param>
/// <param name="Scale">The page's scale.</param>
/// <param name="WidthPx">What a number may take, in printer pixels; negative for a column narrower than the margin.</param>
/// <param name="OverhangPx">What the margin holds for italic text.</param>
internal readonly record struct NumberRoom(ExcelFont Font, double SizePt, double Scale, int WidthPx, int OverhangPx)
{
    private const double OverhangShareOfEm = 0.188;

    /// <summary>
    /// How far right of the middle of its column a row of hashes stands: 4 printer pixels, less half of the overhang.
    /// </summary>
    internal double HashShiftPt => (4 - (OverhangPx / 2.0)) * PrintedGrid.PrinterPixelPt / Scale;

    /// <summary>The room of one cell.</summary>
    /// <param name="font">The cell's font as Excel measures it.</param>
    /// <param name="italic">Whether the cell's font is italic.</param>
    /// <param name="sizePt">The size the workbook states.</param>
    /// <param name="cellWidthPt">The width of the cell or of the merged range.</param>
    /// <param name="scale">The page's scale.</param>
    /// <returns>The room.</returns>
    internal static NumberRoom Of(ExcelFont font, bool italic, double sizePt, double cellWidthPt, double scale)
    {
        ArgumentNullException.ThrowIfNull(font);

        double printed = sizePt * scale;
        int margin = 2 * CellMargins.SidePx(font, printed);
        int overhang = italic ? ItalicOverhangPx(ExcelFont.EmPx(printed, PrintedGrid.PrinterDpi)) : 0;
        return new NumberRoom(font, printed, scale, Pixels(cellWidthPt * scale) - margin - overhang, overhang);
    }

    /// <summary>What an italic value leaves free for the overhang of its last letter, in printer pixels.</summary>
    /// <param name="emPx">The em on paper, in printer pixels.</param>
    /// <returns>The pixels.</returns>
    internal static int ItalicOverhangPx(double emPx) => (int)(OverhangShareOfEm * emPx);

    /// <summary>The room of a turned cell: the height of its row, along the text.</summary>
    /// <param name="font">The cell's font as Excel measures it.</param>
    /// <param name="italic">Whether the cell's font is italic.</param>
    /// <param name="sizePt">The size the workbook states.</param>
    /// <param name="cellHeightPt">The height of the row or of the merged range.</param>
    /// <param name="degrees">The angle, from -90 to 90 and not 0.</param>
    /// <param name="scale">The page's scale.</param>
    /// <returns>The room.</returns>
    /// <remarks>
    /// Standing upright the number leaves the margins of a column. At any other angle there are none, and the height of
    /// an empty row of the font is what the slant takes away. Read off numbers of seven digits at 30, 45, 60 and 90
    /// degrees, both ways, in 40 rows from 12 to 70 points: each of the 240 prints as Excel has it, the count of the
    /// hashes too.
    /// </remarks>
    internal static NumberRoom OfTurned(ExcelFont font, bool italic, double sizePt, double cellHeightPt, int degrees, double scale)
    {
        if (Math.Abs(degrees) == 90)
        {
            return Of(font, italic, sizePt, cellHeightPt, scale);
        }

        double printed = sizePt * scale;
        double line = font.PrintedLinePx(printed) * DegreeTrig.Cos(degrees);
        return new NumberRoom(font, printed, scale, (int)Math.Floor((Pixels(cellHeightPt * scale) - line) / Math.Abs(DegreeTrig.Sin(degrees))), 0);
    }

    /// <summary>The room of a turned cell that is centred across columns: the width of the columns, and not the height of its row.</summary>
    /// <param name="font">The cell's font as Excel measures it.</param>
    /// <param name="italic">Whether the cell's font is italic.</param>
    /// <param name="sizePt">The size the workbook states.</param>
    /// <param name="widthPt">The width of the columns.</param>
    /// <param name="degrees">The angle, from -90 to 90 and not 0.</param>
    /// <param name="scale">The page's scale.</param>
    /// <returns>The room.</returns>
    /// <remarks>Read off six values at six angles in five rows from 10 to 35 points, over four widths, with and without an indent.</remarks>
    internal static NumberRoom OfTurnedAcross(ExcelFont font, bool italic, double sizePt, double widthPt, int degrees, double scale) =>
        Math.Abs(degrees) == DegreeTrig.QuarterTurnDegrees
            ? Of(font, italic, sizePt, widthPt, scale)
            : new NumberRoom(font, sizePt * scale, scale, Pixels(widthPt * scale), 0);

    /// <summary>Whether a display fits; a fill in it takes no room.</summary>
    /// <param name="display">The display, on one line: a line feed in it is nothing.</param>
    /// <param name="indentPt">§8.4's indent, zero where the alignment has none.</param>
    /// <param name="advancePt">The advance of a character the table does not hold, at the size the workbook states.</param>
    /// <returns><see langword="true"/> when the number prints as it is.</returns>
    internal bool Holds(IReadOnlyList<OutSegment> display, double indentPt, Func<Rune, double> advancePt) =>
        TakenPx(display, indentPt, advancePt) <= WidthPx && !FormatResult.IsTooLong(display);

    /// <summary>How often a format repeats its fill character in the room (FS-02 §17).</summary>
    /// <param name="display">The display, a number or a text.</param>
    /// <param name="indentPt">§8.4's indent, zero where the alignment has none.</param>
    /// <param name="advancePt">As for <see cref="Holds"/>.</param>
    /// <returns>The count; <see langword="null"/> for a display without a fill, and for a fill without a width.</returns>
    /// <remarks>
    /// The room is a number's, four pixels more than what stands between the margins of a text: a last copy may push
    /// what stands before the fill or behind it that far together (measured in 16 widths, four fills).
    /// </remarks>
    internal int? Copies(IReadOnlyList<OutSegment> display, double indentPt, Func<Rune, double> advancePt)
    {
        ArgumentNullException.ThrowIfNull(display);

        int one = display.OfType<OutFill>().FirstOrDefault() is OutFill fill ? AdvancePx(Sign(fill.Ch), advancePt) : 0;
        return one <= 0 ? null : Math.Clamp((WidthPx - TakenPx(display, indentPt, advancePt)) / one, 0, FormatResult.LeftForFill(display));
    }

    private int TakenPx(IReadOnlyList<OutSegment> display, double indentPt, Func<Rune, double> advancePt)
    {
        ArgumentNullException.ThrowIfNull(display);

        int width = Pixels(indentPt * Scale);
        foreach (OutSegment segment in display)
        {
            switch (segment)
            {
                case OutText text:
                    foreach (Rune character in text.Text.EnumerateRunes())
                    {
                        width += character.Value == CellLines.HardBreak ? 0 : AdvancePx(character, advancePt);
                    }

                    break;

                case OutSkip skip:
                    width += AdvancePx(Sign(skip.Ch), advancePt);
                    break;

                default:
                    break;
            }
        }

        return width;
    }

    /// <summary>
    /// How many characters of a <c>General</c> number the room holds, each as wide as a digit. An indent does not
    /// count (measured).
    /// </summary>
    /// <param name="beside">What stands beside them, as wide as it is: a minus, and what the format writes.</param>
    /// <param name="advancePt">As for <see cref="Holds"/>.</param>
    /// <returns>The count; 0 for a column that holds none, and less where what stands beside them alone is too wide.</returns>
    /// <remarks>
    /// An indent is not taken off: Excel shortens the number as though there were none, and what comes out then has to
    /// fit with it (measured).
    /// </remarks>
    internal int Characters(IReadOnlyList<OutSegment> beside, Func<Rune, double> advancePt) =>
        (WidthPx - TakenPx(beside, 0.0, advancePt)) / Math.Max(1, Font.PrintedDigitPx(SizePt));

    /// <summary>What stands in the cell instead of a number that does not fit (FS-02 §17 rule 4).</summary>
    /// <param name="display">
    /// The number. Where its display has a skip (<c>_-</c>), Excel leaves the <c>#</c> of that place out: the third
    /// character is a skip, the third <c>#</c> is missing (measured; a fill has no place).
    /// </param>
    /// <param name="atLeastOne">
    /// Whether the cell shows a <c>#</c> also where no whole one fits: <see cref="CellDisplay.ShowsAtLeastOne"/>.
    /// </param>
    /// <param name="advancePt">As for <see cref="Holds"/>.</param>
    /// <param name="wrappedIndentPt">
    /// The indent of a cell that wraps, else zero. There Excel divides the hashes the column holds without the indent
    /// into lines that keep the indent free on both sides (measured: 1,344 cells, two fonts, one to three units).
    /// </param>
    /// <returns>The hashes, or nothing.</returns>
    internal IReadOnlyList<OutSegment> Hashes(
        IReadOnlyList<OutSegment> display, bool atLeastOne, Func<Rune, double> advancePt, double wrappedIndentPt = 0.0)
    {
        ArgumentNullException.ThrowIfNull(display);

        int hash = Math.Max(1, AdvancePx(new Rune('#'), advancePt));
        if (!atLeastOne && WidthPx < hash)
        {
            return [];
        }

        IReadOnlyList<OutSegment> hashes = SegmentFillResolver.HashFill(WidthPx, _ => hash);
        if (wrappedIndentPt > 0.0 && hashes is [OutText { Text: string all }])
        {
            int line = Math.Max(1, (WidthPx - (2 * Pixels(wrappedIndentPt * Scale))) / hash);
            return [new OutText(string.Join((char)CellLines.HardBreak, all.Chunk(line).Select(static part => new string(part))))];
        }

        if (hashes is not [OutText { Text.Length: int count }] || !display.Any(static segment => segment is OutSkip))
        {
            return hashes;
        }

        List<OutSegment> shown = [];
        int place = 0;
        foreach (OutSegment segment in display)
        {
            int next = Math.Min(count, place + (segment switch { OutText text => text.Text.Length, OutSkip => 1, _ => 0 }));
            if (next > place)
            {
                shown.Add(segment is OutSkip ? new OutSkip('#') : new OutText(new string('#', next - place)));
            }

            place = next;
        }

        if (place < count)
        {
            shown.Add(new OutText(new string('#', count - place)));
        }

        return shown;
    }

    private static Rune Sign(char character) => Rune.IsValid(character) ? new Rune(character) : Rune.ReplacementChar;

    private int AdvancePx(Rune character, Func<Rune, double> advancePt) =>
        Font.PrintedAdvancePx(character.Value, SizePt) ?? Pixels(advancePt(character) * Scale);

    internal static int Pixels(double lengthPt) =>
        (int)Math.Clamp(Math.Floor((lengthPt * PrintedGrid.PrinterDpi / 72.0) + 0.5), int.MinValue / 2, int.MaxValue / 2);
}
