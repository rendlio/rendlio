namespace Rendlio.Ir.Tests;

/// <summary>
/// <see cref="GifDecoder"/> over the fixture part it will be handed in production, over a generated
/// matrix of the block kinds and the LZW widths, over two streams stated code by code, and over
/// inputs that are not images.
/// </summary>
/// <remarks>
/// <para>
/// The LZW rows are where this decoder can be subtly wrong while looking right. A stream of root
/// codes exercises the variable width and the table's growth; the dictionary and KwKwK cases are
/// stated as code lists with the pixels derived from GIF89a Appendix F's algorithm by hand, so the
/// decoder is anchored to the specification rather than to <see cref="GifWriter"/> — two
/// implementations that agree because they are each other's inverse agree while both being wrong.
/// </para>
/// <para>
/// The hostile rows hold the same narrow contract the other two decoders do: the only exception a
/// malformed GIF produces is <see cref="InvalidDataException"/>, and its message names the block
/// the violation is in.
/// </para>
/// </remarks>
public class GifDecoderTests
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

    /// <summary>
    /// Where the image descriptor starts in every case below that carries the four-colour table:
    /// the thirteen-byte header, then twelve bytes of global colour table.
    /// </summary>
    private const int DescriptorAt = 25;

    /// <summary>The LZW minimum code size — the byte after the descriptor's nine.</summary>
    private const int MinimumCodeSizeAt = DescriptorAt + 10;

    /// <summary>The first sub-block's length byte, which follows it.</summary>
    private const int SubBlockLengthAt = MinimumCodeSizeAt + 1;

    /// <summary>Black, red, green, blue — the table every generated case here uses.</summary>
    private static readonly uint[] Colours = [0x000000, 0xFF0000, 0x00FF00, 0x0000FF];

    [Fact]
    public void The_fixture_part_decodes_to_the_indices_its_README_records()
    {
        // "2 x 2 GIF89a, two-colour palette, indices 0 1 1 0" — entry 0 black, entry 1 white. The
        // indices are not symmetric under transposition, so a decoder that lost the row order would
        // be visibly wrong rather than merely wrong.
        GifDecodeResult result = GifDecoder.Decode(RasterParts.Gif(), SixtyFourMegapixels);

        Assert.Equal(2, result.Image.Width);
        Assert.Equal(2, result.Image.Height);
        Assert.Null(result.Image.Alpha);
        Assert.Equal(1, result.FrameCount);
        Assert.False(result.FrameSmallerThanScreen);
        Assert.Equal(
            [0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x00, 0x00, 0x00],
            result.Image.Rgb);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_frame_filling_the_screen_decodes_to_its_indices(bool version87a)
    {
        int[] indices = [0, 1, 2, 3, 3, 2, 1, 0, 1, 1, 2, 2];

        GifDecodeResult result = GifDecoder.Decode(
            GifWriter.Write(new GifImage(4, 3, 4, 3, indices, GifWriter.Table(Colours), Version87a: version87a)),
            SixtyFourMegapixels);

        Assert.Null(result.Image.Alpha);
        Assert.Equal(1, result.FrameCount);
        Assert.False(result.FrameSmallerThanScreen);
        Assert.Equal(Expand(indices), result.Image.Rgb);
    }

    [Fact]
    public void An_interlaced_frame_is_reassembled_in_the_four_passes_the_format_states()
    {
        // Five rows, so every pass contributes: rows 0; 4; 2; then 1 and 3. A decoder that emitted
        // the rows in file order would produce a recognisable but wrong image, which is exactly the
        // failure a row-count assertion would miss.
        int[] indices =
        [
            0, 0, 0, 0,
            1, 1, 1, 1,
            2, 2, 2, 2,
            3, 3, 3, 3,
            1, 2, 3, 0,
        ];

        GifDecodeResult result = GifDecoder.Decode(
            GifWriter.Write(new GifImage(4, 5, 4, 5, indices, GifWriter.Table(Colours), Interlaced: true)),
            SixtyFourMegapixels);

        Assert.Equal(Expand(indices), result.Image.Rgb);
    }

    [Fact]
    public void A_transparency_index_becomes_an_alpha_of_zero()
    {
        int[] indices = [0, 1, 2, 3];

        GifDecodeResult result = GifDecoder.Decode(
            GifWriter.Write(new GifImage(2, 2, 2, 2, indices, GifWriter.Table(Colours), TransparentIndex: 2)),
            SixtyFourMegapixels);

        Assert.Equal([0xFF, 0xFF, 0x00, 0xFF], result.Image.Alpha);

        // "Do not paint this pixel", not "paint it a colour": the canvas underneath it is what
        // stays, and the canvas is transparent black.
        Assert.Equal(
            [0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF],
            result.Image.Rgb);
    }

    [Fact]
    public void A_local_colour_table_replaces_the_global_one_for_its_frame()
    {
        int[] indices = [0, 1, 1, 0];
        uint[] local = [0xFFFFFF, 0x123456, 0x000000, 0x000000];

        GifDecodeResult result = GifDecoder.Decode(
            GifWriter.Write(new GifImage(
                2,
                2,
                2,
                2,
                indices,
                GifWriter.Table(Colours),
                GifWriter.Table(local))),
            SixtyFourMegapixels);

        Assert.Equal(
            [0xFF, 0xFF, 0xFF, 0x12, 0x34, 0x56, 0x12, 0x34, 0x56, 0xFF, 0xFF, 0xFF],
            result.Image.Rgb);
    }

    [Fact]
    public void A_frame_smaller_than_the_screen_is_composited_onto_a_transparent_canvas()
    {
        // GIF89a §18 makes the logical screen the picture's extent, so the output is the screen and
        // the frame lands at its own offset. What the frame does not cover is nothing — not the
        // background-colour index, which §18 makes a hint to the application.
        int[] indices = [1, 2, 3, 1];

        GifDecodeResult result = GifDecoder.Decode(
            GifWriter.Write(new GifImage(4, 3, 2, 2, indices, GifWriter.Table(Colours), Left: 1, Top: 1)),
            SixtyFourMegapixels);

        Assert.Equal(4, result.Image.Width);
        Assert.Equal(3, result.Image.Height);
        Assert.True(result.FrameSmallerThanScreen);
        Assert.Equal(
            [
                0x00, 0x00, 0x00, 0x00,
                0x00, 0xFF, 0xFF, 0x00,
                0x00, 0xFF, 0xFF, 0x00,
            ],
            result.Image.Alpha);
        Assert.Equal(
            Expand(
            [
                0, 0, 0, 0,
                0, 1, 2, 0,
                0, 3, 1, 0,
            ]),
            result.Image.Rgb);
    }

    [Fact]
    public void A_second_image_descriptor_is_counted_and_the_first_frame_is_what_is_decoded()
    {
        int[] indices = [1, 2, 3, 0];

        GifDecodeResult result = GifDecoder.Decode(
            GifWriter.Write(new GifImage(2, 2, 2, 2, indices, GifWriter.Table(Colours), ExtraFrames: 2)),
            SixtyFourMegapixels);

        Assert.Equal(3, result.FrameCount);
        Assert.Equal(Expand(indices), result.Image.Rgb);
    }

    [Fact]
    public void A_code_stream_that_builds_a_dictionary_entry_and_repeats_it_decodes_correctly()
    {
        // Stated code by code and worked through GIF89a Appendix F by hand. With a minimum code
        // size of 2 the roots are 0-3, CLEAR is 4 and END is 5, so the first free code is 6:
        //
        //   4  CLEAR                      table reset, width 3
        //   0  root                       emits 0; nothing added, since the entry the decoder
        //                                 would add ends in a byte it has not read yet
        //   1  root                       emits 1; adds [6] = "0 1"
        //   6  the entry just added       emits 0 1; adds [7] = "1 0"; the table now holds eight
        //                                 codes, so the width grows to 4
        //   8  ONE PAST the table         the KwKwK case: code 8 is what the decoder is about to
        //                                 define, so its value is the previous entry plus that
        //                                 entry's own first byte — "0 1" + "0" = 0 1 0
        //   5  END
        //
        // Seven pixels: 0 1 0 1 0 1 0.
        int[] expected = [0, 1, 0, 1, 0, 1, 0];

        GifDecodeResult result = GifDecoder.Decode(
            GifWriter.WriteCodes(
                new GifImage(7, 1, 7, 1, expected, GifWriter.Table(Colours)),
                [4, 0, 1, 6, 8, 5]),
            SixtyFourMegapixels);

        Assert.Equal(Expand(expected), result.Image.Rgb);
    }

    [Fact]
    public void A_frame_long_enough_to_widen_the_code_three_times_decodes_correctly()
    {
        // 48 root codes past the clear. The table grows by one per code, so the width steps from
        // 3 to 4 at the third, to 5 at the eleventh and to 6 at the twenty-seventh — and a decoder
        // that applied the widening to the bit cursor as well as to the next code would read the
        // rest of the stream one bit out, which is the failure IMG/raster-transcode's README
        // records having shipped once.
        int[] indices = [.. Enumerable.Range(0, 48).Select(pixel => pixel % 4)];

        GifDecodeResult result = GifDecoder.Decode(
            GifWriter.Write(new GifImage(8, 6, 8, 6, indices, GifWriter.Table(Colours))),
            SixtyFourMegapixels);

        Assert.Equal(Expand(indices), result.Image.Rgb);
    }

    [Fact]
    public void A_frame_that_fills_the_code_table_decodes_on_without_a_clear()
    {
        // The deferred clear, which is the one rule of Appendix F's LZW no other row here reaches.
        // This writer emits one root code per pixel and the table gains an entry per code, so the
        // accounting is countable: the minimum code size of 2 puts the first free code at 6, the
        // width reaches its 12-bit ceiling when the table reaches 2 048 entries, and the table
        // FILLS at 4 096 — on the 4 091st code. The 109 codes after that are read with the table
        // full and no clear code in sight, which GIF89a permits an encoder to do for the rest of
        // the stream.
        //
        // Both ways of getting it wrong are invisible to every other frame in this class, because
        // all of them stay under 4 096. A decoder that cleared the table itself would reset the
        // width with it and read those last 109 codes three bits short of where they are; one that
        // kept adding entries past the ceiling would index off the end of its own table. The
        // assertion is on the pixels rather than on either failure, so it catches both and
        // whatever else that path can do.
        int[] indices = [.. Enumerable.Range(0, 4200).Select(pixel => ((pixel * 3) + (pixel / 70)) % 4)];

        GifDecodeResult result = GifDecoder.Decode(
            GifWriter.Write(new GifImage(70, 60, 70, 60, indices, GifWriter.Table(Colours))),
            SixtyFourMegapixels);

        Assert.Equal(Expand(indices), result.Image.Rgb);
    }

    [Fact]
    public void An_extension_this_decoder_does_not_read_is_skipped_by_its_sub_block_lengths()
    {
        // A comment extension between the screen descriptor and the image. Walking it by length is
        // the whole of what a decoder owes a block it does not understand.
        byte[] gif = GifWriter.Write(new GifImage(2, 2, 2, 2, [0, 1, 2, 3], GifWriter.Table(Colours)));
        byte[] comment = [0x21, 0xFE, 0x05, (byte)'h', (byte)'e', (byte)'l', (byte)'l', (byte)'o', 0x00];

        byte[] spliced = [.. gif.AsSpan(0, DescriptorAt), .. comment, .. gif.AsSpan(DescriptorAt)];

        Assert.Equal(
            Expand([0, 1, 2, 3]),
            GifDecoder.Decode(spliced, SixtyFourMegapixels).Image.Rgb);
    }

    [Fact]
    public void A_stream_that_ends_without_its_trailer_is_read_to_the_frame_it_carries()
    {
        // The trailer ends the data stream; a stream that simply stops has ended too. Unlike PNG's
        // IEND this decoder does not make the last byte a structural requirement.
        byte[] gif = GifWriter.Write(new GifImage(2, 2, 2, 2, [0, 1, 2, 3], GifWriter.Table(Colours)));

        Assert.Equal(
            Expand([0, 1, 2, 3]),
            GifDecoder.Decode(gif.AsSpan(0, gif.Length - 1), SixtyFourMegapixels).Image.Rgb);
    }

    [Fact]
    public void Bytes_that_are_not_a_GIF_are_refused_by_the_header()
    {
        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => GifDecoder.Decode("not a GIF at all"u8, SixtyFourMegapixels));

        Assert.Contains("header", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_empty_input_is_refused_by_the_header()
    {
        Assert.Throws<InvalidDataException>(() => GifDecoder.Decode([], SixtyFourMegapixels));
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(2, 0)]
    public void A_zero_sized_logical_screen_is_refused(int width, int height)
    {
        byte[] gif = GifWriter.Write(new GifImage(2, 2, 2, 2, [0, 1, 2, 3], GifWriter.Table(Colours)));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(gif.AsSpan(6, 2), (ushort)width);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(gif.AsSpan(8, 2), (ushort)height);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => GifDecoder.Decode(gif, SixtyFourMegapixels));

        Assert.Contains("logical screen descriptor", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_frame_reaching_past_the_logical_screen_is_refused_rather_than_clipped()
    {
        // GIF89a §20 puts the image inside the screen. Clipping it, or growing the canvas to hold
        // it, would each be this decoder deciding what a malformed file meant.
        byte[] gif = GifWriter.Write(new GifImage(2, 2, 2, 2, [0, 1, 2, 3], GifWriter.Table(Colours)));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(gif.AsSpan(DescriptorAt + 1, 2), 1);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => GifDecoder.Decode(gif, SixtyFourMegapixels));

        Assert.Contains("reaches past a 2 x 2 logical screen", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_sub_block_running_past_the_end_of_the_file_is_refused()
    {
        byte[] gif = GifWriter.Write(new GifImage(2, 2, 2, 2, [0, 1, 2, 3], GifWriter.Table(Colours)));
        gif[SubBlockLengthAt] = 0x40;

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => GifDecoder.Decode(gif, SixtyFourMegapixels));

        Assert.Contains("image data", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_code_beyond_the_table_is_refused_by_the_image_data()
    {
        // Code 9 with eight codes defined: the KwKwK case admits exactly one past the table — code
        // 8 here — and nothing further, so this is the boundary rather than an arbitrary number.
        // Three data codes first, because 9 does not fit the three-bit width the stream opens at.
        byte[] gif = GifWriter.WriteCodes(
            new GifImage(4, 1, 4, 1, [0, 1, 2, 0], GifWriter.Table(Colours)),
            [4, 0, 1, 2, 9, 5]);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => GifDecoder.Decode(gif, SixtyFourMegapixels));

        Assert.Contains("codes defined", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_code_stream_that_ends_before_the_frame_is_full_is_refused()
    {
        byte[] gif = GifWriter.WriteCodes(
            new GifImage(4, 1, 4, 1, [0, 0, 0, 0], GifWriter.Table(Colours)),
            [4, 0, 1, 5]);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => GifDecoder.Decode(gif, SixtyFourMegapixels));

        Assert.Contains("of the frame's 4 pixels", refusal.Message, StringComparison.Ordinal);
    }

    /// <remarks>
    /// 9 to 11 are the band that matters. The code width caps at 12, so a minimum code size of 11
    /// leaves the arithmetic self-consistent and reads as legal; but GIF89a Appendix F makes that
    /// byte the bits per pixel and §18 caps a colour table at 256 entries, so a root code above 255
    /// names nothing. Admitting the band does not decode such a file — it decodes a different one,
    /// silently, because the index is carried in a <c>byte</c> and root code 300 becomes entry 44.
    /// </remarks>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(9)]
    [InlineData(10)]
    [InlineData(11)]
    [InlineData(12)]
    public void An_LZW_minimum_code_size_outside_the_format_is_refused(int minimum)
    {
        byte[] gif = GifWriter.Write(new GifImage(2, 2, 2, 2, [0, 1, 2, 3], GifWriter.Table(Colours)));
        gif[MinimumCodeSizeAt] = (byte)minimum;

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => GifDecoder.Decode(gif, SixtyFourMegapixels));

        Assert.Contains("LZW minimum code size", refusal.Message, StringComparison.Ordinal);
    }

    /// <remarks>
    /// The admitting side of the same boundary, and the case the refusal above must not swallow: 8
    /// is what every 256-colour GIF carries, so a guard drawn one lower would refuse the format's
    /// most ordinary file. Root code 255 is the one that matters — it is the largest index the
    /// decoder's <c>byte</c> plane can hold, so an off-by-one anywhere in the chain lands here.
    /// </remarks>
    [Fact]
    public void The_largest_minimum_code_size_the_format_admits_decodes_a_full_table()
    {
        uint[] palette = new uint[256];
        for (int entry = 0; entry < palette.Length; entry++)
        {
            // Each channel a different function of the index, so a pixel that decoded to the wrong
            // entry cannot land on the right colour by symmetry.
            palette[entry] = (uint)((entry << 16) | ((255 - entry) << 8) | ((entry * 7) & 0xFF));
        }

        // A clear code of 256 forces every code to nine bits, which is the width the band above
        // was admitted for; here it is the legal one.
        int[] indices = [0, 1, 254, 255];

        GifDecodeResult result = GifDecoder.Decode(
            GifWriter.Write(new GifImage(2, 2, 2, 2, indices, GifWriter.Table(palette), MinimumCodeSize: 8)),
            SixtyFourMegapixels);

        Assert.Equal(Expand(indices, palette), result.Image.Rgb);
    }

    [Fact]
    public void A_frame_with_no_colour_table_anywhere_is_refused()
    {
        byte[] gif = GifWriter.Write(new GifImage(2, 2, 2, 2, [0, 0, 0, 0]));

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => GifDecoder.Decode(gif, SixtyFourMegapixels));

        Assert.Contains("name nothing", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_index_beyond_the_colour_table_is_refused()
    {
        // A two-entry table beside a minimum code size of 2, whose roots run to 3: the format lets
        // the code alphabet be wider than the palette, and a pixel that uses the gap has no colour.
        byte[] gif = GifWriter.Write(new GifImage(
            2,
            2,
            2,
            2,
            [0, 1, 3, 0],
            GifWriter.Table(0x000000, 0xFFFFFF)));

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => GifDecoder.Decode(gif, SixtyFourMegapixels));

        Assert.Contains("colour table", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_file_with_no_image_descriptor_is_refused()
    {
        byte[] header = [.. "GIF89a"u8, 0x02, 0x00, 0x02, 0x00, 0x00, 0x00, 0x00, 0x3B];

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => GifDecoder.Decode(header, SixtyFourMegapixels));

        Assert.Contains("no image descriptor", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_block_introducer_the_format_does_not_define_is_refused()
    {
        byte[] header = [.. "GIF89a"u8, 0x02, 0x00, 0x02, 0x00, 0x00, 0x00, 0x00, 0x7F];

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => GifDecoder.Decode(header, SixtyFourMegapixels));

        Assert.Contains("0x21, 0x2C or 0x3B", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_screen_above_the_cap_is_refused_before_it_is_allocated_for()
    {
        // The largest logical screen the format can state is 65 535 x 65 535 — 4.3 gigapixels, so
        // 12 GB of RGB and 4 GB of alpha. The refusal is measured rather than reasoned about.
        byte[] gif = GifWriter.Write(new GifImage(2, 2, 2, 2, [0, 1, 2, 3], GifWriter.Table(Colours)));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(gif.AsSpan(6, 2), ushort.MaxValue);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(gif.AsSpan(8, 2), ushort.MaxValue);

        long cheapest = long.MaxValue;
        for (int round = 0; round < 8; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            Assert.Throws<InvalidDataException>(() => GifDecoder.Decode(gif, HundredMegapixels));
            cheapest = Math.Min(cheapest, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.True(
            cheapest < 64 * 1024,
            "a refused 65 535 x 65 535 screen cost " + cheapest + " bytes of allocation.");
    }

    /// <remarks>
    /// The second of the two size refusals, which the case above cannot reach: its cap fires first.
    /// The cap belongs to the caller, nothing obliges it to sit below what an array can hold, and
    /// the screen's own 65 535 x 65 535 ceiling is 4.3 gigapixels — so without this guard the three
    /// planes are an <see cref="OverflowException"/>, which is not a type <see cref="GifDecoder"/>
    /// declares. Its three siblings each carry the same guard.
    /// </remarks>
    [Fact]
    public void A_screen_larger_than_an_array_is_refused_even_when_the_cap_would_admit_it()
    {
        byte[] gif = GifWriter.Write(new GifImage(2, 2, 2, 2, [0, 1, 2, 3], GifWriter.Table(Colours)));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(gif.AsSpan(6, 2), ushort.MaxValue);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(gif.AsSpan(8, 2), ushort.MaxValue);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => GifDecoder.Decode(gif, CapAboveWhatAnArrayHolds));

        // The message, not just the type: the cap's arm throws the same type, and this row is only
        // worth its runtime if it says which of the two fired.
        Assert.Contains("more bytes than one array can hold", refusal.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(-1L)]
    public void A_cap_that_is_not_positive_is_the_callers_defect_rather_than_the_files(long maxPixels)
    {
        byte[] gif = GifWriter.Write(new GifImage(2, 2, 2, 2, [0, 1, 2, 3], GifWriter.Table(Colours)));

        ArgumentOutOfRangeException refusal = Assert.Throws<ArgumentOutOfRangeException>(
            () => GifDecoder.Decode(gif, maxPixels));

        Assert.Equal("maxPixels", refusal.ParamName);
    }

    [Fact]
    public void A_screen_exactly_at_the_cap_decodes()
    {
        // The admitting side of the cap, which the refusal rows above cannot see: both sit at the
        // format's 65 535 x 65 535 ceiling, so `>` and `>=` are indistinguishable to them and a
        // guard drawn one pixel too tight would refuse a screen the caller's own limit admits. The
        // cap measures the logical screen rather than the frame, which is what this decoder
        // allocates for. PngDecoderHostileTests.An_image_exactly_at_the_cap_decodes is the same row
        // on the sibling this decoder's cap is modelled on.
        byte[] gif = GifWriter.Write(new GifImage(2, 2, 2, 2, [0, 1, 2, 3], GifWriter.Table(Colours)));

        GifDecodeResult decoded = GifDecoder.Decode(gif, maxPixels: 4);

        Assert.Equal(2, decoded.Image.Width);
        Assert.Equal(2, decoded.Image.Height);

        Assert.Throws<InvalidDataException>(() => GifDecoder.Decode(gif, maxPixels: 3));
    }

    /// <summary>Expands palette indices into the byte plane <see cref="DecodedImage.Rgb"/> holds.</summary>
    /// <param name="indices">The indices, in row-major order.</param>
    /// <returns>Three bytes per pixel.</returns>
    private static byte[] Expand(int[] indices) => Expand(indices, Colours);

    /// <summary>Expands palette indices against a stated table.</summary>
    /// <param name="indices">The indices, in row-major order.</param>
    /// <param name="palette">The entries, as 0xRRGGBB.</param>
    /// <returns>Three bytes per pixel.</returns>
    private static byte[] Expand(int[] indices, uint[] palette)
    {
        byte[] rgb = new byte[indices.Length * 3];
        for (int pixel = 0; pixel < indices.Length; pixel++)
        {
            uint colour = palette[indices[pixel]];
            rgb[pixel * 3] = (byte)(colour >> 16);
            rgb[(pixel * 3) + 1] = (byte)(colour >> 8);
            rgb[(pixel * 3) + 2] = (byte)colour;
        }

        return rgb;
    }
}
