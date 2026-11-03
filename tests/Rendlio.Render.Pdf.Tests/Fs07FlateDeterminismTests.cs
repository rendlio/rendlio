using System.Buffers;
using System.Globalization;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// FS-07 §8.4's "identical bytes across OS/architecture", as constants.
/// </summary>
/// <remarks>
/// <para>
/// <b>The Windows run and the Ubuntu run assert against the same numbers</b> — not against each
/// other. That is this front's standing pattern and <c>spec/fixtures/TXT/subset-determinism</c>'s
/// README states the reason: two runs that each regenerate their own expectation agree with
/// themselves and prove nothing about the pair. One constant, read on both platforms, is the
/// cross-compare. The Linux leg is <c>tools/linux-gate/linux-gate.ps1</c>.
/// </para>
/// <para>
/// <b>These digests are not an oracle and nothing outside this repository knows them.</b> They are
/// change detectors: an edit to the match finder, the block chooser, the Huffman construction or
/// the tie-break moves them, and that is the point — §8.4's guarantee is that the bytes do not move
/// on their own, so anything that does move them has to be a commit somebody wrote. What makes the
/// bytes <i>right</i> rather than merely stable is <see cref="FlateEncoderTests"/>, which decodes
/// every one of them with a decoder this repository did not write.
/// </para>
/// <para>
/// <b>Why the platform compressor could not be pinned this way instead.</b> It could, and it would
/// redden on any runtime bump — but on net8.0 it does not even hold still across operating systems,
/// so there is no single constant to write. The measurement is <c>docs/adr/015-in-tree-flate.md</c>
/// §A. That is also why this project multi-targets <c>net8.0;net10.0</c>: a pin that ran only on
/// net10.0 would be silent on the one framework whose divergence is the reason it exists.
/// </para>
/// <para>
/// <b>The last two tests are about the rented tables</b>, which are the one piece of machinery in
/// the encoder that could make an output depend on what ran before it. One says the poison in a
/// dirty pool never reaches the bytes; the other says the tables are rented at all, which is the
/// reason the first one has to exist.
/// </para>
/// </remarks>
public class Fs07FlateDeterminismTests
{
    /// <summary>
    /// Compressed length and SHA-256 for each corpus buffer. One table, both platforms.
    /// </summary>
    private static readonly Dictionary<string, (int Length, string Digest)> Pinned = new(StringComparer.Ordinal)
    {
        ["content"] = (8562, "5b4e84e69ef847cbc946c44d7bab92a24d3efe5d57d9e96c1bad25c23fb763f2"),
        ["icc"] = (3089, "057f2de541abc177fc013e1b7a97c3e087aa2fbc767a9e166272e475e87ec353"),
        ["tiny"] = (49, "2d0b2b70f4f4f66d796725af1abd4ef18a79a7cfb031f2ce55adfb0e38fd213a"),
        ["empty"] = (8, "aca503def43dc086a5aaa5c3d6f86bcbbc2aa6a80007ddea4a81bce2b376fceb"),
    };

    [Fact]
    public void The_corpus_is_the_one_the_ADR_measured()
    {
        // Before the outputs mean anything, the inputs have to be the same bytes the probe in
        // docs/adr/015-in-tree-flate.md §A compressed. A generator edited here reddens this first.
        List<string> wrong = [];
        foreach ((string name, byte[] bytes) in FlateCorpus.All())
        {
            string actual = FlateCorpus.Sha256(bytes);
            if (!string.Equals(actual, FlateCorpus.Digests[name], StringComparison.Ordinal))
            {
                wrong.Add($"{name}: {bytes.Length} bytes, {actual}");
            }
        }

        Assert.True(wrong.Count == 0, $"corpus moved — {string.Join(" | ", wrong)}");
    }

    [Fact]
    public void Every_corpus_buffer_compresses_to_its_pinned_bytes()
    {
        List<string> report = [];
        foreach ((string name, byte[] bytes) in FlateCorpus.All())
        {
            byte[] compressed = PinnedFlate.Instance.Compress(bytes);
            (int length, string digest) = Pinned[name];

            if (compressed.Length != length || !string.Equals(FlateCorpus.Sha256(compressed), digest, StringComparison.Ordinal))
            {
                report.Add($"[\"{name}\"] = ({compressed.Length}, \"{FlateCorpus.Sha256(compressed)}\"),");
            }
        }

        Assert.True(
            report.Count == 0,
            "FS-07 §8.4's pinned output moved. If the move is a deliberate encoder change, the whole "
            + "table below replaces the one in this file AND the one in docs/adr/015-in-tree-flate.md §C, "
            + "and the Linux leg re-runs before either is believed:\n"
            + string.Join("\n", report));
    }

    [Fact]
    public void The_same_input_compresses_to_the_same_bytes_every_time()
    {
        byte[] input = FlateCorpus.ContentStream();

        byte[] first = PinnedFlate.Instance.Compress(input);
        for (int round = 0; round < 8; round++)
        {
            Assert.Equal(first, PinnedFlate.Instance.Compress(input));
        }
    }

    [Fact]
    public void A_slice_compresses_to_the_same_bytes_as_the_array_it_came_from()
    {
        // The seam takes a span, so the emitter will hand it interior slices of a larger buffer.
        // Nothing in the encoder may depend on where the input sits.
        byte[] input = FlateCorpus.IccProfile();
        byte[] padded = new byte[input.Length + 777];
        input.CopyTo(padded, 333);

        Assert.Equal(
            PinnedFlate.Instance.Compress(input),
            PinnedFlate.Instance.Compress(padded.AsSpan(333, input.Length)));
    }

    [Fact]
    public void There_is_no_culture_arm_and_this_is_why()
    {
        // The obvious third determinism arm — compress under de-DE and tr-TR — cannot be written
        // here, and the reason is worth a test rather than a comment nobody re-checks. The repo-wide
        // InvariantGlobalization (Directory.Build.props) takes effect for executables, and this is
        // one, so asking for a second culture throws rather than returning something to compare
        // against. ADR-001 Addendum A's probe had to set InvariantGlobalization=false to make its
        // own culture columns mean anything, and said so.
        //
        // Nothing is lost. A culture arm tests string formatting, parsing and comparison, and the
        // encoder does none of the three: it reads bytes, compares bytes and writes bits. There is
        // no culture-sensitive call for a host's ICU build to answer differently.
        Assert.Throws<CultureNotFoundException>(() => CultureInfo.GetCultureInfo("de-DE"));
    }

    [Fact]
    public void Two_threads_compressing_at_once_get_the_same_answer_as_one()
    {
        // PinnedFlate is a shared singleton, so it is going to be called concurrently the moment an
        // emitter compresses two objects in parallel. It holds no state; this is what says so.
        byte[] input = FlateCorpus.ContentStream();
        byte[] expected = PinnedFlate.Instance.Compress(input);

        byte[][] results = new byte[8][];
        Parallel.For(0, results.Length, index => results[index] = PinnedFlate.Instance.Compress(input));

        Assert.All(results, result => Assert.Equal(expected, result));
    }

    [Fact]
    public void A_poisoned_pool_never_reaches_the_output()
    {
        // The encoder's two hash tables come from ArrayPool, so they arrive holding whatever the
        // previous tenant left, and the constructor overwrites the used prefix of each with -1 —
        // "no position here" — before the match finder reads a slot. That fill is what keeps the
        // output a function of the input and not of whatever compressed before it.
        //
        // So hand this thread's pool four arrays of exactly the shapes the encoder rents, poisoned.
        // ArrayPool.Shared caches per thread first, so the rent inside Compress gets them back; if
        // the fill were dropped, the match finder would follow those positions and the pinned bytes
        // would move. This test cannot redden for any other reason — a pool that hands back
        // something else only makes it prove less.
        //
        // The two sizes below are DeflateEncoder.HashSize and DeflateEncoder.BlockSymbolLimit,
        // restated because they are private. If either moves, this stops poisoning the right
        // buckets and goes quiet, which is why the assertion is against Pinned and not against a
        // second run of the encoder.
        const int hashSize = 1 << 15;
        const int blockSymbolLimit = 1 << 14;

        int[] headShaped = ArrayPool<int>.Shared.Rent(hashSize);
        int[] prevShaped = ArrayPool<int>.Shared.Rent(hashSize);
        ushort[] literalsShaped = ArrayPool<ushort>.Shared.Rent(blockSymbolLimit);
        ushort[] distancesShaped = ArrayPool<ushort>.Shared.Rent(blockSymbolLimit);

        // A large positive number is the hostile value for a table whose empty marker is -1: it
        // reads as a real window position, and one that is past the end of any input here.
        Array.Fill(headShaped, 0x0BADBEEF);
        Array.Fill(prevShaped, 0x0BADBEEF);
        Array.Fill(literalsShaped, ushort.MaxValue);
        Array.Fill(distancesShaped, ushort.MaxValue);

        ArrayPool<int>.Shared.Return(headShaped);
        ArrayPool<int>.Shared.Return(prevShaped);
        ArrayPool<ushort>.Shared.Return(literalsShaped);
        ArrayPool<ushort>.Shared.Return(distancesShaped);

        byte[] compressed = PinnedFlate.Instance.Compress(FlateCorpus.ContentStream());
        (int length, string digest) = Pinned["content"];

        Assert.Equal(length, compressed.Length);
        Assert.Equal(digest, FlateCorpus.Sha256(compressed));
    }

    [Fact]
    public void Compressing_a_stream_does_not_allocate_the_encoders_tables_again()
    {
        // An encoder is built per Compress call — that is what keeps two compressions from seeing
        // each other — and the four tables it works in are 327 680 bytes, two of them int[32768] at
        // 131 072 bytes each and so above the 85 000-byte large-object threshold. IFlate is "the
        // one place a PDF stream is compressed", so allocating them per call would put two
        // large-object allocations behind every content stream, font file, CIDSet, ToUnicode and
        // ICC profile in a document. They are rented instead.
        //
        // Measured as the cheapest of several rounds on one thread. GC.GetAllocatedBytesFor-
        // CurrentThread is thread-local and exact, but ArrayPool.Shared's per-core stacks can miss
        // when a thread migrates, and a miss is a 131 072-byte allocation that says nothing about
        // this code. A regression allocates in every round, so the cheapest round separates the two
        // by the whole width of a table.
        byte[] input = FlateCorpus.Tiny();
        long cheapest = long.MaxValue;

        for (int round = 0; round < 8; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            PinnedFlate.Instance.Compress(input);
            cheapest = Math.Min(cheapest, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.True(
            cheapest < 65536,
            $"compressing {input.Length} bytes allocated {cheapest} bytes in its cheapest round of "
            + "eight; one hash table alone is 131 072, so the encoder's tables are being allocated "
            + "per call rather than rented. DeflateEncoder's remarks say why they must not be — and "
            + "why sizing them to the input instead would move every byte pinned above.");
    }
}
