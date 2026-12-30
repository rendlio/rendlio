using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// The two properties every Huffman code this encoder emits has to have, on inputs chosen to break
/// them: no code longer than RFC 1951's cap, and a Kraft sum of exactly one.
/// </summary>
/// <remarks>
/// The second is the one worth stating. A code whose lengths satisfy
/// <c>Σ 2^-len &lt; 1</c> is <i>incomplete</i>: it is still a prefix code, it still decodes the
/// symbols it has, and a decoder will reject the block outright because a bit pattern exists that
/// names no symbol. That failure never shows up in the encoder — the block is written happily and
/// the stream dies in the consumer — which is why <see cref="HuffmanCode"/> limits depth by halving
/// frequencies and rebuilding, and why these tests hunt for the shapes that would defeat a
/// clamp-and-shuffle repair instead.
/// </remarks>
public class HuffmanCodeTests
{
    [Fact]
    public void Fibonacci_frequencies_are_the_deepest_a_tree_gets_and_they_stay_inside_fifteen_bits()
    {
        // Fibonacci weights are the worst case for Huffman depth: each new symbol is heavier than
        // every one before it put together, so the tree degenerates into a chain and the natural
        // depth is the symbol count. 40 symbols would want 39 bits.
        int[] frequencies = new int[286];
        long a = 1;
        long b = 1;
        for (int symbol = 0; symbol < 40; symbol++)
        {
            frequencies[symbol] = (int)Math.Min(a, int.MaxValue / 2);
            (a, b) = (b, a + b);
        }

        byte[] lengths = new byte[frequencies.Length];
        HuffmanCode.BuildLengths(frequencies, 15, lengths);

        AssertUsable(frequencies, lengths, 15);
    }

    [Fact]
    public void One_dominant_symbol_and_a_long_tail_stays_inside_seven_bits()
    {
        // The code-length alphabet's cap is 7, over 19 symbols — the tightest ratio in the format.
        int[] frequencies = new int[19];
        frequencies[0] = 1_000_000;
        for (int symbol = 1; symbol < frequencies.Length; symbol++)
        {
            frequencies[symbol] = 1;
        }

        byte[] lengths = new byte[frequencies.Length];
        HuffmanCode.BuildLengths(frequencies, 7, lengths);

        AssertUsable(frequencies, lengths, 7);
    }

    [Theory]
    [InlineData(1u)]
    [InlineData(42u)]
    [InlineData(0xFEEDFACEu)]
    public void Skewed_random_frequencies_stay_inside_fifteen_bits(uint seed)
    {
        int[] frequencies = new int[286];
        uint state = seed;
        for (int symbol = 0; symbol < frequencies.Length; symbol++)
        {
            state = (state * 1664525u) + 1013904223u;

            // A power-law-ish spread: most symbols rare, a few enormous. That is what pushes depth.
            int shift = (int)((state >> 24) % 24);
            frequencies[symbol] = (int)((state >> 8) & 0xFF) << shift;
        }

        byte[] lengths = new byte[frequencies.Length];
        HuffmanCode.BuildLengths(frequencies, 15, lengths);

        AssertUsable(frequencies, lengths, 15);
    }

    [Fact]
    public void Two_symbols_get_one_bit_each_and_one_symbol_gets_one_bit()
    {
        byte[] lengths = new byte[4];

        HuffmanCode.BuildLengths([5, 0, 3, 0], 15, lengths);
        Assert.Equal<byte[]>([1, 0, 1, 0], lengths);

        // RFC 1951 §3.2.7's single-distance-code case: one bit, one unused code. DeflateEncoder
        // never asks for it, and the rule is here rather than inferred.
        HuffmanCode.BuildLengths([0, 9, 0, 0], 15, lengths);
        Assert.Equal<byte[]>([0, 1, 0, 0], lengths);

        HuffmanCode.BuildLengths([0, 0, 0, 0], 15, lengths);
        Assert.Equal<byte[]>([0, 0, 0, 0], lengths);
    }

    [Fact]
    public void The_canonical_codes_are_RFC_1951_section_3_2_6s_fixed_ones()
    {
        // The fixed literal/length code is the one canonical assignment the RFC writes out in full,
        // so it is the only external check available on BuildCodes. Lengths in, the RFC's own
        // codes out.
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

        ushort[] codes = new ushort[lengths.Length];
        HuffmanCode.BuildCodes(lengths, 9, codes);

        // RFC 1951 §3.2.6: 0–143 are 00110000–10111111, 144–255 are 110010000–111111111,
        // 256–279 are 0000000–0010111, 280–287 are 11000000–11000111. Read back most-significant
        // bit first, which is the order BuildCodes reverses for the writer.
        Assert.Equal(0b0011_0000, Unreverse(codes[0], 8));
        Assert.Equal(0b1011_1111, Unreverse(codes[143], 8));
        Assert.Equal(0b1_1001_0000, Unreverse(codes[144], 9));
        Assert.Equal(0b1_1111_1111, Unreverse(codes[255], 9));
        Assert.Equal(0b000_0000, Unreverse(codes[256], 7));
        Assert.Equal(0b001_0111, Unreverse(codes[279], 7));
        Assert.Equal(0b1100_0000, Unreverse(codes[280], 8));
        Assert.Equal(0b1100_0111, Unreverse(codes[287], 8));
    }

    [Fact]
    public void Reversing_a_code_twice_is_the_code_again()
    {
        for (int bits = 1; bits <= 15; bits++)
        {
            for (ushort value = 0; value < (1 << bits) && value < 512; value++)
            {
                Assert.Equal(value, HuffmanCode.Reverse(HuffmanCode.Reverse(value, bits), bits));
            }
        }
    }

    /// <summary>
    /// Asserts the two properties: within the cap, and complete. Completeness is measured as a
    /// Kraft sum in units of <c>2^-maxBits</c>, so it is exact integer arithmetic.
    /// </summary>
    /// <param name="frequencies">What the code was built from.</param>
    /// <param name="lengths">The code lengths produced.</param>
    /// <param name="maxBits">The cap RFC 1951 puts on this alphabet.</param>
    private static void AssertUsable(int[] frequencies, byte[] lengths, int maxBits)
    {
        long kraft = 0;
        for (int symbol = 0; symbol < lengths.Length; symbol++)
        {
            Assert.Equal(frequencies[symbol] > 0, lengths[symbol] > 0);

            if (lengths[symbol] > 0)
            {
                Assert.True(lengths[symbol] <= maxBits, $"symbol {symbol} got {lengths[symbol]} bits, cap is {maxBits}");
                kraft += 1L << (maxBits - lengths[symbol]);
            }
        }

        Assert.Equal(1L << maxBits, kraft);
    }

    private static int Unreverse(ushort reversed, int bits) => HuffmanCode.Reverse(reversed, bits);
}
