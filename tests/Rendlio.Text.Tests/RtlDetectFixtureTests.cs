using System.IO.Compression;
using System.Xml.Linq;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Text.Tests;

/// <summary>
/// <c>spec/fixtures/TXT/rtl-detect-m1</c> — FS-06 §6.3's M1 bidi rule over a committed workbook:
/// four cells, three of them holding right-to-left text, one W5005 each and none for the fourth.
/// </summary>
/// <remarks>
/// <para>
/// The fixture's four cells are the rule's four cases. <c>A1</c> is Hebrew (Bidi_Class <c>R</c>),
/// <c>A2</c> Arabic (<c>AL</c>), <c>A3</c> a mixed cell holding <em>two</em> right-to-left runs, and
/// <c>A4</c> a Latin control. Between them they pin the cadence in both directions — a cell with two
/// runs is one warning, and a cell with none is no warning — which is the pair a detector can fail
/// one half of while passing the other.
/// </para>
/// <para>
/// <b>Its glyphs are placeholders, and that is the honest state rather than a gap in the fixture.</b>
/// FS-06 §2 bundles Carlito and Caladea; neither <c>cmap</c> carries a single Hebrew or Arabic code
/// point, so §6.4's chain runs out and §6.7 draws the last-resort <c>.notdef</c> — which this suite
/// asserts, because the report has to say both things at once: the text reads right to left, and it
/// could not be drawn. What the placeholders cannot pin is glyph <em>order</em>, since one
/// <c>.notdef</c> reads like another; <see cref="BidiDetectionTests"/> carries that claim over a
/// face written to cover Hebrew on distinct glyph ids.
/// </para>
/// <para>
/// The golden is <c>expected.runs.ir.json</c> and deliberately <b>not</b> <c>expected.ir.json</c>,
/// for the reason <see cref="ShapeFixtureTests"/>' is: FS-01 §6 (workbook style →
/// <see cref="FontKey"/>) and FS-03 (wrapping, cell rects, baselines) are both unmerged, so nothing
/// can walk <c>input.xlsx</c> end to end yet. The document here is a carrier built around the four
/// cells' ops, and the fixture's <c>README.md</c> says which parts of it are claims.
/// </para>
/// </remarks>
public sealed class RtlDetectFixtureTests
{
    /// <summary>The golden's path under <c>spec/fixtures/</c>.</summary>
    private const string Golden = TextFixtures.RtlDetectM1 + "/expected.runs.ir.json";

    /// <summary>The golden's file name inside the fixture directory.</summary>
    private const string GoldenFile = "expected.runs.ir.json";

    /// <summary>The environment switch that rewrites every generated fixture in the tree.</summary>
    private const string WriteFixtures = "RENDLIO_WRITE_FIXTURES";

    /// <summary>The sheet the fixture's workbook names.</summary>
    private const string Sheet = "Fonts";

    /// <summary>The package part the four cells are stored in.</summary>
    private const string WorksheetPart = "xl/worksheets/sheet1.xml";

    /// <summary>SpreadsheetML's main namespace, which every element of that part is in.</summary>
    private const string SpreadsheetMl = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    /// <summary>
    /// The cells that hold right-to-left text, in row order — every cell of the fixture but the
    /// control.
    /// </summary>
    private static IReadOnlyList<ReportLocation> RightToLeftCells { get; } =
    [
        ReportLocation.ForCell(Sheet, "A1"),
        ReportLocation.ForCell(Sheet, "A2"),
        ReportLocation.ForCell(Sheet, "A3"),
    ];

    /// <summary>The Latin control cell.</summary>
    private static ReportLocation ControlCell { get; } = ReportLocation.ForCell(Sheet, "A4");

    /// <summary>
    /// Rewrites the golden, and only when asked — the same switch, and the same reason, as
    /// <see cref="TextFixtureRegeneration"/>.
    /// </summary>
    /// <remarks>
    /// A self-updating oracle proves nothing, so an ordinary run must not be able to move the file
    /// the assertions read. What keeps the rewritten bytes honest is that every claim this suite
    /// makes about them — the direction, the logical order, the placeholders — is also asserted
    /// against the shaped result directly.
    /// <code>RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Text.Tests --filter FullyQualifiedName~RtlDetectFixtureTests</code>
    /// then review the diff and commit.
    /// </remarks>
    [Fact]
    public void Rewrites_the_golden_only_when_asked()
    {
        string path = TextRepoPaths.FixtureFile(TextFixtures.RtlDetectM1, GoldenFile);
        if (!string.Equals(Environment.GetEnvironmentVariable(WriteFixtures), "1", StringComparison.Ordinal))
        {
            File.Exists(path).ShouldBeTrue(Golden);
            return;
        }

        using var run = new FixtureRun();
        File.WriteAllBytes(path, run.Canonical());
    }

    [Fact]
    public void The_committed_workbook_stores_the_four_cells_in_logical_order()
    {
        // The one claim the rest of this suite makes only transitively. Every assertion here shapes
        // TextFixtures' constants rather than the workbook, and
        // TextFixtureRegeneration.The_committed_bytes_are_what_the_generator_produces holds
        // input.xlsx to the generator that writes those same constants — a comparison of the
        // generator with itself. So a generator that laid the right-to-left cells out in VISUAL
        // order would produce a workbook, a golden and a green suite that all agreed with one
        // another and disagreed with the file Excel opens, which is the one artefact a user brings.
        // This reads the committed bytes back through a zip reader instead.
        using ZipArchive package = ZipFile.OpenRead(
            TextRepoPaths.FixtureFile(TextFixtures.RtlDetectM1, "input.xlsx"));

        ZipArchiveEntry entry = package.GetEntry(WorksheetPart).ShouldNotBeNull(WorksheetPart);
        using Stream stream = entry.Open();
        XNamespace ns = SpreadsheetMl;
        IReadOnlyList<XElement> cells = [.. XDocument.Load(stream).Descendants(ns + "c")];

        cells.Select(static cell => (string?)cell.Attribute("r")).ShouldBe(["A1", "A2", "A3", "A4"]);
        cells.Select(cell => cell.Descendants(ns + "t").Single().Value).ShouldBe(
        [
            TextFixtures.HebrewText,
            TextFixtures.ArabicText,
            TextFixtures.MixedText,
            TextFixtures.ControlText,
        ]);

        // Spelled out as code points for the first cell, because logical order is precisely the
        // claim a reader cannot check by eye: the stored characters run shin, lamed, vav, final mem
        // — the order the word is typed, which is the reverse of the order it is painted.
        cells[0].Value.Select(static character => (int)character)
            .ShouldBe([0x05E9, 0x05DC, 0x05D5, 0x05DD]);
    }

    [Fact]
    public void The_fixtures_four_cells_shape_to_its_golden()
    {
        byte[] golden = File.ReadAllBytes(TextRepoPaths.FixtureFile(TextFixtures.RtlDetectM1, GoldenFile));

        using var run = new FixtureRun();

        run.Canonical().ShouldBe(golden);
    }

    [Fact]
    public void Each_right_to_left_cell_gets_one_W5005_and_the_control_cell_none()
    {
        using var run = new FixtureRun();
        run.ShapeAll();

        // Three warnings for four cells: A3 holds two right-to-left runs and still contributes one,
        // and A4 contributes none. Both halves are what "once per cell" means.
        IReadOnlyList<ReportWarning> warnings = run.Shaper.Warnings(TextWarnings.RightToLeftDetected);
        warnings.Count.ShouldBe(3);
        warnings.Select(static warning => warning.Location).ShouldBe(RightToLeftCells);
        warnings.ShouldAllBe(warning => warning.Severity == WarningSeverity.Warn);
        warnings.Select(static warning => warning.Location).ShouldNotContain(ControlCell);

        warnings[0].Message.ShouldBe(
            "Right-to-left text detected in Fonts!A1; rendered left-to-right (RTL support arrives "
            + "in a later release).");
    }

    [Fact]
    public void The_feature_entry_names_the_three_cells_and_carries_the_deviation()
    {
        using var run = new FixtureRun();
        run.ShapeAll();

        FeatureEntry entry = run.Shaper
            .Feature(Features.F_TXT_Rtl, FeatureStatus.Unsupported)
            .ShouldNotBeNull();

        entry.Count.ShouldBe(3);
        entry.Locations.ShouldBe(RightToLeftCells);

        // FS-09 makes `detail` the carrier of the documented deviation for an `unsupported` entry:
        // the sentence a user reads when their right-to-left sheet comes out left to right. One
        // wording for the whole conversion — ReportBuilder keeps the first non-null one — so it is
        // pinned exactly here rather than sampled.
        entry.Detail.ShouldBe(
            "Right-to-left text is rendered in logical order, left to right; bidi reordering "
            + "arrives in a later release.");

        // And no entry of any other status: this release does no bidi at all, so there is nothing
        // for a `rendered` row to claim (the control cell included).
        run.Shaper.Feature(Features.F_TXT_Rtl, FeatureStatus.Rendered).ShouldBeNull();
        run.Shaper.Feature(Features.F_TXT_Rtl, FeatureStatus.Approximated).ShouldBeNull();
    }

    [Fact]
    public void Every_op_of_every_cell_is_ltr_and_in_logical_order()
    {
        using var run = new FixtureRun();
        List<ShapedLine> lines = run.ShapeAll();

        foreach (ShapedLine line in lines)
        {
            line.Ops.ShouldAllBe(op => op.Dir == IrTextDirection.Ltr);

            // Nothing was moved: the ops' own substrings, concatenated in paint order, are the
            // cell's text as the workbook stores it. Under UAX#9 — M4's work, not this release's —
            // the right-to-left runs would come back reversed and this would not hold.
            line.Ops.Select(static op => op.XPt).Order().ShouldBe(line.Ops.Select(static op => op.XPt));
        }

        lines.Select(static line => string.Concat(line.Ops.Select(static op => op.Unicode))).ShouldBe(
        [
            TextFixtures.HebrewText,
            TextFixtures.ArabicText,
            TextFixtures.MixedText,
            TextFixtures.ControlText,
        ]);
    }

    [Fact]
    public void The_mixed_cell_keeps_its_five_script_spans_in_the_order_it_stores_them()
    {
        using var run = new FixtureRun();
        ShapedLine mixed = run.ShapeAll()[2];

        // §6.2 cuts at every script change and attaches the Common characters to the preceding
        // strong one, so the spaces travel with the run before them. Named one by one because "in
        // logical order" is a claim about which text is where, and a concatenation alone would hold
        // for a line whose middle two ops had swapped.
        mixed.Ops.Select(static op => op.Unicode).ShouldBe(
        [
            "A ",
            TextFixtures.HebrewText + " ",
            "B ",
            TextFixtures.ArabicText + " ",
            "C",
        ]);
    }

    [Fact]
    public void The_bundled_set_draws_no_Hebrew_or_Arabic_and_the_report_says_so_too()
    {
        using var run = new FixtureRun();
        List<ShapedLine> lines = run.ShapeAll();

        // Neither bundled family covers a single code point of either script, so §6.4's chain runs
        // out and §6.7 counts every one of those characters. This is why the golden's Hebrew and
        // Arabic glyph ids are all zero, and why "glyph order is logical" is pinned in
        // BidiDetectionTests over a covering face instead of here.
        lines.Select(static line => line.MissingGlyphCount).ShouldBe([4, 4, 8, 0]);

        IReadOnlyList<ReportWarning> missing = run.Shaper.Warnings(TextWarnings.MissingGlyphs);
        missing.Select(static warning => warning.Location).ShouldBe(RightToLeftCells);

        // The two rules are independent and both fired: W5004 says the glyphs were not there, W5005
        // says the reading was not honoured. A report carrying only one of them would be telling
        // half the story.
        run.Shaper.FeatureEntries.ShouldBe(
        [
            (Features.F_TXT_Resolution, FeatureStatus.Rendered),
            (Features.F_TXT_Rtl, FeatureStatus.Unsupported),
            (Features.F_TXT_Shaping, FeatureStatus.Rendered),
            (Features.F_TXT_Shaping, FeatureStatus.Approximated),
        ]);
    }

    [Fact]
    public void The_fixture_resolves_through_the_bundled_set_with_no_substitution()
    {
        using var run = new FixtureRun();
        run.ShapeAll();

        // The workbook asks for Carlito, which FS-06 §2 bundles, so §1 answers at step 3 in
        // silence; and §6.4's chain for the uncovered ranges ends at step 6, which is the family
        // that was asked for — so no fallback family, no substitution row, and nothing on
        // fonts.missing[]. Every warning this fixture's suite sees therefore belongs to §6.
        ResolvedFont resolved = run.Shaper.Resolver.GetFace(0);
        resolved.Source.ShouldBe(FontSource.Bundled);
        resolved.UsedFamily.ShouldBe(TextFixtures.ShapedFamily);
        resolved.SubstitutionReason.ShouldBeNull();

        run.Shaper.Report.Fonts.Substitutions.ShouldBeEmpty();
        run.Shaper.Report.Fonts.Missing.ShouldBeEmpty();
        run.Shaper.Report.Warnings
            .Select(static warning => warning.Code)
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ShouldBe([TextWarnings.MissingGlyphs, TextWarnings.RightToLeftDetected]);
    }

    [Fact]
    public void Shaping_the_fixture_twice_produces_the_same_bytes()
    {
        // The front's standing determinism check (FS-00 §3 R4), over the path this fixture added:
        // the Bidi_Class table is committed bytes and the lookup is a binary search over them, so
        // two conversions of one input cannot differ. The cross-OS half is the linux-gate leg,
        // which runs this same assertion on Ubuntu against the same committed golden.
        Shape().ShouldBe(Shape());

        static byte[] Shape()
        {
            using var run = new FixtureRun();
            return run.Canonical();
        }
    }

    [Fact]
    public void The_golden_is_its_own_canonical_form_and_passes_validation()
    {
        byte[] golden = File.ReadAllBytes(TextRepoPaths.FixtureFile(TextFixtures.RtlDetectM1, GoldenFile));

        DocumentIr document = IrJson.ReadUtf8(golden);

        IrJson.WriteUtf8(document).ShouldBe(golden);
        IrValidator.Validate(document).Errors.ShouldBeEmpty();
    }

    [Fact]
    public void The_golden_says_ltr_in_its_own_bytes()
    {
        string golden = File.ReadAllText(
            TextRepoPaths.FixtureFile(TextFixtures.RtlDetectM1, GoldenFile));

        // The one claim a reader of the committed file should be able to check without running
        // anything: every text op in it is left-to-right, including the ones whose characters are
        // not. FS-08 §6's canonical form writes the field on every text op, so counting is exact.
        // Eight — one each for A1, A2 and A4, and five for the mixed cell's five script spans.
        int ops = Occurrences(golden, "\"op\": \"text\"");
        ops.ShouldBe(8);
        Occurrences(golden, "\"dir\": \"ltr\"").ShouldBe(ops);
        golden.ShouldNotContain("\"dir\": \"rtl\"");
    }

    [Fact]
    public void The_golden_is_committed_with_LF_endings_and_no_BOM()
    {
        byte[] golden = File.ReadAllBytes(TextRepoPaths.FixtureFile(TextFixtures.RtlDetectM1, GoldenFile));

        golden.Length.ShouldBeGreaterThan(3);
        (golden[0] == 0xEF && golden[1] == 0xBB && golden[2] == 0xBF).ShouldBeFalse("golden carries a UTF-8 BOM");
        golden.ShouldNotContain((byte)'\r');
        golden[^1].ShouldBe((byte)'\n');
    }

    [Fact]
    public void The_golden_is_named_so_it_cannot_be_read_as_the_end_to_end_one()
    {
        // REG004 asks an IR fixture under spec/fixtures/IR/ for expected.ir.json; this is a TXT
        // workbook fixture and that file would be a claim about the whole document, which FS-01 §6
        // and FS-03 are not merged to make.
        Golden.ShouldEndWith("/expected.runs.ir.json");
        File.Exists(TextRepoPaths.FixtureFile(TextFixtures.RtlDetectM1, "expected.ir.json")).ShouldBeFalse();
    }

    /// <summary>How many times one substring occurs in another.</summary>
    private static int Occurrences(string text, string value)
    {
        int count = 0;
        for (int index = text.IndexOf(value, StringComparison.Ordinal);
            index >= 0;
            index = text.IndexOf(value, index + value.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    /// <summary>
    /// One conversion of the fixture: the four cells, each shaped at its own location, sharing one
    /// resolver and one report.
    /// </summary>
    /// <remarks>
    /// The location matters as much as the text here — §6.3's cadence is per cell, so four cells
    /// shaped at one location would be a fixture that could not tell three warnings from one.
    /// </remarks>
    private sealed class FixtureRun : IDisposable
    {
        private readonly ShaperRun _run = new(TestOptions.Default);

        /// <summary>The shaper and the report behind it.</summary>
        internal ShaperRun Shaper => _run;

        /// <summary>Shapes every cell of the fixture, in row order.</summary>
        /// <returns>One shaped segment per cell.</returns>
        internal List<ShapedLine> ShapeAll()
        {
            string[] texts =
            [
                TextFixtures.HebrewText,
                TextFixtures.ArabicText,
                TextFixtures.MixedText,
                TextFixtures.ControlText,
            ];

            List<ShapedLine> lines = [];
            for (int index = 0; index < texts.Length; index++)
            {
                ReportLocation cell = index < RightToLeftCells.Count ? RightToLeftCells[index] : ControlCell;
                lines.Add(_run.Shaper.Shape([ShapedRuns.Of(texts[index], TextFixtures.ShapedFamily)], cell));
            }

            return lines;
        }

        /// <summary>The canonical IR of all four cells' ops (FS-08 §6).</summary>
        /// <returns>The golden's bytes.</returns>
        internal byte[] Canonical() => ShapedIr.Canonical(_run.Resolver, [.. ShapeAll()]);

        /// <inheritdoc/>
        public void Dispose() => _run.Dispose();
    }
}
