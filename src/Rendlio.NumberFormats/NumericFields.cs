using System.Text;

namespace Rendlio.NumberFormats;

/// <summary>
/// The digit rules §7's plain numbers, §8's mantissa and §9's integer part share: which placeholder
/// shows which digit, what an empty one prints, and where the group separators stand.
/// </summary>
/// <remarks>Every value here is a magnitude. The minus is §6's and stands before the whole section.</remarks>
internal static class NumericFields
{
    /// <summary>
    /// The mark an empty <c>?</c> leaves in a slot (§4). <see cref="OutSegmentWriter.AppendValue"/>
    /// writes it as the room of one digit, which is what Excel leaves: <c>0.0?</c> and <c>0.0_0</c>
    /// print 1.2 on the same spot.
    /// </summary>
    internal const char Pad = '\0';

    private const string PadText = "\0";

    /// <summary>
    /// The text each placeholder of a zone prints, digits assigned from the right. The first
    /// placeholder also takes every digit that has no placeholder of its own.
    /// </summary>
    /// <param name="tokens">The section's tokens.</param>
    /// <param name="zone">The zone.</param>
    /// <param name="placeholderCount">How many placeholders it has.</param>
    /// <param name="digits">The digits, empty for zero.</param>
    /// <returns>One text per placeholder; the digits alone when there is none.</returns>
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

    /// <summary>What a placeholder with no digit prints: <c>0</c> a zero, <c>?</c> a digit's room, <c>#</c> nothing.</summary>
    /// <param name="placeholder">The placeholder.</param>
    /// <returns>The text.</returns>
    internal static string PadFor(char placeholder) => placeholder switch
    {
        '0' => "0",
        '?' => PadText,
        _ => string.Empty,
    };

    /// <summary>
    /// The slots with the culture's group separators. Beside an empty <c>?</c> the separator is a
    /// space, so that <c>?,???</c> prints every number equally wide.
    /// </summary>
    /// <param name="slots">The slots, from the left.</param>
    /// <param name="culture">The culture.</param>
    /// <returns>The grouped slots.</returns>
    internal static string[] Group(string[] slots, CultureSpec culture)
    {
        int places = 0;
        foreach (string slot in slots)
        {
            places += Math.Max(slot.Length, 1);
        }

        HashSet<int> boundaries = GroupBoundaries(places, culture.GroupSizes);
        string[] grouped = new string[slots.Length];
        var run = new StringBuilder();
        for (int index = 0; index < slots.Length; index++)
        {
            run.Clear();
            string slot = slots[index];
            for (int character = 0; character < Math.Max(slot.Length, 1); character++)
            {
                places--;
                if (character >= slot.Length)
                {
                    continue;
                }

                run.Append(slot[character]);
                if (boundaries.Contains(places))
                {
                    run.Append(slot[character] == Pad ? " " : culture.GroupSep);
                }
            }

            grouped[index] = run.ToString();
        }

        return grouped;
    }

    /// <summary>Appends one fraction digit, or what its placeholder prints for a zero past the last one.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="placeholder">The placeholder.</param>
    /// <param name="digits">The fraction's digits, one per placeholder.</param>
    /// <param name="index">Which one.</param>
    /// <param name="significant">How many digits the rounded value has after the point.</param>
    internal static void AppendFractionDigit(
        OutSegmentWriter writer,
        char placeholder,
        string digits,
        int index,
        int significant) =>
        writer.AppendValue(index < significant ? digits[index].ToString() : PadFor(placeholder));

    /// <summary>How many digits a value has after the point.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The count.</returns>
    internal static int SignificantFractionDigits(Decimal15 value) =>
        value.IsZero ? 0 : Math.Max(0, -value.Exponent);

    /// <summary>The places, counted from the right, a separator stands before.</summary>
    private static HashSet<int> GroupBoundaries(int places, int[] sizes)
    {
        var boundaries = new HashSet<int>();
        int consumed = 0;
        int index = 0;
        while (consumed < places)
        {
            int size = sizes.Length == 0 ? 0 : sizes[Math.Min(index, sizes.Length - 1)];
            if (size < 1)
            {
                break;
            }

            consumed += size;
            index++;
            if (consumed < places)
            {
                boundaries.Add(consumed);
            }
        }

        return boundaries;
    }
}
