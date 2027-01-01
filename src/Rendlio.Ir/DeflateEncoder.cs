using System.Buffers;

namespace Rendlio.Ir;

/// <summary>
/// RFC 1951 deflate inside an RFC 1950 zlib wrapper — the managed Flate FS-07 §8.4 pins in-tree.
/// </summary>
/// <remarks>
/// <para>
/// <b>Everything here is a pure function of the input bytes.</b> No clock, no randomness, no
/// platform query, no floating point, no hash-order-dependent iteration: the match search walks
/// arrays in index order, every Huffman tie is broken by symbol index (<see cref="HuffmanCode"/>),
/// and the three block forms are priced in integers. That is what "identical bytes across
/// OS/architecture" is bought with, and it is bought by construction rather than by measurement —
/// which is the whole reason this exists instead of a call to the platform's compressor.
/// </para>
/// <para>
/// <b>The tie-break, stated.</b> Each block is emitted in whichever RFC 1951 form costs the fewest
/// bits, and on an exact tie the order is stored, then fixed, then dynamic. It is arbitrary, and it
/// is written down because an unstated tie-break is a coin toss the next reader cannot reproduce.
/// </para>
/// <para>
/// <b>Blocks are bounded twice</b> — by <see cref="BlockSymbolLimit"/> symbols and by
/// <see cref="BlockByteLimit"/> input bytes. The second bound is what keeps the stored form
/// available for every block: RFC 1951 §3.2.4 caps a stored block at 65 535 bytes, and a block that
/// could not be stored would leave incompressible input with no cheap form to fall back to.
/// </para>
/// <para>
/// <b>The four large tables are rented, and the sizes are not negotiable.</b> An encoder is built
/// per <see cref="CompressZlib"/> call — that is what keeps two compressions from seeing each
/// other's state — so the tables it needs would otherwise be allocated per PDF stream: two
/// <c>int[32768]</c> at 131 072 bytes each, both above the 85 000-byte large-object threshold, plus
/// two <c>ushort[16384]</c>. A document is a content stream per page plus a font file, a CIDSet, a
/// ToUnicode and an ICC profile, so that is hundreds of large-object allocations for buffers that
/// are mostly a few kilobytes. They come from <see cref="ArrayPool{T}"/> instead and go back in
/// <see cref="Dispose"/>; per-call construction is unchanged, and so is every byte of output.
/// <b>Sizing a table to the input is not an option</b> and is the trap to watch for here:
/// <see cref="HashSize"/> sets the collision pattern, which sets the match choices, which moves
/// every byte the encoder emits — the pins in
/// <c>tests/Rendlio.Render.Pdf.Tests/Fs07FlateDeterminismTests.cs</c> would all move with it.
/// </para>
/// </remarks>
internal sealed class DeflateEncoder : IDisposable
{
    /// <summary>The literal/length alphabet's end-of-block symbol (RFC 1951 §3.2.5).</summary>
    private const int EndOfBlock = 256;

    /// <summary>Shortest match worth encoding; also the width of the hash key.</summary>
    private const int MinMatch = 3;

    /// <summary>Longest match the length alphabet can express.</summary>
    private const int MaxMatch = 258;

    /// <summary>The 32 KiB sliding window RFC 1951 §3.2.5 allows, and the zlib header advertises.</summary>
    private const int MaxDistance = 32768;

    /// <summary>Index mask for the <c>prev</c> chain, whose slots are reused every <see cref="MaxDistance"/> bytes.</summary>
    private const int WindowMask = MaxDistance - 1;

    /// <summary>Hash table size — 15 bits, zlib's own.</summary>
    private const int HashSize = 1 << 15;

    /// <summary>Index mask for <see cref="_head"/>.</summary>
    private const int HashMask = HashSize - 1;

    /// <summary>Symbols accumulated before a block is closed.</summary>
    private const int BlockSymbolLimit = 16384;

    /// <summary>Input bytes accumulated before a block is closed. See the type's remarks.</summary>
    private const int BlockByteLimit = 65000;

    /// <summary>How many bytes are read between two looks at the run's limits (FS-12 §6).</summary>
    private const int CheckpointInterval = 1 << 20;

    /// <summary>RFC 1951 §3.2.4's cap on one stored block.</summary>
    private const int MaxStoredBlock = 65535;

    /// <summary>RFC 1951 §3.2.7's cap on a literal/length or distance code.</summary>
    private const int MaxCodeBits = 15;

    /// <summary>RFC 1951 §3.2.7's cap on a code-length-alphabet code.</summary>
    private const int MaxCodeLengthBits = 7;

    /// <summary>
    /// The order HCLEN writes the code-length alphabet's lengths in (RFC 1951 §3.2.7). The
    /// rarely-used symbols come last so that the trailing zeros can be dropped.
    /// </summary>
    private static readonly int[] CodeLengthOrder =
        [16, 17, 18, 0, 8, 7, 9, 6, 10, 5, 11, 4, 12, 3, 13, 2, 14, 1, 15];

    /// <summary>First length each of codes 257–285 encodes (RFC 1951 §3.2.5).</summary>
    private static readonly int[] LengthBase =
    [
        3, 4, 5, 6, 7, 8, 9, 10, 11, 13, 15, 17, 19, 23, 27, 31,
        35, 43, 51, 59, 67, 83, 99, 115, 131, 163, 195, 227, 258,
    ];

    /// <summary>Extra bits each of codes 257–285 carries (RFC 1951 §3.2.5).</summary>
    private static readonly int[] LengthExtra =
    [
        0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2,
        3, 3, 3, 3, 4, 4, 4, 4, 5, 5, 5, 5, 0,
    ];

    /// <summary>First distance each of codes 0–29 encodes (RFC 1951 §3.2.5).</summary>
    private static readonly int[] DistanceBase =
    [
        1, 2, 3, 4, 5, 7, 9, 13, 17, 25, 33, 49, 65, 97, 129, 193,
        257, 385, 513, 769, 1025, 1537, 2049, 3073, 4097, 6145, 8193, 12289, 16385, 24577,
    ];

    /// <summary>Extra bits each of codes 0–29 carries (RFC 1951 §3.2.5).</summary>
    private static readonly int[] DistanceExtra =
    [
        0, 0, 0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 6,
        7, 7, 8, 8, 9, 9, 10, 10, 11, 11, 12, 12, 13, 13,
    ];

    /// <summary>RFC 1951 §3.2.6's fixed literal/length code lengths.</summary>
    private static readonly byte[] FixedLiteralLengths = BuildFixedLiteralLengths();

    /// <summary>RFC 1951 §3.2.6's fixed distance code lengths — all 32 are five bits.</summary>
    private static readonly byte[] FixedDistanceLengths = BuildFixedDistanceLengths();

    /// <summary>The fixed literal/length codes, reversed for the bit writer.</summary>
    private static readonly ushort[] FixedLiteralCodes = BuildCodesFor(FixedLiteralLengths, 9);

    /// <summary>The fixed distance codes, reversed for the bit writer.</summary>
    private static readonly ushort[] FixedDistanceCodes = BuildCodesFor(FixedDistanceLengths, 5);

    /// <summary>Length (3–258) to its code's index in <see cref="LengthBase"/>.</summary>
    private static readonly byte[] LengthCodeOf = BuildCodeLookup(LengthBase, MaxMatch);

    /// <summary>Distance (1–32768) to its code (RFC 1951 §3.2.5).</summary>
    private static readonly byte[] DistanceCodeOf = BuildCodeLookup(DistanceBase, MaxDistance);

    private readonly DeflateBitWriter _writer;

    // Rented rather than allocated, for the reason in the type's remarks. A rented array may be
    // LONGER than the size asked for, so nothing below may read Length: _head is indexed through
    // HashMask, _prev through WindowMask, and the two block tables through _blockCount, which
    // FlushIfFull holds under BlockSymbolLimit.
    private readonly int[] _head = ArrayPool<int>.Shared.Rent(HashSize);
    private readonly int[] _prev = ArrayPool<int>.Shared.Rent(MaxDistance);

    private readonly ushort[] _blockLiterals = ArrayPool<ushort>.Shared.Rent(BlockSymbolLimit);
    private readonly ushort[] _blockDistances = ArrayPool<ushort>.Shared.Rent(BlockSymbolLimit);

    private readonly int[] _literalFrequencies = new int[286];
    private readonly int[] _distanceFrequencies = new int[30];
    private readonly byte[] _literalLengths = new byte[286];
    private readonly byte[] _distanceLengths = new byte[30];
    private readonly ushort[] _literalCodes = new ushort[286];
    private readonly ushort[] _distanceCodes = new ushort[30];

    private readonly int[] _codeLengthFrequencies = new int[19];
    private readonly byte[] _codeLengthLengths = new byte[19];
    private readonly ushort[] _codeLengthCodes = new ushort[19];
    private readonly byte[] _repeatSymbols = new byte[286 + 30];
    private readonly byte[] _repeatExtra = new byte[286 + 30];

    private int _repeatCount;
    private int _blockCount;
    private int _blockStart;
    private int _blockBytes;
    private int _inserted;
    private bool _returned;

    private DeflateEncoder(DeflateBitWriter bitWriter)
    {
        _writer = bitWriter;

        // -1 is "no position here", and a rented table arrives holding whatever its last tenant
        // left, so this fill is load-bearing rather than tidiness: it is what makes the output a
        // function of the input alone. Only the prefix the encoder indexes is filled, because the
        // rent may have handed back a longer array.
        _head.AsSpan(0, HashSize).Fill(-1);
        _prev.AsSpan(0, MaxDistance).Fill(-1);

        // _blockLiterals and _blockDistances are deliberately NOT cleared. AddLiteral and AddMatch
        // write slot _blockCount and then increment it, and every reader walks [0, _blockCount),
        // so a slot is written before it is read; FlushBlock retires the table by resetting
        // _blockCount rather than by clearing it. Whatever the previous tenant left is unreachable.
    }

    /// <summary>
    /// Returns the four rented tables. Calling it twice is a no-op; using the encoder afterwards is
    /// not supported, and <see cref="CompressZlib"/> is the only caller.
    /// </summary>
    public void Dispose()
    {
        if (_returned)
        {
            return;
        }

        _returned = true;

        // clearArray: false throughout. The two hash tables are filled with -1 on rent, so the
        // constructor already pays for the only clearing that changes an outcome and paying again
        // here would be 65 536 wasted writes per stream. The two block tables carry symbol indices
        // derived from the input, which stay visible to the next tenant of this process's pool —
        // the same trade every ArrayPool user in the framework makes, and there is no boundary
        // between those tenants that a clear would defend.
        ArrayPool<int>.Shared.Return(_head);
        ArrayPool<int>.Shared.Return(_prev);
        ArrayPool<ushort>.Shared.Return(_blockLiterals);
        ArrayPool<ushort>.Shared.Return(_blockDistances);
    }

    /// <summary>
    /// Compresses <paramref name="data"/> into a zlib stream (RFC 1950), which is what PDF's
    /// <c>FlateDecode</c> filter reads (ISO 32000-1 §7.4.4).
    /// </summary>
    /// <param name="data">The bytes to compress; may be empty.</param>
    /// <param name="checkpoint">As <see cref="PinnedDeflate.CompressZlib"/> takes it.</param>
    /// <returns>The zlib stream: two header bytes, the deflate data, and a big-endian Adler-32.</returns>
    internal static byte[] CompressZlib(ReadOnlySpan<byte> data, Action? checkpoint = null)
    {
        DeflateBitWriter sink = new(Math.Max(64, data.Length / 2));

        // CMF: CM = 8 (deflate), CINFO = 7 (the 32 KiB window MaxDistance uses).
        // FLG: FLEVEL = 2 ("default algorithm" — FlateSettings.Level), FDICT = 0, and FCHECK
        // chosen so that CMF*256 + FLG is a multiple of 31. That is the familiar 0x78 0x9C.
        sink.WriteByte(0x78);
        sink.WriteByte(0x9C);

        using DeflateEncoder encoder = new(sink);
        encoder.Run(data, checkpoint);

        sink.AlignToByte();

        uint adler = Adler32(data);
        sink.WriteByte((byte)(adler >> 24));
        sink.WriteByte((byte)(adler >> 16));
        sink.WriteByte((byte)(adler >> 8));
        sink.WriteByte((byte)adler);

        return sink.ToArray();
    }

    /// <summary>RFC 1950 §9's Adler-32 over the uncompressed bytes.</summary>
    /// <param name="data">The uncompressed input.</param>
    /// <returns>The checksum, high half <c>s2</c> and low half <c>s1</c>.</returns>
    internal static uint Adler32(ReadOnlySpan<byte> data)
    {
        const uint modulus = 65521;

        // 5552 is the largest run of bytes that cannot overflow the 32-bit accumulators, so the two
        // modulo operations move out of the inner loop without changing the result.
        const int chunkSize = 5552;

        uint low = 1;
        uint high = 0;

        while (!data.IsEmpty)
        {
            ReadOnlySpan<byte> chunk = data[..Math.Min(chunkSize, data.Length)];
            data = data[chunk.Length..];

            foreach (byte value in chunk)
            {
                low += value;
                high += low;
            }

            low %= modulus;
            high %= modulus;
        }

        return (high << 16) | low;
    }

    private static byte[] BuildFixedLiteralLengths()
    {
        byte[] lengths = new byte[288];
        for (int symbol = 0; symbol < lengths.Length; symbol++)
        {
            lengths[symbol] = symbol switch
            {
                <= 143 => 8,
                <= 255 => 9,
                <= 279 => 7,
                _ => 8,
            };
        }

        return lengths;
    }

    private static byte[] BuildFixedDistanceLengths()
    {
        byte[] lengths = new byte[32];
        Array.Fill(lengths, (byte)5);
        return lengths;
    }

    private static ushort[] BuildCodesFor(byte[] lengths, int maxBits)
    {
        ushort[] codes = new ushort[lengths.Length];
        HuffmanCode.BuildCodes(lengths, maxBits, codes);
        return codes;
    }

    /// <summary>
    /// Inverts a base table into a value-to-code lookup: every value from <c>bases[0]</c> to
    /// <paramref name="highest"/> maps to the index of the largest base not above it.
    /// </summary>
    /// <param name="bases">The first value each code encodes, ascending.</param>
    /// <param name="highest">The largest value the alphabet reaches.</param>
    /// <returns>A table indexed by the value itself.</returns>
    private static byte[] BuildCodeLookup(int[] bases, int highest)
    {
        byte[] lookup = new byte[highest + 1];
        for (int code = 0; code < bases.Length; code++)
        {
            int last = code == bases.Length - 1 ? highest : bases[code + 1] - 1;
            for (int value = bases[code]; value <= last; value++)
            {
                lookup[value] = (byte)code;
            }
        }

        return lookup;
    }

    /// <summary>
    /// Gives an alphabet at least two symbols. A Huffman code over one symbol is incomplete, and
    /// while RFC 1951 §3.2.7 permits exactly that for a lone distance code, the second symbol costs
    /// one bit in the header and removes a decoder-compatibility question from the format entirely.
    /// </summary>
    /// <param name="frequencies">The alphabet's counts, raised in place when fewer than two are used.</param>
    private static void EnsureTwoSymbols(int[] frequencies)
    {
        int used = 0;
        foreach (int frequency in frequencies)
        {
            if (frequency > 0)
            {
                used++;
            }
        }

        for (int symbol = 0; used < 2 && symbol < frequencies.Length; symbol++)
        {
            if (frequencies[symbol] == 0)
            {
                frequencies[symbol] = 1;
                used++;
            }
        }
    }

    private static int HighestUsed(byte[] lengths)
    {
        for (int symbol = lengths.Length - 1; symbol >= 0; symbol--)
        {
            if (lengths[symbol] > 0)
            {
                return symbol;
            }
        }

        return -1;
    }

    /// <summary>Extra bits carried by a code-length-alphabet symbol (RFC 1951 §3.2.7).</summary>
    /// <param name="symbol">A symbol of the 19-entry code-length alphabet.</param>
    /// <returns>The count of extra bits, 0 for a plain length.</returns>
    private static int RepeatExtraBits(int symbol) => symbol switch
    {
        16 => 2,
        17 => 3,
        18 => 7,
        _ => 0,
    };

    private void Run(ReadOnlySpan<byte> data, Action? checkpoint)
    {
        int position = 0;
        int asked = 0;
        while (position < data.Length)
        {
            if (position - asked >= CheckpointInterval)
            {
                asked = position;
                checkpoint?.Invoke();
            }

            int chain = position + MinMatch <= data.Length ? _head[HashAt(data, position)] : -1;
            InsertUpTo(data, position + 1);

            (int length, int distance) = FindMatch(data, position, chain, MinMatch - 1);

            if (length >= MinMatch && length < FlateSettings.MaxLazy && position + 1 < data.Length)
            {
                // Lazy matching: a longer match starting one byte later beats this one, and the
                // byte it displaces costs a literal. Only worth asking while the match in hand is
                // shorter than FlateSettings.MaxLazy.
                int lazyChain = position + 1 + MinMatch <= data.Length ? _head[HashAt(data, position + 1)] : -1;
                InsertUpTo(data, Math.Min(position + 2, data.Length));

                (int lazyLength, int lazyDistance) = FindMatch(data, position + 1, lazyChain, length);
                if (lazyLength > length)
                {
                    AddLiteral(data, data[position]);
                    position++;
                    length = lazyLength;
                    distance = lazyDistance;
                }
            }

            if (length >= MinMatch)
            {
                AddMatch(data, length, distance);
                InsertUpTo(data, Math.Min(position + length, data.Length));
                position += length;
            }
            else
            {
                AddLiteral(data, data[position]);
                position++;
            }
        }

        FlushBlock(data, final: true);
    }

    /// <summary>zlib's three-byte rolling hash, computed from the bytes rather than carried.</summary>
    /// <param name="data">The input.</param>
    /// <param name="position">A position with at least <see cref="MinMatch"/> bytes remaining.</param>
    /// <returns>The hash-table index for the three bytes at <paramref name="position"/>.</returns>
    private static int HashAt(ReadOnlySpan<byte> data, int position) =>
        ((data[position] << 10) ^ (data[position + 1] << 5) ^ data[position + 2]) & HashMask;

    /// <summary>
    /// Records every position below <paramref name="end"/> in its hash chain, exactly once. The
    /// "exactly once" is load-bearing: a position inserted twice would point its chain slot at a
    /// value that is not smaller than itself, and the walk in <see cref="FindMatch"/> would not
    /// terminate on the shape it relies on.
    /// </summary>
    /// <param name="data">The input.</param>
    /// <param name="end">One past the last position to insert.</param>
    private void InsertUpTo(ReadOnlySpan<byte> data, int end)
    {
        while (_inserted < end)
        {
            if (_inserted + MinMatch <= data.Length)
            {
                int hash = HashAt(data, _inserted);
                _prev[_inserted & WindowMask] = _head[hash];
                _head[hash] = _inserted;
            }

            _inserted++;
        }
    }

    /// <summary>
    /// Walks a hash chain for the longest match strictly longer than <paramref name="minimum"/>.
    /// </summary>
    /// <param name="data">The input.</param>
    /// <param name="position">Where the match would start.</param>
    /// <param name="chain">The first candidate position, or -1 for none.</param>
    /// <param name="minimum">The length to beat; a match of exactly this length is not reported.</param>
    /// <returns>The match, or <c>(0, 0)</c> when nothing beats <paramref name="minimum"/>.</returns>
    private (int Length, int Distance) FindMatch(ReadOnlySpan<byte> data, int position, int chain, int minimum)
    {
        int maxLength = Math.Min(MaxMatch, data.Length - position);
        if (maxLength < MinMatch)
        {
            return (0, 0);
        }

        int best = minimum;
        int bestDistance = 0;
        int limit = position > MaxDistance ? position - MaxDistance : 0;
        int remaining = minimum >= FlateSettings.GoodLength ? FlateSettings.MaxChain >> 2 : FlateSettings.MaxChain;

        int candidate = chain;
        while (candidate >= limit && remaining > 0)
        {
            remaining--;

            int length = 0;
            while (length < maxLength && data[candidate + length] == data[position + length])
            {
                length++;
            }

            if (length > best)
            {
                best = length;
                bestDistance = position - candidate;

                if (best >= FlateSettings.NiceLength)
                {
                    break;
                }
            }

            int next = _prev[candidate & WindowMask];
            if (next >= candidate)
            {
                break;
            }

            candidate = next;
        }

        return bestDistance == 0 ? (0, 0) : (best, bestDistance);
    }

    private void AddLiteral(ReadOnlySpan<byte> data, byte value)
    {
        _blockLiterals[_blockCount] = value;
        _blockDistances[_blockCount] = 0;
        _blockCount++;
        _blockBytes++;
        FlushIfFull(data);
    }

    private void AddMatch(ReadOnlySpan<byte> data, int length, int distance)
    {
        _blockLiterals[_blockCount] = (ushort)length;
        _blockDistances[_blockCount] = (ushort)distance;
        _blockCount++;
        _blockBytes += length;
        FlushIfFull(data);
    }

    /// <summary>
    /// Closes the block once either bound is reached. The byte bound is checked after the symbol
    /// rather than before, so a block can overshoot <see cref="BlockByteLimit"/> by at most one
    /// match — which is why that constant sits below <see cref="MaxStoredBlock"/> by more than
    /// <see cref="MaxMatch"/>, and why the stored form is always available.
    /// </summary>
    /// <param name="data">The input, needed only if a stored block is the cheapest form.</param>
    private void FlushIfFull(ReadOnlySpan<byte> data)
    {
        if (_blockCount >= BlockSymbolLimit || _blockBytes >= BlockByteLimit)
        {
            FlushBlock(data, final: false);
        }
    }

    private void FlushBlock(ReadOnlySpan<byte> data, bool final)
    {
        Array.Clear(_literalFrequencies);
        Array.Clear(_distanceFrequencies);

        for (int i = 0; i < _blockCount; i++)
        {
            int distance = _blockDistances[i];
            if (distance == 0)
            {
                _literalFrequencies[_blockLiterals[i]]++;
            }
            else
            {
                _literalFrequencies[257 + LengthCodeOf[_blockLiterals[i]]]++;
                _distanceFrequencies[DistanceCodeOf[distance]]++;
            }
        }

        _literalFrequencies[EndOfBlock]++;
        EnsureTwoSymbols(_literalFrequencies);
        EnsureTwoSymbols(_distanceFrequencies);

        HuffmanCode.BuildLengths(_literalFrequencies, MaxCodeBits, _literalLengths);
        HuffmanCode.BuildLengths(_distanceFrequencies, MaxCodeBits, _distanceLengths);

        int hlit = Math.Max(257, HighestUsed(_literalLengths) + 1);
        int hdist = HighestUsed(_distanceLengths) + 1;

        BuildRepeatSequence(hlit, hdist);
        HuffmanCode.BuildLengths(_codeLengthFrequencies, MaxCodeLengthBits, _codeLengthLengths);
        int hclen = CodeLengthEntryCount();

        long dynamicBits = 3 + 5 + 5 + 4 + (3L * hclen)
            + RepeatSequenceBits()
            + PayloadBits(_literalLengths, _distanceLengths);

        long fixedBits = 3 + PayloadBits(FixedLiteralLengths, FixedDistanceLengths);

        long storedBits = long.MaxValue;
        if (_blockBytes <= MaxStoredBlock)
        {
            long padding = (8 - ((_writer.BitPosition + 3) % 8)) % 8;
            storedBits = 3 + padding + 32 + (8L * _blockBytes);
        }

        if (storedBits <= fixedBits && storedBits <= dynamicBits)
        {
            WriteStoredBlock(data, final);
        }
        else if (fixedBits <= dynamicBits)
        {
            _writer.WriteBits(final ? 1 : 0, 1);
            _writer.WriteBits(1, 2);
            WritePayload(FixedLiteralCodes, FixedLiteralLengths, FixedDistanceCodes, FixedDistanceLengths);
        }
        else
        {
            _writer.WriteBits(final ? 1 : 0, 1);
            _writer.WriteBits(2, 2);
            WriteDynamicHeader(hlit, hdist, hclen);
            WritePayload(_literalCodes, _literalLengths, _distanceCodes, _distanceLengths);
        }

        _blockStart += _blockBytes;
        _blockBytes = 0;
        _blockCount = 0;
    }

    private void WriteStoredBlock(ReadOnlySpan<byte> data, bool final)
    {
        _writer.WriteBits(final ? 1 : 0, 1);
        _writer.WriteBits(0, 2);
        _writer.AlignToByte();

        int length = _blockBytes;
        _writer.WriteByte((byte)length);
        _writer.WriteByte((byte)(length >> 8));
        _writer.WriteByte((byte)~length);
        _writer.WriteByte((byte)(~length >> 8));
        _writer.WriteBytes(data.Slice(_blockStart, length));
    }

    private void WriteDynamicHeader(int hlit, int hdist, int hclen)
    {
        _writer.WriteBits(hlit - 257, 5);
        _writer.WriteBits(hdist - 1, 5);
        _writer.WriteBits(hclen - 4, 4);

        for (int i = 0; i < hclen; i++)
        {
            _writer.WriteBits(_codeLengthLengths[CodeLengthOrder[i]], 3);
        }

        HuffmanCode.BuildCodes(_codeLengthLengths, MaxCodeLengthBits, _codeLengthCodes);

        for (int i = 0; i < _repeatCount; i++)
        {
            int symbol = _repeatSymbols[i];
            _writer.WriteBits(_codeLengthCodes[symbol], _codeLengthLengths[symbol]);

            int extra = RepeatExtraBits(symbol);
            if (extra > 0)
            {
                _writer.WriteBits(_repeatExtra[i], extra);
            }
        }

        HuffmanCode.BuildCodes(_literalLengths, MaxCodeBits, _literalCodes);
        HuffmanCode.BuildCodes(_distanceLengths, MaxCodeBits, _distanceCodes);
    }

    private void WritePayload(ushort[] litCodes, byte[] litLengths, ushort[] distCodes, byte[] distLengths)
    {
        for (int i = 0; i < _blockCount; i++)
        {
            int value = _blockLiterals[i];
            int distance = _blockDistances[i];

            if (distance == 0)
            {
                _writer.WriteBits(litCodes[value], litLengths[value]);
                continue;
            }

            int lengthCode = LengthCodeOf[value];
            _writer.WriteBits(litCodes[257 + lengthCode], litLengths[257 + lengthCode]);
            if (LengthExtra[lengthCode] > 0)
            {
                _writer.WriteBits(value - LengthBase[lengthCode], LengthExtra[lengthCode]);
            }

            int distanceCode = DistanceCodeOf[distance];
            _writer.WriteBits(distCodes[distanceCode], distLengths[distanceCode]);
            if (DistanceExtra[distanceCode] > 0)
            {
                _writer.WriteBits(distance - DistanceBase[distanceCode], DistanceExtra[distanceCode]);
            }
        }

        _writer.WriteBits(litCodes[EndOfBlock], litLengths[EndOfBlock]);
    }

    private long PayloadBits(byte[] litLengths, byte[] distLengths)
    {
        long bits = litLengths[EndOfBlock];

        for (int i = 0; i < _blockCount; i++)
        {
            int value = _blockLiterals[i];
            int distance = _blockDistances[i];

            if (distance == 0)
            {
                bits += litLengths[value];
                continue;
            }

            int lengthCode = LengthCodeOf[value];
            bits += litLengths[257 + lengthCode] + LengthExtra[lengthCode];

            int distanceCode = DistanceCodeOf[distance];
            bits += distLengths[distanceCode] + DistanceExtra[distanceCode];
        }

        return bits;
    }

    /// <summary>
    /// Run-length encodes the two length tables into the code-length alphabet (RFC 1951 §3.2.7) and
    /// counts what it produced, which is what the alphabet's own Huffman code is built from.
    /// </summary>
    /// <param name="hlit">How many literal/length lengths the header declares.</param>
    /// <param name="hdist">How many distance lengths the header declares.</param>
    private void BuildRepeatSequence(int hlit, int hdist)
    {
        Array.Clear(_codeLengthFrequencies);
        _repeatCount = 0;

        int total = hlit + hdist;
        int index = 0;
        while (index < total)
        {
            int current = LengthAt(index, hlit);

            int run = 1;
            while (index + run < total && LengthAt(index + run, hlit) == current)
            {
                run++;
            }

            index += run;

            if (current == 0)
            {
                while (run >= 11)
                {
                    int take = Math.Min(run, 138);
                    AddRepeat(18, take - 11);
                    run -= take;
                }

                while (run >= 3)
                {
                    int take = Math.Min(run, 10);
                    AddRepeat(17, take - 3);
                    run -= take;
                }
            }
            else
            {
                AddRepeat(current, 0);
                run--;

                while (run >= 3)
                {
                    int take = Math.Min(run, 6);
                    AddRepeat(16, take - 3);
                    run -= take;
                }
            }

            while (run > 0)
            {
                AddRepeat(current, 0);
                run--;
            }
        }
    }

    private int LengthAt(int index, int hlit) =>
        index < hlit ? _literalLengths[index] : _distanceLengths[index - hlit];

    private void AddRepeat(int symbol, int extra)
    {
        _repeatSymbols[_repeatCount] = (byte)symbol;
        _repeatExtra[_repeatCount] = (byte)extra;
        _repeatCount++;
        _codeLengthFrequencies[symbol]++;
    }

    private long RepeatSequenceBits()
    {
        long bits = 0;
        for (int i = 0; i < _repeatCount; i++)
        {
            int symbol = _repeatSymbols[i];
            bits += _codeLengthLengths[symbol] + RepeatExtraBits(symbol);
        }

        return bits;
    }

    private int CodeLengthEntryCount()
    {
        for (int i = CodeLengthOrder.Length - 1; i >= 4; i--)
        {
            if (_codeLengthLengths[CodeLengthOrder[i]] > 0)
            {
                return i + 1;
            }
        }

        return 4;
    }
}
