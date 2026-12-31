namespace Rendlio.NumberFormats;

/// <summary>What a two-digit field of a date prints in a shape that counts (FS-02 §4).</summary>
internal enum CountedField
{
    /// <summary>Its digits: <c>１２</c>.</summary>
    Digits,

    /// <summary>A number from ten on, and ten without a one before it: <c>十二</c>.</summary>
    Short,

    /// <summary>A number from ten on, written out: <c>壹拾贰</c>.</summary>
    Full,
}

/// <summary>
/// How a shape writes a number out (FS-02 §4): <c>一千二百三十四</c> in place of <c>一二三四</c>.
/// </summary>
/// <param name="Places">The signs for ten, hundred and thousand.</param>
/// <param name="Groups">The signs for ten thousand, a hundred million and a million million.</param>
/// <param name="WritesOne">Whether a one stands before the sign of its place: <c>一十</c>, not <c>十</c>.</param>
/// <param name="MarksGaps">Whether one zero stands for the places left out: <c>一千○一</c>.</param>
/// <param name="Field">What a two-digit field of a date prints.</param>
internal sealed record NumeralCounting(
    string Places,
    string Groups,
    bool WritesOne,
    bool MarksGaps,
    CountedField Field);

/// <summary>The numerals of one shape.</summary>
/// <param name="Digits">The digits 0 to 9.</param>
/// <param name="Counting">How the shape writes a number out, or null when it has digits alone.</param>
internal sealed record NumeralShape(string Digits, NumeralCounting? Counting = null)
{
    // Excel names groups up to a million million, and prints the digits of a larger count one by one.
    private const int GroupDigits = 4;

    /// <summary>A text in this shape's digits.</summary>
    /// <param name="text">The text, with ASCII digits.</param>
    /// <returns>The text with those digits.</returns>
    internal string Shape(string text) =>
        string.Create(text.Length, (text, digits: Digits), static (span, source) =>
        {
            for (int index = 0; index < span.Length; index++)
            {
                char character = source.text[index];
                span[index] = character is >= '0' and <= '9' ? source.digits[character - '0'] : character;
            }
        });

    /// <summary>A whole number, written out.</summary>
    /// <param name="number">Its digits, without a zero in front.</param>
    /// <param name="counting">This shape's own way to count.</param>
    /// <returns>The text.</returns>
    internal string Count(string number, NumeralCounting counting)
    {
        if (number is "0")
        {
            return Digits[..1];
        }

        var text = new System.Text.StringBuilder();
        int index = 0;
        if (number.Length > GroupDigits * (counting.Groups.Length + 1))
        {
            index = number.Length - (GroupDigits * counting.Groups.Length);
            text.Append(Shape(number[..index])).Append(counting.Groups[^1]);
        }

        bool gap = false;
        bool groupPrints = false;
        for (; index < number.Length; index++)
        {
            int behind = number.Length - index - 1;
            int place = behind % GroupDigits;
            char digit = number[index];
            if (digit == '0')
            {
                gap = true;
            }
            else
            {
                if (gap && counting.MarksGaps)
                {
                    text.Append(Digits[0]);
                }

                gap = false;
                groupPrints = true;
                if (digit != '1' || place == 0 || counting.WritesOne)
                {
                    text.Append(Digits[digit - '0']);
                }

                if (place > 0)
                {
                    text.Append(counting.Places[place - 1]);
                }
            }

            if (place == 0)
            {
                if (groupPrints && behind > 0)
                {
                    text.Append(counting.Groups[(behind / GroupDigits) - 1]);
                }

                // Only zeros of its own group stand before a digit: 一亿○一, and 一亿一千.
                gap = false;
                groupPrints = false;
            }
        }

        return text.ToString();
    }
}
