using Rendlio.Model;
using Rendlio.Ooxml;

namespace Rendlio.Recalc.Tests;

/// <summary>
/// FS-11 §4's <c>EngineValue</c> and its crossing into <see cref="CellValue"/> — the one place a
/// number the engine produced becomes a number FS-04 compares against.
/// </summary>
public sealed class EngineValueTests
{
    /// <summary>
    /// FS-11 §2.7 (a): a cell with no cached value contributes Blank, and the rule is still
    /// evaluated against it. <see cref="CellValue.Blank"/> is the shared singleton — not a zero and
    /// not an empty string, because what a Blank coerces to is FS-04 §5.1's question on one side
    /// and the engine's semantics on the other.
    /// </summary>
    [Fact]
    public void Empty_becomes_the_shared_blank() =>
        EngineValue.Empty.ToCellValue().ShouldBeSameAs(CellValue.Blank.Instance);

    /// <summary>
    /// Nothing is rounded, reinterpreted or normalised. FS-11 <b>OPEN-9</b>'s documented fallback
    /// is bit-identical comparison, and the reason is that a formatting result is consumed by a
    /// comparison — a last-bit change is a cell that takes a different colour.
    /// </summary>
    [Theory]
    [InlineData(0d)]
    [InlineData(0.1d)]
    [InlineData(-1.5e-7d)]
    [InlineData(1e308d)]
    [InlineData(4.9406564584124654e-324d)]
    [InlineData(double.MaxValue)]
    public void A_number_crosses_bit_for_bit(double value)
    {
        CellValue.Number number = EngineValue.OfNumber(value).ToCellValue()
            .ShouldBeOfType<CellValue.Number>();

        BitConverter.DoubleToInt64Bits(number.Value).ShouldBe(BitConverter.DoubleToInt64Bits(value));
    }

    /// <summary>
    /// Negative zero, which no <c>InlineData</c> row can carry — <c>0d</c> and <c>-0d</c> are one
    /// constant to the theory analyzer, and they are two different doubles to a comparison.
    /// </summary>
    [Fact]
    public void Negative_zero_crosses_as_negative_zero()
    {
        CellValue.Number crossed = EngineValue.OfNumber(-0d).ToCellValue()
            .ShouldBeOfType<CellValue.Number>();

        BitConverter.DoubleToInt64Bits(crossed.Value)
            .ShouldBe(BitConverter.DoubleToInt64Bits(-0d));
        BitConverter.DoubleToInt64Bits(crossed.Value)
            .ShouldNotBe(BitConverter.DoubleToInt64Bits(0d));
    }

    /// <summary>A sum Excel saved and an engine reproduced is one accumulation, not a rounded one.</summary>
    [Fact]
    public void A_number_is_not_rounded_on_the_way_across()
    {
        double accumulated = 0;
        for (int step = 0; step < 10_000; step++)
        {
            accumulated += 0.1d;
        }

        CellValue.Number crossed = EngineValue.OfNumber(accumulated).ToCellValue()
            .ShouldBeOfType<CellValue.Number>();

        crossed.Value.ShouldNotBe(1_000d, "0.1 accumulated ten thousand times is not 1000 in IEEE 754.");
        BitConverter.DoubleToInt64Bits(crossed.Value)
            .ShouldBe(BitConverter.DoubleToInt64Bits(accumulated));
    }

    /// <summary>The other three kinds, each landing on FS-01 §4.3's own shape.</summary>
    [Fact]
    public void Text_boolean_and_error_cross_into_the_models_own_kinds()
    {
        EngineValue.OfText("overdue").ToCellValue()
            .ShouldBeOfType<CellValue.Text>()
            .Value.Runs.Single().Text.ShouldBe("overdue");

        EngineValue.OfBoolean(true).ToCellValue()
            .ShouldBeOfType<CellValue.Boolean>()
            .Value.ShouldBeTrue();

        CellValue.Error error = EngineValue.OfError(CellError.NA).ToCellValue()
            .ShouldBeOfType<CellValue.Error>();
        error.Value.ShouldBe(CellError.NA);
        error.Literal.ShouldBeNull("Only FS-01 §4.3's Unknown kind carries a literal.");
    }

    /// <summary>
    /// FS-01 §4.3's <c>Unknown</c> kind carries the source text a <em>file</em> wrote and exists
    /// only for that text; an evaluated result has none. Refusing it at construction puts the
    /// failure where the shim builds the value rather than where the conversion reads it.
    /// </summary>
    [Fact]
    public void An_unknown_error_is_refused_at_construction() =>
        Should.Throw<ArgumentException>(() => EngineValue.OfError(CellError.Unknown));

    /// <summary>A text value with no text is a result with nothing to render.</summary>
    [Fact]
    public void A_text_value_with_no_text_is_refused() =>
        Should.Throw<ArgumentException>(
            () => new EngineValue(EngineValueKind.Text, 0, null, false, CellError.Null));

    /// <summary>
    /// The two checks above guard the constructor, and a record has a second way in: the copy
    /// constructor behind a <c>with</c> expression, which copies backing fields and re-runs no
    /// initialiser. An <c>init</c> accessor on the tag would let
    /// <c>EngineValue.Empty with { Kind = EngineValueKind.Text }</c> stand up a text result whose
    /// characters are null — which <c>ToCellValue</c> then hands to <c>RichText.Plain</c>. The tag
    /// and both checked members are declared read-only, which closes that door at compile time;
    /// this asserts the property that door is made of, because a compile error is not something a
    /// test can catch.
    /// </summary>
    [Theory]
    [InlineData(nameof(EngineValue.Kind))]
    [InlineData(nameof(EngineValue.Text))]
    [InlineData(nameof(EngineValue.Error))]
    public void No_checked_member_of_a_value_can_be_moved_by_a_with_expression(string member) =>
        typeof(EngineValue).GetProperty(member)!.SetMethod.ShouldBeNull(
            $"'{member}' carrying a setter — an `init` accessor counts — would let a `with` "
            + "expression rebuild the record without the constructor's checks, and this type's "
            + "own remarks put that failure where the shim builds the value rather than where "
            + "ToCellValue reads it.");

    /// <summary>
    /// The tag is read-only but it is not range-checked, so a shim decoding FS-11 §5.2's kind byte
    /// can still build a value outside the five — a wire byte the managed half has never heard of
    /// is exactly the decode fault an ABI version skew produces. <c>ToCellValue</c> refuses it by
    /// name rather than falling through to a default rendering, because FS-01 §4.3 has five value
    /// kinds and a sixth has nothing to draw.
    /// </summary>
    [Fact]
    public void A_value_kind_outside_the_five_has_nothing_to_render()
    {
        var beyond = new EngineValue((EngineValueKind)99, 0, null, false, CellError.Null);

        Should.Throw<ArgumentOutOfRangeException>(() => beyond.ToCellValue())
            .ParamName.ShouldBe(nameof(EngineValue.Kind));
    }

    /// <summary>
    /// FS-11 §4 rule 3: <c>FrozenNow</c> is derived from <c>ReferenceDate</c> — that date at
    /// <c>00:00:00Z</c> — "and the adapter constructs the record so the two can never disagree".
    /// Two members standing for one date is how a third date reaches the page (§3.5).
    /// </summary>
    [Fact]
    public void Eval_options_refuse_a_frozen_now_that_is_not_the_reference_date()
    {
        var referenceDate = new DateOnly(2024, 1, 17);

        Should.Throw<ArgumentException>(() => new EvalOptions(
            new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero),
            EvalOptions.UtcTimeZoneId,
            EvalOptions.FrozenRandSeed,
            1_000,
            1_000,
            referenceDate,
            DateSystem.Date1900));

        Should.Throw<ArgumentException>(() => new EvalOptions(
            new DateTimeOffset(2024, 1, 17, 12, 0, 0, TimeSpan.Zero),
            EvalOptions.UtcTimeZoneId,
            EvalOptions.FrozenRandSeed,
            1_000,
            1_000,
            referenceDate,
            DateSystem.Date1900),
            "NOW() takes R at midnight with no fractional part (FS-11 §2.7 (d), FS-10 OPEN-20).");
    }

    /// <summary>
    /// The check above guards the constructor, and a record has a second way in: the copy
    /// constructor behind a <c>with</c> expression, which copies backing fields and re-runs no
    /// initialiser. So <c>options with { ReferenceDate = … }</c> would move one member of the pair
    /// and leave the other where it was — the two disagreeing, which is what FS-11 §4 rule 3 asks
    /// the adapter to make impossible. Both are declared read-only, which closes that door at
    /// compile time; this asserts the property that door is made of, because a compile error is
    /// not something a test can catch.
    /// </summary>
    [Theory]
    [InlineData(nameof(EvalOptions.FrozenNow))]
    [InlineData(nameof(EvalOptions.ReferenceDate))]
    public void Neither_half_of_the_clock_binding_can_be_moved_by_a_with_expression(string member) =>
        typeof(EvalOptions).GetProperty(member)!.SetMethod.ShouldBeNull(
            $"'{member}' carrying a setter — an `init` accessor counts — would let a `with` "
            + "expression rebuild the record without the constructor's check, and FS-11 §4 rule 3 "
            + "has the adapter construct it so the two can never disagree.");

    /// <summary>
    /// FS-12 §5's timeout row admits values beyond <see cref="int.MaxValue"/> milliseconds while
    /// FS-11 §4 types <c>MaxEvalMs</c> as an <c>int</c>. Saturating keeps the budget a bound rather
    /// than an overflow — a negative one would refuse every evaluation outright.
    /// </summary>
    [Fact]
    public void A_timeout_beyond_int_milliseconds_saturates_rather_than_overflowing()
    {
        ResourceLimits generous = ResourceLimits.Defaults with
        {
            Timeout = TimeSpan.FromSeconds(ResourceLimits.MaxTimeoutSeconds),
        };

        EvalOptions.For(new DateOnly(2024, 1, 17), DateSystem.Date1900, generous)
            .MaxEvalMs.ShouldBe(int.MaxValue);
    }
}
