using System.Numerics;

namespace Rendlio.Ir;

/// <summary>
/// Writes a baseline JPEG from coefficients that are already quantized: <see cref="JpegEdits"/>' second half.
/// </summary>
/// <remarks>
/// <para>
/// <b>One interleaved scan and two passes over it.</b> The first counts the symbols, the second writes them
/// with the code tables T.81 Annex K.2 makes of the counts, so the file is as small as baseline coding
/// lets it be and depends on the coefficients alone.
/// </para>
/// <para>
/// <b>What it keeps of the photograph's markers is what says what its colours are</b>: Adobe's
/// <c>APP14</c>, an ICC profile, the component identifiers. Exif, thumbnails and comments are not carried
/// over: an orientation tag would turn a picture that is turned already, and a thumbnail would show what
/// the author cropped away.
/// </para>
/// </remarks>
internal static class JpegWriter
{
    private const int BlockSamples = JpegDecoder.BlockSamples;

    /// <summary>The end-of-block symbol, and the run of sixteen zeros (T.81 §F.1.2.2.1).</summary>
    private const int EndOfBlock = 0x00;

    private const int SixteenZeros = 0xF0;

    /// <summary>The largest categories a baseline scan codes for 8-bit samples (T.81 Tables F.1, F.2).</summary>
    private const int MaxDcCategory = 11;

    private const int MaxAcCategory = 10;

    /// <summary>The longest code T.81 §B.2.4.2 can state.</summary>
    private const int MaxCodeLength = 16;

    /// <summary>How the region's blocks lie in the new frame.</summary>
    /// <param name="Width">The frame's width.</param>
    /// <param name="Height">The frame's height.</param>
    /// <param name="McusAcross">MCU columns of the new frame.</param>
    /// <param name="McusDown">MCU rows of the new frame.</param>
    /// <param name="Transposes">Whether rows and columns change places.</param>
    /// <param name="ReverseX">Whether the source's columns run backwards.</param>
    /// <param name="ReverseY">Whether its rows do.</param>
    internal readonly record struct Layout(
        int Width,
        int Height,
        int McusAcross,
        int McusDown,
        bool Transposes,
        bool ReverseX,
        bool ReverseY);

    /// <summary>Writes the file.</summary>
    /// <param name="source">The photograph the coefficients came from, for the colour segments.</param>
    /// <param name="colour">Where those segments' payloads lie in it.</param>
    /// <param name="parts">The components, in frame order.</param>
    /// <param name="layout">How their blocks lie.</param>
    /// <returns>The file, or <see langword="null"/> when a coefficient is out of a baseline scan's range.</returns>
    internal static byte[]? Write(
        ReadOnlySpan<byte> source,
        IReadOnlyList<(byte Marker, Range Payload)> colour,
        IReadOnlyList<JpegEdits.Part> parts,
        Layout layout)
    {
        // Luminance has its own pair of tables and everything else shares the other: the two a baseline
        // frame may have.
        int tables = parts.Count == 1 ? 1 : 2;
        long[][] dc = new long[tables][];
        long[][] ac = new long[tables][];
        for (int table = 0; table < tables; table++)
        {
            dc[table] = new long[257];
            ac[table] = new long[257];
        }

        var counter = new Counter(dc, ac);
        if (!Scan(parts, layout, ref counter))
        {
            return null;
        }

        CodeTable[] dcTables = [.. dc.Select(CodeTable.For)];
        CodeTable[] acTables = [.. ac.Select(CodeTable.For)];

        var output = new Output();
        output.Marker(0xD8);
        foreach ((byte marker, Range payload) in colour)
        {
            output.Segment(marker, source[payload]);
        }

        WriteQuantization(output, parts, layout.Transposes);
        WriteFrame(output, parts, layout);
        for (int table = 0; table < tables; table++)
        {
            WriteCodes(output, table, dcTables[table]);
            WriteCodes(output, 0x10 | table, acTables[table]);
        }

        WriteScanHeader(output, parts);
        var coder = new Coder(output, dcTables, acTables);
        _ = Scan(parts, layout, ref coder);
        output.FlushBits();
        output.Marker(0xD9);
        return output.ToArray();
    }

    /// <summary>What a pass over the scan does with a symbol and the bits behind it.</summary>
    private interface ISink
    {
        public void Dc(int table, int category, int bits);

        public void Ac(int table, int symbol, int category, int bits);
    }

    /// <summary>Walks the scan in coding order and hands every symbol to the sink.</summary>
    /// <returns><see langword="false"/> at the first coefficient a baseline scan cannot code.</returns>
    private static bool Scan<TSink>(IReadOnlyList<JpegEdits.Part> parts, Layout layout, ref TSink sink)
        where TSink : struct, ISink
    {
        // Where the k-th coefficient of the zig-zag order comes from, and whether its sign changes: the
        // same for every block of the file.
        Span<int> from = stackalloc int[BlockSamples];
        Span<bool> negated = stackalloc bool[BlockSamples];
        for (int k = 0; k < BlockSamples; k++)
        {
            int natural = JpegDecoder.ZigZag[k];
            (int v, int u) = layout.Transposes ? (natural & 7, natural >> 3) : (natural >> 3, natural & 7);
            from[k] = (v << 3) | u;
            negated[k] = (layout.ReverseX && (u & 1) != 0) ^ (layout.ReverseY && (v & 1) != 0);
        }

        Span<int> predictors = stackalloc int[parts.Count];
        for (int down = 0; down < layout.McusDown; down++)
        {
            for (int across = 0; across < layout.McusAcross; across++)
            {
                for (int index = 0; index < parts.Count; index++)
                {
                    JpegEdits.Part part = parts[index];
                    (int h, int v) = layout.Transposes ? (part.V, part.H) : (part.H, part.V);
                    int table = index == 0 ? 0 : 1;
                    for (int row = 0; row < v; row++)
                    {
                        for (int column = 0; column < h; column++)
                        {
                            ReadOnlySpan<int> block = SourceBlock(part, layout, (down * v) + row, (across * h) + column);
                            if (!Block(block, from, negated, table, ref predictors[index], ref sink))
                            {
                                return false;
                            }
                        }
                    }
                }
            }
        }

        return true;
    }

    /// <summary>The block of the source that lies at one place of the new frame.</summary>
    private static Span<int> SourceBlock(JpegEdits.Part part, Layout layout, int row, int column)
    {
        (int fromRow, int fromColumn) = layout.Transposes ? (column, row) : (row, column);
        if (layout.ReverseX)
        {
            fromColumn = part.Columns - 1 - fromColumn;
        }

        if (layout.ReverseY)
        {
            fromRow = part.Rows - 1 - fromRow;
        }

        return part.Block(part.FirstRow + fromRow, part.FirstColumn + fromColumn);
    }

    /// <summary>One block, as T.81 §F.1.2 codes it.</summary>
    private static bool Block<TSink>(
        ReadOnlySpan<int> block,
        ReadOnlySpan<int> from,
        ReadOnlySpan<bool> negated,
        int table,
        ref int predictor,
        ref TSink sink)
        where TSink : struct, ISink
    {
        // The DC term is even in both directions, so its sign never changes.
        int value = block[0];
        long difference = (long)value - predictor;
        int category = Category(difference);
        if (category > MaxDcCategory)
        {
            return false;
        }

        predictor = value;
        sink.Dc(table, category, Bits((int)difference, category));

        int run = 0;
        for (int k = 1; k < BlockSamples; k++)
        {
            int coefficient = block[from[k]];
            if (coefficient == 0)
            {
                run++;
                continue;
            }

            category = Category(coefficient);
            if (category > MaxAcCategory)
            {
                return false;
            }

            for (; run >= 16; run -= 16)
            {
                sink.Ac(table, SixteenZeros, 0, 0);
            }

            sink.Ac(table, (run << 4) | category, category, Bits(negated[k] ? -coefficient : coefficient, category));
            run = 0;
        }

        if (run > 0)
        {
            sink.Ac(table, EndOfBlock, 0, 0);
        }

        return true;
    }

    /// <summary>T.81 Table F.1's category: how many bits the magnitude takes.</summary>
    private static int Category(long value) => 64 - BitOperations.LeadingZeroCount((ulong)Math.Abs(value));

    /// <summary>T.81 §F.1.2.1's additional bits: the value itself, or one less when it is negative.</summary>
    private static int Bits(int value, int category) => (value < 0 ? value - 1 : value) & ((1 << category) - 1);

    private static void WriteQuantization(Output output, IReadOnlyList<JpegEdits.Part> parts, bool transposes)
    {
        Span<byte> payload = stackalloc byte[1 + BlockSamples];
        foreach (JpegEdits.Part part in parts.DistinctBy(static part => part.Tq))
        {
            payload[0] = (byte)part.Tq;
            for (int k = 0; k < BlockSamples; k++)
            {
                int natural = JpegDecoder.ZigZag[k];
                payload[1 + k] = (byte)part.Quantization[transposes ? ((natural & 7) << 3) | (natural >> 3) : natural];
            }

            output.Segment(0xDB, payload);
        }
    }

    private static void WriteFrame(Output output, IReadOnlyList<JpegEdits.Part> parts, Layout layout)
    {
        Span<byte> payload = stackalloc byte[6 + (parts.Count * 3)];
        payload[0] = 8;
        payload[1] = (byte)(layout.Height >> 8);
        payload[2] = (byte)layout.Height;
        payload[3] = (byte)(layout.Width >> 8);
        payload[4] = (byte)layout.Width;
        payload[5] = (byte)parts.Count;
        for (int index = 0; index < parts.Count; index++)
        {
            JpegEdits.Part part = parts[index];
            (int h, int v) = layout.Transposes ? (part.V, part.H) : (part.H, part.V);
            payload[6 + (index * 3)] = (byte)part.Id;
            payload[7 + (index * 3)] = (byte)((h << 4) | v);
            payload[8 + (index * 3)] = (byte)part.Tq;
        }

        output.Segment(0xC0, payload);
    }

    private static void WriteCodes(Output output, int destination, CodeTable table)
    {
        Span<byte> payload = stackalloc byte[17 + 256];
        payload[0] = (byte)destination;
        table.Counts.CopyTo(payload[1..]);
        table.Symbols.CopyTo(payload[17..]);
        output.Segment(0xC4, payload[..(17 + table.Symbols.Length)]);
    }

    private static void WriteScanHeader(Output output, IReadOnlyList<JpegEdits.Part> parts)
    {
        Span<byte> payload = stackalloc byte[1 + (parts.Count * 2) + 3];
        payload[0] = (byte)parts.Count;
        for (int index = 0; index < parts.Count; index++)
        {
            payload[1 + (index * 2)] = (byte)parts[index].Id;
            payload[2 + (index * 2)] = (byte)(index == 0 ? 0x00 : 0x11);
        }

        payload[^3] = 0;
        payload[^2] = BlockSamples - 1;
        payload[^1] = 0;
        output.Segment(0xDA, payload);
    }

    /// <summary>The first pass: how often each symbol occurs.</summary>
    private readonly struct Counter(long[][] dc, long[][] ac) : ISink
    {
        public void Dc(int table, int category, int bits) => dc[table][category]++;

        public void Ac(int table, int symbol, int category, int bits) => ac[table][symbol]++;
    }

    /// <summary>The second pass: the symbols' codes and the bits behind them.</summary>
    private readonly struct Coder(Output output, CodeTable[] dc, CodeTable[] ac) : ISink
    {
        public void Dc(int table, int category, int bits)
        {
            output.Bits(dc[table].Codes[category], dc[table].Lengths[category]);
            output.Bits(bits, category);
        }

        public void Ac(int table, int symbol, int category, int bits)
        {
            output.Bits(ac[table].Codes[symbol], ac[table].Lengths[symbol]);
            output.Bits(bits, category);
        }
    }

    /// <summary>One Huffman table: what a <c>DHT</c> segment states, and the codes that follow from it.</summary>
    private sealed class CodeTable
    {
        private CodeTable(byte[] counts, byte[] symbols)
        {
            Counts = counts;
            Symbols = symbols;

            int code = 0;
            int at = 0;
            for (int length = 1; length <= MaxCodeLength; length++, code <<= 1)
            {
                for (int index = 0; index < counts[length - 1]; index++, at++, code++)
                {
                    Codes[symbols[at]] = code;
                    Lengths[symbols[at]] = length;
                }
            }
        }

        /// <summary>How many codes of each length, 1 to 16.</summary>
        internal byte[] Counts { get; }

        /// <summary>The symbols, shortest code first.</summary>
        internal byte[] Symbols { get; }

        internal int[] Codes { get; } = new int[256];

        internal int[] Lengths { get; } = new int[256];

        /// <summary>T.81 Annex K.2's table for a set of frequencies.</summary>
        /// <param name="frequencies">
        /// How often each of the 256 symbols occurs; one more slot is reserved, so that no symbol gets the
        /// code of all ones, which §F.1.2 keeps for the filling of the last byte.
        /// </param>
        internal static CodeTable For(long[] frequencies)
        {
            const int reserved = 256;
            long[] weight = [.. frequencies];
            weight[reserved] = 1;
            int[] size = new int[weight.Length];
            int[] next = new int[weight.Length];
            Array.Fill(next, -1);

            while (true)
            {
                int least = Least(weight, except: -1);
                int second = Least(weight, except: least);
                if (second < 0)
                {
                    break;
                }

                weight[least] += weight[second];
                weight[second] = 0;

                // Every symbol under either of the two gets one bit longer, and the two chains become one.
                int at = least;
                for (size[at]++; next[at] >= 0; size[at]++)
                {
                    at = next[at];
                }

                next[at] = second;
                for (at = second; at >= 0; at = next[at])
                {
                    size[at]++;
                }
            }

            // No code can be longer than the number of symbols; the procedure below brings every one that is
            // longer than sixteen bits back to sixteen.
            int[] lengths = new int[weight.Length + 1];
            for (int symbol = 0; symbol < size.Length; symbol++)
            {
                lengths[size[symbol]]++;
            }

            for (int length = lengths.Length - 1; length > MaxCodeLength; length--)
            {
                while (lengths[length] > 0)
                {
                    int shorter = length - 2;
                    while (lengths[shorter] == 0)
                    {
                        shorter--;
                    }

                    lengths[length] -= 2;
                    lengths[length - 1]++;
                    lengths[shorter + 1] += 2;
                    lengths[shorter]--;
                }
            }

            // The reserved symbol has the longest code of all: it is the lightest and was merged first.
            int longest = MaxCodeLength;
            while (lengths[longest] == 0)
            {
                longest--;
            }

            lengths[longest]--;

            byte[] counts = new byte[MaxCodeLength];
            for (int length = 1; length <= MaxCodeLength; length++)
            {
                counts[length - 1] = (byte)lengths[length];
            }

            byte[] symbols =
            [
                .. Enumerable.Range(0, reserved)
                    .Where(symbol => size[symbol] > 0)
                    .OrderBy(symbol => size[symbol])
                    .Select(static symbol => (byte)symbol),
            ];

            return new CodeTable(counts, symbols);
        }

        /// <summary>The lightest symbol that occurs, the last of equals; −1 when there is none.</summary>
        private static int Least(long[] weight, int except)
        {
            int least = -1;
            for (int symbol = 0; symbol < weight.Length; symbol++)
            {
                if (weight[symbol] > 0 && symbol != except && (least < 0 || weight[symbol] <= weight[least]))
                {
                    least = symbol;
                }
            }

            return least;
        }
    }

    /// <summary>The file as it grows, with T.81 §B.1.1.5's byte stuffing in the entropy-coded part.</summary>
    private sealed class Output
    {
        private byte[] _bytes = new byte[1 << 16];
        private int _count;
        private ulong _pending;
        private int _pendingBits;

        internal void Marker(byte marker)
        {
            Append(0xFF);
            Append(marker);
        }

        internal void Segment(byte marker, ReadOnlySpan<byte> payload)
        {
            Marker(marker);
            int length = payload.Length + 2;
            Append((byte)(length >> 8));
            Append((byte)length);
            foreach (byte value in payload)
            {
                Append(value);
            }
        }

        /// <summary>Writes the low <paramref name="count"/> bits of a value, the highest first.</summary>
        internal void Bits(int value, int count)
        {
            _pending = (_pending << count) | (uint)value;
            for (_pendingBits += count; _pendingBits >= 8; _pendingBits -= 8)
            {
                Stuffed((byte)(_pending >> (_pendingBits - 8)));
            }
        }

        /// <summary>Fills the last byte with ones (T.81 §F.1.2.3).</summary>
        internal void FlushBits()
        {
            if (_pendingBits > 0)
            {
                Bits((1 << (8 - _pendingBits)) - 1, 8 - _pendingBits);
            }
        }

        internal byte[] ToArray() => _bytes.AsSpan(0, _count).ToArray();

        private void Stuffed(byte value)
        {
            Append(value);
            if (value == 0xFF)
            {
                Append(0x00);
            }
        }

        private void Append(byte value)
        {
            if (_count == _bytes.Length)
            {
                Array.Resize(ref _bytes, _bytes.Length * 2);
            }

            _bytes[_count++] = value;
        }
    }
}
