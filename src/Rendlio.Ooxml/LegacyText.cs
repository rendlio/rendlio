using System.Globalization;
using System.Text;
using System.Xml;
using Rendlio.Model;

namespace Rendlio.Ooxml;

/// <summary>Reads the <c>v:textbox</c> of a form control, whose text is written as HTML (FS-01 §4.14).</summary>
/// <remarks>
/// Excel prints this text only where the drawing part has no shape that stands for the control: in a workbook of
/// Excel 2007, or of a program that writes the legacy drawing alone.
/// </remarks>
internal static class LegacyText
{
    /// <summary>A twentieth of a point, in which this kind of HTML states its sizes, in hundredths.</summary>
    private const int TwipHundredths = 5;

    /// <summary>The smallest and the largest size of a font, in twentieths of a point.</summary>
    private const int SmallestTwips = 20;
    private const int LargestTwips = 8_180;

    /// <summary>What Excel gives the words of a control when nothing else is stated.</summary>
    private static readonly TextRunProperties Plain = new(
        SizeHundredths: 800,
        Bold: false,
        Italic: false,
        Underline: null,
        Strike: null,
        Baseline: null,
        ShapeColor.Of(Rgba.Black),
        Typeface: "Segoe UI",
        TypefaceScheme: null);

    /// <summary>Reads one text, leaving the reader on its end tag.</summary>
    /// <param name="reader">The reader, on the element.</param>
    /// <param name="colour">Reads a colour as VML writes one.</param>
    /// <returns>The paragraphs, one for every <c>div</c> with a text in it.</returns>
    internal static IReadOnlyList<TextParagraph> Read(XmlReader reader, Func<string, Rgba?> colour)
    {
        var text = new Reading(TextCap.Of(reader));
        if (reader.IsEmptyElement)
        {
            return text.Paragraphs;
        }

        int depth = reader.Depth;
        var looks = new Stack<TextRunProperties>();
        looks.Push(Plain);
        while (reader.Read())
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.EndElement when reader.Depth == depth:
                    text.EndParagraph();
                    return text.Paragraphs;

                case XmlNodeType.EndElement:
                    looks.Pop();
                    if (Is(reader, "div"))
                    {
                        text.EndParagraph();
                    }

                    break;

                case XmlNodeType.Element:
                    if (Is(reader, "br"))
                    {
                        text.Break(looks.Peek());
                    }

                    if (!reader.IsEmptyElement)
                    {
                        looks.Push(Look(looks.Peek(), reader, colour));
                    }

                    break;

                case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace:
                    text.Add(reader.Value, looks.Peek());
                    break;

                default:
                    break;
            }
        }

        return text.Paragraphs;
    }

    /// <summary>The body that these paragraphs make in a control, in the insets Excel gives each kind.</summary>
    /// <param name="paragraphs">The paragraphs.</param>
    /// <param name="kind">What the control is.</param>
    /// <param name="across"><c>x:TextHAlign</c>. The <c>text-align</c> of the HTML changes nothing.</param>
    /// <param name="down"><c>x:TextVAlign</c>.</param>
    /// <returns>The body, or <see langword="null"/> without a paragraph.</returns>
    internal static TextBody? Body(IReadOnlyList<TextParagraph> paragraphs, FormControlKind kind, string? across, string? down)
    {
        if (paragraphs.Count == 0)
        {
            return null;
        }

        (long side, long end) = kind == FormControlKind.Button ? (45_720L, 41_148L) : (36_576L, 36_576L);
        bool below = kind is FormControlKind.Button or FormControlKind.CheckBox or FormControlKind.OptionButton;
        TextAlignment alignment = across switch
        {
            "Center" => TextAlignment.Center,
            "Right" => TextAlignment.Right,
            "Justify" => TextAlignment.Justify,
            "Distributed" => TextAlignment.Distributed,
            _ => TextAlignment.Left,
        };

        return new TextBody(
            BodyProperties.Default with
            {
                LeftInset = side,
                TopInset = end,
                RightInset = kind == FormControlKind.Button ? side : 0,
                BottomInset = below ? end : 0,
                Wrap = kind == FormControlKind.GroupBox ? TextWrap.None : TextWrap.Square,
                Anchor = down switch
                {
                    "Center" => TextAnchor.Center,
                    "Bottom" => TextAnchor.Bottom,
                    _ => TextAnchor.Top,
                },
                Upright = true,
                VerticalOverflow = TextOverflow.Clip,
            },
            [.. paragraphs.Select(one => one with { Properties = ParagraphProperties.Inherited with { Alignment = alignment } })]);
    }

    /// <summary>The look of the text inside one element.</summary>
    private static TextRunProperties Look(TextRunProperties around, XmlReader reader, Func<string, Rgba?> colour) =>
        reader.LocalName.ToUpperInvariant() switch
        {
            "B" or "STRONG" => around with { Bold = true },
            "I" or "EM" => around with { Italic = true },
            "U" => around with { Underline = "sng" },
            "S" or "STRIKE" => around with { Strike = "sngStrike" },
            "FONT" => around with
            {
                Typeface = reader.GetAttribute("face") is { Length: > 0 } face ? face : around.Typeface,
                SizeHundredths = int.TryParse(
                    reader.GetAttribute("size"), NumberStyles.None, CultureInfo.InvariantCulture, out int twips)
                    && twips is >= SmallestTwips and <= LargestTwips
                        ? twips * TwipHundredths
                        : around.SizeHundredths,
                Color = reader.GetAttribute("color") is { } stated && colour(stated) is { } read
                    ? ShapeColor.Of(read)
                    : around.Color,
            },
            _ => around,
        };

    private static bool Is(XmlReader reader, string name) =>
        string.Equals(reader.LocalName, name, StringComparison.OrdinalIgnoreCase);

    /// <summary>The paragraphs so far. Blanks and line ends in a row are one blank, and none at the start of a line.</summary>
    private sealed class Reading(TextCap cap)
    {
        private readonly List<TextParagraph> _paragraphs = [];
        private readonly List<TextRun> _runs = [];
        private long _length;
        private bool _afterBlank = true;

        internal IReadOnlyList<TextParagraph> Paragraphs => _paragraphs;

        internal void Add(string piece, TextRunProperties look)
        {
            var text = new StringBuilder(piece.Length);
            foreach (char one in piece)
            {
                bool blank = one is ' ' or '\t' or '\r' or '\n';
                if (!blank || !_afterBlank)
                {
                    text.Append(blank ? ' ' : one);
                }

                _afterBlank = blank;
            }

            if (text.Length > 0)
            {
                _length += text.Length;
                cap.Check(_length);
                _runs.Add(new TextRun.Text(text.ToString(), look));
            }
        }

        internal void Break(TextRunProperties look)
        {
            _runs.Add(new TextRun.Break(look));
            _afterBlank = true;
        }

        internal void EndParagraph()
        {
            if (_afterBlank && _runs is [.., TextRun.Text { Characters: { } last } run] && last.EndsWith(' '))
            {
                _runs[^1] = run with { Characters = last[..^1] };
            }

            if (_runs.Count > 0)
            {
                _paragraphs.Add(new TextParagraph(null, [.. _runs], null));
                _runs.Clear();
            }

            _afterBlank = true;
        }
    }
}
