namespace Rendlio.Ir;

/// <summary>
/// Conversions between the in-memory color representation (<c>uint</c> 0xRRGGBBAA, resolved to
/// sRGB in the MODEL stage — FS-00 §6) and the canonical JSON form <c>"#rrggbbaa"</c> (FS-08 §4).
/// </summary>
public static class IrColor
{
    private const int HexLength = 9;
    private const string LowerHexDigits = "0123456789abcdef";

    /// <summary>Formats a color as the canonical lowercase <c>"#rrggbbaa"</c> string.</summary>
    /// <param name="rgba">The color as 0xRRGGBBAA.</param>
    /// <returns>Nine characters: <c>'#'</c> followed by eight lowercase hex digits.</returns>
    public static string ToHex(uint rgba) => string.Create(
        HexLength,
        rgba,
        static (span, value) =>
        {
            span[0] = '#';
            for (int i = 0; i < 8; i++)
            {
                int shift = 28 - (i * 4);
                span[i + 1] = LowerHexDigits[(int)((value >> shift) & 0xFu)];
            }
        });

    /// <summary>Parses <c>"#rrggbbaa"</c> (either case) into 0xRRGGBBAA.</summary>
    /// <param name="hex">The color text, exactly <c>'#'</c> plus eight hex digits.</param>
    /// <returns>The color as 0xRRGGBBAA.</returns>
    /// <exception cref="FormatException"><paramref name="hex"/> is not an <c>#rrggbbaa</c> color.</exception>
    public static uint Parse(ReadOnlySpan<char> hex)
    {
        if (!TryParse(hex, out uint rgba))
        {
            throw new FormatException(FormattableString.Invariant(
                $"'{hex.ToString()}' is not an IR color; expected '#rrggbbaa' (FS-08 §4)."));
        }

        return rgba;
    }

    /// <summary>Attempts to parse <c>"#rrggbbaa"</c> (either case) into 0xRRGGBBAA.</summary>
    /// <param name="hex">The color text, exactly <c>'#'</c> plus eight hex digits.</param>
    /// <param name="rgba">The parsed color, or 0 when parsing failed.</param>
    /// <returns><see langword="true"/> when <paramref name="hex"/> was a well-formed IR color.</returns>
    public static bool TryParse(ReadOnlySpan<char> hex, out uint rgba)
    {
        rgba = 0;
        if (hex.Length != HexLength || hex[0] != '#')
        {
            return false;
        }

        uint value = 0;
        for (int i = 1; i < HexLength; i++)
        {
            int nibble = HexValue(hex[i]);
            if (nibble < 0)
            {
                return false;
            }

            value = (value << 4) | (uint)nibble;
        }

        rgba = value;
        return true;
    }

    private static int HexValue(char c) => c switch
    {
        >= '0' and <= '9' => c - '0',
        >= 'a' and <= 'f' => (c - 'a') + 10,
        >= 'A' and <= 'F' => (c - 'A') + 10,
        _ => -1,
    };
}
