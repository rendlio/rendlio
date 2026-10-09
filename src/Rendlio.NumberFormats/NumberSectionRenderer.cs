using System.Text;

namespace Rendlio.NumberFormats;

/// <summary>
/// FS-02 §7's render steps for a plain <see cref="SectionKind.Number"/> section: trailing-comma
/// scaling, percent scaling, half-away rounding, right-to-left integer assignment, culture
/// grouping, sign placement, fraction emission, and the literals, fills, skips and percents that
/// sit between them.
/// </summary>
/// <remarks>
/// <para><b>Every arithmetic step is exact decimal-string arithmetic.</b> §7's preamble is binding:
/// "All decimal work is done on a 15-significant-digit decimal string, never on doubles, to
/// reproduce Excel's display arithmetic". So the double is turned into a <see cref="Decimal15"/>
/// once, at the top, and steps 2 and 3 are power-of-ten exponent shifts on that triple rather than
/// a division and a multiplication on the double. §7 prints its steps in the order 2, 3, then
/// 4 ("<c>D = decimal15(v')</c>"), which read literally would scale in binary first; taking the
/// triple first is the reading the preamble demands and the one
/// <see cref="Decimal15.MultiplyByPowerOfTen(int)"/> was built for. The two orders agree wherever
/// the binary division is exact, so every §18 row holds under either; where they differ this one is
/// the exact answer.</para>
/// <para>Steps 2 and 3 compose into a single shift. Both are scalings by a power of ten on the same
/// value, so <c>×100^PercentCount ÷ 1000^ScaleCommas</c> is <c>×10^(2·percent − 3·commas)</c>
/// exactly, whichever order it is applied in.</para>
/// </remarks>
internal static class NumberSectionRenderer
{
    /// <summary>
    /// What a <c>?</c> placeholder emits where it has no digit (§4's <c>?</c> row, §7 steps 6
    /// and 9). <b>OPEN-1</b> owns the pad's WIDTH — plain space versus digit-width space in Excel's
    /// print output — and until the probe battery measures it the pad is §4's own words, a space
    /// segment, in an <see cref="OutText"/> like any other character.
    /// </summary>
    private const char Pad = ' ';

    /// <summary>The <c>?</c> pad as a slot string.</summary>
    private const string PadText = " ";

    /// <summary>FS-02 §7's minus sign. Culture-independent: §7 step 8 names the character.</summary>
    private const char Minus = '-';

    /// <summary>Renders a number through a plain numeric section (§7 steps 1–10).</summary>
    /// <param name="value">The cell's value, already negated by §6 where that applies.</param>
    /// <param name="section">The selected section. Its <see cref="FormatSection.Kind"/> is
    /// <see cref="SectionKind.Number"/>, so §5 step 5 gave it a <see cref="NumberSpec"/>.</param>
    /// <returns>The display segments, in FS-02 §18's canonical form.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="value"/> is not finite. FS-01 §4.3 admits only a round-trip finite parse into
    /// a numeric cell, so reaching this is a broken caller contract rather than a hostile file.
    /// </exception>
    internal static List<OutSegment> Render(double value, FormatSection section)
    {
        NumberSpec spec = section.Number
            ?? throw new InvalidOperationException(
                $"A {SectionKind.Number} section always carries a NumberSpec (FS-02 §5 step 5).");

        // §7 steps 1–3: the value as it stands, scaled by the trailing commas and the percents.
        Decimal15 scaled = Decimal15.FromDouble(value)
            .MultiplyByPowerOfTen((2 * spec.PercentCount) - (3 * spec.ScaleCommas));

        // §7 steps 4–5: round half-away-from-zero at the fraction placeholders, carries propagating
        // into the integer digits naturally — 9.96 under `0.0` is 10.0.
        Decimal15 rounded = scaled.RoundToFractionDigits(spec.FracPlaceholders);

        // §7 step 8 reads "if the value being rendered is negative", and steps 6, 7 and 9 all render
        // `rounded` — so the sign is the rounded value's. The alternative reading, the cell value's
        // sign, prints `-0.0` for −0.04 under `0.0`; which one Excel prints is OPEN-17, and this is
        // the reading under which step 8 speaks about the same value the steps around it emit.
        bool negative = rounded.IsNegative;

        string[] slots = IntegerSlots(section.Tokens, spec.IntPlaceholders, rounded.IntegerDigits());
        int integerDigitCount = DigitCount(slots);
        slots = GroupAndSign(slots, spec.Grouping, section.Culture, negative, integerDigitCount);

        // §7 step 8: with no integer digit on show the minus goes before the decimal point instead.
        bool signPending = negative && integerDigitCount == 0;

        string fraction = rounded.FractionDigits(spec.FracPlaceholders);

        // How many of those fraction digits the value actually carries. Everything past this is a
        // position step 9 pads or drops rather than a digit it prints; the triple is canonical, so
        // its exponent is the count.
        int significant = rounded.IsZero ? 0 : Math.Max(0, -rounded.Exponent);

        var writer = new OutSegmentWriter();
        int wholeIndex = 0;
        int fractionIndex = 0;

        foreach (FormatToken token in section.Tokens)
        {
            switch (token)
            {
                case DigitToken { Zone: DigitZone.Whole }:
                    writer.Append(slots[wholeIndex]);
                    wholeIndex++;
                    break;

                case DigitToken { Zone: DigitZone.Frac } digit:
                    AppendFractionDigit(writer, digit.Placeholder, fraction, fractionIndex, significant);
                    fractionIndex++;
                    break;

                case DecimalPointToken:
                    if (spec.IntPlaceholders == 0)
                    {
                        // OPEN-18: step 6 emits the integer digits "at the leftmost integer
                        // placeholder", and a section such as `.00` has none. Dropping them would
                        // render 1234.5 as `.50` — a fidelity loss with no W21xx code to report it,
                        // which FS-00 §3's no-silent-approximation rule forbids — so they are
                        // emitted where the numeric core begins, immediately before the point.
                        writer.Append(slots[0]);
                    }

                    if (signPending)
                    {
                        writer.Append(Minus);
                        signPending = false;
                    }

                    writer.Append(section.Culture.DecimalSep);
                    break;

                case PercentToken:
                    // §4 and §7 step 10: each `%` scales the value once and emits its literal here.
                    writer.Append('%');
                    break;

                case LiteralToken literal:
                    writer.Append(literal.Text);
                    break;

                case FillToken fill:
                    // §4 keeps only the first `*` per section, and the scanner is where that is
                    // decided (W2108), so every fill token reaching a renderer is honoured.
                    writer.Break(new OutFill(fill.Ch));
                    break;

                case SkipToken skip:
                    writer.Break(new OutSkip(skip.Ch));
                    break;

                default:
                    throw new InvalidOperationException(
                        $"A {SectionKind.Number} section cannot carry a {token.GetType().Name}; "
                        + "FS-02 §5 step 3 classifies an exponent marker, a fraction slash, a date "
                        + "field, `@` and `General` into another kind.");
            }
        }

        return writer.Complete();
    }

    /// <summary>
    /// §7 step 6's right-to-left assignment: the rightmost integer placeholder takes the rightmost
    /// digit and so on, all surplus high-order digits land at the leftmost placeholder as one run,
    /// and a placeholder with no digit pads per the character the code wrote — <c>0</c> with a zero,
    /// <c>?</c> with a space segment, <c>#</c> with nothing.
    /// </summary>
    /// <param name="tokens">The section's tokens, whose <see cref="DigitZone.Whole"/> digits are
    /// walked in source order so a literal between two placeholders keeps its position.</param>
    /// <param name="placeholderCount">
    /// <see cref="NumberSpec.IntPlaceholders"/>. Zero is OPEN-18's shape — see the call site.
    /// </param>
    /// <param name="digits">The rounded value's integer digits, empty when the integer part is zero.</param>
    /// <returns>What each placeholder emits, in source order; one entry for OPEN-18's shape.</returns>
    private static string[] IntegerSlots(FormatToken[] tokens, int placeholderCount, string digits)
    {
        if (placeholderCount == 0)
        {
            return [digits];
        }

        string[] slots = new string[placeholderCount];
        int index = 0;
        foreach (FormatToken token in tokens)
        {
            if (token is not DigitToken { Zone: DigitZone.Whole } digit)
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
                slots[index] = digit.Placeholder switch
                {
                    '0' => "0",
                    '?' => PadText,
                    _ => string.Empty,
                };
            }

            index++;
        }

        return slots;
    }

    /// <summary>
    /// §7 step 7's grouping and step 8's minus, both of which land inside the integer field: the
    /// culture's <c>GroupSep</c> goes between emitted integer digits at the positions
    /// <see cref="CultureSpec.GroupSizes"/> marks counted from the right over the full digit run
    /// (surplus digits included), and the minus goes immediately before the first integer digit.
    /// </summary>
    /// <param name="slots">What each placeholder emits.</param>
    /// <param name="grouping">Whether the section enables grouping.</param>
    /// <param name="culture">The section culture, whose separator and group sizes are read.</param>
    /// <param name="negative">Whether the rounded value is negative.</param>
    /// <param name="digitCount">How many integer digits the slots emit between them.</param>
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
    private static string[] GroupAndSign(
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

    /// <summary>
    /// Where the group separators fall, as the counts of digits to their right. The last
    /// <see cref="CultureSpec.GroupSizes"/> entry repeats (§1), which is what makes en-US
    /// <c>[3]</c> group every three digits and hi-IN <c>[3,2]</c> group as <c>1,23,45,678</c>.
    /// </summary>
    /// <param name="digitCount">How many digits the run holds.</param>
    /// <param name="sizes">The culture's group sizes, counted from the right.</param>
    /// <returns>The boundary positions; a boundary equal to <paramref name="digitCount"/> is not one,
    /// because a separator left of every digit is not between two of them.</returns>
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
    private static void AppendFractionDigit(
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

        switch (placeholder)
        {
            case '0':
                writer.Append('0');
                break;

            case '?':
                writer.Append(Pad);
                break;

            default:
                break;
        }
    }

    /// <summary>How many integer digits a set of slots emits — every character except a <c>?</c> pad.</summary>
    private static int DigitCount(string[] slots)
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
}
