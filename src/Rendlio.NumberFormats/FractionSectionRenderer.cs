namespace Rendlio.NumberFormats;

/// <summary>
/// FS-02 §9: a magnitude through a <see cref="SectionKind.Fraction"/> section — the integer part, the
/// nearest fraction the denominator has room for, and what stands in the place of a fraction that is
/// not shown.
/// </summary>
internal static class FractionSectionRenderer
{
    private const string Zero = "0";

    /// <summary>The largest numerator Excel prints over a fixed denominator.</summary>
    private const double LargestFixedNumerator = 32767;

    /// <summary>
    /// The numerator from which Excel prints none over a variable denominator. 999,999,999 it prints.
    /// </summary>
    private const double TooLargeNumerator = int.MaxValue;

    /// <summary>The largest number Excel holds. What a fixed denominator multiplies past it counts as zero.</summary>
    private const double LargestNumber = 9.99999999999999E+307;

    /// <summary>Renders a magnitude through a fraction section (§9).</summary>
    /// <param name="magnitude">The value without its sign.</param>
    /// <param name="section">The section.</param>
    /// <param name="isZero">
    /// Whether an improper fraction rounded to zero, which shows no minus. A section with an integer
    /// part always shows it: −0.02 under <c># ?/?</c> is <c>-0</c>. True as well for a cell full of
    /// <c>#</c>, which has no minus either.
    /// </param>
    /// <returns>The segments.</returns>
    internal static List<OutSegment> Render(double magnitude, FormatSection section, out bool isZero)
    {
        NumberSpec spec = section.Number
            ?? throw new InvalidOperationException(
                $"A {SectionKind.Fraction} section always carries a NumberSpec (FS-02 §5 step 5).");
        FractionSpec geometry = spec.Fraction
            ?? throw new InvalidOperationException(
                $"A {SectionKind.Fraction} section always carries a FractionSpec (FS-02 §5 step 5).");

        // A value the percents carry past a double is a zero here, as in Excel. No comma divides
        // beside a fraction (§4).
        double value = magnitude * Math.Pow(100, spec.PercentCount);
        if (Split(double.IsFinite(value) ? value : 0, geometry) is not Parts parts)
        {
            isZero = true;
            return [new OutFill('#')];
        }

        isZero = !geometry.HasIntegerPart && parts.IsWhole;

        string numeratorShape = Shape(section.Tokens, DigitZone.FracNum);
        string denominatorShape = Shape(section.Tokens, DigitZone.FracDen);

        // A fraction of zero beside an integer part is not shown, unless a `0` in the numerator asks
        // for it. Its place stays empty when the code writes a `?`, and closes up when it does not.
        bool hidden = geometry.HasIntegerPart && parts.IsWhole && !geometry.ZeroForced;
        bool keepsPlace = numeratorShape.Contains('?', StringComparison.Ordinal)
            || denominatorShape.Contains('?', StringComparison.Ordinal);

        // An integer part of zero is shown when no fraction is (`0`), and where the code writes a `0`
        // for it (`0 1/2`). Without it, what separates it from the numerator goes too: `# ?/?` keeps a
        // space for each character, `# #/#` nothing.
        bool wholeShown = parts.Whole != Zero || hidden
            || (parts.IsWhole && numeratorShape.Length > 0 && numeratorShape[0] != '0');
        bool separated = wholeShown || Shape(section.Tokens, DigitZone.Whole).Contains('0', StringComparison.Ordinal);

        string[] whole = NumericFields.Slots(
            section.Tokens,
            DigitZone.Whole,
            spec.IntPlaceholders,
            wholeShown ? parts.Whole : string.Empty);
        if (spec.Grouping)
        {
            whole = NumericFields.Group(whole, section.Culture);
        }

        string[] numerator = NumericFields.Slots(
            section.Tokens,
            DigitZone.FracNum,
            geometry.NumDigits,
            parts.Numerator);
        string[] denominator = DenominatorSlots(
            denominatorShape,
            geometry.FixedDenominator is null ? parts.Denominator : string.Empty);

        int start = section.Tokens.Length;
        int end = 0;
        for (int index = 0; index < section.Tokens.Length; index++)
        {
            switch (section.Tokens[index])
            {
                case DigitToken { Zone: DigitZone.Whole }:
                    start = index + 1;
                    break;

                case DigitToken { Zone: DigitZone.FracNum } when start > index:
                    start = index;
                    break;

                case FractionSlashToken when geometry.FixedDenominator is not null:
                    end = index + 1;
                    break;

                case DigitToken { Zone: DigitZone.FracDen }:
                    end = index;
                    break;

                default:
                    break;
            }
        }

        var writer = new OutSegmentWriter(section.Numerals);
        int wholeIndex = 0;
        int numeratorIndex = 0;
        int denominatorIndex = 0;
        bool beforeNumerator = false;
        for (int index = 0; index < section.Tokens.Length; index++)
        {
            FormatToken token = section.Tokens[index];
            bool blank = hidden && index >= start && index <= end;
            string digits;
            switch (token)
            {
                case DigitToken { Zone: DigitZone.Whole, Placeholder: not '0' } when parts.Whole == Zero && whole[wholeIndex] == Zero:
                    // The one digit no numeral shape reaches: the 0 a `#` prints for a value of zero.
                    writer.Append(Zero);
                    wholeIndex++;
                    beforeNumerator = true;
                    continue;

                case DigitToken { Zone: DigitZone.Whole }:
                    writer.AppendValue(whole[wholeIndex]);
                    wholeIndex++;
                    beforeNumerator = true;
                    continue;

                case DigitToken { Zone: DigitZone.FracNum }:
                    digits = numerator[numeratorIndex];
                    numeratorIndex++;
                    beforeNumerator = false;
                    break;

                case DigitToken { Zone: DigitZone.FracDen }:
                    digits = denominator[denominatorIndex];
                    denominatorIndex++;
                    break;

                case FractionSlashToken:
                    Write(writer, "/", blank, keepsPlace, value: false);
                    continue;

                case LiteralToken literal when blank:
                    Write(writer, literal.Text, blank, keepsPlace, value: false);
                    continue;

                case LiteralToken written when geometry.FixedDenominator is not null && index > 0 && section.Tokens[index - 1] is FractionSlashToken:
                    writer.AppendValue(written.Text);
                    continue;

                case LiteralToken literal when beforeNumerator && !separated:
                    Write(writer, literal.Text, blank: true, numeratorShape is ['?', ..], value: false);
                    continue;

                case LiteralToken literal:
                    writer.Append(literal.Text);
                    continue;

                case PercentToken:
                    writer.Append('%');
                    continue;

                case FillToken fill:
                    writer.Break(new OutFill(fill.Ch));
                    continue;

                case SkipToken when blank ? !keepsPlace : beforeNumerator && !separated && numeratorShape is not ['?', ..]:
                    continue;

                case SkipToken skip:
                    writer.Break(new OutSkip(skip.Ch));
                    continue;

                default:
                    throw new InvalidOperationException(
                        $"A {SectionKind.Fraction} section cannot carry a {token.GetType().Name}; "
                        + "FS-02 §5 step 3 classifies a date field, `@` and `General` into another "
                        + "kind, and step 6 rejects an exponent marker and a decimal point here.");
            }

            Write(writer, digits, blank, keepsPlace, value: true);
        }

        return writer.Complete();
    }

    /// <summary>Text, or the room it would have taken, or nothing.</summary>
    private static void Write(OutSegmentWriter writer, string text, bool blank, bool keepsPlace, bool value)
    {
        if (!blank)
        {
            if (value)
            {
                writer.AppendValue(text);
            }
            else
            {
                writer.Append(text);
            }

            return;
        }

        if (keepsPlace)
        {
            foreach (char character in text)
            {
                if (character == ' ')
                {
                    writer.Append(character);
                }
                else
                {
                    // Any digit's room is a zero's.
                    writer.Break(new OutSkip(char.IsAsciiDigit(character) || character == NumericFields.Pad ? '0' : character));
                }
            }
        }
    }

    /// <summary>
    /// §9 steps 1–4: the integer part, the numerator and the denominator, or null when the numerator is
    /// one Excel prints as a cell full of <c>#</c>.
    /// </summary>
    private static Parts? Split(double magnitude, FractionSpec geometry)
    {
        double floor = geometry.HasIntegerPart ? Math.Floor(magnitude) : 0;
        double rest = magnitude - floor;
        double numerator;
        double denominator;
        if (geometry.FixedDenominator is int fixedDenominator)
        {
            denominator = fixedDenominator;
            numerator = Math.Floor((rest * fixedDenominator) + 0.5);
            if (!(numerator <= LargestNumber))
            {
                numerator = 0;
            }

            if (numerator > LargestFixedNumerator && !(geometry.HasIntegerPart && numerator == denominator))
            {
                return null;
            }
        }
        else
        {
            (numerator, denominator) = Approximate(rest, Math.Pow(10, Math.Min(geometry.DenDigits, 15)) - 1);
            if (numerator >= TooLargeNumerator)
            {
                return null;
            }
        }

        if (geometry.HasIntegerPart && numerator == denominator)
        {
            floor++;
            numerator = 0;
        }

        return new Parts(Digits(floor), Digits(numerator), Digits(denominator));
    }

    private static string Digits(double value) =>
        value == 0 ? Zero : Decimal15.FromDouble(value).IntegerDigits();

    /// <summary>
    /// The last convergent of the continued fraction whose denominator the code has room for.
    /// </summary>
    /// <remarks>
    /// In doubles, because that is what Excel does and it shows: 0.81 under <c>??/??</c> is
    /// <c>64/79</c> there, where exact arithmetic ends at 17/21. Read on 1,020 cells.
    /// </remarks>
    private static (double Numerator, double Denominator) Approximate(double value, double limit)
    {
        (double n0, double d0, double n1, double d1) = (0, 1, 1, 0);
        double rest = value;
        while (true)
        {
            double term = Math.Floor(rest);
            double numerator = (term * n1) + n0;
            double denominator = (term * d1) + d0;

            // Both exits are written so that a NaN leaves too.
            if (!(denominator <= limit))
            {
                break;
            }

            (n0, d0, n1, d1) = (n1, d1, numerator, denominator);
            double remainder = rest - term;
            if (!(remainder > 0))
            {
                break;
            }

            rest = 1 / remainder;
        }

        return (n1, d1);
    }

    /// <summary>
    /// The denominator's digits in their placeholders: from the left when the first one is a
    /// <c>?</c>, and to the right otherwise. That is Excel's, and 1/2 under <c># ?/?0</c> is
    /// <c>1/20</c> with it.
    /// </summary>
    private static string[] DenominatorSlots(string shape, string digits)
    {
        string[] slots = new string[shape.Length];
        int offset = shape.StartsWith('?') ? 0 : Math.Max(0, shape.Length - digits.Length);
        for (int index = 0; index < shape.Length; index++)
        {
            int position = index - offset;
            slots[index] = position >= 0 && position < digits.Length
                ? digits[position].ToString()
                : NumericFields.PadFor(shape[index]);
        }

        return slots;
    }

    private static string Shape(FormatToken[] tokens, DigitZone zone) =>
        string.Concat(tokens.OfType<DigitToken>().Where(token => token.Zone == zone).Select(static token => token.Placeholder));

    /// <summary>The three numbers, as digits.</summary>
    private readonly record struct Parts(string Whole, string Numerator, string Denominator)
    {
        internal bool IsWhole => Numerator == Zero;
    }
}
