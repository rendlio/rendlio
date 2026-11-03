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
/// §A.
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
}
