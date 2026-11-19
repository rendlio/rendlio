namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="DegreeTrig"/>'s table, held against the identities that characterise it rather than
/// against a second transcription of the same ninety-one numbers.
/// </summary>
/// <remarks>
/// <para>
/// A test that re-listed the entries would pass for a table copied wrong and fail for one corrected
/// — it would pin the transcription and say nothing about the function. What is asserted instead is
/// what only the sine of a whole number of degrees satisfies: the three values that are exact in
/// binary, the two that are exact halves of a correctly-rounded square root, Pythagoras at every
/// entry, strict monotonicity across the quarter turn, and the two symmetries the accessors are
/// built out of.
/// </para>
/// <para>
/// <b>Equality with <see cref="Math.Sin(double)"/> is deliberately NOT asserted.</b> That the two
/// differ in the last place on some entries is the whole reason the table exists, and which entries
/// they are is a property of the host's C runtime. What is asserted is that they agree to well
/// within a representation step, which catches a transcription error without pinning a platform.
/// </para>
/// </remarks>
public sealed class DegreeTrigTests
{
    /// <summary>Every angle in the table's domain, negative and positive.</summary>
    public static TheoryData<int> EveryAngle
    {
        get
        {
            var data = new TheoryData<int>();
            for (int degrees = -DegreeTrig.QuarterTurnDegrees; degrees <= DegreeTrig.QuarterTurnDegrees; degrees++)
            {
                data.Add(degrees);
            }

            return data;
        }
    }

    [Fact]
    public void The_table_covers_the_quarter_turn_inclusively()
    {
        // 0..90 is 91 entries, which is what both accessors index into.
        DegreeTrig.Count.ShouldBe(DegreeTrig.QuarterTurnDegrees + 1);
    }

    [Fact]
    public void The_values_that_are_exact_are_exact()
    {
        // Three that are exact in binary, asserted bit for bit: a table produced by rounding a
        // high-precision value cannot miss these, and one that was pasted from a printout could.
        DegreeTrig.Sin(0).ShouldBe(0.0);
        DegreeTrig.Sin(30).ShouldBe(0.5);
        DegreeTrig.Sin(90).ShouldBe(1.0);

        DegreeTrig.Cos(90).ShouldBe(0.0);
        DegreeTrig.Cos(60).ShouldBe(0.5);
        DegreeTrig.Cos(0).ShouldBe(1.0);

        // And two whose correctly-rounded double is a correctly-rounded square root halved, so this
        // is the same number arrived at from the other side.
        DegreeTrig.Sin(45).ShouldBe(Math.Sqrt(2.0) / 2.0);
        DegreeTrig.Sin(60).ShouldBe(Math.Sqrt(3.0) / 2.0);
    }

    [Theory]
    [MemberData(nameof(EveryAngle))]
    public void Sine_and_cosine_satisfy_Pythagoras(int degrees)
    {
        double sin = DegreeTrig.Sin(degrees);
        double cos = DegreeTrig.Cos(degrees);

        ((sin * sin) + (cos * cos)).ShouldBe(1.0, 1e-15, $"{degrees}°");
    }

    [Theory]
    [MemberData(nameof(EveryAngle))]
    public void Every_entry_is_the_sine_the_host_runtime_would_have_computed_to_within_a_step(int degrees)
    {
        // Not equality — see the class remarks. A wrong entry is wrong by far more than this.
        DegreeTrig.Sin(degrees).ShouldBe(Math.Sin(degrees * Math.PI / 180.0), 1e-15, $"{degrees}°");
        DegreeTrig.Cos(degrees).ShouldBe(Math.Cos(degrees * Math.PI / 180.0), 1e-15, $"{degrees}°");
    }

    [Fact]
    public void Sine_rises_and_cosine_falls_across_the_quarter_turn()
    {
        for (int degrees = 1; degrees <= DegreeTrig.QuarterTurnDegrees; degrees++)
        {
            DegreeTrig.Sin(degrees).ShouldBeGreaterThan(DegreeTrig.Sin(degrees - 1), $"{degrees}°");
            DegreeTrig.Cos(degrees).ShouldBeLessThan(DegreeTrig.Cos(degrees - 1), $"{degrees}°");
        }
    }

    [Theory]
    [MemberData(nameof(EveryAngle))]
    public void The_two_symmetries_the_accessors_are_built_from_hold(int degrees)
    {
        // sin is odd and cos is even — exact negations and exact equalities, since both are one
        // table entry read with a sign.
        DegreeTrig.Sin(-degrees).ShouldBe(-DegreeTrig.Sin(degrees), $"{degrees}°");
        DegreeTrig.Cos(-degrees).ShouldBe(DegreeTrig.Cos(degrees), $"{degrees}°");

        // And cos(d) is sin(90 − d) — the identity that lets one array answer both.
        DegreeTrig.Cos(degrees).ShouldBe(DegreeTrig.Sin(DegreeTrig.QuarterTurnDegrees - Math.Abs(degrees)), $"{degrees}°");
    }

    [Fact]
    public void Cosine_never_goes_negative_over_the_domain()
    {
        // [−90, 90] is a half-turn centred on 0, so `w′` and `h′` never need `|cos θ|` to change a
        // sign — which is what makes RotatedBlock's corner walk a min over four values rather than a
        // case analysis.
        for (int degrees = -DegreeTrig.QuarterTurnDegrees; degrees <= DegreeTrig.QuarterTurnDegrees; degrees++)
        {
            DegreeTrig.Cos(degrees).ShouldBeGreaterThanOrEqualTo(0.0, $"{degrees}°");
        }
    }

    [Theory]
    [InlineData(91)]
    [InlineData(-91)]
    [InlineData(180)]
    [InlineData(255)]
    [InlineData(int.MinValue)]
    public void An_angle_outside_the_domain_is_refused_rather_than_clamped(int degrees)
    {
        // 91, 180 and 255 are `@textRotation` values rather than angles, and each is a plausible
        // thing for a caller to pass by mistake: the first two are the half of §8.6's range that
        // maps to a NEGATIVE angle, and the third is stacked text, which has no angle at all.
        // Clamping any of them would draw a cell at an angle no workbook asked for.
        Should.Throw<ArgumentOutOfRangeException>(() => DegreeTrig.Sin(degrees));
        Should.Throw<ArgumentOutOfRangeException>(() => DegreeTrig.Cos(degrees));
    }
}
