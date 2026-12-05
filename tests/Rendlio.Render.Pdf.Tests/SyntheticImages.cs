using System.Buffers.Binary;
using System.IO.Compression;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// The payloads <c>PdfImageXObjectTests</c> hands FS-07 §6's table: one JPEG header per frame shape
/// the table distinguishes, and PNGs built chunk by chunk.
/// </summary>
/// <remarks>
/// <para>
/// <b>Synthetic, and deliberately not committed.</b> The two committed image fixtures are the
/// documents §6's rows are asserted end to end over; what is needed here is a payload per
/// <em>branch</em>, most of which a person would never meet and none of which is a picture worth
/// reviewing. Building them in code keeps the fixture directories about the rows that draw.
/// </para>
/// <para>
/// <b>A JPEG here is a header and nothing else, which is exactly what the branch needs.</b>
/// <c>Rendlio.Ir.ImageHeader</c> stops at <c>SOS</c> by contract and
/// <see cref="PdfImageXObject.For"/> decides row 1 against the frame alone, so a
/// <c>SOI</c>-<c>SOFn</c>-<c>SOS</c>-<c>EOI</c> stream reaches every arm the table has. The
/// committed fixture is where a whole decodable JPEG is asserted — see
/// <c>spec/fixtures/PDF/image-jpeg-passthrough/README.md</c>.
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

        int frameLength = 8 + (3 * components);
        bytes.AddRange([0xFF, sofMarker, (byte)(frameLength >> 8), (byte)frameLength, precision]);
        bytes.AddRange([(byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width, components]);
        for (byte component = 1; component <= components; component++)
        {
            bytes.AddRange([component, 0x11, 0x00]);
        }

        // SOS, so the header walk stops where its contract says it stops rather than at the end of
        // the buffer, and EOI so the stream is closed.
        int scanLength = 6 + (2 * components);
        bytes.AddRange([0xFF, 0xDA, (byte)(scanLength >> 8), (byte)scanLength, components]);
        for (byte component = 1; component <= components; component++)
        {
            bytes.AddRange([component, 0x00]);
        }

        bytes.AddRange([0x00, 0x3F, 0x00, 0xFF, 0xD9]);
        return [.. bytes];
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
