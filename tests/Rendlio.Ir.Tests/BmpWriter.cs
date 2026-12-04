using System.Buffers.Binary;

namespace Rendlio.Ir.Tests;

/// <summary>
/// One BMP to assemble: the two headers' fields, an optional colour table and channel masks, and
/// the pixel array exactly as it is to be stored.
/// </summary>
/// <param name="Width">What <c>biWidth</c> declares.</param>
/// <param name="Height">
/// Rows. Positive here; <paramref name="TopDown"/> is what makes <c>biHeight</c> negative, so a
/// test states the row order rather than encoding it in a sign.
/// </param>
/// <param name="BitCount">What <c>biBitCount</c> declares — 1, 4, 8, 16, 24 or 32.</param>
/// <param name="Pixels">
/// The pixel array as stored, stride padding and row order included. Built by
/// <see cref="BmpWriter.Rows"/> for an uncompressed bitmap, and stated byte by byte by the tests
/// that are about a run-length stream.
/// </param>
/// <param name="HeaderSize">Which DIB header version — 12, 40, 108 or 124.</param>
/// <param name="Compression">What <c>biCompression</c> declares.</param>
/// <param name="Palette">The colour table as stored, or null for none.</param>
/// <param name="ClrUsed">What <c>biClrUsed</c> declares; zero means the full table.</param>
/// <param name="Masks">The red, green, blue and alpha masks, or null for none.</param>
/// <param name="TopDown">Whether <c>biHeight</c> is to be written negative.</param>
internal sealed record BmpImage(
    int Width,
    int Height,
    int BitCount,
    byte[] Pixels,
    int HeaderSize = 40,
    uint Compression = 0,
    byte[]? Palette = null,
    uint ClrUsed = 0,
    uint[]? Masks = null,
    bool TopDown = false);

/// <summary>
/// A reference BMP writer for <see cref="BmpDecoder"/>'s tests: the Win32 <c>BITMAPFILEHEADER</c>
/// and the four DIB header versions, written field by field from the format's own layout.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why a writer here rather than a corpus of committed files.</b> The decoder's contract is a
/// matrix — four header versions by six bit counts by four compressions by the mask and row-order
/// variants — and committing a file per cell would be a few dozen opaque blobs whose provenance
/// nobody could re-derive. Generating them puts the source pixels in the test that asserts on them,
/// so a failure names the cell and the pixel rather than a file. It is the same argument
/// <see cref="PngWriter"/>'s remarks make, one format over.
/// </para>
/// <para>
/// <b>It states structure and does not decide anything.</b> Every field a test cares about is an
/// argument: the header version, the compression, the masks, the declared palette size, the row
/// order. The run-length cases hand it a pixel array they wrote themselves, because a run-length
/// <em>encoder</em> would be a second implementation of the thing under test and two implementations
/// that agree because they are each other's inverse agree while both being wrong.
/// </para>
/// </remarks>
internal static class BmpWriter
{
    /// <summary>Assembles one BMP.</summary>
    /// <param name="image">What to write.</param>
    /// <returns>The encoded BMP.</returns>
    internal static byte[] Write(BmpImage image)
    {
        ArgumentNullException.ThrowIfNull(image);

        bool core = image.HeaderSize == 12;
        int masks = image.Masks is not null && image.HeaderSize == 40 ? 12 : 0;
        byte[] palette = image.Palette ?? [];

        int pixelOffset = 14 + image.HeaderSize + masks + palette.Length;
        byte[] bmp = new byte[pixelOffset + image.Pixels.Length];

        bmp[0] = (byte)'B';
        bmp[1] = (byte)'M';
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(2, 4), bmp.Length);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(10, 4), pixelOffset);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(14, 4), image.HeaderSize);

        if (core)
        {
            // BITMAPCOREHEADER: 16-bit extents, so no top-down and no compression field at all.
            BinaryPrimitives.WriteUInt16LittleEndian(bmp.AsSpan(18, 2), (ushort)image.Width);
            BinaryPrimitives.WriteUInt16LittleEndian(bmp.AsSpan(20, 2), (ushort)image.Height);
            BinaryPrimitives.WriteUInt16LittleEndian(bmp.AsSpan(22, 2), 1);
            BinaryPrimitives.WriteUInt16LittleEndian(bmp.AsSpan(24, 2), (ushort)image.BitCount);
        }
        else
        {
            BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(18, 4), image.Width);
            BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(22, 4), image.TopDown ? -image.Height : image.Height);
            BinaryPrimitives.WriteUInt16LittleEndian(bmp.AsSpan(26, 2), 1);
            BinaryPrimitives.WriteUInt16LittleEndian(bmp.AsSpan(28, 2), (ushort)image.BitCount);
            BinaryPrimitives.WriteUInt32LittleEndian(bmp.AsSpan(30, 4), image.Compression);
            BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(34, 4), image.Pixels.Length);
            BinaryPrimitives.WriteUInt32LittleEndian(bmp.AsSpan(46, 4), image.ClrUsed);
        }

        if (image.Masks is not null)
        {
            // V4 and V5 keep the masks inside the header, at the first byte past
            // BITMAPINFOHEADER's last member; a 40-byte header puts them immediately behind itself.
            // Both land at offset 54, and the alpha mask is a V4/V5 field only.
            for (int channel = 0; channel < image.Masks.Length; channel++)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(bmp.AsSpan(54 + (channel * 4), 4), image.Masks[channel]);
            }
        }

        palette.CopyTo(bmp.AsSpan(14 + image.HeaderSize + masks));
        image.Pixels.CopyTo(bmp.AsSpan(pixelOffset));
        return bmp;
    }

    /// <summary>
    /// Packs samples into a stored pixel array: one row per image row, each padded to a four-byte
    /// boundary, and bottom-up unless the caller is writing a top-down bitmap.
    /// </summary>
    /// <param name="width">Pixels per row.</param>
    /// <param name="height">Rows.</param>
    /// <param name="bitCount">Bits one pixel occupies.</param>
    /// <param name="samples">
    /// One value per pixel in top-down row-major order: a palette index below 16 bits, and the
    /// packed pixel itself at 16, 24 and 32.
    /// </param>
    /// <param name="topDown">Whether the first stored row is the image's top row.</param>
    /// <returns>The pixel array.</returns>
    internal static byte[] Rows(int width, int height, int bitCount, uint[] samples, bool topDown = false)
    {
        ArgumentNullException.ThrowIfNull(samples);

        int stride = (((width * bitCount) + 31) / 32) * 4;
        byte[] pixels = new byte[stride * height];

        for (int row = 0; row < height; row++)
        {
            int imageRow = topDown ? row : height - 1 - row;
            Span<byte> line = pixels.AsSpan(row * stride, stride);

            for (int column = 0; column < width; column++)
            {
                uint value = samples[(imageRow * width) + column];
                switch (bitCount)
                {
                    case 32:
                        BinaryPrimitives.WriteUInt32LittleEndian(line[(column * 4)..], value);
                        break;

                    case 24:
                        line[column * 3] = (byte)value;
                        line[(column * 3) + 1] = (byte)(value >> 8);
                        line[(column * 3) + 2] = (byte)(value >> 16);
                        break;

                    case 16:
                        BinaryPrimitives.WriteUInt16LittleEndian(line[(column * 2)..], (ushort)value);
                        break;

                    case 8:
                        line[column] = (byte)value;
                        break;

                    default:
                        int perByte = 8 / bitCount;
                        int shift = 8 - bitCount - (bitCount * (column % perByte));
                        line[column / perByte] |= (byte)((value & ((1u << bitCount) - 1)) << shift);
                        break;
                }
            }
        }

        return pixels;
    }

    /// <summary>Builds an <c>RGBQUAD</c> colour table — blue, green, red, reserved per entry.</summary>
    /// <param name="colours">The entries as 0xRRGGBB.</param>
    /// <returns>The table as stored.</returns>
    internal static byte[] Quads(params uint[] colours)
    {
        ArgumentNullException.ThrowIfNull(colours);

        byte[] table = new byte[colours.Length * 4];
        for (int entry = 0; entry < colours.Length; entry++)
        {
            table[entry * 4] = (byte)colours[entry];
            table[(entry * 4) + 1] = (byte)(colours[entry] >> 8);
            table[(entry * 4) + 2] = (byte)(colours[entry] >> 16);
        }

        return table;
    }

    /// <summary>Builds an <c>RGBTRIPLE</c> colour table — the <c>BITMAPCOREHEADER</c> form.</summary>
    /// <param name="colours">The entries as 0xRRGGBB.</param>
    /// <returns>The table as stored.</returns>
    internal static byte[] Triples(params uint[] colours)
    {
        ArgumentNullException.ThrowIfNull(colours);

        byte[] table = new byte[colours.Length * 3];
        for (int entry = 0; entry < colours.Length; entry++)
        {
            table[entry * 3] = (byte)colours[entry];
            table[(entry * 3) + 1] = (byte)(colours[entry] >> 8);
            table[(entry * 3) + 2] = (byte)(colours[entry] >> 16);
        }

        return table;
    }
}
