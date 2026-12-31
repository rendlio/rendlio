namespace Rendlio.NumberFormats;

/// <summary>
/// FS-02 §7: a magnitude through a plain <see cref="SectionKind.Number"/> section — trailing-comma and
/// percent scaling, half-away rounding, digits, grouping, and the literals between them.
/// </summary>
/// <remarks>
/// Every arithmetic step is exact arithmetic on 15 significant decimal digits, never on doubles: that
/// is what reproduces Excel's display. Scaling by commas and percents is one shift by a power of ten.
/// </remarks>
internal static class NumberSectionRenderer
{
    /// <summary>Renders a magnitude through a plain numeric section (§7).</summary>
    /// <param name="magnitude">The value without its sign.</param>
    /// <param name="section">The section.</param>
    /// <param name="isZero">
    /// Whether the rounded value is zero: such a number shows no minus (−0.04 under <c>0.0</c> is
    /// <c>0.0</c>).
    /// </param>
    /// <returns>The segments.</returns>
    internal static List<OutSegment> Render(double magnitude, FormatSection section, out bool isZero)
    {
        NumberSpec spec = section.Number
            ?? throw new InvalidOperationException(
                $"A {SectionKind.Number} section always carries a NumberSpec (FS-02 §5 step 5).");

        Decimal15 rounded = Decimal15.FromDouble(magnitude)
            .MultiplyByPowerOfTen((2 * spec.PercentCount) - (3 * spec.ScaleCommas))
            .RoundToFractionDigits(spec.FracPlaceholders);
        isZero = rounded.IsZero;

        string[] slots = NumericFields.Slots(
            section.Tokens,
            DigitZone.Whole,
            spec.IntPlaceholders,
            rounded.IntegerDigits());
        if (spec.Grouping)
        {
            slots = NumericFields.Group(slots, section.Culture);
        }

        string fraction = rounded.FractionDigits(spec.FracPlaceholders);
        int significant = NumericFields.SignificantFractionDigits(rounded);

        var writer = new OutSegmentWriter(section.Numerals);
        int wholeIndex = 0;
        int fractionIndex = 0;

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

                case DecimalPointToken:
                    if (spec.IntPlaceholders == 0)
                    {
                        // `.00` has no integer placeholder, and the integer digits stand before the
                        // point all the same: 1234.5 is `1234.50`.
                        writer.AppendValue(slots[0]);
                    }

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
                        $"A {SectionKind.Number} section cannot carry a {token.GetType().Name}; "
                        + "FS-02 §5 step 3 classifies an exponent marker, a fraction slash, a date "
                        + "field, `@` and `General` into another kind.");
            }
        }

        return writer.Complete();
    }
}
