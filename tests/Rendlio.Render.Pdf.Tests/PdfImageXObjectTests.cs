using System.Security.Cryptography;
using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// FS-07 §6's table branch by branch — every row it can take and every way a payload can fall off
/// it, over payloads built for the branch rather than for a page.
/// </summary>
/// <remarks>
/// <para>
/// The two committed fixtures assert §6 end to end over documents a person can look at; those are
/// the rows that draw. This is where the arms a picture would never show are held: the JPEG frames
/// row 1 declines, the codec a payload lies about, the PNG and the JPEG scan a decoder refuses.
/// Every one of them is a documented fallback (FS-00 §10), so what is asserted throughout is that
/// nothing throws and that the cause is named.
/// </para>
/// <para>
/// <b>Nothing here builds a PDF.</b> <see cref="PdfImageXObject"/> names no PdfSharp type on
/// purpose, so §6's whole decision is assertable over bytes — which is what keeps the rows pinned
/// independently of the object layer that carries them.
/// </para>
/// </remarks>
public class PdfImageXObjectTests
{
    /// <summary>The frames FS-07 §6 row 1 admits: 8-bit, one or three components, and three processes.</summary>
    public static TheoryData<byte, byte, string> PassthroughFrames => new()
    {
        { 0xC0, 1, "DeviceGray" },
        { 0xC0, 3, "DeviceRGB" },
        { 0xC1, 1, "DeviceGray" },
        { 0xC1, 3, "DeviceRGB" },
        { 0xC2, 1, "DeviceGray" },
        { 0xC2, 3, "DeviceRGB" },
    };

    /// <summary>The same six frames as (marker, components), for the arm that refuses their scans.</summary>
    public static TheoryData<byte, byte> RowOneFrames => new()
    {
        { 0xC0, 1 },
        { 0xC0, 3 },
        { 0xC1, 1 },
        { 0xC1, 3 },
        { 0xC2, 1 },
        { 0xC2, 3 },
    };

    /// <summary>The frames row 1 declines and row 2 would have to decode, with the cause each is.</summary>
    public static TheoryData<byte, byte, byte, PdfImageFallback> DeclinedFrames => new()
    {
        { 0xC0, 8, 2, PdfImageFallback.JpegComponents },
        { 0xC0, 8, 5, PdfImageFallback.JpegComponents },
        { 0xC1, 12, 3, PdfImageFallback.JpegPrecision },
        { 0xC3, 8, 3, PdfImageFallback.JpegProcess },
        { 0xC9, 8, 3, PdfImageFallback.JpegProcess },
        { 0xCA, 8, 3, PdfImageFallback.JpegProcess },
        { 0xC5, 8, 3, PdfImageFallback.JpegProcess },
    };

    [Theory]
    [MemberData(nameof(PassthroughFrames))]
    public void Row_1_passes_a_frame_DCTDecode_admits_through_verbatim(byte sofMarker, byte components, string colourSpace)
    {
        // §6 row 1, and the reading §6 states rather than leaves to an implementer: SOF2 is row 1
        // and not row 2, because ISO 32000-1 §7.4.8 makes DCTDecode's input "a JPEG baseline or
        // progressive DCT" stream. A build that had keyed row 1 on "baseline" alone would recompress
        // — or here, decline — every progressive photograph in a workbook. The payload is a whole
        // JPEG and not a header, because row 1 copies only what JpegDecoder reads (RE-1880).
        byte[] payload = SyntheticImages.DecodableJpeg(sofMarker, components, width: 40, height: 24);
        var decided = PdfImageXObject.For(Image(0, "jpeg", payload), PinnedFlate.Instance);

        Assert.True(decided.Drawn);
        Assert.Equal(PdfImageFallback.None, decided.Fallback);
        Assert.Equal("DCTDecode", decided.Filter);
        Assert.Equal(colourSpace, decided.ColourSpace);
        Assert.Equal(40, decided.WidthPx);
        Assert.Equal(24, decided.HeightPx);
        Assert.Null(decided.SoftMask);
        Assert.Null(decided.TranscodedFrom);

        // "Copied verbatim — no recompression", as identity rather than as equality: a build that
        // round-tripped the bytes through anything would produce an equal array and fail this.
        Assert.Same(payload, decided.Data);
    }

    [Theory]
    [MemberData(nameof(RowOneFrames))]
    public void A_frame_row_1_admits_over_a_scan_the_decoder_refuses_is_not_drawn(byte sofMarker, byte components)
    {
        // RE-1880. Row 1 used to decide a JPEG from its SOFn alone, so a header that parsed over a
        // scan nothing could read went into the file verbatim — a DCTDecode stream a viewer refuses
        // or paints wrong, reported as drawn, while §11's raster refused the same bytes with W7005.
        // Row 1 now decodes before it copies. The payload is the plainest one the decoder refuses:
        // every frame field row 1 asks about is one it admits, and no coded block follows the scan
        // header — so the header-level arms all pass and only the decode can say no.
        byte[] payload = SyntheticImages.Jpeg(sofMarker, precision: 8, components);

        Assert.True(ImageHeader.TryRead(payload, out ImageHeader header));
        Assert.Equal((int)components, header.Components);
        Assert.Throws<InvalidDataException>(() => JpegDecoder.Decode(payload, PdfImageXObject.MaxPixels));

        var decided = PdfImageXObject.For(Image(0, "jpeg", payload), PinnedFlate.Instance);

        Assert.False(decided.Drawn);
        Assert.Equal(PdfImageFallback.Undecodable, decided.Fallback);
        Assert.Empty(decided.Data);
        Assert.Equal(string.Empty, decided.Filter);
        Assert.NotEmpty(PdfWarnings.ImageNotDrawnReasons(decided.Fallback));
    }

    [Fact]
    public void A_sampling_factor_the_decoder_does_not_implement_is_not_drawn_on_row_1()
    {
        // The price §6 states for reading row 1 first, held rather than only written down: T.81
        // admits sampling factors up to 4 and DCTDecode carries them, and JpegDecoder implements 1
        // and 2. A 4:1:1 frame — luma sampled 4 × 1 — was copied into the file before RE-1880 and
        // is refused now, here as on §11's raster; FS-07 OPEN-26 owns whether to implement it.
        byte[] payload = SyntheticImages.DecodableJpeg(0xC0, components: 3, width: 32, height: 8);
        int frame = payload.AsSpan().IndexOf([(byte)0xFF, (byte)0xC0]);
        Assert.Equal((byte)0x11, payload[frame + 11]);
        payload[frame + 11] = 0x41;

        Assert.True(ImageHeader.TryRead(payload, out ImageHeader header));
        Assert.Equal((3, JpegProcess.Baseline, 8), (header.Components, header.JpegProcess, header.JpegPrecision));
        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => JpegDecoder.Decode(payload, PdfImageXObject.MaxPixels));
        Assert.Contains("sampling factors 4x1", refusal.Message, StringComparison.Ordinal);

        Assert.Equal(
            PdfImageFallback.Undecodable,
            PdfImageXObject.For(Image(0, "jpeg", payload), PinnedFlate.Instance).Fallback);
    }

    [Theory]
    [MemberData(nameof(DeclinedFrames))]
    public void A_frame_row_1_declines_takes_section_6s_fallback_and_names_its_cause(
        byte sofMarker,
        byte precision,
        byte components,
        PdfImageFallback expected)
    {
        // What NEITHER row of §6's table reaches, now that RE-1249's decoder made row 2 reachable:
        // a component count no colour model this FS names explains (two, and five or more), a
        // precision DCTDecode cannot carry and this build does not decode, and the coding processes
        // DCTDecode does not admit — lossless (SOF3), arithmetic (SOF9, SOF10) and the differential
        // Huffman frames (SOF5), which ImageHeader reports as Other. Four components is no longer
        // here: it is row 2, and Row_2_decodes_a_four_component_frame_to_deflated_RGB is where it
        // went. None throws: FS-00 §10 makes all of them content.
        var decided = PdfImageXObject.For(
            Image(0, "jpeg", SyntheticImages.Jpeg(sofMarker, precision, components)),
            PinnedFlate.Instance);

        Assert.False(decided.Drawn);
        Assert.Equal(expected, decided.Fallback);
        Assert.Empty(decided.Data);
        Assert.Equal(0, decided.WidthPx);
        Assert.NotEmpty(PdfWarnings.ImageNotDrawnReasons(decided.Fallback));
    }

    [Fact]
    public void Row_2_decodes_a_four_component_frame_to_deflated_RGB()
    {
        // FS-07 §6 row 2 as a unit, over the fixture's own hand-assembled CMYK payload: four
        // components, an Adobe APP14 with transform 0, every coefficient zero. The entry is
        // /DeviceRGB FlateDecode rather than a DCTDecode passthrough, it carries W7003's two
        // tokens, and its samples are the decoder's. 64 is the row's arithmetic with OPEN-23's
        // inversion in force — (128 x 128 + 127) / 255 — and separates it from the two readings it
        // is not: 191 without the inversion, 128 without the K multiply.
        byte[] payload = PdfEmission.Input("PDF/image-jpeg-passthrough").Images[1].Bytes;
        var decided = PdfImageXObject.For(Image(4, "jpeg", payload), PinnedFlate.Instance);

        Assert.True(decided.Drawn);
        Assert.Equal(PdfImageFallback.None, decided.Fallback);
        Assert.Equal("FlateDecode", decided.Filter);
        Assert.Equal("DeviceRGB", decided.ColourSpace);
        Assert.Equal(8, decided.WidthPx);
        Assert.Equal(8, decided.HeightPx);
        Assert.Null(decided.SoftMask);
        Assert.Equal(PdfImageXObject.JpegCmyk, decided.TranscodedFrom);
        Assert.Equal(PdfImageXObject.Rgb, decided.TranscodedTo);

        DecodedImage decoded = JpegDecoder.Decode(payload, PdfImageXObject.MaxPixels);
        Assert.All(decoded.Rgb, sample => Assert.Equal(64, sample));
        Assert.Equal(decoded.Rgb, PdfStreams.Inflate(decided.Data));
    }

    [Fact]
    public void A_four_component_frame_the_decoder_refuses_takes_the_fallback_rather_than_throwing()
    {
        // Row 2's own failure mode, and the reason PdfImageFallback.Undecodable is no longer the
        // PNG route's alone: a frame header the emitter admits over entropy data the decoder cannot
        // read. FS-00 §10 makes that content, so it is a report entry and not an exception — the
        // synthetic payload is a header and a scan with no coded blocks behind it, which is exactly
        // the shape a truncated workbook media part has.
        byte[] headerOnly = SyntheticImages.Jpeg(0xC0, precision: 8, components: 4);
        var decided = PdfImageXObject.For(Image(5, "jpeg", headerOnly), PinnedFlate.Instance);

        Assert.False(decided.Drawn);
        Assert.Equal(PdfImageFallback.Undecodable, decided.Fallback);
        Assert.Empty(decided.Data);
        Assert.NotEmpty(PdfWarnings.ImageNotDrawnReasons(decided.Fallback));
    }

    [Fact]
    public void A_payload_with_no_readable_header_takes_the_fallback_including_the_empty_one()
    {
        // FS-12 §2's threat model puts these bytes inside an attacker's workbook, so "not an image"
        // is an ordinary input rather than an engine defect. The empty payload is the same branch
        // and needs no test of its own — there is no header in nothing.
        foreach (byte[] payload in new byte[][] { [], [0x00], [0x89, 0x50, 0x4E, 0x47], "not an image"u8.ToArray() })
        {
            var decided = PdfImageXObject.For(Image(0, "png", payload), PinnedFlate.Instance);

            Assert.Equal(PdfImageFallback.UnreadableHeader, decided.Fallback);
        }
    }

    [Fact]
    public void A_codec_token_that_is_not_the_codec_the_bytes_are_takes_the_fallback()
    {
        // §6's rows are keyed on what the payload IS, and IrValidator holds the token to jpeg or png
        // without reading a byte of the payload — so the two can disagree in a document it accepts.
        // Drawing either answer would be the guess CONTRIBUTING.md's first hard rule forbids.
        byte[] jpeg = SyntheticImages.DecodableJpeg(0xC0, components: 3);
        byte[] png = SyntheticImages.Png(2, 1, 8, 2, [0, 0, 0, 255, 255, 255]);

        Assert.Equal(
            PdfImageFallback.CodecDisagreesWithBytes,
            PdfImageXObject.For(Image(0, "png", jpeg), PinnedFlate.Instance).Fallback);

        Assert.Equal(
            PdfImageFallback.CodecDisagreesWithBytes,
            PdfImageXObject.For(Image(0, "jpeg", png), PinnedFlate.Instance).Fallback);

        // The control: the same two payloads under the token their bytes are.
        Assert.True(PdfImageXObject.For(Image(0, "jpeg", jpeg), PinnedFlate.Instance).Drawn);
        Assert.True(PdfImageXObject.For(Image(0, "png", png), PinnedFlate.Instance).Drawn);
    }

    [Theory]
    [InlineData("png", ImageCodec.Bmp)]
    [InlineData("png", ImageCodec.Gif)]
    [InlineData("png", ImageCodec.Tiff)]
    [InlineData("jpeg", ImageCodec.Bmp)]
    [InlineData("jpeg", ImageCodec.Gif)]
    [InlineData("jpeg", ImageCodec.Tiff)]
    public void A_raster_FS_01_transcodes_is_an_unreadable_header_under_either_token(string token, ImageCodec codec)
    {
        // RE-1253 taught ImageHeader.TryRead the BMP, GIF and TIFF headers FS-01 §2.1's guard has
        // to measure, so for these bytes the read now succeeds — asserted first, because it is what
        // lets this row fail. None of the three is a header §6's table has a row for, and the answer
        // they had while the reader refused them is the one they keep: UnreadableHeader, and not
        // CodecDisagreesWithBytes, whose sentence would claim the bytes were the other of the two
        // codecs a token can name.
        byte[] payload = Raster(codec);
        Assert.True(ImageHeader.TryRead(payload, out ImageHeader header));
        Assert.Equal(codec, header.Codec);

        var decided = PdfImageXObject.For(Image(0, token, payload), PinnedFlate.Instance);

        Assert.False(decided.Drawn);
        Assert.Equal(PdfImageFallback.UnreadableHeader, decided.Fallback);
        Assert.Empty(decided.Data);
        Assert.Equal(0, decided.WidthPx);
    }

    [Fact]
    public void A_PNG_the_decoder_refuses_takes_the_fallback_rather_than_throwing()
    {
        // PngDecoder.Decode throws InvalidDataException for content, which FS-00 §10 does not let
        // out of an emitter — so §6 catches it and reports. The payload is a well-formed header over
        // an IDAT that is not a zlib stream, which is what a truncated or tampered file looks like.
        byte[] valid = SyntheticImages.Png(2, 1, 8, 2, [0, 0, 0, 255, 255, 255]);
        byte[] corrupt =
        [
            .. valid.AsSpan(0, 8 + 25),
            .. SyntheticImages.Chunk("IDAT", [0x00, 0x01, 0x02, 0x03]),
            .. SyntheticImages.Chunk("IEND", []),
        ];

        Assert.True(ImageHeader.TryRead(corrupt, out ImageHeader header));
        Assert.Equal(2, header.Width);
        Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(corrupt, PdfImageXObject.MaxPixels));

        var decided = PdfImageXObject.For(Image(0, "png", corrupt), PinnedFlate.Instance);

        Assert.Equal(PdfImageFallback.Undecodable, decided.Fallback);
    }

    [Fact]
    public void A_greyscale_PNG_is_written_DeviceRGB_at_three_bytes_a_pixel()
    {
        // §6's stated reading (b): DecodedImage carries three bytes per pixel whatever the source
        // colour type was, so a greyscale PNG costs three times a DeviceGray stream and not one
        // sample differs. Asserted as the samples rather than as the colour-space name, because what
        // makes it faithful is that the grey is repeated across the three channels.
        byte[] payload = SyntheticImages.Png(4, 1, 8, 0, [0x00, 0x40, 0x80, 0xFF]);
        var decided = PdfImageXObject.For(Image(0, "png", payload), PinnedFlate.Instance);

        Assert.True(decided.Drawn);
        Assert.Equal("DeviceRGB", decided.ColourSpace);
        Assert.Equal("FlateDecode", decided.Filter);
        Assert.Null(decided.SoftMask);
        Assert.Null(decided.TranscodedFrom);

        Assert.Equal<byte>(
            [0x00, 0x00, 0x00, 0x40, 0x40, 0x40, 0x80, 0x80, 0x80, 0xFF, 0xFF, 0xFF],
            PdfStreams.Inflate(decided.Data));
    }

    [Fact]
    public void A_sub_8_bit_PNG_is_upscaled_and_is_not_a_transcode_to_report()
    {
        // §6 row 3 attaches W7003 to the 16-bit reduction and to nothing else, and §6 says why: PNG
        // 1.2 §13.12's upscaling is exact at 1, 2 and 4 bits — ×255, ×85, ×17 — so no value moves
        // and there is no deviation to record. A build that warned on every PNG would bury the one
        // warning that means something.
        byte[] payload = SyntheticImages.Png(8, 1, 1, 0, [0b1010_1010]);
        var decided = PdfImageXObject.For(Image(0, "png", payload), PinnedFlate.Instance);

        Assert.True(decided.Drawn);
        Assert.Null(decided.TranscodedFrom);
        Assert.Null(decided.TranscodedTo);
        Assert.Equal(
            [0xFF, 0xFF, 0xFF, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0x00, 0x00, 0x00],
            PdfStreams.Inflate(decided.Data).Take(12));
    }

    [Fact]
    public void A_16_bit_PNG_reports_the_transcode_the_row_names()
    {
        // The other half of the row above. The operand spelling is the one the compat report
        // carries, so it is pinned here as well as in the fixture that raises it.
        byte[] payload = SyntheticImages.Png(1, 1, 16, 2, [0x00, 0xFF, 0x12, 0x34, 0xFF, 0xFF]);
        var decided = PdfImageXObject.For(Image(0, "png", payload), PinnedFlate.Instance);

        Assert.True(decided.Drawn);
        Assert.Equal(PdfImageXObject.Png16, decided.TranscodedFrom);
        Assert.Equal(PdfImageXObject.Png8, decided.TranscodedTo);
        Assert.Equal("png16", decided.TranscodedFrom);
        Assert.Equal("png8", decided.TranscodedTo);
    }

    [Fact]
    public void An_image_bigger_than_the_backstop_is_not_decoded()
    {
        // FS-12 §11.2's guard runs in the parse stage and this is the backstop behind it: a display
        // list that reached the seam without passing that guard still cannot make the decoder
        // allocate without limit. The cap is asserted through PngDecoder directly, because building
        // a payload larger than the 100 MP default would cost the allocation the guard exists to
        // prevent — so what this holds is that the decoder refuses over a cap of one, that the cap
        // the decision hands it is FS-12 §11's default, and that this payload is under that default
        // and drawn. Routing a refusal to the fallback is not this test's claim but
        // A_PNG_the_decoder_refuses_takes_the_fallback_rather_than_throwing's, above.
        byte[] payload = SyntheticImages.Png(2, 1, 8, 2, [0, 0, 0, 255, 255, 255]);

        Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(payload, maxPixels: 1));
        Assert.Equal(100_000_000L, PdfImageXObject.MaxPixels);
        Assert.True(PdfImageXObject.For(Image(0, "png", payload), PinnedFlate.Instance).Drawn);
    }

    [Fact]
    public void The_resource_name_is_the_IR_id_and_nothing_else()
    {
        // FS-07 §4's `/Im<id>`: a function of the document alone, so the same image is /Im3 on every
        // page that draws it and a page's bytes do not depend on which images the pages before it
        // happened to use.
        byte[] payload = SyntheticImages.Jpeg(0xC0, precision: 8, components: 3);

        Assert.Equal("Im0", PdfImageXObject.For(Image(0, "jpeg", payload), PinnedFlate.Instance).ResourceName);
        Assert.Equal("Im3", PdfImageXObject.For(Image(3, "jpeg", payload), PinnedFlate.Instance).ResourceName);
        Assert.Equal("Im42", PdfImageXObject.For(Image(42, "jpeg", payload), PinnedFlate.Instance).ResourceName);
    }

    [Fact]
    public void The_decision_carries_the_outcome_the_report_reads()
    {
        // The seam between §6's table and FS-09's entries: PdfImageReport reads an outcome, not an
        // XObject, and this is what makes the two halves one decision rather than two readings.
        byte[] twelveBit = SyntheticImages.Jpeg(0xC1, precision: 12, components: 3);
        PdfImageOutcome outcome = PdfImageXObject.For(Image(7, "jpeg", twelveBit), PinnedFlate.Instance).Outcome;

        Assert.Equal(7, outcome.ImageId);
        Assert.Equal(PdfImageFallback.JpegPrecision, outcome.Fallback);
        Assert.False(outcome.Drawn);
        Assert.Null(outcome.TranscodedFrom);

        // And a default outcome claims nothing, which is what PdfImageFallback.None's value-zero
        // position buys.
        Assert.True(default(PdfImageOutcome).Drawn);
    }

    [Fact]
    public void Nothing_in_the_table_throws_for_content()
    {
        // FS-00 §10, as a sweep rather than as a claim per branch: every payload this suite uses,
        // plus a few shapes nothing else reaches, through the decision in one loop. The two
        // exceptions the method does declare are null arguments, which are engine defects.
        byte[][] payloads =
        [
            [],
            [0xFF],
            [0xFF, 0xD8],
            [0xFF, 0xD8, 0xFF, 0xD9],
            [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A],
            SyntheticImages.Jpeg(0xC0, 8, 0),
            SyntheticImages.Jpeg(0xCF, 16, 4),
            SyntheticImages.Png(1, 1, 8, 2, [1, 2, 3]),
        ];

        foreach (byte[] payload in payloads)
        {
            var decided = PdfImageXObject.For(Image(0, "png", payload), PinnedFlate.Instance);

            Assert.NotNull(decided.Data);
        }

        Assert.Throws<ArgumentNullException>(
            () => PdfImageXObject.For(null!, PinnedFlate.Instance));
        Assert.Throws<ArgumentNullException>(
            () => PdfImageXObject.For(Image(0, "png", []), null!));
    }

    /// <summary>An <c>images[]</c> entry over given bytes, with the digest FS-08 §3 requires.</summary>
    /// <param name="id">The id.</param>
    /// <param name="codec">The declared codec token.</param>
    /// <param name="payload">The encoded bytes.</param>
    /// <returns>The entry.</returns>
    /// <remarks>
    /// The digest is computed rather than invented so that every payload here is one
    /// <c>IrValidator</c> would accept — a fixture-shaped input, not a shortcut past FS-08 §7.
    /// </remarks>
    private static IrImage Image(int id, string codec, byte[] payload) => new(
        id,
        codec,
        Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant(),
        payload);

    /// <summary>
    /// A 2 × 2 header of one of the three rasters FS-01 §2.1 transcodes, written field by field: a
    /// BMP's file header and <c>BITMAPINFOHEADER</c> over its 24-bit rows, a GIF89a logical screen
    /// descriptor with a two-entry global table and the trailer, and a little-endian TIFF whose
    /// first IFD states <c>ImageWidth</c> and <c>ImageLength</c>.
    /// </summary>
    /// <param name="codec"><see cref="ImageCodec.Bmp"/>, <see cref="ImageCodec.Gif"/> or <see cref="ImageCodec.Tiff"/>.</param>
    /// <returns>The bytes.</returns>
    /// <remarks>
    /// Each carries exactly what <see cref="ImageHeader.TryRead"/> reads for that format — no
    /// decoder is ever handed one here, because the emitter refuses each before it would choose a
    /// decoder — and the test asserts the read rather than trusting this comment.
    /// </remarks>
    private static byte[] Raster(ImageCodec codec) => codec switch
    {
        ImageCodec.Bmp =>
        [
            0x42, 0x4D, 70, 0, 0, 0, 0, 0, 0, 0, 54, 0, 0, 0,
            40, 0, 0, 0, 2, 0, 0, 0, 2, 0, 0, 0, 1, 0, 24, 0, 0, 0, 0, 0, 16, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0xFF, 0, 0, 0xFF, 0, 0, 0, 0, 0, 0, 0xFF, 0, 0, 0xFF, 0, 0,
        ],
        ImageCodec.Gif =>
        [
            .. "GIF89a"u8, 2, 0, 2, 0, 0x80, 0, 0,
            0, 0, 0, 0xFF, 0xFF, 0xFF,
            0x3B,
        ],
        ImageCodec.Tiff =>
        [
            0x49, 0x49, 42, 0, 8, 0, 0, 0,
            2, 0,
            0x00, 0x01, 3, 0, 1, 0, 0, 0, 2, 0, 0, 0,
            0x01, 0x01, 3, 0, 1, 0, 0, 0, 2, 0, 0, 0,
            0, 0, 0, 0,
        ],
        _ => throw new ArgumentOutOfRangeException(nameof(codec), codec, "Not a transcode format."),
    };
}
