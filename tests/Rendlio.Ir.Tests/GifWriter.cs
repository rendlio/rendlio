using System.Buffers.Binary;

namespace Rendlio.Ir.Tests;

/// <summary>
/// One GIF to assemble: the logical screen, the frame on it, and the palette indices it carries.
/// </summary>
/// <param name="ScreenWidth">The logical screen's width.</param>
/// <param name="ScreenHeight">The logical screen's height.</param>
/// <param name="Width">The frame's width.</param>
/// <param name="Height">The frame's height.</param>
/// <param name="Indices">
/// <c>Width * Height</c> palette indices in top-down row-major order — the image, not the emission
/// order. <see cref="GifWriter"/> re-orders them when <paramref name="Interlaced"/> is set.
/// </param>
/// <param name="GlobalTable">
/// The global colour table — three bytes per entry, a power-of-two count from 2 to 256 — or null
/// for none.
/// </param>
/// <param name="LocalTable">The frame's own table, or null to leave it on the global one.</param>
/// <param name="Left">The frame's column on the screen.</param>
/// <param name="Top">The frame's row on the screen.</param>
/// <param name="Interlaced">Whether to emit the rows in GIF89a §20's four passes.</param>
/// <param name="TransparentIndex">The index a Graphic Control Extension marks transparent, or -1 for none.</param>
/// <param name="MinimumCodeSize">The LZW root width — 2 to 8, the bits per pixel.</param>
/// <param name="Version87a">Whether to sign the file <c>GIF87a</c> rather than <c>GIF89a</c>.</param>
/// <param name="ExtraFrames">How many further image descriptors to append after the first.</param>
internal sealed record GifImage(
    int ScreenWidth,
    int ScreenHeight,
    int Width,
    int Height,
    int[] Indices,
    byte[]? GlobalTable = null,
    byte[]? LocalTable = null,
    int Left = 0,
    int Top = 0,
    bool Interlaced = false,
    int TransparentIndex = -1,
    int MinimumCodeSize = 2,
    bool Version87a = false,
    int ExtraFrames = 0);

/// <summary>
/// A reference GIF writer for <see cref="GifDecoder"/>'s tests: GIF87a/GIF89a framing, colour
/// tables, the interlace passes, the transparency extension, and an LZW stream of root codes.
/// </summary>
/// <remarks>
/// <para>
/// <b>Root codes only, and that is the point rather than a limitation.</b> This writer emits one
/// code per pixel and never compresses, so the bytes are a function of the indices and of nothing
/// else — the same property <see cref="PngWriter"/>'s stored deflate blocks give that format. What
/// it does implement exactly is the variable code width: the table still grows by one entry per code
/// read, so a stream long enough crosses the transitions, and getting the accounting wrong here
/// would produce a file the decoder cannot read. That is deliberate — the two sides are written
/// from GIF89a Appendix F separately, and the width rule is the one thing they have to agree on.
/// </para>
/// <para>
/// <b>The dictionary cases are stated by hand.</b> A compressing encoder here would be a second
/// implementation of the thing under test, and two implementations that agree because they are each
/// other's inverse agree while both being wrong. <see cref="Pack"/> takes an explicit code list, so
/// a test can state the multi-byte-entry and KwKwK streams code by code and compute the pixels they
/// must produce from the algorithm rather than from this file.
/// </para>
/// </remarks>
internal static class GifWriter
{
    /// <summary>The first row and the row step of each of GIF89a §20's four interlace passes.</summary>
    private static readonly (int First, int Step)[] Passes = [(0, 8), (4, 8), (2, 4), (1, 2)];

    /// <summary>Assembles one GIF whose frame is a stream of root codes.</summary>
    /// <param name="image">What to write.</param>
    /// <returns>The encoded GIF.</returns>
    internal static byte[] Write(GifImage image)
    {
        ArgumentNullException.ThrowIfNull(image);

        List<int> codes = [1 << image.MinimumCodeSize];
        codes.AddRange(Emission(image));
        codes.Add((1 << image.MinimumCodeSize) + 1);

        return WriteCodes(image, [.. codes]);
    }

    /// <summary>Assembles one GIF around a code stream the caller states.</summary>
    /// <param name="image">What to write; its indices are used only for the frame's extent.</param>
    /// <param name="codes">The LZW codes, clear and end-of-information included.</param>
    /// <returns>The encoded GIF.</returns>
    internal static byte[] WriteCodes(GifImage image, int[] codes)
    {
        ArgumentNullException.ThrowIfNull(image);

        List<byte> gif = [.. image.Version87a ? "GIF87a"u8 : "GIF89a"u8];

        gif.AddRange(Short(image.ScreenWidth));
        gif.AddRange(Short(image.ScreenHeight));
        gif.Add(Packed(image.GlobalTable, flag: 0x80));
        gif.Add(0);                                     // background colour index
        gif.Add(0);                                     // pixel aspect ratio
        if (image.GlobalTable is not null)
        {
            gif.AddRange(image.GlobalTable);
        }

        if (image.TransparentIndex >= 0)
        {
            // Graphic Control Extension: block size 4, transparency flag, no delay, the index,
            // then the block terminator (GIF89a §23).
            gif.AddRange([0x21, 0xF9, 0x04, 0x01, 0x00, 0x00, (byte)image.TransparentIndex, 0x00]);
        }

        gif.AddRange(Descriptor(image));
        if (image.LocalTable is not null)
        {
            gif.AddRange(image.LocalTable);
        }

        gif.Add((byte)image.MinimumCodeSize);
        gif.AddRange(SubBlocks(Pack(codes, image.MinimumCodeSize)));

        for (int frame = 0; frame < image.ExtraFrames; frame++)
        {
            // A further one-pixel frame, enough to be counted and skipped.
            gif.AddRange([0x2C, 0, 0, 0, 0, 1, 0, 1, 0, 0]);
            gif.Add(2);
            gif.AddRange(SubBlocks(Pack([4, 0, 5], 2)));
        }

        gif.Add(0x3B);
        return [.. gif];
    }

    /// <summary>
    /// Packs a code list least significant bit first, growing the code width exactly as GIF89a
    /// Appendix F's decoder does.
    /// </summary>
    /// <param name="codes">The codes, clear and end-of-information included.</param>
    /// <param name="minimumCodeSize">The root width.</param>
    /// <returns>The packed code stream.</returns>
    internal static byte[] Pack(IReadOnlyList<int> codes, int minimumCodeSize)
    {
        ArgumentNullException.ThrowIfNull(codes);

        int clear = 1 << minimumCodeSize;
        int width = minimumCodeSize + 1;
        int next = clear + 2;
        bool afterClear = true;

        List<byte> packed = [];
        int bit = 0;

        foreach (int code in codes)
        {
            for (int offset = 0; offset < width; offset++)
            {
                if (bit % 8 == 0)
                {
                    packed.Add(0);
                }

                packed[bit / 8] |= (byte)(((code >> offset) & 1) << (bit % 8));
                bit++;
            }

            if (code == clear)
            {
                width = minimumCodeSize + 1;
                next = clear + 2;
                afterClear = true;
                continue;
            }

            if (code == clear + 1)
            {
                break;
            }

            // One free code per code read, and the width grows as soon as the next free code no
            // longer fits it. The first code after a clear adds nothing: the decoder cannot know
            // that entry's last byte until it reads the code after it.
            if (!afterClear && next < 4096)
            {
                next++;
                if (next == 1 << width && width < 12)
                {
                    width++;
                }
            }

            afterClear = false;
        }

        return [.. packed];
    }

    /// <summary>Builds a colour table of a power-of-two entry count from 0xRRGGBB colours.</summary>
    /// <param name="colours">The entries; padded up to the next power of two, at least two.</param>
    /// <returns>The table as stored — three bytes per entry.</returns>
    internal static byte[] Table(params uint[] colours)
    {
        ArgumentNullException.ThrowIfNull(colours);

        int entries = 2;
        while (entries < colours.Length)
        {
            entries *= 2;
        }

        byte[] table = new byte[entries * 3];
        for (int entry = 0; entry < colours.Length; entry++)
        {
            table[entry * 3] = (byte)(colours[entry] >> 16);
            table[(entry * 3) + 1] = (byte)(colours[entry] >> 8);
            table[(entry * 3) + 2] = (byte)colours[entry];
        }

        return table;
    }

    /// <summary>The frame's indices in the order the code stream emits them.</summary>
    /// <param name="image">The image.</param>
    /// <returns>The indices, interlaced when the frame is.</returns>
    internal static int[] Emission(GifImage image)
    {
        ArgumentNullException.ThrowIfNull(image);

        if (!image.Interlaced)
        {
            return image.Indices;
        }

        int[] emitted = new int[image.Indices.Length];
        int at = 0;
        foreach ((int first, int step) in Passes)
        {
            for (int row = first; row < image.Height; row += step)
            {
                Array.Copy(image.Indices, row * image.Width, emitted, at, image.Width);
                at += image.Width;
            }
        }

        return emitted;
    }

    /// <summary>Builds the nine bytes of the image descriptor.</summary>
    /// <param name="image">The image.</param>
    /// <returns>The descriptor, separator included.</returns>
    private static byte[] Descriptor(GifImage image)
    {
        List<byte> descriptor = [0x2C];
        descriptor.AddRange(Short(image.Left));
        descriptor.AddRange(Short(image.Top));
        descriptor.AddRange(Short(image.Width));
        descriptor.AddRange(Short(image.Height));
        descriptor.Add((byte)(Packed(image.LocalTable, flag: 0x80) | (image.Interlaced ? 0x40 : 0)));
        return [.. descriptor];
    }

    /// <summary>Builds a packed field's table flag and size bits.</summary>
    /// <param name="table">The table, or null for none.</param>
    /// <param name="flag">The bit that says a table follows.</param>
    /// <returns>The packed byte.</returns>
    private static byte Packed(byte[]? table, int flag)
    {
        if (table is null)
        {
            return 0;
        }

        // The size field holds N, where the table has 2^(N+1) entries.
        int entries = table.Length / 3;
        int size = -1;
        while (entries > 1)
        {
            entries /= 2;
            size++;
        }

        return (byte)(flag | size);
    }

    /// <summary>Frames a payload as sub-blocks of at most 255 bytes, terminator included.</summary>
    /// <param name="data">The payload.</param>
    /// <returns>The framed bytes.</returns>
    private static byte[] SubBlocks(byte[] data)
    {
        List<byte> framed = [];
        for (int at = 0; at < data.Length; at += 255)
        {
            int length = Math.Min(255, data.Length - at);
            framed.Add((byte)length);
            framed.AddRange(data.AsSpan(at, length));
        }

        framed.Add(0);
        return [.. framed];
    }

    /// <summary>Writes one little-endian 16-bit field.</summary>
    /// <param name="value">The value.</param>
    /// <returns>Its two bytes.</returns>
    private static byte[] Short(int value)
    {
        byte[] field = new byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(field, (ushort)value);
        return field;
    }
}
