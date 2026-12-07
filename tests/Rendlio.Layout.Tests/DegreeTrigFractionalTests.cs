using System.Globalization;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="DegreeTrig"/>'s fractional-degree extension (FS-19 §2.3 rules 1 and 8): the exact
/// values, the measured polynomial error the type's remarks quote, and the arc tangent.
/// </summary>
public sealed class DegreeTrigFractionalTests
{
    private const double Degree = 60_000.0;

    [Fact]
    public void A_whole_number_of_degrees_still_comes_out_of_the_table()
    {
        // The reason the integer-degree callers are unmoved by this extension. Asserted as
        // BIT equality against the int entry points, not within a tolerance: FS-03 §8.6 step 4
        // takes a ceiling of a value derived from these, and a ceiling has no tolerance.
        for (int d = -90; d <= 90; d++)
        {
            DegreeTrig.Sin(d * Degree).ShouldBe(
                DegreeTrig.Sin(d),
                FormattableString.Invariant($"sin {d}°"));
            DegreeTrig.Cos(d * Degree).ShouldBe(
                DegreeTrig.Cos(d),
                FormattableString.Invariant($"cos {d}°"));
        }
    }

    [Fact]
    public void The_polynomials_disagree_with_the_table_by_no_more_than_the_remarks_claim()
    {
        // The measurement the type's remarks quote, taken rather than trusted — and it has to be
        // taken through SeriesOnly, because production never reaches the series at a whole degree.
        double worstSin = 0.0;
        double worstCos = 0.0;

        for (int d = 0; d <= 45; d++)
        {
            (double sin, double cos) = DegreeTrig.SeriesOnly(d * Degree);
            worstSin = Math.Max(worstSin, Math.Abs(sin - DegreeTrig.Sin(d)));
            worstCos = Math.Max(worstCos, Math.Abs(cos - DegreeTrig.Cos(d)));
        }

        // 1.11e-16 is one representation step at unit magnitude. Stated as a ceiling rather than an
        // equality so a compiler that folded a coefficient one step differently is not a red build
        // — but tight enough that a wrong coefficient or a dropped term is.
        worstSin.ShouldBeLessThanOrEqualTo(
            1.2e-16,
            FormattableString.Invariant($"sine's largest disagreement with the table is {worstSin}"));
        worstCos.ShouldBeLessThanOrEqualTo(
            1.2e-16,
            FormattableString.Invariant($"cosine's largest disagreement with the table is {worstCos}"));

        // And the series is actually being exercised: a stub that returned the table would read
        // zero here, which would make the ceilings above vacuous.
        (worstSin + worstCos).ShouldBeGreaterThan(0.0, "the series and the table are two computations");
    }

    [Theory]
    [InlineData(0.0, 0.0, 1.0)]
    [InlineData(5_400_000.0, 1.0, 0.0)]
    [InlineData(10_800_000.0, 0.0, -1.0)]
    [InlineData(16_200_000.0, -1.0, 0.0)]
    [InlineData(21_600_000.0, 0.0, 1.0)]
    [InlineData(-5_400_000.0, -1.0, 0.0)]
    [InlineData(43_200_000.0, 0.0, 1.0)]
    public void The_cardinal_angles_are_exact(double units, double sin, double cos)
    {
        // Including two past a full turn and one negative, which is what the `% FullTurn` reduction
        // is for. Exactly, not within a tolerance: every one of these is a table entry after an
        // exact reduction, so an approximation here would mean the reduction lost something.
        DegreeTrig.Sin(units).ShouldBe(sin);
        DegreeTrig.Cos(units).ShouldBe(cos);
    }

    [Fact]
    public void Tan_of_45_degrees_is_exactly_one_and_tan_of_90_is_not_finite()
    {
        // The reason tan is a quotient rather than a polynomial of its own: at 45° the table makes
        // sin and cos the same double, so the quotient is exactly 1.
        DegreeTrig.Tan(2_700_000.0).ShouldBe(1.0);
        DegreeTrig.Tan(-2_700_000.0).ShouldBe(-1.0);
        DegreeTrig.Tan(0.0).ShouldBe(0.0);

        // And at a quarter turn the cosine is exactly zero, so the result is an infinity — which
        // FS-19 §2.3 rule 7 refuses rather than clamping to a large number no file asked for.
        double.IsFinite(DegreeTrig.Tan(5_400_000.0)).ShouldBeFalse();
        double.IsFinite(DegreeTrig.Tan(-5_400_000.0)).ShouldBeFalse();
    }

    [Fact]
    public void Pythagoras_holds_across_the_whole_turn_at_a_fractional_step()
    {
        // The characterising identity, at a step that lands on a whole degree only once every 60
        // samples — so this is overwhelmingly the polynomial path.
        for (double units = -21_600_000.0; units <= 21_600_000.0; units += 1_000.0)
        {
            double s = DegreeTrig.Sin(units);
            double c = DegreeTrig.Cos(units);
            ((s * s) + (c * c)).ShouldBe(
                1.0,
                1e-15,
                FormattableString.Invariant($"sin² + cos² at {units} sixty-thousandths"));
        }
    }

    [Theory]
    [InlineData(0.0, 1.0, 0.0)]
    [InlineData(1.0, 0.0, 5_400_000.0)]
    [InlineData(0.0, -1.0, 10_800_000.0)]
    [InlineData(-1.0, 0.0, -5_400_000.0)]
    [InlineData(1.0, 1.0, 2_700_000.0)]
    [InlineData(-1.0, 1.0, -2_700_000.0)]
    [InlineData(1.0, -1.0, 8_100_000.0)]
    [InlineData(-1.0, -1.0, -8_100_000.0)]
    public void Atan2_places_the_eight_octant_boundaries(double y, double x, double expected)
    {
        // §20.1.9.11 spells `at2 x y` as arctan(y / x), and the two-argument form is what places
        // the result in the right quadrant — arctan of the ratio alone cannot tell (1,1) from
        // (−1,−1). These eight are where a quadrant slip shows.
        DegreeTrig.Atan2(y, x).ShouldBe(expected, 1e-6, FormattableString.Invariant($"atan2({y}, {x})"));
    }

    [Fact]
    public void Atan2_of_zero_and_zero_is_not_a_number()
    {
        // FS-19 OPEN-31's reading implemented. §20.1.9.11 writes the operator as arctan(y / x), and
        // 0/0 is not a number; the two-argument convention of returning zero there is a value no
        // text in front of this engine states, so it is not invented. The evaluator turns the NaN
        // into a refusal — ShapeOutlineTests holds that half.
        double.IsNaN(DegreeTrig.Atan2(0.0, 0.0)).ShouldBeTrue();
        double.IsNaN(DegreeTrig.Atan2(double.NaN, 1.0)).ShouldBeTrue();
        double.IsNaN(DegreeTrig.Atan2(1.0, double.PositiveInfinity)).ShouldBeTrue();
    }

    [Fact]
    public void Atan2_round_trips_through_sin_and_cos_across_the_whole_circle()
    {
        // The strongest available statement about the arc tangent without a second implementation
        // of it: take a point on the unit circle at a known angle, recover the angle, and check the
        // recovered angle puts the point back. It closes the loop over sin, cos AND atan2 together,
        // so an error in any one of the three shows.
        for (double units = -21_000_000.0; units <= 21_000_000.0; units += 137_000.0)
        {
            double x = DegreeTrig.Cos(units);
            double y = DegreeTrig.Sin(units);

            double recovered = DegreeTrig.Atan2(y, x);

            DegreeTrig.Cos(recovered).ShouldBe(x, 1e-12, FormattableString.Invariant($"cos at {units}"));
            DegreeTrig.Sin(recovered).ShouldBe(y, 1e-12, FormattableString.Invariant($"sin at {units}"));
        }
    }

    [Fact]
    public void Atan2_agrees_with_a_decimal_series_reference_at_a_fractional_angle()
    {
        // A reference the test computes itself, in decimal, so the comparison is not against the
        // library this type exists to avoid. atan(0.3) by its own series, converted to
        // sixty-thousandths.
        decimal t = 0.3m;
        decimal term = t;
        decimal sum = t;
        for (int n = 1; n <= 40; n++)
        {
            term = -term * t * t;
            sum += term / ((2 * n) + 1);
        }

        double expected = (double)(sum * 180m / 3.141592653589793238462643383m) * 60_000.0;

        DegreeTrig.Atan2(0.3, 1.0).ShouldBe(expected, 1e-6);
    }

    [Fact]
    public void Every_fractional_entry_point_returns_the_same_bits_twice()
    {
        // FS-00 §3 R4 at the smallest seam there is. Round-trip spelling rather than a tolerance:
        // two doubles with the same "R" are the same double.
        foreach (double units in (double[])[1.0, 1_650_000.0, 2_700_001.0, -7_777_777.0, 19_999_999.0])
        {
            Spell(DegreeTrig.Sin(units)).ShouldBe(Spell(DegreeTrig.Sin(units)));
            Spell(DegreeTrig.Cos(units)).ShouldBe(Spell(DegreeTrig.Cos(units)));
            Spell(DegreeTrig.Tan(units)).ShouldBe(Spell(DegreeTrig.Tan(units)));
            Spell(DegreeTrig.Atan2(units, 12_345.0)).ShouldBe(Spell(DegreeTrig.Atan2(units, 12_345.0)));
        }
    }

    [Fact]
    public void A_non_finite_angle_yields_NaN_rather_than_an_exception()
    {
        // The fractional entry points are reached from a guide chain, which a hostile custGeom can
        // drive to an infinity; propagating it is what lets FS-19 §2.3 rule 7 see it, and the
        // integer entry points' throw would be the wrong shape here.
        double.IsNaN(DegreeTrig.Sin(double.PositiveInfinity)).ShouldBeTrue();
        double.IsNaN(DegreeTrig.Cos(double.NaN)).ShouldBeTrue();
        double.IsNaN(DegreeTrig.Tan(double.NegativeInfinity)).ShouldBeTrue();
    }

    private static string Spell(double value) => value.ToString("R", CultureInfo.InvariantCulture);
}
