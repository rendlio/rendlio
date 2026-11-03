namespace Rendlio.Render.Pdf;

/// <summary>
/// Builds the depth-limited canonical Huffman codes RFC 1951 §3.2.2 defines.
/// </summary>
/// <remarks>
/// <para>
/// <b>Depth limiting is done by halving frequencies, and the reason is that it cannot go wrong.</b>
/// Deflate caps a code at 15 bits (7 for the code-length alphabet), and an optimal Huffman tree over
/// a skewed block can exceed that. The usual repair — clamp the over-long lengths and then shuffle
/// <c>bl_count</c> until the Kraft sum comes back to one — has a failure mode that is silent: a
/// repair step whose granularity overshoots leaves an <i>incomplete</i> code, which is a prefix code
/// no decoder will accept, and nothing about the emitted block says so. Halving every frequency and
/// rebuilding avoids the question entirely: the result is always a real Huffman tree, so it is
/// always complete, and each pass narrows the dynamic range until the tree fits. It terminates
/// because <c>(f + 1) / 2</c> never reaches zero and reaches one, and a tree over equal weights is
/// balanced — 9 levels for the 288-symbol alphabet, 5 for the 19-symbol one. The cost is a few
/// rebuilds of a ≤288-symbol tree on the rare block that needs them, and slightly worse compression
/// on exactly those blocks.
/// </para>
/// <para>
/// <b>Every tie is broken by symbol index</b> — the sort is by (weight, symbol) and the two-queue
/// merge prefers a leaf on equality — so one input has one output, on every host. That is FS-00 §3
/// R4 at the level where it is actually decided.
/// </para>
/// </remarks>
internal static class HuffmanCode
{
    /// <summary>
    /// Fills <paramref name="lengths"/> with code lengths for <paramref name="frequencies"/>, none
    /// longer than <paramref name="maxBits"/>. Unused symbols get length 0.
    /// </summary>
    /// <param name="frequencies">Per-symbol counts; zero means the symbol is not in the block.</param>
    /// <param name="maxBits">The RFC 1951 cap: 15 for the two payload alphabets, 7 for the code-length alphabet.</param>
    /// <param name="lengths">Receives one length per symbol. Must be as long as <paramref name="frequencies"/>.</param>
    internal static void BuildLengths(int[] frequencies, int maxBits, byte[] lengths)
    {
        Array.Clear(lengths, 0, lengths.Length);

        int used = 0;
        for (int symbol = 0; symbol < frequencies.Length; symbol++)
        {
            if (frequencies[symbol] > 0)
            {
                used++;
            }
        }

        if (used == 0)
        {
            return;
        }

        int[] symbols = new int[used];
        long[] weights = new long[used];
        int next = 0;
        for (int symbol = 0; symbol < frequencies.Length; symbol++)
        {
            if (frequencies[symbol] > 0)
            {
                symbols[next] = symbol;
                weights[next] = frequencies[symbol];
                next++;
            }
        }

        if (used == 1)
        {
            // A one-symbol alphabet has no two-way split to encode. RFC 1951 §3.2.7 admits exactly
            // this for the distance alphabet — "a single code length of one, with one unused code"
            // — and DeflateEncoder never lets it happen for the literal/length alphabet.
            lengths[symbols[0]] = 1;
            return;
        }

        // Ascending by weight, then by symbol — the symbol key is what makes the order total.
        SortByWeightThenSymbol(weights, symbols);

        byte[] depths = new byte[used];
        while (true)
        {
            ComputeDepths(weights, depths);

            int deepest = 0;
            foreach (byte depth in depths)
            {
                if (depth > deepest)
                {
                    deepest = depth;
                }
            }

            if (deepest <= maxBits)
            {
                break;
            }

            for (int i = 0; i < weights.Length; i++)
            {
                weights[i] = (weights[i] + 1) / 2;
            }

            // Halving can make neighbours equal but never reorders them, so the array stays sorted
            // and the (weight, symbol) tie-break stays the one the first sort established.
        }

        for (int i = 0; i < used; i++)
        {
            lengths[symbols[i]] = depths[i];
        }
    }

    /// <summary>
    /// Turns code lengths into canonical codes, each already bit-reversed so that
    /// <see cref="DeflateBitWriter.WriteBits"/> emits it most-significant-bit first.
    /// </summary>
    /// <param name="lengths">One length per symbol; 0 for symbols not in the code.</param>
    /// <param name="maxBits">The cap the lengths were built under.</param>
    /// <param name="codes">Receives one reversed code per symbol. Must be as long as <paramref name="lengths"/>.</param>
    internal static void BuildCodes(byte[] lengths, int maxBits, ushort[] codes)
    {
        Array.Clear(codes, 0, codes.Length);

        Span<int> countPerLength = stackalloc int[maxBits + 1];
        countPerLength.Clear();
        foreach (byte length in lengths)
        {
            if (length > 0)
            {
                countPerLength[length]++;
            }
        }

        Span<int> nextCode = stackalloc int[maxBits + 1];
        nextCode.Clear();
        int code = 0;
        for (int bits = 1; bits <= maxBits; bits++)
        {
            code = (code + countPerLength[bits - 1]) << 1;
            nextCode[bits] = code;
        }

        for (int symbol = 0; symbol < lengths.Length; symbol++)
        {
            int length = lengths[symbol];
            if (length > 0)
            {
                codes[symbol] = Reverse((ushort)nextCode[length], length);
                nextCode[length]++;
            }
        }
    }

    /// <summary>Reverses the low <paramref name="bits"/> bits of <paramref name="value"/>.</summary>
    /// <param name="value">The canonical code, most significant bit first.</param>
    /// <param name="bits">The code's length.</param>
    /// <returns>The same code with its bit order reversed.</returns>
    internal static ushort Reverse(ushort value, int bits)
    {
        int result = 0;
        for (int i = 0; i < bits; i++)
        {
            result = (result << 1) | ((value >> i) & 1);
        }

        return (ushort)result;
    }

    /// <summary>
    /// The classic two-queue Huffman build. Leaves arrive sorted, and internal nodes are created in
    /// non-decreasing weight order, so neither queue ever needs a heap and the merge order is fixed
    /// by construction.
    /// </summary>
    /// <param name="weights">Leaf weights, ascending, at least two of them.</param>
    /// <param name="depths">Receives each leaf's depth in the finished tree.</param>
    private static void ComputeDepths(long[] weights, byte[] depths)
    {
        int leaves = weights.Length;
        int nodes = (2 * leaves) - 1;
        long[] nodeWeight = new long[nodes];
        int[] parent = new int[nodes];

        for (int i = 0; i < leaves; i++)
        {
            nodeWeight[i] = weights[i];
        }

        Array.Fill(parent, -1);

        int nextLeaf = 0;
        int nextInternal = leaves;
        for (int created = leaves; created < nodes; created++)
        {
            int first = TakeSmallest(nodeWeight, leaves, created, ref nextLeaf, ref nextInternal);
            int second = TakeSmallest(nodeWeight, leaves, created, ref nextLeaf, ref nextInternal);

            nodeWeight[created] = nodeWeight[first] + nodeWeight[second];
            parent[first] = created;
            parent[second] = created;
        }

        for (int i = 0; i < leaves; i++)
        {
            int depth = 0;
            for (int node = i; parent[node] >= 0; node = parent[node])
            {
                depth++;
            }

            depths[i] = (byte)depth;
        }
    }

    /// <summary>
    /// Pops the lighter of the two queue heads. A leaf wins an exact tie, which is what keeps the
    /// merge order a function of the input alone.
    /// </summary>
    /// <param name="nodeWeight">Weights of every node created so far.</param>
    /// <param name="leaves">How many of the leading entries are leaves.</param>
    /// <param name="created">The index being filled, i.e. one past the last internal node.</param>
    /// <param name="nextLeaf">The leaf queue's head; advanced when a leaf is taken.</param>
    /// <param name="nextInternal">The internal queue's head; advanced when an internal node is taken.</param>
    /// <returns>The index of the node taken.</returns>
    private static int TakeSmallest(long[] nodeWeight, int leaves, int created, ref int nextLeaf, ref int nextInternal)
    {
        bool internalAvailable = nextInternal < created;
        if (nextLeaf < leaves && (!internalAvailable || nodeWeight[nextLeaf] <= nodeWeight[nextInternal]))
        {
            return nextLeaf++;
        }

        return nextInternal++;
    }

    /// <summary>
    /// Orders the two parallel arrays ascending by weight and, within an equal weight, by symbol.
    /// </summary>
    /// <param name="weights">Leaf weights, reordered in place.</param>
    /// <param name="symbols">The symbol each weight belongs to, reordered with it.</param>
    private static void SortByWeightThenSymbol(long[] weights, int[] symbols)
    {
        // Insertion sort: the caller assembles both arrays in ascending symbol order, so this is
        // already stable on the second key and only the first key has work to do. n <= 288.
        for (int i = 1; i < weights.Length; i++)
        {
            long weight = weights[i];
            int symbol = symbols[i];
            int j = i - 1;
            while (j >= 0 && (weights[j] > weight || (weights[j] == weight && symbols[j] > symbol)))
            {
                weights[j + 1] = weights[j];
                symbols[j + 1] = symbols[j];
                j--;
            }

            weights[j + 1] = weight;
            symbols[j + 1] = symbol;
        }
    }
}
