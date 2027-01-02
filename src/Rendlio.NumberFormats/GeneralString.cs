using System.Globalization;

namespace Rendlio.NumberFormats;

/// <summary>
/// FS-02 §11's <c>General</c> algorithm, numbered exactly as the section numbers it. Produces the
/// display string for a value under numFmtId 0, under a <c>General</c> token at its position inside
/// a larger section (§4), and for the numeric→text substitution §3 and §12 rule 4 consume.
/// </summary>
/// <remarks>
/// <para>Three branches and one budget. The value's magnitude picks the branch — integer, plain
/// decimal, or scientific — and every branch spends the same
/// <see cref="NumberFormatLimits.GeneralCharacterBudget"/> characters on digits and the decimal
/// point. All arithmetic is <see cref="Decimal15"/>'s, so nothing rounds twice in binary.</para>
/// <para>In a column too narrow for that string Excel spends as many characters as the column holds
/// (<see cref="Within"/>). Which column that is, and how many it holds, is layout's to say (FS-03 §8.1).</para>
/// </remarks>
internal static class GeneralString
{
    /// <summary>
    /// §11 step 4's lower bound on the plain-decimal branch: the first significant digit must sit at
    /// <c>10⁻⁴</c> or above. Below it a value is written out only when all its digits fit (step 5).
    /// </summary>
    private const int SmallestPlainMagnitude = -4;

    /// <summary>The step-1 answer, and the digit a value below 1 leads with (step 4.1).</summary>
    internal const string Zero = "0";

    // The most characters Excel gives one text.
    private const int LongestText = 255;

    /// <summary>Renders a value per §11.</summary>
    /// <param name="value">A finite value. Callers reach this through
    /// <see cref="INumberFormatEngine.Format"/>, which rejects a non-finite Number at the boundary.</param>
    /// <param name="culture">
    /// The section culture (§15). Its <c>DecimalSep</c> is the decimal point this algorithm emits:
    /// §15 makes the section culture's separator the section's, and §16 says the section culture
    /// localises separators for the built-in codes — of which numFmtId 0 is <c>General</c> itself.
    /// </param>
    /// <returns>The display string.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="culture"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is NaN or infinite.</exception>
    internal static string Render(double value, CultureSpec culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        return Signed(value, culture, NumberFormatLimits.GeneralCharacterBudget)
            ?? throw new InvalidOperationException("FS-02 §11 writes every value in eleven characters.");
    }

    /// <summary>The string of a column that holds fewer characters than §11's string has.</summary>
    /// <param name="value">A finite value.</param>
    /// <param name="culture">The section culture (§15).</param>
    /// <param name="characters">
    /// How many characters the column holds beside a minus. A column that holds none is asked for one all the same,
    /// except by a negative value and by one below 10⁻⁴.
    /// </param>
    /// <returns>The string, or <see langword="null"/> for a number that prints as <c>#</c> there.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="culture"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is NaN or infinite.</exception>
    internal static string? Within(double value, CultureSpec culture, int characters)
    {
        ArgumentNullException.ThrowIfNull(culture);
        return Signed(value, culture, Math.Clamp(characters, 0, NumberFormatLimits.GeneralCharacterBudget));
    }

    /// <summary>The number with each of its fifteen digits, as <c>[DBNum1]</c> to <c>[DBNum3]</c> print it (§4).</summary>
    /// <param name="magnitude">The number, not negative.</param>
    /// <param name="culture">Supplies the decimal separator.</param>
    /// <returns>The text; the string of <see cref="Render"/> for a number that needs more characters than a text has.</returns>
    internal static string Full(double magnitude, CultureSpec culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        var number = Decimal15.FromDouble(magnitude);
        int decimals = Math.Max(-number.Exponent, 0);
        return Math.Max(number.MagnitudeExponent, 0) + decimals < LongestText
            ? Plain(number, decimals, culture)
            : Render(magnitude, culture);
    }

    private static string? Signed(double value, CultureSpec culture, int budget)
    {
        // Step 2's decimal15 runs before step 1's test rather than after it, and the two orders are
        // the same test: decimal15 is exact at zero, and it is exact in the other direction too —
        // the round-trip string of a non-zero finite double always carries a non-zero digit, right
        // down to the subnormals. Taking it first is also what makes −0.0 render `0`: its triple is
        // the canonical zero, sign included.
        var magnitude = Decimal15.FromDouble(value);

        // Step 1.
        if (magnitude.IsZero)
        {
            return Zero;
        }

        if (budget == 0)
        {
            if (magnitude.IsNegative || magnitude.MagnitudeExponent < SmallestPlainMagnitude)
            {
                return null;
            }

            budget = 1;
        }

        // The minus is outside the budget.
        return Unsigned(magnitude.Abs(), culture, budget) is not string rendered ? null
            : magnitude.IsNegative ? "-" + rendered
            : rendered;
    }

    private static string? Unsigned(Decimal15 a, CultureSpec culture, int budget)
    {
        // Step 4.1's integer digit count, which step 3 reads too: the digits left of the point for a
        // value at or above 1, and 1 — the leading `0` — for a value below it.
        int integerDigits = Math.Max(a.MagnitudeExponent + 1, 1);

        // Step 3. A non-negative exponent is what "integral" means on a canonical triple: the last
        // significant digit sits at or above the units place.
        if (a.Exponent >= 0 && integerDigits <= budget)
        {
            return a.IntegerDigits();
        }

        // Step 5. A value below 10⁻⁴ is written out only when every digit of it fits the budget: Excel prints
        // 0.000012345 and 1.23457E-05.
        if (a.MagnitudeExponent < SmallestPlainMagnitude
            && -a.Exponent <= budget - 2)
        {
            return Plain(a, -a.Exponent, culture);
        }

        // Step 4.
        if (a.MagnitudeExponent >= SmallestPlainMagnitude
            && integerDigits <= budget)
        {
            // Step 4.1: the point costs one character of the budget, so what is left is what the
            // fraction may spend. A value filling the integer side outright leaves it nothing.
            int fractionDigits = Math.Max(budget - integerDigits - 1, 0);
            Decimal15 rounded = a.RoundToFractionDigits(fractionDigits);

            // Step 4.2's carry overflow (99999999999.6 → 100000000000) and step 4.3's rounded-away
            // value both fall through to the scientific branch, which re-derives from `a` rather
            // than from the rounded value — step 6.1 normalises the value step 2 established.
            if (Math.Max(rounded.MagnitudeExponent + 1, 1) <= budget && !rounded.IsZero)
            {
                // Where the decimals end before the first digit of the number, its exponent says more (measured).
                if (-a.MagnitudeExponent > fractionDigits && Scientific(a, culture, budget) is string shortest)
                {
                    return shortest;
                }

                return Plain(rounded, fractionDigits, culture);
            }
        }

        // Step 6. Where a column has no room for that either, a value below 1 is written as the 0 it rounds to.
        return Scientific(a, culture, budget)
            ?? (a.MagnitudeExponent < 0 ? Zero : null);
    }

    /// <summary>Step 6, for a value the first two branches did not fit; nothing where the shortest form does not fit.</summary>
    private static string? Scientific(Decimal15 a, CultureSpec culture, int budget)
    {
        // Step 6.1: the exponent comes off the decimal digits, never off a floating-point
        // logarithm, so the branch cannot disagree with the digits it is about to print.
        int exponent = a.MagnitudeExponent;
        Decimal15 mantissa = a.MultiplyByPowerOfTen(-exponent);
        string suffix = ExponentPart(exponent);
        if (budget <= suffix.Length)
        {
            return null;
        }

        Decimal15 rounded = mantissa.RoundToSignificantDigits(MantissaDigits(suffix, budget));

        if (rounded.MagnitudeExponent >= 1)
        {
            // Step 6.3's ten-carry: 9.99999999996 at six significant digits is 10, which is not a
            // normalised mantissa. The step sets the mantissa to exactly 1 and moves the exponent,
            // and "recompute" then reduces to rebuilding the exponent part — re-rounding 1 at any
            // budget is the identity, but a longer exponent (E+99 → E+100) is a different string.
            exponent++;
            rounded = Decimal15.One;
            suffix = ExponentPart(exponent);
        }

        // Step 6.4. The mantissa is normalised, so its budget minus its one integer digit is what
        // the fraction may spend.
        return Plain(rounded, MantissaDigits(suffix, budget) - 1, culture) + suffix;
    }

    /// <summary>
    /// Step 6.2: <c>E</c>, the sign — always emitted, unlike §4's <c>E-</c> token — and the
    /// exponent's magnitude zero-padded to two digits, wider when it needs to be.
    /// </summary>
    private static string ExponentPart(int exponent) =>
        "E"
        + (exponent < 0 ? "-" : "+")
        + Math.Abs(exponent).ToString("D2", CultureInfo.InvariantCulture);

    /// <summary>
    /// Step 6.3's mantissa budget: what the exponent part and the decimal point leave of the
    /// eleven, as <b>significant</b> digits.
    /// </summary>
    /// <remarks>
    /// <para><b>Significant, not fractional, and the section settles it against itself.</b> Step 6.3
    /// writes <c>md = 11 − len(X) − 1</c> and calls it "fraction digits at most", then qualifies it
    /// "(i.e. total chars ≤ 11)" — and the two readings differ. Read as fraction digits,
    /// <c>1234567890123</c> would render <c>1.234568E+12</c>, twelve characters and one too many;
    /// read as the mantissa's whole digit count it renders <c>1.23457E+12</c>, exactly eleven. That
    /// second string is what §11's own Results line prints and what §18 row 3 pins against real
    /// Excel, so it is the reading, and the parenthetical is the part of the formula that is exact.
    /// Step 4.1 is arithmetically the same shape: <c>fd = 11 − ip − 1</c> spends the budget on the
    /// integer digits and the point, and here <c>len(X)</c> and the point play those two parts while
    /// the mantissa's own leading digit comes out of what is left.</para>
    /// <para>For any finite double the exponent part is four or five characters (<c>E+12</c>,
    /// <c>E-324</c>), so of eleven this is six or five. In a narrower column one digit stays, which
    /// needs no point.</para>
    /// </remarks>
    private static int MantissaDigits(string exponentPart, int budget) =>
        Math.Max(1, budget - exponentPart.Length - 1);

    /// <summary>
    /// Plain decimal emission with steps 4.3 and 6.4's trim: trailing zeros go, and a point with
    /// nothing left after it goes with them.
    /// </summary>
    /// <param name="value">A value already rounded to <paramref name="fractionDigits"/> digits.</param>
    /// <param name="fractionDigits">How many fraction digits the branch budgeted.</param>
    /// <param name="culture">The section culture, for the decimal separator.</param>
    private static string Plain(Decimal15 value, int fractionDigits, CultureSpec culture)
    {
        string integer = value.IntegerDigits();
        string fraction = value.FractionDigits(fractionDigits).TrimEnd('0');

        return (integer.Length == 0 ? Zero : integer)
            + (fraction.Length == 0 ? string.Empty : culture.DecimalSep + fraction);
    }
}
