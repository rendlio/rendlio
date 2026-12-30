using System.Buffers.Binary;

namespace Rendlio.Ir.Tests;

/// <summary>
/// <see cref="ImageHeader.TryRead"/> over the three rasters FS-01 §2.1 transcodes (RE-1253): what a
/// BMP's DIB header, a GIF's logical screen descriptor and a TIFF's first IFD report, what a
/// malformed one does instead, and the FS-12 §11.2 property the reads exist for — that the bounds
/// the guard multiplies are the bounds the decoder then allocates for.
/// </summary>
/// <remarks>
/// <para><b>Bounds and nothing else.</b> Every other member of the record stays at its default for
/// these three — what a pixel holds is the decoder's to say — so every positive row also asserts
/// the record is otherwise empty: a field read here only to be read again by the decoder would be
/// a second reading free to disagree with the first.</para>
/// <para><b>The agreement rows are the security half.</b> FS-12 §11.2 skips an image whose header
/// bounds are over the cap and lets every other one reach its decoder, so a header that reported
/// smaller bounds than the decoder allocates would be a cap bypass. Each decoder is held to the
/// header over the shapes its own writer produces, the three committed fixture parts included.</para>
/// </remarks>
public class RasterHeaderTests
{
    /// <summary>A cap far above anything generated here.</summary>
    private const long SixtyFourMegapixels = 64L * 1024 * 1024;

    [Theory]
    [InlineData(40, false)]
    [InlineData(40, true)]
    [InlineData(108, false)]
    [InlineData(124, true)]
    public void A_BMP_header_reports_its_DIB_headers_extents(int headerSize, bool topDown)
    {
        byte[] bmp = BmpWriter.Write(new BmpImage(
            3,
            5,
            24,
            BmpWriter.Rows(3, 5, 24, new uint[15], topDown),
            HeaderSize: headerSize,
            TopDown: topDown));

        Assert.True(ImageHeader.TryRead(bmp, out ImageHeader header));
        AssertBounds(header, ImageCodec.Bmp, 3, 5);
    }

    [Fact]
    public void A_BITMAPCOREHEADER_reports_its_16_bit_extents()
    {
        byte[] bmp = BmpWriter.Write(new BmpImage(
            4,
            2,
            8,
            BmpWriter.Rows(4, 2, 8, new uint[8]),
            HeaderSize: 12,
            Palette: BmpWriter.Triples(0x000000)));

        Assert.True(ImageHeader.TryRead(bmp, out ImageHeader header));
        AssertBounds(header, ImageCodec.Bmp, 4, 2);
    }

    [Fact]
    public void An_OS2_2x_header_is_measured_so_the_decoder_can_refuse_it_by_name()
    {
        // BITMAPCOREHEADER2 keeps its extents where BITMAPINFOHEADER does, so the guard can measure
        // it; BmpDecoder then refuses it by name, which is the sentence the report carries.
        byte[] bmp = BmpWriter.Write(new BmpImage(6, 7, 24, new byte[24 * 7], HeaderSize: 64));

        Assert.True(ImageHeader.TryRead(bmp, out ImageHeader header));
        AssertBounds(header, ImageCodec.Bmp, 6, 7);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(() => BmpDecoder.Decode(bmp, SixtyFourMegapixels));
        Assert.Contains("OS/2 2.x", refusal.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(16)]
    [InlineData(52)]
    [InlineData(56)]
    [InlineData(0)]
    public void A_DIB_header_of_another_size_is_refused(int headerSize)
    {
        byte[] bmp = BmpWriter.Write(new BmpImage(2, 2, 24, new byte[16], HeaderSize: Math.Max(headerSize, 40)));
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(14, 4), headerSize);

        Assert.False(ImageHeader.TryRead(bmp, out ImageHeader header));
        Assert.Equal(default, header);
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(2, 0)]
    [InlineData(-2, 2)]
    [InlineData(2, int.MinValue)]
    public void A_BMP_with_no_pixels_in_an_axis_is_refused(int width, int height)
    {
        byte[] bmp = BmpWriter.Write(new BmpImage(2, 2, 24, new byte[16]));
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(18, 4), width);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(22, 4), height);

        Assert.False(ImageHeader.TryRead(bmp, out _));
    }

    [Fact]
    public void A_BMP_shorter_than_the_header_it_declares_is_refused()
    {
        byte[] bmp = BmpWriter.Write(new BmpImage(2, 2, 24, [], HeaderSize: 124));

        Assert.True(ImageHeader.TryRead(bmp, out _));
        Assert.False(ImageHeader.TryRead(bmp.AsSpan(0, 14 + 123), out _));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_GIF_header_reports_its_logical_screen_and_not_its_first_frame(bool version87a)
    {
        byte[] gif = GifWriter.Write(new GifImage(
            9,
            4,
            2,
            2,
            [0, 1, 1, 0],
            GlobalTable: GifWriter.Table(0x000000, 0xFFFFFF),
            Left: 3,
            Top: 1,
            Version87a: version87a));

        Assert.True(ImageHeader.TryRead(gif, out ImageHeader header));
        AssertBounds(header, ImageCodec.Gif, 9, 4);
    }

    [Theory]
    [InlineData(0, 4)]
    [InlineData(4, 0)]
    public void A_GIF_screen_with_no_pixels_in_an_axis_is_refused(int width, int height)
    {
        byte[] gif = GifWriter.Write(new GifImage(4, 4, 1, 1, [0], GlobalTable: GifWriter.Table(0x000000)));
        BinaryPrimitives.WriteUInt16LittleEndian(gif.AsSpan(6, 2), (ushort)width);
        BinaryPrimitives.WriteUInt16LittleEndian(gif.AsSpan(8, 2), (ushort)height);

        Assert.False(ImageHeader.TryRead(gif, out _));
    }

    [Fact]
    public void A_GIF_shorter_than_its_logical_screen_descriptor_is_refused()
    {
        byte[] gif = GifWriter.Write(new GifImage(4, 4, 1, 1, [0], GlobalTable: GifWriter.Table(0x000000)));

        Assert.False(ImageHeader.TryRead(gif.AsSpan(0, 12), out _));
        Assert.True(ImageHeader.TryRead(gif.AsSpan(0, 13), out ImageHeader header));
        AssertBounds(header, ImageCodec.Gif, 4, 4);
    }

    [Theory]
    [InlineData(true, (ushort)3)]
    [InlineData(false, (ushort)3)]
    [InlineData(true, (ushort)4)]
    [InlineData(false, (ushort)4)]
    public void A_TIFF_header_reports_its_first_IFDs_extents_in_either_byte_order(bool little, ushort type)
    {
        byte[] tiff = TiffWriter.Write(
            little,
            [new TiffTag(256, type, [7]), new TiffTag(257, type, [3]), TiffTag.Short(258, 8), TiffTag.Short(262, 1)],
            [new byte[21]]);

        Assert.True(ImageHeader.TryRead(tiff, out ImageHeader header));
        AssertBounds(header, ImageCodec.Tiff, 7, 3);
    }

    [Fact]
    public void A_TIFF_extent_stored_behind_an_offset_is_read_there()
    {
        // Two LONGs do not fit the entry's four-byte value field, so the writer places them out of
        // line — and the first one is the value TiffDecoder reads.
        byte[] tiff = TiffWriter.Write(
            little: true,
            [TiffTag.Long(256, 5, 999), TiffTag.Long(257, 2, 999), TiffTag.Short(258, 8), TiffTag.Short(262, 1)],
            [new byte[10]]);

        Assert.True(ImageHeader.TryRead(tiff, out ImageHeader header));
        AssertBounds(header, ImageCodec.Tiff, 5, 2);
    }

    /// <summary>The IFDs a header has to refuse, each by the one field that makes it unreadable.</summary>
    public static TheoryData<string, byte[]> MalformedTiffs => new()
    {
        { "no ImageLength", TiffWriter.Write(true, [TiffTag.Short(256, 2), TiffTag.Short(258, 8)], [new byte[4]]) },
        { "ImageWidth twice", TiffWriter.Write(true, [TiffTag.Short(256, 2), TiffTag.Short(256, 2), TiffTag.Short(257, 2)], [new byte[4]]) },
        { "a zero extent", TiffWriter.Write(true, [TiffTag.Short(256, 0), TiffTag.Short(257, 2)], [new byte[4]]) },
        { "a RATIONAL extent", TiffWriter.Write(true, [new TiffTag(256, 5, [2, 1]), TiffTag.Short(257, 2)], [new byte[4]]) },
        { "an extent of no values", TiffWriter.Write(true, [new TiffTag(256, 3, []), TiffTag.Short(257, 2)], [new byte[4]]) },
    };

    [Theory]
    [MemberData(nameof(MalformedTiffs))]
    public void A_TIFF_whose_first_IFD_states_no_usable_extent_is_refused(string what, byte[] tiff)
    {
        Assert.False(ImageHeader.TryRead(tiff, out ImageHeader header), what);
        Assert.Equal(default, header);
    }

    [Fact]
    public void A_TIFF_whose_IFD_or_extent_lies_outside_the_input_is_refused()
    {
        byte[] good = TiffWriter.Write(true, [TiffTag.Short(256, 2), TiffTag.Short(257, 2)], [new byte[4]]);
        Assert.True(ImageHeader.TryRead(good, out _));

        // The first-IFD offset inside the header, and past the end.
        byte[] early = [.. good];
        BinaryPrimitives.WriteUInt32LittleEndian(early.AsSpan(4), 4);
        Assert.False(ImageHeader.TryRead(early, out _));

        byte[] late = [.. good];
        BinaryPrimitives.WriteUInt32LittleEndian(late.AsSpan(4), (uint)good.Length);
        Assert.False(ImageHeader.TryRead(late, out _));

        // An entry count running past the input.
        byte[] counted = [.. good];
        BinaryPrimitives.WriteUInt16LittleEndian(counted.AsSpan(8), ushort.MaxValue);
        Assert.False(ImageHeader.TryRead(counted, out _));

        // An out-of-line extent whose offset points past the end.
        byte[] behind = TiffWriter.Write(true, [TiffTag.Long(256, 2, 2), TiffTag.Short(257, 2)], [new byte[4]]);
        Assert.True(ImageHeader.TryRead(behind, out _));
        BinaryPrimitives.WriteUInt32LittleEndian(behind.AsSpan(8 + 2 + 8), (uint)behind.Length);
        Assert.False(ImageHeader.TryRead(behind, out _));
    }

    [Fact]
    public void BigTIFF_is_not_recognised()
    {
        byte[] tiff = TiffWriter.Write(true, [TiffTag.Short(256, 2), TiffTag.Short(257, 2)], [new byte[4]]);
        BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(2), 43);

        Assert.False(ImageHeader.TryRead(tiff, out ImageHeader header));
        Assert.Equal(ImageCodec.Unknown, header.Codec);
    }

    /// <summary>
    /// FS-12 §11.2's property over all three decoders: whatever each accepts was measurable first,
    /// at the bounds it then allocates for — the fixture's parts and a spread of shapes each.
    /// </summary>
    [Fact]
    public void Every_raster_a_decoder_accepts_was_measured_by_the_header_at_the_same_bounds()
    {
        foreach ((string name, byte[] bytes) in Rasters())
        {
            Assert.True(ImageHeader.TryRead(bytes, out ImageHeader header), name);

            DecodedImage decoded = header.Codec switch
            {
                ImageCodec.Bmp => BmpDecoder.Decode(bytes, SixtyFourMegapixels),
                ImageCodec.Gif => GifDecoder.Decode(bytes, SixtyFourMegapixels).Image,
                ImageCodec.Tiff => TiffDecoder.Decode(bytes, SixtyFourMegapixels).Image,
                _ => throw new InvalidOperationException($"{name} read as {header.Codec}"),
            };

            Assert.Equal((decoded.Width, decoded.Height), (header.Width, header.Height));
        }
    }

    [Fact]
    public void Every_truncation_and_every_flipped_byte_of_a_raster_is_answered_rather_than_thrown_on()
    {
        foreach ((string name, byte[] complete) in Rasters())
        {
            for (int length = 0; length <= complete.Length; length++)
            {
                _ = ImageHeader.TryRead(complete.AsSpan(0, length), out _);
            }

            for (int at = 0; at < complete.Length; at++)
            {
                byte[] mutated = [.. complete];
                mutated[at] ^= 0xFF;
                _ = ImageHeader.TryRead(mutated, out _);
            }

            Assert.True(ImageHeader.TryRead(complete, out _), name);
        }
    }

    /// <summary>The three codecs' committed fixture parts, and one generated shape of each beside them.</summary>
    private static IEnumerable<(string Name, byte[] Bytes)> Rasters()
    {
        yield return ("fixture bmp", RasterParts.Bmp());
        yield return ("fixture gif", RasterParts.Gif());
        yield return ("fixture tiff", RasterParts.Tiff());
        yield return ("top-down V5 bmp", BmpWriter.Write(new BmpImage(13, 7, 32, BmpWriter.Rows(13, 7, 32, new uint[91], topDown: true), HeaderSize: 124, TopDown: true)));
        yield return ("framed gif", GifWriter.Write(new GifImage(11, 6, 3, 2, [0, 1, 0, 1, 0, 1], GlobalTable: GifWriter.Table(0xFF0000, 0x00FF00), Left: 4, Top: 2)));
        yield return ("big-endian tiff", TiffWriter.Write(false, [TiffTag.Long(256, 6), TiffTag.Long(257, 3), TiffTag.Short(258, 8), TiffTag.Short(262, 1)], [new byte[18]]));
    }

    /// <summary>Holds a transcode-format header to its bounds and to nothing else.</summary>
    private static void AssertBounds(ImageHeader header, ImageCodec codec, int width, int height)
    {
        Assert.Equal(codec, header.Codec);
        Assert.Equal(width, header.Width);
        Assert.Equal(height, header.Height);

        // Everything else at its default: these three are read for the guard's bounds alone.
        Assert.Equal(
            default(ImageHeader) with { Codec = codec, Width = width, Height = height },
            header);
    }
}
