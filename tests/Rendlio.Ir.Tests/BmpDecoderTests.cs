namespace Rendlio.Ir.Tests;

/// <summary>
/// <see cref="BmpDecoder"/> over the fixture part it will be handed in production, over a generated
/// matrix of the header versions, bit counts and compressions it implements, and over inputs that
/// are not images.
/// </summary>
/// <remarks>
/// <para>
/// The first test is the one that matters most and is the only one whose bytes this repository did
/// not write this run: <c>spec/fixtures/IMG/raster-transcode</c>'s BMP, read out of the committed
/// package, decoded to the pixels both that fixture's README and <c>spec/excel-verdicts.json</c>'s
/// evidence record. Everything after it is a generated cell of the matrix — the same argument
/// <see cref="PngWriter"/>'s remarks make for the PNG decoder's tests.
/// </para>
/// <para>
/// The hostile rows are ordinary inputs, not corruptions to be tolerated: FS-12 §2's threat model
/// puts image bytes inside the workbook. The contract they hold is narrow and total — the only
/// exception a malformed BMP produces is <see cref="InvalidDataException"/>, and its message names
/// the structure the violation is in, which is what keeps <c>fuzz-bmp-decode</c>'s declared set a
/// single type.
/// </para>
/// </remarks>
public class BmpDecoderTests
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

    [Fact]
    public void The_fixture_part_decodes_to_the_rows_its_README_records()
    {
        // "2 x 2 24-bit uncompressed, top row red, bottom row blue", stored bottom-up — so a
        // decoder that ignored the row order would produce exactly the inverse and no other
        // difference, which is why the fixture's rows are not symmetric.
        DecodedImage image = BmpDecoder.Decode(RasterParts.Bmp(), SixtyFourMegapixels);

        Assert.Equal(2, image.Width);
        Assert.Equal(2, image.Height);
        Assert.Null(image.Alpha);
        Assert.Equal(
            [0xFF, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0xFF],
            image.Rgb);
    }

    [Theory]
    [InlineData(40)]
    [InlineData(108)]
    [InlineData(124)]
    public void A_24_bit_bitmap_decodes_under_every_header_version_that_carries_one(int headerSize)
    {
        // The V4 and V5 headers add colour-space and profile fields this decoder deliberately
        // ignores; what they must not change is the pixels.
        uint[] pixels = [0xFF0000, 0x00FF00, 0x0000FF, 0x804020, 0xFFFFFF, 0x000000];

        DecodedImage image = BmpDecoder.Decode(
            BmpWriter.Write(new BmpImage(3, 2, 24, BmpWriter.Rows(3, 2, 24, pixels), headerSize)),
            SixtyFourMegapixels);

        Assert.Null(image.Alpha);
        Assert.Equal(Expand(pixels), image.Rgb);
    }

    [Fact]
    public void A_top_down_bitmap_keeps_the_row_order_it_states()
    {
        uint[] pixels = [0xFF0000, 0x00FF00, 0x0000FF, 0x123456];

        DecodedImage image = BmpDecoder.Decode(
            BmpWriter.Write(new BmpImage(2, 2, 24, BmpWriter.Rows(2, 2, 24, pixels, topDown: true), TopDown: true)),
            SixtyFourMegapixels);

        Assert.Equal(Expand(pixels), image.Rgb);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(8)]
    public void A_palette_bitmap_resolves_its_indices(int bitCount)
    {
        // Five pixels, so the last byte of every scanline is part padding at 1 and 4 bits and the
        // stride padding is exercised at all three.
        uint[] colours = [0x000000, 0xFFFFFF];
        uint[] indices = [0, 1, 1, 0, 1, 1, 0, 0, 1, 0];

        DecodedImage image = BmpDecoder.Decode(
            BmpWriter.Write(new BmpImage(
                5,
                2,
                bitCount,
                BmpWriter.Rows(5, 2, bitCount, indices),
                Palette: BmpWriter.Quads(colours),
                ClrUsed: 2)),
            SixtyFourMegapixels);

        Assert.Null(image.Alpha);
        Assert.Equal(Expand([.. indices.Select(index => colours[index])]), image.Rgb);
    }

    [Fact]
    public void A_core_header_reads_its_palette_as_three_byte_entries()
    {
        // BITMAPCOREHEADER's table is RGBTRIPLE, not RGBQUAD: read four bytes per entry and every
        // colour after the first is wrong, which is a failure no header field would reveal.
        //
        // Four bits rather than eight because a CORE header has no biClrUsed at all, so its table
        // is the full 2^bcBitCount entries — sixteen here, 256 at eight bits.
        uint[] colours =
        [
            0x102030, 0x405060, 0x708090, 0xA0B0C0,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        ];
        uint[] indices = [3, 2, 1, 0];

        DecodedImage image = BmpDecoder.Decode(
            BmpWriter.Write(new BmpImage(
                2,
                2,
                4,
                BmpWriter.Rows(2, 2, 4, indices),
                HeaderSize: 12,
                Palette: BmpWriter.Triples(colours))),
            SixtyFourMegapixels);

        Assert.Equal(Expand([.. indices.Select(index => colours[index])]), image.Rgb);
    }

    [Fact]
    public void A_sixteen_bit_bitmap_defaults_to_five_five_five()
    {
        // 0x7C00 / 0x03E0 / 0x001F, and the top bit unused. The rescale is (v * 255 + 15) / 31, so
        // a full channel is 255 and a half-lit one is 132 rather than 128 — a decoder that shifted
        // left by three would produce 248 for full white.
        uint[] pixels = [0x7C00, 0x03E0, 0x001F, 0x7FFF, 0x0000, 0x4210];

        DecodedImage image = BmpDecoder.Decode(
            BmpWriter.Write(new BmpImage(3, 2, 16, BmpWriter.Rows(3, 2, 16, pixels))),
            SixtyFourMegapixels);

        Assert.Equal(
            [
                0xFF, 0x00, 0x00,
                0x00, 0xFF, 0x00,
                0x00, 0x00, 0xFF,
                0xFF, 0xFF, 0xFF,
                0x00, 0x00, 0x00,
                0x84, 0x84, 0x84,
            ],
            image.Rgb);
    }

    [Fact]
    public void A_sixteen_bit_BITFIELDS_bitmap_reads_the_masks_it_states()
    {
        // 5-6-5, where the green channel's rescale differs from the other two: (v * 255 + 31) / 63.
        uint[] pixels = [0xF800, 0x07E0, 0x001F, 0xFFFF];

        DecodedImage image = BmpDecoder.Decode(
            BmpWriter.Write(new BmpImage(
                2,
                2,
                16,
                BmpWriter.Rows(2, 2, 16, pixels),
                Compression: 3,
                Masks: [0xF800, 0x07E0, 0x001F])),
            SixtyFourMegapixels);

        Assert.Equal(
            [0xFF, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF],
            image.Rgb);
    }

    [Fact]
    public void A_thirty_two_bit_BI_RGB_bitmap_is_opaque_whatever_its_fourth_byte_holds()
    {
        // The ambiguity Decode's remarks are about: the fourth byte is padding in the format's own
        // description, and reading it as opacity would make three of these four pixels partly or
        // wholly invisible. Two carry junk there and two carry zero, which is the state a large
        // share of real 32-bit BI_RGB files are in.
        uint[] pixels = [0x77FF0000, 0x0000FF00, 0x010000FF, 0x00FFFFFF];

        DecodedImage image = BmpDecoder.Decode(
            BmpWriter.Write(new BmpImage(2, 2, 32, BmpWriter.Rows(2, 2, 32, pixels))),
            SixtyFourMegapixels);

        Assert.Null(image.Alpha);
        Assert.Equal(Expand([0xFF0000, 0x00FF00, 0x0000FF, 0xFFFFFF]), image.Rgb);
    }

    [Fact]
    public void A_V4_alpha_mask_is_what_produces_an_alpha_plane()
    {
        uint[] pixels = [0x40FF0000, 0x8000FF00, 0xC00000FF, 0xFFFFFFFF];

        DecodedImage image = BmpDecoder.Decode(
            BmpWriter.Write(new BmpImage(
                2,
                2,
                32,
                BmpWriter.Rows(2, 2, 32, pixels),
                HeaderSize: 108,
                Compression: 3,
                Masks: [0x00FF0000, 0x0000FF00, 0x000000FF, 0xFF000000])),
            SixtyFourMegapixels);

        Assert.Equal(Expand([0xFF0000, 0x00FF00, 0x0000FF, 0xFFFFFF]), image.Rgb);
        Assert.Equal([0x40, 0x80, 0xC0, 0xFF], image.Alpha);
    }

    [Fact]
    public void An_alpha_mask_that_leaves_every_pixel_opaque_drops_the_plane()
    {
        // The same rule PngDecoder states: "is there an alpha channel to write" has one answer per
        // image, so a mask that happens to make nothing transparent answers it the same way no mask
        // does (FS-07 §6's table puts an SMask on the with-alpha row only).
        uint[] pixels = [0xFFFF0000, 0xFF00FF00, 0xFF0000FF, 0xFFFFFFFF];

        DecodedImage image = BmpDecoder.Decode(
            BmpWriter.Write(new BmpImage(
                2,
                2,
                32,
                BmpWriter.Rows(2, 2, 32, pixels),
                HeaderSize: 124,
                Compression: 3,
                Masks: [0x00FF0000, 0x0000FF00, 0x000000FF, 0xFF000000])),
            SixtyFourMegapixels);

        Assert.Null(image.Alpha);
    }

    [Fact]
    public void An_RLE8_stream_expands_its_runs_its_absolute_block_and_its_escapes()
    {
        // Four rows of four pixels, stored bottom-up. Row 3 (the first stored) is a run; row 2 an
        // absolute block; row 1 a run and a delta that skips the rest of it; row 0 a run.
        // The pixels the delta skips keep palette entry 0 — the rule Decode's remarks state.
        uint[] colours = [0x000000, 0xFF0000, 0x00FF00, 0x0000FF];
        byte[] stream =
        [
            0x04, 0x01, 0x00, 0x00,                     // four of entry 1, end of line
            0x00, 0x04, 0x02, 0x03, 0x02, 0x03, 0x00, 0x00,   // absolute: 2 3 2 3 (already even), end of line
            0x02, 0x02, 0x00, 0x02, 0x02, 0x00, 0x00, 0x00,   // two of entry 2, delta (+2, +0), end of line
            0x04, 0x03,                                 // four of entry 3
            0x00, 0x01,                                 // end of bitmap
        ];

        DecodedImage image = BmpDecoder.Decode(
            BmpWriter.Write(new BmpImage(
                4,
                4,
                8,
                stream,
                Compression: 1,
                Palette: BmpWriter.Quads(colours),
                ClrUsed: 4)),
            SixtyFourMegapixels);

        Assert.Equal(
            Expand(
            [
                0x0000FF, 0x0000FF, 0x0000FF, 0x0000FF,
                0x00FF00, 0x00FF00, 0x000000, 0x000000,
                0x00FF00, 0x0000FF, 0x00FF00, 0x0000FF,
                0xFF0000, 0xFF0000, 0xFF0000, 0xFF0000,
            ]),
            image.Rgb);
    }

    [Fact]
    public void An_RLE4_stream_alternates_the_two_nibbles_of_a_run()
    {
        // A run of six from the byte 0x12 is 1 2 1 2 1 2, and an absolute block of three from
        // 0x30 0x20 is 3 0 2 — two bytes for three nibbles, already on a 16-bit boundary.
        uint[] colours = [0x000000, 0xFF0000, 0x00FF00, 0x0000FF];
        byte[] stream =
        [
            0x06, 0x12, 0x00, 0x00,                     // 1 2 1 2 1 2, end of line
            0x00, 0x03, 0x30, 0x20, 0x03, 0x01,         // absolute 3 0 2, then a run of three: 0 1 0
            0x00, 0x01,                                 // end of bitmap
        ];

        DecodedImage image = BmpDecoder.Decode(
            BmpWriter.Write(new BmpImage(
                6,
                2,
                4,
                stream,
                Compression: 2,
                Palette: BmpWriter.Quads(colours),
                ClrUsed: 4)),
            SixtyFourMegapixels);

        Assert.Equal(
            Expand(
            [
                0x0000FF, 0x000000, 0x00FF00, 0x000000, 0xFF0000, 0x000000,
                0xFF0000, 0x00FF00, 0xFF0000, 0x00FF00, 0xFF0000, 0x00FF00,
            ]),
            image.Rgb);
    }

    [Fact]
    public void A_delta_escape_moves_the_cursor_down_as_well_as_along()
    {
        // The delta escape carries two bytes and the row above spends only the first of them: its
        // delta is (+2, 0), so nothing there distinguishes a decoder that reads the second byte
        // from one that ignores it, and nothing there skips a whole row. This one is (+1, +2) —
        // it leaves stored row 0 half written, passes over stored row 1 entirely, and lands in the
        // last column of stored row 2.
        //
        // Two rules meet in the expectation. The rows are stored bottom-up, so stored row 1 is
        // image row 2; and a pixel no instruction writes keeps palette entry 0, which is what
        // makes a skipped row observable at all rather than whatever the buffer held.
        uint[] colours = [0x000000, 0xFF0000, 0x00FF00, 0x0000FF];
        byte[] stream =
        [
            0x02, 0x01,                                 // stored row 0: two of entry 1
            0x00, 0x02, 0x01, 0x02,                     // delta (+1, +2) -> column 3, stored row 2
            0x01, 0x03,                                 // one of entry 3, in the last column
            0x00, 0x00,                                 // end of line -> stored row 3, column 0
            0x04, 0x02,                                 // four of entry 2
            0x00, 0x01,                                 // end of bitmap
        ];

        DecodedImage image = BmpDecoder.Decode(
            BmpWriter.Write(new BmpImage(
                4,
                4,
                8,
                stream,
                Compression: 1,
                Palette: BmpWriter.Quads(colours),
                ClrUsed: 4)),
            SixtyFourMegapixels);

        Assert.Equal(
            Expand(
            [
                0x00FF00, 0x00FF00, 0x00FF00, 0x00FF00,
                0x000000, 0x000000, 0x000000, 0x0000FF,
                0x000000, 0x000000, 0x000000, 0x000000,
                0xFF0000, 0xFF0000, 0x000000, 0x000000,
            ]),
            image.Rgb);
    }

    [Fact]
    public void A_delta_escape_that_leaves_the_bitmap_downwards_is_refused()
    {
        // The refusing side of the same two bytes. A run is bounded by its row and the row above
        // covers that; a delta is bounded by the bitmap, and its vertical component is the one way
        // an RLE stream can put the write cursor past the last row in a single instruction —
        // measured in rows rather than in pixels, so a guard written against the column alone
        // would wave it through and write 0x05 rows beyond the plane.
        byte[] bmp = BmpWriter.Write(new BmpImage(
            4,
            4,
            8,
            [0x00, 0x02, 0x00, 0x05, 0x00, 0x01],
            Compression: 1,
            Palette: BmpWriter.Quads(0x000000, 0xFFFFFF),
            ClrUsed: 2));

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => BmpDecoder.Decode(bmp, SixtyFourMegapixels));

        Assert.Contains("delta escape", refusal.Message, StringComparison.Ordinal);
        Assert.Contains("row 5 of a 4 x 4 bitmap", refusal.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("not a BMP at all", "signature")]
    public void Bytes_that_are_not_a_BMP_are_refused_by_the_signature(string content, string named)
    {
        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => BmpDecoder.Decode(System.Text.Encoding.ASCII.GetBytes(content), SixtyFourMegapixels));

        Assert.Contains(named, refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_empty_input_is_refused_by_the_signature()
    {
        Assert.Throws<InvalidDataException>(() => BmpDecoder.Decode([], SixtyFourMegapixels));
    }

    [Theory]
    [InlineData(64, "OS/2 2.x")]
    [InlineData(56, "12 (CORE), 40 (INFO), 108 (V4) and 124 (V5)")]
    [InlineData(0, "12 (CORE), 40 (INFO), 108 (V4) and 124 (V5)")]
    public void A_DIB_header_version_this_decoder_does_not_implement_is_refused_by_name(
        int headerSize,
        string named)
    {
        byte[] bmp = BmpWriter.Write(new BmpImage(2, 2, 24, BmpWriter.Rows(2, 2, 24, [0, 0, 0, 0])));
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(14, 4), headerSize);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => BmpDecoder.Decode(bmp, SixtyFourMegapixels));

        Assert.Contains(named, refusal.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(4u, "BI_JPEG")]
    [InlineData(5u, "BI_PNG")]
    [InlineData(6u, "this decoder implements")]
    public void An_embedded_codec_or_an_unknown_compression_is_refused_by_name(uint compression, string named)
    {
        byte[] bmp = BmpWriter.Write(new BmpImage(
            2,
            2,
            24,
            BmpWriter.Rows(2, 2, 24, [0, 0, 0, 0]),
            Compression: compression));

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => BmpDecoder.Decode(bmp, SixtyFourMegapixels));

        Assert.Contains(named, refusal.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(2, 0)]
    public void A_zero_dimension_is_refused_by_the_DIB_header(int width, int height)
    {
        byte[] bmp = BmpWriter.Write(new BmpImage(2, 2, 24, BmpWriter.Rows(2, 2, 24, [0, 0, 0, 0])));
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(18, 4), width);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(22, 4), height);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => BmpDecoder.Decode(bmp, SixtyFourMegapixels));

        Assert.Contains("DIB header", refusal.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(7)]
    [InlineData(2)]
    [InlineData(64)]
    public void A_bit_count_the_format_does_not_define_is_refused(int bitCount)
    {
        byte[] bmp = BmpWriter.Write(new BmpImage(2, 2, 24, BmpWriter.Rows(2, 2, 24, [0, 0, 0, 0])));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(bmp.AsSpan(28, 2), (ushort)bitCount);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => BmpDecoder.Decode(bmp, SixtyFourMegapixels));

        Assert.Contains("bits per pixel", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_channel_mask_with_a_hole_in_it_is_refused()
    {
        byte[] bmp = BmpWriter.Write(new BmpImage(
            2,
            2,
            16,
            BmpWriter.Rows(2, 2, 16, [0, 0, 0, 0]),
            Compression: 3,
            Masks: [0x7A00, 0x03E0, 0x001F]));

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => BmpDecoder.Decode(bmp, SixtyFourMegapixels));

        Assert.Contains("contiguous", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Two_channel_masks_claiming_one_bit_are_refused()
    {
        byte[] bmp = BmpWriter.Write(new BmpImage(
            2,
            2,
            16,
            BmpWriter.Rows(2, 2, 16, [0, 0, 0, 0]),
            Compression: 3,
            Masks: [0x7C00, 0x07E0, 0x001F]));

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => BmpDecoder.Decode(bmp, SixtyFourMegapixels));

        Assert.Contains("same bit", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_palette_index_with_no_entry_behind_it_is_refused_by_the_colour_table()
    {
        byte[] bmp = BmpWriter.Write(new BmpImage(
            2,
            2,
            8,
            BmpWriter.Rows(2, 2, 8, [0, 1, 2, 0]),
            Palette: BmpWriter.Quads(0x000000, 0xFFFFFF),
            ClrUsed: 2));

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => BmpDecoder.Decode(bmp, SixtyFourMegapixels));

        Assert.Contains("colour table", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_colour_table_that_runs_past_the_end_of_the_file_is_refused()
    {
        // biClrUsed 0 at eight bits means the full 256-entry table is present, and this file's is
        // two entries long.
        byte[] bmp = BmpWriter.Write(new BmpImage(
            2,
            2,
            8,
            BmpWriter.Rows(2, 2, 8, [0, 1, 1, 0]),
            Palette: BmpWriter.Quads(0x000000, 0xFFFFFF)));

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => BmpDecoder.Decode(bmp, SixtyFourMegapixels));

        Assert.Contains("colour table", refusal.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(20)]
    [InlineData(1_000_000)]
    public void A_pixel_array_offset_outside_the_headers_and_the_file_is_refused(uint offset)
    {
        byte[] bmp = BmpWriter.Write(new BmpImage(2, 2, 24, BmpWriter.Rows(2, 2, 24, [0, 0, 0, 0])));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(bmp.AsSpan(10, 4), offset);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => BmpDecoder.Decode(bmp, SixtyFourMegapixels));

        Assert.Contains("bfOffBits", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_pixel_array_shorter_than_its_own_rows_is_refused()
    {
        byte[] bmp = BmpWriter.Write(new BmpImage(2, 2, 24, BmpWriter.Rows(2, 2, 24, [0, 0, 0, 0])));

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => BmpDecoder.Decode(bmp.AsSpan(0, bmp.Length - 1), SixtyFourMegapixels));

        Assert.Contains("pixel array", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_run_that_leaves_its_row_is_refused_by_the_RLE_stream()
    {
        byte[] bmp = BmpWriter.Write(new BmpImage(
            2,
            2,
            8,
            [0x08, 0x01, 0x00, 0x01],
            Compression: 1,
            Palette: BmpWriter.Quads(0x000000, 0xFFFFFF),
            ClrUsed: 2));

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => BmpDecoder.Decode(bmp, SixtyFourMegapixels));

        Assert.Contains("leaves a 2 x 2 bitmap", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_RLE_stream_that_never_ends_is_refused()
    {
        byte[] bmp = BmpWriter.Write(new BmpImage(
            2,
            2,
            8,
            [0x02, 0x01],
            Compression: 1,
            Palette: BmpWriter.Quads(0x000000, 0xFFFFFF),
            ClrUsed: 2));

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => BmpDecoder.Decode(bmp, SixtyFourMegapixels));

        Assert.Contains("end-of-bitmap escape", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_run_length_encoding_beside_the_wrong_bit_count_is_refused()
    {
        byte[] bmp = BmpWriter.Write(new BmpImage(
            2,
            2,
            8,
            [0x00, 0x01],
            Compression: 2,
            Palette: BmpWriter.Quads(0x000000, 0xFFFFFF),
            ClrUsed: 2));

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => BmpDecoder.Decode(bmp, SixtyFourMegapixels));

        Assert.Contains("4-bit only", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_top_down_run_length_bitmap_is_refused_by_biHeight()
    {
        byte[] bmp = BmpWriter.Write(new BmpImage(
            2,
            2,
            8,
            [0x00, 0x01],
            Compression: 1,
            Palette: BmpWriter.Quads(0x000000, 0xFFFFFF),
            ClrUsed: 2,
            TopDown: true));

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => BmpDecoder.Decode(bmp, SixtyFourMegapixels));

        Assert.Contains("biHeight", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_image_above_the_cap_is_refused_before_it_is_allocated_for()
    {
        // 100 000 x 100 000 is 30 GB of RGB. The refusal is measured rather than reasoned about,
        // and the allocation is taken as the MINIMUM over several rounds, because the first pays
        // for whatever the runtime initialises on the way in.
        byte[] bmp = BmpWriter.Write(new BmpImage(2, 2, 24, BmpWriter.Rows(2, 2, 24, [0, 0, 0, 0])));
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(18, 4), 100_000);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(22, 4), 100_000);

        long cheapest = long.MaxValue;
        for (int round = 0; round < 8; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            Assert.Throws<InvalidDataException>(() => BmpDecoder.Decode(bmp, HundredMegapixels));
            cheapest = Math.Min(cheapest, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.True(
            cheapest < 64 * 1024,
            "a refused 100 000 x 100 000 header cost " + cheapest + " bytes of allocation.");
    }

    [Fact]
    public void A_pixel_count_that_wraps_a_32_bit_product_is_refused_by_the_header()
    {
        // 65 536 x 65 536 is 0 in 32-bit arithmetic, which a naive guard would wave through as an
        // empty image before allocating for a 12 GB one.
        byte[] bmp = BmpWriter.Write(new BmpImage(2, 2, 24, BmpWriter.Rows(2, 2, 24, [0, 0, 0, 0])));
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(18, 4), 65_536);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(22, 4), 65_536);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => BmpDecoder.Decode(bmp, HundredMegapixels));

        // The cap's message, and deliberately so: what this row proves is that the product was
        // computed in 64 bits — a 32-bit one reads 0 and never reaches a refusal at all. The array
        // bound is a separate guard, and the row below is the one that reaches it.
        Assert.Contains("4294967296 pixels", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_header_larger_than_an_array_is_refused_even_when_the_cap_would_admit_it()
    {
        byte[] bmp = BmpWriter.Write(new BmpImage(2, 2, 24, BmpWriter.Rows(2, 2, 24, [0, 0, 0, 0])));
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(18, 4), 65_536);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(22, 4), 65_536);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => BmpDecoder.Decode(bmp, CapAboveWhatAnArrayHolds));

        Assert.Contains("more bytes than one array can hold", refusal.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(-1L)]
    public void A_cap_that_is_not_positive_is_the_callers_defect_rather_than_the_files(long maxPixels)
    {
        byte[] bmp = BmpWriter.Write(new BmpImage(2, 2, 24, BmpWriter.Rows(2, 2, 24, [0, 0, 0, 0])));

        ArgumentOutOfRangeException refusal = Assert.Throws<ArgumentOutOfRangeException>(
            () => BmpDecoder.Decode(bmp, maxPixels));

        Assert.Equal("maxPixels", refusal.ParamName);
    }

    [Fact]
    public void An_image_exactly_at_the_cap_decodes()
    {
        // The admitting side of the cap, which the refusal rows above cannot see: they all sit far
        // over the limit, so `>` and `>=` are indistinguishable to them and a guard drawn one
        // pixel too tight would refuse an image the caller's own limit admits. The pair is what
        // makes the row worth its runtime — the cap that decodes and the one under it that does
        // not. PngDecoderHostileTests.An_image_exactly_at_the_cap_decodes is the same row on the
        // sibling this decoder's cap is modelled on.
        byte[] bmp = BmpWriter.Write(new BmpImage(2, 2, 24, BmpWriter.Rows(2, 2, 24, [0, 0, 0, 0])));

        DecodedImage decoded = BmpDecoder.Decode(bmp, maxPixels: 4);

        Assert.Equal(2, decoded.Width);
        Assert.Equal(2, decoded.Height);

        Assert.Throws<InvalidDataException>(() => BmpDecoder.Decode(bmp, maxPixels: 3));
    }

    /// <summary>Expands 0xRRGGBB colours into the byte plane <see cref="DecodedImage.Rgb"/> holds.</summary>
    /// <param name="colours">The colours, in row-major order.</param>
    /// <returns>Three bytes per colour.</returns>
    private static byte[] Expand(uint[] colours)
    {
        byte[] rgb = new byte[colours.Length * 3];
        for (int pixel = 0; pixel < colours.Length; pixel++)
        {
            rgb[pixel * 3] = (byte)(colours[pixel] >> 16);
            rgb[(pixel * 3) + 1] = (byte)(colours[pixel] >> 8);
            rgb[(pixel * 3) + 2] = (byte)colours[pixel];
        }

        return rgb;
    }
}
