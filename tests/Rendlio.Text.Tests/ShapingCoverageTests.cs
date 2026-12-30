using System.Globalization;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Text.Tests;

/// <summary>
/// FS-06 §6.4's font itemization at the seams <see cref="TextShaperTests"/> leaves to it: what a
/// hop does to the width FS-06 §8 reads, what "restricted to fonts covering that range" means when
/// no one font covers all of it, when two ranges become one op, and which resolution steps put a
/// family on <c>fonts.missing[]</c>.
/// </summary>
/// <remarks>
/// Separate from <see cref="TextShaperTests"/> because these are the rules stated in prose in
/// FS-06 §6.4 and in <c>FontResolver.ResolveScriptFallback</c>'s own documentation rather than the
/// pipeline's happy path — each one is a sentence that would still read true if the code did the
/// opposite, which is exactly what a test is for.
/// </remarks>
public sealed class ShapingCoverageTests
{
    /// <summary>
    /// A Latin-script character no bundled face carries, so a chain that starts at Carlito walks
    /// past Caladea and ends at step 6 — which is Carlito again.
    /// </summary>
    /// <remarks>
    /// U+A730 LATIN LETTER SMALL CAPITAL F. Latin rather than Han (which
    /// <c>TextShaperTests</c> uses) on purpose: it has to sit in the SAME script span as the
    /// letters around it, because §6.2 cuts a Han character into a span of its own and a span with
    /// one range never reaches the merge this suite is about.
    /// </remarks>
    private const string UncoveredLatin = "ꜰ";

    [Fact]
    public void One_styled_run_split_by_a_hop_still_reports_one_width()
    {
        using TempFontDirectory directory = TempFontDirectory.Create().With(TextFixtures.SansRegular);
        using var run = new ShaperRun(TestOptions.WithFontsDirectory(directory.Path));

        // The fixture face covers the ten digits and nothing else, so this ONE styled run becomes
        // two ops in two fonts.
        ShapedLine line = run.Shape(ShapedRuns.Of("5A", TextFixtures.SansFamily));

        line.Ops.Count.ShouldBe(2);
        line.Ops[0].FontId.ShouldNotBe(line.Ops[1].FontId);

        // FS-06 §8 reads RunAdvancesPt by styled run — "the §8 child needs wRun" — so a run the
        // font itemizer split is still ONE width, not two and not the last one. Index-aligned with
        // what the caller passed, which is what makes a decoration rectangle land under the whole
        // run rather than under its tail.
        double first = line.Ops[0].Glyphs.Sum(glyph => glyph.AdvPt);
        double second = line.Ops[1].Glyphs.Sum(glyph => glyph.AdvPt);
        line.RunAdvancesPt.ShouldHaveSingleItem().ShouldBe(first + second);
        line.AdvancePt.ShouldBe(first + second);

        // And the pen carried across the hop: the second op starts where the first one ended.
        line.Ops[0].XPt.ShouldBe(0.0);
        line.Ops[1].XPt.ShouldBe(first);
    }

    [Fact]
    public void A_range_no_single_font_covers_whole_goes_to_the_last_resort()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // "restricted to fonts covering that range" is ALL of it: a face qualifies by covering
        // every code point, so a maximal uncovered range is never split across two fallback faces.
        // U+A730 and U+0301 is the pair that makes that falsifiable — Caladea maps U+0301 (and is
        // chosen for it alone, which the sibling assertion below pins) and maps no U+A730, so a
        // chain that asked "does this face cover ANY of the range" would stop at Caladea here.
        ShapedLine line = run.Shape(ShapedRuns.Of(UncoveredLatin + "́"));

        IrTextOp op = line.Ops.ShouldHaveSingleItem();
        op.Glyphs.Select(glyph => glyph.Gid).ShouldBe([CarlitoTables.Notdef, CarlitoTables.Notdef]);
        op.Glyphs.Select(glyph => glyph.Gid).ShouldNotContain(CaladeaTables.CombiningAcute);
        line.MissingGlyphCount.ShouldBe(2);

        // The chain ended at step 6, which is the family that was asked for — so no substitution,
        // and no second face was ever opened.
        op.FontId.ShouldBe(0);
        run.Resolver.GetFace(0).UsedFamily.ShouldBe(ShapedRuns.BundledFamily);
        run.Report.Fonts.Substitutions.ShouldBeEmpty();
        run.Report.Fonts.Missing.ShouldBeEmpty();
        run.Warnings(TextWarnings.FontNotAvailable).ShouldBeEmpty();

        // The control: the same accent ALONE is a range Caladea covers, and then it is chosen. So
        // the case above is the all-or-nothing rule and not simply a chain that never picks
        // Caladea.
        using var alone = new ShaperRun(TestOptions.Default);
        alone.Shape(ShapedRuns.Of("́"))
            .Ops.ShouldHaveSingleItem()
            .Glyphs.ShouldHaveSingleItem()
            .Gid.ShouldBe(CaladeaTables.CombiningAcute);
    }

    [Fact]
    public void Ranges_that_end_on_the_same_face_are_one_op_and_not_three()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // Covered / uncovered / covered inside one Latin span, where the uncovered range's chain
        // runs out and comes back to the font the span was already shaped with. "Each distinct
        // font produces a separate shaping run" splits where the FONT changes, not where the
        // question was asked — so this is one op with a placeholder in the middle, not three ops
        // sharing a font id.
        ShapedLine line = run.Shape(ShapedRuns.Of("A" + UncoveredLatin + "V"));

        IrTextOp op = line.Ops.ShouldHaveSingleItem();
        op.Unicode.ShouldBe("A" + UncoveredLatin + "V");
        op.Glyphs.Select(glyph => glyph.Gid).ShouldBe(
            [CarlitoTables.CapitalA, CarlitoTables.Notdef, CarlitoTables.CapitalV]);

        // Only the character no font could draw is counted; the two around it were drawn.
        line.MissingGlyphCount.ShouldBe(1);
        run.Report.Fonts.Substitutions.ShouldBeEmpty();
        run.Report.Fonts.Missing.ShouldBeEmpty();

        // The neighbouring rule, for contrast: a script change DOES cut, even on one font. The Han
        // character is a span of its own, so the same shape in a different script is three ops —
        // which is what makes the single op above a statement about coverage and not about text.
        using var han = new ShaperRun(TestOptions.Default);
        han.Shape(ShapedRuns.Of("A中V")).Ops.Count.ShouldBe(3);
    }

    [Fact]
    public void A_family_a_metric_substitute_answered_is_not_reported_missing_by_a_hop()
    {
        using var run = new ShaperRun(TestOptions.Default with
        {
            MetricSubstitutions = new FakeMetricSubstitutionTable().With(
                MetricRequest,
                CaladeaTables.Family,
                FontSubstitutionReason.MetricSubstitute),
        });

        // Step 4 answers the request with Caladea — through the BUNDLED set, which is the only
        // place FS-06 §3's substitute is matched — and then U+05D0 is a character Caladea does not
        // have and Liberation Sans does, so §6.4 hops there. FS-06 §1 appends a family to
        // fonts.missing[] when it was "resolved ONLY by step 5/6", and §3's own rule says a step-4
        // hit must not append; the third source in ResolvedBeforeStepFive's list of steps 1–4 is
        // this one, and it is the only one no other case here reaches.
        ShapedLine line = run.Shape(ShapedRuns.Of("Aא", MetricRequest));

        line.Ops.Count.ShouldBe(2);
        run.Resolver.GetFace(line.Ops[0].FontId).Source.ShouldBe(FontSource.MetricSubstitute);
        run.Resolver.GetFace(line.Ops[0].FontId).UsedFamily.ShouldBe(CaladeaTables.Family);
        run.Resolver.GetFace(line.Ops[1].FontId).Source.ShouldBe(FontSource.ScriptFallback);

        run.Report.Fonts.Missing.ShouldBeEmpty();

        // Both decisions are still on the record — the metric substitution and the fallback — so
        // nothing was silenced to keep the family off the missing list.
        run.Report.Fonts.Substitutions.Select(row => (row.Used, row.Reason)).ShouldBe(
        [
            (CaladeaTables.Family, FontSubstitutionReason.MetricSubstitute),
            ("Liberation Sans", FontSubstitutionReason.Fallback),
        ]);
        run.Warnings(TextWarnings.MetricCompatibleSubstitution).ShouldHaveSingleItem();
        run.Warnings(TextWarnings.CharactersFromAnotherFont).ShouldHaveSingleItem();
        run.Warnings(TextWarnings.FontNotAvailable).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Calibri", "Carlito")]
    [InlineData("Cambria", "Caladea")]
    [InlineData("Nobody's Font", "Carlito")]
    public void Characters_no_font_has_are_a_missing_glyph_and_no_second_substitution(string requested, string used)
    {
        // The box is the last resort's, and that is no news about the family: W5004 says what is missing.
        // "Drawn with 'Carlito'" would be false of a character that is not drawn, and in a Calibri cell
        // Carlito is the font already.
        using var run = new ShaperRun(TestOptions.Default);

        run.Shaper.ShapeCell([[ShapedRuns.Of("A" + UncoveredLatin + "日", requested)]], TestLocations.Cell).MissingGlyphCount.ShouldBe(2);
        run.Report.Fonts.Substitutions.ShouldHaveSingleItem().Used.ShouldBe(used);
        run.Warnings(TextWarnings.CharactersFromAnotherFont).ShouldBeEmpty();
        run.Warnings(TextWarnings.MissingGlyphs).ShouldHaveSingleItem();
    }

    [Fact]
    public void The_report_does_not_say_of_a_font_in_use_that_it_is_not_there()
    {
        // F-TXT-resolution has one detail for a missing family and for one that lacks some characters, so
        // it has to be true of both (RE-522).
        using var run = new ShaperRun(TestOptions.Default);

        run.Shape(ShapedRuns.Of("Aא"));

        run.Report.Fonts.Missing.ShouldBeEmpty();
        run.Feature(Features.F_TXT_Resolution, FeatureStatus.Approximated).ShouldNotBeNull().Detail
            .ShouldNotBeNull().ShouldContain("was not available or lacks some of the characters");
    }

    [Fact]
    public void A_cell_with_no_segments_shapes_to_nothing_and_still_records_the_pipeline()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // ShapeCell's segments "may be empty" — an empty cell FS-03 handed on. The count is zero,
        // so §6.7 has nothing to warn about, and the faithful entry still says the pipeline ran.
        ShapedCell cell = run.Shaper.ShapeCell([], TestLocations.Cell);

        cell.Lines.ShouldBeEmpty();
        cell.MissingGlyphCount.ShouldBe(0);
        run.Report.Warnings.ShouldBeEmpty();
        run.FeatureEntries.ShouldBe([(Features.F_TXT_Shaping, FeatureStatus.Rendered)]);
    }

    [Fact]
    public void Shaping_one_cell_from_many_threads_is_the_shaping_of_one()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // TextShaper's contract says every public member takes one lock because a HarfBuzz
        // hb_font_t is not safe to shape with from two threads at once and the cache above shares
        // one per face. Nothing else in this suite calls it from more than one thread, so without
        // this the claim is only a comment.
        string[] texts = [TextFixtures.ShapedText, "A" + UncoveredLatin + "V", "́", "中"];
        string[] results = new string[Threads];

        Parallel.For(0, Threads, index =>
        {
            ShapedLine line = run.Shaper.Shape(
                [ShapedRuns.Of(texts[index % texts.Length])],
                TestLocations.Cell);
            results[index] = Describe(line);
        });

        // Every thread saw what a single-threaded run sees for the same text: same glyph ids, same
        // advances, same font ids. A shared face mutated under a racing shape call would show as a
        // result that is nobody's.
        for (int index = 0; index < Threads; index++)
        {
            using var alone = new ShaperRun(TestOptions.Default);
            results[index].ShouldBe(
                Describe(alone.Shape(ShapedRuns.Of(texts[index % texts.Length]))),
                $"thread {index} shaped '{texts[index % texts.Length]}' differently");
        }
    }

    /// <summary>A family no source in this repo carries, so only the §3 table can answer it.</summary>
    private const string MetricRequest = "Rendlio Metric Request";

    /// <summary>How many threads the concurrency case shapes from.</summary>
    private const int Threads = 32;

    /// <summary>One shaped segment as text — every number an op carries, in op order.</summary>
    private static string Describe(ShapedLine line) =>
        string.Join(
            "|",
            line.Ops.Select(op => string.Create(
                CultureInfo.InvariantCulture,
                $"{op.FontId}:{op.XPt}:{op.Unicode}:{string.Join(",", op.Glyphs.Select(glyph => string.Create(CultureInfo.InvariantCulture, $"{glyph.Gid}/{glyph.AdvPt}/{glyph.DxPt}/{glyph.DyPt}")))}")));
}
