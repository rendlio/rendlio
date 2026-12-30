using System.Buffers.Binary;

namespace Rendlio.Ir.Tests;

/// <summary>
/// <see cref="PngDecoder"/> against inputs that are not images: truncations, structural violations
/// and the headers a decompression bomb opens with.
/// </summary>
/// <remarks>
/// <para>
/// FS-12 §2's threat model puts image bytes inside the workbook, so every one of these is an
/// ordinary input rather than a corruption to be tolerated. The contract under test is narrow and
/// total: the only exception this decoder raises for content is
/// <see cref="InvalidDataException"/>, and its message names the chunk the violation is in — which
/// is what makes the refusal actionable from a log line, and what keeps the fuzz target's declared
/// set (FS-12 §14.1's <c>fuzz-png-decode</c> row) a single type.
/// </para>
/// <para>
/// The <c>maxPixels</c> cap is tested for what it costs as well as for what it refuses. A header
/// claiming 100 000 × 100 000 describes 30 GB of RGB; the refusal has to happen before any of it
/// is asked for, and "before" is measurable rather than a matter of reading the code.
/// </para>
/// </remarks>
public class PngDecoderHostileTests
{
    /// <summary>
    /// The cap the tests below pass when the cap is not what they are about. Named for what it is:
    /// it is far above the few dozen pixels those files carry, and it is <em>not</em> unbounded —
    /// the arithmetic above 100 MP is reached only by the two rows that ask for it by name.
    /// </summary>
    private const long SixtyFourMegapixels = 64L * 1024 * 1024;

    /// <summary>The FS-12 §5 registry's default for <c>RENDLIO_MAX_IMAGE_PIXELS</c>, in the shape a caller uses.</summary>
    private const long HundredMegapixels = 100L * 1000 * 1000;

    [Fact]
    public void Bytes_that_are_not_a_PNG_are_refused_by_the_signature()
    {
        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => PngDecoder.Decode("not a PNG at all"u8, SixtyFourMegapixels));

        Assert.Contains("signature", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_empty_input_is_refused_by_the_signature()
    {
        Assert.Throws<InvalidDataException>(() => PngDecoder.Decode([], SixtyFourMegapixels));
    }

    [Fact]
    public void A_width_of_zero_is_refused_by_IHDR()
    {
        byte[] png = Assemble(Ihdr(width: 0, height: 4), PngWriter.Chunk("IEND", []));

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(png, SixtyFourMegapixels));

        Assert.Contains("IHDR", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_height_of_zero_is_refused_by_IHDR()
    {
        byte[] png = Assemble(Ihdr(width: 4, height: 0), PngWriter.Chunk("IEND", []));

        Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(png, SixtyFourMegapixels));
    }

    [Fact]
    public void A_colour_type_and_bit_depth_the_format_does_not_pair_is_refused_by_IHDR()
    {
        // Colour type 2 at one bit: §11.2.2's table admits 8 and 16 for truecolour and nothing else.
        byte[] png = Assemble(Ihdr(4, 4, bitDepth: 1, colorType: 2), PngWriter.Chunk("IEND", []));

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(png, SixtyFourMegapixels));

        Assert.Contains("IHDR", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_IHDR_that_is_not_the_first_chunk_is_refused()
    {
        byte[] png =
        [
            .. PngWriter.Signature,
            .. PngWriter.Chunk("gAMA", [0, 1, 0x86, 0xA0]),
            .. Ihdr(4, 4),
            .. PngWriter.Chunk("IEND", []),
        ];

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(png, SixtyFourMegapixels));

        Assert.Contains("IHDR", refusal.Message, StringComparison.Ordinal);
        Assert.Contains("gAMA", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_chunk_whose_declared_length_runs_past_the_end_of_the_file_is_refused()
    {
        byte[] png = PngWriter.Write(Opaque(4, 4));
        int at = FindChunk(png, "IDAT");
        BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(at, 4), int.MaxValue - 32);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(png, SixtyFourMegapixels));

        Assert.Contains("past the end", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_file_that_ends_inside_its_image_data_is_refused()
    {
        byte[] complete = PngWriter.Write(Opaque(8, 8));
        byte[] truncated = complete[..(complete.Length - 20)];

        Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(truncated, SixtyFourMegapixels));
    }

    [Fact]
    public void An_IDAT_that_inflates_short_of_the_header_is_refused_by_IDAT()
    {
        // The zlib stream is well-formed and its Adler-32 holds; it simply carries one scanline
        // fewer than a 4 x 4 image needs. Nothing structural is wrong — only the two halves of the
        // file disagree, which is exactly what a truncated re-encode looks like.
        byte[] raw = new byte[3 * (1 + 4)];
        byte[] png = PngWriter.WriteRaw(4, 4, 8, 0, interlaced: false, raw);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(png, SixtyFourMegapixels));

        Assert.Contains("IDAT", refusal.Message, StringComparison.Ordinal);
        Assert.Contains("inflates to", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_IDAT_that_inflates_past_the_header_is_refused_by_IDAT()
    {
        byte[] raw = new byte[5 * (1 + 4)];
        byte[] png = PngWriter.WriteRaw(4, 4, 8, 0, interlaced: false, raw);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(png, SixtyFourMegapixels));

        Assert.Contains("IDAT", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_file_with_no_IDAT_at_all_is_refused_by_IDAT()
    {
        byte[] png = Assemble(Ihdr(4, 4), PngWriter.Chunk("IEND", []));

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(png, SixtyFourMegapixels));

        Assert.Contains("IDAT", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_single_zero_length_IDAT_is_refused_by_IDAT()
    {
        // A zero-length IDAT chunk is legal on its own — the image data is the concatenation of
        // every IDAT — so this is a file whose zlib stream is empty rather than a malformed chunk.
        byte[] png = Assemble(Ihdr(4, 4), PngWriter.Chunk("IDAT", []), PngWriter.Chunk("IEND", []));

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(png, SixtyFourMegapixels));

        Assert.Contains("IDAT", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_zero_length_IDAT_beside_a_real_one_decodes()
    {
        // The other side of the rule, and the reason the case above has to say "single": an encoder
        // that flushes an empty IDAT between two full ones has written a legal file, and refusing
        // it would be this decoder inventing a restriction.
        PngImage image = Opaque(4, 4);
        byte[] complete = PngWriter.Write(image);
        int at = FindChunk(complete, "IDAT");
        byte[] png = [.. complete[..at], .. PngWriter.Chunk("IDAT", []), .. complete[at..]];

        DecodedImage decoded = PngDecoder.Decode(png, SixtyFourMegapixels);

        Assert.Equal(4, decoded.Width);
    }

    [Fact]
    public void IDAT_chunks_separated_by_another_chunk_are_refused_by_IDAT()
    {
        PngImage image = Opaque(4, 4);
        byte[] complete = PngWriter.Write(image);
        int at = FindChunk(complete, "IDAT");
        byte[] png =
        [
            .. complete[..at],
            .. PngWriter.Chunk("IDAT", []),
            .. PngWriter.Chunk("tEXt", "note"u8),
            .. complete[at..],
        ];

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(png, SixtyFourMegapixels));

        Assert.Contains("contiguous", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_scanline_filter_type_above_four_is_refused_by_IDAT()
    {
        byte[] raw = [5, 0, 0, 0, 0];
        byte[] png = PngWriter.WriteRaw(4, 1, 8, 0, interlaced: false, raw);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(png, SixtyFourMegapixels));

        Assert.Contains("filter type 5", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_palette_index_with_no_entry_behind_it_is_refused_by_PLTE()
    {
        // Two entries in PLTE and a pixel naming the third. The bit depth admits the index; the
        // palette does not (PNG 1.2 §11.2.3).
        byte[] raw = [0, 0, 1, 2, 1];
        byte[] png = PngWriter.WriteRaw(4, 1, 8, 3, interlaced: false, raw, palette: [1, 2, 3, 4, 5, 6]);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(png, SixtyFourMegapixels));

        Assert.Contains("PLTE", refusal.Message, StringComparison.Ordinal);
        Assert.Contains("palette entry 2", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_indexed_image_with_no_palette_is_refused_by_PLTE()
    {
        byte[] raw = [0, 0, 0, 0, 0];
        byte[] png = PngWriter.WriteRaw(4, 1, 8, 3, interlaced: false, raw);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(png, SixtyFourMegapixels));

        Assert.Contains("PLTE", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_transparency_chunk_longer_than_the_palette_is_refused_by_tRNS()
    {
        byte[] raw = [0, 0, 1];
        byte[] png = PngWriter.WriteRaw(
            2,
            1,
            8,
            3,
            interlaced: false,
            raw,
            palette: [1, 2, 3, 4, 5, 6],
            transparency: [0, 1, 2, 3]);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(png, SixtyFourMegapixels));

        Assert.Contains("tRNS", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_transparency_chunk_on_a_colour_type_that_already_has_alpha_is_refused_by_tRNS()
    {
        byte[] raw = [0, 1, 2, 3, 4];
        byte[] png = PngWriter.WriteRaw(1, 1, 8, 6, interlaced: false, raw, transparency: [0, 0, 0, 0, 0, 0]);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(png, SixtyFourMegapixels));

        Assert.Contains("tRNS", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_palette_on_a_greyscale_image_is_refused_by_PLTE()
    {
        byte[] raw = [0, 7];
        byte[] png = PngWriter.WriteRaw(1, 1, 8, 0, interlaced: false, raw, palette: [1, 2, 3]);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(png, SixtyFourMegapixels));

        Assert.Contains("PLTE", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Bytes_after_IEND_are_refused_by_IEND()
    {
        byte[] png = [.. PngWriter.Write(Opaque(2, 2)), 0, 0, 0, 0];

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(png, SixtyFourMegapixels));

        Assert.Contains("IEND", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_file_with_no_IEND_is_refused_by_IEND()
    {
        byte[] complete = PngWriter.Write(Opaque(2, 2));
        byte[] png = complete[..^12];

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(png, SixtyFourMegapixels));

        Assert.Contains("IEND", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_text_chunk_of_any_length_the_file_can_hold_is_skipped_rather_than_read()
    {
        // The only bound on an ancillary chunk here is that it fits inside the input. A 40 KB tEXt
        // in front of a 2 x 2 image is not hostile and is not interpreted either.
        PngImage image = Opaque(2, 2);
        byte[] complete = PngWriter.Write(image);
        int at = FindChunk(complete, "IDAT");
        byte[] png = [.. complete[..at], .. PngWriter.Chunk("tEXt", new byte[40_000]), .. complete[at..]];

        DecodedImage decoded = PngDecoder.Decode(png, SixtyFourMegapixels);

        Assert.Equal(2, decoded.Width);
    }

    [Fact]
    public void A_header_above_the_pixel_cap_is_refused_by_IHDR()
    {
        byte[] png = Assemble(Ihdr(100_000, 100_000), PngWriter.Chunk("IEND", []));

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => PngDecoder.Decode(png, HundredMegapixels));

        Assert.Contains("IHDR", refusal.Message, StringComparison.Ordinal);
        Assert.Contains("10000000000 pixels", refusal.Message, StringComparison.Ordinal);
        Assert.Contains("100000000", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_pixel_count_is_multiplied_in_long_so_a_wrapping_product_cannot_pass_the_cap()
    {
        // 2147483647 x 2147483647 is 1 in 32-bit arithmetic, which a naive guard would wave
        // through as a one-pixel image before allocating for a four-exabyte one.
        byte[] png = Assemble(Ihdr(int.MaxValue, int.MaxValue), PngWriter.Chunk("IEND", []));

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => PngDecoder.Decode(png, HundredMegapixels));

        Assert.Contains("4611686014132420609 pixels", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_dimension_above_the_formats_own_limit_is_refused_by_IHDR()
    {
        // IHDR's fields are 32-bit unsigned and the format caps each at 2^31-1, so the high bit is
        // out of range rather than a negative number to be reinterpreted.
        byte[] ihdr = Ihdr(4, 4);
        ihdr[8] = 0xFF;

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => PngDecoder.Decode(Assemble(ihdr, PngWriter.Chunk("IEND", [])), SixtyFourMegapixels));

        Assert.Contains("IHDR", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_image_above_the_cap_is_refused_before_it_is_allocated_for()
    {
        // 100 000 x 100 000 is 30 GB of RGB and 10 GB of scanlines. The refusal is measured rather
        // than reasoned about: the allocation a refusal costs is taken as the MINIMUM over several
        // rounds, because the first round pays for whatever the runtime happens to initialise on
        // the way in and a single sample would be that noise rather than this decode.
        byte[] png = Assemble(Ihdr(100_000, 100_000), PngWriter.Chunk("IEND", []));
        long cheapest = long.MaxValue;

        for (int round = 0; round < 8; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(png, HundredMegapixels));
            cheapest = Math.Min(cheapest, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        // Generous by three orders of magnitude against the smallest buffer a decode would need,
        // and four against the one this header describes: the assertion is "nothing image-sized was
        // allocated", not a budget to tune.
        Assert.True(
            cheapest < 64 * 1024,
            "a refused 100 000 x 100 000 header cost " + cheapest + " bytes of allocation.");
    }

    [Theory]
    [InlineData(268_435_457, 300_000_000L)]
    [InlineData(536_870_912, 600_000_000L)]
    public void A_row_too_long_for_an_array_is_refused_by_IHDR(int width, long maxPixels)
    {
        // Colour type 6 at depth 16 is the format's widest pixel — 64 bits — so these two widths
        // put one row just past a 32-bit boundary and exactly on it: 268 435 457 pixels make
        // 2 147 483 656 bytes, nine more than an int holds, and 536 870 912 make exactly 2^32.
        // Computing a row length in 32 bits read the first as a large negative number and the
        // second as zero, and a guard that compares the total against Array.MaxLength waves both
        // through — the first into an allocation of a negative length, the second into expanding a
        // 66-byte file to 1.5 GB of RGB.
        //
        // Both need a cap above FS-12 §5's 100 MP default before this arithmetic is reached at all,
        // and that is a setting rather than a constant: RENDLIO_MAX_IMAGE_PIXELS is an operator
        // override, §11.2's pre-decode guard admits whatever it is raised to, and this decoder is
        // what stands behind that guard once it is raised.
        byte[] png = Assemble(
            Ihdr(width, height: 1, bitDepth: 16, colorType: 6),
            PngWriter.Chunk("IDAT", PngWriter.ZlibStored([0])),
            PngWriter.Chunk("IEND", []));

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(png, maxPixels));

        Assert.Contains("IHDR", refusal.Message, StringComparison.Ordinal);
        Assert.Contains("more bytes than one array can hold", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_row_length_that_wraps_to_zero_is_refused_before_the_image_is_allocated_for()
    {
        // The costlier half of the row above, measured the way the 100 000 x 100 000 case is rather
        // than argued. At 536 870 912 pixels of 64 bits the row is exactly 2^32 bytes, which is
        // zero in 32 bits — so the header claims to inflate to a single byte, clears every bound in
        // front of it, and is then expanded into 1.5 GB. The refusal has to happen while the file
        // is still the 71 bytes it actually is.
        byte[] png = Assemble(
            Ihdr(536_870_912, height: 1, bitDepth: 16, colorType: 6),
            PngWriter.Chunk("IDAT", PngWriter.ZlibStored([0])),
            PngWriter.Chunk("IEND", []));
        long cheapest = long.MaxValue;

        for (int round = 0; round < 8; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(png, 600_000_000L));
            cheapest = Math.Min(cheapest, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.True(
            cheapest < 64 * 1024,
            "a refused 536 870 912 x 1 header cost " + cheapest + " bytes of allocation.");
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(-1L)]
    public void A_cap_that_is_not_positive_is_the_callers_defect_rather_than_the_files(long maxPixels)
    {
        // Not an InvalidDataException: no input can satisfy a cap of zero, so a caller that passed
        // one has a bug of its own and hears about it in the argument's name.
        ArgumentOutOfRangeException refusal = Assert.Throws<ArgumentOutOfRangeException>(
            () => PngDecoder.Decode(PngWriter.Write(Opaque(2, 2)), maxPixels));

        Assert.Equal("maxPixels", refusal.ParamName);
    }

    [Fact]
    public void An_image_exactly_at_the_cap_decodes()
    {
        // The boundary is inclusive: a 16-pixel image under a 16-pixel cap is admitted, so the
        // guard refuses what is above it rather than what reaches it.
        DecodedImage decoded = PngDecoder.Decode(PngWriter.Write(Opaque(4, 4)), maxPixels: 16);

        Assert.Equal(4, decoded.Width);

        Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(PngWriter.Write(Opaque(4, 4)), maxPixels: 15));
    }

    [Fact]
    public void A_corrupted_zlib_stream_is_refused_as_an_IDAT_that_does_not_decode()
    {
        byte[] png = PngWriter.Write(Opaque(4, 4));
        int at = FindChunk(png, "IDAT");
        png[at + 8] ^= 0xFF;

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(png, SixtyFourMegapixels));

        Assert.Contains("IDAT", refusal.Message, StringComparison.Ordinal);
        Assert.NotNull(refusal.InnerException);
    }

    [Fact]
    public void A_zlib_stream_that_asks_for_a_preset_dictionary_is_refused_as_an_IDAT_that_does_not_decode()
    {
        // RFC 1950 §2.2's FDICT: bit 5 of the second byte, and four bytes that name the dictionary. The
        // runtime reports it as an IOException, which is not the type every other broken stream has.
        byte[] png = Assemble(
            Ihdr(width: 1, height: 1),
            PngWriter.Chunk("IDAT", [0x78, 0x20, 0x00, 0x00, 0x00, 0x01, 0x03, 0x00]),
            PngWriter.Chunk("IEND", []));

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(png, SixtyFourMegapixels));

        Assert.Contains("IDAT", refusal.Message, StringComparison.Ordinal);
        Assert.IsAssignableFrom<IOException>(refusal.InnerException);
    }

    [Fact]
    public void A_zlib_trailer_that_does_not_check_out_is_refused()
    {
        // The Adler-32 covers the samples, so unlike a chunk CRC it is not tolerated: reading to
        // the trailer is what makes that true, and this is the assertion that it happens.
        byte[] png = PngWriter.Write(Opaque(4, 4));
        int at = FindChunk(png, "IDAT");
        int length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(at, 4));
        png[at + 8 + length - 1] ^= 0xFF;

        Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(png, SixtyFourMegapixels));
    }

    [Fact]
    public void A_chunk_checksum_that_does_not_check_out_is_tolerated()
    {
        // The stated half of "structure strict, CRC tolerant". A wrong CRC over otherwise
        // well-formed bytes costs the image nothing, and this is where that decision is visible
        // rather than only written down.
        byte[] png = PngWriter.Write(Opaque(4, 4));
        int at = FindChunk(png, "IHDR");
        int length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(at, 4));
        png[at + 8 + length] ^= 0xFF;

        DecodedImage decoded = PngDecoder.Decode(png, SixtyFourMegapixels);

        Assert.Equal(4, decoded.Width);
    }

    [Fact]
    public void An_unknown_critical_chunk_is_skipped_rather_than_refused()
    {
        // PNG 1.2 §3.3 tells a decoder that meets a critical chunk it does not know to stop; this
        // one skips it by its declared length, as it skips every other chunk it has no use for.
        // Recorded here because neither FS-07 §6 nor this decoder's own enumeration of the
        // structural rules it enforces names the case, so it is a tolerance rather than a decision
        // — and a tolerance nothing measures is one that changes without anybody noticing.
        // 'MyCK' is the shape §3.3 gives a private critical chunk: critical, private, reserved bit
        // clear, unsafe to copy.
        byte[] png = Assemble(
            Ihdr(width: 4, height: 3),
            PngWriter.Chunk("MyCK", [0xDE, 0xAD, 0xBE, 0xEF]),
            PngWriter.Chunk("IDAT", PngWriter.ZlibStored(Scanlines(4, 3))),
            PngWriter.Chunk("IEND", []));

        DecodedImage decoded = PngDecoder.Decode(png, SixtyFourMegapixels);

        Assert.Equal(4, decoded.Width);
        Assert.Equal(3, decoded.Height);
    }

    [Fact]
    public void Bytes_after_the_zlib_streams_trailer_inside_IDAT_are_tolerated()
    {
        // The third tolerance, beside the chunk CRC and the unknown critical chunk. The decoder
        // reads one byte past the samples the header describes to drive ZLibStream through its
        // trailer; what sits in IDAT after that trailer is never reached, so an IDAT that is a
        // valid zlib stream followed by anything at all decodes. Measured rather than argued,
        // because the answer is the runtime's and not this file's.
        byte[] stream = PngWriter.ZlibStored(Scanlines(4, 3));
        byte[] payload = [.. stream, 0xFF, 0xFF, 0xFF, 0xFF];

        byte[] png = Assemble(
            Ihdr(width: 4, height: 3),
            PngWriter.Chunk("IDAT", payload),
            PngWriter.Chunk("IEND", []));

        DecodedImage decoded = PngDecoder.Decode(png, SixtyFourMegapixels);

        Assert.Equal(4, decoded.Width);
        Assert.Equal(3 * 4 * 3, decoded.Rgb.Length);
    }

    [Fact]
    public void Every_truncation_of_a_real_image_is_refused_with_the_one_declared_type()
    {
        // The shape the fuzz target will meet all night, run here over every prefix: nothing but
        // InvalidDataException may come back, and no prefix may decode.
        byte[] complete = PngWriter.Write(Opaque(6, 5));

        for (int length = 0; length < complete.Length; length++)
        {
            byte[] prefix = complete[..length];
            Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(prefix, SixtyFourMegapixels));
        }

        Assert.Equal(6, PngDecoder.Decode(complete, SixtyFourMegapixels).Width);
    }

    [Fact]
    public void Flipping_any_single_byte_of_a_real_image_is_refused_or_decodes_and_never_anything_else()
    {
        // The other half of what a fuzzer does. A flip can leave a perfectly valid image — a pixel
        // byte, a chunk CRC — so the assertion is over the exception TYPE, not over refusal.
        byte[] complete = PngWriter.Write(Opaque(5, 4));

        for (int at = 0; at < complete.Length; at++)
        {
            byte[] mutated = [.. complete];
            mutated[at] ^= 0xFF;

            try
            {
                _ = PngDecoder.Decode(mutated, SixtyFourMegapixels);
            }
            catch (InvalidDataException)
            {
            }
        }
    }

    /// <summary>A small opaque truecolour image with something in every pixel.</summary>
    /// <param name="width">Pixel width.</param>
    /// <param name="height">Pixel height.</param>
    /// <returns>The image.</returns>
    private static PngImage Opaque(int width, int height)
    {
        int[] samples = new int[width * height * 3];
        for (int index = 0; index < samples.Length; index++)
        {
            samples[index] = ((index * 37) + 11) % 256;
        }

        return new PngImage(width, height, 8, 2, Interlaced: false, samples, Filter: 1);
    }

    /// <summary>
    /// The unfiltered scanlines of an 8-bit truecolour image — a filter byte of zero and then the
    /// row's bytes — for the rows that assemble an <c>IDAT</c> payload themselves.
    /// </summary>
    /// <param name="width">Pixel width.</param>
    /// <param name="height">Pixel height.</param>
    /// <returns>Exactly the bytes the header for that shape describes.</returns>
    private static byte[] Scanlines(int width, int height)
    {
        int stride = (width * 3) + 1;
        byte[] raw = new byte[stride * height];

        for (int row = 0; row < height; row++)
        {
            for (int index = 0; index < width * 3; index++)
            {
                raw[(row * stride) + 1 + index] = (byte)((((row * width * 3) + index) * 37) + 11);
            }
        }

        return raw;
    }

    /// <summary>Builds an <c>IHDR</c> chunk with the fields a test wants to break.</summary>
    /// <param name="width">Declared width.</param>
    /// <param name="height">Declared height.</param>
    /// <param name="bitDepth">Declared bit depth.</param>
    /// <param name="colorType">Declared colour type.</param>
    /// <returns>The whole chunk.</returns>
    private static byte[] Ihdr(int width, int height, int bitDepth = 8, int colorType = 2)
    {
        byte[] payload = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(payload.AsSpan(0, 4), width);
        BinaryPrimitives.WriteInt32BigEndian(payload.AsSpan(4, 4), height);
        payload[8] = (byte)bitDepth;
        payload[9] = (byte)colorType;
        return PngWriter.Chunk("IHDR", payload);
    }

    /// <summary>Signature plus whole chunks.</summary>
    /// <param name="chunks">The chunks, in file order.</param>
    /// <returns>The file.</returns>
    private static byte[] Assemble(params byte[][] chunks)
    {
        List<byte> png = [.. PngWriter.Signature];
        foreach (byte[] chunk in chunks)
        {
            png.AddRange(chunk);
        }

        return [.. png];
    }

    /// <summary>Offset of the first chunk of a type — its four length bytes.</summary>
    /// <param name="png">The encoded file.</param>
    /// <param name="type">The four letters.</param>
    /// <returns>The offset.</returns>
    private static int FindChunk(byte[] png, string type)
    {
        int at = PngWriter.Signature.Length;
        while (at + 12 <= png.Length)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(at, 4));
            if (type[0] == png[at + 4] && type[1] == png[at + 5] && type[2] == png[at + 6] && type[3] == png[at + 7])
            {
                return at;
            }

            at += 12 + length;
        }

        Assert.Fail("No '" + type + "' chunk in this file.");
        return -1;
    }
}
