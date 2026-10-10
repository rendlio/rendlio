using System.Globalization;

namespace Rendlio.NumberFormats;

/// <summary>
/// FS-02 §7's <c>decimal15</c>: a value as an exact decimal triple, rounded half-away-from-zero at
/// the 15th significant digit. Every numeric rendering in §7–§11 works on these, never on
/// <see cref="double"/>, because that is how Excel's display arithmetic behaves and a second
/// rounding in binary would show up as a wrong last digit.
/// </summary>
/// <remarks>
/// <para>The value is <c>Sign × (Digits as an integer) × 10^Exponent</c>. The representation is
/// canonical: <see cref="Digits"/> carries no leading and no trailing zeros, so two triples are
/// equal exactly when the values are, and <c>default</c> is zero.</para>
/// <para><b>Built once, here, and never forked.</b> §7 steps 2–5, §8's exponent snapping, §9's
/// rational approximation, §10.2's time rounding and §11's General budget all reduce to the six
/// operations below — a power-of-ten shift, a multiply by a plain integer, a round at N fraction
/// digits, a round at N significant digits, a magnitude comparison, and an exact widening to
/// <see cref="long"/>. A second decimal helper anywhere in this module is a duplicate that can
/// disagree with this one.</para>
/// <para>The last two arrived with §10.2, whose <c>roundHalfAway(v × 86400 / u)</c> is the one
/// step in FS-02 that scales by something other than a power of ten and then needs the result as
/// an integer count of display units. Writing that multiply beside the date code — on
/// <see cref="double"/>, or on a second decimal representation — is exactly the fork this remark
/// rules out, so it lives here with the rest of the kernel.</para>
/// </remarks>
internal readonly struct Decimal15 : IEquatable<Decimal15>
{
    /// <summary>Where §7's <c>decimal15</c> rounds: the 15th significant digit.</summary>
    internal const int SignificantDigitLimit = 15;

    /// <summary>The widest integer <see cref="TryToInt64(out long)"/> converts.</summary>
    private const int Int64DigitLimit = 18;

    private const string ZeroDigits = "0";

    private readonly string? _digits;
    private readonly int _exponent;
    private readonly int _sign;

    private Decimal15(int sign, string digits, int exponent)
    {
        _sign = sign;
        _digits = digits;
        _exponent = exponent;
    }

    /// <summary>Zero. Also the value of <c>default</c>.</summary>
    internal static Decimal15 Zero => default;

    /// <summary>One.</summary>
    internal static Decimal15 One { get; } = new(1, "1", 0);

    /// <summary>−1, 0 or +1.</summary>
    internal int Sign => _sign;

    /// <summary>
    /// The significant digits, most significant first, with no leading or trailing zeros.
    /// <c>"0"</c> exactly when the value is zero.
    /// </summary>
    internal string Digits => _digits ?? ZeroDigits;

    /// <summary>The power of ten the last digit of <see cref="Digits"/> sits at.</summary>
    internal int Exponent => _exponent;

    /// <summary>Whether the value is zero.</summary>
    internal bool IsZero => _sign == 0;

    /// <summary>Whether the value is strictly negative.</summary>
    internal bool IsNegative => _sign < 0;

    /// <summary>
    /// <c>floor(log10(|value|))</c> — the power of ten the first significant digit sits at, taken
    /// from the digits rather than from a floating-point logarithm (§8 step 2, §11 step 5.1). Zero
    /// when the value is zero, which is not a meaningful magnitude; callers test
    /// <see cref="IsZero"/> first, as §8 step 1 and §11 step 1 both do.
    /// </summary>
    internal int MagnitudeExponent => IsZero ? 0 : Digits.Length - 1 + _exponent;

    /// <summary>How many significant digits the value carries.</summary>
    internal int SignificantDigits => IsZero ? 0 : Digits.Length;

    public static bool operator ==(Decimal15 left, Decimal15 right) => left.Equals(right);

    public static bool operator !=(Decimal15 left, Decimal15 right) => !left.Equals(right);

    /// <summary>
    /// §7's <c>decimal15(x)</c>: round-trip the double, parse it to a decimal triple, and round
    /// half-away-from-zero at the 15th significant digit.
    /// </summary>
    /// <param name="value">A finite double.</param>
    /// <returns>The triple.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="value"/> is NaN or infinite. There is no decimal expansion of either, so a
    /// caller reaching one has a value FS-01 should have rejected; use
    /// <see cref="TryFromDouble(double, out Decimal15)"/> on any path that can see a hostile value.
    /// </exception>
    internal static Decimal15 FromDouble(double value)
    {
        if (!TryFromDouble(value, out Decimal15 result))
        {
            throw new ArgumentOutOfRangeException(
                nameof(value),
                value,
                "decimal15 is defined for finite values only (FS-02 §7).");
        }

        return result;
    }

    /// <summary>
    /// <see cref="FromDouble(double)"/> without the throw, for paths that can be handed a
    /// non-finite value by a hostile workbook.
    /// </summary>
    /// <param name="value">The double.</param>
    /// <param name="result">The triple, or <see cref="Zero"/> when the value is not finite.</param>
    /// <returns>Whether the value had a decimal expansion.</returns>
    internal static bool TryFromDouble(double value, out Decimal15 result)
    {
        result = Zero;
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            return false;
        }

        // "R" is the shortest round-trippable form, so nothing is invented and nothing is lost
        // before the 15-digit rounding this method exists to apply.
        if (!TryParse(value.ToString("R", CultureInfo.InvariantCulture), out Decimal15 exact))
        {
            return false;
        }

        result = exact.RoundToSignificantDigits(SignificantDigitLimit);
        return true;
    }

    /// <summary>
    /// Parses an exact decimal literal — <c>[-|+] digits [. digits] [(e|E) [-|+] digits]</c> — with
    /// no rounding. The engine's own entry point is
    /// <see cref="TryFromDouble(double, out Decimal15)"/>; this is separate because the invariant
    /// round-trip string is exactly this grammar, and because the compiler parses literal operands
    /// out of format codes.
    /// </summary>
    /// <param name="text">The literal.</param>
    /// <param name="result">The triple.</param>
    /// <returns>Whether the whole string was a decimal literal.</returns>
    internal static bool TryParse(string text, out Decimal15 result)
    {
        result = Zero;
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        int index = 0;
        int sign = 1;
        if (text[index] is '-' or '+')
        {
            sign = text[index] == '-' ? -1 : 1;
            index++;
        }

        var mantissa = new System.Text.StringBuilder(text.Length);
        int digitCount = 0;
        while (index < text.Length && IsAsciiDigit(text[index]))
        {
            mantissa.Append(text[index]);
            digitCount++;
            index++;
        }

        int fractionDigits = 0;
        if (index < text.Length && text[index] == '.')
        {
            index++;
            while (index < text.Length && IsAsciiDigit(text[index]))
            {
                mantissa.Append(text[index]);
                digitCount++;
                fractionDigits++;
                index++;
            }
        }

        if (digitCount == 0)
        {
            return false;
        }

        int exponent = 0;
        if (index < text.Length && (text[index] is 'e' or 'E'))
        {
            index++;
            int exponentSign = 1;
            if (index < text.Length && text[index] is '-' or '+')
            {
                exponentSign = text[index] == '-' ? -1 : 1;
                index++;
            }

            int exponentDigits = 0;
            long magnitude = 0;
            while (index < text.Length && IsAsciiDigit(text[index]))
            {
                // Clamped rather than overflowed: an exponent past this is decades beyond any
                // finite double, and the clamp keeps a hostile literal from wrapping to a small one.
                magnitude = Math.Min(magnitude * 10 + (text[index] - '0'), int.MaxValue);
                exponentDigits++;
                index++;
            }

            if (exponentDigits == 0)
            {
                return false;
            }

            exponent = (int)(exponentSign * magnitude);
        }

        if (index != text.Length)
        {
            return false;
        }

        result = Create(sign, mantissa.ToString(), exponent - fractionDigits);
        return true;
    }

    /// <summary>Multiplies by a power of ten — an exponent shift, so exact (§7 steps 2–3, §8 step 4).</summary>
    /// <param name="exponent">The power of ten; negative divides.</param>
    /// <returns>The shifted value.</returns>
    internal Decimal15 MultiplyByPowerOfTen(int exponent) =>
        IsZero ? Zero : new Decimal15(_sign, Digits, _exponent + exponent);

    /// <summary>
    /// Multiplies by a non-negative integer, exactly — §10.2 step 2's <c>v × 86400 / u</c>, whose
    /// factor (24, 144 or 864, the non-power-of-ten part of the units-per-day count) is the only
    /// scaling in FS-02 that <see cref="MultiplyByPowerOfTen(int)"/> cannot express.
    /// </summary>
    /// <param name="factor">The multiplier; zero yields <see cref="Zero"/>.</param>
    /// <returns>The product, exact — no digits are dropped and nothing is rounded.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="factor"/> is negative.</exception>
    internal Decimal15 MultiplyByInteger(int factor)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(factor);
        if (IsZero || factor == 0)
        {
            return Zero;
        }

        if (factor == 1)
        {
            return this;
        }

        // Schoolbook, least significant digit first. A partial product is at most
        // 9 × int.MaxValue plus a carry below int.MaxValue, which is three orders of magnitude
        // inside long; the carry runs out after at most ten more digits, which is the slack.
        string digits = Digits;
        char[] output = new char[digits.Length + 11];
        int write = output.Length;
        long carry = 0;
        for (int index = digits.Length - 1; index >= 0; index--)
        {
            long product = ((long)(digits[index] - '0') * factor) + carry;
            output[--write] = (char)('0' + (int)(product % 10));
            carry = product / 10;
        }

        while (carry > 0)
        {
            output[--write] = (char)('0' + (int)(carry % 10));
            carry /= 10;
        }

        return Create(_sign, new string(output, write, output.Length - write), _exponent);
    }

    /// <summary>
    /// The value as a <see cref="long"/>, when it is an exact integer that fits — §10.2 step 3's
    /// hand-off from decimal arithmetic to the integer day/second arithmetic of §10.1.
    /// </summary>
    /// <param name="value">The value, or zero when it is not an integer this can carry.</param>
    /// <returns>
    /// Whether the value is integral and within 18 digits. Eighteen rather than nineteen because
    /// the nineteenth digit is only partly usable, and a caller that has to know where the cut is
    /// has the wrong type: everything reaching this is already inside FS-01 §4.4's serial range.
    /// </returns>
    internal bool TryToInt64(out long value)
    {
        value = 0;
        if (IsZero)
        {
            return true;
        }

        string digits = Digits;
        if (_exponent < 0 || digits.Length + _exponent > Int64DigitLimit)
        {
            return false;
        }

        long magnitude = 0;
        foreach (char digit in digits)
        {
            magnitude = (magnitude * 10) + (digit - '0');
        }

        for (int shift = 0; shift < _exponent; shift++)
        {
            magnitude *= 10;
        }

        value = _sign * magnitude;
        return true;
    }

    /// <summary>The magnitude, sign dropped.</summary>
    /// <returns>The value with a positive sign.</returns>
    internal Decimal15 Abs() => IsZero ? Zero : new Decimal15(1, Digits, _exponent);

    /// <summary>The value with its sign flipped.</summary>
    /// <returns>The negated value.</returns>
    internal Decimal15 Negate() => IsZero ? Zero : new Decimal15(-_sign, Digits, _exponent);

    /// <summary>
    /// Rounds half-away-from-zero to <paramref name="fractionDigits"/> digits after the decimal
    /// point, carrying into the integer digits naturally — <c>9.96</c> at 1 digit is <c>10.0</c>
    /// (§7 step 5).
    /// </summary>
    /// <param name="fractionDigits">How many fraction digits to keep; may be zero or negative.</param>
    /// <returns>The rounded value.</returns>
    internal Decimal15 RoundToFractionDigits(int fractionDigits) =>
        IsZero || _exponent >= -fractionDigits
            ? this
            : RoundKeeping(Digits.Length - (-fractionDigits - _exponent));

    /// <summary>
    /// Rounds half-away-from-zero to <paramref name="count"/> significant digits — §7's decimal15
    /// step 3 at 15, and §11 step 5.3's mantissa rounding at a smaller budget.
    /// </summary>
    /// <param name="count">How many significant digits to keep; must be positive.</param>
    /// <returns>The rounded value.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is not positive.</exception>
    internal Decimal15 RoundToSignificantDigits(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        return IsZero || Digits.Length <= count ? this : RoundKeeping(count);
    }

    /// <summary>Compares magnitudes and signs, like <see cref="IComparable{T}.CompareTo"/>.</summary>
    /// <param name="other">The value to compare against.</param>
    /// <returns>Negative, zero or positive.</returns>
    /// <remarks>
    /// Deliberately not <see cref="IComparable{T}"/>: that would oblige the four relational
    /// operators (CA1036) on a type whose callers only ever ask "is the mantissa at or past
    /// <c>10^i</c>" (§8 step 5) and "which candidate is closer" (§9 step 3.4).
    /// </remarks>
    internal int CompareTo(Decimal15 other)
    {
        if (_sign != other._sign)
        {
            return _sign.CompareTo(other._sign);
        }

        return _sign == 0 ? 0 : _sign * CompareMagnitude(this, other);
    }

    /// <summary>
    /// The integer part's digits, most significant first, or the empty string when the integer part
    /// is zero — which is what §7 step 6's "no integer digit is emitted" case reads.
    /// </summary>
    /// <returns>The digits.</returns>
    internal string IntegerDigits()
    {
        if (IsZero)
        {
            return string.Empty;
        }

        int integerLength = Digits.Length + _exponent;
        if (integerLength <= 0)
        {
            return string.Empty;
        }

        return integerLength >= Digits.Length
            ? Digits + new string('0', integerLength - Digits.Length)
            : Digits[..integerLength];
    }

    /// <summary>
    /// Exactly <paramref name="count"/> digits after the decimal point, zero-padded on the right.
    /// The value must already be rounded to that many digits (§7 step 5 runs first); any digits
    /// past the count are dropped rather than rounded, so a caller that skipped the rounding step
    /// truncates instead of silently getting a different answer.
    /// </summary>
    /// <param name="count">How many digits to emit.</param>
    /// <returns>The digits.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is negative.</exception>
    internal string FractionDigits(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (count == 0)
        {
            return string.Empty;
        }

        if (IsZero)
        {
            return new string('0', count);
        }

        // Digit i after the point sits at power −(i+1); the digit string's last character sits at
        // Exponent, so index into it from that end.
        char[] output = new char[count];
        for (int position = 1; position <= count; position++)
        {
            int index = Digits.Length - 1 + _exponent + position;
            output[position - 1] = index >= 0 && index < Digits.Length ? Digits[index] : '0';
        }

        return new string(output);
    }

    /// <summary>
    /// The value in plain decimal notation, never exponential — <c>-0.0001</c>, <c>12300</c>. For
    /// diagnostics and tests; the renderers build their output from
    /// <see cref="IntegerDigits"/> and <see cref="FractionDigits(int)"/> instead, because the
    /// placeholder rules decide padding per position.
    /// </summary>
    /// <returns>The rendering.</returns>
    internal string ToPlainString()
    {
        if (IsZero)
        {
            return ZeroDigits;
        }

        string sign = IsNegative ? "-" : string.Empty;
        string integer = IntegerDigits();
        int fractionLength = _exponent < 0 ? -_exponent : 0;
        if (fractionLength == 0)
        {
            return sign + integer;
        }

        return sign + (integer.Length == 0 ? ZeroDigits : integer) + "." + FractionDigits(fractionLength);
    }

    /// <inheritdoc/>
    public bool Equals(Decimal15 other) =>
        _sign == other._sign
        && _exponent == other._exponent
        && string.Equals(Digits, other.Digits, StringComparison.Ordinal);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is Decimal15 other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() =>
        HashCode.Combine(_sign, _exponent, StringComparer.Ordinal.GetHashCode(Digits));

    /// <inheritdoc/>
    public override string ToString() => ToPlainString();

    private static bool IsAsciiDigit(char value) => value is >= '0' and <= '9';

    private static Decimal15 Create(int sign, string digits, int exponent)
    {
        int first = 0;
        while (first < digits.Length && digits[first] == '0')
        {
            first++;
        }

        int last = digits.Length - 1;
        while (last >= first && digits[last] == '0')
        {
            last--;
            exponent++;
        }

        return last < first ? Zero : new Decimal15(sign, digits[first..(last + 1)], exponent);
    }

    private static int CompareMagnitude(Decimal15 left, Decimal15 right)
    {
        int leftMagnitude = left.MagnitudeExponent;
        int rightMagnitude = right.MagnitudeExponent;
        if (leftMagnitude != rightMagnitude)
        {
            return leftMagnitude < rightMagnitude ? -1 : 1;
        }

        string leftDigits = left.Digits;
        string rightDigits = right.Digits;
        int shared = Math.Min(leftDigits.Length, rightDigits.Length);
        for (int index = 0; index < shared; index++)
        {
            if (leftDigits[index] != rightDigits[index])
            {
                return leftDigits[index] < rightDigits[index] ? -1 : 1;
            }
        }

        return leftDigits.Length.CompareTo(rightDigits.Length);
    }

    private static string AddOne(string digits)
    {
        char[] output = digits.ToCharArray();
        for (int index = output.Length - 1; index >= 0; index--)
        {
            if (output[index] != '9')
            {
                output[index]++;
                return new string(output);
            }

            output[index] = '0';
        }

        return "1" + new string(output);
    }

    /// <summary>
    /// Keeps <paramref name="keep"/> leading digits, rounding half-away-from-zero on the first one
    /// dropped. <paramref name="keep"/> may be zero — the value then rounds to one unit at the
    /// place above its leading digit, which is how 0.5 becomes 1 — or negative, which is a value
    /// below half the target unit and therefore zero.
    /// </summary>
    private Decimal15 RoundKeeping(int keep)
    {
        if (keep < 0)
        {
            return Zero;
        }

        string digits = Digits;
        bool roundUp = digits[keep] >= '5';
        if (keep == 0)
        {
            return roundUp ? new Decimal15(_sign, "1", _exponent + digits.Length) : Zero;
        }

        string kept = digits[..keep];
        int exponent = _exponent + (digits.Length - keep);
        return Create(_sign, roundUp ? AddOne(kept) : kept, exponent);
    }
}
