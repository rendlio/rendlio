namespace Rendlio.Text.Tests;

/// <summary>
/// <see cref="GlyphUsage"/>'s thread-safety contract: the union FS-06 §11.1 accumulates over a whole
/// document may not depend on the interleaving of the threads that filled it.
/// </summary>
/// <remarks>
/// <para>
/// The type's own summary states the claim — "every member takes one lock, for the reason
/// <c>TextShaper</c>'s do: a conversion that shapes sheets in parallel would otherwise be mutating
/// one accumulator from several threads, and the union it produced would depend on the interleaving"
/// — and <c>FontSubsetterTests</c> reaches it from one thread only. So without this file the claim is
/// a comment, in the shape <c>ShapingCoverageTests.Shaping_one_cell_from_many_threads_is_the_shaping
/// _of_one</c> already gives the shaper's.
/// </para>
/// <para>
/// It is worth its own suite because the two ways this contract fails are different failures. A lost
/// <c>Add</c> is a gid missing from the retained set, which moves the §11.5 tag and the subset bytes
/// — the front's determinism metric, and a conversion that would then embed a font missing a glyph
/// the document draws. A read racing a write is an <c>InvalidOperationException</c> out of a sorted
/// collection mid-enumeration, which is a crash at the last step of a conversion that had otherwise
/// finished. The first is silent, the second is loud, and neither is reachable from a single-threaded
/// suite.
/// </para>
/// <para>
/// Shaping itself happens up front and on one thread. <c>TextShaper</c> owns its own lock and has its
/// own test for it; what is under test here is the accumulator, so the lines are shaped once and only
/// the accumulation is contended.
/// </para>
/// </remarks>
public sealed class GlyphUsageConcurrencyTests
{
    /// <summary>How many threads contend for the accumulator.</summary>
    private const int Workers = 16;

    /// <summary>How many times each worker adds its line.</summary>
    private const int Rounds = 40;

    /// <summary>
    /// Text whose clusters between them reach distinct lead glyphs, a ligature and a composite — so a
    /// dropped <see cref="GlyphUsage.Add(ShapedLine)"/> is visible in the retained set rather than
    /// hidden behind another worker having added the same gid.
    /// </summary>
    private static readonly string[] Texts = ["fi", "é", "A", " ", "Wave", "0123456789"];

    [Fact]
    public void Accumulating_from_many_threads_is_the_accumulation_of_one()
    {
        using var run = new ShaperRun(TestOptions.Default);
        ShapedLine[] lines = [.. Texts.Select(text => run.ShapeText(text))];

        var sequential = new GlyphUsage();
        for (int round = 0; round < Rounds; round++)
        {
            foreach (ShapedLine line in lines)
            {
                sequential.Add(line);
            }
        }

        var contended = new GlyphUsage();
        Parallel.For(0, Workers, worker =>
        {
            for (int round = 0; round < Rounds; round++)
            {
                contended.Add(lines[(worker + round) % lines.Length]);
            }
        });

        // The union is the same set, whatever order it arrived in — every worker added every line, so
        // a lost update shows as a gid the sequential run has and this one does not.
        contended.FontIds.ShouldBe(sequential.FontIds);
        foreach (int fontId in sequential.FontIds)
        {
            contended.RetainedGids(fontId).ShouldBe(sequential.RetainedGids(fontId), $"font {fontId}");
            contended.GidToUnicode(fontId).ShouldBe(sequential.GidToUnicode(fontId), $"font {fontId}");
        }

        // And therefore so is FS-06 §11.5's tag, which is the whole reason the union has to be
        // order-independent: a subset tagged from a set that lost a gid is a different font.
        byte[] digest = new byte[32];
        FontSubsetter.SubsetTag(digest, contended.RetainedGids(0))
            .ShouldBe(FontSubsetter.SubsetTag(digest, sequential.RetainedGids(0)));
    }

    [Fact]
    public void A_handoff_snapshot_can_be_read_while_another_thread_is_still_adding()
    {
        using var run = new ShaperRun(TestOptions.Default);
        ShapedLine[] lines = [.. Texts.Select(text => run.ShapeText(text))];
        var usage = new GlyphUsage();

        // Both members hand back a snapshot rather than a view, which is what makes reading one while
        // a cell is still being added safe. Enumerated to the end inside the loop: a live sorted
        // collection handed out of the lock throws on the next Add, and one enumerated lazily would
        // throw in the assertion instead of here.
        Parallel.For(0, Workers, worker =>
        {
            for (int round = 0; round < Rounds; round++)
            {
                if ((worker % 2) == 0)
                {
                    usage.Add(lines[(worker + round) % lines.Length]);
                    continue;
                }

                ushort[] gids = [.. usage.RetainedGids(0)];
                gids.ShouldBeInOrder();
                gids[0].ShouldBe((ushort)0, "FS-06 §11.1 retains gid 0 in every snapshot");

                KeyValuePair<ushort, string>[] map = [.. usage.GidToUnicode(0)];
                map.Select(static entry => entry.Key).ShouldBeInOrder();
            }
        });

        // The readers took nothing away: the writers' whole union is still there at the end.
        var expected = new GlyphUsage();
        foreach (ShapedLine line in lines)
        {
            expected.Add(line);
        }

        usage.RetainedGids(0).ShouldBe(expected.RetainedGids(0));
        usage.GidToUnicode(0).ShouldBe(expected.GidToUnicode(0));
    }
}
