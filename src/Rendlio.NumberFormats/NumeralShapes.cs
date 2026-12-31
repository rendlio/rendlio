namespace Rendlio.NumberFormats;

/// <summary>
/// The numeral shapes of FS-02 §15 rule 1: the high byte of an LCID, as in <c>[$-2000401]</c>, read out of
/// Excel for each shape below. <c>[DBNum1]</c> to <c>[DBNum3]</c> name the ones of Japan, China, Taiwan and
/// Korea by the section's language (§4).
/// </summary>
internal static class NumeralShapes
{
    private const int FirstJapanese = 0x1B;
    private const int FirstSimplifiedChinese = 0x1E;
    private const int FirstTraditionalChinese = 0x21;
    private const int FirstKorean = 0x24;

    private const string Fullwidth = "０１２３４５６７８９";

    /// <summary>The numerals of a shape, or null when it prints ASCII digits.</summary>
    /// <param name="shape">The LCID's bits 24–31.</param>
    /// <returns>The shape, or null.</returns>
    /// <remarks>Tamil and Ethiopic have no zero, and Excel prints an ASCII one there.</remarks>
    internal static NumeralShape? Of(int shape) => shape switch
    {
        0x02 => From(0x0660),
        0x03 => From(0x06F0),
        0x04 => From(0x0966),
        0x05 => From(0x09E6),
        0x06 => From(0x0A66),
        0x07 => From(0x0AE6),
        0x08 => From(0x0B66),
        0x09 => WithAsciiZero(0x0BE6),
        0x0A => From(0x0C66),
        0x0B => From(0x0CE6),
        0x0C => From(0x0D66),
        0x0D => From(0x0E50),
        0x0E => From(0x0ED0),
        0x0F => From(0x0F20),
        0x10 => From(0x1040),
        0x11 => WithAsciiZero(0x1368),
        0x12 => From(0x17E0),
        0x13 => From(0x1810),
        FirstJapanese => new("〇一二三四五六七八九", new("十百千", "万億兆", WritesOne: false, MarksGaps: false, CountedField.Short)),
        0x1C => new("〇壱弐参四伍六七八九", new("拾百阡", "萬億兆", WritesOne: true, MarksGaps: false, CountedField.Full)),
        0x1D => new(Fullwidth, new("十百千", "万億兆", WritesOne: false, MarksGaps: false, CountedField.Digits)),
        FirstSimplifiedChinese => new("○一二三四五六七八九", new("十百千", "万亿兆", WritesOne: true, MarksGaps: true, CountedField.Short)),
        0x1F => new("零壹贰叁肆伍陆柒捌玖", new("拾佰仟", "万亿兆", WritesOne: true, MarksGaps: true, CountedField.Full)),
        0x20 => new(Fullwidth, new("十百千", "万亿兆", WritesOne: true, MarksGaps: true, CountedField.Digits)),
        FirstTraditionalChinese => new("○一二三四五六七八九", new("十百千", "萬億兆", WritesOne: true, MarksGaps: true, CountedField.Short)),
        0x22 => new("零壹貳參肆伍陸柒捌玖", new("拾佰仟", "萬億兆", WritesOne: true, MarksGaps: true, CountedField.Full)),
        0x23 => new(Fullwidth, new("十百千", "萬億兆", WritesOne: true, MarksGaps: true, CountedField.Digits)),
        // The Korean ones are the compatibility characters of the Korean standard: U+F9D1 for 六, U+F9B2 for 零,
        // U+F96B for 參 and U+F973 for 拾.
        FirstKorean => new("０一二三四五\uF9D1七八九", new("十百千", "万億兆", WritesOne: true, MarksGaps: false, CountedField.Short)),
        0x25 => new("\uF9B2壹貳\uF96B四伍\uF9D1七八九", new("\uF973百阡", "萬億兆", WritesOne: true, MarksGaps: false, CountedField.Full)),
        0x26 => new(Fullwidth, new("十百千", "万億兆", WritesOne: false, MarksGaps: false, CountedField.Digits)),
        0x27 => new("영일이삼사오육칠팔구", new("십백천", "만억조", WritesOne: true, MarksGaps: false, CountedField.Short)),
        _ => null,
    };

    /// <summary>The numerals <c>[DBNumN]</c> asks for in a language (§4), or null when it prints ASCII digits.</summary>
    /// <param name="number">The digit of the modifier.</param>
    /// <param name="tag">The language, as a BCP 47 tag.</param>
    /// <returns>The shape, or null: for a fourth one, and for every language but Japanese, Chinese and Korean.</returns>
    internal static NumeralShape? OfModifier(int number, string tag)
    {
        int first = tag.Split('-') switch
        {
            ["ja", ..] => FirstJapanese,
            ["zh", "TW" or "HK" or "MO", ..] => FirstTraditionalChinese,
            ["zh", ..] => FirstSimplifiedChinese,
            ["ko", ..] => FirstKorean,
            _ => 0,
        };
        return first == 0 || number is < 1 or > 3 ? null : Of(first + number - 1);
    }

    private static NumeralShape From(int zero) => new(DigitsFrom(zero));

    private static NumeralShape WithAsciiZero(int zero) => new("0" + DigitsFrom(zero)[1..]);

    private static string DigitsFrom(int zero) =>
        string.Create(10, zero, static (span, first) =>
        {
            for (int digit = 0; digit < span.Length; digit++)
            {
                span[digit] = (char)(first + digit);
            }
        });
}
