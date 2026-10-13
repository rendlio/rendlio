using System.Text;

namespace Rendlio.NumberFormats;

/// <summary>
/// FS-02 §7 steps 6–9's placeholder mechanics — right-to-left digit assignment, culture grouping,
/// the sign, and the fraction digits — as one implementation.
/// </summary>
/// <remarks>
/// Three sections emit a number through digit placeholders, and all three emit it the same way:
/// §7's own renderer, §8 step 6 ("Emit mantissa per §7 steps 6–9"), and §9's integer part and
/// numerator. The rules live here rather than inside one of the three because a second copy is a
/// second place for the pad characters, the separator positions and the sign's site to drift.
/// </remarks>
internal static class NumericFields
{
    /// <summary>
    /// What a <c>?</c> placeholder emits where it has no digit (§4's <c>?</c> row, §7 steps 6
    /// and 9). <b>OPEN-1</b> owns the pad's WIDTH — plain space versus digit-width space in Excel's
    /// print output — and until the probe battery measures it the pad is §4's own words, a space
    /// segment, in an <see cref="OutText"/> like any other character.
    /// </summary>
    internal const char Pad = ' ';

    /// <summary>The <c>?</c> pad as a slot string.</summary>
    internal const string PadText = " ";

    /// <summary>FS-02 §7's minus sign. Culture-independent: §7 step 8 names the character.</summary>
    internal const char Minus = '-';

    /// <summary>
    /// §7 step 6's right-to-left assignment: the rightmost placeholder of the zone takes the
    /// rightmost digit and so on, all surplus high-order digits land at the leftmost placeholder as
    /// one run, and a placeholder with no digit pads per the character the code wrote — <c>0</c>
    /// with a zero, <c>?</c> with a space segment, <c>#</c> with nothing.
    /// </summary>
    /// <param name="tokens">The section's tokens, whose digits in <paramref name="zone"/> are walked
    /// in source order so a literal between two placeholders keeps its position.</param>
    /// <param name="zone">
    /// Which field is being filled: <see cref="DigitZone.Whole"/> for §7's integer part, for §8's
    /// mantissa and for §9's integer part, and <see cref="DigitZone.FracNum"/> for §9's numerator —
    /// whose <c>?</c> pads land on the left, which is what this same assignment produces.
    /// </param>
    /// <param name="placeholderCount">
    /// How many placeholders the zone has. Zero returns the digits as one slot, which is the site
    /// the caller supplies for OPEN-18's shape.
    /// </param>
    /// <param name="digits">The value's digits for this field, empty when it has none.</param>
    /// <returns>What each placeholder emits, in source order; one entry when there are none.</returns>
    internal static string[] Slots(
        FormatToken[] tokens,
        DigitZone zone,
        int placeholderCount,
        string digits)
    {
        if (placeholderCount == 0)
        {
            return [digits];
        }

        string[] slots = new string[placeholderCount];
        int index = 0;
        foreach (FormatToken token in tokens)
        {
            if (token is not DigitToken digit || digit.Zone != zone)
            {
                continue;
            }

            int fromRight = placeholderCount - 1 - index;
            if (fromRight < digits.Length)
            {
                int start = digits.Length - 1 - fromRight;
                slots[index] = index == 0 ? digits[..(start + 1)] : digits[start..(start + 1)];
            }
            else
            {
                slots[index] = PadFor(digit.Placeholder);
            }

            index++;
        }

        return slots;
    }

    /// <summary>What a placeholder with no digit emits (§7 steps 6 and 9, §9 step 5).</summary>
    /// <param name="placeholder">The placeholder character as the code wrote it.</param>
    /// <returns>The pad: a zero, a space segment, or nothing.</returns>
    internal static string PadFor(char placeholder) => placeholder switch
    {
        '0' => "0",
        '?' => PadText,
        _ => string.Empty,
    };

    /// <summary>
    /// §7 step 7's grouping and step 8's minus, both of which land inside the digit field: the
    /// culture's <c>GroupSep</c> goes between emitted digits at the positions
    /// <see cref="CultureSpec.GroupSizes"/> marks counted from the right over the full digit run
    /// (surplus digits included), and the minus goes immediately before the first digit.
    /// </summary>
    /// <param name="slots">What each placeholder emits.</param>
    /// <param name="grouping">Whether the section enables grouping.</param>
    /// <param name="culture">The section culture, whose separator and group sizes are read.</param>
    /// <param name="negative">Whether the rendered value is negative.</param>
    /// <param name="digitCount">How many digits the slots emit between them.</param>
    /// <returns>The slots with separators and the sign woven in.</returns>
    /// <remarks>
    /// A <c>0</c> pad is one of "the emitted integer digits" step 7 counts — it is emitted and it is
    /// an integer digit — so <c>0,000</c> on 5 groups as <c>0,005</c>. A <c>?</c> pad is a space and
    /// is not, which is what keeps a separator out of the blank run of <c>??,??0</c> on 5.
    /// <para><b>OPEN-16</b> owns where the minus goes when <c>?</c> pads sit left of the first
    /// digit. Step 8's main clause says "immediately before the first character of the numeric core"
    /// — the leftmost pad — while its own parenthetical says "first integer digit, or the decimal
    /// point when no integer digit", which is not a pad either way. The parenthetical ships, because
    /// it is the operational gloss and the two readings coincide for every <c>0</c> and <c>#</c>
    /// spelling, §18 row 47 included; so <c>??0.0</c> on −5 renders <c>··-5.0</c>.</para>
    /// </remarks>
    internal static string[] GroupAndSign(
        string[] slots,
        bool grouping,
        CultureSpec culture,
        bool negative,
        int digitCount)
    {
        if (!negative && (!grouping || digitCount == 0))
        {
            return slots;
        }

        HashSet<int> boundaries = grouping ? GroupBoundaries(digitCount, culture.GroupSizes) : [];
        string[] composed = new string[slots.Length];
        var run = new StringBuilder();
        int emitted = 0;
        bool signed = false;

        for (int index = 0; index < slots.Length; index++)
        {
            run.Clear();
            foreach (char character in slots[index])
            {
                if (character == Pad)
                {
                    run.Append(character);
                    continue;
                }

                if (boundaries.Contains(digitCount - emitted))
                {
                    run.Append(culture.GroupSep);
                }

                if (negative && !signed)
                {
                    run.Append(Minus);
                    signed = true;
                }

                run.Append(character);
                emitted++;
            }

            composed[index] = run.ToString();
        }

        return composed;
    }

    /// <summary>How many digits a set of slots emits — every character except a <c>?</c> pad.</summary>
    /// <param name="slots">What each placeholder emits.</param>
    /// <returns>The count.</returns>
    internal static int DigitCount(string[] slots)
    {
        int count = 0;
        foreach (string slot in slots)
        {
            foreach (char character in slot)
            {
                if (character != Pad)
                {
                    count++;
                }
            }
        }

        return count;
    }

    /// <summary>
    /// §7 step 9: fraction digits left to right, one per placeholder. A position the value carries a
    /// digit for prints it; past that, <c>0</c> forces its zero, <c>?</c> pads a space segment and
    /// <c>#</c> drops the insignificant zero altogether.
    /// </summary>
    /// <param name="writer">Where the character goes.</param>
    /// <param name="placeholder">The placeholder character as the code wrote it.</param>
    /// <param name="digits">The rounded value's fraction digits, zero-padded to the placeholder count.</param>
    /// <param name="index">This placeholder's zero-based position after the decimal point.</param>
    /// <param name="significant">How many of the positions the value carries a digit for.</param>
    internal static void AppendFractionDigit(
        OutSegmentWriter writer,
        char placeholder,
        string digits,
        int index,
        int significant)
    {
        if (index < significant)
        {
            writer.Append(digits[index]);
            return;
        }

        writer.Append(PadFor(placeholder));
    }

    /// <summary>
    /// How many fraction digits a rounded value actually carries. Everything past this is a position
    /// step 9 pads or drops rather than a digit it prints; the triple is canonical, so its exponent
    /// is the count.
    /// </summary>
    /// <param name="value">The value, already rounded to the section's fraction placeholders.</param>
    /// <returns>The count.</returns>
    internal static int SignificantFractionDigits(Decimal15 value) =>
        value.IsZero ? 0 : Math.Max(0, -value.Exponent);

    /// <summary>
    /// Where the group separators fall, as the counts of digits to their right. The last
    /// <see cref="CultureSpec.GroupSizes"/> entry repeats (§1), which is what makes en-US
    /// <c>[3]</c> group every three digits and hi-IN <c>[3,2]</c> group as <c>1,23,45,678</c>.
    /// </summary>
    /// <remarks>
    /// §1 declares the sizes as widths with the last repeating, so each is at least 1 and the list is
    /// non-empty; <c>CultureDataTests</c> pins that for all 26 snapshot rows. <see cref="CultureSpec"/>
    /// is public, though, so a caller can build one that breaks it — and a width of 0 repeated
    /// forever is a hang, not a rendering. Grouping therefore stops at the first entry it cannot
    /// read rather than inventing a width for it.
    /// </remarks>
    private static HashSet<int> GroupBoundaries(int digitCount, int[] sizes)
    {
        var boundaries = new HashSet<int>();
        int consumed = 0;
        int index = 0;
        while (consumed < digitCount)
        {
            int size = sizes.Length == 0 ? 0 : sizes[Math.Min(index, sizes.Length - 1)];
            if (size < 1)
            {
                break;
            }

            consumed += size;
            index++;
            if (consumed < digitCount)
            {
                boundaries.Add(consumed);
            }
        }

        return boundaries;
    }
}
