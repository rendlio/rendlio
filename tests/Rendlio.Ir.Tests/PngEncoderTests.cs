using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;

namespace Rendlio.Ir.Tests;

/// <summary>
/// <see cref="PngEncoder"/> against its three claims: the file it writes is a PNG of exactly the
/// chunks it says, its bytes are a function of the pixels alone, and
/// <see cref="PngDecoder"/> reads them back as the image that went in.
/// </summary>
/// <remarks>
/// <para>
/// The round-trip law is the contract FS-01 §2.1's transcode rests on — "lossless re-encode" is the
/// FS's own wording — so it is asserted over a matrix rather than on one image: an encoder that lost
/// the last row, or the alpha plane, or a sample above 127, would pass a single 2 × 2 case.
/// </para>
/// <para>
/// The digests are the other half. A round trip proves the two halves of this assembly agree; it
/// cannot prove the bytes are the same on another machine, and an <c>--emit-ir</c> golden carries
/// these bytes as base64 (FS-08 §3). So the three fixture rasters' re-encodes are pinned by
/// SHA-256, and the same constants are asserted on Ubuntu through
/// <c>tools/linux-gate/linux-gate.ps1 engine</c> — which is where ADR-015 §A's measurement is
/// cashed rather than restated.
/// </para>
/// </remarks>
public class PngEncoderTests
{
    /// <summary>A cap far above anything generated here.</summary>
    private const long SixtyFourMegapixels = 64L * 1024 * 1024;

    /// <summary>The eight bytes every PNG opens with.</summary>
    private static ReadOnlySpan<byte> Signature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>
    /// Shapes whose scanlines exercise the stored-block boundary in both directions. The last is
    /// 24 000 four-channel pixels plus a filter byte per row — 96 040 bytes, so the zlib stream
    /// needs two blocks and the second is the one that carries BFINAL.
    /// </summary>
    public static TheoryData<int, int, bool> Shapes => new()
    {
        { 1, 1, false },
        { 1, 1, true },
        { 13, 7, false },
        { 13, 7, true },
        { 2, 129, true },
        { 129, 2, false },
        { 600, 40, true },
    };

    [Theory]
    [MemberData(nameof(Shapes))]
    public void The_decoder_reads_back_the_image_the_encoder_was_given(int width, int height, bool transparent)
    {
        DecodedImage source = Generate(width, height, transparent);

        DecodedImage round = PngDecoder.Decode(PngEncoder.Encode(source), SixtyFourMegapixels);

        Assert.Equal(source.Width, round.Width);
        Assert.Equal(source.Height, round.Height);
        Assert.Equal(source.Rgb, round.Rgb);
        Assert.Equal(source.Alpha, round.Alpha);
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void The_compressed_form_is_the_same_picture_in_fewer_bytes(int width, int height, bool transparent)
    {
        DecodedImage source = Generate(width, height, transparent);

        byte[] png = PngEncoder.EncodeCompressed(source);
        DecodedImage round = PngDecoder.Decode(png, SixtyFourMegapixels);

        Assert.Equal((source.Width, source.Height), (round.Width, round.Height));
        Assert.Equal(source.Rgb, round.Rgb);
        Assert.Equal(source.Alpha, round.Alpha);
        Assert.Equal(["IHDR", "IDAT", "IEND"], Chunks(png));
        Assert.True(png.Length <= PngEncoder.Encode(source).Length + 8, "a block that does not shrink is stored");
    }

    [Fact]
    public void The_compressed_form_of_a_flat_picture_is_a_thousandth_of_its_samples()
    {
        // What a crop of a screenshot costs until the document is written: 3 MB of samples, one colour.
        byte[] png = PngEncoder.EncodeCompressed(new DecodedImage(1000, 1000, new byte[3_000_000], Alpha: null));

        Assert.InRange(png.Length, 1, 5_000);
    }

    [Fact]
    public void An_alpha_plane_that_is_entirely_opaque_is_dropped_rather_than_written()
    {
        // The one normalisation, and the reason the law above is total rather than nearly true:
        // PngDecoder returns null for an image nothing is transparent in, so an encoder that wrote
        // colour type 6 for an all-255 plane would produce a file that decodes to a different
        // DecodedImage than the one it was handed.
        DecodedImage opaque = new(2, 2, [.. Enumerable.Repeat((byte)0x40, 12)], [.. Enumerable.Repeat(byte.MaxValue, 4)]);

        byte[] png = PngEncoder.Encode(opaque);

        Assert.Equal(2, ColourType(png));
        Assert.Null(PngDecoder.Decode(png, SixtyFourMegapixels).Alpha);
    }

    [Fact]
    public void One_transparent_pixel_is_enough_for_colour_type_six()
    {
        byte[] alpha = [.. Enumerable.Repeat(byte.MaxValue, 4)];
        alpha[3] = 0xFE;

        byte[] png = PngEncoder.Encode(new DecodedImage(2, 2, [.. Enumerable.Repeat((byte)0x40, 12)], alpha));

        Assert.Equal(6, ColourType(png));
        Assert.Equal(alpha, PngDecoder.Decode(png, SixtyFourMegapixels).Alpha);
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void The_file_is_the_signature_IHDR_one_IDAT_and_IEND_and_nothing_else(
        int width,
        int height,
        bool transparent)
    {
        // Walked rather than asserted by length: "no tEXt and no tIME" is a claim about what is
        // absent, and only an enumeration of what is present can hold it. One IDAT rather than one
        // per stored block is a choice PNG 1.2 §11.2.4 leaves open, so it is pinned here — a golden
        // carrying these bytes would otherwise move the day someone split them.
        byte[] png = PngEncoder.Encode(Generate(width, height, transparent));

        Assert.True(png.AsSpan(0, 8).SequenceEqual(Signature));
        Assert.Equal(["IHDR", "IDAT", "IEND"], Chunks(png));
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void IHDR_states_eight_bit_samples_and_no_interlace(int width, int height, bool transparent)
    {
        byte[] png = PngEncoder.Encode(Generate(width, height, transparent));
        ReadOnlySpan<byte> ihdr = png.AsSpan(16, 13);

        Assert.Equal(width, BinaryPrimitives.ReadInt32BigEndian(ihdr));
        Assert.Equal(height, BinaryPrimitives.ReadInt32BigEndian(ihdr[4..]));
        Assert.Equal(8, ihdr[8]);
        Assert.Equal(transparent ? 6 : 2, ihdr[9]);
        Assert.Equal(0, ihdr[10]);
        Assert.Equal(0, ihdr[11]);
        Assert.Equal(0, ihdr[12]);
    }

    [Fact]
    public void The_image_data_is_a_zlib_stream_of_stored_blocks()
    {
        // 600 x 40 RGBA is 96 000 bytes of samples plus a filter byte per row, so the stream needs
        // two blocks: the first
        // 65 535 bytes with BFINAL clear, the second the remainder with it set. A block that
        // claimed to be final early would truncate the image, and one that never did would leave
        // the inflater waiting.
        byte[] png = PngEncoder.Encode(Generate(600, 40, transparent: true));
        ReadOnlySpan<byte> idat = Payload(png, "IDAT");

        Assert.Equal(0x78, idat[0]);
        Assert.Equal(0x01, idat[1]);

        int at = 2;
        var blocks = new List<(bool Final, int Length)>();
        while (true)
        {
            bool final = (idat[at] & 1) != 0;

            // BTYPE 00 — the two bits above BFINAL — is what makes the block stored.
            Assert.Equal(0, (idat[at] >> 1) & 3);

            int length = BinaryPrimitives.ReadUInt16LittleEndian(idat[(at + 1)..]);
            Assert.Equal((ushort)~length, BinaryPrimitives.ReadUInt16LittleEndian(idat[(at + 3)..]));

            blocks.Add((final, length));
            at += 5 + length;
            if (final)
            {
                break;
            }
        }

        Assert.Equal([(false, 65535), (true, 96040 - 65535)], blocks);
        Assert.Equal(idat.Length, at + 4);
    }

    [Fact]
    public void Scanlines_that_exactly_fill_one_stored_block_are_one_block_and_not_two()
    {
        // 1456 x 15 RGB is 65 520 samples plus a filter byte per row — 65 535 exactly, the most
        // one RFC 1951 §3.2.4 block can carry. The row above straddles the boundary; this one
        // lands on it, and the two ways of counting blocks part company only here: the ceiling
        // division the encoder uses gives one, and the `length / limit + 1` that reads as its
        // equivalent gives two. Every other shape in this class agrees under both.
        //
        // Nothing downstream would report the difference. An over-count sizes the stream five
        // bytes long, the loop still writes one block, and the slack is trailing zeros inside the
        // IDAT — which PngDecoder tolerates (PngDecoderHostileTests
        // .Bytes_after_the_zlib_streams_trailer_inside_IDAT_are_tolerated), so the round-trip law
        // stays green while the emitted bytes move. Those bytes reach an --emit-ir golden as
        // base64 (FS-08 §3), so "decodes to the same image" is not the contract here; the file is.
        byte[] png = PngEncoder.Encode(Generate(1456, 15, transparent: false));
        ReadOnlySpan<byte> idat = Payload(png, "IDAT");

        Assert.Equal(0x78, idat[0]);
        Assert.Equal(0x01, idat[1]);

        // BFINAL set on the first and only block, BTYPE 00, and the full 65 535 bytes in it.
        Assert.Equal(1, idat[2] & 1);
        Assert.Equal(0, (idat[2] >> 1) & 3);

        int length = BinaryPrimitives.ReadUInt16LittleEndian(idat[3..]);
        Assert.Equal(65535, length);
        Assert.Equal((ushort)~length, BinaryPrimitives.ReadUInt16LittleEndian(idat[5..]));

        // The zlib trailer immediately follows the block, and nothing follows the trailer: the
        // stream is exactly its header, its one block and its Adler-32.
        Assert.Equal(2 + 5 + 65535 + 4, idat.Length);

        DecodedImage round = PngDecoder.Decode(png, SixtyFourMegapixels);
        Assert.Equal(1456, round.Width);
        Assert.Equal(15, round.Height);
    }

    [Fact]
    public void Two_encodes_of_one_image_are_byte_identical()
    {
        // Determinism stated as a property rather than left to the digests below: no timestamp, no
        // compressor state, nothing read from the environment (FS-00 §3 R4).
        DecodedImage source = Generate(37, 19, transparent: true);

        Assert.Equal(PngEncoder.Encode(source), PngEncoder.Encode(source));
    }

    [Theory]
    [InlineData("bmp", "f41d16af12631c91bf16091d4ed0ebcd9dab7331836a79e77a7d0eb938618276")]
    [InlineData("gif", "f1da54bb5dade0515f330a0bc1947a6a0e383b90102d540d02dbf89d476cdb52")]
    [InlineData("tiff", "92a91d9f0502f1719c68bee048ea231b2ca6f6f5da9df98a7766ee3e8f78ae1e")]
    public void The_fixture_rasters_re_encode_to_the_bytes_this_test_pins(string format, string sha256)
    {
        // The three payloads FS-01 §2.1's transcode will put in the IR for
        // spec/fixtures/IMG/raster-transcode, pinned before the stage that emits them exists —
        // which is what lets that stage's goldens be written rather than discovered.
        //
        // Asserted on Ubuntu too, through `pwsh -File tools/linux-gate/linux-gate.ps1 engine`:
        // ADR-015 §A measured compression diverging across OS and TFM, and the stored blocks these
        // bytes are made of are the answer to it. A digest that held only on the machine that wrote
        // it would be the failure this pin exists to catch.
        DecodedImage image = format switch
        {
            "bmp" => BmpDecoder.Decode(RasterParts.Bmp(), SixtyFourMegapixels),
            "gif" => GifDecoder.Decode(RasterParts.Gif(), SixtyFourMegapixels).Image,
            _ => TiffDecoder.Decode(RasterParts.Tiff(), SixtyFourMegapixels).Image,
        };

        Assert.Equal(sha256, Digest(PngEncoder.Encode(image)));
    }

    [Theory]
    [InlineData("bmp")]
    [InlineData("gif")]
    [InlineData("tiff")]
    [InlineData("gif-transparent")]
    public void A_decoded_raster_survives_the_re_encode_FS_01_calls_lossless(string format)
    {
        // What the digests above cannot say. Those constants were computed from this encoder, so
        // they pin the bytes as STABLE — across machines, TFMs and reruns, which is what ADR-015
        // §A's measurement needs of them — but they cannot pin them as CORRECT: an encoder that
        // dropped the last scanline, or wrote the alpha plane in the wrong channel, would have had
        // its digest recorded around the defect and every rerun would agree with it forever.
        //
        // This row is the other direction, and PngDecoder is what makes it independent: it came in
        // with RE-1225, it was written against PNG 1.2 rather than against this encoder, and it is
        // the same decoder FS-07 §6 puts in front of a pass-through PNG. So a full circuit through
        // it — the format's own decoder, this encoder, then that decoder — is where FS-01 §2.1's
        // "lossless re-encode" stops being a claim about an intention and becomes one about bytes.
        // The round-trip rows above establish the law over generated images; these four establish
        // it over the three parts the transcode will actually be handed, and over an alpha plane a
        // decoder produced rather than one this file wrote.
        DecodedImage source = format switch
        {
            "bmp" => BmpDecoder.Decode(RasterParts.Bmp(), SixtyFourMegapixels),
            "gif" => GifDecoder.Decode(RasterParts.Gif(), SixtyFourMegapixels).Image,
            "tiff" => TiffDecoder.Decode(RasterParts.Tiff(), SixtyFourMegapixels).Image,
            _ => GifDecoder.Decode(TransparentGif(), SixtyFourMegapixels).Image,
        };

        DecodedImage round = PngDecoder.Decode(PngEncoder.Encode(source), SixtyFourMegapixels);

        Assert.Equal(source.Width, round.Width);
        Assert.Equal(source.Height, round.Height);
        Assert.Equal(source.Rgb, round.Rgb);
        Assert.Equal(source.Alpha, round.Alpha);

        // The alpha case earns its row only if it carries one, and only if it is not uniformly
        // opaque — an all-opaque plane is dropped by design, which would make this a fourth
        // colour-type-2 row rather than the colour-type-6 one it is here for.
        if (format == "gif-transparent")
        {
            Assert.NotNull(round.Alpha);
            Assert.Contains((byte)0x00, round.Alpha!);
            Assert.Contains((byte)0xFF, round.Alpha!);
        }
        else
        {
            Assert.Null(round.Alpha);
        }
    }

    [Fact]
    public void A_null_image_is_the_callers_defect()
    {
        Assert.Throws<ArgumentNullException>(() => PngEncoder.Encode(null!));
    }

    [Theory]
    [InlineData(0, 1, 3, null)]
    [InlineData(1, 0, 3, null)]
    [InlineData(-1, 1, 3, null)]
    [InlineData(2, 2, 11, null)]
    [InlineData(2, 2, 12, 3)]
    public void An_image_whose_planes_do_not_match_its_dimensions_is_the_callers_defect(
        int width,
        int height,
        int rgb,
        int? alpha)
    {
        // ArgumentException and not InvalidDataException: a DecodedImage is this assembly's own
        // record, so a malformed one is a bug in the caller rather than a hostile file, and the
        // two have to be distinguishable by type — the fuzz targets' declared sets depend on it.
        DecodedImage image = new(width, height, new byte[rgb], alpha is int length ? new byte[length] : null);

        Assert.Throws<ArgumentException>(() => PngEncoder.Encode(image));
    }

    /// <summary>
    /// A GIF89a whose Graphic Control Extension marks entry 0 transparent, so the decode carries an
    /// alpha plane of 0 and 255 — the only shape a GIF can give one, and one no image
    /// <see cref="Generate"/> builds has.
    /// </summary>
    /// <returns>The encoded GIF.</returns>
    private static byte[] TransparentGif() => GifWriter.Write(new GifImage(
        3,
        2,
        3,
        2,
        [0, 1, 2, 2, 1, 0],
        GifWriter.Table(0x000000, 0xFF0000, 0x00FF00, 0x0000FF),
        TransparentIndex: 0));

    /// <summary>A raster whose samples vary in every direction a lost row or column would show.</summary>
    /// <param name="width">Pixel width.</param>
    /// <param name="height">Pixel height.</param>
    /// <param name="transparent">Whether to give it an alpha plane with a non-opaque pixel in it.</param>
    /// <returns>The image.</returns>
    private static DecodedImage Generate(int width, int height, bool transparent)
    {
        byte[] rgb = new byte[width * height * 3];
        byte[] alpha = new byte[width * height];

        for (int pixel = 0; pixel < width * height; pixel++)
        {
            int column = pixel % width;
            int row = pixel / width;

            rgb[pixel * 3] = (byte)(column * 7);
            rgb[(pixel * 3) + 1] = (byte)(row * 11);
            rgb[(pixel * 3) + 2] = (byte)(255 - ((column + row) * 3));
            alpha[pixel] = (byte)(pixel % 256);
        }

        return new DecodedImage(width, height, rgb, transparent ? alpha : null);
    }

    /// <summary>The four-letter type of every chunk, in file order.</summary>
    /// <param name="png">The encoded image.</param>
    /// <returns>The types.</returns>
    private static string[] Chunks(byte[] png)
    {
        var types = new List<string>();
        int at = 8;
        while (at < png.Length)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(at, 4));
            types.Add(System.Text.Encoding.ASCII.GetString(png, at + 4, 4));

            // The CRC is recomputed on the way past, so "the chunk framing is intact" is part of
            // what this walk establishes rather than something taken on trust.
            Assert.Equal(
                BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(at + 8 + length, 4)),
                PngWriter.Crc32(png.AsSpan(at + 4, 4 + length)));

            at += 12 + length;
        }

        Assert.Equal(png.Length, at);
        return [.. types];
    }

    /// <summary>One chunk's payload.</summary>
    /// <param name="png">The encoded image.</param>
    /// <param name="type">The four-letter type.</param>
    /// <returns>The payload.</returns>
    private static ReadOnlySpan<byte> Payload(byte[] png, string type)
    {
        int at = 8;
        while (at < png.Length)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(at, 4));
            if (System.Text.Encoding.ASCII.GetString(png, at + 4, 4) == type)
            {
                return png.AsSpan(at + 8, length);
            }

            at += 12 + length;
        }

        Assert.Fail($"No '{type}' chunk in the encoded image.");
        return default;
    }

    /// <summary>The colour type <c>IHDR</c> declares.</summary>
    /// <param name="png">The encoded image.</param>
    /// <returns>2 or 6.</returns>
    private static int ColourType(byte[] png) => png[25];

    /// <summary>The SHA-256 of some bytes, lower-case hexadecimal.</summary>
    /// <param name="data">The bytes.</param>
    /// <returns>The digest.</returns>
    private static string Digest(byte[] data) =>
        Convert.ToHexString(SHA256.HashData(data)).ToLower(CultureInfo.InvariantCulture);
}
