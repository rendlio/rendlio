using Rendlio.Ir;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Layout;

/// <summary>One text of a slicer or a timeline, in points of its sheet.</summary>
/// <param name="Text">The text.</param>
/// <param name="Font">Its font.</param>
/// <param name="X">Where it begins, or where it ends when it <paramref name="EndsThere"/>.</param>
/// <param name="Baseline">The baseline.</param>
/// <param name="Clip">What it is cut at, or <see langword="null"/> when it lies inside.</param>
/// <param name="EndsThere">Whether <paramref name="X"/> is its right end.</param>
internal sealed record SlicerText(
    string Text,
    CellFont Font,
    double X,
    double Baseline,
    IrRect? Clip = null,
    bool EndsThere = false);

/// <summary>Cuts and shapes the texts of slicers and timelines (FS-03 §14.2).</summary>
/// <param name="shaper">The conversion's shaper.</param>
/// <param name="fonts">The conversion's cell fonts.</param>
/// <param name="decorator">Draws the lines under and through a text.</param>
internal sealed class SlicerTexts(TextShaper shaper, CellFonts fonts, TextDecorator decorator)
{
    /// <summary>What Excel puts behind a text it cuts.</summary>
    private const string Dots = "...";

    /// <summary>
    /// The most characters of a text that are looked at. No button is wide enough for the next one, and a file can name
    /// its longest text as often as it likes.
    /// </summary>
    internal const int MostCharacters = 2048;

    private readonly ExcelTextWidths _widths = new(fonts, shaper);

    /// <summary>How high and how deep a font reaches, in points, as Excel counts it.</summary>
    /// <param name="font">The font.</param>
    /// <param name="where">The frame, for the font resolution.</param>
    /// <returns>The ascent and the descent.</returns>
    internal (double Ascent, double Descent) Reach(CellFont font, ReportLocation where)
    {
        ExcelFont named = fonts.ExcelOf(fonts.Resolve(font.Key, where));
        return (named.Ascent * font.SizePt, named.Descent * font.SizePt);
    }

    /// <summary>How high a line of a font is, in points, as the font states it.</summary>
    /// <param name="font">The font.</param>
    /// <param name="where">The frame, for the font resolution.</param>
    /// <returns>The ascent, the descent and the leading.</returns>
    internal double LinePt(CellFont font, ReportLocation where)
    {
        ExcelFont named = fonts.ExcelOf(fonts.Resolve(font.Key, where));
        return (named.Ascent + named.Descent + named.Leading) * font.SizePt;
    }

    /// <summary>The baseline of a text that stands in the middle of a band.</summary>
    /// <param name="font">The font.</param>
    /// <param name="middle">The middle of the band.</param>
    /// <param name="where">The frame, for the font resolution.</param>
    /// <returns>The baseline.</returns>
    internal double Centred(CellFont font, double middle, ReportLocation where)
    {
        (double ascent, double descent) = Reach(font, where);
        return middle + ((ascent - descent) / 2.0);
    }

    /// <summary>
    /// The text as Excel writes it into a room: in one line, and with three dots in the place of what does not fit. A
    /// room too narrow for the dots gets as many of them as it holds.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="font">Its font.</param>
    /// <param name="roomPt">How wide the room is.</param>
    /// <param name="where">The frame, for the font resolution.</param>
    /// <returns>The text, or what is left of it.</returns>
    internal string Fitted(string text, CellFont font, double roomPt, ReportLocation where)
    {
        string line = OneLine(text);
        if (line.Length > MostCharacters)
        {
            line = line[..Whole(line, MostCharacters)];
        }

        if (Fits(line))
        {
            return line;
        }

        for (int dots = Dots.Length - 1; !Fits(Dots); dots--)
        {
            if (dots == 0 || Fits(Dots[..dots]))
            {
                return Dots[..dots];
            }
        }

        (int fits, int most) = (0, line.Length);
        while (fits < most)
        {
            int middle = fits + ((most - fits + 1) / 2);
            (fits, most) = Fits(line[..Whole(line, middle)] + Dots) ? (middle, most) : (fits, middle - 1);
        }

        return line[..Whole(line, fits)] + Dots;

        bool Fits(string part) => WidthPt(part, font, where) <= roomPt;
    }

    /// <summary>
    /// The text as Excel writes it into a room of a timeline: cut behind a word, with one character for the dots in the
    /// place of the blank, and within a word only when there is no room for the first.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="font">Its font.</param>
    /// <param name="roomPt">How wide the room is.</param>
    /// <param name="where">The frame, for the font resolution.</param>
    /// <returns>The text, what is left of it, or nothing.</returns>
    internal string FittedWords(string text, CellFont font, double roomPt, ReportLocation where)
    {
        const string dots = "…";
        string line = text.Length > MostCharacters ? text[..Whole(text, MostCharacters)] : text;
        if (WidthPt(line, font, where) <= roomPt)
        {
            return line;
        }

        int words = 0;
        int characters = 0;
        char last = ' ';
        double blanks = 0.0;
        double width = WidthPt(dots, font, where);
        for (int end = Next(0); end < line.Length; end = Next(end))
        {
            double own = WidthPt(line[characters..end], font, where);
            width += own;
            blanks = line[end - 1] == ' ' ? blanks + own : 0.0;
            if (width - blanks > roomPt)
            {
                break;
            }

            // Behind a hyphen, or behind the blanks after a word; not behind blanks after a hyphen.
            char before = line[end - 1];
            bool behindWord = before == ' ' && line[end] != ' ' && last != '-';
            words = behindWord || before == '-' ? end : words;
            last = before == ' ' ? last : before;
            characters = end;
        }

        return words > 0 ? line[..words].TrimEnd(' ') + dots : characters > 0 ? line[..characters] + dots : string.Empty;

        int Next(int at) => at + (at + 1 < line.Length && char.IsSurrogatePair(line, at) ? 2 : 1);
    }

    /// <summary>How wide Excel counts a text.</summary>
    /// <param name="text">The text.</param>
    /// <param name="font">Its font.</param>
    /// <param name="where">The frame, for the font resolution.</param>
    /// <returns>The width in points.</returns>
    internal double WidthPt(string text, CellFont font, ReportLocation where) =>
        _widths.PrintedPx(CellFonts.Run(text, font, colorOverride: null, props: null), where) * BorderStroke.PrinterPixelPt;

    /// <summary>How wide a text is by the font's own advances, rounded on no device.</summary>
    /// <param name="text">The text, of printable ASCII.</param>
    /// <param name="font">Its font.</param>
    /// <param name="where">The frame, for the font resolution.</param>
    /// <returns>The width in points.</returns>
    internal double DesignWidthPt(string text, CellFont font, ReportLocation where) =>
        _widths.Ems(text, font.Key, where) * font.SizePt;

    /// <summary>Shapes the texts of one frame, all of them together: what is said of its glyphs is said once.</summary>
    /// <param name="texts">The texts.</param>
    /// <param name="where">The frame.</param>
    /// <returns>The ops of each text, in points of the sheet.</returns>
    internal IReadOnlyList<IReadOnlyList<IrOp>> Shape(IReadOnlyList<SlicerText> texts, ReportLocation where)
    {
        if (texts.Count == 0)
        {
            return [];
        }

        IReadOnlyList<ShapedLine> lines = shaper.ShapeCell(
            [.. texts.Select(static text => (IReadOnlyList<StyledRun>)
                [CellFonts.Run(text.Text, text.Font, colorOverride: null, props: null)])],
            where).Lines;
        IReadOnlyList<IReadOnlyList<IrOp>> painted = decorator.DecorateCell(
            [.. lines.Select((line, at) => new DecoratedSegment(
                line, [CellFonts.Decoration(texts[at].Font, props: null)]))],
            where);

        List<IReadOnlyList<IrOp>> shaped = new(texts.Count);
        for (int at = 0; at < texts.Count; at++)
        {
            SlicerText text = texts[at];
            double x = text.EndsThere ? text.X - lines[at].AdvancePt : text.X;
            List<IrOp> ops = [.. painted[at].Select(op => ContentGeometry.Translate(op, x, text.Baseline))];
            if (text.Clip is IrRect clip && ops.Count > 0)
            {
                ops = [new IrSaveOp(), new IrClipRectOp(clip), .. ops, new IrRestoreOp()];
            }

            shaped.Add(ops);
        }

        return shaped;
    }

    /// <summary>A text without its line breaks, for which Excel leaves no room.</summary>
    private static string OneLine(string text) => text.AsSpan().ContainsAny('\r', '\n')
        ? string.Concat(text.Split('\r', '\n'))
        : text;

    /// <summary>A length that parts no pair of surrogates.</summary>
    private static int Whole(string text, int length) =>
        length > 0 && length < text.Length && char.IsHighSurrogate(text[length - 1]) ? length - 1 : length;
}
