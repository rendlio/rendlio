using System.Collections.Frozen;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// How a <c>fill</c> or <c>stroke</c> value is spelled, once it has been recognised. FS-01
/// §2.1.1's <c>rendered</c> table names five spellings and its closing rule refuses the rest.
/// </summary>
internal enum SvgPaintKind
{
    /// <summary>The value was not one of the five spellings §2.1.1 names — the picture is not carried.</summary>
    Unrecognised,

    /// <summary><c>none</c>: nothing is painted, and that is not a deviation.</summary>
    None,

    /// <summary>A resolved sRGB colour.</summary>
    Color,

    /// <summary><c>currentColor</c>: the inherited <c>color</c> property, resolved at use.</summary>
    CurrentColor,
}

/// <summary>One recognised <c>fill</c>/<c>stroke</c> value.</summary>
/// <param name="Kind">Which spelling it was.</param>
/// <param name="Color">The colour when <paramref name="Kind"/> is <see cref="SvgPaintKind.Color"/>.</param>
internal readonly record struct SvgPaint(SvgPaintKind Kind, Rgba Color)
{
    /// <summary>The <c>none</c> paint.</summary>
    internal static SvgPaint None { get; } = new(SvgPaintKind.None, Rgba.Black);

    /// <summary>A value outside the recognised subset.</summary>
    internal static SvgPaint Unrecognised { get; } = new(SvgPaintKind.Unrecognised, Rgba.Black);
}

/// <summary>
/// The colour half of FS-01 §2.1.1's paint rules: the five value spellings the <c>fill</c>/
/// <c>stroke</c> row names, and the 147 SVG 1.1 colour keywords behind one of them.
/// </summary>
/// <remarks>
/// <para><b>Exactly five spellings, and the closing rule refuses the rest by name.</b> §2.1.1's
/// last paragraph lists what is deliberately out: "<c>rgba()</c>, <c>hsl()</c>, <c>#rrggbbaa</c>,
/// and what CSS Color 4 added after them". <c>transparent</c> is out with them — it is a CSS
/// keyword and not one of the 147 colour keywords, so it is a value no table names and takes the
/// not-carried path like any other. Alpha reaches the IR through the three opacity properties and
/// through nothing else.</para>
/// <para>Keyword and function names are matched with
/// <see cref="StringComparison.OrdinalIgnoreCase"/>: CSS matches them ASCII-case-insensitively,
/// and an ordinal comparer is the one that does that without consulting a culture — which FS-00 §3
/// R4 forbids, and which the Turkish dotted/dotless pair would otherwise break for
/// <c>indianred</c> and <c>lightpink</c> alike.</para>
/// </remarks>
internal static class SvgColors
{
    /// <summary>How many colour keywords SVG 1.1 §4.4 defines.</summary>
    /// <remarks>
    /// Stated so the table can be held to it. The list is the X11 one CSS inherited; <c>aqua</c>
    /// and <c>cyan</c>, <c>fuchsia</c> and <c>magenta</c>, and each <c>gray</c>/<c>grey</c> pair
    /// are distinct keywords naming the same colour, and all of them count.
    /// </remarks>
    internal const int KeywordCount = 147;

    /// <summary>SVG 1.1 §4.4's colour keywords, as <c>0xRRGGBB</c>.</summary>
    private static readonly FrozenDictionary<string, uint> Keywords = BuildKeywords();

    /// <summary>
    /// Parses one <c>fill</c> or <c>stroke</c> value.
    /// </summary>
    /// <param name="text">The value, already trimmed of surrounding whitespace by the caller.</param>
    /// <returns>
    /// The paint. <see cref="SvgPaintKind.Unrecognised"/> for every spelling outside the subset,
    /// including <c>url(#…)</c> — which §2.1.1's not-carried table names in its own right, because
    /// the thing it references is a gradient or a pattern.
    /// </returns>
    internal static SvgPaint ParsePaint(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        if (text.Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            return SvgPaint.None;
        }

        if (text.Equals("currentColor", StringComparison.OrdinalIgnoreCase))
        {
            return new SvgPaint(SvgPaintKind.CurrentColor, Rgba.Black);
        }

        return TryParseColor(text, out Rgba color)
            ? new SvgPaint(SvgPaintKind.Color, color)
            : SvgPaint.Unrecognised;
    }

    /// <summary>
    /// Parses the three colour spellings §2.1.1 names — <c>#rgb</c>, <c>#rrggbb</c> and
    /// <c>rgb()</c> in both its integer and percentage forms — plus the 147 keywords.
    /// </summary>
    /// <param name="text">The value.</param>
    /// <param name="color">The colour, opaque; alpha arrives later from the opacity properties.</param>
    /// <returns>Whether the value was one of them.</returns>
    internal static bool TryParseColor(string text, out Rgba color)
    {
        ArgumentNullException.ThrowIfNull(text);

        color = Rgba.Black;
        if (text.Length == 0)
        {
            return false;
        }

        if (text[0] == '#')
        {
            return TryParseHex(text.AsSpan(1), out color);
        }

        if (text.StartsWith("rgb(", StringComparison.OrdinalIgnoreCase) && text.EndsWith(')'))
        {
            return TryParseRgbFunction(text.AsSpan(4, text.Length - 5), out color);
        }

        if (Keywords.TryGetValue(text, out uint keyword))
        {
            color = Rgba.FromRgb(keyword);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Folds an opacity into a colour's alpha — FS-01 §2.1.1's "multiplied into the op's
    /// <c>rgba</c> alpha (FS-08 §4)".
    /// </summary>
    /// <param name="color">The resolved colour.</param>
    /// <param name="opacity">The product of every opacity that applies, over <c>[0, 1]</c>.</param>
    /// <returns>The colour with its alpha channel replaced.</returns>
    internal static uint WithAlpha(Rgba color, double opacity) =>
        (color.Value & 0xFFFF_FF00u) | Channel(Math.Clamp(opacity, 0.0, 1.0));

    /// <summary>
    /// <c>round(255·x)</c>, half away from zero — the same channel rounding FS-01 §6.7.2 step 4
    /// states and <c>Rendlio.Model.ColorTransforms</c> applies, written again here because that
    /// one is internal to its own assembly.
    /// </summary>
    /// <param name="value">The channel over <c>[0, 1]</c>.</param>
    /// <returns>The channel byte.</returns>
    private static byte Channel(double value) =>
        (byte)Math.Clamp(Math.Round(255.0 * value, MidpointRounding.AwayFromZero), 0.0, 255.0);

    private static bool TryParseHex(ReadOnlySpan<char> digits, out Rgba color)
    {
        color = Rgba.Black;

        foreach (char c in digits)
        {
            if (!char.IsAsciiHexDigit(c))
            {
                return false;
            }
        }

        // #rgb is the shorthand for #rrggbb — each digit doubled, NOT padded with zeros, so #f00
        // is #ff0000 and never #f00000. Eight digits are #rrggbbaa, which section 2.1.1's closing
        // rule names as deliberately out of the subset, so they fall through to false with every
        // other length.
        switch (digits.Length)
        {
            case 3:
                color = Rgba.FromRgb(
                    (byte)(HexValue(digits[0]) * 0x11),
                    (byte)(HexValue(digits[1]) * 0x11),
                    (byte)(HexValue(digits[2]) * 0x11));
                return true;

            case 6:
                color = Rgba.FromRgb(
                    (byte)((HexValue(digits[0]) << 4) | HexValue(digits[1])),
                    (byte)((HexValue(digits[2]) << 4) | HexValue(digits[3])),
                    (byte)((HexValue(digits[4]) << 4) | HexValue(digits[5])));
                return true;

            default:
                return false;
        }
    }

    private static int HexValue(char c) =>
        c <= '9' ? c - '0' : (char.ToLowerInvariant(c) - 'a' + 10);

    private static bool TryParseRgbFunction(ReadOnlySpan<char> arguments, out Rgba color)
    {
        color = Rgba.Black;

        Span<double> channels = stackalloc double[3];
        bool? percentages = null;
        int index = 0;

        for (int i = 0; i < 3; i++)
        {
            SvgNumbers.SkipWhitespace(arguments, ref index);
            if (!SvgNumbers.TryReadNumber(arguments, ref index, out double value))
            {
                return false;
            }

            bool isPercentage = index < arguments.Length && arguments[index] == '%';
            if (isPercentage)
            {
                index++;
            }

            // CSS forbids mixing the two forms inside one rgb(), and so does SVG 1.1 section 4.1.
            // Reading `rgb(255, 100%, 0)` as anything would be inventing a rule.
            if (percentages is null)
            {
                percentages = isPercentage;
            }
            else if (percentages != isPercentage)
            {
                return false;
            }

            channels[i] = isPercentage ? value * 255.0 / 100.0 : value;

            SvgNumbers.SkipWhitespace(arguments, ref index);
            bool last = i == 2;
            if (!last)
            {
                if (index >= arguments.Length || arguments[index] != ',')
                {
                    return false;
                }

                index++;
            }
        }

        if (index != arguments.Length)
        {
            return false;
        }

        // SVG 1.1 section 4.1: a value outside the range is clamped rather than refused, in both
        // forms. Channel() does the clamping and the rounding together.
        color = Rgba.FromRgb(
            Channel(channels[0] / 255.0),
            Channel(channels[1] / 255.0),
            Channel(channels[2] / 255.0));
        return true;
    }

    private static FrozenDictionary<string, uint> BuildKeywords()
    {
        // SVG 1.1 section 4.4's recognized color keyword names, in the specification's own
        // alphabetical order so the two lists can be compared by eye.
        var keywords = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase)
        {
            ["aliceblue"] = 0xF0F8FF,
            ["antiquewhite"] = 0xFAEBD7,
            ["aqua"] = 0x00FFFF,
            ["aquamarine"] = 0x7FFFD4,
            ["azure"] = 0xF0FFFF,
            ["beige"] = 0xF5F5DC,
            ["bisque"] = 0xFFE4C4,
            ["black"] = 0x000000,
            ["blanchedalmond"] = 0xFFEBCD,
            ["blue"] = 0x0000FF,
            ["blueviolet"] = 0x8A2BE2,
            ["brown"] = 0xA52A2A,
            ["burlywood"] = 0xDEB887,
            ["cadetblue"] = 0x5F9EA0,
            ["chartreuse"] = 0x7FFF00,
            ["chocolate"] = 0xD2691E,
            ["coral"] = 0xFF7F50,
            ["cornflowerblue"] = 0x6495ED,
            ["cornsilk"] = 0xFFF8DC,
            ["crimson"] = 0xDC143C,
            ["cyan"] = 0x00FFFF,
            ["darkblue"] = 0x00008B,
            ["darkcyan"] = 0x008B8B,
            ["darkgoldenrod"] = 0xB8860B,
            ["darkgray"] = 0xA9A9A9,
            ["darkgreen"] = 0x006400,
            ["darkgrey"] = 0xA9A9A9,
            ["darkkhaki"] = 0xBDB76B,
            ["darkmagenta"] = 0x8B008B,
            ["darkolivegreen"] = 0x556B2F,
            ["darkorange"] = 0xFF8C00,
            ["darkorchid"] = 0x9932CC,
            ["darkred"] = 0x8B0000,
            ["darksalmon"] = 0xE9967A,
            ["darkseagreen"] = 0x8FBC8F,
            ["darkslateblue"] = 0x483D8B,
            ["darkslategray"] = 0x2F4F4F,
            ["darkslategrey"] = 0x2F4F4F,
            ["darkturquoise"] = 0x00CED1,
            ["darkviolet"] = 0x9400D3,
            ["deeppink"] = 0xFF1493,
            ["deepskyblue"] = 0x00BFFF,
            ["dimgray"] = 0x696969,
            ["dimgrey"] = 0x696969,
            ["dodgerblue"] = 0x1E90FF,
            ["firebrick"] = 0xB22222,
            ["floralwhite"] = 0xFFFAF0,
            ["forestgreen"] = 0x228B22,
            ["fuchsia"] = 0xFF00FF,
            ["gainsboro"] = 0xDCDCDC,
            ["ghostwhite"] = 0xF8F8FF,
            ["gold"] = 0xFFD700,
            ["goldenrod"] = 0xDAA520,
            ["gray"] = 0x808080,
            ["grey"] = 0x808080,
            ["green"] = 0x008000,
            ["greenyellow"] = 0xADFF2F,
            ["honeydew"] = 0xF0FFF0,
            ["hotpink"] = 0xFF69B4,
            ["indianred"] = 0xCD5C5C,
            ["indigo"] = 0x4B0082,
            ["ivory"] = 0xFFFFF0,
            ["khaki"] = 0xF0E68C,
            ["lavender"] = 0xE6E6FA,
            ["lavenderblush"] = 0xFFF0F5,
            ["lawngreen"] = 0x7CFC00,
            ["lemonchiffon"] = 0xFFFACD,
            ["lightblue"] = 0xADD8E6,
            ["lightcoral"] = 0xF08080,
            ["lightcyan"] = 0xE0FFFF,
            ["lightgoldenrodyellow"] = 0xFAFAD2,
            ["lightgray"] = 0xD3D3D3,
            ["lightgreen"] = 0x90EE90,
            ["lightgrey"] = 0xD3D3D3,
            ["lightpink"] = 0xFFB6C1,
            ["lightsalmon"] = 0xFFA07A,
            ["lightseagreen"] = 0x20B2AA,
            ["lightskyblue"] = 0x87CEFA,
            ["lightslategray"] = 0x778899,
            ["lightslategrey"] = 0x778899,
            ["lightsteelblue"] = 0xB0C4DE,
            ["lightyellow"] = 0xFFFFE0,
            ["lime"] = 0x00FF00,
            ["limegreen"] = 0x32CD32,
            ["linen"] = 0xFAF0E6,
            ["magenta"] = 0xFF00FF,
            ["maroon"] = 0x800000,
            ["mediumaquamarine"] = 0x66CDAA,
            ["mediumblue"] = 0x0000CD,
            ["mediumorchid"] = 0xBA55D3,
            ["mediumpurple"] = 0x9370DB,
            ["mediumseagreen"] = 0x3CB371,
            ["mediumslateblue"] = 0x7B68EE,
            ["mediumspringgreen"] = 0x00FA9A,
            ["mediumturquoise"] = 0x48D1CC,
            ["mediumvioletred"] = 0xC71585,
            ["midnightblue"] = 0x191970,
            ["mintcream"] = 0xF5FFFA,
            ["mistyrose"] = 0xFFE4E1,
            ["moccasin"] = 0xFFE4B5,
            ["navajowhite"] = 0xFFDEAD,
            ["navy"] = 0x000080,
            ["oldlace"] = 0xFDF5E6,
            ["olive"] = 0x808000,
            ["olivedrab"] = 0x6B8E23,
            ["orange"] = 0xFFA500,
            ["orangered"] = 0xFF4500,
            ["orchid"] = 0xDA70D6,
            ["palegoldenrod"] = 0xEEE8AA,
            ["palegreen"] = 0x98FB98,
            ["paleturquoise"] = 0xAFEEEE,
            ["palevioletred"] = 0xDB7093,
            ["papayawhip"] = 0xFFEFD5,
            ["peachpuff"] = 0xFFDAB9,
            ["peru"] = 0xCD853F,
            ["pink"] = 0xFFC0CB,
            ["plum"] = 0xDDA0DD,
            ["powderblue"] = 0xB0E0E6,
            ["purple"] = 0x800080,
            ["red"] = 0xFF0000,
            ["rosybrown"] = 0xBC8F8F,
            ["royalblue"] = 0x4169E1,
            ["saddlebrown"] = 0x8B4513,
            ["salmon"] = 0xFA8072,
            ["sandybrown"] = 0xF4A460,
            ["seagreen"] = 0x2E8B57,
            ["seashell"] = 0xFFF5EE,
            ["sienna"] = 0xA0522D,
            ["silver"] = 0xC0C0C0,
            ["skyblue"] = 0x87CEEB,
            ["slateblue"] = 0x6A5ACD,
            ["slategray"] = 0x708090,
            ["slategrey"] = 0x708090,
            ["snow"] = 0xFFFAFA,
            ["springgreen"] = 0x00FF7F,
            ["steelblue"] = 0x4682B4,
            ["tan"] = 0xD2B48C,
            ["teal"] = 0x008080,
            ["thistle"] = 0xD8BFD8,
            ["tomato"] = 0xFF6347,
            ["turquoise"] = 0x40E0D0,
            ["violet"] = 0xEE82EE,
            ["wheat"] = 0xF5DEB3,
            ["white"] = 0xFFFFFF,
            ["whitesmoke"] = 0xF5F5F5,
            ["yellow"] = 0xFFFF00,
            ["yellowgreen"] = 0x9ACD32,
        };

        return keywords.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }
}
