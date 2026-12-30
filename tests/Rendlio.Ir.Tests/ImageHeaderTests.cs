using System.Buffers.Binary;

namespace Rendlio.Ir.Tests;

/// <summary>
/// <see cref="ImageHeader.TryRead"/> over the two codecs the IR admits: what a well-formed header
/// reports, what a malformed one does instead, and the FS-12 §11.2 property the whole type exists
/// for — the dimensions of an image arrive without decoding it. The three rasters FS-01 §2.1
/// transcodes are <see cref="RasterHeaderTests"/>'.
/// </summary>
public class ImageHeaderTests
{
    [Theory]
    [InlineData(0, 1)]
    [InlineData(0, 2)]
    [InlineData(0, 4)]
    [InlineData(0, 8)]
    [InlineData(0, 16)]
    [InlineData(2, 8)]
    [InlineData(2, 16)]
    [InlineData(3, 1)]
    [InlineData(3, 2)]
    [InlineData(3, 4)]
    [InlineData(3, 8)]
    [InlineData(4, 8)]
    [InlineData(4, 16)]
    [InlineData(6, 8)]
    [InlineData(6, 16)]
    public void A_PNG_header_reports_what_IHDR_says(int colorType, int bitDepth)
    {
        byte[] png = Png(width: 37, height: 11, bitDepth, colorType);

        Assert.True(ImageHeader.TryRead(png, out ImageHeader header));
        Assert.Equal(ImageCodec.Png, header.Codec);
        Assert.Equal(37, header.Width);
        Assert.Equal(11, header.Height);
        Assert.Equal(bitDepth, header.BitDepth);
        Assert.Equal(colorType, header.PngColorType);
        Assert.Equal(colorType is 4 or 6, header.HasAlpha);
        Assert.False(header.Interlaced);
        Assert.Equal(JpegProcess.None, header.JpegProcess);
        Assert.Equal(0, header.JpegPrecision);
        Assert.Null(header.JpegAdobeApp14);
        Assert.Null(header.JpegExifOrientation);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(2, 3)]
    [InlineData(3, 1)]
    [InlineData(4, 2)]
    [InlineData(6, 4)]
    public void A_PNG_header_reports_the_samples_per_pixel_its_colour_type_implies(int colorType, int components)
    {
        // An indexed image's one sample is the palette index, which is the count that matters to a
        // caller sizing a scanline — not the three bytes the entry behind it holds.
        Assert.True(ImageHeader.TryRead(Png(4, 4, 8, colorType), out ImageHeader header));

        Assert.Equal(components, header.Components);
    }

    [Fact]
    public void An_interlaced_PNG_says_so()
    {
        Assert.True(ImageHeader.TryRead(Png(4, 4, 8, 2, interlace: 1), out ImageHeader header));

        Assert.True(header.Interlaced);
    }

    [Fact]
    public void A_transparency_chunk_makes_an_opaque_colour_type_report_alpha()
    {
        byte[] withTrns = WithChunks(Png(4, 4, 8, 2), PngWriter.Chunk("tRNS", [0, 1, 0, 2, 0, 3]));

        Assert.True(ImageHeader.TryRead(withTrns, out ImageHeader header));
        Assert.True(header.HasAlpha);
        Assert.Equal(3, header.Components);
    }

    [Fact]
    public void The_colour_chunks_are_reported_as_present_and_never_applied()
    {
        byte[] png = WithChunks(
            Png(4, 4, 8, 2),
            PngWriter.Chunk("gAMA", [0x00, 0x00, 0xB1, 0x8F]),
            PngWriter.Chunk("sRGB", [0]),
            PngWriter.Chunk("iCCP", [0x69, 0x63, 0x63, 0x00, 0x00]));

        Assert.True(ImageHeader.TryRead(png, out ImageHeader header));

        // 45455 is the raw gAMA value for 1/2.2 — reported as the file spells it, not divided.
        Assert.Equal(45455u, header.PngGamma);
        Assert.True(header.PngHasSrgbChunk);
        Assert.True(header.PngHasIccp);
    }

    [Fact]
    public void A_PNG_without_the_colour_chunks_reports_their_absence()
    {
        Assert.True(ImageHeader.TryRead(Png(4, 4, 8, 2), out ImageHeader header));

        Assert.Null(header.PngGamma);
        Assert.False(header.PngHasSrgbChunk);
        Assert.False(header.PngHasIccp);
    }

    [Fact]
    public void A_gAMA_chunk_of_the_wrong_length_is_not_reported_as_a_gamma()
    {
        byte[] png = WithChunks(Png(4, 4, 8, 2), PngWriter.Chunk("gAMA", [0x00, 0x01]));

        Assert.True(ImageHeader.TryRead(png, out ImageHeader header));

        Assert.Null(header.PngGamma);
    }

    [Theory]
    [InlineData(0, 0, 8, 2)]
    [InlineData(4, 0, 8, 2)]
    [InlineData(4, 4, 1, 2)]
    [InlineData(4, 4, 3, 0)]
    [InlineData(4, 4, 8, 5)]
    public void A_PNG_header_the_format_does_not_define_is_refused(int width, int height, int bitDepth, int colorType)
    {
        Assert.False(ImageHeader.TryRead(Png(width, height, bitDepth, colorType), out ImageHeader header));

        Assert.True(header == default);
    }

    [Fact]
    public void An_interlace_method_the_format_does_not_define_is_refused()
    {
        Assert.False(ImageHeader.TryRead(Png(4, 4, 8, 2, interlace: 2), out _));
    }

    [Fact]
    public void A_PNG_signature_with_no_IHDR_behind_it_is_refused()
    {
        Assert.False(ImageHeader.TryRead(PngWriter.Signature, out _));
    }

    [Fact]
    public void A_PNG_whose_first_chunk_is_not_IHDR_is_refused()
    {
        byte[] png = [.. PngWriter.Signature, .. PngWriter.Chunk("sRGB", [0]), .. Ihdr(4, 4, 8, 2, 0)];

        Assert.False(ImageHeader.TryRead(png, out _));
    }

    [Fact]
    public void A_PNG_truncated_after_IHDR_still_reports_its_dimensions()
    {
        // The property FS-12 §11.2's guard is buying: the cap has to be applied to a file that may
        // not decode at all, so the read of IHDR does not depend on anything behind it.
        byte[] png = [.. PngWriter.Signature, .. Ihdr(4096, 4096, 8, 2, 0)];

        Assert.True(ImageHeader.TryRead(png, out ImageHeader header));

        Assert.Equal(4096, header.Width);
        Assert.Equal(4096, header.Height);
    }

    [Fact]
    public void Every_truncation_of_a_real_PNG_is_answered_rather_than_thrown_on()
    {
        byte[] complete = WithChunks(Png(6, 5, 8, 2), PngWriter.Chunk("tRNS", [0, 1, 0, 2, 0, 3]));

        for (int length = 0; length <= complete.Length; length++)
        {
            // Nothing is asserted about the verdict — a prefix that still carries IHDR is a true
            // read and one that does not is a false one. What is asserted is that there is a
            // verdict at all, for every prefix, which is the "never throws" half of the contract.
            _ = ImageHeader.TryRead(complete.AsSpan(0, length), out _);
        }

        Assert.True(ImageHeader.TryRead(complete, out _));
    }

    [Fact]
    public void Flipping_any_byte_of_a_real_PNG_is_answered_rather_than_thrown_on()
    {
        byte[] complete = WithChunks(Png(6, 5, 8, 2), PngWriter.Chunk("gAMA", [0, 1, 0x86, 0xA0]));

        for (int at = 0; at < complete.Length; at++)
        {
            byte[] mutated = [.. complete];
            mutated[at] ^= 0xFF;
            _ = ImageHeader.TryRead(mutated, out _);
        }
    }

    [Theory]
    [InlineData(JpegBuilder.Sof0, JpegProcess.Baseline)]
    [InlineData(JpegBuilder.Sof1, JpegProcess.Extended)]
    [InlineData(JpegBuilder.Sof2, JpegProcess.Progressive)]
    [InlineData(JpegBuilder.Sof3, JpegProcess.Lossless)]
    [InlineData(JpegBuilder.Sof9, JpegProcess.Arithmetic)]
    [InlineData(JpegBuilder.Sof5, JpegProcess.Other)]
    public void A_frame_marker_names_the_process_it_selects(byte marker, JpegProcess expected)
    {
        byte[] jpeg = JpegBuilder.File(JpegBuilder.Frame(marker, width: 640, height: 480, components: 3));

        Assert.True(ImageHeader.TryRead(jpeg, out ImageHeader header));

        Assert.Equal(ImageCodec.Jpeg, header.Codec);
        Assert.Equal(expected, header.JpegProcess);
        Assert.Equal(640, header.Width);
        Assert.Equal(480, header.Height);
        Assert.Equal(3, header.Components);
        Assert.Equal(8, header.BitDepth);
        Assert.Equal(8, header.JpegPrecision);
        Assert.False(header.HasAlpha);
        Assert.False(header.Interlaced);
        Assert.Equal(0, header.PngColorType);
        Assert.Null(header.PngGamma);
    }

    [Fact]
    public void A_baseline_JPEG_behind_a_JFIF_segment_and_a_comment_still_reads()
    {
        byte[] jpeg = JpegBuilder.File(
            JpegBuilder.Segment(JpegBuilder.App0, [0x4A, 0x46, 0x49, 0x46, 0x00, 0x01, 0x02, 0x00, 0x00, 0x01, 0x00, 0x01, 0x00, 0x00]),
            JpegBuilder.Segment(JpegBuilder.Com, "a comment"u8),
            JpegBuilder.Segment(JpegBuilder.Dht, new byte[20]),
            JpegBuilder.Frame(JpegBuilder.Sof0, 16, 9, 3),
            JpegBuilder.Segment(JpegBuilder.Sos, [0x03, 0x01, 0x00, 0x02, 0x11, 0x03, 0x11, 0x00, 0x3F, 0x00]));

        Assert.True(ImageHeader.TryRead(jpeg, out ImageHeader header));

        Assert.Equal(JpegProcess.Baseline, header.JpegProcess);
        Assert.Equal(16, header.Width);
        Assert.Equal(9, header.Height);
    }

    [Fact]
    public void A_CMYK_JPEG_reports_four_components_and_the_Adobe_transform()
    {
        // FS-07 §6 row 2's case: four components and an APP14 whose transform is 2 (YCCK). The
        // ambiguity that row calls out is read off exactly these two fields.
        byte[] jpeg = JpegBuilder.File(
            JpegBuilder.Adobe(transform: 2),
            JpegBuilder.Frame(JpegBuilder.Sof0, 100, 50, components: 4));

        Assert.True(ImageHeader.TryRead(jpeg, out ImageHeader header));

        Assert.Equal(4, header.Components);
        Assert.Equal(2, header.JpegAdobeApp14);
    }

    [Theory]
    [InlineData((byte)0)]
    [InlineData((byte)1)]
    [InlineData((byte)2)]
    public void Every_Adobe_transform_flag_is_reported_as_written(byte transform)
    {
        byte[] jpeg = JpegBuilder.File(JpegBuilder.Adobe(transform), JpegBuilder.Frame(JpegBuilder.Sof0, 8, 8, 3));

        Assert.True(ImageHeader.TryRead(jpeg, out ImageHeader header));

        Assert.Equal((int)transform, header.JpegAdobeApp14);
    }

    [Fact]
    public void An_APP14_that_is_not_Adobes_is_not_read_as_one()
    {
        byte[] jpeg = JpegBuilder.File(
            JpegBuilder.Segment(JpegBuilder.App14, "SomebodyElse"u8),
            JpegBuilder.Frame(JpegBuilder.Sof0, 8, 8, 3));

        Assert.True(ImageHeader.TryRead(jpeg, out ImageHeader header));

        Assert.Null(header.JpegAdobeApp14);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_Exif_orientation_is_read_in_whichever_byte_order_the_TIFF_header_declares(bool littleEndian)
    {
        byte[] jpeg = JpegBuilder.File(
            JpegBuilder.Exif(orientation: 6, littleEndian),
            JpegBuilder.Frame(JpegBuilder.Sof0, 8, 8, 3));

        Assert.True(ImageHeader.TryRead(jpeg, out ImageHeader header));

        Assert.Equal(6, header.JpegExifOrientation);
    }

    [Theory]
    [InlineData(4, 1)]
    [InlineData(3, 2)]
    public void An_orientation_tag_of_a_shape_Exif_does_not_define_is_not_read(int type, int count)
    {
        // A LONG, or a SHORT of count two, is a tag this reader declines to interpret rather than
        // one it guesses at: the value would sit behind an offset or span two entries.
        byte[] jpeg = JpegBuilder.File(
            JpegBuilder.Exif(orientation: 6, littleEndian: true, type, count),
            JpegBuilder.Frame(JpegBuilder.Sof0, 8, 8, 3));

        Assert.True(ImageHeader.TryRead(jpeg, out ImageHeader header));

        Assert.Null(header.JpegExifOrientation);
    }

    [Fact]
    public void An_APP1_that_is_not_Exif_is_not_read_as_one()
    {
        byte[] jpeg = JpegBuilder.File(
            JpegBuilder.Segment(JpegBuilder.App1, "http://ns.adobe.com/xap/1.0/"u8),
            JpegBuilder.Frame(JpegBuilder.Sof0, 8, 8, 3));

        Assert.True(ImageHeader.TryRead(jpeg, out ImageHeader header));

        Assert.Null(header.JpegExifOrientation);
    }

    [Fact]
    public void A_twelve_bit_frame_reports_its_precision()
    {
        byte[] jpeg = JpegBuilder.File(JpegBuilder.Frame(JpegBuilder.Sof1, 32, 32, 1, precision: 12));

        Assert.True(ImageHeader.TryRead(jpeg, out ImageHeader header));

        Assert.Equal(12, header.JpegPrecision);
        Assert.Equal(12, header.BitDepth);
        Assert.Equal(1, header.Components);
    }

    [Fact]
    public void A_JPEG_with_no_frame_header_at_all_is_refused()
    {
        byte[] jpeg = JpegBuilder.File(
            JpegBuilder.Segment(JpegBuilder.App0, [0x4A, 0x46, 0x49, 0x46, 0x00]),
            JpegBuilder.Segment(JpegBuilder.Com, "no frame here"u8));

        Assert.False(ImageHeader.TryRead(jpeg, out ImageHeader header));

        Assert.True(header == default);
    }

    [Fact]
    public void A_bare_SOI_is_refused()
    {
        Assert.False(ImageHeader.TryRead([0xFF, 0xD8], out _));
    }

    [Fact]
    public void A_stuffed_byte_where_a_marker_should_stand_ends_the_walk()
    {
        // Behind FF 00 stands no length, so what follows is not skipped by one. This file read as 13 x 7
        // here while the decoder, which steps over the two bytes, found the 32 x 32 picture in front of it.
        byte[] jpeg = JpegPayloads.TwoSizes(
            JpegPayloads.Case("baseline-420-colour.jpg"),
            JpegPayloads.Case("baseline-420-odd-size.jpg"));

        Assert.False(ImageHeader.TryRead(jpeg, out _));
        Assert.Equal((32, 32), JpegDecoder.Verify(jpeg, 1_000_000L));
    }

    [Fact]
    public void The_first_frame_header_is_the_one_that_is_reported()
    {
        byte[] jpeg = JpegBuilder.File(
            JpegBuilder.Frame(JpegBuilder.Sof0, 100, 50, 3),
            JpegBuilder.Frame(JpegBuilder.Sof0, 999, 999, 3));

        Assert.True(ImageHeader.TryRead(jpeg, out ImageHeader header));

        Assert.Equal(100, header.Width);
        Assert.Equal(50, header.Height);
    }

    [Theory]
    [InlineData(999, 50, 3, 8)]
    [InlineData(100, 999, 3, 8)]
    [InlineData(100, 50, 1, 8)]
    [InlineData(100, 50, 3, 12)]
    public void A_second_frame_header_that_disagrees_with_the_first_is_flagged(
        int width,
        int height,
        int components,
        int precision)
    {
        // The first frame's numbers still stand — a reader has to report something and the first is
        // what every decoder acts on — but the process becomes Other, so a caller can tell this
        // stream from one whose frames agree.
        byte[] jpeg = JpegBuilder.File(
            JpegBuilder.Frame(JpegBuilder.Sof0, 100, 50, 3),
            JpegBuilder.Frame(JpegBuilder.Sof0, width, height, components, precision));

        Assert.True(ImageHeader.TryRead(jpeg, out ImageHeader header));

        Assert.Equal(100, header.Width);
        Assert.Equal(50, header.Height);
        Assert.Equal(JpegProcess.Other, header.JpegProcess);
    }

    [Fact]
    public void A_second_frame_header_with_a_different_process_is_flagged_as_well()
    {
        byte[] jpeg = JpegBuilder.File(
            JpegBuilder.Frame(JpegBuilder.Sof0, 100, 50, 3),
            JpegBuilder.Frame(JpegBuilder.Sof2, 100, 50, 3));

        Assert.True(ImageHeader.TryRead(jpeg, out ImageHeader header));

        Assert.Equal(JpegProcess.Other, header.JpegProcess);
    }

    [Fact]
    public void A_second_frame_header_that_agrees_with_the_first_leaves_the_process_alone()
    {
        byte[] jpeg = JpegBuilder.File(
            JpegBuilder.Frame(JpegBuilder.Sof0, 100, 50, 3),
            JpegBuilder.Frame(JpegBuilder.Sof0, 100, 50, 3));

        Assert.True(ImageHeader.TryRead(jpeg, out ImageHeader header));

        Assert.Equal(JpegProcess.Baseline, header.JpegProcess);
    }

    [Fact]
    public void A_frame_header_past_the_first_scan_is_not_looked_for()
    {
        // The walk stops at SOS rather than reading entropy-coded data, so a hierarchical stream's
        // later frames are out of reach by construction. Stated as a test because it is the bound
        // on the "second SOFn" rule above, not an omission.
        byte[] jpeg = JpegBuilder.File(
            JpegBuilder.Frame(JpegBuilder.Sof0, 100, 50, 3),
            JpegBuilder.Segment(JpegBuilder.Sos, [0x01, 0x01, 0x00, 0x00, 0x3F, 0x00]),
            JpegBuilder.Frame(JpegBuilder.Sof0, 999, 999, 1));

        Assert.True(ImageHeader.TryRead(jpeg, out ImageHeader header));

        Assert.Equal(100, header.Width);
        Assert.Equal(JpegProcess.Baseline, header.JpegProcess);
    }

    [Theory]
    [InlineData(0, 50)]
    [InlineData(100, 0)]
    public void A_frame_header_with_a_zero_dimension_is_refused(int width, int height)
    {
        // Y = 0 is ITU-T T.81's DNL case, whose real height arrives after the entropy-coded data
        // this walk never enters — so there is no number for FS-12 §11.2's guard to multiply.
        byte[] jpeg = JpegBuilder.File(JpegBuilder.Frame(JpegBuilder.Sof0, width, height, 3));

        Assert.False(ImageHeader.TryRead(jpeg, out _));
    }

    [Fact]
    public void A_frame_header_shorter_than_its_component_specifications_is_refused()
    {
        // Nf says three components and the segment carries one: the length and the count disagree.
        byte[] jpeg = JpegBuilder.File(
            JpegBuilder.Segment(JpegBuilder.Sof0, [8, 0, 50, 0, 100, 3, 0x01, 0x11, 0x00]));

        Assert.False(ImageHeader.TryRead(jpeg, out _));
    }

    [Fact]
    public void Every_truncation_of_a_real_JPEG_is_answered_rather_than_thrown_on()
    {
        byte[] complete = JpegBuilder.File(
            JpegBuilder.Adobe(1),
            JpegBuilder.Exif(6),
            JpegBuilder.Frame(JpegBuilder.Sof0, 64, 48, 3),
            JpegBuilder.Segment(JpegBuilder.Sos, [0x01, 0x01, 0x00, 0x00, 0x3F, 0x00]));

        for (int length = 0; length <= complete.Length; length++)
        {
            _ = ImageHeader.TryRead(complete.AsSpan(0, length), out _);
        }

        Assert.True(ImageHeader.TryRead(complete, out _));
    }

    [Fact]
    public void Flipping_any_byte_of_a_real_JPEG_is_answered_rather_than_thrown_on()
    {
        byte[] complete = JpegBuilder.File(
            JpegBuilder.Adobe(1),
            JpegBuilder.Exif(6),
            JpegBuilder.Frame(JpegBuilder.Sof0, 64, 48, 3));

        for (int at = 0; at < complete.Length; at++)
        {
            byte[] mutated = [.. complete];
            mutated[at] ^= 0xFF;
            _ = ImageHeader.TryRead(mutated, out _);
        }
    }

    [Theory]
    [InlineData(new byte[] { })]
    [InlineData(new byte[] { 0xFF })]
    [InlineData(new byte[] { 0x89, 0x50 })]
    [InlineData(new byte[] { 0x42, 0x4D, 0x36, 0x00 })]
    [InlineData(new byte[] { 0x47, 0x49, 0x46, 0x38, 0x39, 0x61 })]
    public void Bytes_that_carry_no_header_are_refused(byte[] bytes)
    {
        // A BMP's and a GIF's opening bytes with nothing behind them among them: since RE-1253 the
        // reader recognises both, for FS-01 §2.1's transcode (RasterHeaderTests), and a signature
        // alone is not a header any more than a bare PNG signature is.
        Assert.False(ImageHeader.TryRead(bytes, out ImageHeader header));

        Assert.Equal(ImageCodec.Unknown, header.Codec);
    }

    /// <summary>A PNG carrying only a signature, an <c>IHDR</c> and an <c>IEND</c>.</summary>
    /// <param name="width">Declared width.</param>
    /// <param name="height">Declared height.</param>
    /// <param name="bitDepth">Declared bit depth.</param>
    /// <param name="colorType">Declared colour type.</param>
    /// <param name="interlace">Declared interlace method.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Png(int width, int height, int bitDepth, int colorType, int interlace = 0) =>
    [
        .. PngWriter.Signature,
        .. Ihdr(width, height, bitDepth, colorType, interlace),
        .. PngWriter.Chunk("IEND", []),
    ];

    /// <summary>Splices chunks in between <c>IHDR</c> and whatever follows it.</summary>
    /// <param name="png">A file built by <see cref="Png"/>.</param>
    /// <param name="chunks">The chunks to insert.</param>
    /// <returns>The new file.</returns>
    private static byte[] WithChunks(byte[] png, params byte[][] chunks)
    {
        int at = PngWriter.Signature.Length + 12 + 13;
        List<byte> spliced = [.. png[..at]];
        foreach (byte[] chunk in chunks)
        {
            spliced.AddRange(chunk);
        }

        spliced.AddRange(png[at..]);
        return [.. spliced];
    }

    /// <summary>An <c>IHDR</c> chunk with the fields a case wants.</summary>
    /// <param name="width">Declared width.</param>
    /// <param name="height">Declared height.</param>
    /// <param name="bitDepth">Declared bit depth.</param>
    /// <param name="colorType">Declared colour type.</param>
    /// <param name="interlace">Declared interlace method.</param>
    /// <returns>The whole chunk.</returns>
    private static byte[] Ihdr(int width, int height, int bitDepth, int colorType, int interlace)
    {
        byte[] payload = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(payload.AsSpan(0, 4), width);
        BinaryPrimitives.WriteInt32BigEndian(payload.AsSpan(4, 4), height);
        payload[8] = (byte)bitDepth;
        payload[9] = (byte)colorType;
        payload[12] = (byte)interlace;
        return PngWriter.Chunk("IHDR", payload);
    }
}
