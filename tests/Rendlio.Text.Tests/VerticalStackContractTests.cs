using System.Globalization;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Text.Tests;

/// <summary>
/// The seams FS-06 §9's own suite leaves to this one: the structure
/// <see cref="ShapedVerticalText.Clusters"/> promises about <see cref="ShapedVerticalText.Ops"/>,
/// what §9's <c>k</c> counts when a cluster draws nothing, whether the metrics cache
/// <see cref="TextShaper"/> gained for §9 keeps two faces apart, the cadence of §1's report over a
/// stack that resolves once per cluster, and the lock the new public member claims to take.
/// </summary>
/// <remarks>
/// <para>
/// Separate from <see cref="VerticalStackTests"/> for the reason <see cref="ShapingCoverageTests"/>
/// is separate from <see cref="TextShaperTests"/>: those are §9's four rules over the happy path,
/// and these are the sentences in <see cref="StackedCluster"/>'s and <see cref="TextShaper"/>'s own
/// documentation that would still read true if the code did the opposite.
/// </para>
/// <para>
/// <b>Two of §9's documented shapes are not reachable through the bundled set, and this suite says
/// so rather than pretending to reach them.</b> <see cref="StackedCluster.OpCount"/> is documented as
/// normally one, more when FS-06 §6.4's chain changed font part-way through a cluster, and zero when
/// the cluster drew nothing. Measured over the bundled faces it is always one: HarfBuzz hides a
/// default-ignorable as the space glyph at zero advance rather than deleting it whenever the face has
/// a space (Carlito and Caladea both do), and §6.4 re-resolves whole uncovered ranges, so a grapheme
/// cluster never splits across two faces here. So the shape is held as an <em>invariant</em> —
/// <see cref="Every_cluster_owns_its_own_ops_its_own_text_and_its_own_baseline"/> reads the ops
/// through <c>(FirstOp, OpCount)</c> and holds for a count of zero, one or many — rather than as a
/// case a fixture pretends to exhibit.
/// </para>
/// </remarks>
public sealed class VerticalStackContractTests
{
    /// <summary>How many threads the concurrency case stacks from — <see cref="ShapingCoverageTests"/>'.</summary>
    private const int Threads = 32;

    /// <summary>
    /// <c>Caladea-Regular.ttf</c>'s <c>hhea</c>, as <see cref="FontMetricsTests"/> pins it from the
    /// font's own binary: <c>unitsPerEm</c> 1000, ascender 900, descender −250, lineGap 0.
    /// </summary>
    /// <remarks>
    /// Restated here rather than reached for, because the point of
    /// <see cref="Each_requested_family_is_stacked_at_its_own_metrics"/> is to check the cache
    /// against a number that does not come out of this pipeline. Caladea is the discriminating face:
    /// its line height is 1.15 em against Carlito's 1.220703125, and its ascent 0.9 against
    /// Carlito's 0.9521484375 — so both of §9's vertical terms move when the family does.
    /// </remarks>
    private const int CaladeaAscender = 900;

    /// <summary><c>hhea.descender</c>, as the font states it — negative below the baseline.</summary>
    private const int CaladeaDescender = -250;

    /// <summary><c>hhea.lineGap</c>. Zero, which is why §5's third term cannot be told apart here.</summary>
    private const int CaladeaLineGap = 0;

    /// <summary>
    /// The texts the structural invariant runs over — one row per shape that could break the
    /// mapping between a cluster and its ops.
    /// </summary>
    /// <returns>Label and text.</returns>
    public static TheoryData<string, string> Structures() => new()
    {
        { "one cluster per character", "abc" },
        { "the fixture's own text: a composed pair then a would-be ligature", TextFixtures.VerticalStackText },
        { "a tab FS-06 §6.1 replaced with a space", "a\tb" },
        { "a zero-width cluster between two drawn ones", "a\u200Bb" },
        { "a cluster the §6.4 chain drew with another face", "\u0301a" },
        { "clusters no face covers at all", "中文中" },
        { "an astral character, two code units and one cluster", "a\U0001D400b" },
        { "an emoji ZWJ sequence, eight code units and one cluster", "\U0001F468\u200D\U0001F469\u200D\U0001F466" },
        { "right-to-left text, which §9 stacks like any other", TextFixtures.HebrewText },
        { "a control run §6.1 removes entirely, between two drawn clusters", "a\r\nb" },
    };

    [Theory]
    [MemberData(nameof(Structures))]
    public void Every_cluster_owns_its_own_ops_its_own_text_and_its_own_baseline(string label, string text)
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedVerticalText stack = run.ShapeVertical(text);

        // The offsets index the FILTERED text (FS-06 §6.1), which is the contract every consumer of
        // StackedCluster reads them under — FS-07's ToUnicode among them.
        string filtered = TextFilter.Filter(text);
        GraphemeSegmenter.Segment(filtered).Count.ShouldBe(stack.Clusters.Count, label);

        int nextStart = 0;
        int nextOp = 0;
        double firstBaseline = stack.Clusters.Count == 0 ? 0.0 : stack.Clusters[0].YBaselinePt;

        for (int index = 0; index < stack.Clusters.Count; index++)
        {
            StackedCluster cluster = stack.Clusters[index];
            string where = FormattableString.Invariant($"{label}: cluster {index}");

            // The clusters tile the filtered text, so no code unit is stacked twice and none is
            // dropped — a segmentation that lost one would lose a glyph off the stack.
            cluster.TextStart.ShouldBe(nextStart, where);
            cluster.TextLength.ShouldBeGreaterThan(0, where);
            nextStart += cluster.TextLength;

            // And the clusters tile the ops, in stack order: (FirstOp, OpCount) is a window into
            // Ops and the windows abut, which is what lets a caller read one cluster's drawing
            // without indexing its neighbour's.
            cluster.FirstOp.ShouldBe(nextOp, where);
            cluster.OpCount.ShouldBeGreaterThanOrEqualTo(0, where);
            nextOp += cluster.OpCount;

            IrTextOp[] own = [.. stack.Ops.Skip(cluster.FirstOp).Take(cluster.OpCount)];

            // The window's ops carry this cluster's characters and no others.
            string.Concat(own.Select(static op => op.Unicode))
                .ShouldBe(filtered.Substring(cluster.TextStart, cluster.TextLength), where);

            // §9 gives a cluster ONE baseline however many ops it took to draw it, and the advance
            // it is centred by is the advance those ops actually carry. The pen is accumulated the
            // way FS-06 §6.6 accumulates it — per op, in op order, from zero — so the comparison is
            // exact rather than approximate; a subtraction back off the cluster's x would not be.
            double advancePt = 0.0;
            foreach (IrTextOp op in own)
            {
                op.YBaselinePt.ShouldBe(cluster.YBaselinePt, where);
                op.XPt.ShouldBe(cluster.XPt + advancePt, where);
                op.SizePt.ShouldBe(ShapedRuns.SizePt, where);
                advancePt += op.Glyphs.Sum(static glyph => glyph.AdvPt);
            }

            advancePt.ShouldBe(cluster.AdvancePt, where);

            // The two placements, restated over this cluster's own numbers.
            cluster.XPt.ShouldBe(TextFixtures.VerticalAxisXPt - (cluster.AdvancePt / 2.0), where);
            cluster.YBaselinePt.ShouldBe(firstBaseline + (index * stack.PitchPt), where);
        }

        nextStart.ShouldBe(filtered.Length, label);
        nextOp.ShouldBe(stack.Ops.Count, label);
    }

    [Fact]
    public void A_cluster_that_draws_no_width_still_holds_its_own_stack_position()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // U+200B ZERO WIDTH SPACE is Cf, so UAX #29 makes it a cluster of its own, and it draws
        // nothing: HarfBuzz hides a default-ignorable the face has a space for as a zero-advance
        // invisible glyph. Whether that leaves an op behind is HarfBuzz's choice and not §9's —
        // Every_cluster_owns_its_own_ops holds either way — but the stack POSITION is §9's, and it
        // is the thing this pins.
        ShapedVerticalText stack = run.ShapeVertical("a\u200Bb");

        stack.Clusters.Count.ShouldBe(3);
        stack.Clusters[1].AdvancePt.ShouldBe(0.0);

        // §9's k counts the clusters of the text, so the third one sits TWO pitches below the first
        // and not one. A stack that skipped the cluster it could not see would draw the b where the
        // zero-width character belongs, and nothing about the page would look wrong.
        double first = stack.Clusters[0].YBaselinePt;
        stack.Clusters[1].YBaselinePt.ShouldBe(first + stack.PitchPt);
        stack.Clusters[2].YBaselinePt.ShouldBe(first + (2.0 * stack.PitchPt));

        // Falsifiable against the collapse: the same two visible characters with nothing between
        // them put the b one pitch down, so the assertion above is about the invisible cluster
        // rather than about arithmetic that could not come out otherwise.
        using var without = new ShaperRun(TestOptions.Default);
        ShapedVerticalText collapsed = without.ShapeVertical("ab");
        collapsed.Clusters.Count.ShouldBe(2);
        collapsed.Clusters[1].YBaselinePt.ShouldBe(collapsed.Clusters[0].YBaselinePt + collapsed.PitchPt);
        stack.Clusters[2].YBaselinePt.ShouldNotBe(collapsed.Clusters[1].YBaselinePt);

        // A cluster of no width is centred exactly ON the axis, which is the centring rule at its
        // degenerate end rather than a special case in it.
        stack.Clusters[1].XPt.ShouldBe(TextFixtures.VerticalAxisXPt);
    }

    [Fact]
    public void Filtering_runs_before_the_stack_is_cut_even_for_a_two_unit_control()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // FS-06 §6.1 strips C0 controls and §9 cuts what is left, in that order — so CR LF is not a
        // stack position at all. The order matters here in a way A_tab_is_stacked cannot show: at
        // the segmenter, CR LF is ONE cluster (UAX #29 GB3, and GraphemeSegmenterTests holds that
        // row), so a §9 that cut the stored text first would stack three clusters and leave the
        // middle one to be dropped later — putting the b one pitch too far down.
        ShapedVerticalText stack = run.ShapeVertical("a\r\nb");

        GraphemeSegmenter.Segment("a\r\nb").Count.ShouldBe(3);
        stack.Clusters.Count.ShouldBe(2);
        stack.Clusters.Select(static cluster => cluster.TextLength).ShouldBe([1, 1]);
        stack.Ops.Select(static op => op.Unicode).ShouldBe(["a", "b"]);
        stack.Clusters[1].YBaselinePt.ShouldBe(stack.Clusters[0].YBaselinePt + stack.PitchPt);
    }

    [Fact]
    public void Each_requested_family_is_stacked_at_its_own_metrics()
    {
        // FS-06 §9 needs an Ascent and a line height per stacked cell, so TextShaper memoises
        // FontMetrics per IrFontId beside its face cache. A cache keyed on anything coarser would
        // stack a whole sheet at whichever family reached it first — and every stack on the sheet
        // would still be internally consistent, so nothing but a second family can see it.
        Stack(caladeaFirst: false);
        Stack(caladeaFirst: true);

        static void Stack(bool caladeaFirst)
        {
            using var run = new ShaperRun(TestOptions.Default);
            string where = FormattableString.Invariant($"Caladea first: {caladeaFirst}");

            ShapedVerticalText first = caladeaFirst
                ? run.ShapeVertical("abc", CaladeaTables.Family)
                : run.ShapeVertical("abc");
            ShapedVerticalText second = caladeaFirst
                ? run.ShapeVertical("abc")
                : run.ShapeVertical("abc", CaladeaTables.Family);

            ShapedVerticalText caladea = caladeaFirst ? first : second;
            ShapedVerticalText carlito = caladeaFirst ? second : first;

            // Two faces, so two ids — otherwise the cache has nothing to tell apart.
            caladea.Ops[0].FontId.ShouldNotBe(carlito.Ops[0].FontId, where);

            // Caladea's own hhea, restated: §5's (Ascent + Descent + LineGap) × sizePt over a
            // 1000-unit em, term for term and in that association, so the expected value is the
            // FS's arithmetic rather than a capture.
            double ascent = CaladeaAscender / (double)CaladeaTables.UnitsPerEm;
            double descent = -CaladeaDescender / (double)CaladeaTables.UnitsPerEm;
            double lineGap = CaladeaLineGap / (double)CaladeaTables.UnitsPerEm;

            caladea.PitchPt.ShouldBe((ascent + descent + lineGap) * ShapedRuns.SizePt, where);
            caladea.Clusters[0].YBaselinePt.ShouldBe(
                TextFixtures.VerticalStackTopPt + (ascent * ShapedRuns.SizePt),
                where);

            // And Carlito's are still Carlito's — the cache served each face its own, whichever
            // order they were asked in.
            FontMetrics carlitoMetrics = FontMeasurement.ReadMetrics(run.Resolver.GetFace(carlito.Ops[0].FontId));
            carlito.PitchPt.ShouldBe(carlitoMetrics.LineHeightPt(ShapedRuns.SizePt), where);
            carlito.PitchPt.ShouldNotBe(caladea.PitchPt, where);
            carlito.Clusters[0].YBaselinePt.ShouldNotBe(caladea.Clusters[0].YBaselinePt, where);
        }
    }

    [Fact]
    public void A_stacked_cells_substitution_is_reported_once_and_not_once_per_cluster()
    {
        using var stacked = new ShaperRun(TestOptions.Default);

        // §9 resolves the requested family once for its metrics and then once more per cluster, so
        // this cell asks FS-06 §1 the same question seven times. §1's reporting contract is per
        // decision, not per question: a stack that multiplied the answer would put six extra rows
        // and six extra warnings in the report of one cell, and the reader would read six failures
        // where the engine made one substitution.
        stacked.ShapeVertical("abcdef", UnavailableFamily);

        stacked.Report.Fonts.Substitutions.ShouldHaveSingleItem();
        stacked.Report.Fonts.Missing.ShouldHaveSingleItem().ShouldBe(UnavailableFamily);
        stacked.Warnings(TextWarnings.FontNotAvailable).ShouldHaveSingleItem();
        stacked.Feature(Features.F_TXT_Resolution, FeatureStatus.Approximated)
            .ShouldNotBeNull()
            .Count.ShouldBe(1);

        // The control: one horizontal run of the same six characters in the same family asks once
        // and gets the same report. So the claim is that stacking changed nothing about §1's
        // cadence, not merely that some number happened to be one.
        using var line = new ShaperRun(TestOptions.Default);
        line.ShapeText("abcdef", UnavailableFamily);

        line.Report.Fonts.Substitutions.Select(static row => (row.Requested, row.Used, row.Reason))
            .ShouldBe(stacked.Report.Fonts.Substitutions.Select(static row => (row.Requested, row.Used, row.Reason)));
        line.Warnings(TextWarnings.FontNotAvailable).Count.ShouldBe(
            stacked.Warnings(TextWarnings.FontNotAvailable).Count);
    }

    [Fact]
    public void An_empty_stacked_cell_records_that_the_pipeline_ran_and_nothing_more()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // The whole report of a rotated cell with no text, stated rather than sampled. §9 resolves
        // the font before it cuts anything — its pitch and first baseline are the face's — so §1
        // really did run and says so, where a horizontal segment of one empty run skips the request
        // altogether and records only §6. Neither is a warning and neither is a location where
        // something was drawn: F-TXT-vertical is what says something was, and it is absent.
        run.ShapeVertical(string.Empty);

        run.FeatureEntries.ShouldBe(
        [
            (Features.F_TXT_Resolution, FeatureStatus.Rendered),
            (Features.F_TXT_Shaping, FeatureStatus.Rendered),
        ]);
        run.Report.Warnings.ShouldBeEmpty();

        using var line = new ShaperRun(TestOptions.Default);
        line.ShapeText(string.Empty);
        line.FeatureEntries.ShouldBe([(Features.F_TXT_Shaping, FeatureStatus.Rendered)]);
    }

    [Fact]
    public void Stacking_one_cell_from_many_threads_is_the_stacking_of_one()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // TextShaper's contract says every PUBLIC member takes one lock, because a HarfBuzz
        // hb_font_t is not safe to shape with from two threads at once and the caches behind it are
        // shared. ShapeVertical is a new public member and it shapes once per cluster, so it holds
        // that lock across many more calls than ShapeCell does; nothing else in this suite calls it
        // from more than one thread, so without this the claim is only a comment.
        string[] texts = [TextFixtures.VerticalStackText, "a\u200Bb", "\u0301a", "中"];
        string[] results = new string[Threads];

        Parallel.For(0, Threads, index =>
        {
            results[index] = Describe(run.ShapeVertical(texts[index % texts.Length]));
        });

        for (int index = 0; index < Threads; index++)
        {
            using var alone = new ShaperRun(TestOptions.Default);
            results[index].ShouldBe(
                Describe(alone.ShapeVertical(texts[index % texts.Length])),
                FormattableString.Invariant($"thread {index} stacked text {index % texts.Length} differently"));
        }
    }

    /// <summary>A family no source in this repo carries, so §1 answers it at step 5 or 6.</summary>
    private const string UnavailableFamily = "Rendlio Unavailable Stack Family";

    /// <summary>
    /// One stack as text — every number §9 placed, in stack order.
    /// </summary>
    /// <remarks>
    /// The pitch and both coordinates of every cluster, plus each op's glyphs, so a face mutated
    /// under a racing call shows as a result that is nobody's — <see cref="ShapingCoverageTests"/>'
    /// own comparison, with §9's placements added.
    /// </remarks>
    /// <param name="stack">The stack.</param>
    /// <returns>The description.</returns>
    private static string Describe(ShapedVerticalText stack) =>
        string.Create(CultureInfo.InvariantCulture, $"{stack.PitchPt}/{stack.MissingGlyphCount}#") +
        string.Join(
            "|",
            stack.Clusters.Select(cluster => string.Create(
                CultureInfo.InvariantCulture,
                $"{cluster.TextStart}+{cluster.TextLength}:{cluster.XPt}:{cluster.YBaselinePt}:{cluster.AdvancePt}:" +
                $"{string.Join(",", stack.Ops.Skip(cluster.FirstOp).Take(cluster.OpCount).Select(op => string.Create(CultureInfo.InvariantCulture, $"{op.FontId}/{op.XPt}/{string.Join("+", op.Glyphs.Select(glyph => string.Create(CultureInfo.InvariantCulture, $"{glyph.Gid}@{glyph.AdvPt}")))}")))}")));
}
