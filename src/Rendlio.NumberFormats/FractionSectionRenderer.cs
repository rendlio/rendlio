using System.Globalization;
using System.Numerics;

namespace Rendlio.NumberFormats;

/// <summary>
/// FS-02 §9's render steps for a <see cref="SectionKind.Fraction"/> section: the integer split, the
/// fixed-denominator rounding, the continued-fraction search for a variable denominator, the
/// blanked fraction area, and §9 step 5's padding.
/// </summary>
/// <remarks>
/// <para><b>The rational work is exact, in <see cref="BigInteger"/>, never in doubles.</b> §9 step
/// 3.1 says so — "exact decimal → rational on the 15-digit value" — and it is not a nicety: the
/// convergent and the semiconvergent of step 3.4 are compared by <em>closeness to
/// <c>f</c></em>, and two candidates a few units in the last place apart are exactly the case a
/// binary comparison gets wrong. So <c>f</c> enters the loop as a pair of integers taken off the
/// <see cref="Decimal15"/> triple, every step is integer arithmetic, and the comparison is a
/// cross-multiplication rather than a subtraction of two quotients.</para>
/// <para><b>The equidistant tie is OPEN-2.</b> Step 3.4 ends "on an exact tie choose the smaller
/// denominator (tie behaviour fixture-verified, OPEN-2)". That rule ships as written and is cited
/// at the comparison itself; what Excel does with a true tie is what the OPEN-2 probe measures.</para>
/// <para><b>Emission is §7's.</b> The integer part and the numerator are §7 step 6's right-to-left
/// assignment (which is what makes a numerator's <c>?</c> pads land on the left, step 5's rule),
/// the sign is §7 step 8's, and both live in <see cref="NumericFields"/> so §7, §8 and §9 cannot
/// drift apart. Only the denominator is this section's own: step 5 pads it on the right, except that
/// a <c>0</c> placeholder pulls the digit run over to cover it (OPEN-20).</para>
/// </remarks>
internal static class FractionSectionRenderer
{
    /// <summary>Renders a number through a fraction section (§9 steps 1–6).</summary>
    /// <param name="value">The cell's value, already negated by §6 where that applies.</param>
    /// <param name="section">The selected section. Its <see cref="FormatSection.Kind"/> is
    /// <see cref="SectionKind.Fraction"/>, so §5 step 5 gave it a <see cref="NumberSpec"/> carrying
    /// a <see cref="FractionSpec"/>.</param>
    /// <returns>The display segments, in FS-02 §18's canonical form.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="value"/> is not finite. FS-01 §4.3 admits only a round-trip finite parse into
    /// a numeric cell, so reaching this is a broken caller contract rather than a hostile file.
    /// </exception>
    internal static List<OutSegment> Render(double value, FormatSection section)
    {
        NumberSpec spec = section.Number
            ?? throw new InvalidOperationException(
                $"A {SectionKind.Fraction} section always carries a NumberSpec (FS-02 §5 step 5).");
        FractionSpec geometry = spec.Fraction
            ?? throw new InvalidOperationException(
                $"A {SectionKind.Fraction} section always carries a FractionSpec (FS-02 §5 step 5).");

        // §9 works on `v'`, which is §7 steps 1–4's value: the one exact power-of-ten shift the
        // trailing commas and the percents compose into.
        Decimal15 scaled = Decimal15.FromDouble(value)
            .MultiplyByPowerOfTen((2 * spec.PercentCount) - (3 * spec.ScaleCommas));

        int slash = Array.FindIndex(section.Tokens, static token => token is FractionSlashToken);
        int fixedIndex = FixedDenominatorIndex(section.Tokens, slash);
        Parts parts = Split(scaled.Abs(), geometry, DenominatorOf(section.Tokens, fixedIndex, geometry));

        // §7 step 8 through OPEN-17's shipped reading: the sign belongs to the value being
        // rendered, and a fraction whose integer part and numerator are both zero renders a zero —
        // so `# 0/0` on −0.02 is `0/1`, exactly as `0.0` on −0.04 is `0.0`.
        bool negative = scaled.IsNegative && !(parts.Whole.IsZero && parts.Numerator.IsZero);

        // §9 step 4. A numerator of zero blanks the whole fraction area unless a `0` placeholder
        // forces it — `5` under `# ?/?` is `5` and a blank run, `5` under `# 0/0` is `5 0/1`. The
        // step names `?` and `0`; a `#`-spelled fraction is simply not forced, and blanking it
        // reserves the width of the characters the code wrote, which is what the rule is for.
        bool blanked = parts.Numerator.IsZero && !geometry.ZeroForced;

        string[] wholeSlots = NumericFields.Slots(
            section.Tokens,
            DigitZone.Whole,
            spec.IntPlaceholders,
            Digits(parts.Whole));
        int wholeDigitCount = NumericFields.DigitCount(wholeSlots);
        wholeSlots = NumericFields.GroupAndSign(
            wholeSlots,
            spec.Grouping,
            section.Culture,
            negative,
            wholeDigitCount);

        string[] numeratorSlots = NumericFields.Slots(
            section.Tokens,
            DigitZone.FracNum,
            geometry.NumDigits,
            Digits(parts.Numerator));
        string[] denominatorSlots = DenominatorSlots(
            section.Tokens,
            geometry.DenDigits,
            geometry.FixedDenominator is null ? Digits(parts.Denominator) : string.Empty);

        // §7 step 8's main clause — "immediately before the first character of the numeric core" —
        // is what places the sign when no integer digit is shown. Its parenthetical glosses the
        // clause for §7's own shapes ("first integer digit, or the decimal point when no integer
        // digit"), and a fraction has a third: `# ?/?` on −0.5 shows nothing before the numerator.
        // The numerator's first digit is therefore the site, and dropping the minus for want of one
        // the parenthetical names would be a wrong value with no W21xx code to report it — which
        // FS-00 §3's no-silent-approximation rule forbids. OPEN-16 carries the measurement: it owns
        // step 8's placement where the parenthetical does not reach, and its probe now covers this
        // shape beside §7's `?`-pad one.
        bool signPending = negative && wholeDigitCount == 0;
        bool signAtPoint = signPending
            && Array.Exists(section.Tokens, static token => token is DecimalPointToken);
        if (signPending && !signAtPoint)
        {
            numeratorSlots = NumericFields.GroupAndSign(
                numeratorSlots,
                grouping: false,
                section.Culture,
                negative: true,
                NumericFields.DigitCount(numeratorSlots));
        }

        return Emit(
            section,
            geometry,
            slash,
            fixedIndex,
            blanked,
            signAtPoint,
            wholeSlots,
            numeratorSlots,
            denominatorSlots);
    }

    /// <summary>Walks the token stream, emitting each field where its placeholders sit.</summary>
    private static List<OutSegment> Emit(
        FormatSection section,
        FractionSpec geometry,
        int slash,
        int fixedIndex,
        bool blanked,
        bool signAtPoint,
        string[] wholeSlots,
        string[] numeratorSlots,
        string[] denominatorSlots)
    {
        FormatToken[] tokens = section.Tokens;
        (int start, int end) = FractionArea(tokens, slash, fixedIndex);
        var writer = new OutSegmentWriter();
        bool signPending = signAtPoint;
        int wholeIndex = 0;
        int numeratorIndex = 0;
        int denominatorIndex = 0;

        for (int index = 0; index < tokens.Length; index++)
        {
            FormatToken token = tokens[index];
            if (blanked && index >= start && index <= end)
            {
                Blank(writer, token, section.Culture);
                continue;
            }

            switch (token)
            {
                case DigitToken { Zone: DigitZone.Whole }:
                    writer.Append(wholeSlots[wholeIndex]);
                    wholeIndex++;
                    break;

                case DigitToken { Zone: DigitZone.FracNum }:
                    writer.Append(numeratorSlots[numeratorIndex]);
                    numeratorIndex++;
                    break;

                case DigitToken { Zone: DigitZone.FracDen }:
                    writer.Append(denominatorSlots[denominatorIndex]);
                    denominatorIndex++;
                    break;

                case FractionSlashToken:
                    if (geometry.NumDigits == 0)
                    {
                        // OPEN-18's shape in the numerator: `0 /?` writes a fraction whose numerator
                        // has no placeholder to land on. Dropping the digits would be a wrong value
                        // nothing reported, so they are emitted where the numerator would have been.
                        writer.Append(numeratorSlots[0]);
                    }

                    writer.Append('/');
                    break;

                case DecimalPointToken:
                    if (signPending)
                    {
                        writer.Append(NumericFields.Minus);
                        signPending = false;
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
                        $"A {SectionKind.Fraction} section cannot carry a {token.GetType().Name}; "
                        + "FS-02 §5 step 3 classifies a date field, `@` and `General` into another "
                        + "kind, and step 6 rejects an exponent marker beside a fraction slash.");
            }
        }

        return writer.Complete();
    }

    /// <summary>
    /// §9 steps 1–3: the integer part, the numerator and the denominator, carries included.
    /// </summary>
    /// <param name="magnitude">Step 1's <c>a</c> — <c>|v'|</c>.</param>
    /// <param name="geometry">The section's fraction geometry.</param>
    /// <param name="fixedDenominator">The literal denominator, or null for step 3's search.</param>
    /// <returns>The three parts, all non-negative.</returns>
    private static Parts Split(Decimal15 magnitude, FractionSpec geometry, BigInteger? fixedDenominator)
    {
        // Step 1. Without an integer part the whole value goes into the fraction (step 6's improper
        // mode); with one, the value splits at its floor.
        (BigInteger numerator, BigInteger denominator) = Rational(magnitude);
        BigInteger whole = BigInteger.Zero;
        if (geometry.HasIntegerPart)
        {
            whole = BigInteger.Parse(
                magnitude.IntegerDigits() is { Length: > 0 } integer ? integer : "0",
                CultureInfo.InvariantCulture);
            numerator -= whole * denominator;
        }

        BigInteger best;
        BigInteger bestDenominator;
        if (fixedDenominator is BigInteger fixedValue)
        {
            // Step 2.
            best = RoundHalfAway(numerator * fixedValue, denominator);
            bestDenominator = fixedValue;
        }
        else
        {
            // Step 3.
            BigInteger limit = BigInteger.Pow(10, geometry.DenDigits) - BigInteger.One;
            (best, bestDenominator) = Approximate(numerator, denominator, limit);
        }

        // Steps 2 and 3.5's carry, which only an integer part can receive. OPEN-19 owns the improper
        // case: step 6 puts the whole value in the fraction and leaves the carry nowhere to go, so
        // it does not run there and `?/2` on 0.8 renders `2/2` rather than losing the value to a
        // carry no placeholder shows.
        if (geometry.HasIntegerPart && !best.IsZero && best == bestDenominator)
        {
            whole += BigInteger.One;
            best = BigInteger.Zero;
        }

        return new Parts(whole, best, bestDenominator);
    }

    /// <summary>
    /// §9 step 3's continued-fraction search: the convergents of <c>f</c> up to the denominator
    /// budget, then the largest semiconvergent past the one that broke it, then whichever of the
    /// two is closer.
    /// </summary>
    /// <param name="fractionNumerator">Step 3.1's <c>x</c>, as an exact non-negative rational.</param>
    /// <param name="fractionDenominator">Its denominator; positive.</param>
    /// <param name="limit">Step 3's <c>Dmax = 10^DenDigits − 1</c>.</param>
    /// <returns>The best rational approximation under the budget.</returns>
    private static (BigInteger Numerator, BigInteger Denominator) Approximate(
        BigInteger fractionNumerator,
        BigInteger fractionDenominator,
        BigInteger limit)
    {
        // Step 3.1.
        BigInteger p0 = BigInteger.Zero;
        BigInteger q0 = BigInteger.One;
        BigInteger p1 = BigInteger.One;
        BigInteger q1 = BigInteger.Zero;
        BigInteger xn = fractionNumerator;
        BigInteger xd = fractionDenominator;
        bool overBudget = false;

        // Step 3.2. Every value here is non-negative, so integer division is the floor step 3.2
        // asks for, and the remainder decides exactness without a second comparison.
        while (true)
        {
            var term = BigInteger.Divide(xn, xd);
            BigInteger p2 = (term * p1) + p0;
            BigInteger q2 = (term * q1) + q0;
            if (q2 > limit)
            {
                overBudget = true;
                break;
            }

            (p0, q0, p1, q1) = (p1, q1, p2, q2);
            BigInteger remainder = xn - (term * xd);
            if (remainder.IsZero)
            {
                break;
            }

            (xn, xd) = (xd, remainder);
        }

        if (!overBudget)
        {
            return (p1, q1);
        }

        // Step 3.3. The first term always fits — its q2 is 1 and Dmax is at least 9 — so the loop
        // has shifted at least once by the time it can break, and q1 is at least 1 here.
        BigInteger j = (limit - q0) / q1;
        BigInteger semiconvergentNumerator = p0 + (j * p1);
        BigInteger semiconvergentDenominator = q0 + (j * q1);

        // Step 3.4, by cross-multiplication rather than by subtracting two quotients: comparing
        // |p1/q1 − f| against |ps/qs − f| is comparing |p1·fd − fn·q1|·qs against |ps·fd − fn·qs|·q1
        // once both sides are multiplied by the positive q1·qs·fd.
        BigInteger convergentDistance = BigInteger.Abs(
            (p1 * fractionDenominator) - (fractionNumerator * q1)) * semiconvergentDenominator;
        BigInteger semiconvergentDistance = BigInteger.Abs(
            (semiconvergentNumerator * fractionDenominator)
            - (fractionNumerator * semiconvergentDenominator)) * q1;

        int comparison = convergentDistance.CompareTo(semiconvergentDistance);
        if (comparison != 0)
        {
            return comparison < 0
                ? (p1, q1)
                : (semiconvergentNumerator, semiconvergentDenominator);
        }

        // OPEN-2: "on an exact tie choose the smaller denominator (tie behaviour fixture-verified)".
        // The rule ships as step 3.4 writes it; what Excel picks for a true tie is what the OPEN-2
        // probe measures, and this is the site that moves if it picks the other one.
        return q1 <= semiconvergentDenominator
            ? (p1, q1)
            : (semiconvergentNumerator, semiconvergentDenominator);
    }

    /// <summary>
    /// §9 step 5's denominator field: the digit run left-aligned but shifted right far enough to
    /// cover the rightmost <c>0</c>, every placeholder it does not reach padding per its own
    /// character, and the surplus run at the rightmost placeholder.
    /// </summary>
    /// <param name="tokens">The section's tokens.</param>
    /// <param name="placeholderCount">How many denominator placeholders the code wrote.</param>
    /// <param name="digits">The denominator's digits, empty when a literal carries them.</param>
    /// <returns>What each placeholder emits, in source order.</returns>
    /// <remarks>
    /// <para>Step 5 states the side for <c>?</c> only — "denominator <c>?</c> pads on the right
    /// (alignment)" — and a <c>0</c> is not a blank but a digit, so leaving one <em>after</em> the
    /// digits to pad prints a different number: <c>1/2</c> under <c>?/00</c> as <c>1/20</c>. That is
    /// a wrong value with no W21xx code to report it, which FS-00 §3's no-silent-approximation rule
    /// forbids, so the digit run's right edge sits at or past the rightmost <c>0</c>.</para>
    /// <para><b>Located, not counted.</b> What forces a digit into a slot is a <c>0</c> sitting
    /// there, which is not the same as how many <c>0</c>s the field has: <c>?0</c> has one forced
    /// zero and one digit, so a count-based pad leaves the digit in slot 0 and the <c>0</c> in slot
    /// 1 pads — printing <c>1/20</c>, the very value this method exists to prevent.</para>
    /// <para><b>OPEN-20</b> owns how far the run shifts and what the slots left of it emit. The
    /// minimal shift ships, each remaining placeholder padding per its own character (step 5's own
    /// vocabulary: <c>?</c> a space, <c>#</c> nothing, <c>0</c> a zero), so <c>?/?0</c> on 0.5 is
    /// <c>1/·2</c> and <c>#/#0</c> is <c>1/2</c>; right-aligning the whole field whenever it carries
    /// a <c>0</c> would print <c>1/02</c> for both and would move <c>?/0?</c> as well. Both readings
    /// keep the value, which is why the choice is an open decision rather than a bug.</para>
    /// <para>The surplus branch is <b>defensive</b>: <see cref="Approximate"/> caps a variable
    /// denominator at <c>Dmax = 10^DenDigits − 1</c> and a fixed one arrives here as an empty string,
    /// so no denominator reaches this method with more digits than placeholders. It is kept because
    /// nothing in the signature says so.</para>
    /// </remarks>
    private static string[] DenominatorSlots(FormatToken[] tokens, int placeholderCount, string digits)
    {
        if (placeholderCount == 0)
        {
            return [digits];
        }

        int lastForced = -1;
        int slot = 0;
        foreach (FormatToken token in tokens)
        {
            if (token is not DigitToken { Zone: DigitZone.FracDen } digit)
            {
                continue;
            }

            if (digit.Placeholder == '0')
            {
                lastForced = slot;
            }

            slot++;
        }

        // The smallest shift that puts the run's last digit at or past the rightmost `0`.
        int offset = Math.Max(0, lastForced + 1 - digits.Length);
        string[] slots = new string[placeholderCount];
        int index = 0;
        foreach (FormatToken token in tokens)
        {
            if (token is not DigitToken { Zone: DigitZone.FracDen } digit)
            {
                continue;
            }

            int position = index - offset;
            slots[index] = position >= 0 && position < digits.Length
                ? index == placeholderCount - 1 ? digits[position..] : digits[position..(position + 1)]
                : NumericFields.PadFor(digit.Placeholder);
            index++;
        }

        return slots;
    }

    /// <summary>
    /// The token span §9 step 4 blanks: everything after the integer placeholders through the end
    /// of the denominator — "the whole fraction area (numerator, <c>/</c>, denominator, surrounding
    /// <c>?</c>)". §18 row 23 is what pins the span's left edge: <c>5</c> under <c>#&#160;?/?</c>
    /// emits four skips, and the first of them is the literal space between the <c>#</c> and the
    /// numerator.
    /// </summary>
    /// <param name="tokens">The section's tokens.</param>
    /// <param name="slash">The fraction separator's index.</param>
    /// <param name="fixedIndex">The fixed denominator's literal index, or −1.</param>
    /// <returns>The inclusive span.</returns>
    private static (int Start, int End) FractionArea(FormatToken[] tokens, int slash, int fixedIndex)
    {
        int start = 0;
        int end = Math.Max(slash, fixedIndex);
        for (int index = 0; index < tokens.Length; index++)
        {
            switch (tokens[index])
            {
                case DigitToken { Zone: DigitZone.Whole }:
                    start = index + 1;
                    break;

                case DigitToken { Zone: DigitZone.FracDen }:
                    end = index;
                    break;

                default:
                    break;
            }
        }

        return (start, end);
    }

    /// <summary>
    /// One blanked token: an <see cref="OutSkip"/> per character it would have drawn, so the column
    /// keeps the width the fraction would have taken (§9 step 4, §17).
    /// </summary>
    /// <param name="writer">Where the segments go.</param>
    /// <param name="token">The token being blanked.</param>
    /// <param name="culture">The section culture, whose separator a decimal point would have drawn.</param>
    private static void Blank(OutSegmentWriter writer, FormatToken token, CultureSpec culture)
    {
        switch (token)
        {
            case DigitToken digit:
                writer.Break(new OutSkip(digit.Placeholder));
                break;

            case FractionSlashToken:
                writer.Break(new OutSkip('/'));
                break;

            case PercentToken:
                writer.Break(new OutSkip('%'));
                break;

            case DecimalPointToken:
                Blank(writer, culture.DecimalSep);
                break;

            case LiteralToken literal:
                Blank(writer, literal.Text);
                break;

            case SkipToken skip:
                // Already a skip of that character; blanking it is the identity.
                writer.Break(new OutSkip(skip.Ch));
                break;

            case FillToken fill:
                // A fill is resolved by width rather than by glyphs (§17), and replacing it with one
                // skip would narrow the area the blanking exists to keep. It stays a fill.
                writer.Break(new OutFill(fill.Ch));
                break;

            default:
                throw new InvalidOperationException(
                    $"A {SectionKind.Fraction} section cannot carry a {token.GetType().Name}; "
                    + "FS-02 §5 step 3 classifies a date field, `@` and `General` into another "
                    + "kind, and step 6 rejects an exponent marker beside a fraction slash.");
        }
    }

    private static void Blank(OutSegmentWriter writer, string text)
    {
        foreach (char character in text)
        {
            writer.Break(new OutSkip(character));
        }
    }

    /// <summary>
    /// Where the fixed denominator's digits sit in the token stream. §4 admits the digits 1–9 only
    /// as a run immediately after a fraction slash, so the scanner emits them as the very next
    /// token — which is what makes this a lookup rather than a search.
    /// </summary>
    /// <param name="tokens">The section's tokens.</param>
    /// <param name="slash">The fraction separator's index.</param>
    /// <returns>The index, or −1 when the denominator is written with placeholders.</returns>
    private static int FixedDenominatorIndex(FormatToken[] tokens, int slash)
    {
        int next = slash + 1;
        return next > 0 && next < tokens.Length
            && tokens[next] is LiteralToken literal
            && literal.Text.Length > 0
            && literal.Text.All(static character => character is >= '0' and <= '9')
                ? next
                : -1;
    }

    /// <summary>
    /// Step 2's <c>den</c>, read from the code's own digits. <see cref="FractionSpec.FixedDenominator"/>
    /// is an <see cref="int"/> and the tokenizer clamps a run of ten or more digits into it, so a
    /// denominator past that would round the numerator against a value the cell never shows. The
    /// literal is the denominator the section prints, so it is the one the arithmetic uses.
    /// </summary>
    /// <param name="tokens">The section's tokens.</param>
    /// <param name="fixedIndex">The fixed denominator's literal index, or −1.</param>
    /// <param name="geometry">The compiled geometry.</param>
    /// <returns>The denominator, or null when step 3's search decides it.</returns>
    private static BigInteger? DenominatorOf(FormatToken[] tokens, int fixedIndex, FractionSpec geometry)
    {
        if (geometry.FixedDenominator is not int compiled)
        {
            return null;
        }

        return fixedIndex >= 0 && tokens[fixedIndex] is LiteralToken literal
            ? BigInteger.Parse(literal.Text, CultureInfo.InvariantCulture)
            : compiled;
    }

    /// <summary>
    /// A non-negative <see cref="Decimal15"/> as an exact rational (§9 step 3.1's "exact decimal →
    /// rational on the 15-digit value").
    /// </summary>
    /// <param name="value">The value; not negative.</param>
    /// <returns>The numerator and a positive denominator.</returns>
    private static (BigInteger Numerator, BigInteger Denominator) Rational(Decimal15 value)
    {
        if (value.IsZero)
        {
            return (BigInteger.Zero, BigInteger.One);
        }

        var digits = BigInteger.Parse(value.Digits, CultureInfo.InvariantCulture);
        return value.Exponent >= 0
            ? (digits * BigInteger.Pow(10, value.Exponent), BigInteger.One)
            : (digits, BigInteger.Pow(10, -value.Exponent));
    }

    /// <summary>
    /// <c>roundHalfAway(numerator / denominator)</c> for non-negative operands (§9 step 2), which is
    /// <c>floor((2·numerator + denominator) / (2·denominator))</c>.
    /// </summary>
    /// <param name="numerator">The dividend; not negative.</param>
    /// <param name="denominator">The divisor; positive.</param>
    /// <returns>The rounded quotient.</returns>
    private static BigInteger RoundHalfAway(BigInteger numerator, BigInteger denominator) =>
        ((2 * numerator) + denominator) / (2 * denominator);

    /// <summary>
    /// A non-negative integer's digits, empty when it is zero — which is what §7 step 6's "if the
    /// integer part is zero … no integer digit is emitted" reads, and what a zero numerator hands
    /// the field it is about to blank.
    /// </summary>
    private static string Digits(BigInteger value) =>
        value.IsZero ? string.Empty : value.ToString(CultureInfo.InvariantCulture);

    /// <summary>§9's three parts, all non-negative; the sign is §7 step 8's.</summary>
    /// <param name="Whole">Step 1's <c>i</c>, carries included.</param>
    /// <param name="Numerator">Step 2's or step 3's numerator.</param>
    /// <param name="Denominator">The denominator those steps chose.</param>
    private readonly record struct Parts(BigInteger Whole, BigInteger Numerator, BigInteger Denominator);
}
