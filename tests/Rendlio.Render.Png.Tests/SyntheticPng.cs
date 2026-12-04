using System.Buffers.Binary;

namespace Rendlio.Render.Png.Tests;

/// <summary>
/// Builds small PNG files from their own bytes, for the rules <c>Fs07ImageRowTests</c> measures over
/// a payload rather than over a document.
/// </summary>
/// <remarks>
/// <para>
/// <b>Stored deflate, never a compressor.</b> The <c>IDAT</c> payload is one final stored block —
/// zlib header, <c>BFINAL|BTYPE=00</c>, <c>LEN</c>, <c>~LEN</c>, the scanlines verbatim, Adler-32 —
/// so a file this class produces is readable in a hex dump and its bytes do not depend on which
/// zlib the host has. ADR-015 §A measured decompression as exact across OS and TFM where
/// compression is not; a test payload that leaned on a compressor would be a test whose input
/// varied with the platform it ran on.
/// </para>
/// <para>
/// <b>Filter type 0 on every scanline</b> — the caller writes the leading zero itself, because the
/// per-row filter byte is part of the raw data PNG 1.2 §9 defines and a helper that inserted it
/// would hide the one structural fact these payloads are about. Nothing here exercises the
/// non-zero filters: those are <c>Rendlio.Ir.PngDecoder</c>'s and its own suite's.
/// </para>
/// <para>
/// The committed payloads of <c>spec/fixtures/PNG/image-resample</c> are built the same way and
/// documented byte for byte in that fixture's README; these are the throwaway ones.
/// </para>
/// </remarks>
internal static class SyntheticPng
{
    /// <summary>PNG 1.2 §12.11's eight-byte signature.</summary>
    private static ReadOnlySpan<byte> Signature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Colour type 2: three 8-bit samples a pixel, no alpha channel.</summary>
    private const byte Truecolours = 2;

    /// <summary>Colour type 6: four 8-bit samples a pixel.</summary>
    private const byte TruecoloursWithAlpha = 6;

    /// <summary>An 8-bit truecolour PNG (colour type 2), whose decode carries a null alpha plane.</summary>
    /// <param name="width">Pixel width.</param>
    /// <param name="height">Pixel height.</param>
    /// <param name="raw">
    /// The scanlines, each opening with its own filter byte: <c>height × (1 + width × 3)</c> bytes.
    /// </param>
    /// <returns>The encoded file.</returns>
    internal static byte[] Truecolour(int width, int height, byte[] raw) =>
        Build(width, height, Truecolours, raw);

    /// <summary>An 8-bit RGBA PNG (colour type 6).</summary>
    /// <param name="width">Pixel width.</param>
    /// <param name="height">Pixel height.</param>
    /// <param name="raw">
    /// The scanlines, each opening with its own filter byte: <c>height × (1 + width × 4)</c> bytes.
    /// </param>
    /// <returns>The encoded file.</returns>
    internal static byte[] Rgba(int width, int height, byte[] raw) =>
        Build(width, height, TruecoloursWithAlpha, raw);

    private static byte[] Build(int width, int height, byte colourType, byte[] raw)
    {
        byte[] ihdr = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(0), width);
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), height);
        ihdr[8] = 8;
        ihdr[9] = colourType;
        ihdr[10] = 0;
        ihdr[11] = 0;
        ihdr[12] = 0;

        var file = new List<byte>(Signature.ToArray());
        file.AddRange(PngChunks.Chunk("IHDR", ihdr));
        file.AddRange(PngChunks.Chunk("IDAT", Stored(raw)));
        file.AddRange(PngChunks.Chunk("IEND", []));
        return [.. file];
    }

    /// <summary>One zlib stream carrying the bytes in a single stored block.</summary>
    /// <param name="raw">The bytes.</param>
    /// <returns>The stream: header, block, Adler-32.</returns>
    private static byte[] Stored(byte[] raw)
    {
        var stream = new List<byte>
        {
            // CMF: deflate, 32 KiB window. FLG: no preset dictionary, and the two bytes as a
            // big-endian 16-bit value are a multiple of 31 (0x7801 = 31 × 968), which RFC 1950 §2.2
            // requires.
            0x78,
            0x01,

            // BFINAL = 1, BTYPE = 00 (stored).
            0x01,
        };

        stream.Add((byte)(raw.Length & 0xFF));
        stream.Add((byte)((raw.Length >> 8) & 0xFF));
        stream.Add((byte)(~raw.Length & 0xFF));
        stream.Add((byte)((~raw.Length >> 8) & 0xFF));
        stream.AddRange(raw);

        uint adler = Adler32(raw);
        stream.Add((byte)(adler >> 24));
        stream.Add((byte)(adler >> 16));
        stream.Add((byte)(adler >> 8));
        stream.Add((byte)adler);
        return [.. stream];
    }

    /// <summary>RFC 1950 §9's Adler-32 over the uncompressed bytes.</summary>
    /// <param name="data">The bytes.</param>
    /// <returns>The checksum.</returns>
    private static uint Adler32(ReadOnlySpan<byte> data)
    {
        uint a = 1;
        uint b = 0;
        foreach (byte value in data)
        {
            a = (a + value) % 65521;
            b = (b + a) % 65521;
        }

        return (b << 16) | a;
    }
}
