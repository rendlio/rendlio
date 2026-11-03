using System.IO.Compression;
using System.Text;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// FS-07 §8.4's cross-platform pin, widened to the routes <see cref="FlateCorpus"/> never takes.
/// </summary>
/// <remarks>
/// <para>
/// <b>What this adds to <see cref="Fs07FlateDeterminismTests"/>, measured rather than assumed.</b>
/// That suite pins four buffers, and <see cref="The_block_form_every_shape_takes_is_pinned_too"/>
/// records which of RFC 1951's three block forms each of them reaches: <c>content</c> and <c>icc</c>
/// are dynamic, <c>tiny</c> and <c>empty</c> are fixed. <b>None of the four is ever stored</b>, and
/// the stored form is a whole branch of the block chooser with its own byte-alignment, its own
/// four-byte LEN/NLEN header and its own copy of the input — the one form whose output bytes depend
/// on where in the bitstream the block happened to start.
/// </para>
/// <para>
/// <see cref="FlateEncoderTests"/> does drive incompressible input, but it drives it through a round
/// trip, and a round trip cannot see a divergence: two platforms that padded a stored block
/// differently, or broke an exact tie between two forms differently, would both inflate back to the
/// input and both pass. §8.4's claim is "identical bytes across OS/architecture", and the only
/// instrument for that is a constant.
/// </para>
/// <para>
/// So the shapes below are the ones whose <i>bytes</i> nothing pinned: the stored form at four
/// different lengths, the window-edge distance of 32 768, the longest expressible match, the three
/// lengths around the block byte limit, an alphabet carrying all 256 literals, a megabyte of one
/// byte, and a real binary out of the repository. Same pattern as the four-buffer table and for the
/// same reason — <b>the Windows run and the Ubuntu run assert against these constants, not against
/// each other</b> (<c>spec/fixtures/TXT/subset-determinism</c>'s README has the argument) — and the
/// project runs them on both frameworks the library ships.
/// </para>
/// <para>
/// <b>One of them closes a gap that was not merely unpinned but unreached.</b> Moving the match
/// finder's lower bound up by one — the off-by-one that drops a distance of exactly 32 768 — leaves
/// every pre-existing test in this project green, <see cref="FlateEncoderTests"/>'s own
/// window-edge test included, and moves <c>window-edge-exact</c> by 18 bytes.
/// <see cref="WindowEdgeExact"/> says why that test does not reach the distance it is named for.
/// </para>
/// <para>
/// <b>These are change detectors, not an oracle</b>, exactly as the four-buffer table is: nothing
/// outside this repository knows them.
/// <see cref="Every_pinned_shape_round_trips_through_a_decoder_this_repository_did_not_write"/> is
/// what makes them right rather than merely stable, and it lives in this file so that a constant
/// refreshed without thinking still has to produce a stream the platform's own inflater accepts.
/// </para>
/// </remarks>
public class Fs07FlatePinBreadthTests
{
    /// <summary>
    /// Compressed length and SHA-256 for each shape. One table, both platforms, both frameworks.
    /// </summary>
    private static readonly Dictionary<string, (int Length, string Digest)> Pinned = new(StringComparer.Ordinal)
    {
        ["stored-1k"] = (1035, "008104531870e5a5d652b994077da0b91ddf11b92218d44ab1770f285d43a3cc"),
        ["stored-256k"] = (262230, "ebc06c788834dff513778e80b455a8b59e237e370a1379d33e53fafcbdbd507b"),
        ["fixed-small"] = (35, "32fdf914cae16170c10564b0306f5b61a6dbf2b6d0465e823b788b69818fc95f"),
        ["all-byte-values"] = (267, "7e2335f752e46b5df645ae653060fc7a8540f6b8d43483381be05f9a57a31800"),
        ["one-byte"] = (9, "d9e0f423b7a63ac0e9644a140cf29b4822eda2525c5ee7e8ba85c96527beeaf1"),
        ["three-identical"] = (11, "2edae66f9238f8774552284f29033385755315b2cccae2ff084b085da3fe5a2e"),
        ["window-edge"] = (33244, "0149e4c717c54c2d3128ec149037ebbc224aa0106ab440c01f307bcb5680fa9c"),
        ["window-edge-exact"] = (33003, "624d789ae705278b04688f9224004e3d3699c144d546fed63ed722725393a057"),
        ["max-match"] = (289, "27c41f12e7d91f3b960159e5945d99b9e0d635799cae76fb0f20ebb4b3a38497"),
        ["million-identical"] = (1240, "05f3d235ae75421f4b12337e4427b95765985524ba3c59b8bb44509e9b69f0af"),
        ["length-64999"] = (65025, "f9a0367e0aeda7323eb74cf342d7f4a643fc114c1793b96bfa67ba85625b3de2"),
        ["length-65000"] = (65026, "9d77f7103ff307abdb73c6ed80af02889f794aa13f023732e252c9a40e35a1d3"),
        ["length-65001"] = (65027, "f924c96a09686d30f356a6898bd93705ee4715b7f417b9dd8e7bf1d8b736943e"),
        ["length-65536"] = (65562, "d2ef2ef3b45e9c45ede43383d8c9f432347e90abaafe38347b7a8ff2b91d4bbd"),
        ["structured-mix"] = (103166, "3dff5289ac9f2ade54a9b54001ea1b524842bc096a94d3ca8eb059968cbfdcee"),
        ["vendored-face"] = (269857, "ed29e1a1c525b68b06d19e3cb833e62ca4c5e712fa563253ca47942d5a73c875"),
    };

    /// <summary>
    /// The form of each shape's <b>first</b> block: 0 stored, 1 fixed, 2 dynamic (RFC 1951 §3.2.3).
    /// The four-buffer corpus is here too, because "stored is reached only by this file" is a claim
    /// about that table as much as about this one, and a claim that stops being true has to redden
    /// rather than go quiet.
    /// </summary>
    private static readonly Dictionary<string, int> PinnedFirstBlockForm = new(StringComparer.Ordinal)
    {
        ["stored-1k"] = 0,
        ["stored-256k"] = 0,
        ["fixed-small"] = 1,
        ["all-byte-values"] = 0,
        ["one-byte"] = 1,
        ["three-identical"] = 1,
        ["window-edge"] = 0,
        ["window-edge-exact"] = 0,
        ["max-match"] = 1,
        ["million-identical"] = 2,
        ["length-64999"] = 0,
        ["length-65000"] = 0,
        ["length-65001"] = 0,
        ["length-65536"] = 0,
        ["structured-mix"] = 2,
        ["vendored-face"] = 2,
        ["corpus:content"] = 2,
        ["corpus:icc"] = 2,
        ["corpus:tiny"] = 1,
        ["corpus:empty"] = 1,
    };

    /// <summary>
    /// The shapes, built from constants alone so the table above means something. Built once: the
    /// generators together are about 1.6 MB and the round-trip theory has a row per shape.
    /// </summary>
    private static readonly List<(string Name, byte[] Bytes)> ShapeList = BuildShapes();

    /// <summary>Names only, so the round-trip theory can report which shape failed.</summary>
    /// <returns>One row per shape.</returns>
    public static TheoryData<string> ShapeNames()
    {
        TheoryData<string> data = [];
        foreach ((string name, _) in ShapeList)
        {
            data.Add(name);
        }

        return data;
    }

    [Fact]
    public void Every_pinned_shape_compresses_to_its_pinned_bytes()
    {
        List<string> report = [];
        foreach ((string name, byte[] bytes) in ShapeList)
        {
            byte[] compressed = PinnedFlate.Instance.Compress(bytes);
            (int length, string digest) = Pinned[name];

            if (compressed.Length != length || !string.Equals(FlateCorpus.Sha256(compressed), digest, StringComparison.Ordinal))
            {
                report.Add($"        [\"{name}\"] = ({compressed.Length}, \"{FlateCorpus.Sha256(compressed)}\"),");
            }
        }

        Assert.True(
            report.Count == 0,
            "FS-07 §8.4's pinned output moved on a shape the four-buffer table does not cover. If the "
            + "move is a deliberate encoder change, these rows replace the ones in this file, the "
            + "four-buffer table in Fs07FlateDeterminismTests moves with them, and the Linux leg "
            + "re-runs before either is believed:\n"
            + string.Join("\n", report));
    }

    [Theory]
    [MemberData(nameof(ShapeNames))]
    public void Every_pinned_shape_round_trips_through_a_decoder_this_repository_did_not_write(string name)
    {
        byte[] input = ShapeList.Single(shape => string.Equals(shape.Name, name, StringComparison.Ordinal)).Bytes;

        using MemoryStream source = new(PinnedFlate.Instance.Compress(input));
        using ZLibStream decompressor = new(source, CompressionMode.Decompress);
        using MemoryStream destination = new();
        decompressor.CopyTo(destination);

        Assert.Equal(input, destination.ToArray());
    }

    [Fact]
    public void The_block_form_every_shape_takes_is_pinned_too()
    {
        // The table above is only worth its rows if they reach routes the four-buffer one does not,
        // and "reach" is a claim about the block chooser rather than about the buffers. This is what
        // keeps it honest: a later tuning change that stopped the stored form being chosen would
        // otherwise leave these rows pinning another set of dynamic and fixed blocks, and nothing
        // would say the stored branch had gone uncovered again.
        //
        // BTYPE is bits 1-2 of the first byte after the two-byte zlib header, read
        // least-significant-bit first (RFC 1951 §3.2.3).
        List<string> report = [];
        foreach ((string name, byte[] bytes) in Census())
        {
            int form = (PinnedFlate.Instance.Compress(bytes)[2] >> 1) & 0b11;
            if (form != PinnedFirstBlockForm[name])
            {
                report.Add($"        [\"{name}\"] = {form},");
            }
        }

        Assert.True(
            report.Count == 0,
            "the block chooser now takes a different route on these shapes; check that all three "
            + "forms are still reached before refreshing them:\n"
            + string.Join("\n", report));

        Assert.Equal(3, PinnedFirstBlockForm.Values.Distinct().Count());
        Assert.DoesNotContain(PinnedFirstBlockForm, pair => pair.Key.StartsWith("corpus:", StringComparison.Ordinal) && pair.Value == 0);
    }

    [Fact]
    public void No_shape_comes_out_bigger_than_storing_it_uncompressed_would_have()
    {
        // The stored form is the encoder's floor: RFC 1951 §3.2.4 costs five bytes a block plus the
        // input, so no block may ever be dearer than that, and the zlib framing adds six. Deflate
        // implementations that get this wrong expand incompressible input by the dynamic header of
        // every block, which on a PDF is an image or an already-compressed font landing larger than
        // it arrived. FlateEncoderTests states it for one 256 KiB buffer; the interesting shapes
        // are the small ones and the ones that straddle a block bound, so it is stated for all.
        foreach ((string name, byte[] bytes) in ShapeList)
        {
            // A block closes on 16 384 symbols or 65 000 bytes, whichever comes first, and an
            // all-literal block reaches the symbol bound first because one literal is one byte.
            int blocks = Math.Max(1, (bytes.Length + 16383) / 16384);
            int ceiling = bytes.Length + (5 * blocks) + 8;

            Assert.True(
                PinnedFlate.Instance.Compress(bytes).Length <= ceiling,
                $"{name}: {bytes.Length} bytes in, {PinnedFlate.Instance.Compress(bytes).Length} out, "
                + $"ceiling {ceiling} — a block was emitted in a form dearer than storing it.");
        }
    }

    private static IEnumerable<(string Name, byte[] Bytes)> Census()
    {
        foreach ((string name, byte[] bytes) in ShapeList)
        {
            yield return (name, bytes);
        }

        foreach ((string name, byte[] bytes) in FlateCorpus.All())
        {
            yield return ("corpus:" + name, bytes);
        }
    }

    private static List<(string Name, byte[] Bytes)> BuildShapes() =>
    [
        ("stored-1k", PseudoRandom(1024, 0x00C0FFEEu)),
        ("stored-256k", PseudoRandom(256 * 1024, 0xC0FFEEu)),
        ("fixed-small", Encoding.ASCII.GetBytes("q 1 0 0 1 72 720 cm /Im0 Do Q\n")),
        ("all-byte-values", AllByteValues()),
        ("one-byte", [0x41]),
        ("three-identical", [0x41, 0x41, 0x41]),
        ("window-edge", WindowEdge()),
        ("window-edge-exact", WindowEdgeExact()),
        ("max-match", MaxMatch()),
        ("million-identical", Repeated(1024 * 1024, (byte)'A')),
        ("length-64999", PseudoRandom(64999, 0x5EEDu)),
        ("length-65000", PseudoRandom(65000, 0x5EEDu)),
        ("length-65001", PseudoRandom(65001, 0x5EEDu)),
        ("length-65536", PseudoRandom(65536, 0x5EEDu)),
        ("structured-mix", StructuredMix(0xDEADBEEFu)),
        ("vendored-face", File.ReadAllBytes(SpecFixtures.ResolveRepositoryPath("src/Rendlio.Text/Assets/Fonts/Carlito-Regular.ttf"))),
    ];

    private static byte[] PseudoRandom(int length, uint seed)
    {
        byte[] bytes = new byte[length];
        uint state = seed;
        for (int i = 0; i < bytes.Length; i++)
        {
            state = (state * 1664525u) + 1013904223u;
            bytes[i] = (byte)(state >> 19);
        }

        return bytes;
    }

    private static byte[] Repeated(int length, byte value)
    {
        byte[] bytes = new byte[length];
        Array.Fill(bytes, value);
        return bytes;
    }

    private static byte[] AllByteValues()
    {
        byte[] bytes = new byte[256];
        for (int i = 0; i < bytes.Length; i++)
        {
            bytes[i] = (byte)i;
        }

        return bytes;
    }

    /// <summary>The repeat that sits at distance 32 768 — the largest RFC 1951 §3.2.5 expresses.</summary>
    /// <returns>65 561 bytes.</returns>
    private static byte[] WindowEdge()
    {
        byte[] marker = Encoding.ASCII.GetBytes("MARKER-AT-THE-WINDOW-EDGE");
        byte[] bytes = new byte[(2 * 32768) + marker.Length];

        marker.CopyTo(bytes, 0);
        PseudoRandom(32768 - marker.Length, 0x1234_5678u).CopyTo(bytes, marker.Length);
        PseudoRandom(32768, 0x1234_5678u).CopyTo(bytes, 32768);
        marker.CopyTo(bytes, 2 * 32768);

        return bytes;
    }

    /// <summary>
    /// A repeat at a distance of <b>exactly</b> 32 768, which is the largest RFC 1951 §3.2.5
    /// expresses and the one value an off-by-one in the match finder's lower bound drops.
    /// </summary>
    /// <remarks>
    /// <see cref="WindowEdge"/> is named for this and does not reach it: its two fills share a
    /// seed, so the region at 32 768 repeats the one at 25 and every match it produces sits at
    /// distance 32 743, while its two markers are 65 536 apart and outside the window altogether.
    /// Measured, not read: with the finder's lower bound moved up by one, that buffer's compressed
    /// bytes do not change at all, and this one's do. The marker is written twice into a single
    /// pseudo-random stream so that the pair is the only long match in the buffer, and it is placed
    /// at 100 rather than 0 so that the position is past <c>MaxDistance</c> and the bound is
    /// actually consulted.
    /// </remarks>
    /// <returns>33 000 bytes.</returns>
    private static byte[] WindowEdgeExact()
    {
        byte[] marker = Encoding.ASCII.GetBytes("MARKER-AT-THE-WINDOW-EDGE");
        byte[] bytes = PseudoRandom(33000, 0x0B1EC7EDu);

        marker.CopyTo(bytes, 100);
        marker.CopyTo(bytes, 100 + 32768);

        return bytes;
    }

    /// <summary>Four copies of a 258-byte unit, so length code 285 is the one that fires.</summary>
    /// <returns>1 032 bytes.</returns>
    private static byte[] MaxMatch()
    {
        byte[] unit = PseudoRandom(258, 0xABCDu);
        byte[] bytes = new byte[unit.Length * 4];
        for (int copy = 0; copy < 4; copy++)
        {
            unit.CopyTo(bytes, copy * unit.Length);
        }

        return bytes;
    }

    /// <summary>Runs of a motif interleaved with noise: match finder and literal path in one block.</summary>
    /// <param name="seed">The sequence's only input.</param>
    /// <returns>200 000 bytes.</returns>
    private static byte[] StructuredMix(uint seed)
    {
        byte[] bytes = new byte[200_000];
        uint state = seed;
        int i = 0;
        while (i < bytes.Length)
        {
            state = (state * 1664525u) + 1013904223u;
            int run = 1 + (int)((state >> 16) % 400);
            bool motif = ((state >> 8) & 1) == 0;

            for (int j = 0; j < run && i < bytes.Length; j++, i++)
            {
                if (motif)
                {
                    bytes[i] = (byte)"the quick brown fox "[j % 20];
                }
                else
                {
                    state = (state * 1664525u) + 1013904223u;
                    bytes[i] = (byte)(state >> 19);
                }
            }
        }

        return bytes;
    }
}
