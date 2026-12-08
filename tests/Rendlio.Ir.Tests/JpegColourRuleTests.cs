namespace Rendlio.Ir.Tests;

/// <summary>
/// Which of FS-07 §6's two colour rules a three-component frame takes, over the four files that
/// separate them — including the two the committed corpus cannot contain.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the corpus is not enough here.</b> <c>JpegDecoder.IsAlreadyRgb</c> answers two signals:
/// an Adobe <c>APP14</c> stating <c>transform = 0</c>, and the component identifiers <c>'R'</c>,
/// <c>'G'</c>, <c>'B'</c> that ISO/IEC 10918-5 §6.5.3 defines for a frame carrying no marker. The
/// marker is checked first and short-circuits. <c>spec/jpeg-cases/adobe-rgb-444.jpg</c> carries
/// <em>both</em> signals, because the encoder that wrote it writes the marker whenever it writes
/// those identifiers — so it returns on the first branch and the identifier rule is never executed
/// by any committed file. Inverting that condition, transposing two of the letters, or deleting the
/// line would leave the whole suite green. That is what these cases are for.
/// </para>
/// <para>
/// <b>Four frames, and each pair differs in exactly one thing.</b> The identifiers move with the
/// marker held absent; the marker moves with the identifiers held ordinary; and the fourth is the
/// discriminator for the branch <em>order</em> — identifiers that say RGB under a marker that says
/// YCbCr, which must take the marker. Nothing else about the four files differs: same extent, same
/// all-ones quantization table, same three DC coefficients, no AC coefficient anywhere.
/// </para>
/// <para>
/// <b>The expectations are arithmetic, not another decoder's.</b> Every block is DC-only, so each
/// stored sample is <c>DC/8 + 128</c> exactly (T.81 §A.3.3 with a single coefficient, then
/// §F.1.2.1's level shift) — the three DCs below are multiples of eight times a hundred so the
/// division is exact and a reader can check the three numbers without running anything. The YCbCr
/// expectation is then JFIF 1.02's equations evaluated in <see cref="double"/> here, which share no
/// constant with the decoder's fixed-point form.
/// </para>
/// </remarks>
public class JpegColourRuleTests
{
    /// <summary>FS-12 §11.2's registry value, so the decode runs at the cap the product uses.</summary>
    private const long MaxPixels = 100_000_000L;

    /// <summary>
    /// The three DC coefficients, one per component. Chosen distinct and spread, because equal
    /// components decode the same way under both rules and would make every case below vacuous:
    /// grey is the one colour YCbCr and RGB agree about.
    /// </summary>
    private static ReadOnlySpan<int> Dc => [400, 0, -400];

    /// <summary>
    /// What those DCs store: <c>400/8 + 128</c>, <c>0/8 + 128</c>, <c>-400/8 + 128</c>. These are
    /// the samples both rules start from, and the RGB the pass-through rule ends at.
    /// </summary>
    private static ReadOnlySpan<byte> Stored => [178, 128, 78];

    /// <summary>ASCII <c>'R'</c>, <c>'G'</c>, <c>'B'</c> — ISO/IEC 10918-5 §6.5.3's identifiers.</summary>
    private static ReadOnlySpan<int> RgbIds => ['R', 'G', 'B'];

    /// <summary>The ordinary identifiers an encoder numbers a YCbCr frame with.</summary>
    private static ReadOnlySpan<int> PlainIds => [1, 2, 3];

    [Fact]
    public void Component_ids_R_G_B_with_no_Adobe_marker_pass_the_samples_through()
    {
        // The branch no committed file reaches. Without it — or with the letters transposed — this
        // frame would take the YCbCr inverse, and the case below says what that looks like.
        DecodedImage image = JpegDecoder.Decode(
            JpegWriter.ThreeComponentDcOnly(Dc, RgbIds, adobeTransform: null),
            MaxPixels);

        AssertUniform(image, Stored[0], Stored[1], Stored[2]);
    }

    [Fact]
    public void Ordinary_component_ids_with_no_Adobe_marker_take_the_YCbCr_inverse()
    {
        // The control for the case above: the same three samples, the same absent marker, and only
        // the identifiers changed. If this decoded to the stored samples too, the test above would
        // be passing on a decoder that had stopped converting anything.
        DecodedImage image = JpegDecoder.Decode(
            JpegWriter.ThreeComponentDcOnly(Dc, PlainIds, adobeTransform: null),
            MaxPixels);

        (byte red, byte green, byte blue) = JfifInverse(Stored[0], Stored[1], Stored[2]);
        AssertUniform(image, red, green, blue);

        // And it really is a different picture, which is the whole claim of the pair.
        Assert.NotEqual(Stored[0], red);
    }

    [Fact]
    public void An_Adobe_transform_of_zero_passes_the_samples_through_whatever_the_ids_are()
    {
        // The signal the corpus does reach, isolated: ordinary identifiers, so only the marker can
        // be what turns the conversion off.
        DecodedImage image = JpegDecoder.Decode(
            JpegWriter.ThreeComponentDcOnly(Dc, PlainIds, adobeTransform: 0),
            MaxPixels);

        AssertUniform(image, Stored[0], Stored[1], Stored[2]);
    }

    [Fact]
    public void An_Adobe_transform_of_one_takes_the_YCbCr_inverse_even_under_RGB_component_ids()
    {
        // The discriminator for the branch ORDER, which none of the three above can see. A file
        // whose identifiers say RGB and whose marker says YCbCr is contradictory, and the decoder
        // has to pick one: it picks the marker, because a marker is a statement the encoder made
        // about this file and the identifier convention is what a file with no statement falls back
        // on. A build that tested the identifiers first would decode this frame the other way.
        DecodedImage image = JpegDecoder.Decode(
            JpegWriter.ThreeComponentDcOnly(Dc, RgbIds, adobeTransform: 1),
            MaxPixels);

        (byte red, byte green, byte blue) = JfifInverse(Stored[0], Stored[1], Stored[2]);
        AssertUniform(image, red, green, blue);
    }

    /// <summary>Holds every pixel of an 8 × 8 decode to one colour.</summary>
    /// <param name="image">The decode.</param>
    /// <param name="red">Expected red.</param>
    /// <param name="green">Expected green.</param>
    /// <param name="blue">Expected blue.</param>
    /// <remarks>
    /// Every block is DC-only, so the whole frame is one colour and asserting it pixel by pixel
    /// also says the three planes were not transposed or strided against each other.
    /// </remarks>
    private static void AssertUniform(DecodedImage image, byte red, byte green, byte blue)
    {
        Assert.Equal(8, image.Width);
        Assert.Equal(8, image.Height);
        Assert.Null(image.Alpha);

        for (int at = 0; at < 8 * 8; at++)
        {
            Assert.Equal(red, image.Rgb[at * 3]);
            Assert.Equal(green, image.Rgb[(at * 3) + 1]);
            Assert.Equal(blue, image.Rgb[(at * 3) + 2]);
        }
    }

    /// <summary>JFIF 1.02's inverse colour transform, in <see cref="double"/>.</summary>
    /// <param name="luma">Y.</param>
    /// <param name="blueChroma">Cb.</param>
    /// <param name="redChroma">Cr.</param>
    /// <returns>The RGB triple, rounded to nearest and clamped.</returns>
    /// <remarks>
    /// The published equations rather than the decoder's 16-bit fixed-point form, so the two share
    /// no constant. They agree exactly at these three samples; a case where they did not would be
    /// the rounding question <c>JpegDecoderDifferentialTests</c> measures against libjpeg, and does
    /// not belong in a test about which rule was selected.
    /// </remarks>
    private static (byte Red, byte Green, byte Blue) JfifInverse(byte luma, byte blueChroma, byte redChroma)
    {
        double cb = blueChroma - 128.0;
        double cr = redChroma - 128.0;

        return (
            Round(luma + (1.402 * cr)),
            Round(luma - (0.344136 * cb) - (0.714136 * cr)),
            Round(luma + (1.772 * cb)));
    }

    /// <summary>Rounds to nearest and clamps to the 8-bit range.</summary>
    /// <param name="value">The computed sample.</param>
    /// <returns>The byte.</returns>
    private static byte Round(double value) =>
        (byte)Math.Clamp(Math.Round(value, MidpointRounding.AwayFromZero), 0.0, 255.0);
}
