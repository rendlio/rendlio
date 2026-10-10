namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// FS-02 §7's <c>decimal15</c> kernel. Every numeric rendering in §7–§11 is built on these six
/// operations, so a wrong last digit here is a wrong last digit in every formatted cell.
/// </summary>
public sealed class Decimal15Tests
{
    [Fact]
    public void Zero_is_the_default_and_carries_no_digits()
    {
        Decimal15 zero = default;

        zero.IsZero.ShouldBeTrue();
        zero.Sign.ShouldBe(0);
        zero.Digits.ShouldBe("0");
        zero.SignificantDigits.ShouldBe(0);
        zero.ToPlainString().ShouldBe("0");
        Decimal15.FromDouble(0).ShouldBe(zero);
        Decimal15.FromDouble(-0.0).ShouldBe(zero);
    }

    /// <param name="value">The double.</param>
    /// <param name="expected">Its plain decimal form.</param>
    [Theory]
    [InlineData(1234.567, "1234.567")]
    [InlineData(-1234.5, "-1234.5")]
    [InlineData(0.5, "0.5")]
    [InlineData(1e21, "1000000000000000000000")]
    [InlineData(1e-7, "0.0000001")]
    [InlineData(12200000, "12200000")]
    [InlineData(0.000012345, "0.000012345")]
    public void The_round_trip_string_is_parsed_exactly(double value, string expected) =>
        Decimal15.FromDouble(value).ToPlainString().ShouldBe(expected);

    [Fact]
    public void The_triple_is_canonical_so_equal_values_are_equal_triples()
    {
        var one = Decimal15.FromDouble(1);
        Decimal15 alsoOne = Decimal15.FromDouble(100).MultiplyByPowerOfTen(-2);

        alsoOne.ShouldBe(one);
        alsoOne.Digits.ShouldBe("1");
        alsoOne.Exponent.ShouldBe(0);
        (one == alsoOne).ShouldBeTrue();
        (one != alsoOne).ShouldBeFalse();
        one.GetHashCode().ShouldBe(alsoOne.GetHashCode());
    }

    /// <summary>
    /// §7's step 3: more than 15 significant digits round half-away-from-zero at the 15th. The
    /// inputs are chosen so the round-trip string really carries 16 or 17 digits — a value whose
    /// shortest form is shorter than the limit would make the assertion vacuous.
    /// </summary>
    /// <param name="literal">A decimal literal with more than 15 significant digits.</param>
    /// <param name="expected">The rounded value in plain form.</param>
    [Theory]
    [InlineData("1.2345678901234565", "1.23456789012346")]
    [InlineData("-1.2345678901234565", "-1.23456789012346")]
    [InlineData("1.2345678901234564", "1.23456789012346")]
    [InlineData("1.2345678901234544", "1.23456789012345")]
    [InlineData("999999999999999.5", "1000000000000000")]
    [InlineData("-999999999999999.5", "-1000000000000000")]
    public void Sixteen_significant_digits_round_half_away_from_zero_at_the_fifteenth(
        string literal,
        string expected)
    {
        Decimal15.TryParse(literal, out Decimal15 exact).ShouldBeTrue(literal);
        exact.SignificantDigits.ShouldBeGreaterThan(Decimal15.SignificantDigitLimit, literal);

        exact.RoundToSignificantDigits(Decimal15.SignificantDigitLimit)
            .ToPlainString()
            .ShouldBe(expected);
    }

    /// <param name="literal">The value.</param>
    /// <param name="digits">How many fraction digits to keep.</param>
    /// <param name="expected">The rounded value.</param>
    [Theory]
    [InlineData("9.96", 1, "10")]
    [InlineData("2.5", 0, "3")]
    [InlineData("-2.5", 0, "-3")]
    [InlineData("1.5", 0, "2")]
    [InlineData("0.5", 0, "1")]
    [InlineData("0.4", 0, "0")]
    [InlineData("0.05", 1, "0.1")]
    [InlineData("0.04", 1, "0")]
    [InlineData("0.004", 1, "0")]
    [InlineData("1234.567", 2, "1234.57")]
    [InlineData("99.999", 2, "100")]
    [InlineData("-99.999", 2, "-100")]
    [InlineData("1.5", 3, "1.5")]
    [InlineData("12345", -2, "12300")]
    public void Rounding_at_a_fraction_digit_carries_into_the_integer_digits(
        string literal,
        int digits,
        string expected)
    {
        Decimal15.TryParse(literal, out Decimal15 value).ShouldBeTrue(literal);

        value.RoundToFractionDigits(digits).ToPlainString().ShouldBe(expected);
    }

    [Fact]
    public void A_power_of_ten_shift_is_exact_in_both_directions()
    {
        var value = Decimal15.FromDouble(1234567);

        // §7 step 2's ÷1000 per trailing comma, and step 3's ×100 per percent token.
        value.MultiplyByPowerOfTen(-3).ToPlainString().ShouldBe("1234.567");
        value.MultiplyByPowerOfTen(-6).ToPlainString().ShouldBe("1.234567");
        value.MultiplyByPowerOfTen(2).ToPlainString().ShouldBe("123456700");
        value.MultiplyByPowerOfTen(-3).MultiplyByPowerOfTen(3).ShouldBe(value);
        Decimal15.Zero.MultiplyByPowerOfTen(5).ShouldBe(Decimal15.Zero);
    }

    /// <param name="literal">The value.</param>
    /// <param name="expected">Its <c>floor(log10(|value|))</c>.</param>
    [Theory]
    [InlineData("1", 0)]
    [InlineData("9.99", 0)]
    [InlineData("10", 1)]
    [InlineData("1234.567", 3)]
    [InlineData("0.5", -1)]
    [InlineData("0.0001", -4)]
    [InlineData("-0.000012345", -5)]
    public void The_magnitude_exponent_comes_from_the_digits_not_from_a_logarithm(
        string literal,
        int expected)
    {
        Decimal15.TryParse(literal, out Decimal15 value).ShouldBeTrue(literal);

        value.MagnitudeExponent.ShouldBe(expected);
    }

    [Fact]
    public void The_integer_and_fraction_digits_are_split_where_the_point_is()
    {
        Decimal15.TryParse("1234.57", out Decimal15 value).ShouldBeTrue();

        value.IntegerDigits().ShouldBe("1234");
        value.FractionDigits(2).ShouldBe("57");

        // §7 step 6: an integer part of zero emits no integer digit, which is what makes 0.5
        // render as `.5` under `#.##`.
        Decimal15.TryParse("0.5", out Decimal15 half).ShouldBeTrue();
        half.IntegerDigits().ShouldBeEmpty();
        half.FractionDigits(1).ShouldBe("5");

        // Zero-padded on the right, so a placeholder past the value's precision still has a digit.
        half.FractionDigits(3).ShouldBe("500");
        Decimal15.Zero.FractionDigits(2).ShouldBe("00");
        Decimal15.Zero.IntegerDigits().ShouldBeEmpty();
        half.FractionDigits(0).ShouldBeEmpty();
    }

    [Fact]
    public void Trailing_digits_past_the_requested_count_truncate_rather_than_round()
    {
        // Documented on FractionDigits: the caller runs §7 step 5 first, so truncating here is what
        // makes a skipped rounding step visible instead of quietly producing a different answer.
        Decimal15.TryParse("1.999", out Decimal15 value).ShouldBeTrue();

        value.FractionDigits(1).ShouldBe("9");
        value.RoundToFractionDigits(1).FractionDigits(1).ShouldBe("0");
        value.RoundToFractionDigits(1).IntegerDigits().ShouldBe("2");
    }

    [Fact]
    public void Sign_handling_is_separate_from_the_digits()
    {
        var negative = Decimal15.FromDouble(-1234.5);

        negative.IsNegative.ShouldBeTrue();
        negative.Sign.ShouldBe(-1);
        negative.Digits.ShouldBe("12345");
        negative.Abs().ToPlainString().ShouldBe("1234.5");
        negative.Negate().ToPlainString().ShouldBe("1234.5");
        negative.Abs().Negate().ShouldBe(negative);
        Decimal15.Zero.Negate().ShouldBe(Decimal15.Zero);
        Decimal15.Zero.Abs().ShouldBe(Decimal15.Zero);
    }

    [Fact]
    public void Comparison_orders_by_sign_then_magnitude()
    {
        var small = Decimal15.FromDouble(1.5);
        var large = Decimal15.FromDouble(10);
        var negative = Decimal15.FromDouble(-2);

        small.CompareTo(large).ShouldBeLessThan(0);
        large.CompareTo(small).ShouldBeGreaterThan(0);
        small.CompareTo(small).ShouldBe(0);
        negative.CompareTo(small).ShouldBeLessThan(0);
        negative.CompareTo(Decimal15.Zero).ShouldBeLessThan(0);
        Decimal15.Zero.CompareTo(negative).ShouldBeGreaterThan(0);

        // Same magnitude exponent, different digit counts: 1.5 against 1.55.
        Decimal15.TryParse("1.55", out Decimal15 longer).ShouldBeTrue();
        small.CompareTo(longer).ShouldBeLessThan(0);
        longer.CompareTo(small).ShouldBeGreaterThan(0);

        // §8 step 5's test — is the rounded mantissa at or past 10^i — is this comparison.
        Decimal15.One.MultiplyByPowerOfTen(1).CompareTo(large).ShouldBe(0);
    }

    /// <param name="literal">Text that is not a decimal literal.</param>
    [Theory]
    [InlineData("")]
    [InlineData("-")]
    [InlineData(".")]
    [InlineData("1.2.3")]
    [InlineData("1e")]
    [InlineData("1e+")]
    [InlineData("0x10")]
    [InlineData("1 000")]
    [InlineData("NaN")]
    [InlineData("1d")]
    public void Parsing_rejects_anything_that_is_not_a_decimal_literal(string literal) =>
        Decimal15.TryParse(literal, out _).ShouldBeFalse(literal);

    [Fact]
    public void A_hostile_exponent_clamps_instead_of_wrapping()
    {
        // A wrapped exponent would turn an astronomically large literal into a small one, which is
        // the kind of silent reinterpretation a hostile workbook is written to cause.
        Decimal15.TryParse("1e99999999999999999999", out Decimal15 huge).ShouldBeTrue();

        huge.Exponent.ShouldBe(int.MaxValue);
        huge.MagnitudeExponent.ShouldBe(int.MaxValue);
    }

    [Fact]
    public void Non_finite_doubles_are_refused_rather_than_guessed_at()
    {
        Decimal15.TryFromDouble(double.NaN, out Decimal15 nan).ShouldBeFalse();
        nan.ShouldBe(Decimal15.Zero);
        Decimal15.TryFromDouble(double.PositiveInfinity, out _).ShouldBeFalse();
        Decimal15.TryFromDouble(double.NegativeInfinity, out _).ShouldBeFalse();

        Should.Throw<ArgumentOutOfRangeException>(static () => Decimal15.FromDouble(double.NaN));
        Should.Throw<ArgumentOutOfRangeException>(
            static () => Decimal15.FromDouble(double.PositiveInfinity));
    }

    [Fact]
    public void Rounding_to_a_non_positive_significant_digit_count_is_refused()
    {
        var value = Decimal15.FromDouble(1.5);

        Should.Throw<ArgumentOutOfRangeException>(() => value.RoundToSignificantDigits(0));
        Should.Throw<ArgumentOutOfRangeException>(() => value.RoundToSignificantDigits(-1));
        Should.Throw<ArgumentOutOfRangeException>(() => value.FractionDigits(-1));
    }

    /// <summary>
    /// The kernel names no culture because it never performs a culture-sensitive conversion: the
    /// only decimal separator it knows is <c>.</c>, on both the reading and the writing side. A
    /// host whose separator is <c>,</c> is the shape a leak would take, and there would be nothing
    /// to leak through.
    /// </summary>
    [Fact]
    public void The_kernels_only_decimal_separator_is_the_invariant_one()
    {
        Decimal15.FromDouble(1234.5).ToPlainString().ShouldBe("1234.5");
        Decimal15.TryParse("1234.5", out Decimal15 dot).ShouldBeTrue();
        dot.ToPlainString().ShouldBe("1234.5");

        // A comma is not a decimal separator here, whatever the host thinks. The section culture's
        // separator is applied by the renderers, at the DecimalPointToken, never inside the kernel.
        Decimal15.TryParse("1234,5", out _).ShouldBeFalse();
    }

    // ---- §10.2 step 2's two operations: the plain-integer multiply and the widening ----

    /// <summary>
    /// The multiply is exact: no digits are dropped and nothing rounds. The factors are the three
    /// §10.2 actually uses (the non-power-of-ten part of 24, 1 440 and 86 400) plus the identities.
    /// </summary>
    /// <param name="literal">The multiplicand.</param>
    /// <param name="factor">The multiplier.</param>
    /// <param name="expected">The exact product in plain form.</param>
    [Theory]
    [InlineData("1", 1, "1")]
    [InlineData("1234.5", 0, "0")]
    [InlineData("0.5", 24, "12")]
    [InlineData("44927.3628125", 864, "38817241.47")]
    [InlineData("-0.4", 144, "-57.6")]
    [InlineData("0.123456789012345", 864, "106.66666570666608")]
    [InlineData("999999999999999", 864, "863999999999999136")]
    public void The_integer_multiply_is_exact(string literal, int factor, string expected)
    {
        Decimal15.TryParse(literal, out Decimal15 value).ShouldBeTrue(literal);

        value.MultiplyByInteger(factor).ToPlainString().ShouldBe(expected);
    }

    [Fact]
    public void The_integer_multiply_refuses_a_negative_factor()
    {
        // §10.2's units-per-day count is a count. A negative one would silently flip the sign of a
        // serial, which is the one thing §10.1 rule 1 keys on.
        Should.Throw<ArgumentOutOfRangeException>(
            static () => Decimal15.FromDouble(1).MultiplyByInteger(-1));
    }

    /// <summary>
    /// The multiply carries past <see cref="int"/> in the accumulator, so a big factor against a
    /// 15-digit mantissa has to stay exact rather than wrap.
    /// </summary>
    [Fact]
    public void The_integer_multiply_survives_the_widest_factor()
    {
        Decimal15.TryParse("999999999999999", out Decimal15 value).ShouldBeTrue();

        value.MultiplyByInteger(int.MaxValue).ToPlainString()
            .ShouldBe("2147483646999997852516353");
    }

    /// <param name="literal">The value.</param>
    /// <param name="expected">The integer it widens to.</param>
    [Theory]
    [InlineData("0", 0L)]
    [InlineData("1", 1L)]
    [InlineData("-576", -576L)]
    [InlineData("64695996", 64_695_996L)]
    [InlineData("1e15", 1_000_000_000_000_000L)]
    [InlineData("999999999999999999", 999_999_999_999_999_999L)]
    public void An_integral_value_widens_exactly(string literal, long expected)
    {
        Decimal15.TryParse(literal, out Decimal15 value).ShouldBeTrue(literal);

        value.TryToInt64(out long widened).ShouldBeTrue(literal);
        widened.ShouldBe(expected);
    }

    /// <param name="literal">A value that is not an integer this can carry.</param>
    [Theory]
    [InlineData("0.5")]
    [InlineData("-0.4")]
    [InlineData("1e19")]
    [InlineData("1234567890123456789")]
    public void A_value_that_is_not_a_carryable_integer_is_refused(string literal)
    {
        Decimal15.TryParse(literal, out Decimal15 value).ShouldBeTrue(literal);

        value.TryToInt64(out long widened).ShouldBeFalse(literal);
        widened.ShouldBe(0);
    }
}
