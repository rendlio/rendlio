using System.Globalization;
using Rendlio.Model;
using Rendlio.Text;

namespace Rendlio.Layout;

/// <summary>One run's whole style at 100 %: what FS-06 §6 shapes with and what §8 decorates with.</summary>
internal sealed record HeaderFooterRunStyle(
    FontKey Key,
    double SizePt,
    uint Rgba,
    VertAlignKind VertAlign,
    UnderlineKind Underline,
    bool Strike);

/// <summary>A picture in a line: its size in printer pixels at 100 %, and what is drawn there.</summary>
/// <param name="WidthPx">The width it takes in the line, before its neighbours' gaps.</param>
/// <param name="HeightPx">Its height.</param>
/// <param name="OpensSection">Whether nothing stands before it in its section.</param>
/// <param name="Plan">What is drawn, or <see langword="null"/> when its room stays empty.</param>
internal sealed record HeaderFooterInlinePicture(double WidthPx, double HeightPx, bool OpensSection, PictureFramePlan? Plan);

/// <summary>One piece of a line: a text in one style, or a picture.</summary>
/// <param name="Text">The text; empty for a picture, and only for one.</param>
/// <param name="Style">Its style; for a picture, the one in force where it stands.</param>
/// <param name="Picture">The picture, or <see langword="null"/>.</param>
internal sealed record HeaderFooterPiece(string Text, HeaderFooterRunStyle Style, HeaderFooterInlinePicture? Picture = null);

/// <summary>One line of one section before shaping.</summary>
/// <param name="styleAtStart">The style in force where it begins, which is what an empty line is as high as.</param>
internal sealed class HeaderFooterLine(HeaderFooterRunStyle styleAtStart)
{
    /// <summary>The gap between a picture and a text beside it, in ems of the text; Excel's own.</summary>
    private const double PictureGapEms = 0.13;

    /// <summary>The style in force where the line begins.</summary>
    internal HeaderFooterRunStyle StyleAtStart { get; } = styleAtStart;

    /// <summary>The style of the line break the string ends the line with, or <see langword="null"/> when none does.</summary>
    internal HeaderFooterRunStyle? Break { get; set; }

    /// <summary>Whether the text goes on in the next line because this one is full.</summary>
    internal bool Wrapped { get; init; }

    /// <summary>The pieces, in order.</summary>
    internal List<HeaderFooterPiece> Pieces { get; } = [];

    /// <summary>Appends a text, to the last piece where that has the same style.</summary>
    internal void Append(string text, HeaderFooterRunStyle style)
    {
        if (Pieces is [.., { Picture: null } last] && last.Style == style)
        {
            Pieces[^1] = last with { Text = last.Text + text };
            return;
        }

        Pieces.Add(new HeaderFooterPiece(text, style));
    }

    /// <summary>The gaps on both sides of the picture at a place in the line, in printer pixels at 100 %.</summary>
    /// <param name="index">The place of the picture among the <see cref="Pieces"/>.</param>
    /// <returns>Their sum; nothing on a side where no text stands.</returns>
    internal double GapsPx(int index)
    {
        return Gap(index - 1) + Gap(index + 1);

        double Gap(int beside) =>
            beside >= 0 && beside < Pieces.Count && Pieces[beside] is { Picture: null } text
                ? PictureGapEms * ExcelFont.EmPx(text.Style.SizePt, PrintedGrid.PrinterDpi)
                : 0.0;
    }
}

/// <summary>FS-03 §11.4: where a line of a header or footer that is longer than its room divides.</summary>
/// <remarks>
/// Excel's own rule, read off its PDF export, and a simpler one than a cell's: a line divides after blanks
/// and after a hyphen, nowhere else, and a word longer than a whole line divides at any character. Blanks
/// that no longer fit take no room. A picture takes its width and the gaps beside it.
/// </remarks>
internal static class HeaderFooterLines
{
    private const string Blank = " ";
    private const string Hyphen = "-";

    /// <summary>How many characters pass between two looks at the clock.</summary>
    private const int CheckpointInterval = 1_000;

    /// <summary>Divides one line.</summary>
    /// <param name="line">The line, as the string ends it.</param>
    /// <param name="availablePx">Its room on the paper, in printer pixels.</param>
    /// <param name="scale">What the header is printed at, 1 for 100 %.</param>
    /// <param name="widthPx">The width of a text in a style on the paper, in printer pixels.</param>
    /// <param name="checkpoint">Called now and then in a long text.</param>
    /// <returns>The lines it is printed in; the line itself when it fits, or when there is no room at all.</returns>
    internal static IReadOnlyList<HeaderFooterLine> Divide(
        HeaderFooterLine line,
        double availablePx,
        double scale,
        Func<string, HeaderFooterRunStyle, int> widthPx,
        Action checkpoint)
    {
        if (availablePx <= 0.0 || line.Pieces.Select((piece, index) => Width(index, piece.Text)).Sum() <= availablePx)
        {
            return [line];
        }

        List<HeaderFooterLine> lines = [];
        Position start = default;
        Position word = default;
        Position? dropped = null;
        double used = 0.0;
        double beforeWord = 0.0;
        int seen = 0;

        for (int index = 0; index < line.Pieces.Count; index++)
        {
            HeaderFooterPiece piece = line.Pieces[index];
            int at = 0;
            do
            {
                if (++seen % CheckpointInterval == 0)
                {
                    checkpoint();
                }

                int length = piece.Picture is null ? StringInfo.GetNextTextElementLength(piece.Text, at) : 0;
                string element = piece.Text.Substring(at, length);
                double width = Width(index, element);
                var here = new Position(index, at);
                at += length;
                Position next = at < piece.Text.Length ? new Position(index, at) : new Position(index + 1, 0);

                if (element == Blank)
                {
                    if (dropped is null && used + width <= availablePx)
                    {
                        used += width;
                    }
                    else
                    {
                        dropped ??= here;
                    }

                    (word, beforeWord) = (next, used);
                    continue;
                }

                if (dropped is { } end)
                {
                    lines.Add(Slice(line, start, end, wrapped: true));
                    (start, word, dropped, used, beforeWord) = (here, here, null, 0.0, 0.0);
                }

                if (used + width > availablePx && word != start)
                {
                    lines.Add(Slice(line, start, word, wrapped: true));
                    (start, used, beforeWord) = (word, used - beforeWord, 0.0);
                }

                if (used + width > availablePx && here != start)
                {
                    lines.Add(Slice(line, start, here, wrapped: true));
                    (start, word, used, beforeWord) = (here, here, 0.0, 0.0);
                }

                used += width;
                if (element == Hyphen)
                {
                    (word, beforeWord) = (next, used);
                }
            }
            while (at < piece.Text.Length);
        }

        lines.Add(Slice(line, start, dropped ?? new Position(line.Pieces.Count, 0), wrapped: false));
        return lines;

        double Width(int index, string text) => line.Pieces[index] switch
        {
            { Picture: { } picture } => (picture.WidthPx + line.GapsPx(index)) * scale,
            var piece => widthPx(text, piece.Style),
        };
    }

    private static HeaderFooterLine Slice(HeaderFooterLine line, Position from, Position to, bool wrapped)
    {
        HeaderFooterRunStyle style = from.Piece < line.Pieces.Count ? line.Pieces[from.Piece].Style : line.StyleAtStart;
        var slice = new HeaderFooterLine(style) { Wrapped = wrapped, Break = wrapped ? null : line.Break };
        for (int index = from.Piece; index < line.Pieces.Count && index <= to.Piece; index++)
        {
            HeaderFooterPiece piece = line.Pieces[index];
            int first = index == from.Piece ? from.At : 0;
            int end = index == to.Piece ? to.At : piece.Text.Length;
            if (piece.Picture is not null && index < to.Piece)
            {
                slice.Pieces.Add(piece);
            }
            else if (first < end)
            {
                slice.Pieces.Add(piece with { Text = piece.Text[first..end] });
            }
        }

        return slice;
    }

    /// <summary>A place in a line: a piece, and a character of its text.</summary>
    private readonly record struct Position(int Piece, int At);
}
