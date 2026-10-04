namespace Rendlio.Harness;

/// <summary>
/// A hand-written DEFLATE stream (RFC 1951) that inflates to an exact size at an exact,
/// known compression ratio. This is the content source FS-12's <c>SEC/entry-bomb</c> and
/// <c>SEC/total-bomb</c> rows need: an entry that inflates past a byte cap while staying
/// *under* the compression-ratio cap, so the guard that stops it can only be the byte
/// counter (W8013/W8003) and never the ratio guard (W8004).
/// </summary>
/// <remarks>
/// <para><b>Why not <c>DeflateStream</c>.</b> Compressing a buffer would make the achieved
/// ratio a property of whichever zlib the runtime ships. A compressor that got better would
/// push these fixtures over 1000:1 and silently convert them into W8004 tests — green, and
/// no longer testing what they were written for. The encoding here is fixed by this file,
/// so the ratio is arithmetic rather than an observation. It also costs no memory: a 512 MiB
/// bomb is built by writing 5 MiB of bits, never by materialising 512 MiB to compress.</para>
/// <para><b>The encoding.</b> One fixed-Huffman block (BTYPE=01) holding
/// <see cref="MatchDistance"/> literals followed by longest-possible back-references:
/// length 258 (literal/length code 285, 8 bits, no extra bits) at distance 258 (distance
/// code 16, 5 bits, plus 7 extra bits). That is <see cref="BitsPerMatch"/> bits for
/// <see cref="MatchLength"/> bytes — a ratio of 103:1, comfortably inside FS-12 §5's 1000:1
/// default with no room for arithmetic to drift into it. Length equals distance, so every
/// copy is a clean non-overlapping block move and inflating a bomb costs about what
/// <c>memcpy</c> costs.</para>
/// <para>The inflated bytes are all <see cref="Filler"/>. That is the point of the fixture
/// rather than an accident of it: the payload is trivially compressible, and a bomb that
/// wants to defeat a ratio guard simply spends bits it did not have to spend.</para>
/// </remarks>
internal static class DeflateBomb
{
    /// <summary>The byte every inflated bomb is made of.</summary>
    internal const byte Filler = (byte)'A';

    /// <summary>Bytes one back-reference produces — deflate's longest match (RFC 1951 §3.2.5).</summary>
    internal const int MatchLength = 258;

    /// <summary>
    /// Distance each back-reference reaches. Equal to <see cref="MatchLength"/> so the copy
    /// never overlaps its own output, and inside distance code 16's 257–384 range.
    /// </summary>
    internal const int MatchDistance = 258;

    /// <summary>
    /// Bits one back-reference costs: 8 for length code 285, 5 for distance code 16, 7 extra.
    /// With <see cref="MatchLength"/> this fixes the ratio at 258 × 8 ÷ 20 = 103.2:1.
    /// </summary>
    internal const int BitsPerMatch = 20;

    // RFC 1951 §3.2.6, the fixed Huffman table. Literals 0–143 are 8-bit codes starting at
    // 0b00110000; the literal/length codes 280–287 are 8-bit codes starting at 0b11000000;
    // 256–279 are 7-bit codes starting at zero, so end-of-block (256) is seven zero bits.
    private const int LiteralCodeBase = 0b0011_0000;
    private const int LiteralCodeBits = 8;
    private const int MaxLengthCode = 0b1100_0000 + (285 - 280);
    private const int MaxLengthCodeBits = 8;
    private const int EndOfBlockCode = 0;
    private const int EndOfBlockCodeBits = 7;

    // RFC 1951 §3.2.5/§3.2.6: fixed distance codes are 5 bits wide; code 16 covers distances
    // 257–384 and carries the offset from 257 in 7 extra bits.
    private const int DistanceCode = 16;
    private const int DistanceCodeBits = 5;
    private const int DistanceBase = 257;
    private const int DistanceExtraBits = 7;

    // RFC 1951 §3.2.3: BFINAL then BTYPE, and BTYPE=01 is "fixed Huffman codes".
    private const int FinalBlock = 1;
    private const int FixedHuffmanBlockType = 0b01;
    private const int BlockTypeBits = 2;

    /// <summary>
    /// The raw deflate bytes that inflate to exactly <paramref name="uncompressedBytes"/>
    /// bytes of <see cref="Filler"/>.
    /// </summary>
    /// <param name="uncompressedBytes">Bytes the stream must produce.</param>
    /// <returns>The deflate stream, ready to store as an entry payload.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="uncompressedBytes"/> is negative.</exception>
    internal static byte[] Create(long uncompressedBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(uncompressedBytes);

        // A back-reference can only reach bytes already produced, so the first MatchDistance
        // bytes are spelled out; every match after that copies the block before it exactly.
        // What no whole match can cover is spelled out too, at the front with the lead-in, so
        // the matches stay contiguous at the end of the block.
        long literals = Math.Min(uncompressedBytes, MatchDistance);
        long matches = (uncompressedBytes - literals) / MatchLength;
        literals += uncompressedBytes - literals - (matches * MatchLength);

        var writer = new BitWriter(new byte[EncodedLength(literals, matches)]);
        writer.WriteBits(FinalBlock, 1);
        writer.WriteBits(FixedHuffmanBlockType, BlockTypeBits);

        for (long literal = 0; literal < literals; literal++)
        {
            writer.WriteCode(LiteralCodeBase + Filler, LiteralCodeBits);
        }

        for (long match = 0; match < matches; match++)
        {
            writer.WriteCode(MaxLengthCode, MaxLengthCodeBits);
            writer.WriteCode(DistanceCode, DistanceCodeBits);
            writer.WriteBits(MatchDistance - DistanceBase, DistanceExtraBits);
        }

        writer.WriteCode(EndOfBlockCode, EndOfBlockCodeBits);
        return writer.Complete();
    }

    // Every literal costs LiteralCodeBits and every match BitsPerMatch, so the encoded size is
    // arithmetic rather than an observation — which is what lets the buffer be exactly sized
    // and returned without a trimming copy of 5–21 MB. Checked, so a request whose payload
    // could not be held in one array fails here rather than as a negative length below.
    private static int EncodedLength(long literals, long matches)
    {
        long bits = 1 + BlockTypeBits
            + (literals * LiteralCodeBits)
            + (matches * BitsPerMatch)
            + EndOfBlockCodeBits;

        return checked((int)((bits + 7) / 8));
    }

    /// <summary>
    /// A deflate bit sink over an exactly-sized buffer. RFC 1951 §3.1.1: everything but a
    /// Huffman code is packed least-significant bit first, and a Huffman code is packed
    /// most-significant bit of the code first — so <see cref="WriteCode"/> reverses the code
    /// and hands it to the same least-significant-bit-first packer.
    /// </summary>
    private sealed class BitWriter(byte[] output)
    {
        private int _written;
        private uint _pending;
        private int _pendingBits;

        internal void WriteBits(int value, int count)
        {
            _pending |= (uint)value << _pendingBits;
            _pendingBits += count;
            while (_pendingBits >= 8)
            {
                output[_written++] = (byte)_pending;
                _pending >>= 8;
                _pendingBits -= 8;
            }
        }

        internal void WriteCode(int code, int count) => WriteBits(Reverse(code, count), count);

        internal byte[] Complete()
        {
            if (_pendingBits > 0)
            {
                // The trailing bits of the last byte are padding; an inflater stops at the
                // end-of-block code and never reads them.
                output[_written++] = (byte)_pending;
                _pending = 0;
                _pendingBits = 0;
            }

            // The buffer is sized from the same arithmetic that drove the writing, so landing
            // anywhere but the end means the two have diverged — and a spare trailing zero
            // byte would change a fixture's bytes without changing what it inflates to, which
            // is the one failure the round-trip tests could not see.
            if (_written != output.Length)
            {
                throw new InvalidOperationException(
                    $"Wrote {_written} of {output.Length} encoded bytes.");
            }

            return output;
        }

        private static int Reverse(int code, int count)
        {
            int reversed = 0;
            for (int bit = 0; bit < count; bit++)
            {
                reversed = (reversed << 1) | ((code >> bit) & 1);
            }

            return reversed;
        }
    }
}
