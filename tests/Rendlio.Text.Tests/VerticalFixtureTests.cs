using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Text.Tests;

/// <summary>
/// <c>spec/fixtures/TXT/vertical-255</c> — FS-06 §9's stacking over one cell at
/// <c>textRotation="255"</c> whose text is a two-code-point grapheme cluster followed by a pair that
/// would ligate on a horizontal line.
/// </summary>
/// <remarks>
/// <para>
/// The golden is <c>expected.runs.ir.json</c> and deliberately <b>not</b> <c>expected.ir.json</c>,
/// for the reason <c>TXT/vertalign-super-sub</c>'s and <c>TXT/shape-kern-liga</c>'s are: FS-01 §6
/// (workbook style, alignment and text → the shaper's inputs) and FS-03 (the cell rect this stack's
/// top and axis come out of) are both unmerged, so nothing can walk <c>input.xlsx</c> end to end
/// yet. The fixture's <c>README.md</c> records the ordering between the two fronts.
/// </para>
/// <para>
/// The numbers are checked three ways, as §7's fixture suite checks its own: as bytes against the
/// committed golden; against <see cref="CarlitoTables"/>, read out of the font's own binary rather
/// than captured from this pipeline; and against FS-06 §9's four rules restated — so the golden
/// cannot drift into agreeing with a shaper that has stopped isolating clusters or started stacking
/// at an em.
/// </para>
/// </remarks>
public sealed class VerticalFixtureTests
{
    /// <summary>The golden's path under <c>spec/fixtures/</c>.</summary>
    private const string Golden = TextFixtures.VerticalRotation255 + "/expected.runs.ir.json";

    /// <summary>The golden's file name inside the fixture directory.</summary>
    private const string GoldenFile = "expected.runs.ir.json";

    /// <summary>The environment switch that rewrites every generated fixture in the tree.</summary>
    private const string WriteFixtures = "RENDLIO_WRITE_FIXTURES";

    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    /// <summary>
    /// Rewrites the golden, and only when asked — the same switch, and the same reason, as
    /// <see cref="TextFixtureRegeneration"/>.
    /// </summary>
    /// <remarks>
    /// A self-updating oracle proves nothing, so an ordinary run must not be able to move the file
    /// the assertions read.
    /// <code>RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Text.Tests --filter FullyQualifiedName~VerticalFixtureTests</code>
    /// then review the diff and commit.
    /// </remarks>
    [Fact]
    public void Rewrites_the_golden_only_when_asked()
    {
        string path = TextRepoPaths.FixtureFile(TextFixtures.VerticalRotation255, GoldenFile);
        if (!string.Equals(Environment.GetEnvironmentVariable(WriteFixtures), "1", StringComparison.Ordinal))
        {
            File.Exists(path).ShouldBeTrue(Golden);
            return;
        }

        using var run = new ShaperRun(TestOptions.Default);
        File.WriteAllBytes(path, ShapedIr.Canonical(run.Resolver, StackTheCell(run)));
    }

    [Fact]
    public void The_fixtures_cell_stacks_to_its_golden()
    {
        byte[] golden = File.ReadAllBytes(TextRepoPaths.FixtureFile(TextFixtures.VerticalRotation255, GoldenFile));

        using var run = new ShaperRun(TestOptions.Default);

        ShapedIr.Canonical(run.Resolver, StackTheCell(run)).ShouldBe(golden);
    }

    [Fact]
    public void Every_glyph_in_the_golden_traces_to_the_fonts_own_tables()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedVerticalText stack = StackTheCell(run);

        // Three clusters, three glyphs, all three read out of Carlito's own cmap and hmtx: the
        // composed é the face draws for e + U+0301, then an f and an i that are NOT the fi ligature.
        stack.Ops.SelectMany(static op => op.Glyphs).ShouldBe(
        [
            new IrGlyph(CarlitoTables.SmallEAcute, CarlitoTables.Pt(CarlitoTables.AdvanceSmallEAcute), 0.0, 0.0),
            new IrGlyph(CarlitoTables.SmallF, CarlitoTables.Pt(CarlitoTables.AdvanceF), 0.0, 0.0),
            new IrGlyph(CarlitoTables.SmallI, CarlitoTables.Pt(CarlitoTables.AdvanceI), 0.0, 0.0),
        ]);

        // Each op carries the characters its cluster came from, which is what FS-07 builds a
        // ToUnicode CMap out of — so the accent is inside the first op's text and not lost.
        stack.Ops.Select(static op => op.Unicode).ShouldBe([TextFixtures.VerticalStackText[..2], "f", "i"]);
    }

    [Fact]
    public void Every_placement_in_the_golden_is_FS_06_9s_rule_over_the_fixtures_own_inputs()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedVerticalText stack = StackTheCell(run);
        FontMetrics metrics = FontMeasurement.ReadMetrics(run.Resolver.GetFace(0));

        // §9, term for term, over the fixture's declared inputs — the size the style table states and
        // the two caller inputs the fixture supplies.
        double pitch = metrics.LineHeightPt(ShapedRuns.SizePt);
        double firstBaseline = TextFixtures.VerticalStackTopPt + (metrics.Ascent * ShapedRuns.SizePt);

        stack.PitchPt.ShouldBe(pitch);

        for (int index = 0; index < stack.Clusters.Count; index++)
        {
            StackedCluster cluster = stack.Clusters[index];
            IrTextOp op = stack.Ops[index];
            string where = FormattableString.Invariant($"cluster {index}");

            cluster.YBaselinePt.ShouldBe(firstBaseline + (index * pitch), where);
            cluster.XPt.ShouldBe(TextFixtures.VerticalAxisXPt - (cluster.AdvancePt / 2.0), where);
            op.YBaselinePt.ShouldBe(cluster.YBaselinePt, where);
            op.XPt.ShouldBe(cluster.XPt, where);
        }
    }

    [Fact]
    public void The_golden_is_falsifiable_against_the_line_the_same_text_would_draw()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedVerticalText stack = StackTheCell(run);
        ShapedLine horizontal = run.ShapeText(TextFixtures.VerticalStackText);

        // The same three characters on a line are TWO glyphs, because §6.5's liga replaces f + i.
        // That is what makes the golden's three glyphs a claim about §9's isolation rather than an
        // observation about a font that has no ligature.
        horizontal.Ops.SelectMany(static op => op.Glyphs).Select(static glyph => glyph.Gid)
            .ShouldBe([CarlitoTables.SmallEAcute, CarlitoTables.FiLigature]);
        stack.Ops.SelectMany(static op => op.Glyphs).Select(static glyph => glyph.Gid)
            .ShouldNotContain(CarlitoTables.FiLigature);

        // And on a line every glyph shares one baseline while the pen advances; stacked, every
        // cluster has its own baseline and the pen never advances at all.
        horizontal.Ops.Select(static op => op.YBaselinePt).Distinct().ShouldHaveSingleItem();
        stack.Ops.Select(static op => op.YBaselinePt).Distinct().Count().ShouldBe(stack.Ops.Count);
    }

    [Fact]
    public void The_committed_workbook_states_the_rotation_and_the_text_the_assertions_stack()
    {
        // The bytes and the arithmetic, held together. Read as package parts and walked as markup
        // rather than searched as text: a substring check would be satisfied by a cell whose
        // contents happened to spell an attribute name.
        using ZipArchive package = ZipFile.OpenRead(
            TextRepoPaths.FixtureFile(TextFixtures.VerticalRotation255, "input.xlsx"));

        XElement sheet = ReadPart(package, "xl/worksheets/sheet1.xml");
        XElement cell = sheet.Descendants(Main + "c").ShouldHaveSingleItem();
        cell.Attribute("r")?.Value.ShouldBe("A1");
        cell.Element(Main + "is")?.Element(Main + "t")?.Value.ShouldBe(TextFixtures.VerticalStackText);

        // The cell's own style, and the rotation on it. FS-01 §5 is what will read this attribute;
        // until it is merged the fixture asserts that the byte the reader will look for is there.
        XElement styles = ReadPart(package, "xl/styles.xml");
        List<XElement> formats = [.. styles.Element(Main + "cellXfs")!.Elements(Main + "xf")];
        int selected = int.Parse(cell.Attribute("s")!.Value, CultureInfo.InvariantCulture);

        XElement alignment = formats[selected].Element(Main + "alignment").ShouldNotBeNull();
        alignment.Attribute("textRotation")?.Value.ShouldBe(
            TextFixtures.VerticalTextRotation.ToString(CultureInfo.InvariantCulture));
        formats[selected].Attribute("applyAlignment")?.Value.ShouldBe("1");

        // The `xf` index 0 is the unused Normal style every fixture keeps at the top, and it states
        // no rotation — so "the cell selects the rotated format" is a claim about which one it
        // names rather than about the only one there is.
        formats.Count.ShouldBe(2);
        formats[0].Element(Main + "alignment").ShouldBeNull();

        // The font record the cell's format applies is the family the assertions shape with, at the
        // size they shape at.
        XElement font = styles.Element(Main + "fonts")!.Elements(Main + "font").ElementAt(selected);
        font.Element(Main + "name")?.Attribute("val")?.Value.ShouldBe(TextFixtures.ShapedFamily);
        font.Element(Main + "sz")?.Attribute("val")?.Value.ShouldBe(
            ShapedRuns.SizePt.ToString(CultureInfo.InvariantCulture));
    }

    [Fact]
    public void The_fixture_resolves_through_the_bundled_set_and_reports_the_stack_only()
    {
        using var run = new ShaperRun(TestOptions.Default);

        StackTheCell(run);

        // The family the workbook asks for is one FS-06 §2 bundles, so §1 answers in silence and
        // every entry this fixture's suite sees belongs to §6 or §9.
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
            (Features.F_TXT_Vertical, FeatureStatus.Rendered),
        ]);

        // One cell, one occurrence — FS-09 §6 aggregates by (id, status), and §9's subject is the
        // cell rather than the cluster.
        run.Feature(Features.F_TXT_Vertical, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(1);
    }

    [Fact]
    public void Stacking_the_fixture_twice_produces_the_same_bytes()
    {
        // The front's standing determinism metric, over the fixture (FS-00 §3 R4). The cross-OS half
        // is the linux-gate leg, which runs this same assertion on Ubuntu against the same committed
        // golden — and for this fixture that half also covers the grapheme segmentation, which is
        // the one input FS-06 §9 has that no other section does.
        Stack().ShouldBe(Stack());

        static byte[] Stack()
        {
            using var run = new ShaperRun(TestOptions.Default);
            return ShapedIr.Canonical(run.Resolver, StackTheCell(run));
        }
    }

    [Fact]
    public void The_golden_is_its_own_canonical_form_and_passes_validation()
    {
        byte[] golden = File.ReadAllBytes(TextRepoPaths.FixtureFile(TextFixtures.VerticalRotation255, GoldenFile));

        DocumentIr document = IrJson.ReadUtf8(golden);

        IrJson.WriteUtf8(document).ShouldBe(golden);
        IrValidator.Validate(document).Errors.ShouldBeEmpty();
    }

    [Fact]
    public void The_golden_is_committed_with_LF_endings_and_no_BOM()
    {
        byte[] golden = File.ReadAllBytes(TextRepoPaths.FixtureFile(TextFixtures.VerticalRotation255, GoldenFile));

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
        File.Exists(TextRepoPaths.FixtureFile(TextFixtures.VerticalRotation255, "expected.ir.json"))
            .ShouldBeFalse();
    }

    [Fact]
    public void The_fixtures_README_states_the_two_caller_inputs_the_golden_was_built_at()
    {
        // FS-06 §9's stackTop and axis are inputs, so they are the two numbers in this golden that no
        // reader can derive from the workbook — and the fixture's README is the only place they are
        // written down for a human. A README that drifted from the declaration would send whoever
        // reproduces the golden, or whoever lands FS-03's half, after a stack that was never built.
        string readme = TextRepoPaths.Doc($"spec/fixtures/{TextFixtures.VerticalRotation255}/README.md");

        foreach (double input in (ReadOnlySpan<double>)[
            TextFixtures.VerticalStackTopPt,
            TextFixtures.VerticalAxisXPt])
        {
            readme.ShouldContain(
                input.ToString(CultureInfo.InvariantCulture),
                customMessage: $"README.md no longer states the caller input the golden was built at ({input}).");
        }
    }

    /// <summary>Stacks the fixture's one cell at the origin the fixture declares.</summary>
    /// <param name="run">The shaper run.</param>
    /// <returns>The shaped stack.</returns>
    private static ShapedVerticalText StackTheCell(ShaperRun run) =>
        run.ShapeVertical(TextFixtures.VerticalStackText);

    /// <summary>One part of a package, as its root element.</summary>
    /// <param name="package">The opened package.</param>
    /// <param name="partName">The part's name inside it.</param>
    /// <returns>The part's root element.</returns>
    /// <exception cref="InvalidOperationException">The package carries no such part.</exception>
    private static XElement ReadPart(ZipArchive package, string partName)
    {
        ZipArchiveEntry entry = package.GetEntry(partName)
            ?? throw new InvalidOperationException(
                $"{TextFixtures.VerticalRotation255}: the package carries no '{partName}' part.");

        using Stream content = entry.Open();
        return XElement.Load(content);
    }
}
