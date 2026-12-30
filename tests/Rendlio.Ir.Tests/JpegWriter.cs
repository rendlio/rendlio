namespace Rendlio.Ir.Tests;

/// <summary>
/// A minimal baseline-sequential JPEG <em>encoder</em>: whole files carrying coefficient blocks a
/// test chose, so that what the decoder produces can be checked against ITU-T T.81's own arithmetic
/// rather than against another decoder's opinion.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why this exists beside <see cref="JpegBuilder"/>, which already assembles JPEGs.</b> That one
/// stops at <c>SOS</c>, which is all <see cref="ImageHeader"/> reads and almost none of what a
/// pixel decode does. Two claims need entropy-coded blocks and cannot be made without them: that
/// the inverse DCT is §A.3.3's transform and not merely a stable one
/// (<c>JpegInverseDctTests</c>), and that a three-component frame with component identifiers
/// <c>'R'</c>, <c>'G'</c>, <c>'B'</c> and no <c>APP14</c> passes its samples through
/// (<c>JpegColourRuleTests</c>). Neither shape exists in <c>spec/jpeg-cases/</c> and neither could:
/// the corpus is what a real encoder writes, and no real encoder emits an isolated basis function
/// or omits the marker it also writes.
/// </para>
/// <para>
/// <b>It is not an oracle and must never become one.</b> Nothing here is compared against anything
/// this file produced — the expectations the tests assert are computed from the format's own
/// formulas in <see cref="double"/>, and this writer's only job is to get a chosen coefficient into
/// the decoder. That is the same rule <see cref="RasterParts"/> states from the other side: a
/// decoder held to a generator in this repository would be held to nothing. The committed corpus is
/// where the real-encoder evidence lives.
/// </para>
/// <para>
/// <b>Two deliberately trivial Huffman tables, so the encoding step cannot be where a test fails.</b>
/// The DC table is sixteen codes of length four, values 0–15 in order, so §C.2's canonical
/// assignment makes the code for magnitude category <c>t</c> exactly <c>t</c> in four bits — a
/// complete tree at that length, 16 = 2⁴, which is the boundary <c>BuildHuffmanTable</c>'s
/// over-subscription check sits exactly on, so it also exercises that check's admitting arm. The AC
/// table is 255 codes of length eight, values 0x00–0xFE in order, so the code for a run/size byte is
/// that byte. Two hundred and fifty-five rather than 256 because <c>BITS</c> is a byte per length
/// and the format cannot spell 256 in one; the value left uncoded is 0xFF, a run of fifteen at
/// magnitude category fifteen, which <see cref="Entropy"/> never emits and asserts it never emits.
/// No frequency analysis, no optimisation, and the files are a few hundred bytes.
/// </para>
/// <para>
/// <b>Every quantization table written here is all ones</b>, so a stored coefficient and its
/// dequantized value are the same number and a test states one thing rather than two.
/// </para>
/// </remarks>
internal static class JpegWriter
{
    /// <summary>One block's coefficient count.</summary>
    private const int BlockSamples = 64;

    /// <summary>T.81 Figure A.6's zig-zag sequence, as indices into the natural row-major block.</summary>
    private static ReadOnlySpan<byte> ZigZag =>
    [
        0, 1, 8, 16, 9, 2, 3, 10,
        17, 24, 32, 25, 18, 11, 4, 5,
        12, 19, 26, 33, 40, 48, 41, 34,
        27, 20, 13, 6, 7, 14, 21, 28,
        35, 42, 49, 56, 57, 50, 43, 36,
        29, 22, 15, 23, 30, 37, 44, 51,
        58, 59, 52, 45, 38, 31, 39, 46,
        53, 60, 61, 54, 47, 55, 62, 63,
    ];

    /// <summary>
    /// A single-component 8 × 8 baseline JPEG carrying one chosen coefficient block.
    /// </summary>
    /// <param name="coefficients">
    /// The 64 quantized coefficients in <b>natural</b> row-major order — index <c>(v * 8) + u</c> is
    /// T.81's <c>S(v, u)</c>. The quantization table is all ones, so these are also the dequantized
    /// values the inverse transform sees.
    /// </param>
    /// <returns>The file.</returns>
    internal static byte[] OneBlock(ReadOnlySpan<int> coefficients) =>
        Frame([[.. coefficients]], [1], adobeTransform: null);

    /// <summary>
    /// A three-component 8 × 8 baseline JPEG, one block each, with the component identifiers and
    /// the optional Adobe marker a colour-rule test needs.
    /// </summary>
    /// <param name="dc">One DC coefficient per component; every AC coefficient is zero.</param>
    /// <param name="componentIds">The three <c>Ci</c> values the frame header declares.</param>
    /// <param name="adobeTransform">
    /// The <c>APP14</c> Adobe transform flag, or <see langword="null"/> to omit the segment
    /// entirely — which is the only way the component-identifier rule is reached at all.
    /// </param>
    /// <returns>The file.</returns>
    internal static byte[] ThreeComponentDcOnly(
        ReadOnlySpan<int> dc,
        ReadOnlySpan<int> componentIds,
        int? adobeTransform)
    {
        int[][] blocks = new int[dc.Length][];
        for (int index = 0; index < dc.Length; index++)
        {
            blocks[index] = new int[BlockSamples];
            blocks[index][0] = dc[index];
        }

        return Frame(blocks, [.. componentIds], adobeTransform);
    }

    /// <summary>
    /// A baseline JPEG of one interleaved MCU whose components are sampled at different rates, every
    /// block flat: the frame is as many blocks across and down as the largest factors say.
    /// </summary>
    /// <param name="factors">Each component's <c>Hi</c> and <c>Vi</c>, in frame order.</param>
    /// <param name="dc">Each component's DC coefficients, one per block, left to right and top to bottom.</param>
    /// <returns>The file.</returns>
    internal static byte[] Sampled((int H, int V)[] factors, int[][] dc)
    {
        List<int[]> blocks = [];
        foreach (int[] component in dc)
        {
            // The coded value is the difference from the component's previous block (T.81 §F.1.1.5.1).
            int previous = 0;
            foreach (int value in component)
            {
                int[] block = new int[BlockSamples];
                block[0] = value - previous;
                previous = value;
                blocks.Add(block);
            }
        }

        return Frame([.. blocks], [.. Enumerable.Range(1, factors.Length)], adobeTransform: null, factors);
    }

    /// <summary>Assembles the whole file around one interleaved MCU.</summary>
    /// <param name="blocks">The MCU's coefficient blocks, in the order the scan codes them.</param>
    /// <param name="componentIds">The <c>Ci</c> values.</param>
    /// <param name="adobeTransform">The <c>APP14</c> transform flag, or null for no segment.</param>
    /// <param name="factors">Each component's sampling factors, or null for 1 × 1 throughout.</param>
    /// <returns>The file.</returns>
    private static byte[] Frame(
        int[][] blocks,
        int[] componentIds,
        int? adobeTransform,
        (int H, int V)[]? factors = null)
    {
        int count = componentIds.Length;
        factors ??= [.. componentIds.Select(static _ => (1, 1))];

        List<byte> quantization = [0x00];
        for (int index = 0; index < BlockSamples; index++)
        {
            quantization.Add(1);
        }

        List<byte[]> parts = [];
        if (adobeTransform is { } transform)
        {
            parts.Add(JpegBuilder.Adobe((byte)transform));
        }

        parts.Add(JpegBuilder.Segment(JpegBuilder.Dqt, [.. quantization]));
        parts.Add(FrameHeader(componentIds, factors));
        parts.Add(JpegBuilder.Segment(JpegBuilder.Dht, [.. DcTable()]));
        parts.Add(JpegBuilder.Segment(JpegBuilder.Dht, [.. AcTable()]));

        // The scan header: every component, both selectors zero, the whole block at full precision.
        List<byte> scan = [(byte)count];
        foreach (int id in componentIds)
        {
            scan.AddRange([(byte)id, 0x00]);
        }

        scan.AddRange([0x00, 0x3F, 0x00]);
        parts.Add(JpegBuilder.Segment(JpegBuilder.Sos, [.. scan]));
        parts.Add(Entropy(blocks));

        return JpegBuilder.File([.. parts]);
    }

    /// <summary>An <c>SOF0</c> for a frame of exactly one MCU.</summary>
    /// <param name="componentIds">The <c>Ci</c> values.</param>
    /// <param name="factors">Each component's sampling factors.</param>
    /// <returns>The segment.</returns>
    private static byte[] FrameHeader(int[] componentIds, (int H, int V)[] factors)
    {
        int width = 8 * factors.Max(static factor => factor.H);
        int height = 8 * factors.Max(static factor => factor.V);
        List<byte> payload = [8, 0, (byte)height, 0, (byte)width, (byte)componentIds.Length];
        for (int index = 0; index < componentIds.Length; index++)
        {
            payload.AddRange([(byte)componentIds[index], (byte)((factors[index].H << 4) | factors[index].V), 0x00]);
        }

        return JpegBuilder.Segment(JpegBuilder.Sof0, [.. payload]);
    }

    /// <summary>The DC table: sixteen codes of length four, values 0–15.</summary>
    /// <returns>The <c>DHT</c> payload.</returns>
    private static List<byte> DcTable()
    {
        List<byte> table = [0x00, 0, 0, 0, 16, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
        for (byte value = 0; value < 16; value++)
        {
            table.Add(value);
        }

        return table;
    }

    /// <summary>The AC table: 256 codes of length eight, values 0x00–0xFF.</summary>
    /// <returns>The <c>DHT</c> payload.</returns>
    private static List<byte> AcTable()
    {
        List<byte> table = [0x10, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];

        // BITS[8] cannot hold 256 in one byte, so the 256 codes are declared as 255 of length eight
        // plus the one that would not fit — which the format cannot express. Declare 255 instead and
        // leave value 0xFF uncoded: no block below ever emits it, because a run/size byte of 0xFF
        // is a run of 15 with a magnitude category of 15, and this writer emits ZRL (0xF0) for runs.
        table[8] = 255;
        for (int value = 0; value < 255; value++)
        {
            table.Add((byte)value);
        }

        return table;
    }

    /// <summary>Codes every block of the one MCU, most significant bit first, with byte stuffing.</summary>
    /// <param name="blocks">One block per component.</param>
    /// <returns>The entropy-coded segment.</returns>
    private static byte[] Entropy(int[][] blocks)
    {
        List<byte> output = [];
        int buffer = 0;
        int bits = 0;

        void Emit(int value, int width)
        {
            for (int bit = width - 1; bit >= 0; bit--)
            {
                buffer = (buffer << 1) | ((value >> bit) & 1);
                bits++;
                if (bits != 8)
                {
                    continue;
                }

                output.Add((byte)buffer);

                // T.81 §B.1.1.5: a literal FF inside the entropy-coded data is written FF 00.
                if (buffer == 0xFF)
                {
                    output.Add(0x00);
                }

                buffer = 0;
                bits = 0;
            }
        }

        foreach (int[] block in blocks)
        {
            // Block zero is the difference from the component's predictor, which starts at zero: the
            // coefficient itself for a component of one block, and Sampled's own subtraction otherwise.
            int category = Category(block[0]);
            Emit(category, 4);
            if (category > 0)
            {
                Emit(Receive(block[0], category), category);
            }

            int run = 0;
            for (int k = 1; k < BlockSamples; k++)
            {
                int value = block[ZigZag[k]];
                if (value == 0)
                {
                    run++;
                    continue;
                }

                while (run > 15)
                {
                    Emit(0xF0, 8);
                    run -= 16;
                }

                int size = Category(value);

                // 0xFF is the one run/size byte the 255-code table above cannot spell. No test
                // reaches it — it needs a magnitude of 16 384 or more after a run of fifteen — but
                // a future one that did would otherwise emit a code for a value the decoder's table
                // does not carry, and fail somewhere that says nothing about what it was testing.
                Assert.NotEqual(0xFF, (run << 4) | size);
                Emit((run << 4) | size, 8);
                Emit(Receive(value, size), size);
                run = 0;
            }

            if (run > 0)
            {
                Emit(0x00, 8);
            }
        }

        // §F.1.2.1's padding: the final byte is filled with 1 bits, which decode as part of no code
        // because the decoder stops at the block count the frame declares.
        while (bits != 0)
        {
            Emit(1, 1);
        }

        return [.. output];
    }

    /// <summary>T.81 Table F.1's magnitude category: how many bits <c>|value|</c> needs.</summary>
    /// <param name="value">The coefficient or difference.</param>
    /// <returns>The category, 0 for zero.</returns>
    private static int Category(int value)
    {
        int magnitude = Math.Abs(value);
        int size = 0;
        while (magnitude != 0)
        {
            size++;
            magnitude >>= 1;
        }

        return size;
    }

    /// <summary>The bit pattern T.81 §F.1.2.1's EXTEND inverts — the value, biased when negative.</summary>
    /// <param name="value">The coefficient or difference.</param>
    /// <param name="size">Its magnitude category.</param>
    /// <returns>The <c>size</c>-bit pattern to emit.</returns>
    private static int Receive(int value, int size) => value >= 0 ? value : value + (1 << size) - 1;
}
