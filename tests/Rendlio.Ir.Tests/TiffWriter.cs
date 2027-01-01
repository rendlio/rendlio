using System.Buffers.Binary;

namespace Rendlio.Ir.Tests;

/// <summary>One IFD entry to write.</summary>
/// <param name="Tag">The tag number.</param>
/// <param name="Type">The field type — 1 BYTE, 3 SHORT, 4 LONG.</param>
/// <param name="Values">Its values.</param>
internal sealed record TiffTag(ushort Tag, ushort Type, long[] Values)
{
    /// <summary>How many bytes one value of this type occupies; of a RATIONAL, one of its two numbers.</summary>
    internal int Size => Type switch
    {
        3 => 2,
        4 or 5 => 4,
        _ => 1,
    };

    /// <summary>How many bytes all its values occupy.</summary>
    internal int Bytes => Size * Values.Length;

    /// <summary>A SHORT entry.</summary>
    /// <param name="tag">The tag number.</param>
    /// <param name="values">Its values.</param>
    /// <returns>The entry.</returns>
    internal static TiffTag Short(ushort tag, params long[] values) => new(tag, 3, values);

    /// <summary>A LONG entry.</summary>
    /// <param name="tag">The tag number.</param>
    /// <param name="values">Its values.</param>
    /// <returns>The entry.</returns>
    internal static TiffTag Long(ushort tag, params long[] values) => new(tag, 4, values);
}

/// <summary>
/// A reference TIFF writer for <see cref="TiffDecoder"/>'s tests: both byte orders, an IFD laid out
/// in ascending tag order with its long values out of line, chained directories, and the four
/// compressions the decoder implements.
/// </summary>
/// <remarks>
/// <para>
/// <b>What it decides and what it does not.</b> It computes the file layout — where the values and
/// the strips land — and writes <c>StripOffsets</c> and <c>StripByteCounts</c> from it, because
/// those are the two tags a test cannot state without knowing the layout. Everything else is the
/// test's: the photometric, the bit depth, the compression, the predictor, the byte order, and any
/// tag a hostile case wants to be wrong.
/// </para>
/// <para>
/// <b>The compressors are reference implementations, deliberately simple.</b> The LZW encoder emits
/// one root code per byte and never builds a dictionary, so the strip's bytes are a function of the
/// samples — what it does implement exactly is TIFF's own early code-width change, which is the one
/// thing the two sides have to agree on and the place a stream desynchronises. The dictionary and
/// KwKwK cases are stated code by code by the tests that are about them, for the reason
/// <see cref="GifWriter"/>'s remarks give. Deflate goes out as stored blocks (<see cref="PngWriter.ZlibStored"/>),
/// so no compressor's tuning reaches a committed byte.
/// </para>
/// </remarks>
internal static class TiffWriter
{
    /// <summary><c>StripOffsets</c>.</summary>
    internal const ushort StripOffsets = 273;

    /// <summary><c>StripByteCounts</c>.</summary>
    internal const ushort StripByteCounts = 279;

    /// <summary>Assembles one TIFF whose first directory holds the given tags and strips.</summary>
    /// <param name="little">Whether to write <c>II</c> and little-endian fields.</param>
    /// <param name="tags">Every tag except <c>StripOffsets</c> and <c>StripByteCounts</c>.</param>
    /// <param name="strips">The strips, already compressed as the <c>Compression</c> tag says.</param>
    /// <param name="pages">How many directories to chain; the extras are empty.</param>
    /// <returns>The encoded TIFF.</returns>
    internal static byte[] Write(bool little, IReadOnlyList<TiffTag> tags, IReadOnlyList<byte[]> strips, int pages = 1)
    {
        ArgumentNullException.ThrowIfNull(tags);
        ArgumentNullException.ThrowIfNull(strips);

        long[] counts = [.. strips.Select(strip => (long)strip.Length)];
        List<TiffTag> entries =
        [
            .. tags,
            TiffTag.Long(StripOffsets, new long[strips.Count]),
            TiffTag.Long(StripByteCounts, counts),
        ];
        entries.Sort((left, right) => left.Tag.CompareTo(right.Tag));

        // Layout: header, the first directory, its out-of-line values, the strips, then the empty
        // directories the page chain needs.
        int directory = 8;
        int values = directory + 2 + (12 * entries.Count) + 4;
        int at = values;
        var placed = new Dictionary<ushort, int>();
        foreach (TiffTag entry in entries.Where(entry => entry.Bytes > 4))
        {
            placed[entry.Tag] = at;
            at += entry.Bytes + (entry.Bytes & 1);
        }

        long[] offsets = new long[strips.Count];
        for (int strip = 0; strip < strips.Count; strip++)
        {
            offsets[strip] = at;
            at += strips[strip].Length;
        }

        int chain = at;
        byte[] tiff = new byte[at + ((pages - 1) * 6)];

        tiff[0] = little ? (byte)'I' : (byte)'M';
        tiff[1] = tiff[0];
        Write16(tiff, 2, 42, little);
        Write32(tiff, 4, (uint)directory, little);

        Write16(tiff, directory, (ushort)entries.Count, little);
        for (int index = 0; index < entries.Count; index++)
        {
            TiffTag entry = entries[index];
            long[] data = entry.Tag == StripOffsets ? offsets : entry.Values;
            int field = directory + 2 + (index * 12);

            Write16(tiff, field, entry.Tag, little);
            Write16(tiff, field + 2, entry.Type, little);
            Write32(tiff, field + 4, (uint)(entry.Type == 5 ? data.Length / 2 : data.Length), little);

            int target = entry.Bytes > 4 ? placed[entry.Tag] : field + 8;
            if (entry.Bytes > 4)
            {
                Write32(tiff, field + 8, (uint)target, little);
            }

            for (int value = 0; value < data.Length; value++)
            {
                switch (entry.Size)
                {
                    case 4:
                        Write32(tiff, target + (value * 4), (uint)data[value], little);
                        break;

                    case 2:
                        Write16(tiff, target + (value * 2), (ushort)data[value], little);
                        break;

                    default:
                        tiff[target + value] = (byte)data[value];
                        break;
                }
            }
        }

        Write32(tiff, directory + 2 + (12 * entries.Count), pages > 1 ? (uint)chain : 0, little);

        for (int strip = 0; strip < strips.Count; strip++)
        {
            strips[strip].CopyTo(tiff.AsSpan((int)offsets[strip]));
        }

        // The extra pages are empty directories — zero entries, each pointing at the next.
        for (int page = 1; page < pages; page++)
        {
            int here = chain + ((page - 1) * 6);
            Write16(tiff, here, 0, little);
            Write32(tiff, here + 2, page + 1 < pages ? (uint)(here + 6) : 0, little);
        }

        return tiff;
    }

    /// <summary>
    /// Packs samples into one stored strip: one row per image row, each padded to a byte boundary.
    /// </summary>
    /// <param name="width">Pixels per row.</param>
    /// <param name="rows">Rows in this strip.</param>
    /// <param name="samples">Samples per pixel.</param>
    /// <param name="bitsPerSample">Bits one sample occupies.</param>
    /// <param name="values">
    /// <c>width * rows * samples</c> values in row-major order, channel by channel within a pixel.
    /// </param>
    /// <param name="little">Whether 16-bit samples are written little-endian.</param>
    /// <returns>The uncompressed strip.</returns>
    internal static byte[] Rows(
        int width,
        int rows,
        int samples,
        int bitsPerSample,
        int[] values,
        bool little = true)
    {
        ArgumentNullException.ThrowIfNull(values);

        int rowBytes = (((width * samples * bitsPerSample) + 7) / 8);
        byte[] strip = new byte[rowBytes * rows];

        for (int row = 0; row < rows; row++)
        {
            Span<byte> line = strip.AsSpan(row * rowBytes, rowBytes);
            for (int sample = 0; sample < width * samples; sample++)
            {
                int value = values[(row * width * samples) + sample];
                switch (bitsPerSample)
                {
                    case 16:
                        if (little)
                        {
                            BinaryPrimitives.WriteUInt16LittleEndian(line[(sample * 2)..], (ushort)value);
                        }
                        else
                        {
                            BinaryPrimitives.WriteUInt16BigEndian(line[(sample * 2)..], (ushort)value);
                        }

                        break;

                    case 8:
                        line[sample] = (byte)value;
                        break;

                    default:
                        int perByte = 8 / bitsPerSample;
                        int shift = 8 - bitsPerSample - (bitsPerSample * (sample % perByte));
                        line[sample / perByte] |= (byte)((value & ((1 << bitsPerSample) - 1)) << shift);
                        break;
                }
            }
        }

        return strip;
    }

    /// <summary>Applies <c>Predictor</c> 2's horizontal differencing to an 8-bit strip.</summary>
    /// <param name="strip">The uncompressed strip.</param>
    /// <param name="rowBytes">Bytes one row occupies.</param>
    /// <param name="samples">Samples per pixel.</param>
    /// <returns>The differenced strip.</returns>
    internal static byte[] Difference(byte[] strip, int rowBytes, int samples)
    {
        ArgumentNullException.ThrowIfNull(strip);

        byte[] differenced = [.. strip];
        for (int row = 0; row < strip.Length / rowBytes; row++)
        {
            int start = row * rowBytes;
            for (int at = rowBytes - 1; at >= samples; at--)
            {
                differenced[start + at] = (byte)(strip[start + at] - strip[start + at - samples]);
            }
        }

        return differenced;
    }

    /// <summary>Encodes a strip with PackBits (TIFF 6.0 §Section 9).</summary>
    /// <param name="strip">The uncompressed strip.</param>
    /// <returns>The encoded strip.</returns>
    internal static byte[] PackBits(byte[] strip)
    {
        ArgumentNullException.ThrowIfNull(strip);

        List<byte> packed = [];
        int at = 0;
        while (at < strip.Length)
        {
            int run = 1;
            while (run < 128 && at + run < strip.Length && strip[at + run] == strip[at])
            {
                run++;
            }

            if (run >= 3)
            {
                packed.Add((byte)(sbyte)(1 - run));
                packed.Add(strip[at]);
                at += run;
                continue;
            }

            int literal = 0;
            while (literal < 128 && at + literal < strip.Length)
            {
                // A literal block ends where a run of three worth encoding begins.
                if (at + literal + 2 < strip.Length
                    && strip[at + literal] == strip[at + literal + 1]
                    && strip[at + literal] == strip[at + literal + 2])
                {
                    break;
                }

                literal++;
            }

            packed.Add((byte)(literal - 1));
            packed.AddRange(strip.AsSpan(at, literal));
            at += literal;
        }

        return [.. packed];
    }

    /// <summary>Encodes a strip as a TIFF LZW stream of root codes.</summary>
    /// <param name="strip">The uncompressed strip.</param>
    /// <returns>The encoded strip.</returns>
    internal static byte[] Lzw(byte[] strip)
    {
        ArgumentNullException.ThrowIfNull(strip);

        List<int> codes = [256];
        codes.AddRange(strip.Select(value => (int)value));
        codes.Add(257);
        return PackCodes(codes);
    }

    /// <summary>
    /// Packs a TIFF LZW code list most significant bit first, growing the width one code early —
    /// what every encoder in circulation does, and what <see cref="TiffDecoder"/> reads.
    /// </summary>
    /// <param name="codes">The codes, clear and end-of-information included.</param>
    /// <returns>The packed stream, zero-padded to a byte boundary.</returns>
    internal static byte[] PackCodes(IReadOnlyList<int> codes)
    {
        ArgumentNullException.ThrowIfNull(codes);

        int width = 9;
        int next = 258;
        bool afterClear = true;

        List<byte> packed = [];
        int bit = 0;

        foreach (int code in codes)
        {
            for (int offset = width - 1; offset >= 0; offset--)
            {
                if (bit % 8 == 0)
                {
                    packed.Add(0);
                }

                packed[bit / 8] |= (byte)(((code >> offset) & 1) << (7 - (bit % 8)));
                bit++;
            }

            if (code == 256)
            {
                width = 9;
                next = 258;
                afterClear = true;
                continue;
            }

            if (code == 257)
            {
                break;
            }

            if (!afterClear && next < 4096)
            {
                next++;
                if (next + 1 == 1 << width && width < 12)
                {
                    width++;
                }
            }

            afterClear = false;
        }

        return [.. packed];
    }

    private static void Write16(Span<byte> tiff, int at, ushort value, bool little)
    {
        if (little)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(tiff[at..], value);
        }
        else
        {
            BinaryPrimitives.WriteUInt16BigEndian(tiff[at..], value);
        }
    }

    private static void Write32(Span<byte> tiff, int at, uint value, bool little)
    {
        if (little)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(tiff[at..], value);
        }
        else
        {
            BinaryPrimitives.WriteUInt32BigEndian(tiff[at..], value);
        }
    }
}
