namespace Rendlio.Ir.Tests;

/// <summary>
/// The contract FS-12 §11.2 rests on but neither type states on its own: what
/// <see cref="ImageHeader.TryRead"/> measures is what <see cref="PngDecoder.Decode"/> — and, since
/// RE-1249 put a first-party decoder behind the other codec too, <see cref="JpegDecoder.Decode"/> —
/// then allocates for.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why this is a file of its own.</b> §11.2's guard multiplies the dimensions the header reader
/// returns and admits the image only when the product clears the cap; FS-07 §6's decoder then
/// allocates a raster from the dimensions <em>it</em> reads. Those are two readings of one
/// <c>IHDR</c>, in two files, and the walk that reaches it is duplicated — one private
/// <c>TryReadChunkHeader</c> per file — as is the field-by-field validation each side then runs
/// over the payload. Nothing in either of them fails if the copies drift — the decoder's own tests
/// would stay green while the guard measured one image and the decoder built another, which is the
/// shape a cap bypass has.
/// </para>
/// <para>
/// <b>One field pair is not duplicated, and the rows about it are not agreement rows.</b> The
/// colour-type/bit-depth table is single-sourced: <c>PngDecoder.ReadShape</c> calls
/// <c>ImageHeader.IsPngColorTypeAndDepth</c> rather than restating §11.2.2. So the four
/// <see cref="Malformed"/> rows naming a colour type or a bit depth cannot come apart across the
/// two sides — one predicate answers for both — and they are here as refusal rows. The axis this
/// file is load-bearing on is the walk and the per-side validation around that predicate.
/// </para>
/// <para>
/// <b>The implication runs one way and the assertions say so.</b> A header the reader accepts is
/// not a file that decodes — that is the point of a header-only read, and the truncation rows in
/// <c>PngDecoderHostileTests</c> depend on it. What must hold is the converse: every file the
/// decoder accepts was measurable first, at the same numbers. The transparency direction is
/// one-way for the same reason — <see cref="ImageHeader.HasAlpha"/> reports that the file
/// <em>declares</em> transparency, while <see cref="DecodedImage.Alpha"/> is dropped when the
/// declared transparency turns out to leave every pixel opaque.
/// </para>
/// </remarks>
public class Fs12ImageGuardAgreementTests
{
    /// <summary>A cap far above anything generated here; the cap's own behaviour is asserted below.</summary>
    private const long SixtyFourMegapixels = 64L * 1024 * 1024;

    /// <summary>The colour-type / bit-depth pairs PNG 1.2 §11.2.2's table defines, by interlace method.</summary>
    public static TheoryData<int, int, bool> Pairs
    {
        get
        {
            var data = new TheoryData<int, int, bool>();
            foreach ((int colorType, int bitDepth) in new[]
            {
                (0, 1), (0, 2), (0, 4), (0, 8), (0, 16),
                (2, 8), (2, 16),
                (3, 1), (3, 2), (3, 4), (3, 8),
                (4, 8), (4, 16),
                (6, 8), (6, 16),
            })
            {
                data.Add(colorType, bitDepth, false);
                data.Add(colorType, bitDepth, true);
            }

            return data;
        }
    }

    /// <summary>
    /// Shapes whose pixel counts differ. Every one is at least two pixels, because the row below
    /// asks for a cap one under the count and a cap of zero is the caller's defect rather than the
    /// file's — <c>PngDecoderHostileTests</c> is where that boundary belongs.
    /// </summary>
    public static TheoryData<int, int> Shapes => new() { { 2, 1 }, { 13, 7 }, { 8, 8 }, { 2, 129 }, { 129, 2 } };

    [Theory]
    [MemberData(nameof(Pairs))]
    public void A_file_the_decoder_accepts_was_measurable_by_the_header_reader_first(
        int colorType,
        int bitDepth,
        bool interlaced)
    {
        byte[] png = PngWriter.Write(Generate(colorType, bitDepth, 13, 7, interlaced, transparent: false));

        Assert.True(ImageHeader.TryRead(png, out ImageHeader header));
        DecodedImage decoded = PngDecoder.Decode(png, SixtyFourMegapixels);

        Assert.Equal(ImageCodec.Png, header.Codec);
        Assert.Equal(decoded.Width, header.Width);
        Assert.Equal(decoded.Height, header.Height);
        Assert.Equal(bitDepth, header.BitDepth);
        Assert.Equal(colorType, header.PngColorType);
        Assert.Equal(interlaced, header.Interlaced);

        // Samples per pixel, read back from what the raster actually cost: the reader's answer has
        // to be the file's own channel count, not the three channels a decode expands to.
        Assert.Equal(colorType switch { 0 or 3 => 1, 4 => 2, 2 => 3, _ => 4 }, header.Components);
        Assert.Equal(colorType is 4 or 6, header.HasAlpha);
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public void A_file_that_decodes_to_an_alpha_plane_declared_its_transparency_in_the_header(
        int colorType,
        int bitDepth,
        bool interlaced)
    {
        // The one-way half. Every colour type here carries transparency the file declares — an
        // alpha channel for 4 and 6, a tRNS chunk for 0, 2 and 3 — so a plane that survives the
        // decode must have been visible to a reader that never inflated a byte.
        byte[] png = PngWriter.Write(Generate(colorType, bitDepth, 13, 7, interlaced, transparent: true));

        Assert.True(ImageHeader.TryRead(png, out ImageHeader header));
        DecodedImage decoded = PngDecoder.Decode(png, SixtyFourMegapixels);

        Assert.True(header.HasAlpha);
        Assert.NotNull(decoded.Alpha);
        Assert.Equal(decoded.Width * decoded.Height, decoded.Alpha.Length);
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void The_product_the_guard_forms_is_the_one_the_decoders_cap_is_applied_to(int width, int height)
    {
        // §11.2 multiplies the reader's two numbers and compares; the decoder multiplies its own
        // and compares against the same cap. Asserted at the boundary, where a one-pixel
        // disagreement between the two readings is the whole difference between admitted and
        // refused: at the product the reader reports the file decodes, and one below it does not.
        byte[] png = PngWriter.Write(Generate(2, 8, width, height, interlaced: false, transparent: false));
        long pixels = (long)width * height;

        Assert.True(ImageHeader.TryRead(png, out ImageHeader header));
        Assert.Equal(pixels, (long)header.Width * header.Height);

        Assert.Equal(width, PngDecoder.Decode(png, pixels).Width);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => PngDecoder.Decode(png, pixels - 1));

        Assert.Contains("IHDR", refusal.Message, StringComparison.Ordinal);
        Assert.Contains("cap", refusal.Message, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Malformed))]
    public void A_header_the_reader_cannot_measure_is_a_file_the_decoder_refuses(string what, byte[] png, string clause)
    {
        // The guard's failure mode matters as much as its success: a file whose IHDR the reader
        // cannot read is one §11.2 has no dimensions for, and it must not be one the decoder would
        // have gone on to allocate for. Both sides of every row, at the same resolution: the reader
        // by a false return, the decoder by a refusal that names IHDR and then the same thing the
        // row is named for.
        Assert.False(ImageHeader.TryRead(png, out ImageHeader header), what);

        // Named, not merely thrown, and named twice. No file in this table carries an IDAT —
        // eleven are signature + IHDR + IEND, and the twelfth puts an ancillary chunk in front —
        // so a decoder that had stopped reading the field a row is named for would throw anyway,
        // at the walk, for the absent image data, and a bare Assert.Throws would pass on that. The
        // chunk Refuse puts in front of the sentence tells those two apart. The clause tells this
        // row's check apart from the other eleven: without it a row passes on any IHDR-level
        // refusal, including one raised by the field a different row is named for.
        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => PngDecoder.Decode(png, SixtyFourMegapixels));

        Assert.Contains("IHDR", refusal.Message, StringComparison.Ordinal);
        Assert.Contains(clause, refusal.Message, StringComparison.Ordinal);

        // The documented state of the out parameter on a false return: a default ImageHeader,
        // whose codec is Unknown rather than Png, so a caller that ignored the bool still reads
        // nothing that claims to be a measurement.
        Assert.Equal(default, header);
        Assert.Equal(ImageCodec.Unknown, header.Codec);
        Assert.Equal(0, header.Width);
        Assert.Equal(0, header.Height);
    }

    [Fact]
    public void A_JPEG_is_measurable_by_the_guard_and_is_not_this_decoders_to_read()
    {
        // §11.2's guard runs in front of both codecs, and both decoders behind it are now
        // first-party. What this asserts is the seam between them: the reader answers for a JPEG,
        // and the PNG decoder declines it at the SIGNATURE rather than part-way through, so a
        // payload whose declared codec is not the codec its bytes are costs nothing and reaches
        // no allocation. JpegDecoder is the one that reads it (FS-07 §6 row 2, §11), and
        // JpegDecoderTests is where that half lives.
        byte[] jpeg = JpegBuilder.File(
            JpegBuilder.Frame(JpegBuilder.Sof0, width: 640, height: 480, components: 3),
            JpegBuilder.Segment(JpegBuilder.Sos, [0x01, 0x01, 0x00, 0x00, 0x3F, 0x00]));

        Assert.True(ImageHeader.TryRead(jpeg, out ImageHeader header));
        Assert.Equal(ImageCodec.Jpeg, header.Codec);
        Assert.Equal(640 * 480L, (long)header.Width * header.Height);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => PngDecoder.Decode(jpeg, SixtyFourMegapixels));

        Assert.Contains("signature", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_JPEGs_two_readings_of_one_SOFn_agree_and_the_cap_is_applied_to_that_product()
    {
        // The row above asserts the seam between the two codecs; this asserts, on the JPEG side,
        // the DRIFT this file exists for. Since RE-1249 a JPEG's SOFn is read twice — once by
        // ImageHeader.TryRead for §11.2's guard, and once by JpegDecoder's own frame reader for
        // the coefficient arrays it allocates — in two files, with the marker walk duplicated one
        // per file, which is exactly the duplication the class remarks describe for IHDR. Before
        // this decoder landed there was no second reading to drift from: the PDF front copied the
        // bytes through and the raster front handed them to SKCodec.
        //
        // The cap passed here is the guard's OWN product rather than a constant, so the two
        // readings are compared by construction: a decoder that read a larger frame than the
        // reader measured would refuse the image its guard admitted, which is a denial of service,
        // and one that read a smaller frame would allocate for an image nobody measured, which is
        // the cap bypass the class remarks name. Asserted at the boundary for the reason the PNG
        // row above gives — at the product the reader reports the file decodes, and one below it
        // does not — so an inclusive cap turned exclusive is caught here and nowhere else.
        IReadOnlyList<string> names = JpegPayloads.CaseNames();

        // The sweep has to have run, or every assertion inside it is vacuous.
        Assert.NotEmpty(names);

        foreach (string name in names)
        {
            byte[] jpeg = JpegPayloads.Case(name);

            Assert.True(ImageHeader.TryRead(jpeg, out ImageHeader header), name);
            Assert.Equal(ImageCodec.Jpeg, header.Codec);

            long pixels = (long)header.Width * header.Height;
            DecodedImage decoded = JpegDecoder.Decode(jpeg, pixels);

            Assert.Equal(header.Width, decoded.Width);
            Assert.Equal(header.Height, decoded.Height);

            InvalidDataException refusal = Assert.Throws<InvalidDataException>(
                () => JpegDecoder.Decode(jpeg, pixels - 1));

            Assert.Contains("SOFn", refusal.Message, StringComparison.Ordinal);
            Assert.Contains("cap", refusal.Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public void One_file_decoded_twice_gives_back_the_same_bytes(int colorType, int bitDepth, bool interlaced)
    {
        // FS-00 §3 R4: determinism is a product feature, and FS-07 §11 makes the PDF and PNG fronts
        // agree pixel for pixel by decoding through this one method. Two calls rather than a stored
        // expectation, so the property under test is the method's own — no static it carries
        // between calls, no ambient state it reads.
        byte[] png = PngWriter.Write(Generate(colorType, bitDepth, 13, 7, interlaced, transparent: true));

        DecodedImage first = PngDecoder.Decode(png, SixtyFourMegapixels);
        DecodedImage second = PngDecoder.Decode(png, SixtyFourMegapixels);

        Assert.Equal(first.Width, second.Width);
        Assert.Equal(first.Height, second.Height);
        Assert.Equal(first.Rgb, second.Rgb);
        Assert.Equal(first.Alpha, second.Alpha);
    }

    /// <summary>
    /// Files whose <c>IHDR</c> neither reader may accept: what the row is about, the file, and the
    /// clause of the decoder's refusal that names the same thing.
    /// </summary>
    public static TheoryData<string, byte[], string> Malformed
    {
        get
        {
            var data = new TheoryData<string, byte[], string>();
            data.Add("a width of zero", Malform(width: 0), "dimensions are 0 x 4");
            data.Add("a height of zero", Malform(height: 0), "dimensions are 4 x 0");
            data.Add("a width past the format's limit", Malform(width: unchecked((int)0x80000000)), "dimensions are 2147483648 x 4");
            data.Add("colour type 2 at one bit", Malform(colorType: 2, bitDepth: 1), "colour type 2 with bit depth 1");
            data.Add("colour type 3 at sixteen bits", Malform(colorType: 3, bitDepth: 16), "colour type 3 with bit depth 16");
            data.Add("a colour type the format does not define", Malform(colorType: 5), "colour type 5 with bit depth 8");
            data.Add("a bit depth the format does not define", Malform(bitDepth: 3), "colour type 2 with bit depth 3");
            data.Add("an interlace method the format does not define", Malform(interlace: 2), "interlace method 2");
            data.Add("a compression method the format does not define", Malform(compression: 1), "compression method 1");
            data.Add("a filter method the format does not define", Malform(filterMethod: 1), "filter method 1");
            data.Add("an IHDR payload of the wrong length", Short(), "payload is 12 bytes");
            data.Add("a first chunk that is not IHDR", NotFirst(), "first chunk is 'gAMA'");
            return data;
        }
    }

    /// <summary>A PNG whose <c>IHDR</c> carries one field the format does not admit.</summary>
    /// <param name="width">Declared width.</param>
    /// <param name="height">Declared height.</param>
    /// <param name="bitDepth">Declared bit depth.</param>
    /// <param name="colorType">Declared colour type.</param>
    /// <param name="compression">Declared compression method.</param>
    /// <param name="filterMethod">Declared filter method.</param>
    /// <param name="interlace">Declared interlace method.</param>
    /// <returns>The encoded bytes — signature, the malformed <c>IHDR</c>, <c>IEND</c>.</returns>
    private static byte[] Malform(
        int width = 4,
        int height = 4,
        int bitDepth = 8,
        int colorType = 2,
        int compression = 0,
        int filterMethod = 0,
        int interlace = 0)
    {
        byte[] ihdr =
        [
            (byte)(width >> 24), (byte)(width >> 16), (byte)(width >> 8), (byte)width,
            (byte)(height >> 24), (byte)(height >> 16), (byte)(height >> 8), (byte)height,
            (byte)bitDepth,
            (byte)colorType,
            (byte)compression,
            (byte)filterMethod,
            (byte)interlace,
        ];

        return Assemble(PngWriter.Chunk("IHDR", ihdr), PngWriter.Chunk("IEND", []));
    }

    /// <summary>A PNG whose <c>IHDR</c> payload is twelve bytes rather than thirteen.</summary>
    /// <returns>The encoded bytes.</returns>
    private static byte[] Short() =>
        Assemble(PngWriter.Chunk("IHDR", new byte[12]), PngWriter.Chunk("IEND", []));

    /// <summary>A PNG whose first chunk is an ancillary one, with a well-formed <c>IHDR</c> behind it.</summary>
    /// <returns>The encoded bytes.</returns>
    private static byte[] NotFirst() =>
        Assemble(
            PngWriter.Chunk("gAMA", [0x00, 0x00, 0xB1, 0x8F]),
            PngWriter.Chunk("IHDR", [0, 0, 0, 4, 0, 0, 0, 4, 8, 2, 0, 0, 0]),
            PngWriter.Chunk("IEND", []));

    /// <summary>Puts the signature in front of some chunks.</summary>
    /// <param name="chunks">The chunks, in file order.</param>
    /// <returns>The encoded bytes.</returns>
    private static byte[] Assemble(params byte[][] chunks)
    {
        List<byte> png = [.. PngWriter.Signature];
        foreach (byte[] chunk in chunks)
        {
            png.AddRange(chunk);
        }

        return [.. png];
    }

    /// <summary>
    /// Builds an image for one cell, optionally carrying whatever transparency its colour type
    /// admits — an alpha channel for 4 and 6, a <c>tRNS</c> chunk for 0, 2 and 3.
    /// </summary>
    /// <param name="colorType">The colour type.</param>
    /// <param name="bitDepth">The bit depth.</param>
    /// <param name="width">Pixel width.</param>
    /// <param name="height">Pixel height.</param>
    /// <param name="interlaced">Whether to interlace.</param>
    /// <param name="transparent">Whether some pixel must come back not fully opaque.</param>
    /// <returns>The image.</returns>
    private static PngImage Generate(
        int colorType,
        int bitDepth,
        int width,
        int height,
        bool interlaced,
        bool transparent)
    {
        int channels = colorType switch { 0 or 3 => 1, 4 => 2, 2 => 3, _ => 4 };
        int max = (1 << bitDepth) - 1;
        byte[]? palette = colorType == 3 ? Palette(max + 1) : null;
        int entries = palette is null ? 0 : palette.Length / 3;

        int[] samples = new int[width * height * channels];
        for (int index = 0; index < samples.Length; index++)
        {
            int value = ((index * 37) + 11) % (max + 1);
            samples[index] = colorType == 3 ? value % entries : value;
        }

        if (transparent && colorType is 4 or 6)
        {
            // The alpha channel is the last of the pixel's samples; zero on the first pixel is
            // enough to keep the plane, whatever the rest of the image says.
            samples[channels - 1] = 0;
        }
        else if (transparent && colorType == 3)
        {
            // The tRNS below is one entry long and so speaks only for palette index 0. Whether the
            // generated samples reach that index depends on the depth, so the first pixel is put
            // on it rather than left to arithmetic.
            samples[0] = 0;
        }

        // The key is a sample every one of these images actually carries: sample 0 is (0*37+11)
        // modulo the depth's range, so the first pixel is the one it matches.
        int key = 11 % (max + 1);
        byte[]? transparency = (transparent, colorType) switch
        {
            (false, _) => null,
            (true, 0) => [(byte)(key >> 8), (byte)key],
            (true, 2) => [.. TruecolourKey(samples)],
            (true, 3) => [0x00],
            _ => null,
        };

        return new PngImage(width, height, bitDepth, colorType, interlaced, samples, palette, transparency);
    }

    /// <summary>The six-byte <c>tRNS</c> payload that keys on an image's first pixel.</summary>
    /// <param name="samples">The image's samples.</param>
    /// <returns>Three two-byte samples.</returns>
    private static byte[] TruecolourKey(int[] samples) =>
    [
        (byte)(samples[0] >> 8), (byte)samples[0],
        (byte)(samples[1] >> 8), (byte)samples[1],
        (byte)(samples[2] >> 8), (byte)samples[2],
    ];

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
}
