using System.Text;
using System.Xml;
using Rendlio.Model;

namespace Rendlio.Ooxml;

/// <summary>
/// Reads a mathematical formula in the text of a shape (<c>a14:m</c>) as one line of text: exponents and
/// indices are raised and lowered, a fraction is written with a slash (FS-19 §7.3).
/// </summary>
/// <remarks>
/// Excel sets the formula in two dimensions and in Cambria Math. The line says the same and looks
/// different, so every run of it is marked and the text is reported as approximated.
/// </remarks>
internal sealed class MathText
{
    /// <summary>How far an exponent and an index are moved, in thousandths of a percent of the size.</summary>
    private const int Raised = 30_000;
    private const int Lowered = -25_000;

    private readonly XmlReader _reader;
    private readonly Func<XmlReader, TextRunProperties?> _readProperties;
    private readonly List<TextRun> _runs;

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

        switch (_reader.LocalName)
        {
            case "r":
                return Run(baseline);

            case "f":
                bool numerator = true;
                Parts(name =>
                {
                    if (name is "num" or "den")
                    {
                        if (!numerator)
                        {
                            Sign("/", baseline);
                        }

                        numerator = false;
                        Operand(baseline);
                        return true;
                    }

                    return false;
                });
                return false;

            case "rad":
                Parts(name =>
                {
                    switch (name)
                    {
                        case "deg":
                            Children(Raised);
                            return true;

                        case "e":
                            Sign("√", baseline);
                            Operand(baseline);
                            return true;

                        default:
                            return false;
                    }
                });
                return false;

            case "d":
                Delimited(baseline);
                return true;

            case "nary":
                string sign = "∫";
                Parts(name =>
                {
                    switch (name)
                    {
                        case "naryPr":
                            sign = Value("chr") ?? sign;
                            return true;

                        case "sub":
                            Sign(sign, baseline);
                            Children(Lowered);
                            return true;

                        case "sup":
                            Children(Raised);
                            return true;

                        case "e":
                            Children(baseline);
                            return true;

                        default:
                            return false;
                    }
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
                Parts(name =>
                {
                    if (name is "mr")
                    {
                        Parts(_ =>
                        {
                            Children(baseline);
                            Sign(" ", baseline);
                            return true;
                        });
                    }
                    else if (name is "e")
                    {
                        Children(baseline);
                    }
                    else
                    {
                        return false;
                    }

                    Sign("; ", baseline);
                    return true;
                });
                return false;

            case "sup":
                Children(Raised);
                return false;

            case "sub" or "lim":
                Children(Lowered);
                return false;

            default:
                return Children(baseline);
        }
    }

    /// <summary>One operand of a fraction or a root: in brackets when it is more than a word or a number.</summary>
    private void Operand(int? baseline)
    {
        int start = _runs.Count;
        if (!Children(baseline))
        {
            _runs.Insert(start, Mark("(", properties: null, baseline));
            Sign(")", baseline);
        }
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
                letters.Append(Plain(piece));
                return true;
            }

            return false;
        });

        string text = letters.ToString();
        if (text.Length > 0)
        {
            _runs.Add(Mark(text, properties, baseline));
        }

        return text.All(static letter => char.IsLetterOrDigit(letter) || letter is '.' or ',' or '!');
    }

    private void Sign(string text, int? baseline)
    {
        if (text.Length > 0)
        {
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
