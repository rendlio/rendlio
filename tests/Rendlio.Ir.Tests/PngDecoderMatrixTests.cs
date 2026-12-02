using System.Globalization;

namespace Rendlio.Ir.Tests;

/// <summary>
/// <see cref="PngDecoder"/> over the whole surface PNG 1.2 defines: every colour type at every bit
/// depth the format pairs it with, both interlace methods, all five scanline filters, and the
/// transparency variants each colour type admits.
/// </summary>
/// <remarks>
/// <para>
/// <b>Three instruments, and the order they are in matters.</b> The <em>wire-level</em> cases state
/// filtered bytes and the pixels PNG 1.2 §9.2's formulas turn them into, computed by hand — they
/// are what anchors the decoder to the specification. The <em>Adam7</em> case feeds pass-numbered
/// scanlines and asserts the §8.2 pass grid, which anchors the de-interlacer the same way. Only
/// then does the <em>matrix</em> round-trip through <see cref="PngWriter"/>, which is a broad net
/// over the combinations and, on its own, would prove no more than that the writer and the decoder
/// are each other's inverse.
/// </para>
/// <para>
/// <b>The expected 8-bit sample is computed here from the format's own rescaling, not from the
/// decoder's constants.</b> PNG 1.2 §13.12 rescales a sample of depth <c>d</c> to eight bits as
/// <c>value × 255 / (2^d − 1)</c>, which is exact for 1, 2 and 4; <see cref="Scale"/> writes that
/// division, where the decoder writes the multiplications it reduces to. Sixteen bits is the one
/// depth where the two are a choice rather than a derivation, and it is FS-07 OPEN-22's: the high
/// byte, spelled here as the division by 256 that it is.
/// </para>
/// </remarks>
public class PngDecoderMatrixTests
{
    /// <summary>
    /// A cap far above anything this file generates — the guard is tested elsewhere. Named for its
    /// value rather than for its role: it bounds at 64 megapixels, so it is no use for reaching the
    /// arithmetic that only a larger cap admits.
    /// </summary>
    private const long SixtyFourMegapixels = 64L * 1024 * 1024;

    /// <summary>
    /// PNG 1.2 §8.2's pass grid: which Adam7 pass owns each pixel of an 8×8 block, transcribed from
    /// the figure. This is the oracle, not an output — nothing in <c>src/</c> holds this table.
    /// </summary>
    private static readonly int[,] Adam7PassGrid =
    {
        { 1, 6, 4, 6, 2, 6, 4, 6 },
        { 7, 7, 7, 7, 7, 7, 7, 7 },
        { 5, 6, 5, 6, 5, 6, 5, 6 },
        { 7, 7, 7, 7, 7, 7, 7, 7 },
        { 3, 6, 4, 6, 3, 6, 4, 6 },
        { 7, 7, 7, 7, 7, 7, 7, 7 },
        { 5, 6, 5, 6, 5, 6, 5, 6 },
        { 7, 7, 7, 7, 7, 7, 7, 7 },
    };

    /// <summary>The colour-type / bit-depth pairs PNG 1.2 §11.2.2's table defines.</summary>
    private static readonly (int ColorType, int BitDepth)[] Pairs =
    [
        (0, 1), (0, 2), (0, 4), (0, 8), (0, 16),
        (2, 8), (2, 16),
        (3, 1), (3, 2), (3, 4), (3, 8),
        (4, 8), (4, 16),
        (6, 8), (6, 16),
    ];

    /// <summary>Every pair, by interlace method, by filter type — 150 cells.</summary>
    public static TheoryData<int, int, bool, byte> Matrix
    {
        get
        {
            var data = new TheoryData<int, int, bool, byte>();
            foreach ((int colorType, int bitDepth) in Pairs)
            {
                foreach (bool interlaced in new[] { false, true })
                {
                    for (byte filter = 0; filter <= 4; filter++)
                    {
                        data.Add(colorType, bitDepth, interlaced, filter);
                    }
                }
            }

            return data;
        }
    }

    /// <summary>Every pair at sizes small enough that some Adam7 passes are empty.</summary>
    public static TheoryData<int, int, int, int> SmallImages
    {
        get
        {
            var data = new TheoryData<int, int, int, int>();
            foreach ((int colorType, int bitDepth) in Pairs)
            {
                foreach ((int width, int height) in new[] { (1, 1), (2, 2), (3, 2), (5, 7) })
                {
                    data.Add(colorType, bitDepth, width, height);
                }
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Matrix))]
    public void The_decoded_pixels_are_the_source_pixels(int colorType, int bitDepth, bool interlaced, byte filter)
    {
        // 13 x 7 is deliberately odd in both axes: a sub-byte scanline then ends mid-byte, so the
        // packing's padding bits are exercised, and every Adam7 pass is non-empty at that size.
        PngImage image = Generate(colorType, bitDepth, 13, 7, interlaced, filter);

        DecodedImage decoded = PngDecoder.Decode(PngWriter.Write(image), SixtyFourMegapixels);

        AssertMatches(image, decoded);
    }

    [Theory]
    [MemberData(nameof(SmallImages))]
    public void An_image_whose_interlace_passes_are_partly_empty_still_decodes(
        int colorType,
        int bitDepth,
        int width,
        int height)
    {
        // PNG 1.2 §8.2: a pass with no pixels contributes no scanlines at all — not even a filter
        // byte. Below 8 pixels in an axis some passes are always empty, and a decoder that gave one
        // a row would be misaligned for the whole rest of the stream. Every one of these images is
        // also decoded non-interlaced, so a cell that failed only interlaced says which half moved.
        foreach (bool interlaced in new[] { false, true })
        {
            PngImage image = Generate(colorType, bitDepth, width, height, interlaced, filter: 4);

            DecodedImage decoded = PngDecoder.Decode(PngWriter.Write(image), SixtyFourMegapixels);

            AssertMatches(image, decoded);
        }
    }

    [Theory]
    [InlineData((byte)0, new byte[] { 10, 20, 30, 40 }, new byte[] { 50, 60, 70, 80 }, new byte[] { 10, 20, 30, 40 }, new byte[] { 50, 60, 70, 80 })]
    [InlineData((byte)1, new byte[] { 10, 20, 30, 40 }, new byte[] { 5, 5, 5, 5 }, new byte[] { 10, 30, 60, 100 }, new byte[] { 5, 10, 15, 20 })]
    [InlineData((byte)2, new byte[] { 10, 20, 30, 40 }, new byte[] { 1, 2, 3, 4 }, new byte[] { 10, 20, 30, 40 }, new byte[] { 11, 22, 33, 44 })]
    [InlineData((byte)3, new byte[] { 10, 20, 30, 40 }, new byte[] { 1, 2, 3, 4 }, new byte[] { 10, 25, 42, 61 }, new byte[] { 6, 17, 32, 50 })]
    [InlineData((byte)4, new byte[] { 10, 20, 30, 40 }, new byte[] { 1, 2, 3, 4 }, new byte[] { 10, 30, 60, 100 }, new byte[] { 11, 32, 63, 104 })]
    public void A_scanline_filter_reconstructs_what_the_specifications_formula_says(
        byte filter,
        byte[] firstFiltered,
        byte[] secondFiltered,
        byte[] firstExpected,
        byte[] secondExpected)
    {
        // The anchor. Both filtered rows are stated here and both expected rows were computed by
        // hand from §9.2 — Sub adds the byte bpp to the left, Up the byte above, Average the floor
        // of their mean, Paeth §9.4's predictor with its tie order (left, then above, then
        // upper-left). A decoder whose Average rounded, or whose Paeth broke ties the other way,
        // fails here and passes every round-trip in this file.
        byte[] raw = [filter, .. firstFiltered, filter, .. secondFiltered];

        DecodedImage decoded = PngDecoder.Decode(
            PngWriter.WriteRaw(width: 4, height: 2, bitDepth: 8, colorType: 0, interlaced: false, raw),
            SixtyFourMegapixels);

        Assert.Null(decoded.Alpha);
        Assert.Equal(Grey(firstExpected, secondExpected), decoded.Rgb);
    }

    [Fact]
    public void The_interlace_passes_land_on_the_pixels_the_specifications_grid_gives_them()
    {
        // Pass p's scanlines carry nothing but the value p, so the decoded image IS the pass map —
        // compared against §8.2's figure, transcribed above. The pass extents below are that
        // figure's too: 1x1, 1x1, 2x1, 2x2, 4x2, 4x4 and 8x4, which is 64 pixels once.
        (int Width, int Height)[] extents = [(1, 1), (1, 1), (2, 1), (2, 2), (4, 2), (4, 4), (8, 4)];
        List<byte> raw = [];
        for (int pass = 0; pass < extents.Length; pass++)
        {
            for (int row = 0; row < extents[pass].Height; row++)
            {
                raw.Add(0);
                raw.AddRange(Enumerable.Repeat((byte)(pass + 1), extents[pass].Width));
            }
        }

        DecodedImage decoded = PngDecoder.Decode(
            PngWriter.WriteRaw(width: 8, height: 8, bitDepth: 8, colorType: 0, interlaced: true, [.. raw]),
            SixtyFourMegapixels);

        for (int y = 0; y < 8; y++)
        {
            for (int x = 0; x < 8; x++)
            {
                int at = ((y * 8) + x) * 3;
                Assert.Equal(
                    (byte)Adam7PassGrid[y, x],
                    decoded.Rgb[at]);
            }
        }
    }

    [Fact]
    public void A_greyscale_colour_key_is_matched_on_the_source_sample_not_the_reduced_one()
    {
        // 16-bit colour-key transparency, which is the case a decoder that reduced first would get
        // wrong: 0x1234 is the key and 0x12FF shares its high byte. Only the first pixel is
        // transparent.
        int[] samples = [0x1234, 0x12FF, 0x0000, 0xFFFF];
        var image = new PngImage(4, 1, 16, 0, Interlaced: false, samples, Transparency: [0x12, 0x34]);

        DecodedImage decoded = PngDecoder.Decode(PngWriter.Write(image), SixtyFourMegapixels);

        Assert.NotNull(decoded.Alpha);
        Assert.Equal(new byte[] { 0, 255, 255, 255 }, decoded.Alpha);
        Assert.Equal(new byte[] { 0x12, 0x12, 0x12, 0x12, 0x12, 0x12, 0, 0, 0, 0xFF, 0xFF, 0xFF }, decoded.Rgb);
    }

    [Fact]
    public void A_truecolour_colour_key_matches_only_the_exact_triple()
    {
        int[] samples =
        [
            0x1234, 0x5678, 0x9ABC,
            0x1234, 0x5678, 0x9ABD,
            0x12FF, 0x56FF, 0x9AFF,
        ];
        var image = new PngImage(
            3,
            1,
            16,
            2,
            Interlaced: false,
            samples,
            Transparency: [0x12, 0x34, 0x56, 0x78, 0x9A, 0xBC]);

        DecodedImage decoded = PngDecoder.Decode(PngWriter.Write(image), SixtyFourMegapixels);

        Assert.NotNull(decoded.Alpha);
        Assert.Equal(new byte[] { 0, 255, 255 }, decoded.Alpha);
    }

    [Fact]
    public void A_transparency_chunk_shorter_than_the_palette_leaves_the_rest_opaque()
    {
        // PNG 1.2 §11.3.2.1 allows it and makes the unlisted entries fully opaque. Two alpha values
        // for a four-entry palette.
        byte[] palette = [0, 0, 0, 10, 20, 30, 40, 50, 60, 70, 80, 90];
        var image = new PngImage(
            4,
            1,
            8,
            3,
            Interlaced: false,
            [0, 1, 2, 3],
            Palette: palette,
            Transparency: [0x00, 0x80]);

        DecodedImage decoded = PngDecoder.Decode(PngWriter.Write(image), SixtyFourMegapixels);

        Assert.NotNull(decoded.Alpha);
        Assert.Equal(new byte[] { 0x00, 0x80, 0xFF, 0xFF }, decoded.Alpha);
        Assert.Equal(palette, decoded.Rgb);
    }

    [Fact]
    public void An_image_whose_alpha_is_everywhere_opaque_reports_no_alpha_plane()
    {
        // Colour type 6 with every alpha sample at 255, and a tRNS whose entries are all opaque:
        // both have an alpha channel in the file and neither has one to write (FS-07 §6's SMask
        // row is for images that need it).
        var rgba = new PngImage(3, 1, 8, 6, Interlaced: false, [1, 2, 3, 255, 4, 5, 6, 255, 7, 8, 9, 255]);
        var indexed = new PngImage(
            2,
            1,
            8,
            3,
            Interlaced: false,
            [0, 1],
            Palette: [1, 2, 3, 4, 5, 6],
            Transparency: [0xFF, 0xFF]);

        Assert.Null(PngDecoder.Decode(PngWriter.Write(rgba), SixtyFourMegapixels).Alpha);
        Assert.Null(PngDecoder.Decode(PngWriter.Write(indexed), SixtyFourMegapixels).Alpha);
    }

    [Fact]
    public void The_image_the_zorder_fixture_carries_decodes_to_its_one_pixel()
    {
        // FS-08's zorder-standard fixture holds the only real-world PNG in the tree — 69 bytes
        // written by an encoder that is not this repository's — and FS-07 §6's table is what an
        // emitter will do with it. If this ever fails it is a finding against the fixture, to be
        // filed rather than fixed by editing a golden.
        byte[] png = ZOrderFixtureImage();

        Assert.True(ImageHeader.TryRead(png, out ImageHeader header));
        Assert.Equal(ImageCodec.Png, header.Codec);
        Assert.Equal(1, header.Width);
        Assert.Equal(1, header.Height);
        Assert.Equal(2, header.PngColorType);
        Assert.False(header.HasAlpha);

        DecodedImage decoded = PngDecoder.Decode(png, SixtyFourMegapixels);

        Assert.Equal(1, decoded.Width);
        Assert.Equal(1, decoded.Height);
        Assert.Null(decoded.Alpha);
        Assert.Equal(3, decoded.Rgb.Length);
    }

    [Fact]
    public void The_writers_chunk_checksums_are_the_ones_a_real_encoder_wrote()
    {
        // The test writer's CRC-32 is only as good as something outside it says. Every chunk of the
        // fixture's real PNG is walked and its committed checksum recomputed with the writer's
        // routine, so the generated files in this file carry a checksum a real encoder agrees with.
        byte[] png = ZOrderFixtureImage();
        int at = PngWriter.Signature.Length;
        int chunks = 0;

        while (at + 12 <= png.Length)
        {
            int length = (png[at] << 24) | (png[at + 1] << 16) | (png[at + 2] << 8) | png[at + 3];
            uint declared = (uint)((png[at + 8 + length] << 24)
                | (png[at + 9 + length] << 16)
                | (png[at + 10 + length] << 8)
                | png[at + 11 + length]);

            Assert.Equal(declared, PngWriter.Crc32(png.AsSpan(at + 4, 4 + length)));
            chunks++;
            at += 12 + length;
        }

        Assert.Equal(png.Length, at);
        Assert.Equal(3, chunks);
    }

    /// <summary>The encoded PNG the <c>IR/zorder-standard</c> fixture carries in its image table.</summary>
    /// <returns>The 69 bytes.</returns>
    private static byte[] ZOrderFixtureImage()
    {
        DocumentIr document = IrJson.ReadUtf8(Goldens.ReadAllBytes("IR/zorder-standard/expected.ir.json"));
        IrImage image = Assert.Single(document.Images);
        Assert.Equal("png", image.Codec);
        return image.Bytes;
    }

    /// <summary>Builds a deterministic image for one matrix cell.</summary>
    /// <param name="colorType">The colour type.</param>
    /// <param name="bitDepth">The bit depth.</param>
    /// <param name="width">Pixel width.</param>
    /// <param name="height">Pixel height.</param>
    /// <param name="interlaced">Whether to interlace.</param>
    /// <param name="filter">The filter type to apply to every row.</param>
    /// <returns>The image.</returns>
    private static PngImage Generate(int colorType, int bitDepth, int width, int height, bool interlaced, byte filter)
    {
        int channels = colorType switch { 0 or 3 => 1, 4 => 2, 2 => 3, _ => 4 };
        int max = (1 << bitDepth) - 1;

        // An indexed image's samples are palette indices, so they are bounded by the entry count
        // rather than by the depth; everything else spans its depth's whole range. The stride of 37
        // is coprime with every power of two below 2^16, so consecutive samples never repeat inside
        // one scanline and the filters have something to predict.
        byte[]? palette = colorType == 3 ? Palette(max + 1) : null;
        int entries = palette is null ? 0 : palette.Length / 3;

        int[] samples = new int[width * height * channels];
        for (int index = 0; index < samples.Length; index++)
        {
            int value = ((index * 37) + 11) % (max + 1);
            samples[index] = colorType == 3 ? value % entries : value;
        }

        return new PngImage(width, height, bitDepth, colorType, interlaced, samples, palette, Filter: filter);
    }

    /// <summary>A palette of the requested size, every entry distinct.</summary>
    /// <param name="entries">How many entries.</param>
    /// <returns>The <c>PLTE</c> payload.</returns>
    private static byte[] Palette(int entries)
    {
        byte[] palette = new byte[entries * 3];
        for (int index = 0; index < entries; index++)
        {
            palette[index * 3] = (byte)((index * 7) + 1);
            palette[(index * 3) + 1] = (byte)((index * 11) + 2);
            palette[(index * 3) + 2] = (byte)((index * 13) + 3);
        }

        return palette;
    }

    /// <summary>
    /// PNG 1.2 §13.12's rescaling to eight bits, and FS-07 OPEN-22's choice at sixteen.
    /// </summary>
    /// <param name="sample">The sample at its source depth.</param>
    /// <param name="bitDepth">That depth.</param>
    /// <returns>The 8-bit sample.</returns>
    private static byte Scale(int sample, int bitDepth) =>
        bitDepth == 16 ? (byte)(sample / 256) : (byte)(sample * 255 / ((1 << bitDepth) - 1));

    /// <summary>Asserts a decode reproduces the image the writer was given.</summary>
    /// <param name="image">What was encoded.</param>
    /// <param name="decoded">What came back.</param>
    private static void AssertMatches(PngImage image, DecodedImage decoded)
    {
        Assert.Equal(image.Width, decoded.Width);
        Assert.Equal(image.Height, decoded.Height);

        (byte[] rgb, byte[]? alpha) = Expected(image);
        Assert.Equal(rgb.Length, decoded.Rgb.Length);

        for (int pixel = 0; pixel < image.Width * image.Height; pixel++)
        {
            for (int channel = 0; channel < 3; channel++)
            {
                int at = (pixel * 3) + channel;
                if (rgb[at] != decoded.Rgb[at])
                {
                    Assert.Fail(Where(image, pixel) + " channel " + channel.ToString(CultureInfo.InvariantCulture)
                        + ": expected " + rgb[at].ToString(CultureInfo.InvariantCulture)
                        + ", decoded " + decoded.Rgb[at].ToString(CultureInfo.InvariantCulture) + ".");
                }
            }
        }

        if (alpha is null)
        {
            Assert.Null(decoded.Alpha);
            return;
        }

        Assert.NotNull(decoded.Alpha);
        for (int pixel = 0; pixel < image.Width * image.Height; pixel++)
        {
            if (alpha[pixel] != decoded.Alpha[pixel])
            {
                Assert.Fail(Where(image, pixel) + " alpha: expected "
                    + alpha[pixel].ToString(CultureInfo.InvariantCulture)
                    + ", decoded " + decoded.Alpha[pixel].ToString(CultureInfo.InvariantCulture) + ".");
            }
        }
    }

    /// <summary>The RGB and alpha planes the image's samples expand to.</summary>
    /// <param name="image">The image.</param>
    /// <returns>The planes, with a null alpha when every pixel is opaque.</returns>
    private static (byte[] Rgb, byte[]? Alpha) Expected(PngImage image)
    {
        int pixels = image.Width * image.Height;
        int channels = image.Channels;
        byte[] rgb = new byte[pixels * 3];
        byte[] alpha = new byte[pixels];
        Array.Fill(alpha, byte.MaxValue);

        for (int pixel = 0; pixel < pixels; pixel++)
        {
            int first = pixel * channels;
            switch (image.ColorType)
            {
                case 0:
                    rgb[pixel * 3] = rgb[(pixel * 3) + 1] = rgb[(pixel * 3) + 2] =
                        Scale(image.Samples[first], image.BitDepth);
                    break;

                case 2:
                    for (int channel = 0; channel < 3; channel++)
                    {
                        rgb[(pixel * 3) + channel] = Scale(image.Samples[first + channel], image.BitDepth);
                    }

                    break;

                case 3:
                    int index = image.Samples[first];
                    for (int channel = 0; channel < 3; channel++)
                    {
                        rgb[(pixel * 3) + channel] = image.Palette![(index * 3) + channel];
                    }

                    if (image.Transparency is { } entries && index < entries.Length)
                    {
                        alpha[pixel] = entries[index];
                    }

                    break;

                case 4:
                    rgb[pixel * 3] = rgb[(pixel * 3) + 1] = rgb[(pixel * 3) + 2] =
                        Scale(image.Samples[first], image.BitDepth);
                    alpha[pixel] = Scale(image.Samples[first + 1], image.BitDepth);
                    break;

                default:
                    for (int channel = 0; channel < 3; channel++)
                    {
                        rgb[(pixel * 3) + channel] = Scale(image.Samples[first + channel], image.BitDepth);
                    }

                    alpha[pixel] = Scale(image.Samples[first + 3], image.BitDepth);
                    break;
            }
        }

        return (rgb, Array.TrueForAll(alpha, value => value == byte.MaxValue) ? null : alpha);
    }

    /// <summary>Names a cell and a pixel for a failure message.</summary>
    /// <param name="image">The image under test.</param>
    /// <param name="pixel">The pixel's index.</param>
    /// <returns>The prefix of the message.</returns>
    private static string Where(PngImage image, int pixel) =>
        "colour type " + image.ColorType.ToString(CultureInfo.InvariantCulture)
        + ", depth " + image.BitDepth.ToString(CultureInfo.InvariantCulture)
        + (image.Interlaced ? ", interlaced" : ", non-interlaced")
        + ", filter " + image.Filter.ToString(CultureInfo.InvariantCulture)
        + ", pixel (" + (pixel % image.Width).ToString(CultureInfo.InvariantCulture)
        + ", " + (pixel / image.Width).ToString(CultureInfo.InvariantCulture) + ")";

    /// <summary>Expands greyscale rows to the RGB plane a decode returns.</summary>
    /// <param name="rows">One byte array per row.</param>
    /// <returns>Three bytes per pixel.</returns>
    private static byte[] Grey(params byte[][] rows)
    {
        List<byte> rgb = [];
        foreach (byte[] row in rows)
        {
            foreach (byte value in row)
            {
                rgb.Add(value);
                rgb.Add(value);
                rgb.Add(value);
            }
        }

        return [.. rgb];
    }
}
