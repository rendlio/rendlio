using System.Buffers.Binary;

namespace Rendlio.Ir.Tests;

/// <summary>
/// One image to encode: what <c>IHDR</c> will say, the samples at their source depth, and the
/// optional palette and transparency chunks.
/// </summary>
/// <param name="Width">Pixel width.</param>
/// <param name="Height">Pixel height.</param>
/// <param name="BitDepth">Bits per sample — 1, 2, 4, 8 or 16.</param>
/// <param name="ColorType">0, 2, 3, 4 or 6.</param>
/// <param name="Interlaced">Whether to lay the rows out in Adam7's seven passes.</param>
/// <param name="Samples">
/// <c>Width * Height * channels</c> samples in row-major order at the source depth, where
/// <c>channels</c> follows the colour type — one for greyscale and for an indexed image's palette
/// index, two for greyscale+alpha, three for truecolour, four for truecolour+alpha.
/// </param>
/// <param name="Palette">A <c>PLTE</c> payload — three bytes per entry — or null for none.</param>
/// <param name="Transparency">A <c>tRNS</c> payload, or null for none.</param>
/// <param name="Filter">The filter type applied to every scanline — 0 to 4.</param>
internal sealed record PngImage(
    int Width,
    int Height,
    int BitDepth,
    int ColorType,
    bool Interlaced,
    int[] Samples,
    byte[]? Palette = null,
    byte[]? Transparency = null,
    byte Filter = 0)
{
    /// <summary>Samples per pixel, from the colour type.</summary>
    internal int Channels => ColorType switch
    {
        0 or 3 => 1,
        4 => 2,
        2 => 3,
        _ => 4,
    };
}

/// <summary>
/// A reference PNG encoder for the decoder's tests: the format's own scanline filters and Adam7
/// layout, wrapped in <b>stored</b> deflate blocks.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why an encoder here rather than a corpus of committed files.</b> The decoder's contract is a
/// matrix — five colour types by up to five bit depths by two interlace methods by five filters by
/// the transparency variants — and committing a file per cell would be a few hundred opaque blobs
/// whose provenance nobody could re-derive. Generating them puts the source pixels in the test that
/// asserts on them, so a failure names the cell and the pixel rather than a file.
/// </para>
/// <para>
/// <b>Stored deflate blocks, and no third-party encoder.</b> The zlib stream this writes is
/// RFC 1950's two-byte header, RFC 1951 <c>BTYPE=00</c> blocks carrying the scanlines verbatim, and
/// an Adler-32 — a form every inflater must accept and which involves no compressor at all. That
/// matters twice: it adds no dependency (FS-00 §5, ADR-016), and it keeps the bytes a pure function
/// of the pixels, where a compressor's output is a function of its own tuning and, on net8.0, of
/// the platform (ADR-015 §A.1). <c>System.IO.Compression</c> could have written these streams and
/// deliberately does not: the decoder inflates with that same class, and an encoder built on it
/// would be asking the runtime to agree with itself.
/// </para>
/// <para>
/// <b>What it is not.</b> Not a general PNG encoder and not the product's — FS-07 §10.3's encoder
/// is SkiaSharp's, in <c>Rendlio.Render.Png</c>. It writes exactly the chunks a decode needs, in
/// the order the format requires, and takes the filter type as an argument rather than choosing
/// one, because choosing is an encoder's job and exercising all five is this one's.
/// </para>
/// </remarks>
internal static class PngWriter
{
    /// <summary>The eight-byte PNG signature.</summary>
    internal static ReadOnlySpan<byte> Signature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Adam7's seven passes: first column, first row, column step, row step.</summary>
    /// <remarks>
    /// Spelled out here rather than shared with the decoder on purpose — a table two files agree on
    /// because they are the same table proves nothing about either. <c>Adam7LayoutTests</c> anchors
    /// this copy to PNG 1.2 §8.2's own pass grid.
    /// </remarks>
    internal static readonly (int X, int Y, int XStep, int YStep)[] Passes =
    [
        (0, 0, 8, 8),
        (4, 0, 8, 8),
        (0, 4, 4, 8),
        (2, 0, 4, 4),
        (0, 2, 2, 4),
        (1, 0, 2, 2),
        (0, 1, 1, 2),
    ];

    private static readonly uint[] CrcTable = BuildCrcTable();

    /// <summary>Encodes one image.</summary>
    /// <param name="image">What to write.</param>
    /// <returns>The encoded PNG.</returns>
    internal static byte[] Write(PngImage image)
    {
        ArgumentNullException.ThrowIfNull(image);

        List<byte> png = [.. Signature];
        png.AddRange(Chunk("IHDR", Ihdr(image)));

        if (image.Palette is not null)
        {
            png.AddRange(Chunk("PLTE", image.Palette));
        }

        if (image.Transparency is not null)
        {
            png.AddRange(Chunk("tRNS", image.Transparency));
        }

        png.AddRange(Chunk("IDAT", ZlibStored(Raw(image))));
        png.AddRange(Chunk("IEND", []));
        return [.. png];
    }

    /// <summary>
    /// Assembles a PNG around scanlines the caller has already filtered and packed.
    /// </summary>
    /// <param name="width">Pixel width to declare in <c>IHDR</c>.</param>
    /// <param name="height">Pixel height to declare in <c>IHDR</c>.</param>
    /// <param name="bitDepth">Bit depth to declare.</param>
    /// <param name="colorType">Colour type to declare.</param>
    /// <param name="interlaced">Interlace method to declare.</param>
    /// <param name="raw">The scanlines, filter byte per row included.</param>
    /// <param name="palette">A <c>PLTE</c> payload, or null.</param>
    /// <param name="transparency">A <c>tRNS</c> payload, or null.</param>
    /// <returns>The encoded PNG.</returns>
    /// <remarks>
    /// The route the wire-level cases take: a scanline whose filtered bytes are stated in the test
    /// and whose decoded pixels were computed by hand from PNG 1.2 §9.2's formulas, so the
    /// decoder's un-filtering is anchored to the specification rather than to
    /// <see cref="Write"/>'s filtering. Two implementations of one formula that agree because they
    /// are each other's inverse would agree while both being wrong.
    /// </remarks>
    internal static byte[] WriteRaw(
        int width,
        int height,
        int bitDepth,
        int colorType,
        bool interlaced,
        ReadOnlySpan<byte> raw,
        byte[]? palette = null,
        byte[]? transparency = null)
    {
        List<byte> png = [.. Signature];
        png.AddRange(Chunk("IHDR", Ihdr(new PngImage(width, height, bitDepth, colorType, interlaced, []))));

        if (palette is not null)
        {
            png.AddRange(Chunk("PLTE", palette));
        }

        if (transparency is not null)
        {
            png.AddRange(Chunk("tRNS", transparency));
        }

        png.AddRange(Chunk("IDAT", ZlibStored(raw)));
        png.AddRange(Chunk("IEND", []));
        return [.. png];
    }

    /// <summary>Builds one well-formed chunk: length, type, payload, CRC-32.</summary>
    /// <param name="type">The four ASCII letters.</param>
    /// <param name="payload">The payload.</param>
    /// <returns>The chunk's bytes.</returns>
    internal static byte[] Chunk(string type, ReadOnlySpan<byte> payload)
    {
        ArgumentNullException.ThrowIfNull(type);

        byte[] chunk = new byte[12 + payload.Length];
        BinaryPrimitives.WriteInt32BigEndian(chunk.AsSpan(0, 4), payload.Length);
        for (int index = 0; index < 4; index++)
        {
            chunk[4 + index] = (byte)type[index];
        }

        payload.CopyTo(chunk.AsSpan(8));
        BinaryPrimitives.WriteUInt32BigEndian(
            chunk.AsSpan(8 + payload.Length, 4),
            Crc32(chunk.AsSpan(4, 4 + payload.Length)));

        return chunk;
    }

    /// <summary>CRC-32 as PNG 1.2 §D defines it.</summary>
    /// <param name="data">The chunk's type and payload.</param>
    /// <returns>The checksum.</returns>
    internal static uint Crc32(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFFFFFF;
        foreach (byte value in data)
        {
            crc = CrcTable[(crc ^ value) & 0xFF] ^ (crc >> 8);
        }

        return crc ^ 0xFFFFFFFF;
    }

    /// <summary>
    /// Wraps bytes in a zlib stream of stored deflate blocks — RFC 1950 §2.2 header, RFC 1951
    /// §3.2.4 blocks, Adler-32 trailer.
    /// </summary>
    /// <param name="data">The bytes to carry.</param>
    /// <returns>The zlib stream.</returns>
    internal static byte[] ZlibStored(ReadOnlySpan<byte> data)
    {
        // CMF 0x78: deflate, 32 KiB window. FLG 0x01 makes (CMF << 8 | FLG) a multiple of 31, sets
        // no preset dictionary and claims the fastest compression level — the only three things
        // RFC 1950 §2.2 asks of the two bytes.
        List<byte> stream = [0x78, 0x01];

        int at = 0;
        do
        {
            int length = Math.Min(ushort.MaxValue, data.Length - at);
            bool last = at + length == data.Length;

            stream.Add(last ? (byte)1 : (byte)0);
            stream.Add((byte)(length & 0xFF));
            stream.Add((byte)(length >> 8));
            stream.Add((byte)(~length & 0xFF));
            stream.Add((byte)((~length >> 8) & 0xFF));
            for (int index = 0; index < length; index++)
            {
                stream.Add(data[at + index]);
            }

            at += length;
        }
        while (at < data.Length);

        uint adler = Adler32(data);
        stream.Add((byte)(adler >> 24));
        stream.Add((byte)(adler >> 16));
        stream.Add((byte)(adler >> 8));
        stream.Add((byte)adler);
        return [.. stream];
    }

    /// <summary>Adler-32 as RFC 1950 §9 defines it.</summary>
    /// <param name="data">The uncompressed bytes.</param>
    /// <returns>The checksum.</returns>
    internal static uint Adler32(ReadOnlySpan<byte> data)
    {
        uint low = 1;
        uint high = 0;
        foreach (byte value in data)
        {
            low = (low + value) % 65521;
            high = (high + low) % 65521;
        }

        return (high << 16) | low;
    }

    /// <summary>Builds the thirteen-byte <c>IHDR</c> payload.</summary>
    /// <param name="image">The image.</param>
    /// <returns>The payload.</returns>
    private static byte[] Ihdr(PngImage image)
    {
        byte[] ihdr = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(0, 4), image.Width);
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4, 4), image.Height);
        ihdr[8] = (byte)image.BitDepth;
        ihdr[9] = (byte)image.ColorType;
        ihdr[10] = 0;
        ihdr[11] = 0;
        ihdr[12] = image.Interlaced ? (byte)1 : (byte)0;
        return ihdr;
    }

    /// <summary>Builds the filtered scanlines an <c>IDAT</c> stream carries.</summary>
    /// <param name="image">The image.</param>
    /// <returns>The raw bytes, filter byte per row included.</returns>
    private static byte[] Raw(PngImage image)
    {
        List<byte> raw = [];
        if (!image.Interlaced)
        {
            AppendPass(raw, image, image.Width, image.Height, 0, 0, 1, 1);
            return [.. raw];
        }

        foreach ((int firstX, int firstY, int stepX, int stepY) in Passes)
        {
            int passWidth = Extent(image.Width, firstX, stepX);
            int passHeight = Extent(image.Height, firstY, stepY);
            if (passWidth > 0 && passHeight > 0)
            {
                AppendPass(raw, image, passWidth, passHeight, firstX, firstY, stepX, stepY);
            }
        }

        return [.. raw];
    }

    /// <summary>How many pixels of one axis a pass covers.</summary>
    /// <param name="extent">The image's width or height.</param>
    /// <param name="first">The pass's first column or row.</param>
    /// <param name="step">The pass's column or row step.</param>
    /// <returns>The pass's width or height.</returns>
    internal static int Extent(int extent, int first, int step) =>
        extent > first ? ((extent - first - 1) / step) + 1 : 0;

    /// <summary>Packs, filters and appends one pass's scanlines.</summary>
    /// <param name="raw">The stream being built.</param>
    /// <param name="image">The image.</param>
    /// <param name="passWidth">Pixels per row of this pass.</param>
    /// <param name="passHeight">Rows in this pass.</param>
    /// <param name="firstX">The pass's first image column.</param>
    /// <param name="firstY">The pass's first image row.</param>
    /// <param name="stepX">Image columns between two pass pixels.</param>
    /// <param name="stepY">Image rows between two pass rows.</param>
    private static void AppendPass(
        List<byte> raw,
        PngImage image,
        int passWidth,
        int passHeight,
        int firstX,
        int firstY,
        int stepX,
        int stepY)
    {
        int channels = image.Channels;
        int bitsPerPixel = channels * image.BitDepth;
        int rowBytes = (int)((((long)passWidth * bitsPerPixel) + 7) / 8);
        int bpp = Math.Max(1, bitsPerPixel / 8);

        byte[] previous = new byte[rowBytes];
        for (int row = 0; row < passHeight; row++)
        {
            byte[] line = new byte[rowBytes];
            for (int pixel = 0; pixel < passWidth; pixel++)
            {
                int column = firstX + (pixel * stepX);
                int imageRow = firstY + (row * stepY);
                for (int channel = 0; channel < channels; channel++)
                {
                    int source = (((imageRow * image.Width) + column) * channels) + channel;
                    Pack(line, (pixel * channels) + channel, image.BitDepth, image.Samples[source]);
                }
            }

            byte[] filtered = Filter(image.Filter, line, previous, bpp);
            raw.Add(image.Filter);
            raw.AddRange(filtered);
            previous = line;
        }
    }

    /// <summary>Writes one sample into a packed scanline at the source depth.</summary>
    /// <param name="line">The scanline being packed.</param>
    /// <param name="index">The sample's index across the row, counting every channel.</param>
    /// <param name="bitDepth">Bits per sample.</param>
    /// <param name="value">The sample.</param>
    private static void Pack(Span<byte> line, int index, int bitDepth, int value)
    {
        switch (bitDepth)
        {
            case 16:
                line[index * 2] = (byte)(value >> 8);
                line[(index * 2) + 1] = (byte)value;
                break;

            case 8:
                line[index] = (byte)value;
                break;

            default:
                int perByte = 8 / bitDepth;
                int shift = 8 - bitDepth - (bitDepth * (index % perByte));
                line[index / perByte] |= (byte)((value & ((1 << bitDepth) - 1)) << shift);
                break;
        }
    }

    /// <summary>Applies one of PNG 1.2 §9.2's five filters to a packed scanline.</summary>
    /// <param name="filter">The filter type, 0 to 4.</param>
    /// <param name="line">The unfiltered scanline.</param>
    /// <param name="previous">The unfiltered row above; all zero for the first row.</param>
    /// <param name="bpp">Bytes to the pixel on the left.</param>
    /// <returns>The filtered scanline.</returns>
    private static byte[] Filter(byte filter, ReadOnlySpan<byte> line, ReadOnlySpan<byte> previous, int bpp)
    {
        byte[] filtered = new byte[line.Length];
        for (int index = 0; index < line.Length; index++)
        {
            int left = index >= bpp ? line[index - bpp] : 0;
            int above = previous[index];
            int upperLeft = index >= bpp ? previous[index - bpp] : 0;

            int prediction = filter switch
            {
                1 => left,
                2 => above,
                3 => (left + above) / 2,
                4 => Paeth(left, above, upperLeft),
                _ => 0,
            };

            filtered[index] = (byte)(line[index] - prediction);
        }

        return filtered;
    }

    /// <summary>PNG 1.2 §9.4's Paeth predictor, in the encoding direction.</summary>
    /// <param name="left">The byte to the left.</param>
    /// <param name="above">The byte above.</param>
    /// <param name="upperLeft">The byte above and to the left.</param>
    /// <returns>The prediction.</returns>
    private static int Paeth(int left, int above, int upperLeft)
    {
        int estimate = left + above - upperLeft;
        int distanceLeft = Math.Abs(estimate - left);
        int distanceAbove = Math.Abs(estimate - above);
        int distanceUpperLeft = Math.Abs(estimate - upperLeft);

        if (distanceLeft <= distanceAbove && distanceLeft <= distanceUpperLeft)
        {
            return left;
        }

        return distanceAbove <= distanceUpperLeft ? above : upperLeft;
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
