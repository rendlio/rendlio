using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Text.Tests;

/// <summary>
/// FS-06 §11.1's union has an owner — <see cref="TextShaper.Usage"/> — and this is what holds it to
/// the four claims OPEN-18 rests on: <see cref="TextShaper.Shape"/>, <see cref="TextShaper.ShapeCell"/>
/// and <see cref="TextShaper.ShapeVertical"/> each record what they drew, and
/// <see cref="TextShaper.Measure"/> records nothing.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the recording direction is asserted per entry point rather than once.</b> The three drawing
/// methods reach the accumulator by three different routes — <c>Shape</c> delegates to
/// <c>ShapeCell</c>, <c>ShapeCell</c> records a <see cref="ShapedCell"/>, <c>ShapeVertical</c> records
/// a <see cref="ShapedVerticalText"/> built from its own per-cluster segments — so one of them losing
/// its <c>Usage.Add</c> is a change no other assertion in this suite would see. What it produces is a
/// PDF whose subset lacks a gid the page draws, which is silent at the seam and reaches the reader as
/// a <c>.notdef</c> box: the exact failure OPEN-18 chose a shaper-owned union to make unreachable.
/// </para>
/// <para>
/// <b>And why <c>Measure</c>'s silence is asserted with a gid that is only ever measured.</b> An
/// assertion that the union is empty after a lone <c>Measure</c> passes just as well if the shaper
/// records into it and the measurement drew nothing. So the sharp form is a measurement whose glyphs
/// share none of the drawn text's, and the claim is that those gids are absent from a union the same
/// shaper filled from a drawing call — over-retention being a size cost the §11.5 tag absorbs
/// deterministically, where under-retention is the fidelity defect.
/// </para>
/// <para>
/// <c>GlyphUsageConcurrencyTests</c> owns the accumulator's own contract and
/// <c>FontSubsetterTests</c> owns what §11 makes of it; this file is about which object fills it.
/// </para>
/// </remarks>
public sealed class ShaperGlyphUsageTests
{
    /// <summary>
    /// A string with a cluster of two characters and several ordinary glyphs, so a lost recording is
    /// visible as a missing gid rather than hidden behind another cluster having added the same one.
    /// </summary>
    private const string DrawnText = "Cafe\u0301s";

    [Fact]
    public void Shape_records_every_gid_it_drew_into_the_shapers_own_union()
    {
        using var run = new ShaperRun(TestOptions.Default);
        ShapedLine line = run.ShapeText(DrawnText);

        GlyphUsage usage = run.Shaper.Usage;
        int fontId = line.Ops.ShouldHaveSingleItem().FontId;

        usage.FontIds.ShouldBe([fontId]);
        usage.RetainedGids(fontId).ShouldBe(Retained(line.Ops));

        // FS-06 §11.6's lead-glyph rule came with the gids: Carlito draws e + U+0301 as one glyph, and the
        // cluster map the shaper recorded is what maps it back to the two characters it was typed as.
        usage.GidToUnicode(fontId)[line.Ops[0].Glyphs[3].Gid].ShouldBe("e\u0301");
    }

    [Fact]
    public void ShapeCell_records_every_segment_of_a_wrapped_cell()
    {
        // The union is the document's, so a cell FS-03 broke over two segments contributes both —
        // and the second segment's glyphs are ones the first does not carry, so an accumulation
        // that stopped after segment one is visible here rather than merely unproven.
        using var run = new ShaperRun(TestOptions.Default);
        ShapedCell cell = run.Shaper.ShapeCell(
            [[ShapedRuns.Of("Total")], [ShapedRuns.Of("1,234.50")]],
            TestLocations.Cell);

        IReadOnlyList<IrTextOp> ops = [.. cell.Lines.SelectMany(static line => line.Ops)];
        GlyphUsage usage = run.Shaper.Usage;
        int fontId = ops.Select(static op => op.FontId).Distinct().ShouldHaveSingleItem();

        cell.Lines.Count.ShouldBe(2);
        usage.FontIds.ShouldBe([fontId]);
        usage.RetainedGids(fontId).ShouldBe(Retained(ops));

        // Non-vacuity: the two segments really do draw different glyphs, so the equality above is a
        // statement about both of them.
        Retained(cell.Lines[0].Ops).ShouldNotBe(Retained(cell.Lines[1].Ops));
    }

    [Fact]
    public void ShapeVertical_records_every_cluster_of_the_stack()
    {
        // FS-06 §9's stack is one cell of drawn text like any other, and its clusters carry §11.6's
        // strings: each grapheme cluster is shaped in isolation, so its whole string leads its own
        // first glyph.
        const string stackText = "Wave";
        using var run = new ShaperRun(TestOptions.Default);
        ShapedVerticalText stack = run.ShapeVertical(stackText);

        GlyphUsage usage = run.Shaper.Usage;
        int fontId = stack.Ops.Select(static op => op.FontId).Distinct().ShouldHaveSingleItem();

        stack.Clusters.Count.ShouldBe(stackText.Length);
        usage.FontIds.ShouldBe([fontId]);
        usage.RetainedGids(fontId).ShouldBe(Retained(stack.Ops));

        IReadOnlyDictionary<ushort, string> unicode = usage.GidToUnicode(fontId);
        foreach (StackedCluster cluster in stack.Clusters)
        {
            cluster.OpCount.ShouldBeGreaterThan(0, "every cluster of 'Wave' draws");
            unicode[stack.Ops[cluster.FirstOp].Glyphs[0].Gid]
                .ShouldBe(stackText.Substring(cluster.TextStart, cluster.TextLength));
        }
    }

    [Fact]
    public void Measure_records_nothing_even_when_the_same_shaper_has_drawn()
    {
        // FS-03 §8.1 measures a display the # repeats then replace, and §8.7 reshapes at up to twenty
        // candidate sizes. Those gids are not gids the document draws, so §11.1's union may not hold
        // them — and the assertion is made against a union the same shaper has already filled from a
        // drawing call, so "empty" is not what makes it pass.
        using var run = new ShaperRun(TestOptions.Default);
        ShapedLine measured = run.Shaper.Measure([ShapedRuns.Of("zephyr")], TestLocations.Cell);
        ShapedLine drawn = run.ShapeText("A");

        GlyphUsage usage = run.Shaper.Usage;
        int fontId = drawn.Ops.ShouldHaveSingleItem().FontId;

        usage.RetainedGids(fontId).ShouldBe(Retained(drawn.Ops));

        ushort[] measuredOnly = [.. Retained(measured.Ops).Where(gid => gid != 0)];
        measuredOnly.ShouldNotBeEmpty("'zephyr' has to draw something for this to be an assertion");
        measuredOnly.ShouldAllBe(gid => !usage.RetainedGids(fontId).Contains(gid));
        usage.GidToUnicode(fontId).Values.ShouldBe(["A"]);
    }

    [Fact]
    public void Measuring_before_any_drawing_leaves_the_union_untouched()
    {
        using var run = new ShaperRun(TestOptions.Default);
        run.Shaper.Measure([ShapedRuns.Of(DrawnText)], TestLocations.Cell).Ops.ShouldNotBeEmpty();

        // The face resolved — FS-06 §1's reporting is per family and fires from Measure — and still
        // nothing is in the union, which is what makes the two questions separate.
        run.Resolver.GetFace(0).UsedFamily.ShouldBe(ShapedRuns.BundledFamily);
        run.Shaper.Usage.FontIds.ShouldBeEmpty();
        run.Shaper.Usage.RetainedGids(0).ShouldBe([(ushort)0]);
    }

    [Fact]
    public void The_committed_min_text_handoff_reproduces_from_the_shapers_own_union()
    {
        // spec/fixtures/PDF/min-text's handoff, produced again here without a GlyphUsage ever being
        // constructed or Added to by this test: shape the recipe, hand the shaper's own union to
        // FS-06 §11, and compare against the committed file. MinTextRecipe takes the same route, so
        // this is what would notice it being reverted to one assembled beside the shaper — the bytes
        // are identical either way, and nothing else in the suite reads the route.
        var report = new ReportBuilder(TextWarnings.Messages);
        var resolver = new FontResolver(new FontResolverOptions(), report);
        using var shaper = new TextShaper(resolver, report);

        foreach (MinTextRecipe.TextRecipe recipe in MinTextRecipe.Runs)
        {
            shaper.Shape(
                [new StyledRun(recipe.Text, new FontKey(MinTextRecipe.Family, Bold: false, Italic: false), recipe.SizePt, recipe.Rgba)],
                MinTextRecipe.Location);
        }

        FontSubset subset = new FontSubsetter(resolver, report)
            .SubsetAll(shaper.Usage, MinTextRecipe.Location)
            .ShouldHaveSingleItem();

        MinTextRecipe.Handoff(subset).ShouldBe(
            File.ReadAllText(TextRepoPaths.FixtureFile(MinTextRecipe.Fixture, MinTextRecipe.HandoffFile)),
            "the committed font-0.handoff.json is no longer what the shaper's own union subsets to");
    }

    [Fact]
    public void The_stack_overload_a_caller_can_reach_accumulates_what_the_shaper_accumulated()
    {
        // GlyphUsage.Add(ShapedVerticalText) is public, and in the shipped route the shaper is its
        // only caller — so nothing else in this suite exercises the member from the outside. A
        // consumer's own accumulator, handed the same stack, has to reach the same union: the two
        // are one code path today, and this is what would notice the hand route being changed (or
        // the recording one being switched to read Ops) without the other following.
        using var run = new ShaperRun(TestOptions.Default);
        ShapedVerticalText stack = run.ShapeVertical("Wave");

        var byHand = new GlyphUsage();
        byHand.Add(stack);

        GlyphUsage recorded = run.Shaper.Usage;
        recorded.FontIds.ShouldNotBeEmpty("the stack drew nothing, so there is nothing to compare");
        byHand.FontIds.ShouldBe(recorded.FontIds);

        foreach (int fontId in recorded.FontIds)
        {
            byHand.RetainedGids(fontId).ShouldBe(recorded.RetainedGids(fontId));
            byHand.GidToUnicode(fontId).ShouldBe(recorded.GidToUnicode(fontId));
        }

        // What the overload reads is Lines, and Lines is the per-cluster segment list the §9 ops
        // were translated from — one entry per cluster, no skips. A loop that ever stopped adding
        // one would hand §11.6 a map short of that cluster's string while Clusters still named it.
        stack.Lines.Count.ShouldBe(stack.Clusters.Count);
    }

    [Fact]
    public void The_union_outlives_the_shapers_disposal_because_the_host_subsets_after_LAYOUT()
    {
        // Usage's remarks claim this outright and a conversion depends on it: the host reads the
        // union once LAYOUT has returned, which is after the stage that owns the shaper has ended
        // and closed its faces. TextShaperTests pins that the shaper itself then refuses; what is
        // asserted here is the other half, that the union it filled is still readable.
        GlyphUsage usage;
        ushort[] drawn;
        int fontId;

        using (var run = new ShaperRun(TestOptions.Default))
        {
            ShapedLine line = run.ShapeText(DrawnText);
            usage = run.Shaper.Usage;
            fontId = line.Ops.ShouldHaveSingleItem().FontId;
            drawn = Retained(line.Ops);

            run.Shaper.Dispose();
            Should.Throw<ObjectDisposedException>(() => run.ShapeText(DrawnText));
        }

        usage.FontIds.ShouldBe([fontId]);
        usage.RetainedGids(fontId).ShouldBe(drawn);
        usage.GidToUnicode(fontId).ShouldNotBeEmpty();
    }

    /// <summary>
    /// FS-06 §11.1's retained set for ops that are all one face: their gids plus the always-retained
    /// gid 0, ascending and without repeats — what <see cref="GlyphUsage.RetainedGids"/> owes.
    /// </summary>
    /// <param name="ops">The ops.</param>
    /// <returns>The set.</returns>
    private static ushort[] Retained(IEnumerable<IrTextOp> ops) =>
        [.. ops.SelectMany(static op => op.Glyphs).Select(static glyph => glyph.Gid).Append((ushort)0).Distinct().Order()];
}
