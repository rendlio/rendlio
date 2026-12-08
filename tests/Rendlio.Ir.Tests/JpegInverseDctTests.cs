using System.Globalization;

namespace Rendlio.Ir.Tests;

/// <summary>
/// <see cref="JpegDecoder"/>'s inverse DCT against ITU-T T.81 §A.3.3's own definition, evaluated in
/// <see cref="double"/> here and in fixed point there.
/// </summary>
/// <remarks>
/// <para>
/// <b>This is the only claim in the suite grounded in a formula rather than in another decoder's
/// answer.</b> <c>JpegDeterminismTests</c> pins digests of this decoder's own output, which catches
/// a change but blesses whatever was there first; <c>JpegDecoderDifferentialTests</c> compares
/// against libjpeg-turbo with ceilings of 1, 2, 7 and 20, which has room for a small transform
/// defect to sit inside. The sixty-four constants of <c>JpegDecoder.Cosines</c> are written into the
/// source as literals precisely so that no start-up <c>Math.Cos</c> can make them the host's — and
/// that argument is also the argument for checking them against the formula somewhere. Here.
/// </para>
/// <para>
/// <b>Basis by basis, which is what a transposition cannot survive.</b> A block with exactly one
/// non-zero coefficient decodes to exactly one basis function, so the sweep below drives all
/// sixty-four of them one at a time: swapping two table entries of equal magnitude — <c>±6393</c>
/// occurs eight times — changes no digest's plausibility and no differential ceiling, and moves
/// every sample of the two bases involved. The full-block case afterwards is the cross-term half,
/// which single bases cannot reach.
/// </para>
/// <para>
/// <b>The tolerance is real-valued and it is half a count plus the arithmetic's own error.</b> The
/// decoder answers <c>floor(x + ½)</c> over a fixed-point <c>x</c> whose distance from the real
/// transform is bounded by the table's rounding — half a unit of 2⁻¹⁶ per term, eight terms, twice
/// — which is under 0.02 of a sample for the coefficient magnitudes used here. So the assertion is
/// that the byte is within <see cref="Tolerance"/> of the real-valued sample, which is exact where
/// "≤ 1 count" would be slack: it admits the rounding and nothing else.
/// </para>
/// <para>
/// <b>No file in <c>spec/jpeg-cases/</c> could do this.</b> An isolated basis function is not
/// something an encoder emits, and the corpus is deliberately what a real encoder wrote.
/// <see cref="JpegWriter"/> is what puts a chosen coefficient in front of the decoder, and it is
/// not an oracle for anything: every expectation below is computed from §A.3.3.
/// </para>
/// </remarks>
public class JpegInverseDctTests
{
    /// <summary>FS-12 §11.2's registry value, so the decode runs at the cap the product uses.</summary>
    private const long MaxPixels = 100_000_000L;

    /// <summary>One block's side.</summary>
    private const int Side = 8;

    /// <summary>T.81 §F.1.2.1's level shift for 8-bit samples.</summary>
    private const int LevelShift = 128;

    /// <summary>
    /// How far a decoded byte may sit from the real-valued sample: half a count for the rounding,
    /// plus a hundredth for the fixed-point table's accumulated error at these magnitudes.
    /// </summary>
    private const double Tolerance = 0.51;

    /// <summary>
    /// The coefficient each single-basis case carries. Large enough that its basis spans ±16
    /// samples and a wrong table entry is unmissable, small enough that nothing clamps.
    /// </summary>
    private const int BasisCoefficient = 64;

    [Fact]
    public void Every_one_of_the_sixty_four_basis_functions_is_the_one_T81_defines()
    {
        // S(v, u) = BasisCoefficient, every other coefficient zero, for each of the 64 positions in
        // turn. The quantization table JpegWriter writes is all ones, so the stored coefficient IS
        // the dequantized one and there is a single number between the file and the formula.
        for (int v = 0; v < Side; v++)
        {
            for (int u = 0; u < Side; u++)
            {
                int[] coefficients = new int[Side * Side];
                coefficients[(v * Side) + u] = BasisCoefficient;

                DecodedImage image = JpegDecoder.Decode(JpegWriter.OneBlock(coefficients), MaxPixels);
                double[] expected = Reference(coefficients);

                Assert.Equal(Side, image.Width);
                Assert.Equal(Side, image.Height);

                for (int y = 0; y < Side; y++)
                {
                    for (int x = 0; x < Side; x++)
                    {
                        int at = (y * Side) + x;
                        double gap = Math.Abs(image.Rgb[at * 3] - expected[at]);

                        Assert.True(
                            gap <= Tolerance,
                            Message(
                                "basis S(" + v + ", " + u + ")",
                                x,
                                y,
                                image.Rgb[at * 3],
                                expected[at],
                                gap));
                    }
                }
            }
        }
    }

    [Fact]
    public void A_block_with_every_coefficient_non_zero_is_the_sum_T81_defines()
    {
        // The cross-term half: sixty-four bases at once, which the sweep above deliberately never
        // adds together. The pattern is arithmetic rather than random so the case is the same case
        // on every run (FS-00 §3 R4 applies to a test's input as much as to a decode), and its
        // values are bounded by 5 so the sum stays inside the 8-bit range with no sample clamped —
        // a clamp would hide exactly the disagreement this is looking for.
        int[] coefficients = new int[Side * Side];
        for (int v = 0; v < Side; v++)
        {
            for (int u = 0; u < Side; u++)
            {
                coefficients[(v * Side) + u] = (((v * 7) + (u * 13)) % 11) - 5;
            }
        }

        DecodedImage image = JpegDecoder.Decode(JpegWriter.OneBlock(coefficients), MaxPixels);
        double[] expected = Reference(coefficients);

        for (int at = 0; at < Side * Side; at++)
        {
            Assert.InRange(expected[at], 1.0, 254.0);

            double gap = Math.Abs(image.Rgb[at * 3] - expected[at]);
            Assert.True(
                gap <= Tolerance,
                Message("full block", at % Side, at / Side, image.Rgb[at * 3], expected[at], gap));
        }
    }

    [Fact]
    public void A_greyscale_frame_puts_the_same_sample_on_all_three_channels()
    {
        // The contract DecodedImage states and the transform does not: one component is replicated
        // rather than left on the red channel, which the two sweeps above would not notice because
        // they read channel 0 only.
        int[] coefficients = new int[Side * Side];
        coefficients[0] = 400;
        coefficients[9] = -120;

        DecodedImage image = JpegDecoder.Decode(JpegWriter.OneBlock(coefficients), MaxPixels);

        for (int at = 0; at < Side * Side; at++)
        {
            Assert.Equal(image.Rgb[at * 3], image.Rgb[(at * 3) + 1]);
            Assert.Equal(image.Rgb[at * 3], image.Rgb[(at * 3) + 2]);
        }

        // And it is not a uniform block, or the equality above would hold of nothing in particular.
        Assert.True(image.Rgb.Distinct().Count() > 1);
    }

    /// <summary>
    /// T.81 §A.3.3's two-dimensional inverse DCT, in <see cref="double"/>, with §F.1.2.1's level
    /// shift and the 8-bit clamp.
    /// </summary>
    /// <param name="coefficients">The dequantized block, natural order: index <c>(v * 8) + u</c>.</param>
    /// <returns>The 64 real-valued samples, row-major.</returns>
    /// <remarks>
    /// Written from the formula rather than from the decoder: the two share no constant, no table
    /// and no loop order, which is what makes an agreement between them evidence.
    /// <c>s(y,x) = ¼ Σᵤ Σᵥ C(u) C(v) S(v,u) cos((2x+1)uπ/16) cos((2y+1)vπ/16)</c>,
    /// <c>C(0) = 1/√2</c>, <c>C(k) = 1</c> otherwise.
    /// </remarks>
    private static double[] Reference(ReadOnlySpan<int> coefficients)
    {
        double[] samples = new double[Side * Side];

        for (int y = 0; y < Side; y++)
        {
            for (int x = 0; x < Side; x++)
            {
                double sum = 0.0;
                for (int v = 0; v < Side; v++)
                {
                    for (int u = 0; u < Side; u++)
                    {
                        int coefficient = coefficients[(v * Side) + u];
                        if (coefficient == 0)
                        {
                            continue;
                        }

                        double cu = u == 0 ? 1.0 / Math.Sqrt(2.0) : 1.0;
                        double cv = v == 0 ? 1.0 / Math.Sqrt(2.0) : 1.0;

                        sum += cu * cv * coefficient
                            * Math.Cos(((2 * x) + 1) * u * Math.PI / 16.0)
                            * Math.Cos(((2 * y) + 1) * v * Math.PI / 16.0);
                    }
                }

                samples[(y * Side) + x] = Math.Clamp((sum / 4.0) + LevelShift, 0.0, 255.0);
            }
        }

        return samples;
    }

    /// <summary>The failure message, which has to say which basis and which sample.</summary>
    /// <param name="what">Which case.</param>
    /// <param name="x">Column.</param>
    /// <param name="y">Row.</param>
    /// <param name="decoded">What the decoder produced.</param>
    /// <param name="expected">What §A.3.3 gives.</param>
    /// <param name="gap">The distance between them.</param>
    /// <returns>The message.</returns>
    private static string Message(string what, int x, int y, byte decoded, double expected, double gap) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{what} at ({x}, {y}): decoded {decoded}, T.81 §A.3.3 gives {expected:F4}, off by {gap:F4}, above the {Tolerance} this transform's rounding accounts for.")
        + " The cosine table in JpegDecoder is the first place to look — a transposed entry moves a "
        + "whole basis and no other test in this tree would see it.";
}
