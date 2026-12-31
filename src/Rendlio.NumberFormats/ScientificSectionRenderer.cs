using System.Globalization;

namespace Rendlio.NumberFormats;

/// <summary>
/// FS-02 §8: a magnitude through a <see cref="SectionKind.Scientific"/> section. The exponent is a
/// multiple of the number of integer placeholders, and the mantissa follows §7's digit rules.
/// </summary>
/// <remarks>Neither a comma nor a <c>%</c> scales here: Excel prints the one not at all, the other as it stands.</remarks>
internal static class ScientificSectionRenderer
{
    /// <summary>Renders a magnitude through a scientific section (§8).</summary>
    /// <param name="magnitude">The value without its sign.</param>
    /// <param name="section">The section.</param>
    /// <returns>The segments.</returns>
    internal static List<OutSegment> Render(double magnitude, FormatSection section)
    {
        NumberSpec spec = section.Number
            ?? throw new InvalidOperationException(
                $"A {SectionKind.Scientific} section always carries a NumberSpec (FS-02 §5 step 5).");

        (Decimal15 mantissa, int exponent) = Normalise(
            Decimal15.FromDouble(magnitude),
            spec.IntPlaceholders,
            spec.FracPlaceholders);

        // A zero fills every integer placeholder: 0 under `##0.0E+0` is `000.0E+0`.
        string[] slots = NumericFields.Slots(
            section.Tokens,
            DigitZone.Whole,
            spec.IntPlaceholders,
            mantissa.IsZero ? new string('0', spec.IntPlaceholders) : mantissa.IntegerDigits());

        if (spec.Grouping)
        {
            slots = NumericFields.Group(slots, section.Culture);
        }

        string fraction = mantissa.FractionDigits(spec.FracPlaceholders);
        int significant = NumericFields.SignificantFractionDigits(mantissa);
        string[] exponentSlots = NumericFields.Slots(
            section.Tokens,
            DigitZone.Exp,
            spec.ExpDigits,
            Math.Abs(exponent).ToString(CultureInfo.InvariantCulture));

        var writer = new OutSegmentWriter(section.Numerals);
        int wholeIndex = 0;
        int fractionIndex = 0;
        int exponentIndex = 0;
        string sign = string.Empty;

        foreach (FormatToken token in section.Tokens)
        {
            switch (token)
            {
                case DigitToken { Zone: DigitZone.Whole }:
                    writer.AppendValue(slots[wholeIndex]);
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
                    // The sign stands at the first digit: `0.0E+ 0` prints `1.2E +7`.
                    writer.Append(sign);
                    sign = string.Empty;
                    writer.AppendValue(exponentSlots[exponentIndex]);
                    exponentIndex++;
                    break;

                case ExponentToken marker:
                    writer.Append(marker.Marker);
                    sign = exponent < 0 ? "-" : marker.AlwaysSign ? "+" : string.Empty;
                    if (spec.ExpDigits == 0)
                    {
                        writer.Append(sign);
                        writer.AppendValue(exponentSlots[0]);
                    }

                    break;

                case DecimalPointToken:
                    writer.Append(section.Culture.DecimalSep);
                    break;

                case PercentToken:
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

    /// <summary>§8 steps 1–5: the rounded mantissa and its exponent.</summary>
    private static (Decimal15 Mantissa, int Exponent) Normalise(
        Decimal15 value,
        int integerPlaceholders,
        int fractionPlaceholders)
    {
        if (value.IsZero)
        {
            return (Decimal15.Zero, 0);
        }

        // With no integer placeholder (`.0E+0`) the mantissa is below 1: 12200000 is `.1E+8`.
        int step = Math.Max(integerPlaceholders, 1);
        int exponent = integerPlaceholders == 0
            ? value.MagnitudeExponent + 1
            : step * FloorDivide(value.MagnitudeExponent, step);
        Decimal15 mantissa = value
            .MultiplyByPowerOfTen(-exponent)
            .RoundToFractionDigits(fractionPlaceholders);

        // Rounding can carry the mantissa to the next power of ten, and only onto it exactly.
        if (mantissa.CompareTo(Decimal15.One.MultiplyByPowerOfTen(integerPlaceholders)) >= 0)
        {
            mantissa = mantissa
                .MultiplyByPowerOfTen(-step)
                .RoundToFractionDigits(fractionPlaceholders);
            exponent += step;
        }

        return (mantissa, exponent);
    }

    private static int FloorDivide(int value, int divisor)
    {
        int quotient = value / divisor;
        return value < 0 && quotient * divisor != value ? quotient - 1 : quotient;
    }
}
