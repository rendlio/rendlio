using System.Globalization;

namespace Rendlio.NumberFormats;

/// <summary>
/// FS-02 §8's render steps for a <see cref="SectionKind.Scientific"/> section: the exponent taken
/// off the decimal digits, snapped to a multiple of the mantissa's integer-placeholder count, the
/// mantissa shifted and rounded, the re-round overflow, and the marker, sign and exponent digits
/// the section's own tokens ask for.
/// </summary>
/// <remarks>
/// <para><b>The snap is what makes this more than a normalised mantissa.</b> Step 3 is
/// <c>exp = i × floor(e0 / i)</c>, so <c>i = 1</c> is plain scientific and <c>i = 3</c>
/// (<c>##0.0E+0</c>) is engineering: exponents land on multiples of three and the mantissa carries
/// one to three integer digits. The division floors towards negative infinity, which is what puts
/// <c>1.22E-05</c> at <c>12.2E-6</c> rather than at <c>0.0122E-3</c>; C#'s <c>/</c> truncates
/// towards zero, so <see cref="FloorDivide(int, int)"/> does the flooring rather than the
/// operator.</para>
/// <para><b>Nothing here is computed in floating point.</b> Step 2 says the exponent comes off the
/// decimal15 digits "not via floating log", and <see cref="Decimal15.MagnitudeExponent"/> is that
/// position; the mantissa is an exponent shift on the same triple, and step 5's overflow test is a
/// magnitude comparison against <c>10^i</c>. The scaling of step 1 — §7 steps 1–4 — is the same
/// single power-of-ten shift <see cref="NumberSectionRenderer"/> applies.</para>
/// </remarks>
internal static class ScientificSectionRenderer
{
    /// <summary>Renders a number through a scientific section (§8 steps 1–6).</summary>
    /// <param name="value">The cell's value, already negated by §6 where that applies.</param>
    /// <param name="section">The selected section. Its <see cref="FormatSection.Kind"/> is
    /// <see cref="SectionKind.Scientific"/>, so §5 step 5 gave it a <see cref="NumberSpec"/> and
    /// step 6 rejected the spelling that leaves step 3 with no divisor.</param>
    /// <returns>The display segments, in FS-02 §18's canonical form.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="value"/> is not finite. FS-01 §4.3 admits only a round-trip finite parse into
    /// a numeric cell, so reaching this is a broken caller contract rather than a hostile file.
    /// </exception>
    internal static List<OutSegment> Render(double value, FormatSection section)
    {
        NumberSpec spec = section.Number
            ?? throw new InvalidOperationException(
                $"A {SectionKind.Scientific} section always carries a NumberSpec (FS-02 §5 step 5).");

        if (spec.IntPlaceholders == 0)
        {
            // §5 step 6 rejects `E+0` and `.0E+0` outright, exactly so step 3 always has a divisor;
            // reaching this would mean a compiled program the compiler said it would never build.
            throw new InvalidOperationException(
                $"A {SectionKind.Scientific} section always has a mantissa integer placeholder: "
                + "FS-02 §5 step 6 rejects the spellings §8 step 3 could not divide by.");
        }

        // §8 step 1 — "the value after §7 steps 1–4" — is the one exact power-of-ten shift §7's
        // trailing commas and percents compose into.
        Decimal15 scaled = Decimal15.FromDouble(value)
            .MultiplyByPowerOfTen((2 * spec.PercentCount) - (3 * spec.ScaleCommas));

        (Decimal15 mantissa, int exponent) = Normalise(scaled, spec.IntPlaceholders, spec.FracPlaceholders);

        // §8 step 6 emits the mantissa "per §7 steps 6–9", so its sign is §7 step 8's and its pads
        // are §7 step 6's. The mantissa's magnitude is at least 1 for any non-zero value, so unlike
        // §7 it can never round its own sign away — OPEN-17's two readings coincide here.
        string[] slots = NumericFields.Slots(
            section.Tokens,
            DigitZone.Whole,
            spec.IntPlaceholders,
            mantissa.IntegerDigits());
        slots = NumericFields.GroupAndSign(
            slots,
            spec.Grouping,
            section.Culture,
            mantissa.IsNegative,
            NumericFields.DigitCount(slots));

        string fraction = mantissa.FractionDigits(spec.FracPlaceholders);
        int significant = NumericFields.SignificantFractionDigits(mantissa);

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
                    NumericFields.AppendFractionDigit(
                        writer,
                        digit.Placeholder,
                        fraction,
                        fractionIndex,
                        significant);
                    fractionIndex++;
                    break;

                case DigitToken { Zone: DigitZone.Exp }:
                    // The exponent is emitted whole, at its marker: step 6 spells it as one
                    // quantity — "|exp| zero-padded to xd digits" — and `xd` is the count of these
                    // placeholders, which the compiler already put on the marker as
                    // ExponentToken.MinDigits. So each placeholder is a unit of that width rather
                    // than a site of its own, and unlike §7 step 6 the pad character is the step's
                    // own zero whatever the code wrote.
                    break;

                case ExponentToken marker:
                    writer.Append(marker.Marker);
                    if (exponent < 0)
                    {
                        writer.Append(NumericFields.Minus);
                    }
                    else if (marker.AlwaysSign)
                    {
                        writer.Append('+');
                    }

                    writer.Append(ExponentDigits(exponent, marker.MinDigits));
                    break;

                case DecimalPointToken:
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
                    writer.Break(new OutFill(fill.Ch));
                    break;

                case SkipToken skip:
                    writer.Break(new OutSkip(skip.Ch));
                    break;

                default:
                    throw new InvalidOperationException(
                        $"A {SectionKind.Scientific} section cannot carry a {token.GetType().Name}; "
                        + "FS-02 §5 step 3 classifies a fraction slash, a date field, `@` and "
                        + "`General` into another kind.");
            }
        }

        return writer.Complete();
    }

    /// <summary>
    /// §8 steps 1–5: the exponent the mantissa is taken at, and the rounded mantissa itself.
    /// </summary>
    /// <param name="scaled">The value after §7 steps 1–4.</param>
    /// <param name="integerPlaceholders">Step 3's <c>i</c> — at least 1 (§5 step 6).</param>
    /// <param name="fractionPlaceholders">Step 4's <c>f</c>.</param>
    /// <returns>The mantissa and its exponent.</returns>
    private static (Decimal15 Mantissa, int Exponent) Normalise(
        Decimal15 scaled,
        int integerPlaceholders,
        int fractionPlaceholders)
    {
        // Step 1: a zero value is mantissa 0 at exponent 0 — no first significant digit to take an
        // exponent off, and step 2's e0 would be meaningless rather than merely large.
        if (scaled.IsZero)
        {
            return (Decimal15.Zero, 0);
        }

        // Steps 2 and 3.
        int magnitude = scaled.MagnitudeExponent;
        int exponent = integerPlaceholders * FloorDivide(magnitude, integerPlaceholders);

        // Step 4: a decimal shift, then half-away at the fraction placeholders.
        Decimal15 mantissa = scaled
            .MultiplyByPowerOfTen(-exponent)
            .RoundToFractionDigits(fractionPlaceholders);

        // Step 5. Before the rounding the mantissa is in [10^(e0−exp), 10^(e0−exp+1)) with
        // e0 − exp in [0, i), so |mant| < 10^i; only step 4's carry can reach the bound, and only
        // by landing on exactly 10^i. Dividing by 10^i therefore yields exactly 1, which re-rounds
        // to itself — so this test can never fire twice and is an `if` rather than a loop.
        if (mantissa.Abs().CompareTo(Decimal15.One.MultiplyByPowerOfTen(integerPlaceholders)) >= 0)
        {
            mantissa = mantissa
                .MultiplyByPowerOfTen(-integerPlaceholders)
                .RoundToFractionDigits(fractionPlaceholders);
            exponent += integerPlaceholders;
        }

        return (mantissa, exponent);
    }

    /// <summary>
    /// Step 6's exponent digits: <c>|exp|</c> zero-padded to the marker's minimum width, and wider
    /// when the exponent needs it.
    /// </summary>
    /// <param name="exponent">The exponent, signed.</param>
    /// <param name="minDigits">The placeholder count after the marker.</param>
    /// <returns>The digits.</returns>
    private static string ExponentDigits(int exponent, int minDigits) =>
        Math.Abs(exponent)
            .ToString(CultureInfo.InvariantCulture)
            .PadLeft(minDigits, '0');

    /// <summary>
    /// Integer division that floors towards negative infinity, which is what step 3's
    /// <c>floor(e0 / i)</c> asks for. C#'s <c>/</c> truncates towards zero, and the two disagree on
    /// exactly the values that matter — a negative exponent under an engineering mantissa.
    /// </summary>
    /// <param name="value">The dividend.</param>
    /// <param name="divisor">The divisor; positive (§5 step 6 rejects a zero placeholder count).</param>
    /// <returns>The floored quotient.</returns>
    private static int FloorDivide(int value, int divisor)
    {
        int quotient = value / divisor;
        return value < 0 && quotient * divisor != value ? quotient - 1 : quotient;
    }
}
