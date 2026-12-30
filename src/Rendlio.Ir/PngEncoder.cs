using System.Buffers.Binary;
using System.Globalization;

namespace Rendlio.Ir;

/// <summary>
/// Writes a <see cref="DecodedImage"/> back out as a PNG whose bytes are a function of the pixels
/// and of nothing else: stored deflate blocks or the engine's own compressor, no ancillary chunks, no
/// timestamp.
/// </summary>
/// <remarks>
/// <para>
/// <b>What it is for.</b> FS-08 §3 admits two codec tokens in the IR — <c>jpeg</c> and <c>png</c> —
/// and FS-01 §2.1 turns every other raster format into a PNG before the IR sees it. The three
/// decoders beside this file (<see cref="BmpDecoder"/>, <see cref="GifDecoder"/>,
/// <see cref="TiffDecoder"/>) produce the samples; this one produces the payload that carries them.
/// <see cref="BmpDecoder"/>'s remarks carry the whole argument for why all four are first-party.
/// </para>
/// <para>
/// <b>Stored deflate blocks, and that is the determinism argument rather than a shortcut.</b>
/// ADR-015 §A measured <see cref="System.IO.Compression.ZLibStream"/> across
/// {win-x64, linux-x64} × {net8.0, net10.0}: decompression is exact — RFC 1951 leaves a decoder no
/// freedom — while <em>compression</em> diverges, and net8.0 spells one buffer three ways. A
/// transcoded payload reaches an <c>--emit-ir</c> golden as base64 (FS-08 §3) and its SHA-256
/// reaches the report, so a compressor's tuning would be a golden that moves between two machines
/// running the same build, which FS-00 §3 R4 does not allow. RFC 1951 §3.2.4's stored block is a
/// deflate stream that involves no compressor at all: every byte below is an integer function of
/// the samples.
/// </para>
/// <para>
/// <b>What the size costs is memory.</b> The payload this writes is an intermediate. The PDF back-end
/// re-Flates the raw samples into an image XObject (FS-07 §6 row 3) and the PNG back-end decodes them
/// into an <c>SKImage</c>, so neither output carries these bytes; they are held until the document is
/// written. A transcode makes one payload of one part, and <see cref="Encode(DecodedImage)"/> stores it.
/// An edited picture (FS-03 §14.1) is a payload for each crop of a part, and forty crops of one flat
/// screenshot were forty times its samples, so <see cref="EncodeCompressed"/> writes those with
/// <see cref="PinnedDeflate"/>. Palette and greyscale colour types are not emitted: they would shrink a
/// buffer nothing ships, at the price of a second and third packing path to test.
/// </para>
/// <para>
/// <b>The round trip is the contract,</b> of both forms. <c>PngDecoder.Decode(PngEncoder.Encode(x))</c>
/// reproduces <c>x</c>: same width, same height, same samples, same alpha. The one normalisation is stated on
/// <see cref="Encode(DecodedImage)"/> and is what makes the law total rather than nearly true.
/// </para>
/// </remarks>
public static class PngEncoder
{
    /// <summary>The eight bytes every PNG opens with (PNG 1.2 §12.11).</summary>
    private static ReadOnlySpan<byte> Signature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Length, type and CRC — what a chunk costs beyond its payload.</summary>
    private const int ChunkOverhead = 12;

    /// <summary><c>IHDR</c>'s payload is exactly this long (PNG 1.2 §11.2.2).</summary>
    private const int IhdrLength = 13;

    /// <summary>The most bytes one RFC 1951 §3.2.4 stored block can carry.</summary>
    private const int StoredBlockLimit = ushort.MaxValue;

    /// <summary>What a stored block costs beyond its payload: the block header and the two lengths.</summary>
    private const int StoredBlockOverhead = 5;

    /// <summary>The zlib header and the Adler-32 trailer (RFC 1950 §2.2, §9).</summary>
    private const int ZlibFraming = 6;

    /// <summary>RFC 1950 §9's modulus.</summary>
    private const uint AdlerModulus = 65521;

    private static readonly uint[] CrcTable = BuildCrcTable();

    /// <summary>
    /// Encodes one raster as a PNG.
    /// </summary>
    /// <param name="image">
    /// The samples to carry. Its <see cref="DecodedImage.Rgb"/> must hold exactly
    /// <c>Width * Height * 3</c> bytes and its <see cref="DecodedImage.Alpha"/>, when there is one,
    /// exactly <c>Width * Height</c> — the shape every decoder in this assembly returns.
    /// </param>
    /// <returns>
    /// The encoded PNG: signature, <c>IHDR</c>, one <c>IDAT</c>, <c>IEND</c>. No <c>tEXt</c>, no
    /// <c>tIME</c>, no <c>pHYs</c>, no <c>gAMA</c>, no <c>sRGB</c> — nothing that would make two
    /// encodes of one raster differ, and nothing a decoder of these bytes would have to be told to
    /// ignore.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// Its dimensions are not positive, either plane is the wrong length for them, or the raster is
    /// large enough that the scanlines or the file would not fit in a single array. Every message
    /// names the field. These are the caller's defects rather than a file's, which is why they are
    /// <see cref="ArgumentException"/> and not the <see cref="InvalidDataException"/> the decoders
    /// raise.
    /// </exception>
    /// <remarks>
    /// <b>Colour type 6 is chosen from the alpha plane's contents, not from its presence, and that
    /// is the one normalisation.</b> A plane whose every byte is 255 describes an opaque image, and
    /// <see cref="PngDecoder"/> returns <see langword="null"/> for one — FS-07 §6's table puts an
    /// <c>SMask</c> on the with-alpha row only, so "is there an alpha channel" has to have one
    /// answer per image rather than two. Writing colour type 6 for such a plane would therefore
    /// encode an image that decodes back with <see cref="DecodedImage.Alpha"/> <see langword="null"/>,
    /// and the round-trip law would hold for most images instead of all of them. Dropping the plane
    /// here instead makes the law total: the encoder and the decoder agree on what opaque means, and
    /// every decoder in this assembly already produces the normalised form.
    /// </remarks>
    public static byte[] Encode(DecodedImage image) => Encode(image, compress: false);

    /// <summary>Encodes one raster as a PNG whose image data is compressed: the same file otherwise.</summary>
    /// <param name="image">The samples, as <see cref="Encode(DecodedImage)"/> takes them.</param>
    /// <returns>The encoded PNG. Its rows are unfiltered, so its bytes are a function of the pixels alone.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">As <see cref="Encode(DecodedImage)"/>, with the same limits.</exception>
    public static byte[] EncodeCompressed(DecodedImage image) => Encode(image, compress: true);

    private static byte[] Encode(DecodedImage image, bool compress)
    {
        ArgumentNullException.ThrowIfNull(image);

        if (image.Width <= 0 || image.Height <= 0)
        {
            throw new ArgumentException(
                "The image is " + Count(image.Width) + " x " + Count(image.Height)
                    + "; a PNG carries at least one pixel in each axis.",
                nameof(image));
        }

        long pixels = checked((long)image.Width * image.Height);
        ArgumentNullException.ThrowIfNull(image.Rgb, nameof(image));

        if (image.Rgb.LongLength != pixels * 3)
        {
            throw new ArgumentException(
                "Its colour plane is " + Count(image.Rgb.LongLength) + " bytes; "
                    + Count(image.Width) + " x " + Count(image.Height) + " needs " + Count(pixels * 3) + ".",
                nameof(image));
        }

        if (image.Alpha is byte[] declared && declared.LongLength != pixels)
        {
            throw new ArgumentException(
                "Its alpha plane is " + Count(declared.LongLength) + " bytes; "
                    + Count(image.Width) + " x " + Count(image.Height) + " needs " + Count(pixels) + ".",
                nameof(image));
        }

        byte[]? alpha = IsOpaque(image.Alpha) ? null : image.Alpha;
        int channels = alpha is null ? 3 : 4;

        // In long, and before a single buffer: the two planes are already bounded by Array.MaxLength
        // — they exist — but the filtered scanlines are one byte per row larger than their sum, and
        // the zlib stream is five bytes per 64 KB larger again.
        long rawLength = (pixels * channels) + image.Height;
        long blocks = ((rawLength - 1) / StoredBlockLimit) + 1;
        long zlibLength = ZlibFraming + (blocks * StoredBlockOverhead) + rawLength;
        long fileLength = Signature.Length + (3 * (long)ChunkOverhead) + IhdrLength + zlibLength;

        if (rawLength > Array.MaxLength || zlibLength > Array.MaxLength || fileLength > Array.MaxLength)
        {
            throw new ArgumentException(
                Count(image.Width) + " x " + Count(image.Height) + " at " + Count(channels)
                    + " channels needs more bytes than one array can hold.",
                nameof(image));
        }

        byte[] raw = Filtered(image, alpha, channels, (int)rawLength);
        byte[] stream = compress ? PinnedDeflate.CompressZlib(raw) : ZlibStored(raw, (int)zlibLength);

        byte[] png = new byte[checked((int)(fileLength - zlibLength) + stream.Length)];
        Signature.CopyTo(png);

        int at = Signature.Length;
        at += WriteChunk(png, at, "IHDR", Ihdr(image.Width, image.Height, channels));
        at += WriteChunk(png, at, "IDAT", stream);
        at += WriteChunk(png, at, "IEND", []);

        // One IDAT for the whole image rather than one per stored block, stated here because it is
        // a choice the format leaves open and a golden's bytes then depend on: PNG 1.2 §11.2.4 lets
        // an encoder split IDAT anywhere, and splitting per 64 KB block would produce a different —
        // equally valid — file. `at` is the assertion: the file is exactly as long as the three
        // chunks this method writes.
        return at == png.Length
            ? png
            : throw new InvalidOperationException(
                "PngEncoder wrote " + Count(at) + " bytes into a buffer of " + Count(png.Length) + ".");
    }

    /// <summary>Whether every byte of the plane is 255 — or there is no plane at all.</summary>
    /// <param name="alpha">The alpha plane, or null.</param>
    /// <returns>Whether the image is fully opaque.</returns>
    private static bool IsOpaque(byte[]? alpha)
    {
        if (alpha is null)
        {
            return true;
        }

        foreach (byte value in alpha)
        {
            if (value != byte.MaxValue)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Builds the thirteen-byte <c>IHDR</c> payload.</summary>
    /// <param name="width">Pixel width.</param>
    /// <param name="height">Pixel height.</param>
    /// <param name="channels">Three for RGB, four for RGBA.</param>
    /// <returns>The payload.</returns>
    private static byte[] Ihdr(int width, int height, int channels)
    {
        byte[] ihdr = new byte[IhdrLength];
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(0, 4), width);
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4, 4), height);
        ihdr[8] = 8;                                        // bit depth
        ihdr[9] = channels == 4 ? (byte)6 : (byte)2;        // colour type
        ihdr[10] = 0;                                       // compression method — the format defines only 0
        ihdr[11] = 0;                                       // filter method — likewise
        ihdr[12] = 0;                                       // interlace: none
        return ihdr;
    }

    /// <summary>
    /// Lays the samples out as PNG 1.2 §9's scanlines: a filter byte per row, then the row's
    /// pixels interleaved.
    /// </summary>
    /// <param name="image">The raster.</param>
    /// <param name="alpha">The alpha plane to interleave, or null for colour type 2.</param>
    /// <param name="channels">Three or four.</param>
    /// <param name="rawLength">What the scanlines come to, already bounded by the caller.</param>
    /// <returns>The unfiltered scanlines.</returns>
    /// <remarks>
    /// <b>Filter 0 on every row, deliberately.</b> §9.2's other four filters exist to make a row
    /// compress better. Inside a stored block they change no length, and what is compressed here is
    /// mostly screenshots and drawings, which come out smaller without one: 0.44 MB against 0.53 MB with
    /// the "up" filter over a 1920 × 1200 screenshot of 6.9 MB. A photograph that is cropped stays a JPEG
    /// and does not come here.
    /// </remarks>
    private static byte[] Filtered(DecodedImage image, byte[]? alpha, int channels, int rawLength)
    {
        byte[] raw = new byte[rawLength];
        byte[] rgb = image.Rgb;

        int at = 0;
        int source = 0;
        int pixel = 0;
        for (int row = 0; row < image.Height; row++)
        {
            raw[at++] = 0;
            for (int column = 0; column < image.Width; column++)
            {
                raw[at] = rgb[source];
                raw[at + 1] = rgb[source + 1];
                raw[at + 2] = rgb[source + 2];
                if (alpha is not null)
                {
                    raw[at + 3] = alpha[pixel];
                }

                at += channels;
                source += 3;
                pixel++;
            }
        }

        return raw;
    }

    /// <summary>
    /// Wraps the scanlines in a zlib stream of stored deflate blocks — RFC 1950 §2.2's header,
    /// RFC 1951 §3.2.4's blocks, RFC 1950 §9's Adler-32.
    /// </summary>
    /// <param name="raw">The filtered scanlines.</param>
    /// <param name="zlibLength">What the stream comes to, already bounded by the caller.</param>
    /// <returns>The zlib stream.</returns>
    private static byte[] ZlibStored(byte[] raw, int zlibLength)
    {
        byte[] stream = new byte[zlibLength];

        // CMF 0x78: deflate, 32 KiB window. FLG 0x01 makes (CMF << 8 | FLG) a multiple of 31, sets
        // no preset dictionary and claims the fastest compression level — the only three things
        // RFC 1950 §2.2 asks of the two bytes.
        stream[0] = 0x78;
        stream[1] = 0x01;

        int at = 2;
        int from = 0;
        do
        {
            int length = Math.Min(StoredBlockLimit, raw.Length - from);
            bool last = from + length == raw.Length;

            // BFINAL in bit 0, BTYPE 00 in bits 1-2; the remaining bits of the byte are the skip to
            // the next byte boundary §3.2.4 requires, and are zero.
            stream[at] = last ? (byte)1 : (byte)0;
            BinaryPrimitives.WriteUInt16LittleEndian(stream.AsSpan(at + 1, 2), (ushort)length);
            BinaryPrimitives.WriteUInt16LittleEndian(stream.AsSpan(at + 3, 2), (ushort)~length);
            raw.AsSpan(from, length).CopyTo(stream.AsSpan(at + StoredBlockOverhead));

            at += StoredBlockOverhead + length;
            from += length;
        }
        while (from < raw.Length);

        BinaryPrimitives.WriteUInt32BigEndian(stream.AsSpan(at, 4), Adler32(raw));
        return stream;
    }

    /// <summary>Writes one chunk — length, type, payload, CRC-32 — at an offset.</summary>
    /// <param name="png">The file being built.</param>
    /// <param name="at">Where the chunk's four length bytes go.</param>
    /// <param name="type">The four ASCII letters.</param>
    /// <param name="payload">The payload.</param>
    /// <returns>How many bytes the chunk occupied.</returns>
    private static int WriteChunk(Span<byte> png, int at, string type, ReadOnlySpan<byte> payload)
    {
        BinaryPrimitives.WriteInt32BigEndian(png.Slice(at, 4), payload.Length);
        for (int index = 0; index < 4; index++)
        {
            png[at + 4 + index] = (byte)type[index];
        }

        payload.CopyTo(png[(at + 8)..]);

        // The CRC covers the type and the payload and not the length (PNG 1.2 §5.3).
        BinaryPrimitives.WriteUInt32BigEndian(
            png.Slice(at + 8 + payload.Length, 4),
            Crc32(png.Slice(at + 4, 4 + payload.Length)));

        return ChunkOverhead + payload.Length;
    }

    /// <summary>CRC-32 as PNG 1.2 §D defines it.</summary>
    /// <param name="data">The chunk's type and payload.</param>
    /// <returns>The checksum.</returns>
    private static uint Crc32(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFFFFFF;
        foreach (byte value in data)
        {
            crc = CrcTable[(crc ^ value) & 0xFF] ^ (crc >> 8);
        }

        return crc ^ 0xFFFFFFFF;
    }

    /// <summary>Adler-32 as RFC 1950 §9 defines it.</summary>
    /// <param name="data">The uncompressed bytes.</param>
    /// <returns>The checksum.</returns>
    private static uint Adler32(ReadOnlySpan<byte> data)
    {
        uint low = 1;
        uint high = 0;
        foreach (byte value in data)
        {
            low = (low + value) % AdlerModulus;
            high = (high + low) % AdlerModulus;
        }

        return (high << 16) | low;
    }

    /// <summary>PNG 1.2 §D's table for the reflected polynomial 0xEDB88320.</summary>
    /// <returns>The 256 entries.</returns>
    private static uint[] BuildCrcTable()
    {
        uint[] table = new uint[256];
        for (uint index = 0; index < table.Length; index++)
        {
            uint value = index;
            for (int bit = 0; bit < 8; bit++)
            {
                value = (value & 1) != 0 ? 0xEDB88320 ^ (value >> 1) : value >> 1;
            }

            table[index] = value;
        }

        return table;
    }

    /// <summary>Renders a count for a diagnostic, culture-independently.</summary>
    /// <param name="value">The number.</param>
    /// <returns>Its invariant decimal form.</returns>
    private static string Count(long value) => value.ToString(CultureInfo.InvariantCulture);
}
