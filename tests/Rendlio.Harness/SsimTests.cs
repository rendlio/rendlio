using System.Globalization;

namespace Rendlio.Harness;

/// <summary>
/// FS-13 §3 step 4's first bullet: the parameters, the window, and three windows small enough to
/// work out by hand.
/// </summary>
/// <remarks>
/// <para>The derivations behind the three cases are written out in
/// <c>tests/Rendlio.Harness/README.md</c> §6.1, in enough detail to be redone with a calculator. They
/// are here as closed forms as well as as literals, so a reader can see the arithmetic and a
/// maintainer can see the number it produces.</para>
/// <para>Each case is 11 × 11 — exactly one window position — because that is the size at which
/// SSIM is a formula rather than a mean of two million of them. Between them they exercise both
/// factors separately and then together: case 1 has no variance anywhere and is the luminance term
/// alone, case 2 has equal means and is the contrast-structure term alone, case 3 has neither.</para>
/// </remarks>
public sealed class SsimTests
{
    /// <summary>The window's side, which is also every test image's side here.</summary>
    private const int Side = SsimParameters.WindowPx;

    /// <summary>
    /// The centre weight of the normalised 1-D Gaussian, to the precision the derivations use.
    /// </summary>
    /// <remarks>
    /// <c>w₅ = 1 / Σₖ exp(−(k−5)²/(2·1.5²))</c>, and the sum is
    /// <c>1 + 2(e^−²ᐟ⁹ + e^−⁸ᐟ⁹ + e^−² + e^−³²ᐟ⁹ + e^−⁵⁰ᐟ⁹) = 3.759232795169263</c>. Two of the three
    /// cases below are stated in terms of it, so it is pinned rather than trusted.
    /// </remarks>
    private const double CentreWeight = 0.26601172486179436;

    [Fact]
    public void The_parameters_are_the_ones_fs13_step_4_and_the_rubric_state()
    {
        string fs13 = File.ReadAllText(HarnessFixturePaths.Fs13);
        string rubric = File.ReadAllText(HarnessFixturePaths.Rubric);

        // FS-13 §3 step 4's own sentence, and RUBRIC §2's definition of the same quantity. Read out
        // of both documents rather than restated here: the parameters are specification, and a
        // change to one of them has to arrive as a red test.
        const string Sentence = "11×11 Gaussian window, σ = 1.5, K1 = 0.01, K2 = 0.03, L = 255, "
            + "stride 1, mean over all window positions, no downsampling";

        fs13.ShouldContain(Sentence, Case.Sensitive);
        rubric.ShouldContain(
            "11×11 Gaussian window, σ = 1.5, K1 = 0.01, K2 = 0.03, L = 255",
            Case.Sensitive,
            "RUBRIC §2's SSIM definition");

        SsimParameters.WindowPx.ShouldBe(11);
        SsimParameters.Sigma.ShouldBe(1.5);
        SsimParameters.K1.ShouldBe(0.01);
        SsimParameters.K2.ShouldBe(0.03);
        SsimParameters.DynamicRange.ShouldBe(255.0);
        SsimParameters.StridePx.ShouldBe(1);

        SsimParameters.C1.ShouldBe(6.5025, 1e-12);
        SsimParameters.C2.ShouldBe(58.5225, 1e-12);
    }

    [Fact]
    public void The_parameters_are_not_declared_in_the_harness_config()
    {
        // FS-13 OPEN-7's fallback, mechanically. The sweep's own task ends "fix parameters in
        // harness config", and until it has run they are constants cited to the FS — a config key
        // would be a movable face on a number nobody may move, and HarnessConfigReader rejects an
        // undeclared key in any case.
        string[] lines = File.ReadAllLines(
            Path.Combine(HarnessFixturePaths.Root, "spec", "harness-config.yaml"));

        // Keys, not prose: a comment in that file is free to discuss any of this, and the thing that
        // would matter is a run being able to set one.
        string[] declared =
        [
            .. lines
                .Select(static line => line.Trim())
                .Where(static line => line.Length > 0 && !line.StartsWith('#') && line.Contains(':', StringComparison.Ordinal))
                .Select(static line => line[..line.IndexOf(':', StringComparison.Ordinal)].TrimStart('-', ' ')),
        ];

        // Self-check: a moved or renamed file would leave the assertion below reading nothing.
        declared.ShouldContain("version");
        declared.ShouldContain("rubric");

        foreach (string key in declared)
        {
            foreach (string parameter in (string[])["ssim", "sigma", "window", "k1", "k2", "downsampl"])
            {
                key.Contains(parameter, StringComparison.OrdinalIgnoreCase).ShouldBeFalse(
                    "spec/harness-config.yaml declares '" + key + "'. FS-13 §3 step 4's SSIM "
                        + "parameters are constants cited to the FS until OPEN-7's sweep has run.");
            }
        }
    }

    [Fact]
    public void The_window_is_a_normalised_gaussian_and_is_symmetric()
    {
        IReadOnlyList<double> window = SsimParameters.Window;

        window.Count.ShouldBe(Side);
        window.Sum().ShouldBe(1.0, 1e-15, "the weights are a mean's, so they sum to one");
        window[5].ShouldBe(CentreWeight, 1e-15);

        for (int k = 0; k < Side; k++)
        {
            window[k].ShouldBe(window[Side - 1 - k], 1e-18, "symmetric about the centre");
            window[k].ShouldBeGreaterThan(0.0);
        }

        // Every weight is the Gaussian's, scaled by one factor. Stated as a ratio so the assertion
        // does not depend on the normaliser it is checking.
        for (int k = 0; k < Side; k++)
        {
            double offset = k - 5.0;
            double raw = Math.Exp(-(offset * offset) / (2.0 * SsimParameters.Sigma * SsimParameters.Sigma));

            (window[k] / window[5]).ShouldBe(raw, 1e-12, "weight " + k.ToString(CultureInfo.InvariantCulture));
        }
    }

    /// <summary>
    /// Hand case 1 — two flat fields. Luminance term alone; the window cancels out entirely.
    /// </summary>
    /// <remarks>
    /// With <c>x ≡ 100</c> and <c>y ≡ 120</c> every weighted variance and the covariance are zero,
    /// so the contrast-structure factor is <c>C₂/C₂ = 1</c> whatever the weights are, and
    /// <c>SSIM = (2·100·120 + C₁)/(100² + 120² + C₁) = 24006.5025/24406.5025 = 0.983611</c>.
    /// Because the weights cancel, this case checks the constants and the shape of the formula and
    /// nothing about the Gaussian — which is what makes it the first one.
    /// </remarks>
    [Fact]
    public void Hand_case_1_two_flat_fields_is_the_luminance_term_alone()
    {
        byte[] oracle = Flat(100);
        byte[] candidate = Flat(120);

        double closed = ((2.0 * 100.0 * 120.0) + SsimParameters.C1)
            / ((100.0 * 100.0) + (120.0 * 120.0) + SsimParameters.C1);

        closed.ShouldBe(0.9836109249983688, 1e-15);

        SsimMeasurement measured = Ssim.Compute(oracle, candidate, Side, Side);

        measured.Windows.ShouldBe(1, "an 11 × 11 image has exactly one window position");
        measured.Mean.ShouldNotBeNull().ShouldBe(closed, 1e-9);
    }

    /// <summary>
    /// Hand case 2 — a lit column against a lit row. Contrast-structure term alone.
    /// </summary>
    /// <remarks>
    /// <para><c>x</c> is 255 down column 5 and 0 elsewhere; <c>y</c> is 255 along row 5 and 0
    /// elsewhere. Because each marginal of the window sums to 1, <c>μx = μy = 255·w₅</c> and
    /// <c>σx² = σy² = 255²·w₅(1 − w₅)</c>, so the luminance factor is exactly 1. The two lit lines
    /// meet at exactly one pixel, whose weight is <c>w₅²</c>, so
    /// <c>σxy = 255²w₅² − μxμy = 0</c> — the covariance vanishes.</para>
    /// <para>What is left is <c>SSIM = C₂/(σx² + σy² + C₂) = 58.5225/(2·12696.0979 + 58.5225) =
    /// 0.0022994</c>. It is the case that would pass with the wrong window and fail with none: every
    /// number in it except <c>C₂</c> is a function of <c>w₅</c>.</para>
    /// </remarks>
    [Fact]
    public void Hand_case_2_a_lit_column_against_a_lit_row_is_the_structure_term_alone()
    {
        byte[] oracle = Column(255);
        byte[] candidate = Row(255);

        double variance = 255.0 * 255.0 * CentreWeight * (1.0 - CentreWeight);
        variance.ShouldBe(12696.097898537526, 1e-9);

        double closed = SsimParameters.C2 / ((2.0 * variance) + SsimParameters.C2);
        closed.ShouldBe(0.002299443941695184, 1e-15);

        SsimMeasurement measured = Ssim.Compute(oracle, candidate, Side, Side);

        measured.Windows.ShouldBe(1);
        measured.Mean.ShouldNotBeNull().ShouldBe(closed, 1e-9);
    }

    /// <summary>
    /// Hand case 3 — the same lit column at two intensities. Both terms at once.
    /// </summary>
    /// <remarks>
    /// <c>x</c> is 255 down column 5, <c>y</c> is 128 down the same column. Then
    /// <c>μx = 255w₅</c>, <c>μy = 128w₅</c>, <c>σx² = 255²w₅(1−w₅)</c>, <c>σy² = 128²w₅(1−w₅)</c> and
    /// <c>σxy = 255·128·w₅(1−w₅)</c>, and the two factors multiply out to <b>0.6437687</b>. It is
    /// the case that separates a covariance computed as <c>E[xy] − μxμy</c> from one computed with a
    /// sign or a mean out of place: neither factor is 1, and neither is close to it.
    /// </remarks>
    [Fact]
    public void Hand_case_3_one_lit_column_at_two_intensities_exercises_both_terms()
    {
        byte[] oracle = Column(255);
        byte[] candidate = Column(128);

        double meanOracle = 255.0 * CentreWeight;
        double meanCandidate = 128.0 * CentreWeight;
        double spread = CentreWeight * (1.0 - CentreWeight);
        double varianceOracle = 255.0 * 255.0 * spread;
        double varianceCandidate = 128.0 * 128.0 * spread;
        double covariance = 255.0 * 128.0 * spread;

        double closed =
            (((2.0 * meanOracle * meanCandidate) + SsimParameters.C1) * ((2.0 * covariance) + SsimParameters.C2))
            / (((meanOracle * meanOracle) + (meanCandidate * meanCandidate) + SsimParameters.C1)
                * (varianceOracle + varianceCandidate + SsimParameters.C2));

        closed.ShouldBe(0.6437687027549396, 1e-12);

        SsimMeasurement measured = Ssim.Compute(oracle, candidate, Side, Side);

        measured.Windows.ShouldBe(1);
        measured.Mean.ShouldNotBeNull().ShouldBe(closed, 1e-9);
    }

    [Fact]
    public void Two_identical_planes_score_exactly_one()
    {
        // Exactly. spec/fixtures/HARNESS/harness-identical-pair/ commits `exactly 1.0` for its page,
        // and the reason that is reachable is arithmetic rather than luck — see Ssim's remarks.
        byte[] plane = Noise(37, 31, 29);

        SsimMeasurement measured = Ssim.Compute(plane, plane, 31, 29);

        measured.Windows.ShouldBe((31 - 10) * (29 - 10));
        measured.Mean.ShouldNotBeNull().ShouldBe(1.0);
    }

    [Fact]
    public void The_window_count_is_every_position_wholly_inside_at_stride_one()
    {
        byte[] oracle = Noise(11, 40, 30);
        byte[] candidate = Noise(12, 40, 30);

        // FS-13 §3 step 4: stride 1, mean over all window positions. Over a W × H plane that is
        // (W − 10) × (H − 10) — the arithmetic both HARNESS fixture READMEs derive their bounds
        // from, on a 1275 × 1650 px page.
        Ssim.Compute(oracle, candidate, 40, 30).Windows.ShouldBe(30 * 20);
        RasterConstants.ToPixels(612.0).ShouldBe(1275);
        RasterConstants.ToPixels(792.0).ShouldBe(1650);
        ((long)(1275 - 10) * (1650 - 10)).ShouldBe(2_074_600L);
    }

    [Fact]
    public void A_plane_narrower_than_the_window_has_no_measurement_rather_than_a_zero()
    {
        byte[] oracle = Flat(10, 10, 40);
        byte[] candidate = Flat(200, 10, 40);

        SsimMeasurement measured = Ssim.Compute(oracle, candidate, 10, 40);

        measured.Windows.ShouldBe(0);
        measured.Mean.ShouldBeNull(
            "a plane with no window position has no structural similarity; 0.0 would read as a "
                + "total mismatch and 1.0 as a perfect one, and neither was measured");
    }

    [Fact]
    public void A_region_measures_only_the_windows_wholly_inside_it()
    {
        // A 40 × 30 plane, identical everywhere except a single differing pixel at (5, 5). The
        // region (12, 12) 20 × 14 cannot see it: the nearest window position wholly inside the
        // region starts at (12, 12), and the differing pixel is six columns to its left.
        byte[] oracle = Flat(90, 40, 30);
        byte[] candidate = Flat(90, 40, 30);
        candidate[(5 * 40) + 5] = 200;

        var inside = new PixelRect(12, 12, 20, 14);
        SsimMeasurement regional = Ssim.Compute(oracle, candidate, 40, 30, inside);

        regional.Windows.ShouldBe((20 - 10) * (14 - 10));
        regional.Mean.ShouldNotBeNull().ShouldBe(1.0, "nothing inside this region differs");

        // The same measurement over a region that does contain it is not 1.0, so the assertion
        // above is about where the windows are and not about the planes being equal.
        SsimMeasurement over = Ssim.Compute(oracle, candidate, 40, 30, new PixelRect(0, 0, 20, 20));
        over.Mean.ShouldNotBeNull().ShouldBeLessThan(1.0);

        // And the whole plane agrees with the region that contains the difference.
        Ssim.Compute(oracle, candidate, 40, 30).Mean.ShouldNotBeNull().ShouldBeLessThan(1.0);
    }

    [Fact]
    public void A_region_smaller_than_the_window_has_no_measurement()
    {
        byte[] oracle = Flat(90, 40, 30);
        byte[] candidate = Flat(10, 40, 30);

        // The shape a table mask over a hairline rule always has: 36 pt long and one pixel thick.
        SsimMeasurement measured = Ssim.Compute(oracle, candidate, 40, 30, new PixelRect(2, 4, 30, 1));

        measured.Windows.ShouldBe(0);
        measured.Mean.ShouldBeNull();
    }

    [Fact]
    public void A_pair_of_planes_that_disagree_about_their_extent_is_refused()
    {
        byte[] oracle = Flat(90, 40, 30);
        byte[] candidate = Flat(90, 40, 29);

        Should.Throw<ArgumentOutOfRangeException>(
            () => Ssim.Compute(oracle, candidate, 40, 30));
    }

    [Fact]
    public void A_region_outside_the_plane_is_refused_rather_than_read_off_the_end()
    {
        byte[] plane = Flat(90, 40, 30);

        Should.Throw<ArgumentOutOfRangeException>(
            () => Ssim.Compute(plane, plane, 40, 30, new PixelRect(30, 0, 20, 20)));
        Should.Throw<ArgumentOutOfRangeException>(
            () => Ssim.Compute(plane, plane, 40, 30, new PixelRect(-1, 0, 20, 20)));
    }

    [Fact]
    public void A_cancelled_measurement_stops()
    {
        byte[] plane = Noise(5, 60, 60);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Should.Throw<OperationCanceledException>(
            () => Ssim.Compute(plane, plane, 60, 60, cancelled.Token));
    }

    /// <summary>An 11 × 11 plane of one value.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The plane.</returns>
    private static byte[] Flat(byte value) => Flat(value, Side, Side);

    /// <summary>A plane of one value.</summary>
    /// <param name="value">The value.</param>
    /// <param name="width">Its width.</param>
    /// <param name="height">Its height.</param>
    /// <returns>The plane.</returns>
    private static byte[] Flat(byte value, int width, int height)
    {
        byte[] plane = new byte[width * height];
        Array.Fill(plane, value);

        return plane;
    }

    /// <summary>An 11 × 11 plane, black but for the centre column.</summary>
    /// <param name="value">The column's value.</param>
    /// <returns>The plane.</returns>
    private static byte[] Column(byte value)
    {
        byte[] plane = new byte[Side * Side];
        for (int row = 0; row < Side; row++)
        {
            plane[(row * Side) + 5] = value;
        }

        return plane;
    }

    /// <summary>An 11 × 11 plane, black but for the centre row.</summary>
    /// <param name="value">The row's value.</param>
    /// <returns>The plane.</returns>
    private static byte[] Row(byte value)
    {
        byte[] plane = new byte[Side * Side];
        Array.Fill(plane, value, 5 * Side, Side);

        return plane;
    }

    /// <summary>
    /// A deterministic pseudo-random plane. Structure rather than flatness is what makes the
    /// identity case above worth asserting, and this harness has no random source by design
    /// (FS-00 §3 R4), so the values come from a stated recurrence.
    /// </summary>
    /// <param name="seed">The recurrence's seed.</param>
    /// <param name="width">The plane's width.</param>
    /// <param name="height">Its height.</param>
    /// <returns>The plane.</returns>
    private static byte[] Noise(int seed, int width, int height)
    {
        byte[] plane = new byte[width * height];
        uint state = (uint)seed;

        for (int index = 0; index < plane.Length; index++)
        {
            state = (state * 1664525u) + 1013904223u;
            plane[index] = (byte)(state >> 24);
        }

        return plane;
    }
}
