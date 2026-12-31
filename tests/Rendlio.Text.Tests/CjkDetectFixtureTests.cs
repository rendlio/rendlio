using System.Globalization;
using System.Security.Cryptography;
using HarfBuzzSharp;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Text.Tests;

/// <summary>
/// <c>spec/fixtures/TXT/cjk-detect</c> — FS-06 §10's M1 detection, in both of the states the
/// section describes: no covering font (W5006 once per sheet, <c>F-TXT-cjk</c> <c>unsupported</c>,
/// <c>.notdef</c> glyphs) and the guidance path (a covering face in <c>--fonts-dir</c>, resolved by
/// §1 step 1, rendered).
/// </summary>
/// <remarks>
/// <para>
/// The two variants are one workbook read twice, which is what the fixture is for: the same cells,
/// the same requested family, and the only difference the presence of the fixture's own
/// <c>fonts/</c> directory. Every case here drives the cells out of
/// <see cref="TextFixtures.Sheets"/> rather than restating their text, so an assertion is about the
/// committed fixture — <c>TextFixtureRegeneration</c> holds the bytes to that declaration — and not
/// about a string that happens to be beside it.
/// </para>
/// <para>
/// The shaper is driven directly rather than by converting <c>input.xlsx</c>: FS-01 §6 (workbook
/// style → <see cref="FontKey"/>) and FS-03 (wrapping, cell rects) are both unmerged, so nothing
/// can walk the workbook end to end yet. The fixture's <c>README.md</c> says so; these targeted
/// assertions are what satisfy the registry's REG005 meanwhile.
/// </para>
/// </remarks>
public sealed class CjkDetectFixtureTests
{
    /// <summary>The exact wording FS-06 §10's <c>unsupported</c> entries carry (FS-09 §6).</summary>
    /// <remarks>
    /// Spelled out here rather than read off the engine, because "the same sentence for every
    /// occurrence of the conversion" is the rule under test: FS-09 §6 makes the first non-null
    /// detail win for an aggregate, so a stage that varied it per occurrence would publish whichever
    /// one it happened to record first and nothing would notice.
    /// </remarks>
    private const string Detail =
        "No available font covers this CJK text; the characters render as .notdef. Supply a "
        + "covering font with --fonts-dir (e.g. Noto Sans CJK), or allow the fonts of this computer "
        + "with --use-system-fonts.";

    private static string FontsDirectory =>
        TextRepoPaths.FixtureFile(TextFixtures.CjkDetect, TextFixtures.FontsDirectory);

    /// <summary>The fixture's cells, in sheet then row order, with where each one lives.</summary>
    private static IReadOnlyList<FixtureCell> Cells
    {
        get
        {
            List<FixtureCell> cells = [];
            foreach (FixtureSheet sheet in TextFixtures.Sheets(TextFixtures.CjkDetect))
            {
                int row = 0;
                foreach (FixtureRun run in sheet.Runs)
                {
                    row++;
                    cells.Add(new FixtureCell(
                        ReportLocation.ForCell(
                            sheet.Name,
                            string.Create(CultureInfo.InvariantCulture, $"A{row}")),
                        run.Text!,
                        run.Family));
                }
            }

            return cells;
        }
    }

    [Fact]
    public void The_fixture_is_the_two_sheets_and_four_cells_the_cadence_needs()
    {
        // Without this the rest of the suite could pass over a workbook that had quietly become
        // one sheet, and "once per SHEET" would then be indistinguishable from once per
        // conversion.
        IReadOnlyList<FixtureSheet> sheets = TextFixtures.Sheets(TextFixtures.CjkDetect);

        sheets.Select(static sheet => sheet.Name)
            .ShouldBe([TextFixtures.CjkSheet, TextFixtures.CjkSecondSheet]);
        sheets[0].Runs.Count.ShouldBe(3);
        sheets[1].Runs.Count.ShouldBe(1);

        // Every cell asks for the fixture's own family — the CJK ones and the control alike — so
        // the two variants differ only in whether the directory is scanned.
        Cells.Select(static cell => cell.Family).ShouldAllBe(family => family == TextFixtures.CjkFamily);

        // All five of FS-06 §10's scripts are in there, and the control is in none of them.
        Cells.Select(static cell => cell.Text).ShouldBe(
        [
            TextFixtures.CjkHanHiraganaText,
            TextFixtures.CjkKatakanaHangulText,
            TextFixtures.AsciiControlText,
            TextFixtures.CjkBopomofoText,
        ]);
        Scripts(Cells).ShouldBe(CjkScripts.All.Select(static script => script.ToString()).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void With_no_fonts_directory_each_sheet_gets_exactly_one_W5006()
    {
        using ShaperRun run = ShapeFixture(TestOptions.Default);

        // Sheet one carries TWO uncovered CJK cells and gets ONE warning; sheet two carries one
        // and gets its own. Both halves of "once per sheet" (FS-06 §10) in one assertion.
        IReadOnlyList<ReportWarning> warnings = run.Warnings(TextWarnings.CjkTextDetected);
        warnings.Count.ShouldBe(2);
        warnings.Select(static warning => warning.Severity)
            .ShouldBe([WarningSeverity.Warn, WarningSeverity.Warn]);

        // The location is the sheet, because the cadence is the sheet's: a ref naming one of the
        // two cells would put a narrower claim in FS-09 §2's fields than the warning stands for.
        warnings.Select(static warning => warning.Location).ShouldBe(
        [
            ReportLocation.ForSheet(TextFixtures.CjkSheet),
            ReportLocation.ForSheet(TextFixtures.CjkSecondSheet),
        ]);
        warnings.Select(static warning => warning.Message).ShouldBe(
        [
            "CJK text detected in Cjk with no covering font; supply one via --fonts-dir (e.g. Noto "
            + "Sans CJK), or allow the fonts of this computer with --use-system-fonts.",
            "CJK text detected in Cjk2 with no covering font; supply one via --fonts-dir (e.g. Noto "
            + "Sans CJK), or allow the fonts of this computer with --use-system-fonts.",
        ]);
    }

    [Fact]
    public void With_no_fonts_directory_every_CJK_cell_is_F_TXT_cjk_unsupported()
    {
        using ShaperRun run = ShapeFixture(TestOptions.Default);

        FeatureEntry entry = run.Feature(Features.F_TXT_Cjk, FeatureStatus.Unsupported).ShouldNotBeNull();

        // Three cells, three occurrences, three locations — the cell is the unit even though the
        // warning's is the sheet, and the first cell carries two uncovered script runs and still
        // counts once.
        entry.Count.ShouldBe(3);
        entry.Locations.ShouldBe(
        [
            ReportLocation.ForCell(TextFixtures.CjkSheet, "A1"),
            ReportLocation.ForCell(TextFixtures.CjkSheet, "A2"),
            ReportLocation.ForCell(TextFixtures.CjkSecondSheet, "A1"),
        ]);
        entry.LocationsTruncated.ShouldBeFalse();

        // FS-09 §3 makes detail the carrier of the documented deviation for `unsupported`, and
        // FS-09 §6 makes it the rule rather than the occurrence — one wording for the conversion.
        entry.Detail.ShouldBe(Detail);
        run.Feature(Features.F_TXT_Cjk, FeatureStatus.Rendered).ShouldBeNull();
    }

    [Fact]
    public void With_no_fonts_directory_the_CJK_glyphs_are_notdef()
    {
        using var run = new ShaperRun(TestOptions.Default);

        foreach (FixtureCell cell in Cells.Where(static cell => cell.IsCjk))
        {
            ShapedLine line = run.Shaper.Shape([Run(cell)], cell.Location);

            // "glyphs render as .notdef" — FS-06 §10, on the mechanism §6.7 already owns: every
            // glyph of every op, and one missing character per character of the cell.
            line.Ops.SelectMany(static op => op.Glyphs).Select(static glyph => glyph.Gid)
                .ShouldAllBe(gid => gid == CarlitoTables.Notdef);
            line.MissingGlyphCount.ShouldBe(cell.Text.Length);
        }
    }

    [Fact]
    public void W5004_and_W5006_both_fire_for_an_uncovered_CJK_cell()
    {
        using ShaperRun run = ShapeFixture(TestOptions.Default);

        // FS-06 §6.7's cadence is the cell and §10's is the sheet; the two rules are stated
        // independently and an uncovered CJK cell satisfies both, so both are recorded. Sheet one
        // is where that is visible at once: two W5004s and one W5006 over the same two cells.
        IReadOnlyList<ReportWarning> missingGlyphs = run.Warnings(TextWarnings.MissingGlyphs);
        missingGlyphs.Select(static warning => warning.Location).ShouldBe(
        [
            ReportLocation.ForCell(TextFixtures.CjkSheet, "A1"),
            ReportLocation.ForCell(TextFixtures.CjkSheet, "A2"),
            ReportLocation.ForCell(TextFixtures.CjkSecondSheet, "A1"),
        ]);
        missingGlyphs[0].Message.ShouldBe(
            "4 character(s) in Cjk!A1 have no glyph in any available font; rendered as placeholder.");
        run.Warnings(TextWarnings.CjkTextDetected).Count.ShouldBe(2);

        // And both feature entries, which under FS-09 §3's definitions are two true statements
        // about one cell: the text WAS drawn with a documented deviation (approximated), and this
        // feature was not rendered (unsupported).
        run.Feature(Features.F_TXT_Shaping, FeatureStatus.Approximated).ShouldNotBeNull().Count.ShouldBe(3);
        run.Feature(Features.F_TXT_Cjk, FeatureStatus.Unsupported).ShouldNotBeNull().Count.ShouldBe(3);
    }

    [Fact]
    public void The_ASCII_control_cell_is_detected_as_nothing_at_all()
    {
        using var run = new ShaperRun(TestOptions.Default);

        FixtureCell control = Cells.Single(static cell => !cell.IsCjk);
        ShapedLine line = run.Shaper.Shape([Run(control)], control.Location);

        // Same requested family, same missing family, same last-resort face — and no W5006 and no
        // F-TXT-cjk entry of either status. So §10's detection keys on the SCRIPT of the run and
        // not on whether the request was answered.
        line.Ops.SelectMany(static op => op.Glyphs).Select(static glyph => glyph.Gid)
            .ShouldNotContain(CarlitoTables.Notdef);
        line.MissingGlyphCount.ShouldBe(0);
        run.Warnings(TextWarnings.CjkTextDetected).ShouldBeEmpty();
        run.Feature(Features.F_TXT_Cjk, FeatureStatus.Unsupported).ShouldBeNull();
        run.Feature(Features.F_TXT_Cjk, FeatureStatus.Rendered).ShouldBeNull();
    }

    [Fact]
    public void With_the_fonts_directory_the_face_answers_at_step_1()
    {
        var run = new ResolverRun(TestOptions.WithFontsDirectory(FontsDirectory));

        ResolvedFont resolved = run.Resolve(TextFixtures.CjkFamily);

        // FS-06 §10's guidance path is §1 step 1 — a family-name match against a face the user
        // supplied — which is why the workbook names the family the directory ships.
        resolved.Source.ShouldBe(FontSource.UserDir);
        resolved.UsedFamily.ShouldBe(TextFixtures.CjkFamily);
        resolved.SubstitutionReason.ShouldBeNull();
        resolved.SourceSha256.ShouldBe(CommittedFaceSha256());
        resolved.FontBytes.ShouldBe(CommittedFaceBytes());
        run.Report.Fonts.Substitutions.ShouldBeEmpty();
        run.Report.Fonts.Missing.ShouldBeEmpty();
    }

    [Fact]
    public void With_the_fonts_directory_the_CJK_renders_and_nothing_warns_about_it()
    {
        using ShaperRun run = ShapeFixture(TestOptions.WithFontsDirectory(FontsDirectory));

        // No detection at all: the runs are covered, so §10 has nothing to report but the faithful
        // entry, and §6.7 nothing to count.
        run.Warnings(TextWarnings.CjkTextDetected).ShouldBeEmpty();
        run.Warnings(TextWarnings.MissingGlyphs).ShouldBeEmpty();
        run.Feature(Features.F_TXT_Cjk, FeatureStatus.Unsupported).ShouldBeNull();

        FeatureEntry entry = run.Feature(Features.F_TXT_Cjk, FeatureStatus.Rendered).ShouldNotBeNull();
        entry.Count.ShouldBe(3);
        entry.Detail.ShouldBeNull();
        entry.Locations.ShouldBe(
        [
            ReportLocation.ForCell(TextFixtures.CjkSheet, "A1"),
            ReportLocation.ForCell(TextFixtures.CjkSheet, "A2"),
            ReportLocation.ForCell(TextFixtures.CjkSecondSheet, "A1"),
        ]);
    }

    [Fact]
    public void With_the_fonts_directory_the_glyphs_are_the_faces_own_and_not_placeholders()
    {
        using var run = new ShaperRun(TestOptions.WithFontsDirectory(FontsDirectory));

        foreach (FixtureCell cell in Cells.Where(static cell => cell.IsCjk))
        {
            ShapedLine line = run.Shaper.Shape([Run(cell)], cell.Location);

            // The gids are read out of the generator's own cmap — the character's place in
            // TextFixtures.CjkCoverage — so this says the committed face drew them, not merely
            // that something non-zero came back.
            line.Ops.SelectMany(static op => op.Glyphs).Select(static glyph => glyph.Gid).ShouldBe(
                [.. cell.Text.Select(static character =>
                    TextFixtures.GlyphOf(TextFixtures.CjkRegular, character))]);
            line.MissingGlyphCount.ShouldBe(0);
        }
    }

    [Fact]
    public void Every_character_the_face_declares_it_covers_shapes_to_the_declared_glyph()
    {
        using var run = new ShaperRun(TestOptions.WithFontsDirectory(FontsDirectory));

        // The face's coverage is a hand-written constant and its cmap is format 4, whose segments
        // every reader binary-searches — so a coverage that did not ascend would answer .notdef for
        // some of its own characters and this fixture would report a detection the font caused.
        // Character by character, because the fixture's cells do not exercise them one at a time.
        foreach (char character in TextFixtures.CjkCoverage)
        {
            ShapedLine line = run.Shaper.Shape(
                [ShapedRuns.Of(character.ToString(), TextFixtures.CjkFamily)],
                TestLocations.Cell);

            line.Ops.ShouldHaveSingleItem()
                .Glyphs.ShouldHaveSingleItem()
                .Gid.ShouldBe(
                    TextFixtures.GlyphOf(TextFixtures.CjkRegular, character),
                    $"U+{(int)character:X4}");
        }
    }

    [Fact]
    public void The_control_cell_is_what_leaves_the_face_in_the_rendered_variant()
    {
        using var run = new ShaperRun(TestOptions.WithFontsDirectory(FontsDirectory));

        FixtureCell control = Cells.Single(static cell => !cell.IsCjk);
        ShapedLine line = run.Shaper.Shape([Run(control)], control.Location);

        // The face covers ten CJK characters and no Latin, so the control cell's run is a range
        // §6.4 hops to the bundled set — drawn, counted as no deviation of §10's, and reported as
        // the fallback it is. The point of the case is the last clause: a hop OUT of a covering
        // face is not a CJK finding.
        IrTextOp op = line.Ops.ShouldHaveSingleItem();
        op.FontId.ShouldNotBe(0);
        op.Glyphs.Select(static glyph => glyph.Gid).ShouldNotContain(CarlitoTables.Notdef);
        run.Resolver.GetFace(op.FontId).UsedFamily.ShouldBe(FontResolver.LastResortFamily);
        run.Warnings(TextWarnings.CharactersFromAnotherFont).ShouldHaveSingleItem();
        run.Warnings(TextWarnings.CjkTextDetected).ShouldBeEmpty();
        run.Feature(Features.F_TXT_Cjk, FeatureStatus.Rendered).ShouldBeNull();
    }

    [Fact]
    public void A_covered_sheet_beside_an_uncovered_one_warns_only_for_the_uncovered_one()
    {
        // The cadence's other edge: the ledger is keyed on the sheet, so a sheet whose CJK was
        // drawn must not consume the warning a later sheet's uncovered CJK owes. Built by hand
        // rather than from the fixture, because the fixture's two variants are whole-workbook ones
        // and this is the mixed case between them.
        using var run = new ShaperRun(TestOptions.WithFontsDirectory(FontsDirectory));

        run.Shaper.Shape(
            [ShapedRuns.Of(TextFixtures.CjkBopomofoText, TextFixtures.CjkFamily)],
            ReportLocation.ForCell(TextFixtures.CjkSheet, "A1"));
        run.Shaper.Shape(
            [ShapedRuns.Of("㐀", TextFixtures.CjkFamily)],
            ReportLocation.ForCell(TextFixtures.CjkSecondSheet, "A1"));

        // U+3400 is Han and the fixture face does not cover it, so the second sheet is the only
        // one with a finding — and it gets one, rather than being swallowed by the first sheet's
        // silence.
        run.Warnings(TextWarnings.CjkTextDetected)
            .ShouldHaveSingleItem()
            .Location.ShouldBe(ReportLocation.ForSheet(TextFixtures.CjkSecondSheet));
        run.Feature(Features.F_TXT_Cjk, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(1);
        run.Feature(Features.F_TXT_Cjk, FeatureStatus.Unsupported).ShouldNotBeNull().Count.ShouldBe(1);
    }

    [Fact]
    public void One_cell_whose_CJK_is_half_covered_is_still_a_finding()
    {
        using var run = new ShaperRun(TestOptions.WithFontsDirectory(FontsDirectory));

        // FS-06 §10 detects "script runs that no resolved font covers", and covering a range is
        // covering all of it (FS-06 §6.4). A cell whose Han run is half drawn is a cell no font
        // covered, and reporting it as rendered would leave a visibly broken cell unflagged.
        run.Shaper.Shape(
            [ShapedRuns.Of(TextFixtures.CjkHanHiraganaText + "㐀", TextFixtures.CjkFamily)],
            ReportLocation.ForCell(TextFixtures.CjkSheet, "A1"));

        run.Warnings(TextWarnings.CjkTextDetected).ShouldHaveSingleItem();
        run.Feature(Features.F_TXT_Cjk, FeatureStatus.Unsupported).ShouldNotBeNull().Count.ShouldBe(1);
        run.Feature(Features.F_TXT_Cjk, FeatureStatus.Rendered).ShouldBeNull();
    }

    [Theory]
    [InlineData("㐀中")]
    [InlineData("中㐀")]
    public void An_uncovered_font_run_anywhere_in_one_CJK_span_is_a_finding(string text)
    {
        using var run = new ShaperRun(TestOptions.WithFontsDirectory(FontsDirectory));

        // The half-covered case above straddles two script spans, so the merge across spans is
        // what carries it. This is the same sentence one level down and it is the level FS-06 §10
        // states the rule at: U+3400 and U+4E2D are both Han, so §6.2 cuts ONE span, and §6.4 then
        // cuts that span into two font runs — the character the fixture face does not cover hops
        // to the bundled set, the one it does stays. §10 asks its question of the span, so which
        // of the two font runs came last cannot change the answer.
        ScriptItemizer.Itemize(text).ShouldHaveSingleItem().Script.ShouldBe(Script.Han);

        ShapedLine line = run.Shaper.Shape(
            [ShapedRuns.Of(text, TextFixtures.CjkFamily)],
            ReportLocation.ForCell(TextFixtures.CjkSheet, "A1"));

        // Both orders really are one covered glyph beside one placeholder — without this the rows
        // could differ only in a string and the ordering claim would rest on nothing.
        IReadOnlyList<ushort> gids =
            [.. line.Ops.SelectMany(static op => op.Glyphs).Select(static glyph => glyph.Gid)];
        gids.ShouldBe(
            text[0] == '㐀'
                ? [CarlitoTables.Notdef, TextFixtures.GlyphOf(TextFixtures.CjkRegular, '中')]
                : [TextFixtures.GlyphOf(TextFixtures.CjkRegular, '中'), CarlitoTables.Notdef]);

        run.Warnings(TextWarnings.CjkTextDetected).ShouldHaveSingleItem();
        run.Feature(Features.F_TXT_Cjk, FeatureStatus.Unsupported).ShouldNotBeNull().Count.ShouldBe(1);
        run.Feature(Features.F_TXT_Cjk, FeatureStatus.Rendered).ShouldBeNull();
    }

    [Fact]
    public void A_covered_CJK_cell_does_not_consume_the_warning_its_own_sheet_later_owes()
    {
        using var run = new ShaperRun(TestOptions.WithFontsDirectory(FontsDirectory));

        // The sheet-keyed ledger is written when W5006 is EMITTED, and a cell whose CJK was drawn
        // emits nothing — so the drawn cell must leave its sheet's budget alone. Both cells here
        // are on ONE sheet with the drawn one first, which the two-sheet case above cannot say:
        // there the second finding has a subject of its own either way.
        run.Shaper.Shape(
            [ShapedRuns.Of(TextFixtures.CjkBopomofoText, TextFixtures.CjkFamily)],
            ReportLocation.ForCell(TextFixtures.CjkSheet, "A1"));
        run.Shaper.Shape(
            [ShapedRuns.Of("㐀", TextFixtures.CjkFamily)],
            ReportLocation.ForCell(TextFixtures.CjkSheet, "A2"));

        run.Warnings(TextWarnings.CjkTextDetected)
            .ShouldHaveSingleItem()
            .Location.ShouldBe(ReportLocation.ForSheet(TextFixtures.CjkSheet));
        run.Feature(Features.F_TXT_Cjk, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(1);
        run.Feature(Features.F_TXT_Cjk, FeatureStatus.Unsupported).ShouldNotBeNull().Count.ShouldBe(1);
    }

    [Fact]
    public void Both_variants_of_the_fixture_report_identically_twice_over()
    {
        // FS-00 §3 R4 over the thing this change adds: the cadence is a set membership and a
        // sheet-keyed one, so a run whose warnings depended on enumeration order would show here.
        Serialize(TestOptions.Default).ShouldBe(Serialize(TestOptions.Default));
        Serialize(TestOptions.WithFontsDirectory(FontsDirectory))
            .ShouldBe(Serialize(TestOptions.WithFontsDirectory(FontsDirectory)));

        // And the two variants are not the same report, which is what makes the pair say something.
        Serialize(TestOptions.Default).ShouldNotBe(Serialize(TestOptions.WithFontsDirectory(FontsDirectory)));

        static string Serialize(FontResolverOptions options)
        {
            using ShaperRun run = ShapeFixture(options);
            return CompatibilityReportSerializer.ToJson(run.Report);
        }
    }

    /// <summary>Shapes every cell of the fixture, each at its own location, in one run.</summary>
    private static ShaperRun ShapeFixture(FontResolverOptions options)
    {
        var run = new ShaperRun(options);
        foreach (FixtureCell cell in Cells)
        {
            run.Shaper.Shape([Run(cell)], cell.Location);
        }

        return run;
    }

    /// <summary>One fixture cell as the styled run FS-01 §6 will one day hand the shaper.</summary>
    private static StyledRun Run(FixtureCell cell) => ShapedRuns.Of(cell.Text, cell.Family);

    /// <summary>The distinct scripts the fixture's CJK cells carry, as ISO 15924 tags.</summary>
    private static IReadOnlyList<string> Scripts(IEnumerable<FixtureCell> cells) =>
        [.. cells
            .Where(static cell => cell.IsCjk)
            .SelectMany(static cell => ScriptItemizer.Itemize(cell.Text))
            .Select(static span => span.Script.ToString())
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)];

    private static byte[] CommittedFaceBytes() =>
        File.ReadAllBytes(Path.Combine(FontsDirectory, TextFixtures.CjkRegular.FileName));

    private static string CommittedFaceSha256() =>
        Convert.ToHexString(SHA256.HashData(CommittedFaceBytes())).ToLowerInvariant();

    /// <summary>One cell of the fixture: where it is, what it says, and what it asks for.</summary>
    /// <param name="Location">The cell, as the report will name it.</param>
    /// <param name="Text">Its literal text.</param>
    /// <param name="Family">The family its style record requests.</param>
    private sealed record FixtureCell(ReportLocation Location, string Text, string Family)
    {
        /// <summary>Whether any of its script runs is one of FS-06 §10's five.</summary>
        internal bool IsCjk =>
            ScriptItemizer.Itemize(Text).Any(static span => CjkScripts.Includes(span.Script));
    }
}
