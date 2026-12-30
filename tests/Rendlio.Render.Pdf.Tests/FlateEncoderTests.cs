using System.IO.Compression;
using System.Text;
using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// Is the stream FS-07 §8.4's Flate produces a correct one?
/// </summary>
/// <remarks>
/// <para>
/// <b>The oracle is a decoder nobody here wrote.</b> <see cref="ZLibStream"/> in decompression mode
/// is the runtime's zlib-ng, and it has no idea what produced its input. A writer checked against
/// its own reader can share a misunderstanding of RFC 1951 and agree anyway; this one cannot,
/// which is the same argument ADR-001 Addendum A §A.6 instruction 8 makes about reading a saved PDF
/// out of the bytes rather than through the library that wrote it.
/// </para>
/// <para>
/// The platform compressor is rejected by <c>docs/adr/015-in-tree-flate.md</c> and the platform
/// <i>de</i>compressor is relied on here, and that is not a contradiction: what §8.4 needs is one
/// exact byte sequence out of the encoder, while a decoder has no freedom at all — every conforming
/// one produces the same bytes back or fails. Determinism is a property only the encoder can lose.
/// </para>
/// </remarks>
public class FlateEncoderTests
{
    /// <summary>The corpus, plus the shapes an encoder gets wrong at its boundaries.</summary>
    /// <returns>One named buffer per row.</returns>
    public static TheoryData<string> BufferNames()
    {
        TheoryData<string> data = [];
        foreach (string name in Buffers.Keys)
        {
            data.Add(name);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(BufferNames))]
    public void Every_buffer_survives_a_round_trip_through_a_decoder_this_repository_did_not_write(string name)
    {
        byte[] input = Buffers[name];

        byte[] compressed = PinnedFlate.Instance.Compress(input);

        Assert.Equal(input, Inflate(compressed));
    }

    [Fact]
    public void The_stream_opens_with_the_zlib_header_the_window_and_the_level_imply()
    {
        byte[] compressed = PinnedFlate.Instance.Compress(FlateCorpus.Tiny());

        // CM = 8, CINFO = 7 (32 KiB), FDICT = 0, FLEVEL = 2, FCHECK making the pair a multiple of 31.
        Assert.Equal(0x78, compressed[0]);
        Assert.Equal(0x9C, compressed[1]);
        Assert.Equal(0, ((compressed[0] * 256) + compressed[1]) % 31);
    }

    [Theory]
    [MemberData(nameof(BufferNames))]
    public void The_trailer_carries_the_adler_32_of_the_input_big_endian(string name)
    {
        byte[] input = Buffers[name];

        byte[] compressed = PinnedFlate.Instance.Compress(input);

        uint trailer = ((uint)compressed[^4] << 24)
            | ((uint)compressed[^3] << 16)
            | ((uint)compressed[^2] << 8)
            | compressed[^1];

        Assert.Equal(Adler32Independently(input), trailer);
        Assert.Equal(Adler32Independently(input), DeflateEncoder.Adler32(input));
    }

    [Fact]
    public void An_empty_input_still_produces_a_complete_stream()
    {
        byte[] compressed = PinnedFlate.Instance.Compress([]);

        // Header, one final block, and the Adler-32 of nothing (which is 1).
        Assert.Equal(8, compressed.Length);
        Assert.Equal(1u, Adler32Independently([]));
        Assert.Empty(Inflate(compressed));
    }

    [Fact]
    public void A_match_at_the_window_edge_is_encoded_rather_than_dropped()
    {
        // The literal run is exactly MaxDistance long, so the repeat that follows sits at distance
        // 32 768 — the largest RFC 1951 §3.2.5 can express, and the first value an off-by-one in
        // the chain's lower bound would lose.
        byte[] marker = Encoding.ASCII.GetBytes("MARKER-AT-THE-WINDOW-EDGE");
        byte[] input = new byte[(2 * 32768) + marker.Length];

        marker.CopyTo(input, 0);
        FillPseudoRandom(input.AsSpan(marker.Length, 32768 - marker.Length), 0x1234_5678u);
        FillPseudoRandom(input.AsSpan(32768, 32768), 0x1234_5678u);
        marker.CopyTo(input, 2 * 32768);

        byte[] compressed = PinnedFlate.Instance.Compress(input);

        Assert.Equal(input, Inflate(compressed));
    }

    [Fact]
    public void Incompressible_input_never_grows_past_what_a_stored_block_costs()
    {
        // 256 KiB with no exploitable structure. Deflate cannot shrink it, so the block chooser has
        // to reach for the stored form; if it did not, the output would exceed the input by the
        // dynamic header of every block.
        byte[] input = new byte[256 * 1024];
        FillPseudoRandom(input, 0xC0FFEEu);

        byte[] compressed = PinnedFlate.Instance.Compress(input);

        Assert.Equal(input, Inflate(compressed));

        // Five bytes of stored-block overhead per block, plus the zlib framing. Incompressible
        // input is all literals, so it is the 16 384-SYMBOL bound that closes each block, not the
        // 65 000-byte one — one literal is one symbol is one byte.
        int blocks = (input.Length + 16383) / 16384;
        Assert.True(
            compressed.Length <= input.Length + (5 * blocks) + 8,
            $"{compressed.Length} bytes out of {input.Length} in — the stored form was not chosen.");
    }

    [Fact]
    public void One_encoder_call_cannot_see_another()
    {
        // DeflateEncoder is built per call, but the hash chains and the block buffers are the kind
        // of state that a later refactor is tempted to pool. If any of it leaked, the second run
        // of the same buffer would differ from the first.
        byte[] first = PinnedFlate.Instance.Compress(FlateCorpus.ContentStream());
        _ = PinnedFlate.Instance.Compress(FlateCorpus.IccProfile());
        byte[] second = PinnedFlate.Instance.Compress(FlateCorpus.ContentStream());

        Assert.Equal(first, second);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(64999)]
    [InlineData(65000)]
    [InlineData(65001)]
    [InlineData(65535)]
    [InlineData(65536)]
    public void A_buffer_of_any_length_around_a_block_boundary_round_trips(int length)
    {
        // 65 000 is DeflateEncoder's block byte limit and 65 535 is RFC 1951's cap on a stored
        // block. A block that overshot either would either throw or emit a length field that wraps.
        byte[] input = new byte[length];
        FillPseudoRandom(input, 0x5EEDu);

        Assert.Equal(input, Inflate(PinnedFlate.Instance.Compress(input)));
    }

    [Fact]
    public void A_match_of_the_longest_expressible_length_round_trips()
    {
        // 258 is the only length code 285 encodes, and the one place the length lookup's last row
        // is exercised.
        byte[] unit = new byte[258];
        FillPseudoRandom(unit, 0xABCDu);

        byte[] input = new byte[unit.Length * 4];
        for (int copy = 0; copy < 4; copy++)
        {
            unit.CopyTo(input, copy * unit.Length);
        }

        Assert.Equal(input, Inflate(PinnedFlate.Instance.Compress(input)));
    }

    [Fact]
    public void A_million_identical_bytes_round_trip()
    {
        // The degenerate case for the match finder: every position hashes the same, so the chain
        // walk is bounded only by FlateSettings.MaxChain, and the block chooser sees one symbol.
        byte[] input = new byte[1024 * 1024];
        Array.Fill(input, (byte)'A');

        byte[] compressed = PinnedFlate.Instance.Compress(input);

        Assert.Equal(input, Inflate(compressed));
        Assert.True(compressed.Length < input.Length / 100, $"{compressed.Length} bytes is not a compression of a megabyte of one byte.");
    }

    [Theory]
    [InlineData(1u)]
    [InlineData(7u)]
    [InlineData(1_000_003u)]
    [InlineData(0xDEADBEEFu)]
    public void Structured_pseudo_random_input_round_trips(uint seed)
    {
        // Runs of a repeated motif interleaved with noise: both halves of the encoder — the match
        // finder and the literal path — have work to do in the same block.
        byte[] input = new byte[200_000];
        uint state = seed;
        int i = 0;
        while (i < input.Length)
        {
            state = (state * 1664525u) + 1013904223u;
            int run = 1 + (int)((state >> 16) % 400);
            bool motif = ((state >> 8) & 1) == 0;

            for (int j = 0; j < run && i < input.Length; j++, i++)
            {
                if (motif)
                {
                    input[i] = (byte)"the quick brown fox "[j % 20];
                }
                else
                {
                    state = (state * 1664525u) + 1013904223u;
                    input[i] = (byte)(state >> 19);
                }
            }
        }

        Assert.Equal(input, Inflate(PinnedFlate.Instance.Compress(input)));
    }

    [Fact]
    public void Real_repository_bytes_round_trip()
    {
        // A committed binary and a committed text file, so the corpus is not only what this suite
        // invented. The vendored face is the largest binary in the tree; the FS module is prose.
        foreach (string relative in new[] { "src/Rendlio.Text/Assets/Fonts/Carlito-Regular.ttf", "docs/FS/FS-07-pdf-png-output.md" })
        {
            byte[] input = File.ReadAllBytes(SpecFixtures.ResolveRepositoryPath(relative));

            byte[] compressed = PinnedFlate.Instance.Compress(input);

            Assert.Equal(input, Inflate(compressed));
            Assert.True(compressed.Length < input.Length, $"{relative} did not compress at all.");
        }
    }

    private static readonly Dictionary<string, byte[]> Buffers = BuildBuffers();

    private static Dictionary<string, byte[]> BuildBuffers()
    {
        Dictionary<string, byte[]> buffers = new(StringComparer.Ordinal);
        foreach ((string name, byte[] bytes) in FlateCorpus.All())
        {
            buffers[name] = bytes;
        }

        buffers["one"] = [0x41];
        buffers["two"] = [0x41, 0x41];
        buffers["three-identical"] = [0x41, 0x41, 0x41];
        buffers["all-byte-values"] = BuildAllByteValues();

        return buffers;
    }

    private static byte[] BuildAllByteValues()
    {
        // Every literal symbol used at least once, so no literal can be absent from the dynamic
        // tree by accident, and 256 of them so the tree is nearly flat.
        byte[] bytes = new byte[256];
        for (int i = 0; i < bytes.Length; i++)
        {
            bytes[i] = (byte)i;
        }

        return bytes;
    }

    private static void FillPseudoRandom(Span<byte> destination, uint seed)
    {
        uint state = seed;
        for (int i = 0; i < destination.Length; i++)
        {
            state = (state * 1664525u) + 1013904223u;
            destination[i] = (byte)(state >> 19);
        }
    }

    private static byte[] Inflate(byte[] compressed)
    {
        using MemoryStream source = new(compressed);
        using ZLibStream decompressor = new(source, CompressionMode.Decompress);
        using MemoryStream destination = new();
        decompressor.CopyTo(destination);
        return destination.ToArray();
    }

    /// <summary>RFC 1950 §9's Adler-32, written out longhand rather than called.</summary>
    /// <param name="data">The uncompressed bytes.</param>
    /// <returns>The checksum.</returns>
    private static uint Adler32Independently(ReadOnlySpan<byte> data)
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
}
