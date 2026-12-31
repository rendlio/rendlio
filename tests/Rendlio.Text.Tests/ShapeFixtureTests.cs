using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Text.Tests;

/// <summary>
/// <c>spec/fixtures/TXT/shape-kern-liga</c> — a pair Carlito would kern and two letters it would join, in a
/// cell: FS-06 §6.5 sets them letter by letter, as Excel does.
/// </summary>
/// <remarks>
/// <para>
/// The golden is <c>expected.runs.ir.json</c> and deliberately <b>not</b> <c>expected.ir.json</c>:
/// it is a document built around FS-06 §6's ops alone, not the end-to-end IR of the workbook.
/// FS-01 §6 (workbook style → <see cref="FontKey"/>) and FS-03 (wrapping, cell rects, baselines)
/// are both unmerged, so nothing can walk <c>input.xlsx</c> end to end yet; the true
/// <c>expected.ir.json</c> waits for them, and the fixture's <c>README.md</c> says so.
/// </para>
/// <para>
/// The numbers are checked twice over. Once as bytes, against the committed golden; and once
/// against <see cref="CarlitoTables"/>, whose every value was read out of the font's own binary
/// tables rather than captured from this pipeline — so the golden cannot drift into agreeing with a
/// shaper that has begun to kern.
/// </para>
/// </remarks>
public sealed class ShapeFixtureTests
{
    /// <summary>The golden's path under <c>spec/fixtures/</c>.</summary>
    private const string Golden = TextFixtures.ShapeKernLiga + "/expected.runs.ir.json";

    /// <summary>The environment switch that rewrites every generated fixture in the tree.</summary>
    private const string WriteFixtures = "RENDLIO_WRITE_FIXTURES";

    /// <summary>
    /// Rewrites the golden, and only when asked — the same switch, and the same reason, as
    /// <see cref="TextFixtureRegeneration"/>.
    /// </summary>
    /// <remarks>
    /// A self-updating oracle proves nothing, so an ordinary run must not be able to move the file
    /// the assertions read. What keeps the rewritten bytes honest is
    /// <see cref="Every_glyph_in_the_golden_traces_to_the_fonts_own_tables"/>, which checks the same
    /// run against numbers read out of Carlito's own binary rather than out of this pipeline.
    /// <code>RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Text.Tests --filter FullyQualifiedName~ShapeFixtureTests</code>
    /// then review the diff and commit.
    /// </remarks>
    [Fact]
    public void Rewrites_the_golden_only_when_asked()
    {
        string path = TextRepoPaths.FixtureFile(TextFixtures.ShapeKernLiga, "expected.runs.ir.json");
        if (!string.Equals(Environment.GetEnvironmentVariable(WriteFixtures), "1", StringComparison.Ordinal))
        {
            File.Exists(path).ShouldBeTrue(Golden);
            return;
        }

        using var run = new ShaperRun(TestOptions.Default);
        ShapedLine line = run.ShapeText(TextFixtures.ShapedText, TextFixtures.ShapedFamily);
        File.WriteAllBytes(path, ShapedIr.Canonical(run.Resolver, line));
    }

    [Fact]
    public void The_fixture_text_shapes_to_its_golden()
    {
        byte[] golden = File.ReadAllBytes(TextRepoPaths.FixtureFile(TextFixtures.ShapeKernLiga, "expected.runs.ir.json"));

        using var run = new ShaperRun(TestOptions.Default);
        ShapedLine line = run.ShapeText(TextFixtures.ShapedText, TextFixtures.ShapedFamily);

        ShapedIr.Canonical(run.Resolver, line).ShouldBe(golden);
    }

    [Fact]
    public void Every_glyph_in_the_golden_traces_to_the_fonts_own_tables()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedLine line = run.ShapeText(TextFixtures.ShapedText, TextFixtures.ShapedFamily);

        IrTextOp op = line.Ops.ShouldHaveSingleItem();
        op.Glyphs.ShouldBe(
        [
            // A at its own advance, though GPOS 'kern' holds −89 design units for the V that follows it.
            new IrGlyph(CarlitoTables.CapitalA, CarlitoTables.Pt(CarlitoTables.AdvanceA), 0.0, 0.0),
            new IrGlyph(CarlitoTables.CapitalV, CarlitoTables.Pt(CarlitoTables.AdvanceV), 0.0, 0.0),
            new IrGlyph(CarlitoTables.Space, CarlitoTables.Pt(CarlitoTables.AdvanceSpace), 0.0, 0.0),

            // f and i as two, though GSUB 'liga' holds one glyph for both.
            new IrGlyph(CarlitoTables.SmallF, CarlitoTables.Pt(CarlitoTables.AdvanceF), 0.0, 0.0),
            new IrGlyph(CarlitoTables.SmallI, CarlitoTables.Pt(CarlitoTables.AdvanceI), 0.0, 0.0),
        ]);
    }

    [Fact]
    public void The_font_would_kern_the_pair_and_join_the_letters_if_it_were_asked()
    {
        // The same text in the same face with the features on: four glyphs, and A nearer to the V. Both differ
        // from the golden, which is what makes the golden say something.
        using ShapingFont font = CarlitoTables.Open();
        ShapedGlyphs joined = font.Shape(TextFixtures.ShapedText, HarfBuzzSharp.Script.Latin, kerned: null);

        joined.Infos.Select(static glyph => glyph.Codepoint).ShouldBe(
        [
            (uint)CarlitoTables.CapitalA,
            (uint)CarlitoTables.CapitalV,
            (uint)CarlitoTables.Space,
            (uint)CarlitoTables.FiLigature,
        ]);
        joined.Positions[0].XAdvance.ShouldBe(CarlitoTables.AdvanceA + CarlitoTables.KernAV);
    }

    [Fact]
    public void The_fixture_resolves_through_the_bundled_set_and_reports_no_deviation()
    {
        using var run = new ShaperRun(TestOptions.Default);

        run.ShapeText(TextFixtures.ShapedText, TextFixtures.ShapedFamily);

        // Every warning this fixture's suite sees would be §6's, because §1 answers the request in
        // silence: the family it asks for is the one FS-06 §2 bundles.
        ResolvedFont resolved = run.Resolver.GetFace(0);
        resolved.Source.ShouldBe(FontSource.Bundled);
        resolved.UsedFamily.ShouldBe(TextFixtures.ShapedFamily);
        resolved.SubstitutionReason.ShouldBeNull();

        run.Report.Warnings.ShouldBeEmpty();
        run.Report.Fonts.Substitutions.ShouldBeEmpty();
        run.Report.Fonts.Missing.ShouldBeEmpty();
        run.FeatureEntries.ShouldBe(
        [
            (Features.F_TXT_Resolution, FeatureStatus.Rendered),
            (Features.F_TXT_Shaping, FeatureStatus.Rendered),
        ]);
    }

    [Fact]
    public void Shaping_the_fixture_twice_produces_the_same_bytes()
    {
        // The front's standing determinism metric, over the fixture rather than over a synthetic
        // run: two independent conversions of one input serialize identically (FS-00 §3 R4). The
        // cross-OS half is the linux-gate leg, which runs this same assertion on Ubuntu against the
        // same committed golden.
        Shape().ShouldBe(Shape());

        static byte[] Shape()
        {
            using var run = new ShaperRun(TestOptions.Default);
            return ShapedIr.Canonical(
                run.Resolver,
                run.ShapeText(TextFixtures.ShapedText, TextFixtures.ShapedFamily));
        }
    }

    [Fact]
    public void The_golden_is_its_own_canonical_form_and_passes_validation()
    {
        byte[] golden = File.ReadAllBytes(TextRepoPaths.FixtureFile(TextFixtures.ShapeKernLiga, "expected.runs.ir.json"));

        DocumentIr document = IrJson.ReadUtf8(golden);

        IrJson.WriteUtf8(document).ShouldBe(golden);
        IrValidator.Validate(document).Errors.ShouldBeEmpty();
    }

    [Fact]
    public void The_golden_is_committed_with_LF_endings_and_no_BOM()
    {
        byte[] golden = File.ReadAllBytes(TextRepoPaths.FixtureFile(TextFixtures.ShapeKernLiga, "expected.runs.ir.json"));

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
        File.Exists(TextRepoPaths.FixtureFile(TextFixtures.ShapeKernLiga, "expected.ir.json")).ShouldBeFalse();
    }
}
