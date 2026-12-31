using System.Globalization;
using System.Text;
using System.Xml;
using Rendlio.Model;

namespace Rendlio.Ooxml;

/// <summary>
/// Reads a mathematical formula in the text of a shape (<c>a14:m</c>) as one line of text: exponents and
/// indices are raised and lowered, a fraction is written with a slash (FS-19 §7.3).
/// </summary>
/// <remarks>
/// <para>
/// Excel sets the formula in two dimensions and in Cambria Math. The line looks different and says the same:
/// what two dimensions tell apart stands in brackets, and an exponent of an exponent behind a <c>^</c>. Every
/// run of it is marked, and the text is reported as approximated.
/// </para>
/// <para>
/// <b>Left out</b>, and named in the report: a brace over or under a part, a frame, a strike, an arrow over
/// a letter, which hardly a font has, an accent over more than one letter and a bar over more than one word.
/// </para>
/// </remarks>
internal sealed class MathText
{
    /// <summary>How far an exponent and an index are moved, in thousandths of a percent of the size.</summary>
    private const int Raised = 30_000;
    private const int Lowered = -25_000;

    private const string Overline = "\u0305";
    private const string Underline = "\u0332";

    private readonly XmlReader _reader;
    private readonly Func<XmlReader, TextRunProperties?> _readProperties;
    private readonly List<TextRun> _runs;

    /// <summary>
    /// The fraction or the root that was read last, as long as nothing stands behind it: what follows
    /// decides whether it needs brackets.
    /// </summary>
    private (int Start, int End, int? Baseline)? _open;

    /// <summary>Where the last exponent or index ended, and which of the two it was.</summary>
    private (int End, int Moved) _script;

    /// <summary>
    /// Whether this is an <c>m:eqArr</c>, whose rows stand under each other at every <c>&amp;</c>. Excel does
    /// not print the sign.
    /// </summary>
    private bool _aligned;

    private MathText(XmlReader reader, Func<XmlReader, TextRunProperties?> readProperties, List<TextRun> runs)
    {
        _reader = reader;
        _readProperties = readProperties;
        _runs = runs;
    }

    /// <summary>Whether the element is the formula of a text body.</summary>
    /// <param name="reader">The reader, on an element.</param>
    /// <returns><see langword="true"/> for <c>a14:m</c>.</returns>
    internal static bool Is(XmlReader reader) =>
        string.Equals(reader.LocalName, "m", StringComparison.Ordinal)
        && string.Equals(reader.NamespaceURI, OoxmlNamespaces.DrawingMl2010, StringComparison.Ordinal);

    /// <summary>Reads one <c>a14:m</c>, leaving the reader on its end tag.</summary>
    /// <param name="reader">The reader, on the element.</param>
    /// <param name="readProperties">Reads an <c>a:rPr</c>.</param>
    /// <param name="runs">The runs of the paragraph, to which the formula's are added.</param>
    /// <returns>
    /// Where a formula with a line of its own stands on it, or <see langword="null"/> for one in the middle
    /// of a line.
    /// </returns>
    internal static TextAlignment? Read(
        XmlReader reader,
        Func<XmlReader, TextRunProperties?> readProperties,
        List<TextRun> runs)
    {
        TextAlignment? alignment = null;
        var formula = new MathText(reader, readProperties, runs);
        XmlSubtree.Children(reader, () =>
        {
            if (!IsMath(reader))
            {
                return false;
            }

            if (string.Equals(reader.LocalName, "oMathPara", StringComparison.Ordinal))
            {
                alignment = TextAlignment.Center;
                XmlSubtree.Children(reader, () =>
                {
                    if (IsMath(reader) && string.Equals(reader.LocalName, "oMathParaPr", StringComparison.Ordinal))
                    {
                        alignment = formula.Value("jc") switch
                        {
                            "left" => TextAlignment.Left,
                            "right" => TextAlignment.Right,
                            _ => TextAlignment.Center,
                        };
                        return true;
                    }

                    formula.Element(baseline: null);
                    return true;
                });
                return true;
            }

            formula.Element(baseline: null);
            return true;
        });

        return alignment;
    }

    /// <summary>Reads the children of the current element, one after the other.</summary>
    /// <returns>Whether together they are one word or one number.</returns>
    private bool Children(int? baseline)
    {
        int count = 0;
        bool simple = true;
        XmlSubtree.Children(_reader, () =>
        {
            count++;
            simple &= Element(baseline);
            return true;
        });

        return simple && count <= 1;
    }

    /// <summary>Reads the current element and leaves the reader on its end tag.</summary>
    private bool Element(int? baseline)
    {
        if (!IsMath(_reader) || _reader.LocalName.EndsWith("Pr", StringComparison.Ordinal))
        {
            // Its properties, or another markup's: neither has a letter of the formula.
            XmlSubtree.Skip(_reader);
            return true;
        }

        if (_reader.LocalName is "r")
        {
            return Run(baseline);
        }

        Follow(next: null, baseline);
        switch (_reader.LocalName)
        {
            case "f":
                Fraction(baseline);
                return false;

            case "rad":
                Root(baseline);
                return false;

            case "sSup" or "sSub" or "sSubSup":
                int before = _runs.Count;
                Parts(name =>
                {
                    switch (name)
                    {
                        case "e":
                            Children(baseline);
                            return true;

                        case "sub":
                            Script(baseline, Lowered, before);
                            return true;

                        case "sup":
                            Script(baseline, Raised, before);
                            return true;

                        default:
                            return false;
                    }
                });
                return false;

            case "limUpp":
                Parts(name =>
                {
                    if (name is "lim")
                    {
                        Script(baseline, Raised);
                    }
                    else
                    {
                        Children(baseline);
                    }

                    return true;
                });
                return false;

            case "phant":
                bool shown = true;
                bool simple = true;
                Parts(name =>
                {
                    if (name is "phantPr")
                    {
                        shown = Value("show") is not ("0" or "false" or "off");
                        return true;
                    }

                    if (shown)
                    {
                        simple &= Children(baseline);
                    }

                    return shown;
                });
                return simple;

            case "acc" or "bar":
                return Marked(baseline);

            case "d":
                Delimited(baseline);
                return true;

            case "nary":
                string sign = "∫";
                Parts(name =>
                {
                    if (name is "naryPr")
                    {
                        sign = Value("chr") ?? sign;
                        return true;
                    }

                    // Before the first of its parts, whichever that is.
                    Sign(sign, baseline);
                    sign = string.Empty;
                    switch (name)
                    {
                        case "sub":
                            Script(baseline, Lowered);
                            break;

                        case "sup":
                            Script(baseline, Raised);
                            break;

                        default:
                            Children(baseline);
                            break;
                    }

                    return true;
                });
                return false;

            case "func":
                Parts(name =>
                {
                    Children(baseline);
                    if (name is "fName")
                    {
                        Sign(" ", baseline);
                    }

                    return true;
                });
                return false;

            case "m" or "eqArr":
                string row = string.Empty;
                bool outer = _aligned;
                _aligned = _reader.LocalName is "eqArr";
                Parts(name =>
                {
                    if (name is not ("mr" or "e"))
                    {
                        return false;
                    }

                    Sign(row, baseline);
                    row = "; ";
                    if (name is "e")
                    {
                        Children(baseline);
                        return true;
                    }

                    string column = string.Empty;
                    Parts(_ =>
                    {
                        Sign(column, baseline);
                        column = " ";
                        Children(baseline);
                        return true;
                    });
                    return true;
                });
                _aligned = outer;
                return false;

            case "sup":
                Script(baseline, Raised);
                return false;

            case "sub" or "lim":
                Script(baseline, Lowered);
                return false;

            default:
                return Children(baseline);
        }
    }

    /// <summary>
    /// A fraction with its slash. One without a bar is two rows, of which the one above comes first.
    /// </summary>
    private void Fraction(int? baseline)
    {
        int start = _runs.Count;
        bool numerator = true;
        bool barred = true;
        Parts(name =>
        {
            if (name is "fPr")
            {
                barred = Value("type") is not "noBar";
                return true;
            }

            if (name is not ("num" or "den"))
            {
                return false;
            }

            if (!numerator)
            {
                Sign(barred ? "/" : "; ", baseline);
            }

            numerator = false;
            if (barred)
            {
                Operand(baseline);
            }
            else
            {
                Children(baseline);
            }

            return true;
        });
        Alone(start, baseline);
    }

    /// <summary>
    /// A root with its sign, and its degree raised before it. In an exponent, where nothing can be raised,
    /// it is a power: <c>(x+1)^(1/3)</c>.
    /// </summary>
    private void Root(int? baseline)
    {
        int start = _runs.Count;
        List<TextRun> degree = [];
        Parts(name =>
        {
            switch (name)
            {
                case "deg" when baseline is null:
                    Children(Raised);
                    return true;

                case "deg":
                    Operand(baseline);
                    degree = _runs[start..];
                    _runs.RemoveRange(start, degree.Count);
                    (_open, _script) = (null, default);
                    return true;

                case "e" when degree.Count > 0:
                    Operand(baseline);
                    Sign("^(1/", baseline);
                    _runs.AddRange(degree);
                    Sign(")", baseline);
                    return true;

                case "e":
                    Sign("√", baseline);
                    Operand(baseline);
                    return true;

                default:
                    return false;
            }
        });
        Alone(start, baseline);
    }

    /// <summary>
    /// An exponent or an index. Within another one it stands at the same height, behind a <c>^</c> or a
    /// <c>_</c>.
    /// </summary>
    /// <param name="baseline">Where the line is that it belongs to.</param>
    /// <param name="moved"><see cref="Raised"/> or <see cref="Lowered"/>.</param>
    /// <param name="start">Where what it belongs to begins, when that is known.</param>
    private void Script(int? baseline, int moved, int? start = null)
    {
        if (start is { } first && _runs.Count > first && _script == (_runs.Count, moved))
        {
            // A power that is raised to a power: without brackets the two would be one number.
            Bracket(first, _runs.Count, baseline);
        }

        int count = _runs.Count;
        if (baseline is null)
        {
            Children(moved);
        }
        else
        {
            Sign(moved > 0 ? "^" : "_", baseline);
            int own = _runs.Count;
            Operand(baseline);
            if (_runs.Count == own)
            {
                _runs.RemoveRange(count, own - count);
            }
        }

        if (_runs.Count > count)
        {
            _script = (_runs.Count, moved);
        }
    }

    /// <summary>An accent or a bar: behind the letter it stands over, a bar behind each letter of a word.</summary>
    private bool Marked(int? baseline)
    {
        bool bar = _reader.LocalName is "bar";
        string mark = bar ? Underline : "\u0302";
        int start = _runs.Count;
        bool simple = false;
        Parts(name =>
        {
            switch (name)
            {
                case "accPr":
                    mark = Value("chr") ?? mark;
                    return true;

                case "barPr":
                    mark = Value("pos") is "top" ? Overline : Underline;
                    return true;

                case "e":
                    simple = Children(baseline);
                    return true;

                default:
                    return false;
            }
        });

        if (Rune.TryGetRuneAt(mark.PadRight(1), 0, out Rune sign) && sign.Value is >= 0x0300 and <= 0x036F
            && Stands(start, several: bar || mark is Overline or Underline))
        {
            for (int at = start; at < _runs.Count; at++)
            {
                if (_runs[at] is TextRun.Text run && !run.Characters.Contains(mark, StringComparison.Ordinal))
                {
                    _runs[at] = run with { Characters = Over(run.Characters, mark) };
                }
            }
        }

        return simple;
    }

    /// <summary>
    /// Whether a mark can stand in the line: over one letter, and a bar over a word. Over a sum it would look
    /// like one over each of its letters, which says another thing.
    /// </summary>
    private bool Stands(int start, bool several)
    {
        Rune[] letters = [.. _runs.Skip(start).OfType<TextRun.Text>().SelectMany(static run => run.Characters.EnumerateRunes()).Where(static rune => !IsMark(rune))];
        return letters.Length == 1 || (several && letters.All(Rune.IsLetterOrDigit));
    }

    private static string Over(string text, string mark)
    {
        var marked = new StringBuilder(text.Length * 2);
        Rune[] runes = [.. text.EnumerateRunes()];
        for (int at = 0; at < runes.Length; at++)
        {
            marked.Append(runes[at]);
            if (at + 1 == runes.Length || !IsMark(runes[at + 1]))
            {
                marked.Append(mark);
            }
        }

        return marked.ToString();
    }

    private static bool IsMark(Rune rune) =>
        Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark;

    /// <summary>One operand of a fraction or a root: in brackets when it is more than a word or a number.</summary>
    private void Operand(int? baseline)
    {
        int start = _runs.Count;
        if (!Children(baseline))
        {
            Bracket(start, _runs.Count, baseline);
        }
    }

    /// <summary>
    /// A fraction or a root, which in one line runs into the letters beside it: a half behind a 2 would be
    /// <c>21/2</c>.
    /// </summary>
    /// <param name="start">Where it begins.</param>
    /// <param name="baseline">Where its line is.</param>
    private void Alone(int start, int? baseline)
    {
        if (_runs.Count == start)
        {
            return;
        }

        if (start > 0
            && _runs[start - 1] is TextRun.Text { Formula: true, Characters: [.., var last] } before
            && before.RunProperties?.Baseline == baseline
            && (last == ')' || Joins(last)))
        {
            Bracket(start, _runs.Count, baseline);
        }
        else
        {
            _open = (start, _runs.Count, baseline);
        }
    }

    /// <summary>What stands behind the last fraction or root, before it is written.</summary>
    /// <param name="next">Its first character, or <see langword="null"/> when it is no plain text.</param>
    /// <param name="baseline">Where its line is.</param>
    private void Follow(char? next, int? baseline)
    {
        if (_open is { } last && last.End == _runs.Count
            && (last.Baseline == baseline
                ? next is null or '(' or '[' or '√' or '^' or '_' || Joins(next.Value)
                : last.Baseline is null))
        {
            Bracket(last.Start, last.End, last.Baseline);
        }

        _open = null;
    }

    private static bool Joins(char beside) =>
        char.IsLetterOrDigit(beside) || CharUnicodeInfo.GetUnicodeCategory(beside) is UnicodeCategory.NonSpacingMark;

    private void Bracket(int start, int end, int? baseline)
    {
        TextRunProperties? like = start < end ? _runs[start].RunProperties : null;
        _runs.Insert(end, Mark(")", like, baseline));
        _runs.Insert(start, Mark("(", like, baseline));
    }

    private void Delimited(int? baseline)
    {
        string open = "(";
        string close = ")";
        string between = "|";
        bool first = true;
        Parts(name =>
        {
            if (name is "dPr")
            {
                XmlSubtree.Children(_reader, () =>
                {
                    if (IsMath(_reader) && Own() is { } stated)
                    {
                        switch (_reader.LocalName)
                        {
                            case "begChr":
                                open = stated;
                                break;

                            case "endChr":
                                close = stated;
                                break;

                            case "sepChr":
                                between = stated;
                                break;

                            default:
                                break;
                        }
                    }

                    return false;
                });
                return true;
            }

            if (name is not "e")
            {
                return false;
            }

            Sign(first ? open : between, baseline);
            first = false;
            Children(baseline);
            return true;
        });

        if (!first)
        {
            Sign(close, baseline);
        }
    }

    private bool Run(int? baseline)
    {
        TextRunProperties? properties = null;
        var letters = new StringBuilder();
        var cap = TextCap.Of(_reader);
        XmlSubtree.Children(_reader, () =>
        {
            if (string.Equals(_reader.LocalName, "rPr", StringComparison.Ordinal)
                && string.Equals(_reader.NamespaceURI, OoxmlNamespaces.DrawingMl, StringComparison.Ordinal))
            {
                properties = _readProperties(_reader);
                return true;
            }

            if (IsMath(_reader) && string.Equals(_reader.LocalName, "t", StringComparison.Ordinal))
            {
                string piece = XmlText.Read(_reader);
                cap.Check(letters.Length + (long)piece.Length);
                letters.Append(Plain(_aligned ? piece.Replace("&", string.Empty, StringComparison.Ordinal) : piece));
                return true;
            }

            return false;
        });

        string text = letters.ToString();
        if (text.Length > 0)
        {
            Follow(text[0], baseline);
            _runs.Add(Mark(text, properties, baseline));
        }

        return text.All(static letter => char.IsLetterOrDigit(letter) || letter is '.' or ',' or '!');
    }

    private void Sign(string text, int? baseline)
    {
        if (text.Length > 0)
        {
            Follow(text[0], baseline);
            _runs.Add(Mark(text, _runs.LastOrDefault()?.RunProperties, baseline));
        }
    }

    private static TextRun.Text Mark(string text, TextRunProperties? properties, int? baseline)
    {
        // What the last run states goes on, but for its place on the line.
        TextRunProperties? own = properties?.Baseline == baseline
            ? properties
            : (properties ?? TextRunProperties.Inherited) with { Baseline = baseline };
        return new TextRun.Text(text, own == TextRunProperties.Inherited ? null : own) { Formula = true };
    }

    /// <summary>Visits the children of the current element by their names.</summary>
    private void Parts(Func<string, bool> visit) =>
        XmlSubtree.Children(_reader, () => IsMath(_reader) && visit(_reader.LocalName));

    /// <summary>The value of a child of the current element, which is read to its end.</summary>
    private string? Value(string child)
    {
        string? value = null;
        XmlSubtree.Children(_reader, () =>
        {
            if (IsMath(_reader) && string.Equals(_reader.LocalName, child, StringComparison.Ordinal))
            {
                value ??= Own();
            }

            return false;
        });
        return value;
    }

    private string? Own() => _reader.GetAttribute("val", OoxmlNamespaces.OfficeMath);

    private static bool IsMath(XmlReader reader) =>
        string.Equals(reader.NamespaceURI, OoxmlNamespaces.OfficeMath, StringComparison.Ordinal);

    /// <summary>
    /// The text with the letters and digits of Unicode's mathematical block (U+1D400 to U+1D7FF) as ordinary
    /// ones. Excel writes every variable in them, and hardly a font has them.
    /// </summary>
    /// <param name="text">A text.</param>
    /// <returns>The plain text.</returns>
    internal static string Plain(string text)
    {
        if (!text.Any(static letter => char.IsHighSurrogate(letter) || letter == 'ℎ'))
        {
            return text;
        }

        var plain = new StringBuilder(text.Length);
        foreach (Rune rune in text.EnumerateRunes())
        {
            plain.Append(rune.Value == 'ℎ' ? new Rune('h') : Plain(rune));
        }

        return plain.ToString();
    }

    private static Rune Plain(Rune rune)
    {
        const string greekSigns = "∂ϵϑϰϕϱϖ";
        int code = rune.Value;
        switch (code)
        {
            // Thirteen alphabets of 52 letters.
            case >= 0x1D400 and <= 0x1D6A3:
                int letter = (code - 0x1D400) % 52;
                return new Rune(letter < 26 ? 'A' + letter : 'a' + letter - 26);

            case 0x1D6A4:
                return new Rune('i');

            case 0x1D6A5:
                return new Rune('j');

            // Five of 58: 25 capitals, nabla, 25 small letters and seven signs.
            case >= 0x1D6A8 and <= 0x1D7C9:
                int greek = (code - 0x1D6A8) % 58;
                return new Rune(greek switch
                {
                    17 => 'Θ',
                    < 25 => 'Α' + greek,
                    25 => '∇',
                    < 51 => 'α' + greek - 26,
                    _ => greekSigns[greek - 51],
                });

            case >= 0x1D7CE and <= 0x1D7FF:
                return new Rune('0' + ((code - 0x1D7CE) % 10));

            default:
                return rune;
        }
    }
}
