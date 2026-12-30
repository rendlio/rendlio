using System.Buffers.Binary;

namespace Rendlio.Ir.Tests;

/// <summary>
/// <see cref="TiffDecoder"/> over the fixture part it will be handed in production, over a generated
/// matrix of the tags, photometrics and compressions it implements, and over inputs that are not
/// images — including every baseline neighbour it refuses by name.
/// </summary>
/// <remarks>
/// <para>
/// The refusals are as much of the contract as the decodes. FS-01 §2.1's caller turns each one into
/// an <c>F-IMG-transcode</c> <c>unsupported</c> entry carrying the message's detail, so a refusal
/// that did not name the tag and its value would be a report entry that says nothing — which is why
/// those rows assert the text and not only the type.
/// </para>
/// <para>
/// The LZW rows carry the same argument <see cref="GifDecoderTests"/> makes one format over, plus
/// one this format adds: TIFF's code width grows a code earlier than TIFF 6.0's own pseudo-code
/// says, and a strip long enough to reach the first transition is what tells the two readings apart.
/// </para>
/// </remarks>
public class TiffDecoderTests
{
    /// <summary>A cap far above anything generated here; the cap's own behaviour is asserted below.</summary>
    private const long SixtyFourMegapixels = 64L * 1024 * 1024;

    /// <summary>The FS-12 §5 registry's default for <c>RENDLIO_MAX_IMAGE_PIXELS</c>.</summary>
    private const long HundredMegapixels = 100L * 1000 * 1000;

    /// <summary>
    /// A cap above <c>Array.MaxLength / 3</c> (715 827 863), which is what it takes to reach the
    /// second of the two size refusals: for every smaller cap the first one fires instead, so the
    /// array bound is unobservable from a caller that picked a sane limit.
    /// </summary>
    private const long CapAboveWhatAnArrayHolds = 20L * 1000 * 1000 * 1000;

    private const ushort TagImageWidth = 256;
    private const ushort TagBitsPerSample = 258;
    private const ushort TagCompression = 259;
    private const ushort TagPhotometric = 262;
    private const ushort TagFillOrder = 266;
    private const ushort TagStripOffsets = 273;
    private const ushort TagOrientation = 274;
    private const ushort TagSamplesPerPixel = 277;
    private const ushort TagRowsPerStrip = 278;
    private const ushort TagPlanarConfiguration = 284;
    private const ushort TagPredictor = 317;
    private const ushort TagColorMap = 320;
    private const ushort TagTileWidth = 322;
    private const ushort TagExtraSamples = 338;

    [Fact]
    public void The_fixture_part_decodes_to_the_ramp_its_README_records()
    {
        // "2 x 2 8-bit greyscale, uncompressed, ramp 00 40 80 FF", and the part omits RowsPerStrip
        // — so this is also where the one-strip default is measured against a file that relies on
        // it rather than against a file this repository wrote.
        TiffDecodeResult result = TiffDecoder.Decode(RasterParts.Tiff(), SixtyFourMegapixels);

        Assert.Equal(2, result.Image.Width);
        Assert.Equal(2, result.Image.Height);
        Assert.Null(result.Image.Alpha);
        Assert.Equal(1, result.PageCount);
        Assert.Equal(
            [0x00, 0x00, 0x00, 0x40, 0x40, 0x40, 0x80, 0x80, 0x80, 0xFF, 0xFF, 0xFF],
            result.Image.Rgb);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_greyscale_page_decodes_under_both_byte_orders(bool little)
    {
        int[] greys = [0x00, 0x40, 0x80, 0xFF, 0x20, 0x60];

        DecodedImage image = Decode(
            little,
            Tags(3, 2, 8, 1, photometric: 1),
            [TiffWriter.Rows(3, 2, 1, 8, greys, little)]);

        Assert.Null(image.Alpha);
        Assert.Equal(Greys(greys), image.Rgb);
    }

    [Fact]
    public void A_min_is_white_page_is_inverted()
    {
        int[] greys = [0x00, 0x40, 0x80, 0xFF];

        DecodedImage image = Decode(
            little: true,
            Tags(2, 2, 8, 1, photometric: 0),
            [TiffWriter.Rows(2, 2, 1, 8, greys)]);

        Assert.Equal(Greys([0xFF, 0xBF, 0x7F, 0x00]), image.Rgb);
    }

    [Theory]
    [InlineData(1, new[] { 0, 1, 1, 0 }, new[] { 0x00, 0xFF, 0xFF, 0x00 })]
    [InlineData(2, new[] { 0, 1, 2, 3 }, new[] { 0x00, 0x55, 0xAA, 0xFF })]
    [InlineData(4, new[] { 0, 5, 10, 15 }, new[] { 0x00, 0x55, 0xAA, 0xFF })]
    public void A_sub_byte_greyscale_page_is_rescaled_exactly(int bits, int[] samples, int[] expected)
    {
        // PNG 1.2 §13.12's factors — x255, x85, x17 — which PngDecoder already applies and which
        // this decoder restates rather than re-decides.
        DecodedImage image = Decode(
            little: true,
            Tags(2, 2, bits, 1, photometric: 1),
            [TiffWriter.Rows(2, 2, 1, bits, samples)]);

        Assert.Equal(Greys(expected), image.Rgb);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Sixteen_bit_samples_are_reduced_to_their_high_byte(bool little)
    {
        int[] samples = [0x0000, 0x40FF, 0x8001, 0xFFFF];

        DecodedImage image = Decode(
            little,
            Tags(2, 2, 16, 1, photometric: 1),
            [TiffWriter.Rows(2, 2, 1, 16, samples, little)]);

        Assert.Equal(Greys([0x00, 0x40, 0x80, 0xFF]), image.Rgb);
    }

    [Fact]
    public void An_RGB_page_decodes_its_three_channels()
    {
        int[] samples = [0xFF, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0xFF, 0x12, 0x34, 0x56];

        DecodedImage image = Decode(
            little: true,
            Tags(2, 2, 8, 3, photometric: 2),
            [TiffWriter.Rows(2, 2, 3, 8, samples)]);

        Assert.Null(image.Alpha);
        Assert.Equal([.. samples.Select(sample => (byte)sample)], image.Rgb);
    }

    [Fact]
    public void An_unassociated_alpha_sample_passes_through_untouched()
    {
        int[] samples =
        [
            0xFF, 0x00, 0x00, 0x40,
            0x00, 0xFF, 0x00, 0x80,
            0x00, 0x00, 0xFF, 0xC0,
            0x11, 0x22, 0x33, 0xFF,
        ];

        DecodedImage image = Decode(
            little: true,
            Tags(2, 2, 8, 4, photometric: 2, extra: TiffTag.Short(TagExtraSamples, 2)),
            [TiffWriter.Rows(2, 2, 4, 8, samples)]);

        Assert.Equal([0x40, 0x80, 0xC0, 0xFF], image.Alpha);
        Assert.Equal(
            [0xFF, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0xFF, 0x11, 0x22, 0x33],
            image.Rgb);
    }

    [Fact]
    public void An_associated_alpha_sample_is_un_premultiplied_by_rounding()
    {
        // Worked from Decode's rule, min(255, (c * 255 + a/2) / a):
        //   (64, 32, 16) at a = 128  ->  (128, 64, 32)
        //   (200, 100, 50) at a = 100 -> clamped to (255, 255, 128), because a premultiplied sample
        //                                above its own alpha describes a colour brighter than white
        //   anything at a = 0        ->  black, since there is no colour to recover
        //   (200, 100, 50) at a = 255 ->  itself
        int[] samples =
        [
            64, 32, 16, 128,
            200, 100, 50, 100,
            77, 77, 77, 0,
            200, 100, 50, 255,
        ];

        DecodedImage image = Decode(
            little: true,
            Tags(2, 2, 8, 4, photometric: 2, extra: TiffTag.Short(TagExtraSamples, 1)),
            [TiffWriter.Rows(2, 2, 4, 8, samples)]);

        Assert.Equal([128, 100, 0, 255], image.Alpha);
        Assert.Equal(
            [128, 64, 32, 255, 255, 128, 0, 0, 0, 200, 100, 50],
            image.Rgb);
    }

    [Fact]
    public void An_extra_sample_the_file_calls_unspecified_leaves_the_image_opaque()
    {
        int[] samples =
        [
            0xFF, 0x00, 0x00, 0x00,
            0x00, 0xFF, 0x00, 0x11,
            0x00, 0x00, 0xFF, 0x22,
            0x11, 0x22, 0x33, 0x33,
        ];

        DecodedImage image = Decode(
            little: true,
            Tags(2, 2, 8, 4, photometric: 2, extra: TiffTag.Short(TagExtraSamples, 0)),
            [TiffWriter.Rows(2, 2, 4, 8, samples)]);

        Assert.Null(image.Alpha);
        Assert.Equal(
            [0xFF, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0xFF, 0x11, 0x22, 0x33],
            image.Rgb);
    }

    [Fact]
    public void A_palette_page_reduces_its_sixteen_bit_colour_map_to_eight()
    {
        // The map is all reds, then all greens, then all blues, each 0 to 65535 (TIFF 6.0
        // §Section 8) — so an implementation that read it as interleaved triples, or that did not
        // reduce it, would produce colours nothing in the file states.
        long[] map =
        [
            0x0000, 0xFFFF, 0x4080, 0x0000,
            0x0000, 0x0000, 0xFFFF, 0x8040,
            0x0000, 0x0000, 0x0000, 0xFFFF,
        ];

        DecodedImage image = Decode(
            little: true,
            Tags(2, 2, 2, 1, photometric: 3, extra: TiffTag.Short(TagColorMap, map)),
            [TiffWriter.Rows(2, 2, 1, 2, [0, 1, 2, 3])]);

        Assert.Equal(
            [0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x40, 0xFF, 0x00, 0x00, 0x80, 0xFF],
            image.Rgb);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(8)]
    [InlineData(32946)]
    [InlineData(32773)]
    public void Every_compression_this_decoder_implements_round_trips_a_strip(long compression)
    {
        // Long enough to matter: 260 pixels puts the LZW stream past its first code-width
        // transition, which TIFF makes one code earlier than its own pseudo-code says, and gives
        // PackBits both a repeat run and a literal block.
        int[] greys = [.. Enumerable.Range(0, 260).Select(pixel => pixel < 40 ? 0x7F : (pixel * 3) % 256)];
        byte[] strip = TiffWriter.Rows(260, 1, 1, 8, greys);

        DecodedImage image = Decode(
            little: true,
            Tags(260, 1, 8, 1, photometric: 1, compression: compression),
            [Compress(compression, strip)]);

        Assert.Equal(Greys(greys), image.Rgb);
    }

    [Fact]
    public void LZW_with_horizontal_differencing_recovers_the_samples()
    {
        int[] samples = [.. Enumerable.Range(0, 30 * 3).Select(sample => (sample * 7) % 256)];
        byte[] strip = TiffWriter.Rows(10, 3, 3, 8, samples);

        DecodedImage image = Decode(
            little: true,
            Tags(10, 3, 8, 3, photometric: 2, compression: 5, extra: TiffTag.Short(TagPredictor, 2)),
            [TiffWriter.Lzw(TiffWriter.Difference(strip, 30, 3))]);

        Assert.Equal([.. samples.Select(sample => (byte)sample)], image.Rgb);
    }

    [Fact]
    public void A_page_split_across_strips_is_reassembled_in_strip_order()
    {
        int[] greys = [.. Enumerable.Range(0, 20).Select(pixel => pixel * 12)];
        byte[] all = TiffWriter.Rows(4, 5, 1, 8, greys);

        // Two rows per strip, so the last of the three strips is short — the case a decoder that
        // multiplied RowsPerStrip by the strip count would read past the end of.
        byte[][] strips =
        [
            all[..8],
            all[8..16],
            all[16..],
        ];

        DecodedImage image = Decode(
            little: true,
            Tags(4, 5, 8, 1, photometric: 1, extra: TiffTag.Short(TagRowsPerStrip, 2)),
            strips);

        Assert.Equal(Greys(greys), image.Rgb);
    }

    [Fact]
    public void A_chained_directory_is_counted_as_a_page()
    {
        byte[] tiff = TiffWriter.Write(
            little: true,
            Tags(2, 2, 8, 1, photometric: 1),
            [TiffWriter.Rows(2, 2, 1, 8, [0, 0, 0, 0])],
            pages: 3);

        Assert.Equal(3, TiffDecoder.Decode(tiff, SixtyFourMegapixels).PageCount);
    }

    [Fact]
    public void Bytes_that_are_not_a_TIFF_are_refused_by_the_header()
    {
        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => TiffDecoder.Decode("not a TIFF at all"u8, SixtyFourMegapixels));

        Assert.Contains("byte-order mark", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_empty_input_is_refused_by_the_header()
    {
        Assert.Throws<InvalidDataException>(() => TiffDecoder.Decode([], SixtyFourMegapixels));
    }

    [Fact]
    public void BigTIFF_is_refused_by_name()
    {
        byte[] tiff = Build();
        BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(2, 2), 43);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => TiffDecoder.Decode(tiff, SixtyFourMegapixels));

        Assert.Contains("BigTIFF", refusal.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(2, "CCITT")]
    [InlineData(3, "CCITT")]
    [InlineData(4, "CCITT")]
    [InlineData(6, "JPEG")]
    [InlineData(7, "JPEG")]
    [InlineData(34_712, "this decoder implements")]
    public void A_compression_outside_the_baseline_is_refused_by_name(long compression, string named)
    {
        byte[] tiff = Build();
        PatchTag(tiff, TagCompression, (uint)compression);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => TiffDecoder.Decode(tiff, SixtyFourMegapixels));

        Assert.Contains("Compression", refusal.Message, StringComparison.Ordinal);
        Assert.Contains(named, refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_tiled_image_is_refused_by_name()
    {
        byte[] tiff = TiffWriter.Write(
            little: true,
            Tags(2, 2, 8, 1, photometric: 1, extra: TiffTag.Short(TagTileWidth, 16)),
            [TiffWriter.Rows(2, 2, 1, 8, [0, 0, 0, 0])]);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => TiffDecoder.Decode(tiff, SixtyFourMegapixels));

        Assert.Contains("tiled", refusal.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(TagPlanarConfiguration, 2u, "PlanarConfiguration")]
    [InlineData(TagFillOrder, 2u, "FillOrder")]
    [InlineData(TagOrientation, 4u, "Orientation")]
    public void A_tag_value_outside_the_baseline_is_refused_by_name(ushort tag, uint value, string named)
    {
        byte[] tiff = TiffWriter.Write(
            little: true,
            Tags(2, 2, 8, 1, photometric: 1, extra: TiffTag.Short(tag, value)),
            [TiffWriter.Rows(2, 2, 1, 8, [0, 0, 0, 0])]);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => TiffDecoder.Decode(tiff, SixtyFourMegapixels));

        Assert.Contains(named, refusal.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(32)]
    [InlineData(12)]
    [InlineData(0)]
    public void A_bit_depth_this_decoder_does_not_implement_is_refused(uint bits)
    {
        byte[] tiff = Build();
        PatchTag(tiff, TagBitsPerSample, bits);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => TiffDecoder.Decode(tiff, SixtyFourMegapixels));

        Assert.Contains("BitsPerSample", refusal.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(5u)]
    [InlineData(6u)]
    [InlineData(8u)]
    public void A_photometric_this_decoder_does_not_implement_is_refused(uint photometric)
    {
        // 5 is CMYK, 6 YCbCr and 8 CIE L*a*b* — each a colour space FS-00 §6 would have to resolve
        // to sRGB before the IR, and none of them a conversion this decoder invents.
        byte[] tiff = Build();
        PatchTag(tiff, TagPhotometric, photometric);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => TiffDecoder.Decode(tiff, SixtyFourMegapixels));

        Assert.Contains("PhotometricInterpretation", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_fourth_sample_with_no_ExtraSamples_tag_is_refused()
    {
        // TIFF 6.0 §Section 7 makes the tag mandatory once a pixel carries a sample the photometric
        // does not account for. Guessing it is alpha would be this decoder inventing a channel.
        byte[] tiff = TiffWriter.Write(
            little: true,
            Tags(2, 2, 8, 4, photometric: 2),
            [TiffWriter.Rows(2, 2, 4, 8, new int[16])]);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => TiffDecoder.Decode(tiff, SixtyFourMegapixels));

        Assert.Contains("ExtraSamples", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Associated_alpha_beside_a_palette_photometric_is_refused()
    {
        long[] map = [.. Enumerable.Repeat(0L, 3 * 256)];

        byte[] tiff = TiffWriter.Write(
            little: true,
            Tags(
                2,
                2,
                8,
                2,
                photometric: 3,
                extra: TiffTag.Short(TagColorMap, map),
                more: TiffTag.Short(TagExtraSamples, 1)),
            [TiffWriter.Rows(2, 2, 2, 8, new int[8])]);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => TiffDecoder.Decode(tiff, SixtyFourMegapixels));

        Assert.Contains("premultiplied palette index", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_colour_map_of_the_wrong_length_is_refused()
    {
        byte[] tiff = TiffWriter.Write(
            little: true,
            Tags(2, 2, 2, 1, photometric: 3, extra: TiffTag.Short(TagColorMap, [0, 0, 0, 0, 0, 0])),
            [TiffWriter.Rows(2, 2, 1, 2, [0, 0, 0, 0])]);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => TiffDecoder.Decode(tiff, SixtyFourMegapixels));

        Assert.Contains("ColorMap", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_required_tag_the_directory_does_not_carry_is_refused_by_name()
    {
        byte[] tiff = Build();
        PatchTagNumber(tiff, TagImageWidth, 65_000);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => TiffDecoder.Decode(tiff, SixtyFourMegapixels));

        Assert.Contains("ImageWidth", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_directory_that_names_one_tag_twice_is_refused()
    {
        byte[] tiff = Build();
        PatchTagNumber(tiff, TagSamplesPerPixel, TagPhotometric);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => TiffDecoder.Decode(tiff, SixtyFourMegapixels));

        Assert.Contains("twice", refusal.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(4u)]
    [InlineData(1_000_000u)]
    public void An_IFD_offset_inside_the_header_or_past_the_end_is_refused(uint offset)
    {
        byte[] tiff = Build();
        BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(4, 4), offset);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => TiffDecoder.Decode(tiff, SixtyFourMegapixels));

        Assert.Contains("IFD", refusal.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(uint.MaxValue)]
    [InlineData(uint.MaxValue - 1)]
    [InlineData(int.MaxValue)]
    public void A_next_directory_at_the_end_of_32_bits_is_refused(uint offset)
    {
        // The first directory is whole, so this is the second step of the walk, and the two bytes of
        // the entry count begin where an offset plus two no longer fits in 32 bits.
        byte[] tiff = Build();
        BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(NextDirectoryAt(tiff), 4), offset);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => TiffDecoder.Decode(tiff, SixtyFourMegapixels));

        Assert.Contains("IFD", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_circular_IFD_chain_is_refused()
    {
        byte[] tiff = Build();
        BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(NextDirectoryAt(tiff), 4), 8);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => TiffDecoder.Decode(tiff, SixtyFourMegapixels));

        Assert.Contains("circular", refusal.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(4u)]
    [InlineData(1_000_000u)]
    public void A_strip_offset_inside_the_header_or_past_the_end_is_refused(uint offset)
    {
        byte[] tiff = Build();
        PatchTag(tiff, TagStripOffsets, offset);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => TiffDecoder.Decode(tiff, SixtyFourMegapixels));

        Assert.Contains("StripOffsets", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_strip_shorter_than_its_own_rows_is_refused()
    {
        byte[] tiff = Build();

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => TiffDecoder.Decode(tiff.AsSpan(0, tiff.Length - 2), SixtyFourMegapixels));

        Assert.Contains("StripOffsets", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_deflate_strip_that_is_not_a_zlib_stream_is_refused_with_the_cause()
    {
        byte[] tiff = TiffWriter.Write(
            little: true,
            Tags(2, 2, 8, 1, photometric: 1, compression: 8),
            [[0x00, 0x01, 0x02, 0x03, 0x04, 0x05]]);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => TiffDecoder.Decode(tiff, SixtyFourMegapixels));

        Assert.Contains("does not decode", refusal.Message, StringComparison.Ordinal);
        Assert.NotNull(refusal.InnerException);
    }

    [Fact]
    public void A_deflate_strip_that_asks_for_a_preset_dictionary_is_refused_with_the_cause()
    {
        // RFC 1950 §2.2's FDICT: bit 5 of the second byte, and four bytes that name the dictionary. The
        // runtime reports it as an IOException, which is not the type every other broken strip has.
        byte[] tiff = TiffWriter.Write(
            little: true,
            Tags(2, 2, 8, 1, photometric: 1, compression: 8),
            [[0x78, 0x20, 0x00, 0x00, 0x00, 0x01, 0x03, 0x00]]);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => TiffDecoder.Decode(tiff, SixtyFourMegapixels));

        Assert.Contains("does not decode", refusal.Message, StringComparison.Ordinal);
        Assert.IsAssignableFrom<IOException>(refusal.InnerException);
    }

    [Fact]
    public void An_LZW_code_beyond_the_table_is_refused()
    {
        // 258 codes are defined at the clear and this stream adds one, so 259 is the KwKwK case's
        // single allowance and 260 is one past it — the boundary rather than an arbitrary number.
        // Stated as codes rather than produced, for the reason GifDecoderTests gives.
        byte[] tiff = TiffWriter.Write(
            little: true,
            Tags(2, 2, 8, 1, photometric: 1, compression: 5),
            [TiffWriter.PackCodes([256, 0, 1, 260, 257])]);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => TiffDecoder.Decode(tiff, SixtyFourMegapixels));

        Assert.Contains("codes defined", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_image_above_the_cap_is_refused_before_it_is_allocated_for()
    {
        byte[] tiff = Build();
        PatchTag(tiff, TagImageWidth, 100_000);
        PatchTag(tiff, 257, 100_000);

        long cheapest = long.MaxValue;
        for (int round = 0; round < 8; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            Assert.Throws<InvalidDataException>(() => TiffDecoder.Decode(tiff, HundredMegapixels));
            cheapest = Math.Min(cheapest, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.True(
            cheapest < 64 * 1024,
            "a refused 100 000 x 100 000 page cost " + cheapest + " bytes of allocation.");
    }

    [Fact]
    public void A_page_larger_than_an_array_is_refused_even_when_the_cap_would_admit_it()
    {
        // The second size refusal, which the case above cannot reach: 10 Gpx trips the 100 Mpx cap
        // first. Both tags are LONG, so the format itself admits this page.
        byte[] tiff = Build();
        PatchTag(tiff, TagImageWidth, 100_000);
        PatchTag(tiff, 257, 100_000);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => TiffDecoder.Decode(tiff, CapAboveWhatAnArrayHolds));

        Assert.Contains("more bytes than one array can hold", refusal.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(-1L)]
    public void A_cap_that_is_not_positive_is_the_callers_defect_rather_than_the_files(long maxPixels)
    {
        ArgumentOutOfRangeException refusal = Assert.Throws<ArgumentOutOfRangeException>(
            () => TiffDecoder.Decode(Build(), maxPixels));

        Assert.Equal("maxPixels", refusal.ParamName);
    }

    [Fact]
    public void A_page_exactly_at_the_cap_decodes()
    {
        // The admitting side of the cap, which the refusal rows above cannot see: both sit at
        // 10 gigapixels, so `>` and `>=` are indistinguishable to them and a guard drawn one pixel
        // too tight would refuse a page the caller's own limit admits.
        // PngDecoderHostileTests.An_image_exactly_at_the_cap_decodes is the same row on the sibling
        // this decoder's cap is modelled on.
        byte[] tiff = Build();

        TiffDecodeResult decoded = TiffDecoder.Decode(tiff, maxPixels: 4);

        Assert.Equal(2, decoded.Image.Width);
        Assert.Equal(2, decoded.Image.Height);

        Assert.Throws<InvalidDataException>(() => TiffDecoder.Decode(tiff, maxPixels: 3));
    }

    /// <summary>The ordinary tag set for a page, with room for the cases that add one or two.</summary>
    /// <param name="width">Pixel width.</param>
    /// <param name="height">Pixel height.</param>
    /// <param name="bits">Bits per sample.</param>
    /// <param name="samples">Samples per pixel.</param>
    /// <param name="photometric">The photometric interpretation.</param>
    /// <param name="compression">The compression.</param>
    /// <param name="extra">One further tag, or null.</param>
    /// <param name="more">A second further tag, or null.</param>
    /// <returns>The tags, ready for <see cref="TiffWriter.Write"/>.</returns>
    private static List<TiffTag> Tags(
        int width,
        int height,
        int bits,
        int samples,
        int photometric,
        long compression = 1,
        TiffTag? extra = null,
        TiffTag? more = null)
    {
        List<TiffTag> tags =
        [
            TiffTag.Long(TagImageWidth, width),
            TiffTag.Long(257, height),
            TiffTag.Short(TagBitsPerSample, [.. Enumerable.Repeat((long)bits, samples)]),
            TiffTag.Short(TagCompression, compression),
            TiffTag.Short(TagPhotometric, photometric),
            TiffTag.Short(TagSamplesPerPixel, samples),
        ];

        if (extra is not null)
        {
            tags.Add(extra);
        }

        if (more is not null)
        {
            tags.Add(more);
        }

        return tags;
    }

    /// <summary>Assembles and decodes one page.</summary>
    /// <param name="little">Whether the file is little-endian.</param>
    /// <param name="tags">The directory's tags.</param>
    /// <param name="strips">The strips.</param>
    /// <returns>The decoded raster.</returns>
    private static DecodedImage Decode(bool little, IReadOnlyList<TiffTag> tags, IReadOnlyList<byte[]> strips) =>
        TiffDecoder.Decode(TiffWriter.Write(little, tags, strips), SixtyFourMegapixels).Image;

    /// <summary>A minimal well-formed 2 × 2 greyscale page, for the cases that then break one field.</summary>
    /// <returns>The encoded TIFF.</returns>
    private static byte[] Build() => TiffWriter.Write(
        little: true,
        Tags(2, 2, 8, 1, photometric: 1),
        [TiffWriter.Rows(2, 2, 1, 8, [0x00, 0x40, 0x80, 0xFF])]);

    /// <summary>Compresses a strip the way a <c>Compression</c> value says to.</summary>
    /// <param name="compression">The compression.</param>
    /// <param name="strip">The uncompressed strip.</param>
    /// <returns>The stored strip.</returns>
    private static byte[] Compress(long compression, byte[] strip) => compression switch
    {
        5 => TiffWriter.Lzw(strip),
        32_773 => TiffWriter.PackBits(strip),
        _ => PngWriter.ZlibStored(strip),
    };

    /// <summary>Overwrites the inline value of one tag in the first directory.</summary>
    /// <param name="tiff">The encoded image.</param>
    /// <param name="tag">The tag to patch.</param>
    /// <param name="value">Its new value.</param>
    private static void PatchTag(byte[] tiff, ushort tag, uint value)
    {
        int field = FindEntry(tiff, tag);
        ushort type = BinaryPrimitives.ReadUInt16LittleEndian(tiff.AsSpan(field + 2, 2));

        // Zero the value field first: a SHORT leaves the high half in place otherwise, and a patch
        // that only wrote two bytes would be patching a number nobody can read off the diff.
        BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(field + 8, 4), 0);
        if (type == 3)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(field + 8, 2), (ushort)value);
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(field + 8, 4), value);
        }
    }

    /// <summary>Renames one tag in the first directory, which is how a tag goes missing or doubles.</summary>
    /// <param name="tiff">The encoded image.</param>
    /// <param name="tag">The tag to rename.</param>
    /// <param name="renamed">Its new number.</param>
    private static void PatchTagNumber(byte[] tiff, ushort tag, ushort renamed) =>
        BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(FindEntry(tiff, tag), 2), renamed);

    /// <summary>The offset of one tag's twelve-byte entry in the first directory.</summary>
    /// <param name="tiff">The encoded image.</param>
    /// <param name="tag">The tag.</param>
    /// <returns>The entry's offset.</returns>
    private static int FindEntry(byte[] tiff, ushort tag)
    {
        int count = BinaryPrimitives.ReadUInt16LittleEndian(tiff.AsSpan(8, 2));
        for (int entry = 0; entry < count; entry++)
        {
            int field = 10 + (entry * 12);
            if (BinaryPrimitives.ReadUInt16LittleEndian(tiff.AsSpan(field, 2)) == tag)
            {
                return field;
            }
        }

        Assert.Fail($"The first directory carries no tag {tag}.");
        return 0;
    }

    /// <summary>The offset of the first directory's next-directory field.</summary>
    /// <param name="tiff">The encoded image.</param>
    /// <returns>The field's offset.</returns>
    private static int NextDirectoryAt(byte[] tiff) =>
        10 + (BinaryPrimitives.ReadUInt16LittleEndian(tiff.AsSpan(8, 2)) * 12);

    /// <summary>Expands grey samples into the byte plane <see cref="DecodedImage.Rgb"/> holds.</summary>
    /// <param name="greys">The samples, in row-major order.</param>
    /// <returns>Three identical bytes per pixel.</returns>
    private static byte[] Greys(int[] greys)
    {
        byte[] rgb = new byte[greys.Length * 3];
        for (int pixel = 0; pixel < greys.Length; pixel++)
        {
            rgb[pixel * 3] = (byte)greys[pixel];
            rgb[(pixel * 3) + 1] = (byte)greys[pixel];
            rgb[(pixel * 3) + 2] = (byte)greys[pixel];
        }

        return rgb;
    }
}
