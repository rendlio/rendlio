using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Text.Tests;

/// <summary>
/// FS-06 §6.3 at M1 — "if any character in the cell has Bidi_Class R or AL, emit W5005 once per
/// cell and record feature <c>F-TXT-rtl</c> with status <c>unsupported</c> at that location; render
/// in logical order, <c>dir = ltr</c>" — through the shaper that owns the pipeline.
/// </summary>
/// <remarks>
/// <para>
/// Four claims, and each one can fail on its own: the cadence (once per cell, however many
/// right-to-left runs the cell holds), the silence (nothing at all for a cell with none), the entry
/// (<c>unsupported</c> with the deviation spelled out), and the rendering (logical order,
/// <c>dir = ltr</c>, no reordering).
/// </para>
/// <para>
/// The rendering claim is the one that needs a font, and it is the reason
/// <see cref="RtlCoveringFamily"/> exists: a face written for that one assertion, six Hebrew letters
/// on six distinct glyph ids, so the shaped run either spells the text or does not.
/// <c>spec/fixtures/TXT/rtl-detect-m1</c> carries the rest, over the bundled set and a committed
/// workbook.
/// </para>
/// <para>
/// <b>The written face is not a stand-in for a gap in the bundle any more, and is kept anyway.</b>
/// Until ADR-018 no bundled face carried a Hebrew or an Arabic glyph, so a Hebrew run through the
/// bundled set came back as <c>.notdef</c> placeholders — every glyph looking like every other,
/// where "in logical order" cannot be told from "reversed" — and this face was the only way to ask
/// the question at all. ADR-018's Liberation Sans covers Hebrew (not Arabic, Thai or CJK), so §6.4's
/// chain now hops a Hebrew range to it and the fixture draws real glyphs. What the written face
/// still gives that Liberation Sans cannot is a mapping a test can name: six letters, six ids, no
/// ligature or mark rule in the way, so the assertion is about the order and nothing else.
/// </para>
/// <para>
/// Separate from <see cref="TextShaperTests"/>, which owns §6 steps 4 to 7, for the reason
/// <see cref="ShapingCoverageTests"/> is: one FS rule per suite, so a failure names the rule.
/// </para>
/// </remarks>
public sealed class BidiDetectionTests
{
    /// <summary>
    /// The family <see cref="RtlFace"/> declares — a name no vendor ships and nothing else in this
    /// tree claims, so it can only be answered by the directory the test puts it in.
    /// </summary>
    private const string RtlCoveringFamily = "Rendlio Fixture Hebrew";

    /// <summary>The file name it goes under.</summary>
    private const string RtlCoveringFile = "RendlioFixtureHebrew-Regular.ttf";

    /// <summary>How many glyphs <see cref="RtlFace"/> declares: <c>.notdef</c>, A–C, and six Hebrew letters.</summary>
    private const ushort CoveringGlyphCount = 10;

    /// <summary>The glyph <c>A</c> maps to; <c>B</c> and <c>C</c> follow it.</summary>
    private const int LatinFirstGlyph = 1;

    /// <summary>The glyph U+05D0 HEBREW LETTER ALEF maps to; the five letters after it follow.</summary>
    private const int HebrewFirstGlyph = 4;

    /// <summary>U+05D0 HEBREW LETTER ALEF — the first code point <see cref="RtlFace"/> covers of the two runs.</summary>
    private const int HebrewFirst = 0x05D0;

    /// <summary>U+05D5 HEBREW LETTER VAV.</summary>
    private const int HebrewLast = 0x05D5;

    /// <summary>Three Hebrew letters in the order a workbook stores them: alef, bet, gimel.</summary>
    private const string Alef = "\u05D0";

    private const string Bet = "\u05D1";

    private const string Gimel = "\u05D2";

    /// <summary>U+200F RIGHT-TO-LEFT MARK — Bidi_Class R, and no width at all.</summary>
    private const string RightToLeftMark = "\u200F";

    /// <summary>
    /// U+061C ARABIC LETTER MARK — Bidi_Class AL, and the one right-to-left character the bundled
    /// Carlito does carry: as an invisible glyph of zero advance, so it is neither drawn nor
    /// counted missing.
    /// </summary>
    private const string ArabicLetterMark = "\u061C";

    /// <summary>U+10800 CYPRIOT SYLLABLE A — Bidi_Class R, above the BMP.</summary>
    private const string Cypriot = "\U00010800";

    /// <summary><c>OS/2.fsSelection</c> bit 6 — REGULAR.</summary>
    private const int FsSelectionRegular = 0x0040;

    [Fact]
    public void A_Hebrew_cell_is_one_W5005_and_one_unsupported_entry()
    {
        using var run = new ShaperRun(TestOptions.Default);

        run.Shaper.Shape([ShapedRuns.Of(TextFixtures.HebrewText)], TestLocations.Cell);

        ReportWarning warning = run.Warnings(TextWarnings.RightToLeftDetected).ShouldHaveSingleItem();
        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Location.ShouldBe(TestLocations.Cell);
        warning.Message.ShouldBe(
            "Right-to-left text detected in Fonts!A1; it is drawn from left to right, because "
            + "its right order is not supported yet.");

        FeatureEntry entry = run.Feature(Features.F_TXT_Rtl, FeatureStatus.Unsupported).ShouldNotBeNull();
        entry.Count.ShouldBe(1);
        entry.Locations.ShouldBe([TestLocations.Cell]);
        entry.Detail.ShouldBe(
            "Right-to-left text is drawn in the order it is stored in, from left to right; its right "
            + "order is not supported yet.");
    }

    [Fact]
    public void An_Arabic_cell_is_too()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // The AL half of the rule. Bidi_Class R and AL are two property values and §6.3 names both,
        // so a table that had lost one would still pass every Hebrew assertion in this file.
        run.Shaper.Shape([ShapedRuns.Of(TextFixtures.ArabicText)], TestLocations.Cell);

        run.Warnings(TextWarnings.RightToLeftDetected).ShouldHaveSingleItem();
        run.Feature(Features.F_TXT_Rtl, FeatureStatus.Unsupported).ShouldNotBeNull().Count.ShouldBe(1);
    }

    [Fact]
    public void A_cell_whose_family_nothing_answers_is_detected_all_the_same()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // Every other case in this file asks for a family §1 answers at step 3. This one asks for a
        // family nothing carries, so §1 falls all the way through to step 6 and the cell arrives at
        // §6 already carrying a substitution and a W5003. §6.3 is read from the run's characters
        // before the resolver is called at all, so none of that can change its answer — and the
        // report has to carry both facts about the cell, not whichever one was written first.
        run.Shaper.Shape(
            [ShapedRuns.Of(TextFixtures.HebrewText, ShapedRuns.AbsentFamily)],
            TestLocations.Cell);

        run.Warnings(TextWarnings.FontNotAvailable).ShouldHaveSingleItem();
        run.Warnings(TextWarnings.RightToLeftDetected).ShouldHaveSingleItem();
        run.Feature(Features.F_TXT_Rtl, FeatureStatus.Unsupported)
            .ShouldNotBeNull()
            .Locations.ShouldBe([TestLocations.Cell]);
    }

    [Fact]
    public void Two_right_to_left_runs_in_one_cell_are_still_one_warning()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // "A <hebrew> B <arabic> C" — five script spans, two of them right-to-left, one cell.
        // §6.3's cadence is per cell, so the warning must not follow the runs.
        ShapedLine line = run.Shaper.Shape([ShapedRuns.Of(TextFixtures.MixedText)], TestLocations.Cell);

        line.Ops.Count.ShouldBeGreaterThan(2);
        run.Warnings(TextWarnings.RightToLeftDetected).ShouldHaveSingleItem();
        run.Feature(Features.F_TXT_Rtl, FeatureStatus.Unsupported).ShouldNotBeNull().Count.ShouldBe(1);
    }

    [Fact]
    public void Two_styled_runs_of_one_cell_are_still_one_warning()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // The other way a cell holds two right-to-left runs: FS-02 rich text, where one cell is
        // several styled runs. Same cadence, and a different code path to reach it — the loop over
        // styled runs rather than the loop over script spans.
        run.Shaper.Shape(
            [ShapedRuns.Of(Alef), ShapedRuns.Of("A"), ShapedRuns.Of(Bet, bold: true)],
            TestLocations.Cell);

        run.Warnings(TextWarnings.RightToLeftDetected).ShouldHaveSingleItem();
    }

    [Fact]
    public void A_cell_wrapped_over_several_segments_is_still_one_warning()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // FS-03 breaks a wrapped cell into segments before FS-06 sees it, and the right-to-left
        // text can be in any of them — here in the second, so a detector that answered from the
        // first segment alone would miss it.
        ShapedCell cell = run.Shaper.ShapeCell(
            [
                [ShapedRuns.Of("A")],
                [ShapedRuns.Of(TextFixtures.HebrewText)],
                [ShapedRuns.Of("B")],
            ],
            TestLocations.Cell);

        cell.ContainsRightToLeft.ShouldBeTrue();
        cell.Lines.Select(static line => line.ContainsRightToLeft).ShouldBe([false, true, false]);
        run.Warnings(TextWarnings.RightToLeftDetected).ShouldHaveSingleItem();
    }

    [Fact]
    public void Two_cells_are_two_warnings_and_two_locations_under_one_count()
    {
        using var run = new ShaperRun(TestOptions.Default);

        run.Shaper.Shape([ShapedRuns.Of(TextFixtures.HebrewText)], TestLocations.Cell);
        run.Shaper.Shape([ShapedRuns.Of(TextFixtures.ArabicText)], TestLocations.OtherCell);

        // "Once per cell" is per cell, not per conversion: two right-to-left cells are two facts a
        // user can act on separately, and the aggregate entry is what lets them find both.
        IReadOnlyList<ReportWarning> warnings = run.Warnings(TextWarnings.RightToLeftDetected);
        warnings.Count.ShouldBe(2);
        warnings.Select(static warning => warning.Location)
            .ShouldBe([TestLocations.Cell, TestLocations.OtherCell]);

        FeatureEntry entry = run.Feature(Features.F_TXT_Rtl, FeatureStatus.Unsupported).ShouldNotBeNull();
        entry.Count.ShouldBe(2);
        entry.Locations.ShouldBe([TestLocations.Cell, TestLocations.OtherCell]);

        // One wording for the whole conversion: ReportBuilder keeps the first non-null detail per
        // aggregate, so a stage that varied it per occurrence would publish whichever cell was
        // shaped first. The location is what varies.
        entry.Detail.ShouldNotBeNull().ShouldContain("in the order it is stored in");
    }

    [Fact]
    public void A_Latin_cell_records_nothing_at_all()
    {
        using var run = new ShaperRun(TestOptions.Default);

        run.Shaper.Shape([ShapedRuns.Of(TextFixtures.ControlText)], TestLocations.Cell);

        // Not merely "no warning": no F-TXT-rtl entry of ANY status. FS-09 §6 makes `rendered` the
        // claim that a decision went the FS's way, and this release does no bidi at all — a
        // `rendered` row on an English cell would say it had reordered something.
        run.Warnings(TextWarnings.RightToLeftDetected).ShouldBeEmpty();
        run.Feature(Features.F_TXT_Rtl, FeatureStatus.Unsupported).ShouldBeNull();
        run.Feature(Features.F_TXT_Rtl, FeatureStatus.Rendered).ShouldBeNull();
        run.Feature(Features.F_TXT_Rtl, FeatureStatus.Approximated).ShouldBeNull();
        run.FeatureEntries.ShouldBe(
        [
            (Features.F_TXT_Resolution, FeatureStatus.Rendered),
            (Features.F_TXT_Shaping, FeatureStatus.Rendered),
        ]);
    }

    [Fact]
    public void An_empty_cell_records_nothing_either()
    {
        using var run = new ShaperRun(TestOptions.Default);

        run.Shaper.ShapeCell([], TestLocations.Cell).ContainsRightToLeft.ShouldBeFalse();
        run.Shaper.Shape([ShapedRuns.Of(string.Empty)], TestLocations.OtherCell);

        run.Warnings(TextWarnings.RightToLeftDetected).ShouldBeEmpty();
        run.Feature(Features.F_TXT_Rtl, FeatureStatus.Unsupported).ShouldBeNull();
    }

    [Fact]
    public void A_right_to_left_character_that_draws_nothing_still_counts()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // U+200F RIGHT-TO-LEFT MARK is Bidi_Class R and has no width. §6.3's question is about the
        // characters in the cell, not about what was painted, so a cell that reads as Latin and
        // carries one mark is still a cell this release lays out the wrong way round.
        run.Shaper.Shape([ShapedRuns.Of("A" + RightToLeftMark + "B")], TestLocations.Cell);

        run.Warnings(TextWarnings.RightToLeftDetected).ShouldHaveSingleItem();
    }

    [Fact]
    public void A_cell_that_paints_nothing_at_all_is_still_reported()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // The case above still has two Latin glyphs with real widths, so its cell produces a
        // W5004 and a visible line beside its W5005. U+061C ARABIC LETTER MARK on its own
        // produces neither: Carlito carries it as an invisible zero-advance glyph, so the
        // segment measures nothing and §6.7 counts no missing character because a glyph WAS
        // found. W5005 is therefore the only thing the report says about this cell — which
        // makes it the falsifier for a detector hung off the missing-glyph path instead of off
        // the text. That reading of §6.3 would go silent exactly here, on the one cell shape
        // where a silent report is indistinguishable from a cell where nothing happened.
        ShapedLine line = run.Shaper.Shape([ShapedRuns.Of(ArabicLetterMark)], TestLocations.Cell);

        line.Ops.ShouldHaveSingleItem().Glyphs.ShouldHaveSingleItem().AdvPt.ShouldBe(0.0);
        line.AdvancePt.ShouldBe(0.0);
        line.ContainsRightToLeft.ShouldBeTrue();

        line.MissingGlyphCount.ShouldBe(0);
        run.Warnings(TextWarnings.MissingGlyphs).ShouldBeEmpty();

        run.Warnings(TextWarnings.RightToLeftDetected).ShouldHaveSingleItem();
        run.Feature(Features.F_TXT_Rtl, FeatureStatus.Unsupported).ShouldNotBeNull().Count.ShouldBe(1);
    }

    [Fact]
    public void A_right_to_left_character_above_the_BMP_counts()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // Two UTF-16 code units, one character, and neither half is in either Bidi_Class table —
        // so a detector that walked code units would call this cell left-to-right text.
        run.Shaper.Shape([ShapedRuns.Of(Cypriot)], TestLocations.Cell);

        run.Warnings(TextWarnings.RightToLeftDetected).ShouldHaveSingleItem();
    }

    [Fact]
    public void Detection_survives_the_characters_filtering_removes()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // §6.1 drops C0 controls and turns a tab into a space before anything else reads the run.
        // None of those is R or AL, so filtering cannot hide right-to-left text — asserted rather
        // than reasoned about, because the detector reads the filtered string and this is what says
        // the two readings agree.
        run.Shaper.Shape([ShapedRuns.Of("\u0001\t" + Alef + "\u0002")], TestLocations.Cell);

        run.Warnings(TextWarnings.RightToLeftDetected).ShouldHaveSingleItem();
    }

    [Fact]
    public void Every_op_of_a_right_to_left_cell_carries_dir_ltr()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedLine line = run.Shaper.Shape([ShapedRuns.Of(TextFixtures.MixedText)], TestLocations.Cell);

        // §6.3's M1 rule renders in logical order with dir = ltr, so the mixed cell's ops are ALL
        // ltr — the Hebrew and the Arabic ones too. A dir = rtl op anywhere here would be M4's work
        // arriving early, which is exactly what the FS puts out of scope at M1.
        line.Ops.ShouldNotBeEmpty();
        line.Ops.ShouldAllBe(op => op.Dir == IrTextDirection.Ltr);
    }

    [Fact]
    public void The_ops_of_a_mixed_cell_come_back_in_the_order_the_cell_stores_them()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedLine line = run.Shaper.Shape([ShapedRuns.Of(TextFixtures.MixedText)], TestLocations.Cell);

        // Script itemization cuts at every script change and the Common characters attach to the
        // preceding strong one; §6.4 then cuts again wherever the FONT changes. Concatenated they
        // are the cell, in the order the cell stores it: nothing was moved.
        //
        // Six ops rather than five, and the extra cut is ADR-018's doing: Liberation Sans covers
        // Hebrew, so §6.4 hops that range to it and the space behind it stays on the Carlito the
        // request named. Arabic hops nowhere — no bundled face carries it — so it keeps its space.
        string.Concat(line.Ops.Select(static op => op.Unicode)).ShouldBe(TextFixtures.MixedText);
        line.Ops.Select(static op => op.Unicode).ShouldBe(
        [
            "A ",
            TextFixtures.HebrewText,
            " ",
            "B ",
            TextFixtures.ArabicText + " ",
            "C",
        ]);

        // And the pen ran left to right across them, which is the other half of "dir = ltr".
        line.Ops.Select(static op => op.XPt).Order().ShouldBe(line.Ops.Select(static op => op.XPt));
    }

    [Fact]
    public void Right_to_left_glyphs_are_emitted_in_logical_order()
    {
        using TempFontDirectory directory = TempFontDirectory.Create().With(RtlCoveringFile, RtlFace());
        using var run = new ShaperRun(TestOptions.WithFontsDirectory(directory.Path));

        // Alef, bet, gimel — three distinct glyphs, so the shaped run either spells the text or it
        // does not. Through a face this test wrote rather than through the bundled set, so the
        // glyph ids are this test's own and the claim does not move when §2's bundle does — which
        // it has: before ADR-018 no bundled face carried a Hebrew glyph at all, and now Liberation
        // Sans does.
        ShapedLine forwards = run.Shaper.Shape(
            [ShapedRuns.Of(Alef + Bet + Gimel, RtlCoveringFamily)],
            TestLocations.Cell);

        IrTextOp op = forwards.Ops.ShouldHaveSingleItem();
        op.Unicode.ShouldBe(Alef + Bet + Gimel);
        op.Dir.ShouldBe(IrTextDirection.Ltr);
        op.Glyphs.Select(static glyph => glyph.Gid).ShouldBe(
            [HebrewFirstGlyph, HebrewFirstGlyph + 1, HebrewFirstGlyph + 2]);

        // The falsifier: the same three letters stored the other way round shape to the reversed
        // glyphs. A pipeline that reordered by bidi level would answer both of these the same way,
        // and the assertion above alone could not tell.
        ShapedLine backwards = run.Shaper.Shape(
            [ShapedRuns.Of(Gimel + Bet + Alef, RtlCoveringFamily)],
            TestLocations.OtherCell);

        backwards.Ops.ShouldHaveSingleItem().Glyphs.Select(static glyph => glyph.Gid).ShouldBe(
            [HebrewFirstGlyph + 2, HebrewFirstGlyph + 1, HebrewFirstGlyph]);

        // Both cells were detected and reported; drawing them left to right is the deviation, not a
        // silence.
        run.Warnings(TextWarnings.RightToLeftDetected).Count.ShouldBe(2);
    }

    [Fact]
    public void A_covered_right_to_left_run_still_reports_the_deviation()
    {
        using TempFontDirectory directory = TempFontDirectory.Create().With(RtlCoveringFile, RtlFace());
        using var run = new ShaperRun(TestOptions.WithFontsDirectory(directory.Path));

        ShapedLine line = run.Shaper.Shape(
            [ShapedRuns.Of("A" + Alef + "B", RtlCoveringFamily)],
            TestLocations.Cell);

        // Every glyph was drawn — nothing is missing, so §6.7 is silent and F-TXT-shaping is
        // faithful. §6.3 still is not: the text came out left to right. The two rules are
        // independent, and a fixture where they always fire together could not show that.
        line.MissingGlyphCount.ShouldBe(0);
        run.Warnings(TextWarnings.MissingGlyphs).ShouldBeEmpty();
        run.FeatureEntries.ShouldBe(
        [
            (Features.F_TXT_FontsDir, FeatureStatus.Rendered),
            (Features.F_TXT_Resolution, FeatureStatus.Rendered),
            (Features.F_TXT_Rtl, FeatureStatus.Unsupported),
            (Features.F_TXT_Shaping, FeatureStatus.Rendered),
        ]);
    }

    [Fact]
    public void Shaping_a_right_to_left_cell_twice_produces_the_same_bytes()
    {
        // FS-00 §3 R4 over the path this change added: the table is committed bytes and the lookup
        // is a binary search over them, so two runs of one input cannot differ.
        Shape().ShouldBe(Shape());

        static byte[] Shape()
        {
            using var run = new ShaperRun(TestOptions.Default);
            return ShapedIr.Canonical(
                run.Resolver,
                run.Shaper.Shape([ShapedRuns.Of(TextFixtures.MixedText)], TestLocations.Cell));
        }
    }

    /// <summary>
    /// A face covering A–C and six Hebrew letters, on distinct glyph ids.
    /// </summary>
    /// <remarks>
    /// Written here rather than in <see cref="TextFixtures"/> because it is not a fixture: no
    /// committed workbook needs it, and the fixture generator's faces are the ones whose bytes are
    /// pinned under <c>spec/fixtures/</c>. It exists for one assertion — that the glyphs of a
    /// right-to-left run come back in the order the run stores its characters — which needs glyphs
    /// that differ from one another and therefore a font no bundled face can stand in for.
    /// Everything about it but the <c>cmap</c> is <see cref="TextFixtures.Font"/>'s shape.
    /// </remarks>
    /// <returns>The font file.</returns>
    private static byte[] RtlFace()
    {
        ushort[] advances = new ushort[CoveringGlyphCount];
        Array.Fill(advances, TextFixtures.Advance);

        byte[] name = SyntheticSfnt.NameTable(
            TextFixtures.WindowsName(1, RtlCoveringFamily),
            TextFixtures.WindowsName(2, "Regular"),
            TextFixtures.WindowsName(16, RtlCoveringFamily));

        return SyntheticSfnt.Assemble(
            SyntheticSfnt.TrueTypeVersion,
            ("OS/2", SyntheticSfnt.Os2(TextFixtures.FsTypeInstallable, FsSelectionRegular)),
            ("cmap", SyntheticSfnt.Cmap((
                SyntheticSfnt.WindowsPlatform,
                SyntheticSfnt.WindowsBmpEncoding,
                SyntheticSfnt.SegmentedSubtable(
                    ('A', 'C', LatinFirstGlyph),
                    (HebrewFirst, HebrewLast, HebrewFirstGlyph))))),
            ("glyf", []),
            ("head", SyntheticSfnt.Head(TextFixtures.UnitsPerEm, macStyle: 0)),
            ("hhea", SyntheticSfnt.Hhea(CoveringGlyphCount)),
            ("hmtx", SyntheticSfnt.Hmtx(advances)),
            ("loca", SyntheticSfnt.Loca(CoveringGlyphCount)),
            ("maxp", SyntheticSfnt.Maxp(CoveringGlyphCount)),
            ("name", name),
            ("post", SyntheticSfnt.Post()));
    }
}
