using System.Globalization;

namespace Rendlio.Harness;

/// <summary>
/// FS-13 §3 step 4's colour metric, against published reference data and against the one fixture
/// that commits a value for it.
/// </summary>
/// <remarks>
/// <para><strong>The reference data is Sharma, Wu &amp; Dalal's.</strong> "The CIEDE2000
/// color-difference formula: implementation notes, supplementary test data, and mathematical
/// observations" (Color Research and Application, 2005) publishes 34 Lab pairs chosen to exercise
/// every branch of the formula — the hue discontinuity at 0°/360°, a chroma of exactly zero, the
/// arctangent's quadrants, and the <c>R_T</c> rotation term around 275° — and they are the standard
/// conformance set for an implementation of it. All 34 rows are below, numbered as the paper
/// numbers them, and every one is asserted. They are measurements published as a conformance table,
/// not anybody's prose.</para>
/// <para><strong>Why the rows are stated in Lab and not in sRGB.</strong> The pairs are Lab
/// coordinates, so they test <see cref="Ciede2000.Difference(LabColour, LabColour)"/> without the
/// white point, the matrix or the transfer function in the way. Those three are tested separately,
/// against the Lab coordinates <c>spec/fixtures/HARNESS/harness-colour-delta/README.md</c> tabulates
/// for its own two fills — which is the only place in the repo where the whole chain is committed
/// to four decimals.</para>
/// </remarks>
public sealed class Ciede2000Tests
{
    /// <summary>How far a computed <c>ΔE₀₀</c> may sit from a published one.</summary>
    /// <remarks>
    /// The paper prints four decimals, so a correct implementation agrees to within half of the
    /// last one. Anything looser would accept the classic mistakes this set exists to catch: the
    /// 360°-wrap rows differ from a naive implementation by whole units.
    /// </remarks>
    private const double PublishedTolerance = 0.00005;

    /// <summary>Sharma et al.'s 34 supplementary pairs: row number, both Lab colours, published ΔE₀₀.</summary>
    private static readonly (int Row, double L1, double A1, double B1, double L2, double A2, double B2, double Expected)[] Published =
    [
        (1, 50.0000, 2.6772, -79.7751, 50.0000, 0.0000, -82.7485, 2.0425),
        (2, 50.0000, 3.1571, -77.2803, 50.0000, 0.0000, -82.7485, 2.8615),
        (3, 50.0000, 2.8361, -74.0200, 50.0000, 0.0000, -82.7485, 3.4412),
        (4, 50.0000, -1.3802, -84.2814, 50.0000, 0.0000, -82.7485, 1.0000),
        (5, 50.0000, -1.1848, -84.8006, 50.0000, 0.0000, -82.7485, 1.0000),
        (6, 50.0000, -0.9009, -85.5211, 50.0000, 0.0000, -82.7485, 1.0000),
        (7, 50.0000, 0.0000, 0.0000, 50.0000, -1.0000, 2.0000, 2.3669),
        (8, 50.0000, -1.0000, 2.0000, 50.0000, 0.0000, 0.0000, 2.3669),
        (9, 50.0000, 2.4900, -0.0010, 50.0000, -2.4900, 0.0009, 7.1792),
        (10, 50.0000, 2.4900, -0.0010, 50.0000, -2.4900, 0.0010, 7.1792),
        (11, 50.0000, 2.4900, -0.0010, 50.0000, -2.4900, 0.0011, 7.2195),
        (12, 50.0000, 2.4900, -0.0010, 50.0000, -2.4900, 0.0012, 7.2195),
        (13, 50.0000, -0.0010, 2.4900, 50.0000, 0.0009, -2.4900, 4.8045),
        (14, 50.0000, -0.0010, 2.4900, 50.0000, 0.0010, -2.4900, 4.8045),
        (15, 50.0000, -0.0010, 2.4900, 50.0000, 0.0011, -2.4900, 4.7461),
        (16, 50.0000, 2.5000, 0.0000, 50.0000, 0.0000, -2.5000, 4.3065),
        (17, 50.0000, 2.5000, 0.0000, 73.0000, 25.0000, -18.0000, 27.1492),
        (18, 50.0000, 2.5000, 0.0000, 61.0000, -5.0000, 29.0000, 22.8977),
        (19, 50.0000, 2.5000, 0.0000, 56.0000, -27.0000, -3.0000, 31.9030),
        (20, 50.0000, 2.5000, 0.0000, 58.0000, 24.0000, 15.0000, 19.4535),
        (21, 50.0000, 2.5000, 0.0000, 50.0000, 3.1736, 0.5854, 1.0000),
        (22, 50.0000, 2.5000, 0.0000, 50.0000, 3.2972, 0.0000, 1.0000),
        (23, 50.0000, 2.5000, 0.0000, 50.0000, 1.8634, 0.5757, 1.0000),
        (24, 50.0000, 2.5000, 0.0000, 50.0000, 3.2592, 0.3350, 1.0000),
        (25, 60.2574, -34.0099, 36.2677, 60.4626, -34.1751, 39.4387, 1.2644),
        (26, 63.0109, -31.0961, -5.8663, 62.8187, -29.7946, -4.0864, 1.2630),
        (27, 61.2901, 3.7196, -5.3901, 61.4292, 2.2480, -4.9620, 1.8731),
        (28, 35.0831, -44.1164, 3.7933, 35.0232, -40.0716, 1.5901, 1.8645),
        (29, 22.7233, 20.0904, -46.6940, 23.0331, 14.9730, -42.5619, 2.0373),
        (30, 36.4612, 47.8580, 18.3852, 36.2715, 50.5065, 21.2231, 1.4146),
        (31, 90.8027, -2.0831, 1.4410, 91.1528, -1.6435, 0.0447, 1.4441),
        (32, 90.9257, -0.5406, -0.9208, 88.6381, -0.8985, -0.7239, 1.5381),
        (33, 6.7747, -0.2908, -2.4247, 5.8714, -0.0985, -2.2286, 0.6377),
        (34, 2.0776, 0.0795, -1.1350, 0.9033, -0.0636, -0.5514, 0.9082),
    ];

    /// <summary>The published pairs, one per theory case.</summary>
    public static TheoryData<int, double, double, double, double, double, double, double> PublishedPairs
    {
        get
        {
            var data = new TheoryData<int, double, double, double, double, double, double, double>();
            foreach ((int row, double l1, double a1, double b1, double l2, double a2, double b2, double expected)
                in Published)
            {
                data.Add(row, l1, a1, b1, l2, a2, b2, expected);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(PublishedPairs))]
    public void Every_published_reference_pair_comes_out_at_its_published_value(
        int row,
        double l1,
        double a1,
        double b1,
        double l2,
        double a2,
        double b2,
        double expected)
    {
        double measured = Ciede2000.Difference(new LabColour(l1, a1, b1), new LabColour(l2, a2, b2));

        measured.ShouldBe(
            expected,
            PublishedTolerance,
            "Sharma, Wu & Dalal (2005) supplementary row "
                + row.ToString(CultureInfo.InvariantCulture));
    }

    [Fact]
    public void The_reference_set_is_all_thirty_four_rows()
    {
        // A self-check on the table above: a row deleted to make a failure go away would otherwise
        // leave the theory passing over whatever was left.
        Published.Length.ShouldBe(34);
        Published.Select(row => row.Row).ShouldBe(Enumerable.Range(1, 34));
    }

    [Fact]
    public void The_metric_is_symmetric()
    {
        // Rows 7 and 8 are the same pair in both orders and the paper gives them one value, so the
        // published set states this for one pair. It holds for all of them: ΔE₀₀ is a distance.
        foreach ((_, double l1, double a1, double b1, double l2, double a2, double b2, _) in Published)
        {
            var one = new LabColour(l1, a1, b1);
            var other = new LabColour(l2, a2, b2);

            Ciede2000.Difference(one, other).ShouldBe(Ciede2000.Difference(other, one), 1e-12);
        }
    }

    [Fact]
    public void A_colour_against_itself_is_exactly_zero()
    {
        // Exactly, not nearly — every difference in the formula is zero and the root of zero is
        // zero. RegionAnalysis relies on it: an unchanged pixel is skipped rather than evaluated,
        // and that is only sound because the value it would have got is this one.
        foreach ((_, double l, double a, double b, _, _, _, _) in Published)
        {
            var colour = new LabColour(l, a, b);

            Ciede2000.Difference(colour, colour).ShouldBe(0.0);
        }

        Ciede2000.Difference(Ciede2000.ToLab(0x63, 0x8E, 0xC6), Ciede2000.ToLab(0x63, 0x8E, 0xC6))
            .ShouldBe(0.0);
    }

    /// <summary>
    /// The whole sRGB → Lab chain, against the coordinates the colour-delta fixture tabulates.
    /// </summary>
    /// <remarks>
    /// <c>spec/fixtures/HARNESS/harness-colour-delta/README.md</c> states both fills' Lab
    /// coordinates to four decimals "so it can be recomputed by hand rather than taken on trust",
    /// under the IEC 61966-2-1 white point. Reproducing them is what pins the transfer function, the
    /// matrix and the white point at once — a D50 implementation gets the same fixture's ΔE₀₀ wrong
    /// by 27 % and would land somewhere else entirely here.
    /// </remarks>
    [Fact]
    public void The_fixtures_two_fills_land_on_the_lab_coordinates_its_readme_tabulates()
    {
        LabColour oracle = Ciede2000.ToLab(
            HarnessPairs.CfOracleFill.Red,
            HarnessPairs.CfOracleFill.Green,
            HarnessPairs.CfOracleFill.Blue);
        LabColour candidate = Ciede2000.ToLab(
            HarnessPairs.CfCandidateFill.Red,
            HarnessPairs.CfCandidateFill.Green,
            HarnessPairs.CfCandidateFill.Blue);

        oracle.L.ShouldBe(58.1073, 0.00005);
        oracle.A.ShouldBe(0.9677, 0.00005);
        oracle.B.ShouldBe(-33.5289, 0.00005);

        candidate.L.ShouldBe(59.0332, 0.00005);
        candidate.A.ShouldBe(-10.0603, 0.00005);
        candidate.B.ShouldBe(-21.9457, 0.00005);
    }

    [Fact]
    public void The_fixtures_two_fills_are_the_colour_difference_its_fragment_commits()
    {
        double measured = Ciede2000.Difference(
            HarnessPairs.CfOracleFill.Red,
            HarnessPairs.CfOracleFill.Green,
            HarnessPairs.CfOracleFill.Blue,
            HarnessPairs.CfCandidateFill.Red,
            HarnessPairs.CfCandidateFill.Green,
            HarnessPairs.CfCandidateFill.Blue);

        // The fixture's README derives 8.000336 and its fragment commits 8.0 ± 0.05. Both are
        // asserted: the interval is the contract and the six-figure value is what tells a D65
        // reading from the D50 one that the interval also happens to exclude.
        measured.ShouldBe(8.000336, 0.00001);
        measured.ShouldBe(8.0, 0.05);
    }

    [Fact]
    public void Black_and_white_are_where_the_lab_scale_puts_them()
    {
        LabColour black = Ciede2000.ToLab(0, 0, 0);
        black.L.ShouldBe(0.0);
        black.A.ShouldBe(0.0);
        black.B.ShouldBe(0.0);

        // White lands at L* = 100 to within a thousandth, and its chromaticity within two
        // hundredths of neutral rather than exactly on it: the published sRGB matrix rounds to a
        // white of (0.95047, 1, 1.08883) and the standard's own chromaticity gives
        // (0.9504559, 1, 1.0890578). Ciede2000's remarks say why the pair is kept as published
        // rather than reconciled, and this is the size of the discrepancy.
        LabColour white = Ciede2000.ToLab(255, 255, 255);
        white.L.ShouldBe(100.0, 0.001);
        white.A.ShouldBe(0.0, 0.02);
        white.B.ShouldBe(0.0, 0.02);

        // The difference between them is the whole lightness range, which is what a scale that had
        // silently lost its transfer function would not produce.
        Ciede2000.Difference(black, white).ShouldBeGreaterThan(90.0);
    }

    [Fact]
    public void One_grey_level_apart_is_a_small_difference_and_not_a_zero()
    {
        // The colour-delta pair is built so its two greyscale derivations differ by one level while
        // the colours are 8 apart; this is the other side of that — a genuine one-level difference
        // is small, and it is not nothing.
        double measured = Ciede2000.Difference(128, 128, 128, 129, 129, 129);

        measured.ShouldBeGreaterThan(0.0);
        measured.ShouldBeLessThan(1.0);
    }
}
