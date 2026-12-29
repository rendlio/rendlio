namespace Rendlio.NumberFormats;

/// <summary>
/// The digits a numeral shape prints (FS-02 §15 rule 1): the high byte of an LCID, as in
/// <c>[$-2000401]</c>, read out of Excel for each shape below.
/// </summary>
internal static class NumeralShapes
{
    /// <summary>The digits 0 to 9 of a shape, or null when it prints ASCII digits.</summary>
    /// <param name="shape">The LCID's bits 24–31.</param>
    /// <returns>Ten characters, or null.</returns>
    /// <remarks>Tamil and Ethiopic have no zero, and Excel prints an ASCII one there.</remarks>
    internal static string? Digits(int shape) => shape switch
    {
        0x02 => From(0x0660),
        0x03 => From(0x06F0),
        0x04 => From(0x0966),
        0x05 => From(0x09E6),
        0x06 => From(0x0A66),
        0x07 => From(0x0AE6),
        0x08 => From(0x0B66),
        0x09 => "0" + From(0x0BE6)[1..],
        0x0A => From(0x0C66),
        0x0B => From(0x0CE6),
        0x0C => From(0x0D66),
        0x0D => From(0x0E50),
        0x0E => From(0x0ED0),
        0x0F => From(0x0F20),
        0x10 => From(0x1040),
        0x11 => "0" + From(0x1368)[1..],
        0x12 => From(0x17E0),
        0x13 => From(0x1810),
        0x1B => "〇一二三四五六七八九",
        0x1C => "〇壱弐参四伍六七八九",
        0x1E or 0x21 => "○一二三四五六七八九",
        0x1F => "零壹贰叁肆伍陆柒捌玖",
        0x22 => "零壹貳參肆伍陸柒捌玖",
        0x1D or 0x20 or 0x23 => From(0xFF10),
        _ => null,
    };

    /// <summary>A value's text in a shape's digits.</summary>
    /// <param name="text">The text, with ASCII digits.</param>
    /// <param name="digits"><see cref="Digits"/>'s ten characters.</param>
    /// <returns>The text with those digits.</returns>
    internal static string Shape(string text, string digits) =>
        string.Create(text.Length, (text, digits), static (span, source) =>
        {
            for (int index = 0; index < span.Length; index++)
            {
                char character = source.text[index];
                span[index] = character is >= '0' and <= '9' ? source.digits[character - '0'] : character;
            }
        });

    private static string From(int zero) =>
        string.Create(10, zero, static (span, first) =>
        {
            for (int digit = 0; digit < span.Length; digit++)
            {
                span[digit] = (char)(first + digit);
            }
        });
}
