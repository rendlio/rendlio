namespace Rendlio.Model;

/// <summary>
/// A colour in the one representation everything downstream of the model stage sees: sRGB packed
/// as <c>0xRRGGBBAA</c> (FS-00 §6).
/// </summary>
/// <remarks>
/// <para>FS-01 §6.7 spells both the name and the rule: every <c>color</c> element in a workbook —
/// fonts (§6.4), fills (§6.5), borders (§6.6), <c>dxf</c> records and rich runs (§5) — resolves at
/// model build to an <em>opaque</em> value of this type, and nothing past this stage ever sees a
/// theme reference or a palette index.</para>
/// <para>The wrapper exists because the packed number alone cannot say which packing it is. The
/// format's own <c>@rgb</c> attribute is <b>ARGB</b> while FS-00 §6's storage is <b>RGBA</b>, so a
/// bare <c>uint</c> crossing a boundary is a byte-order bug waiting to happen — and the two
/// spellings differ for every colour that is not a shade of grey. Inside <c>Rendlio.Ir</c> the
/// value travels as a bare <c>uint</c> again (FS-08 §4): the IR takes <see cref="Value"/>
/// unchanged, so the two representations are the same bits and only the static type differs.</para>
/// <para>A one-word struct, because a workbook holds one of these per style record, per rich run,
/// per border side and per conditional-format stop.</para>
/// </remarks>
/// <param name="Value">The colour as <c>0xRRGGBBAA</c> — red in the most significant byte.</param>
public readonly record struct Rgba(uint Value)
{
    /// <summary>How many hex digits FS-01 §6.7 rule 2's <c>@rgb</c> attribute carries at most.</summary>
    private const int ArgbHexLength = 8;

    /// <summary>How many hex digits DrawingML's <c>a:srgbClr/@val</c> carries (§6.7.2).</summary>
    private const int RgbHexLength = 6;

    private const string LowerHexDigits = "0123456789abcdef";

    /// <summary>Opaque black — FS-01 §6.7's context default for text and borders.</summary>
    public static Rgba Black { get; } = FromRgb(0x00_0000u);

    /// <summary>Opaque white — FS-01 §6.7's context default for a fill background.</summary>
    public static Rgba White { get; } = FromRgb(0xFF_FFFFu);

    /// <summary>The red channel.</summary>
    public byte R => (byte)(Value >> 24);

    /// <summary>The green channel.</summary>
    public byte G => (byte)(Value >> 16);

    /// <summary>The blue channel.</summary>
    public byte B => (byte)(Value >> 8);

    /// <summary>The alpha channel. <c>0xFF</c> for every colour FS-01 §6.7 resolves.</summary>
    public byte A => (byte)Value;

    /// <summary>Whether the colour is fully opaque, which every resolved workbook colour is (§6.7).</summary>
    public bool IsOpaque => A == 0xFF;

    /// <summary>
    /// The grey that Excel prints for the colour on a sheet in black and white (FS-03 §5.5): Rec. 709's weights over
    /// the sRGB channels, with the alpha as it is.
    /// </summary>
    /// <returns>The grey.</returns>
    public Rgba ToGrey()
    {
        uint grey = (uint)(((2126 * R) + (7152 * G) + (722 * B) + 5000) / 10000);
        return new((grey << 24) | (grey << 16) | (grey << 8) | A);
    }

    /// <summary>Builds an opaque colour from its three channels.</summary>
    /// <param name="red">The red channel.</param>
    /// <param name="green">The green channel.</param>
    /// <param name="blue">The blue channel.</param>
    /// <returns>The colour, alpha <c>0xFF</c>.</returns>
    public static Rgba FromRgb(byte red, byte green, byte blue) =>
        new(((uint)red << 24) | ((uint)green << 16) | ((uint)blue << 8) | 0xFFu);

    /// <summary>Builds an opaque colour from a 24-bit <c>0xRRGGBB</c> value.</summary>
    /// <param name="rgb">The colour as <c>0xRRGGBB</c> — the spelling FS-01 §6.7.1's palette table uses.</param>
    /// <returns>The colour, alpha <c>0xFF</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="rgb"/> does not fit in 24 bits.</exception>
    public static Rgba FromRgb(uint rgb)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(rgb, 0xFF_FFFFu);
        return new((rgb << 8) | 0xFFu);
    }

    /// <summary>
    /// Reads FS-01 §6.7 rule 2's <c>@rgb</c> attribute: <b>ARGB</b> in eight hex digits, or
    /// <c>RRGGBB</c> in six, as many programs write it.
    /// </summary>
    /// <param name="text">The attribute value.</param>
    /// <param name="color">The colour, or <see langword="default"/> when the text is malformed.</param>
    /// <returns>Whether the text was one to eight hex digits.</returns>
    /// <remarks>
    /// The text is one hexadecimal number and its last six digits are the colour, which is how Excel
    /// reads it: a shorter text has zeros in front, so <c>A7CDF0</c> is light blue and <c>CDF</c> is
    /// <c>000CDF</c>. What stands before the six is the alpha channel and <b>is ignored</b> — §6.7
    /// resolves every colour opaque, so a producer's <c>00FF0000</c> is red rather than invisible.
    /// Hex digits fold case (ECMA-376 <c>ST_UnsignedIntHex</c>), so both <c>ff0000</c> and
    /// <c>FF0000</c> read. Nine digits, none, and anything that is not a hex digit are malformed.
    /// </remarks>
    public static bool TryParseArgb(ReadOnlySpan<char> text, out Rgba color)
    {
        color = default;
        if (text.Length is 0 or > ArgbHexLength || !TryReadHex(text, out uint argb))
        {
            return false;
        }

        // ARGB in, RGBA out, alpha forced opaque: the argument's top byte is dropped rather
        // than rotated into place.
        color = FromRgb(argb & 0xFF_FFFFu);
        return true;
    }

    /// <summary>Reads a DrawingML <c>a:srgbClr/@val</c>: exactly six hex digits, <c>RRGGBB</c> (§6.7.2).</summary>
    /// <param name="text">The attribute value.</param>
    /// <param name="color">The colour, or <see langword="default"/> when the text is malformed.</param>
    /// <returns>Whether the text was six hex digits.</returns>
    public static bool TryParseRgb(ReadOnlySpan<char> text, out Rgba color)
    {
        color = default;
        if (text.Length != RgbHexLength || !TryReadHex(text, out uint rgb))
        {
            return false;
        }

        color = FromRgb(rgb);
        return true;
    }

    /// <summary>This colour with the alpha channel forced opaque (FS-01 §6.7).</summary>
    /// <returns>The opaque colour.</returns>
    public Rgba ToOpaque() => new((Value & 0xFFFF_FF00u) | 0xFFu);

    /// <summary>
    /// The colour as <c>#rrggbbaa</c> — FS-08 §4's canonical IR spelling, so a colour reads the
    /// same in a test failure as it does in a golden IR file.
    /// </summary>
    /// <returns>Nine characters: <c>'#'</c> then eight lowercase hex digits.</returns>
    public override string ToString() => string.Create(
        9,
        Value,
        static (span, value) =>
        {
            span[0] = '#';
            for (int i = 0; i < 8; i++)
            {
                span[i + 1] = LowerHexDigits[(int)((value >> (28 - (i * 4))) & 0xFu)];
            }
        });

    // Hand-rolled rather than uint.TryParse(..., NumberStyles.HexNumber, ...): that overload
    // accepts leading whitespace and a "0x" prefix in some framework versions, and neither is a
    // digit. Culture never enters — CA1305 has nothing to flag because there is no parse of a
    // culture-sensitive form here at all.
    private static bool TryReadHex(ReadOnlySpan<char> text, out uint value)
    {
        uint accumulated = 0;
        foreach (char digit in text)
        {
            int nibble = digit switch
            {
                >= '0' and <= '9' => digit - '0',
                >= 'a' and <= 'f' => (digit - 'a') + 10,
                >= 'A' and <= 'F' => (digit - 'A') + 10,
                _ => -1,
            };

            if (nibble < 0)
            {
                value = 0;
                return false;
            }

            accumulated = (accumulated << 4) | (uint)nibble;
        }

        value = accumulated;
        return true;
    }
}
