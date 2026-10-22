using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Text.Tests;

/// <summary>
/// <c>spec/fixtures/TXT/vertalign-super-sub</c> — FS-06 §7's three factors over the workbook's own
/// rich-text runs: x² at one size, H₂O at one size, and both directions at a second size beside
/// baseline runs at the first.
/// </summary>
/// <remarks>
/// <para>
/// The golden is <c>expected.runs.ir.json</c> and deliberately <b>not</b> <c>expected.ir.json</c>,
/// for the reason <c>TXT/shape-kern-liga</c>'s is: FS-01 §6 (workbook style and rich text →
/// <see cref="StyledRun"/>) and FS-03 (wrapping, cell rects, baselines) are both unmerged, so
/// nothing can walk <c>input.xlsx</c> end to end yet. The true <c>expected.ir.json</c> waits for
/// them, over this same workbook, and the fixture's <c>README.md</c> says so.
/// </para>
/// <para>
/// The numbers are checked three ways. As bytes against the committed golden; against
/// <see cref="CarlitoTables"/>, read out of the font's own binary rather than captured from this
/// pipeline; and against FS-06 §7's rule restated as products of
/// <see cref="VertAlignGeometry"/>'s constants — so the golden cannot drift into agreeing with a
/// shaper that has stopped reducing the size or started taking the shift off the reduced one.
/// </para>
/// </remarks>
public sealed class VertAlignFixtureTests
{
    /// <summary>The golden's path under <c>spec/fixtures/</c>.</summary>
    private const string Golden = TextFixtures.VertAlignSuperSub + "/expected.runs.ir.json";

    /// <summary>The golden's file name inside the fixture directory.</summary>
    private const string GoldenFile = "expected.runs.ir.json";

    /// <summary>The environment switch that rewrites every generated fixture in the tree.</summary>
    private const string WriteFixtures = "RENDLIO_WRITE_FIXTURES";

    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    /// <summary>
    /// The documents whoever builds FS-06 OPEN-4's oracle rig reads before measuring anything: the
    /// normative §7, the probe sheet that says what to measure, and the fixture the readings will be
    /// compared against.
    /// </summary>
    /// <returns>One repo-relative path per document.</returns>
    public static TheoryData<string> Open4Documents() => new()
    {
        "docs/FS/FS-06-fonts-text.md",
        "docs/internal/oracle-probes/FS-06-open-4-vertalign-factors.md",
        $"spec/fixtures/{TextFixtures.VertAlignSuperSub}/README.md",
    };

    /// <summary>
    /// Rewrites the golden, and only when asked — the same switch, and the same reason, as
    /// <see cref="TextFixtureRegeneration"/>.
    /// </summary>
    /// <remarks>
    /// A self-updating oracle proves nothing, so an ordinary run must not be able to move the file
    /// the assertions read.
    /// <code>RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Text.Tests --filter FullyQualifiedName~VertAlignFixtureTests</code>
    /// then review the diff and commit.
    /// </remarks>
    [Fact]
    public void Rewrites_the_golden_only_when_asked()
    {
        string path = TextRepoPaths.FixtureFile(TextFixtures.VertAlignSuperSub, GoldenFile);
        if (!string.Equals(Environment.GetEnvironmentVariable(WriteFixtures), "1", StringComparison.Ordinal))
        {
            File.Exists(path).ShouldBeTrue(Golden);
            return;
        }

        using var run = new ShaperRun(TestOptions.Default);
        File.WriteAllBytes(path, ShapedIr.Canonical(run.Resolver, ShapeTheCells(run)));
    }

    [Fact]
    public void The_fixtures_cells_shape_to_their_golden()
    {
        byte[] golden = File.ReadAllBytes(TextRepoPaths.FixtureFile(TextFixtures.VertAlignSuperSub, GoldenFile));

        using var run = new ShaperRun(TestOptions.Default);

        ShapedIr.Canonical(run.Resolver, ShapeTheCells(run)).ShouldBe(golden);
    }

    [Fact]
    public void Every_glyph_in_the_golden_traces_to_the_fonts_own_tables()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedLine[] lines = ShapeTheCells(run);

        double reduced = VertAlignGeometry.ScaleFactor * TextFixtures.VertAlignSizePt;
        double reducedSecond = VertAlignGeometry.ScaleFactor * TextFixtures.VertAlignSecondSizePt;

        // x², at 11 pt: an ordinary x, then DIGIT TWO at two-thirds the points and the same design
        // units. FS-06 §6.5 switches on no `sups`, and §7 states a scale and a shift and no
        // substitution, so the raised glyph is the same 401 the baseline would draw.
        Glyphs(lines[0]).ShouldBe(
        [
            new IrGlyph(CarlitoTables.SmallX, CarlitoTables.Pt(CarlitoTables.AdvanceX), 0.0, 0.0),
            new IrGlyph(CarlitoTables.DigitTwo, CarlitoTables.Pt(CarlitoTables.AdvanceTwo, reduced), 0.0, 0.0),
        ]);

        // H₂O, at 11 pt.
        Glyphs(lines[1]).ShouldBe(
        [
            new IrGlyph(CarlitoTables.CapitalH, CarlitoTables.Pt(CarlitoTables.AdvanceH), 0.0, 0.0),
            new IrGlyph(CarlitoTables.DigitTwo, CarlitoTables.Pt(CarlitoTables.AdvanceTwo, reduced), 0.0, 0.0),
            new IrGlyph(CarlitoTables.CapitalO, CarlitoTables.Pt(CarlitoTables.AdvanceO), 0.0, 0.0),
        ]);

        // The mixed-size cell: the two shifted runs are at 24 pt, so their glyphs are at 16 pt
        // exactly while the baseline runs beside them stay at 11 pt.
        Glyphs(lines[2]).ShouldBe(
        [
            new IrGlyph(CarlitoTables.SmallX, CarlitoTables.Pt(CarlitoTables.AdvanceX), 0.0, 0.0),
            new IrGlyph(CarlitoTables.DigitTwo, CarlitoTables.Pt(CarlitoTables.AdvanceTwo, reducedSecond), 0.0, 0.0),
            new IrGlyph(CarlitoTables.CapitalH, CarlitoTables.Pt(CarlitoTables.AdvanceH), 0.0, 0.0),
            new IrGlyph(CarlitoTables.DigitTwo, CarlitoTables.Pt(CarlitoTables.AdvanceTwo, reducedSecond), 0.0, 0.0),
        ]);

        reducedSecond.ShouldBe(16.0, "2/3 × 24 — the one reduced size that is exact in binary64");
    }

    [Fact]
    public void Every_placement_in_the_golden_is_FS_06_7s_rule_over_the_workbooks_own_sizes()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedLine[] lines = ShapeTheCells(run);

        for (int cell = 0; cell < TextFixtures.VertAlignCells.Count; cell++)
        {
            IReadOnlyList<FixtureRichRun> declared = TextFixtures.VertAlignCells[cell];
            lines[cell].RunPlacements.Count.ShouldBe(declared.Count);

            for (int index = 0; index < declared.Count; index++)
            {
                FixtureRichRun rich = declared[index];
                RunPlacement placement = lines[cell].RunPlacements[index];
                string where = FormattableString.Invariant($"cell {cell + 1}, run {index + 1}");

                double expectedSize = rich.VertAlign == VertAlignKind.Baseline
                    ? rich.SizePt
                    : VertAlignGeometry.ScaleFactor * rich.SizePt;

                double expectedShift = rich.VertAlign switch
                {
                    VertAlignKind.Superscript => -(VertAlignGeometry.SuperscriptShiftFactor * rich.SizePt),
                    VertAlignKind.Subscript => VertAlignGeometry.SubscriptShiftFactor * rich.SizePt,
                    _ => 0.0,
                };

                placement.EffectiveSizePt.ShouldBe(expectedSize, where);
                placement.YBaselinePt.ShouldBe(expectedShift, where);
            }
        }
    }

    [Fact]
    public void The_three_factors_are_falsifiable_against_the_unscaled_unshifted_geometry()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedLine[] lines = ShapeTheCells(run);

        // What the same runs would measure with §7 switched off, and with each of its two halves
        // taken wrongly. All three differ from the golden, which is what makes the golden say
        // something — a fixture whose numbers a plausible bug also produces pins nothing.
        double asked = TextFixtures.VertAlignSizePt;
        double reduced = VertAlignGeometry.ScaleFactor * asked;
        IrTextOp raised = lines[0].Ops[1];

        // §7 off entirely: full size on the baseline.
        raised.SizePt.ShouldNotBe(asked);
        raised.YBaselinePt.ShouldNotBe(0.0);

        // The scale applied and the shift taken off the reduced size instead of the original.
        raised.YBaselinePt.ShouldNotBe(-(VertAlignGeometry.SuperscriptShiftFactor * reduced));

        // The shift applied and the glyphs left at full size — the shape that looks right on a page
        // and is wrong in every advance.
        raised.Glyphs.ShouldHaveSingleItem().AdvPt.ShouldNotBe(CarlitoTables.Pt(CarlitoTables.AdvanceTwo));

        // And the two directions are not each other: same scale, different shift, opposite signs.
        IrTextOp lowered = lines[1].Ops[1];
        lowered.SizePt.ShouldBe(raised.SizePt);
        lowered.YBaselinePt.ShouldNotBe(raised.YBaselinePt);
        (raised.YBaselinePt * lowered.YBaselinePt).ShouldBeLessThan(0.0);
    }

    [Fact]
    public void The_committed_workbook_states_the_runs_the_assertions_shape()
    {
        // The bytes and the arithmetic, held together. Every number this suite pins is a function of
        // what the committed workbook says its runs are, so a workbook that drifted — a lost
        // `vertAlign`, a moved `sz` — would leave the golden describing runs the fixture no longer
        // carries. Read as package parts, and walked as markup rather than searched as text: a
        // substring check would be satisfied by a cell whose contents happened to spell an element
        // name.
        using ZipArchive package = ZipFile.OpenRead(
            TextRepoPaths.FixtureFile(TextFixtures.VertAlignSuperSub, "input.xlsx"));

        XElement sheet = ReadPart(package, "xl/worksheets/sheet1.xml");
        List<XElement> cells = [.. sheet.Descendants(Main + "c")];

        cells.Count.ShouldBe(TextFixtures.VertAlignCells.Count);

        for (int index = 0; index < cells.Count; index++)
        {
            IReadOnlyList<FixtureRichRun> declared = TextFixtures.VertAlignCells[index];
            List<XElement> runs = [.. cells[index].Element(Main + "is")!.Elements(Main + "r")];
            string cellName = Attribute(cells[index], "r") ?? "?";

            runs.Count.ShouldBe(declared.Count, cellName);

            for (int run = 0; run < runs.Count; run++)
            {
                FixtureRichRun rich = declared[run];
                XElement properties = runs[run].Element(Main + "rPr")!;
                string where = FormattableString.Invariant($"{cellName} run {run + 1}");

                runs[run].Element(Main + "t")?.Value.ShouldBe(rich.Text, where);
                Attribute(properties.Element(Main + "sz"), "val").ShouldBe(
                    rich.SizePt.ToString(CultureInfo.InvariantCulture),
                    $"{where}: FS-06 §7's shifts are fractions of the size THIS run asks for.");
                Attribute(properties.Element(Main + "rFont"), "val").ShouldBe(
                    TextFixtures.ShapedFamily,
                    $"{where}: the family the fixture's glyph oracle was read from.");
                Attribute(properties.Element(Main + "vertAlign"), "val").ShouldBe(
                    ExpectedToken(rich.VertAlign),
                    $"{where}: a baseline run states no vertAlign at all.");
            }
        }

        // The two sizes really are both present, so the mixed-size claim is about this workbook and
        // not about a declaration that quietly collapsed to one size.
        sheet.Descendants(Main + "sz")
            .Select(static element => element.Attribute("val")?.Value)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ShouldBe(
            [
                TextFixtures.VertAlignSizePt.ToString(CultureInfo.InvariantCulture),
                TextFixtures.VertAlignSecondSizePt.ToString(CultureInfo.InvariantCulture),
            ]);
    }

    [Fact]
    public void The_fixture_resolves_through_the_bundled_set_and_reports_the_placement_only()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapeTheCells(run);

        // The family the workbook asks for is one FS-06 §2 bundles, so §1 answers in silence and
        // every entry this fixture's suite sees belongs to §6 or §7.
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
            (Features.F_TXT_Vertalign, FeatureStatus.Rendered),
        ]);

        // Three cells, three occurrences of the one entry — FS-09 §6 aggregates by (id, status).
        run.Feature(Features.F_TXT_Vertalign, FeatureStatus.Rendered)
            .ShouldNotBeNull()
            .Count.ShouldBe(TextFixtures.VertAlignCells.Count);
    }

    [Fact]
    public void Shaping_the_fixture_twice_produces_the_same_bytes()
    {
        // The front's standing determinism metric, over the fixture (FS-00 §3 R4). The cross-OS half
        // is the linux-gate leg, which runs this same assertion on Ubuntu against the same committed
        // golden.
        Shape().ShouldBe(Shape());

        static byte[] Shape()
        {
            using var run = new ShaperRun(TestOptions.Default);
            return ShapedIr.Canonical(run.Resolver, ShapeTheCells(run));
        }
    }

    [Fact]
    public void The_golden_is_its_own_canonical_form_and_passes_validation()
    {
        byte[] golden = File.ReadAllBytes(TextRepoPaths.FixtureFile(TextFixtures.VertAlignSuperSub, GoldenFile));

        DocumentIr document = IrJson.ReadUtf8(golden);

        IrJson.WriteUtf8(document).ShouldBe(golden);
        IrValidator.Validate(document).Errors.ShouldBeEmpty();
    }

    [Fact]
    public void The_golden_is_committed_with_LF_endings_and_no_BOM()
    {
        byte[] golden = File.ReadAllBytes(TextRepoPaths.FixtureFile(TextFixtures.VertAlignSuperSub, GoldenFile));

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
        File.Exists(TextRepoPaths.FixtureFile(TextFixtures.VertAlignSuperSub, "expected.ir.json")).ShouldBeFalse();
    }

    [Theory]
    [MemberData(nameof(Open4Documents))]
    public void Every_document_the_rig_reads_states_the_factors_the_code_uses(string path)
    {
        // FS-06 OPEN-4 is a measurement handed to a human who will not run this suite: whoever builds
        // its oracle rig reads these three documents and compares what Excel draws against the
        // numbers they state. A factor that is wrong in the prose is therefore not a typo, it is a
        // wrong instruction — and it is wrong in a place the compiler, the format gate and every
        // other test are blind to. Same mechanism, and the same reason, as OPEN-2's three documents
        // in DefaultRowHeightTests.
        //
        // Whitespace-normalised because the documents wrap these sentences across lines, and the
        // claim is the words, not the line breaks.
        string text = Normalised(TextRepoPaths.Doc(path));

        // The scale is stated as the fraction FS-06 §7 writes rather than as a decimal, so the prose
        // and the constant are pinned to each other by the arithmetic below rather than by a shared
        // rounding.
        text.ShouldContain(
            "2/3 × sizePt",
            customMessage: $"{path} no longer states FS-06 §7's effective size ('2/3 × sizePt').");
        VertAlignGeometry.ScaleFactor.ShouldBe(2.0 / 3.0);

        foreach (double factor in (ReadOnlySpan<double>)[
            VertAlignGeometry.SuperscriptShiftFactor,
            VertAlignGeometry.SubscriptShiftFactor])
        {
            string shift = FormattableString.Invariant($"{factor} × sizePt");
            text.ShouldContain(
                shift,
                customMessage:
                    $"{path} no longer states the shift the code applies ('{shift}'). The three "
                    + "documents are the rig's instructions; a stale factor in them sends it after a "
                    + "geometry this shaper does not produce.");
        }
    }

    /// <summary>The <c>vertAlign/@val</c> a run of one kind is expected to state, or null for none.</summary>
    /// <param name="vertAlign">The kind.</param>
    /// <returns>The token, or <see langword="null"/> when the element must be absent.</returns>
    private static string? ExpectedToken(VertAlignKind vertAlign) => vertAlign switch
    {
        VertAlignKind.Superscript => "superscript",
        VertAlignKind.Subscript => "subscript",
        _ => null,
    };

    /// <summary>Shapes the fixture's three cells, each as one segment, in sheet order.</summary>
    /// <remarks>
    /// One <c>Shape</c> call per cell, because FS-06 §6.7 counts missing glyphs per cell and §7's
    /// occurrence is per cell too — three cells of one sheet are three cells, not one wrapped one.
    /// The runs come from <c>TextFixtures.VertAlignCells</c>, the same declaration the committed
    /// workbook is generated from.
    /// </remarks>
    /// <param name="run">The shaper run.</param>
    /// <returns>One shaped segment per cell.</returns>
    private static ShapedLine[] ShapeTheCells(ShaperRun run) =>
    [
        .. TextFixtures.VertAlignCells.Select((cell, index) => run.Shaper.Shape(
            ShapedRuns.OfCell(cell),
            ReportLocation.ForCell("Fonts", FormattableString.Invariant($"A{index + 1}")))),
    ];

    /// <summary>Every glyph of one shaped segment, in paint order.</summary>
    /// <param name="line">The segment.</param>
    /// <returns>The glyphs.</returns>
    private static IReadOnlyList<IrGlyph> Glyphs(ShapedLine line) =>
        [.. line.Ops.SelectMany(static op => op.Glyphs)];

    /// <summary>One part of a package, as its root element.</summary>
    /// <param name="package">The opened package.</param>
    /// <param name="partName">The part's name inside it.</param>
    /// <returns>The part's root element.</returns>
    /// <exception cref="InvalidOperationException">The package carries no such part.</exception>
    private static XElement ReadPart(ZipArchive package, string partName)
    {
        ZipArchiveEntry entry = package.GetEntry(partName)
            ?? throw new InvalidOperationException(
                $"{TextFixtures.VertAlignSuperSub}: the package carries no '{partName}' part.");

        using Stream content = entry.Open();
        return XElement.Load(content);
    }

    /// <summary>One attribute's value, or null when the element or the attribute is absent.</summary>
    /// <param name="element">The element, possibly absent.</param>
    /// <param name="name">The attribute name.</param>
    /// <returns>The value, or <see langword="null"/>.</returns>
    private static string? Attribute(XElement? element, string name) => element?.Attribute(name)?.Value;

    /// <summary>Collapses every whitespace run to one space, so a wrapped sentence reads as one.</summary>
    /// <param name="text">The document text.</param>
    /// <returns>The normalised text.</returns>
    private static string Normalised(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
