using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace Rendlio.CliConformance.Tests;

/// <summary>
/// A PNG read down to its pixel bytes: signature, per-chunk CRC-32, <c>IHDR</c>, and the
/// concatenated <c>IDAT</c> payload inflated and length-checked against the dimensions the header
/// declares. Row T3 asks for "a valid PNG (signature + decode)", and this is the decode.
/// </summary>
/// <remarks>
/// BCL only, for the same reason as <see cref="PdfStructure"/>: a raster library would be a new
/// package, and this lane cannot add one without an M1-queue item first. <c>ZLibStream</c> is the
/// inflater PNG's compression method 0 specifies, and CRC-32 is a dozen lines.
/// </remarks>
internal static class PngStructure
{
    private static readonly byte[] Signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static readonly uint[] CrcTable = BuildCrcTable();

    /// <summary>
    /// Reads a PNG and asserts it decodes: every chunk's CRC holds, <c>IHDR</c> comes first and
    /// declares a non-empty image, <c>IEND</c> comes last, and the inflated <c>IDAT</c> stream is
    /// exactly the raw scanline bytes the header implies.
    /// </summary>
    /// <param name="path">The image path.</param>
    /// <returns>The declared pixel dimensions.</returns>
    internal static (int Width, int Height) ReadAndAssertDecodes(string path)
    {
        File.Exists(path).ShouldBeTrue($"'{path}' was not written.");

        byte[] bytes = File.ReadAllBytes(path);
        bytes.Length.ShouldBeGreaterThan(Signature.Length, $"'{path}' is too short to be a PNG.");
        bytes.Take(Signature.Length).ShouldBe(Signature, $"'{path}' has no PNG signature.");

        int width = 0;
        int height = 0;
        int bitDepth = 0;
        int colourType = -1;
        var pixels = new MemoryStream();
        var order = new List<string>();

        int at = Signature.Length;
        while (at < bytes.Length)
        {
            (at + 12).ShouldBeLessThanOrEqualTo(
                bytes.Length + 4,
                $"'{path}' ends inside a chunk header.");

            int length = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(at, 4));
            length.ShouldBeGreaterThanOrEqualTo(0, $"'{path}' declares a negative chunk length.");
            string type = Encoding.ASCII.GetString(bytes, at + 4, 4);
            (at + 12 + length).ShouldBeLessThanOrEqualTo(
                bytes.Length,
                $"'{path}': chunk '{type}' runs past the end of the file.");

            uint declared = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(at + 8 + length, 4));
            uint actual = Crc32(bytes.AsSpan(at + 4, 4 + length));
            actual.ShouldBe(declared, $"'{path}': chunk '{type}' has a bad CRC-32.");

            order.Add(type);
            switch (type)
            {
                case "IHDR":
                    length.ShouldBe(13, $"'{path}': IHDR must be 13 bytes.");
                    width = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(at + 8, 4));
                    height = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(at + 12, 4));
                    bitDepth = bytes[at + 16];
                    colourType = bytes[at + 17];
                    bytes[at + 18].ShouldBe((byte)0, $"'{path}': compression method must be 0.");
                    bytes[at + 20].ShouldBe((byte)0, $"'{path}': interlacing is not expected here.");
                    break;
                case "IDAT":
                    pixels.Write(bytes, at + 8, length);
                    break;
                default:
                    break;
            }

            at += 12 + length;
        }

        order.Count.ShouldBeGreaterThan(2, $"'{path}' has too few chunks.");
        order[0].ShouldBe("IHDR", $"'{path}' does not open with IHDR.");
        order[^1].ShouldBe("IEND", $"'{path}' does not end with IEND.");
        order.ShouldContain("IDAT", $"'{path}' carries no image data.");
        width.ShouldBeGreaterThan(0);
        height.ShouldBeGreaterThan(0);

        // The decode. A file can pass every structural check above and still hold a broken
        // deflate stream; inflating it and measuring the result is what rules that out.
        pixels.Position = 0;
        using var inflater = new ZLibStream(pixels, CompressionMode.Decompress);
        using var raw = new MemoryStream();
        inflater.CopyTo(raw);

        long expected = (long)height * (1 + (((long)width * Channels(colourType) * bitDepth) + 7) / 8);
        raw.Length.ShouldBe(
            expected,
            $"'{path}': the inflated IDAT stream is "
            + $"{raw.Length.ToString(CultureInfo.InvariantCulture)} bytes, but "
            + $"{width.ToString(CultureInfo.InvariantCulture)}x{height.ToString(CultureInfo.InvariantCulture)} "
            + $"at colour type {colourType.ToString(CultureInfo.InvariantCulture)} needs "
            + $"{expected.ToString(CultureInfo.InvariantCulture)}.");

        return (width, height);
    }

    /// <summary>Samples per pixel for a PNG colour type.</summary>
    private static int Channels(int colourType) => colourType switch
    {
        0 => 1, // greyscale
        2 => 3, // truecolour
        3 => 1, // indexed
        4 => 2, // greyscale + alpha
        6 => 4, // truecolour + alpha
        _ => throw new InvalidOperationException(
            $"Unknown PNG colour type {colourType.ToString(CultureInfo.InvariantCulture)}."),
    };

    private static uint Crc32(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFFFFFF;
        foreach (byte value in data)
        {
            crc = CrcTable[(crc ^ value) & 0xFF] ^ (crc >> 8);
        }

        return crc ^ 0xFFFFFFFF;
    }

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
}
