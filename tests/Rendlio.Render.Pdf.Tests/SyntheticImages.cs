using System.Buffers.Binary;
using System.IO.Compression;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// The payloads <c>PdfImageXObjectTests</c> hands FS-07 §6's table: one JPEG header per frame shape
/// the table distinguishes, the decodable JPEGs row 1 draws, and PNGs built chunk by chunk.
/// </summary>
/// <remarks>
/// <para>
/// <b>Synthetic, and deliberately not committed.</b> The two committed image fixtures are the
/// documents §6's rows are asserted end to end over; what is needed here is a payload per
/// <em>branch</em>, most of which a person would never meet and none of which is a picture worth
/// reviewing. Building them in code keeps the fixture directories about the rows that draw.
/// </para>
/// <para>
/// <b>Two JPEG shapes, because the table reads a JPEG twice.</b> <see cref="Jpeg"/> is a header
/// and nothing else: <c>Rendlio.Ir.ImageHeader</c> stops at <c>SOS</c> by contract and every
/// refusal <see cref="PdfImageXObject.For"/> takes from the frame alone — precision, coding
/// process, component count — is decided before a decoder is asked, so a
/// <c>SOI</c>-<c>SOFn</c>-<c>SOS</c>-<c>EOI</c> stream reaches all of them; past them, it is a
/// payload the decoder refuses. <see cref="DecodableJpeg"/> is the other shape: since RE-1880 row
/// 1 draws only a payload <c>Rendlio.Ir.JpegDecoder</c> reads, so a test that expects row 1 to
/// draw needs scans behind the header. The committed fixture is where a JPEG whose bytes are
/// documented one by one is asserted — see <c>spec/fixtures/PDF/image-jpeg-passthrough/README.md</c>.
/// </para>
/// </remarks>
internal static class SyntheticImages
{
    /// <summary>The eight bytes every PNG opens with (PNG 1.2 §12.11).</summary>
    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>
    /// A JPEG carrying one frame header and no entropy-coded data.
    /// </summary>
    /// <param name="sofMarker">The <c>SOFn</c> marker's second byte — <c>0xC0</c> baseline, <c>0xC2</c> progressive, <c>0xC9</c> arithmetic.</param>
    /// <param name="precision">The frame's sample precision, in bits.</param>
    /// <param name="components">How many components the frame declares.</param>
    /// <param name="width">Pixel width.</param>
    /// <param name="height">Pixel height.</param>
    /// <returns>The bytes.</returns>
    internal static byte[] Jpeg(byte sofMarker, byte precision, byte components, int width = 8, int height = 8)
    {
        List<byte> bytes = [0xFF, 0xD8];
        bytes.AddRange(FrameHeader(sofMarker, precision, components, width, height));

        // SOS, so the header walk stops where its contract says it stops rather than at the end of
        // the buffer, and EOI so the stream is closed.
        bytes.AddRange(ScanHeader(1, components, spectralStart: 0, spectralEnd: 63));
        bytes.AddRange([0xFF, 0xD9]);
        return [.. bytes];
    }

    /// <summary>
    /// A JPEG <c>Rendlio.Ir.JpegDecoder</c> decodes, every sample of it 128: one flat quantization
    /// table, one DC and one AC Huffman table of a single code each, and scans in which every block
    /// codes a DC difference of zero and an end-of-block.
    /// </summary>
    /// <param name="sofMarker">
    /// The <c>SOFn</c> marker's second byte — <c>0xC0</c> baseline, <c>0xC1</c> extended or
    /// <c>0xC2</c> progressive, the three Huffman 8-bit processes the decoder implements.
    /// </param>
    /// <param name="components">How many components the frame declares — 1, 3 or 4 — each sampled 1 × 1.</param>
    /// <param name="width">Pixel width.</param>
    /// <param name="height">Pixel height.</param>
    /// <returns>The bytes.</returns>
    /// <remarks>
    /// <para>
    /// The construction is <c>ImageFixtures.Jpeg()</c>'s, widened to any size, component count and
    /// process: each Huffman table holds one two-bit code for the symbol <c>0x00</c>, which is DC
    /// category 0 in the DC table and end-of-block in the AC one, so every coefficient is zero and
    /// every sample is T.81 §A.3.1's level shift. Every coded bit is therefore a zero and the
    /// padding at a scan's end is 1-bits, so no byte of entropy-coded data is <c>FF</c> and no
    /// stuffing is ever needed.
    /// </para>
    /// <para>
    /// A sequential frame is one scan over every component. A progressive one is T.81 §G.1.1.1's
    /// full progression at full precision: one DC scan over every component, then one AC scan per
    /// component over coefficients 1–63, in which the same one code is <c>EOB0</c> — so the payload
    /// is a complete progressive image rather than a DC-only one a decoder might fill in.
    /// </para>
    /// </remarks>
    internal static byte[] DecodableJpeg(byte sofMarker, byte components, int width = 8, int height = 8)
    {
        List<byte> bytes = [0xFF, 0xD8];

        // DQT: one 8-bit table, id 0, every entry 1.
        bytes.AddRange([0xFF, 0xDB, 0x00, 0x43, 0x00]);
        bytes.AddRange(Enumerable.Repeat((byte)0x01, 64));

        bytes.AddRange(FrameHeader(sofMarker, precision: 8, components, width, height));

        // DHT ×2 — class/id 0x00 (DC 0) and 0x10 (AC 0): one code of length two apiece, symbol 0x00.
        foreach (byte classAndId in (byte[])[0x00, 0x10])
        {
            bytes.AddRange([0xFF, 0xC4, 0x00, 0x14, classAndId, 0x00, 0x01]);
            bytes.AddRange(new byte[14]);
            bytes.Add(0x00);
        }

        // Every component is sampled 1 × 1, so a component's blocks and the frame's MCUs are one
        // grid, whether a scan is interleaved or not.
        int blocks = ((width + 7) / 8) * ((height + 7) / 8);

        if (sofMarker == 0xC2)
        {
            bytes.AddRange(ScanHeader(1, components, spectralStart: 0, spectralEnd: 0));
            bytes.AddRange(ZeroBits(blocks * components * 2));

            for (byte component = 1; component <= components; component++)
            {
                bytes.AddRange(ScanHeader(component, 1, spectralStart: 1, spectralEnd: 63));
                bytes.AddRange(ZeroBits(blocks * 2));
            }
        }
        else
        {
            bytes.AddRange(ScanHeader(1, components, spectralStart: 0, spectralEnd: 63));
            bytes.AddRange(ZeroBits(blocks * components * 4));
        }

        bytes.AddRange([0xFF, 0xD9]);
        return [.. bytes];
    }

    /// <summary>
    /// An <c>SOFn</c> segment whose components are numbered from 1, each sampled 1 × 1 and
    /// quantized by table 0.
    /// </summary>
    /// <param name="sofMarker">The marker's second byte.</param>
    /// <param name="precision">The sample precision, in bits.</param>
    /// <param name="components">How many components the frame declares.</param>
    /// <param name="width">Pixel width.</param>
    /// <param name="height">Pixel height.</param>
    /// <returns>The segment, marker included.</returns>
    private static byte[] FrameHeader(byte sofMarker, byte precision, byte components, int width, int height)
    {
        int frameLength = 8 + (3 * components);
        List<byte> bytes = [0xFF, sofMarker, (byte)(frameLength >> 8), (byte)frameLength, precision];
        bytes.AddRange([(byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width, components]);
        for (byte component = 1; component <= components; component++)
        {
            bytes.AddRange([component, 0x11, 0x00]);
        }

        return [.. bytes];
    }

    /// <summary>
    /// An <c>SOS</c> header over <paramref name="count"/> consecutive components from
    /// <paramref name="first"/>, every one on Huffman tables 0, at full precision.
    /// </summary>
    /// <param name="first">The first component's identifier.</param>
    /// <param name="count">How many components the scan names.</param>
    /// <param name="spectralStart"><c>Ss</c>.</param>
    /// <param name="spectralEnd"><c>Se</c>.</param>
    /// <returns>The segment, marker included.</returns>
    private static byte[] ScanHeader(byte first, byte count, byte spectralStart, byte spectralEnd)
    {
        int scanLength = 6 + (2 * count);
        List<byte> bytes = [0xFF, 0xDA, (byte)(scanLength >> 8), (byte)scanLength, count];
        for (int component = first; component < first + count; component++)
        {
            bytes.AddRange([(byte)component, 0x00]);
        }

        bytes.AddRange([spectralStart, spectralEnd, 0x00]);
        return [.. bytes];
    }

    /// <summary>
    /// <paramref name="bits"/> zero bits, padded to a whole byte with the 1-bits T.81 §F.1.2.3
    /// requires.
    /// </summary>
    /// <param name="bits">How many coded bits.</param>
    /// <returns>The entropy-coded bytes.</returns>
    private static byte[] ZeroBits(int bits)
    {
        byte[] data = new byte[(bits + 7) / 8];
        int padding = (data.Length * 8) - bits;
        if (padding > 0)
        {
            data[^1] = (byte)((1 << padding) - 1);
        }

        return data;
    }

    /// <summary>
    /// A decodable PNG of one colour type, its samples deflated by the platform's encoder.
    /// </summary>
    /// <param name="width">Pixel width.</param>
    /// <param name="height">Pixel height.</param>
    /// <param name="bitDepth">Bits per sample.</param>
    /// <param name="colourType">PNG 1.2's colour type — 0 greyscale, 2 truecolour, 6 truecolour+alpha.</param>
    /// <param name="samples">The raster, without filter bytes: <c>height</c> rows of <c>width × components × bitDepth / 8</c> bytes.</param>
    /// <returns>The bytes.</returns>
    /// <remarks>
    /// The compressor is <see cref="ZLibStream"/> rather than FS-07 §8.4's, and that is right: what
    /// this builds is an <em>input</em> to the decoder, not a stream this front emits, so nothing
    /// about its bytes is pinned anywhere. The committed fixtures use a stored block instead so a
    /// reviewer can read their samples out of the base64 — a different purpose and a different
    /// choice, and both are stated where they are made.
    /// </remarks>
    internal static byte[] Png(int width, int height, byte bitDepth, byte colourType, byte[] samples)
    {
        int stride = samples.Length / height;
        byte[] raw = new byte[(stride + 1) * height];
        for (int row = 0; row < height; row++)
        {
            // Filter type 0 (None) on every scanline, so the bytes after it are the samples.
            raw[row * (stride + 1)] = 0;
            samples.AsSpan(row * stride, stride).CopyTo(raw.AsSpan((row * (stride + 1)) + 1));
        }

        byte[] header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = bitDepth;
        header[9] = colourType;

        List<byte> bytes = [.. PngSignature];
        bytes.AddRange(Chunk("IHDR", header));
        bytes.AddRange(Chunk("IDAT", Deflate(raw)));
        bytes.AddRange(Chunk("IEND", []));
        return [.. bytes];
    }

    /// <summary>One PNG chunk: length, type, payload and CRC-32 over the type and the payload.</summary>
    /// <param name="type">The four-character chunk type.</param>
    /// <param name="payload">The chunk's data.</param>
    /// <returns>The chunk.</returns>
    internal static byte[] Chunk(string type, byte[] payload)
    {
        byte[] tag = System.Text.Encoding.ASCII.GetBytes(type);
        byte[] chunk = new byte[12 + payload.Length];

        BinaryPrimitives.WriteInt32BigEndian(chunk, payload.Length);
        tag.CopyTo(chunk, 4);
        payload.CopyTo(chunk, 8);
        BinaryPrimitives.WriteUInt32BigEndian(
            chunk.AsSpan(8 + payload.Length),
            Crc32([.. tag, .. payload]));

        return chunk;
    }

    /// <summary>The zlib stream a PNG <c>IDAT</c> carries.</summary>
    /// <param name="raw">The filtered scanlines.</param>
    /// <returns>The compressed bytes, RFC 1950 framed.</returns>
    private static byte[] Deflate(byte[] raw)
    {
        using var destination = new MemoryStream();
        using (var compressor = new ZLibStream(destination, CompressionLevel.Optimal, leaveOpen: true))
        {
            compressor.Write(raw);
        }

        return destination.ToArray();
    }

    /// <summary>ITU-T V.42's CRC-32, which is the one PNG 1.2 §5.5 specifies.</summary>
    /// <param name="data">The bytes to check.</param>
    /// <returns>The check value.</returns>
    private static uint Crc32(byte[] data)
    {
        uint crc = 0xFFFFFFFFu;
        foreach (byte value in data)
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
            }
        }

        return crc ^ 0xFFFFFFFFu;
    }
}
