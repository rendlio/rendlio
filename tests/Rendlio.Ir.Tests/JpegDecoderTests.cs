namespace Rendlio.Ir.Tests;

/// <summary>
/// <see cref="JpegDecoder"/> against inputs whose expected pixels are arithmetic rather than
/// another decoder's opinion — FS-07 §6 row 2's decode, checked where it can be checked exactly.
/// </summary>
/// <remarks>
/// <para>
/// <b>Three kinds of claim, kept apart.</b> This file holds the <em>exact</em> ones: a block whose
/// every coefficient is zero has one sample value and it can be written down, so the level shift,
/// the colour transforms and the four-component inversion are pinned to numbers a reader can
/// verify against ITU-T T.81 without running anything. The <em>differential</em> claims — a real
/// photograph decoded here and by <c>SKCodec</c> — live in <c>tests/Rendlio.Render.Png.Tests</c>,
/// which is the assembly that already references SkiaSharp. The <em>hostile</em> ones are
/// <c>JpegDecoderHostileTests</c>.
/// </para>
/// <para>
/// <b>The DC-only payloads are the PDF fixture's own.</b> <c>PDF/image-jpeg-passthrough</c>
/// hand-assembled them from T.81 for row 1 and for the fallback row 2 used to take, and its README
/// records that Pillow 11 reads them as an 8 × 8 <c>L</c> of 128 and an 8 × 8 <c>CMYK</c> of
/// <c>(127, 127, 127, 127)</c>. Decoding the same bytes here is what turns that outside reading
/// into a pin on this decoder.
/// </para>
/// </remarks>
public class JpegDecoderTests
{
    /// <summary>FS-12 §11.2's registry value, which this decoder takes as defence in depth.</summary>
    private const long MaxPixels = 100_000_000L;

    [Fact]
    public void A_DC_only_greyscale_block_decodes_to_the_level_shift_on_every_channel()
    {
        // T.81 §A.3.1: the inverse DCT of an all-zero block is zero, and §F.1.2.1's level shift
        // adds 2^(P-1) = 128 to every sample. DecodedImage is RGB by contract (FS-07 §6 reading
        // (b)), so a one-component frame is that value on all three channels.
        DecodedImage image = JpegDecoder.Decode(JpegPayloads.DcOnlyGrey(), MaxPixels);

        Assert.Equal(8, image.Width);
        Assert.Equal(8, image.Height);
        Assert.Null(image.Alpha);
        Assert.Equal(8 * 8 * 3, image.Rgb.Length);
        Assert.All(image.Rgb, sample => Assert.Equal(128, sample));
    }

    [Fact]
    public void A_DC_only_four_component_block_decodes_through_the_inversion_to_sixty_four()
    {
        // Every one of the four components is a DC-0 block, so every stored sample is 128. FS-07
        // §6 row 2's conversion with OPEN-23's inversion in force is `stored_c x stored_k / 255`
        // rounded half up, which is (128 x 128 + 127) / 255 = 16511 / 255 = 64 (the quotient is
        // 64.75 and integer division truncates after the half has been added). A build that had
        // skipped the inversion would produce 191 here, and one that had skipped the K multiply
        // would produce 128 — so the number separates all three readings.
        DecodedImage image = JpegDecoder.Decode(JpegPayloads.DcOnlyCmyk(), MaxPixels);

        Assert.Equal(8, image.Width);
        Assert.Equal(8, image.Height);
        Assert.Null(image.Alpha);
        Assert.All(image.Rgb, sample => Assert.Equal(64, sample));
    }

    [Fact]
    public void The_decoder_refuses_a_non_positive_pixel_cap()
    {
        // The same guard PngDecoder.Decode states, and the same argument: a cap of zero is a
        // caller defect rather than a hostile file, so it is an argument exception and not this
        // decoder's InvalidDataException.
        Assert.Throws<ArgumentOutOfRangeException>(() => JpegDecoder.Decode(JpegPayloads.DcOnlyGrey(), 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => JpegDecoder.Decode(JpegPayloads.DcOnlyGrey(), -1));
    }
}
