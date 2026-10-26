using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Text.Tests;

/// <summary>
/// <c>spec/fixtures/TXT/underline-variants</c> — FS-06 §8's geometry table over the workbook's own
/// rich-text runs: the four underline kinds, the strikethrough, the 0.5 pt thickness floor, the §7
/// interaction and OPEN-6's trailing space.
/// </summary>
/// <remarks>
/// <para>
/// The golden is <c>expected.decorations.ir.json</c> and deliberately <b>not</b>
/// <c>expected.ir.json</c>, for the reason <c>TXT/vertalign-super-sub</c>'s and
/// <c>TXT/shape-kern-liga</c>'s are: FS-01 §6 (workbook style and rich text → <see cref="StyledRun"/>
/// plus <see cref="RunDecoration"/>) and FS-03 (wrapping, cell rects, baselines, and the cell content
/// width the accounting kinds span) are both unmerged, so nothing can walk <c>input.xlsx</c> end to
/// end yet. The true <c>expected.ir.json</c> waits for them, over this same workbook, and the
/// fixture's <c>README.md</c> says so.
/// </para>
/// <para>
/// The numbers are checked three ways. As bytes against the committed golden; against
/// <see cref="CarlitoTables"/>'s four <c>post</c> and <c>OS/2</c> fields, read out of the font's own
/// binary rather than captured from this pipeline; and against FS-06 §8's rule restated as products
/// of <c>DecorationGeometry</c>'s named constants — so the golden cannot drift into agreeing with a
/// stage that has stopped flooring the thickness or started measuring a superscript's rule at the
/// full size.
/// </para>
/// </remarks>
public sealed class UnderlineFixtureTests
{
    /// <summary>The golden's path under <c>spec/fixtures/</c>.</summary>
    private const string Golden = TextFixtures.UnderlineVariants + "/expected.decorations.ir.json";

    /// <summary>The golden's file name inside the fixture directory.</summary>
    private const string GoldenFile = "expected.decorations.ir.json";

    /// <summary>The environment switch that rewrites every generated fixture in the tree.</summary>
    private const string WriteFixtures = "RENDLIO_WRITE_FIXTURES";

    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    /// <summary>
    /// The documents whoever builds FS-06 OPEN-5's oracle rig reads before measuring anything: the
    /// normative §8, the probe sheet that says what to measure, and the fixture the readings will be
    /// compared against.
    /// </summary>
    /// <returns>One repo-relative path per document.</returns>
    public static TheoryData<string> Open5Documents() => new()
    {
        "docs/FS/FS-06-fonts-text.md",
        "docs/internal/oracle-probes/FS-06-open-5-accounting-underline.md",
        $"spec/fixtures/{TextFixtures.UnderlineVariants}/README.md",
    };

    /// <summary>The eight cells, as (index, declaration) rows.</summary>
    /// <returns>One row per cell.</returns>
    public static TheoryData<int> Cells()
    {
        TheoryData<int> data = new();
        for (int index = 0; index < TextFixtures.UnderlineCells.Count; index++)
        {
            data.Add(index);
        }

        return data;
    }

    /// <summary>
    /// Rewrites the golden, and only when asked — the same switch, and the same reason, as
    /// <see cref="TextFixtureRegeneration"/>.
    /// </summary>
    /// <remarks>
    /// A self-updating oracle proves nothing, so an ordinary run must not be able to move the file
    /// the assertions read.
    /// <code>RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Text.Tests --filter FullyQualifiedName~UnderlineFixtureTests</code>
    /// then review the diff and commit.
    /// </remarks>
    [Fact]
    public void Rewrites_the_golden_only_when_asked()
    {
        string path = TextRepoPaths.FixtureFile(TextFixtures.UnderlineVariants, GoldenFile);
        if (!string.Equals(Environment.GetEnvironmentVariable(WriteFixtures), "1", StringComparison.Ordinal))
        {
            File.Exists(path).ShouldBeTrue(Golden);
            return;
        }

        using var run = new ShaperRun(TestOptions.Default);
        File.WriteAllBytes(path, ShapedIr.CanonicalOps(run.Resolver, DecorateTheCells(run)));
    }

    [Fact]
    public void The_fixtures_cells_decorate_to_their_golden()
    {
        byte[] golden = File.ReadAllBytes(TextRepoPaths.FixtureFile(TextFixtures.UnderlineVariants, GoldenFile));

        using var run = new ShaperRun(TestOptions.Default);

        ShapedIr.CanonicalOps(run.Resolver, DecorateTheCells(run)).ShouldBe(golden);
    }

    [Theory]
    [MemberData(nameof(Cells))]
    public void Every_rule_is_FS_06_8s_table_over_the_fonts_own_four_fields(int cell)
    {
        using var run = new ShaperRun(TestOptions.Default);

        (ShapedLine line, IReadOnlyList<IrOp> ops) = DecorateCell(run, cell);
        IReadOnlyList<FixtureRichRun> declared = TextFixtures.UnderlineCells[cell];

        List<IrRect> expected = [];
        for (int index = 0; index < declared.Count; index++)
        {
            expected.AddRange(Rules(declared[index], line, index));
        }

        // Rect equality is exact — a record struct of doubles — and that is the intent: every
        // expression below is written in the same order as DecorationGeometry's, so a difference is a
        // difference in the rule and not in the rounding.
        ops.OfType<IrFillRectOp>().Select(static rect => rect.Rect).ShouldBe(expected, Where(cell));

        // §8's last sentence: "all decoration rects use the run's rgba".
        foreach (IrFillRectOp rect in ops.OfType<IrFillRectOp>())
        {
            rect.Rgba.ShouldBe(ShapedRuns.Rgba, Where(cell));
        }
    }

    [Theory]
    [MemberData(nameof(Cells))]
    public void Every_rule_is_painted_after_the_run_it_decorates(int cell)
    {
        using var run = new ShaperRun(TestOptions.Default);

        (ShapedLine line, IReadOnlyList<IrOp> ops) = DecorateCell(run, cell);

        // FS-06 §8's first sentence, as a property of the list: the IR paints in list order (FS-08
        // §3.1), so "after the corresponding TextRun" means every rule sits at a higher index than
        // every text op of the run it belongs to — and, because the ops are interleaved per run
        // rather than appended per segment, at a LOWER index than the text ops of the runs after it.
        // A segment where all the rules were appended at the end would satisfy the first half and
        // fail the second, which is why both are asserted.
        int seen = 0;
        for (int index = 0; index < line.RunAdvancesPt.Count; index++)
        {
            int textOps = line.Runs.Count(shaped => shaped.StyledRunIndex == index);
            for (int op = 0; op < textOps; op++)
            {
                ops[seen + op].ShouldBeOfType<IrTextOp>(Where(cell));
            }

            seen += textOps;
            int rules = Rules(TextFixtures.UnderlineCells[cell][index], line, index).Count;
            for (int op = 0; op < rules; op++)
            {
                ops[seen + op].ShouldBeOfType<IrFillRectOp>(Where(cell));
            }

            seen += rules;
        }

        ops.Count.ShouldBe(seen, Where(cell));
        ops.OfType<IrTextOp>().ShouldBe(line.Ops, Where(cell));
    }

    [Fact]
    public void The_double_underline_leaves_a_gap_of_exactly_one_thickness()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // A2, the `double` cell. §8 puts the second rule at y₁ + 2t and gives both height t, so the
        // white between them is exactly one t — which is the claim, and is what a naive "y₁ + t"
        // would have made zero.
        (_, IReadOnlyList<IrOp> ops) = DecorateCell(run, cell: 1);

        List<IrRect> rules = [.. ops.OfType<IrFillRectOp>().Select(static rect => rect.Rect)];
        rules.Count.ShouldBe(2);
        rules[0].H.ShouldBe(rules[1].H);
        rules[0].X.ShouldBe(rules[1].X);
        rules[0].W.ShouldBe(rules[1].W);
        (rules[1].Y - (rules[0].Y + rules[0].H)).ShouldBe(rules[0].H);
        (rules[1].Y - rules[0].Y).ShouldBe(DecorationGeometry.SecondLineOffsetThicknesses * rules[0].H);
    }

    [Fact]
    public void The_half_point_floor_engages_at_the_small_size_and_the_strike_has_none()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // A6, the floor cell: one run at 5 pt asking for both a single underline and a strike. The
        // numbers here are written as literals rather than as products of the constants, because the
        // whole point of the cell is arithmetic a reader can check — 194/2048 × 5 is 0.4736328125,
        // under §8's minimum, and 134/2048 × 5 is 0.3271484375, which §8 states with no minimum
        // beside it and which therefore stays.
        (_, IReadOnlyList<IrOp> ops) = DecorateCell(run, cell: 5);

        List<IrRect> rules = [.. ops.OfType<IrFillRectOp>().Select(static rect => rect.Rect)];
        rules.Count.ShouldBe(2);

        rules[0].H.ShouldBe(0.5, "the underline is floored: 194/2048 × 5 = 0.4736328125 pt");
        rules[0].Y.ShouldBe(0.25146484375, "y = yB + pos = 0 + 103/2048 × 5");
        rules[1].H.ShouldBe(0.3271484375, "the strike is not floored: 134/2048 × 5");
        rules[1].Y.ShouldBe(-1.25, "y = yB − 512/2048 × 5");

        // And the floor really is a floor rather than a constant: the same rule at 11 pt is thicker
        // than half a point, so the fixture's other seven cells are not silently all at 0.5.
        (_, IReadOnlyList<IrOp> eleven) = DecorateCell(run, cell: 0);
        eleven.OfType<IrFillRectOp>().ShouldHaveSingleItem().Rect.H
            .ShouldBe(1.0419921875, "194/2048 × 11, above the floor");
    }

    [Fact]
    public void The_accounting_kinds_span_the_supplied_content_width_and_the_others_span_the_run()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // The point of the fixture's span being wider than every run and starting to the left of
        // every segment: an implementation that spanned the accounting kinds over wRun, or the
        // ordinary kinds over the content width, produces different numbers here rather than a
        // plausible-looking golden.
        foreach (int cell in (ReadOnlySpan<int>)[2, 3])
        {
            (ShapedLine line, IReadOnlyList<IrOp> ops) = DecorateCell(run, cell);
            foreach (IrFillRectOp rule in ops.OfType<IrFillRectOp>())
            {
                rule.Rect.X.ShouldBe(TextFixtures.AccountingSpanXPt, Where(cell));
                rule.Rect.W.ShouldBe(TextFixtures.AccountingSpanWidthPt, Where(cell));
                rule.Rect.W.ShouldBeGreaterThan(line.AdvancePt, Where(cell));
            }
        }

        foreach (int cell in (ReadOnlySpan<int>)[0, 1, 4, 5, 7])
        {
            (ShapedLine line, IReadOnlyList<IrOp> ops) = DecorateCell(run, cell);
            foreach (IrFillRectOp rule in ops.OfType<IrFillRectOp>())
            {
                rule.Rect.X.ShouldBe(line.Ops[0].XPt, Where(cell));
                rule.Rect.W.ShouldBe(line.RunAdvancesPt[0], Where(cell));
                rule.Rect.W.ShouldNotBe(TextFixtures.AccountingSpanWidthPt, Where(cell));
            }
        }
    }

    [Fact]
    public void The_superscripts_rules_are_measured_at_the_reduced_size_off_the_shifted_baseline()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // A7 — FS-06 §7's closing bullet, which is the one clause of §7 that is §8's to implement:
        // "underline/strike geometry for such runs uses the reduced size's metrics at the shifted
        // baseline". Two runs, and only the second is decorated, so the assertion is also that the
        // rules belong to the run that asked for them.
        (ShapedLine line, IReadOnlyList<IrOp> ops) = DecorateCell(run, cell: 6);

        RunPlacement raised = line.RunPlacements[1];
        raised.EffectiveSizePt.ShouldBe(VertAlignGeometry.ScaleFactor * TextFixtures.UnderlineSizePt);
        raised.YBaselinePt.ShouldBe(-(VertAlignGeometry.SuperscriptShiftFactor * TextFixtures.UnderlineSizePt));

        List<IrRect> rules = [.. ops.OfType<IrFillRectOp>().Select(static rect => rect.Rect)];
        rules.Count.ShouldBe(2);

        // Both rules start where the raised run starts, not where the segment does.
        rules[0].X.ShouldBe(line.Ops[1].XPt);
        rules[0].X.ShouldBeGreaterThan(line.Ops[0].XPt);
        rules[0].W.ShouldBe(line.RunAdvancesPt[1]);

        // The three readings this cell excludes, each of which would still look like a decorated
        // superscript on the page:
        double reduced = raised.EffectiveSizePt;
        double asked = TextFixtures.UnderlineSizePt;

        // the rule measured at the size the run asked for rather than the reduced one;
        rules[0].H.ShouldBe(Math.Max(CarlitoTables.Pt(CarlitoTables.UnderlineThickness, reduced), 0.5));
        rules[0].H.ShouldNotBe(CarlitoTables.Pt(CarlitoTables.UnderlineThickness, asked));

        // the rule placed off the segment's baseline rather than off the shifted one;
        rules[0].Y.ShouldBeLessThan(0.0);
        rules[0].Y.ShouldBe(raised.YBaselinePt + Math.Abs(CarlitoTables.Pt(CarlitoTables.UnderlinePosition, reduced)));
        rules[0].Y.ShouldNotBe(Math.Abs(CarlitoTables.Pt(CarlitoTables.UnderlinePosition, reduced)));

        // and the strike likewise, whose offset is a quarter of the em on this face and so is
        // unmistakable: 1.8333… pt above the shifted baseline, not 2.75 above the segment's.
        rules[1].Y.ShouldBe(raised.YBaselinePt - CarlitoTables.Pt(CarlitoTables.StrikeoutPosition, reduced));
        rules[1].Y.ShouldNotBe(-CarlitoTables.Pt(CarlitoTables.StrikeoutPosition, asked));
    }

    [Fact]
    public void The_trailing_space_is_inside_the_underlines_span()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // A8 — FS-06 §8's "including interior and trailing spaces", which OPEN-6 verifies against
        // Excel. The claim is falsifiable only against the same text without its space, so that is
        // what it is measured against: one shaped run of "trail " and one of "trail", whose advances
        // differ by exactly the space's own.
        (ShapedLine line, IReadOnlyList<IrOp> ops) = DecorateCell(run, cell: 7);

        FixtureRichRun declared = TextFixtures.UnderlineCells[7].ShouldHaveSingleItem();
        declared.Text.ShouldEndWith(" ", customMessage: "A8 is the trailing-space cell.");

        ShapedLine trimmed = run.Shaper.Shape(
            [ShapedRuns.Of(declared.Text.TrimEnd(), sizePt: declared.SizePt)],
            TestLocations.OtherCell);

        // The space really is shaped, and shaped at its own hmtx advance — so "the span includes it"
        // is a claim about a glyph the run drew and not about a number that happened to be larger.
        IrGlyph last = line.Ops.ShouldHaveSingleItem().Glyphs[^1];
        last.Gid.ShouldBe(CarlitoTables.Space);
        last.AdvPt.ShouldBe(CarlitoTables.Pt(CarlitoTables.AdvanceSpace, declared.SizePt));

        double rule = ops.OfType<IrFillRectOp>().ShouldHaveSingleItem().Rect.W;
        rule.ShouldBe(line.RunAdvancesPt[0]);
        rule.ShouldBeGreaterThan(trimmed.AdvancePt);
        (rule - trimmed.AdvancePt).ShouldBe(last.AdvPt);

        DecorationGeometry.SpanIncludesTrailingSpace.ShouldBeTrue(
            "FS-06 §8 states the inclusion; OPEN-6 is what would flip it, and this is the one named "
            + "place it lives.");
    }

    [Fact]
    public void The_committed_workbook_states_the_decorations_the_assertions_draw()
    {
        // The bytes and the arithmetic, held together. Every rect this suite pins is a function of
        // what the committed workbook says its cells are, so a workbook that drifted — a lost
        // `strike`, a moved `u`, a trailing space a conforming reader would have stripped without
        // xml:space — would leave the golden describing cells the fixture no longer carries. Read as
        // package parts, and walked as markup rather than searched as text: a substring check would be
        // satisfied by a cell whose contents happened to spell an element name.
        //
        // Two shapes, because the workbook has two. A cell asking one thing of the whole cell states
        // it on its `cellXfs` entry's `font` record — which is where Excel draws an accounting
        // underline from at all (see this fixture's README, section Excel) — and the §7 cell, whose
        // second run alone is raised and decorated, has to state it per rich run.
        using ZipArchive package = ZipFile.OpenRead(
            TextRepoPaths.FixtureFile(TextFixtures.UnderlineVariants, "input.xlsx"));

        XElement sheet = ReadPart(package, "xl/worksheets/sheet1.xml");
        XElement styles = ReadPart(package, "xl/styles.xml");
        List<XElement> fonts = [.. styles.Element(Main + "fonts")!.Elements(Main + "font")];
        List<XElement> formats = [.. styles.Element(Main + "cellXfs")!.Elements(Main + "xf")];
        List<XElement> cells = [.. sheet.Descendants(Main + "c")];

        cells.Count.ShouldBe(TextFixtures.UnderlineCells.Count);

        for (int index = 0; index < cells.Count; index++)
        {
            IReadOnlyList<FixtureRichRun> declared = TextFixtures.UnderlineCells[index];
            XElement inline = cells[index].Element(Main + "is")!;
            List<XElement> runs = [.. inline.Elements(Main + "r")];
            string cellName = Attribute(cells[index], "r") ?? "?";

            if (runs.Count == 0)
            {
                // One style for the whole cell: the font record its xf names.
                FixtureRichRun only = declared.ShouldHaveSingleItem();
                XElement text = inline.Element(Main + "t")!;
                int format = int.Parse(Attribute(cells[index], "s")!, CultureInfo.InvariantCulture);
                int fontId = int.Parse(Attribute(formats[format], "fontId")!, CultureInfo.InvariantCulture);

                text.Value.ShouldBe(only.Text, cellName);
                AssertDecoration(fonts[fontId], only, "name", cellName);
                AssertPreserved(text, only, cellName);
                continue;
            }

            runs.Count.ShouldBe(declared.Count, cellName);

            for (int run = 0; run < runs.Count; run++)
            {
                FixtureRichRun rich = declared[run];
                XElement properties = runs[run].Element(Main + "rPr")!;
                XElement text = runs[run].Element(Main + "t")!;
                string where = FormattableString.Invariant($"{cellName} run {run + 1}");

                text.Value.ShouldBe(rich.Text, where);
                AssertDecoration(properties, rich, "rFont", where);
                AssertPreserved(text, rich, where);
            }
        }

        // Both sizes really are present, so the floor claim is about this workbook and not about a
        // declaration that quietly collapsed to one size. Over the style table, which is where seven
        // of the eight cells state theirs.
        styles.Descendants(Main + "sz")
            .Select(static element => element.Attribute("val")?.Value)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ShouldBe(
            [
                TextFixtures.UnderlineSizePt.ToString(CultureInfo.InvariantCulture),
                TextFixtures.UnderlineFlooredSizePt.ToString(CultureInfo.InvariantCulture),
            ]);

        // And all four kinds, so "all four underline kinds" is a property of the bytes. Counted over
        // both parts, because three are on font records and one is on a rich run.
        styles.Descendants(Main + "u")
            .Concat(sheet.Descendants(Main + "u"))
            .Select(static element => element.Attribute("val")?.Value)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ShouldBe(["double", "doubleAccounting", "single", "singleAccounting"]);

        // The two accounting kinds are on font records and nowhere else, which is the point of the
        // shape: on a rich run desktop Excel draws neither.
        sheet.Descendants(Main + "u")
            .Select(static element => element.Attribute("val")?.Value)
            .ShouldNotContain("singleAccounting");
    }

    [Fact]
    public void The_fixture_resolves_through_the_bundled_set_and_reports_both_decorations()
    {
        using var run = new ShaperRun(TestOptions.Default);

        DecorateTheCells(run);

        // The family the workbook asks for is one FS-06 §2 bundles, so §1 answers in silence and
        // every entry this fixture's suite sees belongs to §6, §7 or §8.
        ResolvedFont resolved = run.Resolver.GetFace(0);
        resolved.Source.ShouldBe(FontSource.Bundled);
        resolved.SubstitutionReason.ShouldBeNull();

        run.Report.Warnings.ShouldBeEmpty();
        run.Report.Fonts.Substitutions.ShouldBeEmpty();
        run.Report.Fonts.Missing.ShouldBeEmpty();
        run.FeatureEntries.ShouldBe(
        [
            (Features.F_TXT_Resolution, FeatureStatus.Rendered),
            (Features.F_TXT_Shaping, FeatureStatus.Rendered),
            (Features.F_TXT_Strike, FeatureStatus.Rendered),
            (Features.F_TXT_Underline, FeatureStatus.Rendered),
            (Features.F_TXT_Vertalign, FeatureStatus.Rendered),
        ]);

        // Seven of the eight cells draw an underline and three draw a strike — FS-09 §6 aggregates by
        // (id, status), so the counts are cells and not rules. The two are deliberately different
        // numbers: an implementation that recorded one entry per decorated cell whatever it drew
        // would make them equal.
        run.Feature(Features.F_TXT_Underline, FeatureStatus.Rendered)
            .ShouldNotBeNull()
            .Count.ShouldBe(TextFixtures.UnderlineCells.Count(
                static cell => cell.Any(static rich => rich.Underline != UnderlineKind.None)));
        run.Feature(Features.F_TXT_Strike, FeatureStatus.Rendered)
            .ShouldNotBeNull()
            .Count.ShouldBe(TextFixtures.UnderlineCells.Count(static cell => cell.Any(static rich => rich.Strike)));
    }

    [Fact]
    public void Decorating_the_fixture_twice_produces_the_same_bytes()
    {
        // The front's standing determinism metric, over the fixture (FS-00 §3 R4). The cross-OS half
        // is the linux-gate leg, which runs this same assertion on Ubuntu against the same committed
        // golden.
        Decorate().ShouldBe(Decorate());

        static byte[] Decorate()
        {
            using var run = new ShaperRun(TestOptions.Default);
            return ShapedIr.CanonicalOps(run.Resolver, DecorateTheCells(run));
        }
    }

    [Fact]
    public void The_golden_is_its_own_canonical_form_and_passes_validation()
    {
        byte[] golden = File.ReadAllBytes(TextRepoPaths.FixtureFile(TextFixtures.UnderlineVariants, GoldenFile));

        DocumentIr document = IrJson.ReadUtf8(golden);

        IrJson.WriteUtf8(document).ShouldBe(golden);
        IrValidator.Validate(document).Errors.ShouldBeEmpty();
    }

    [Fact]
    public void The_golden_is_committed_with_LF_endings_and_no_BOM()
    {
        byte[] golden = File.ReadAllBytes(TextRepoPaths.FixtureFile(TextFixtures.UnderlineVariants, GoldenFile));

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
        // and FS-03 are not merged to make. The name also distinguishes it from its §7 sibling's
        // expected.runs.ir.json, which carries text ops alone.
        Golden.ShouldEndWith("/expected.decorations.ir.json");
        File.Exists(TextRepoPaths.FixtureFile(TextFixtures.UnderlineVariants, "expected.ir.json")).ShouldBeFalse();
    }

    [Theory]
    [MemberData(nameof(Open5Documents))]
    public void Every_document_the_rig_reads_states_the_constants_the_code_uses(string path)
    {
        // FS-06 OPEN-5 is a measurement handed to a human who will not run this suite: whoever builds
        // its oracle rig reads these three documents and compares what Excel draws against the
        // numbers they state. A formula that is wrong in the prose is therefore not a typo, it is a
        // wrong instruction — and it is wrong in a place the compiler, the format gate and every
        // other test are blind to. Same mechanism, and the same reason, as OPEN-4's three documents
        // in VertAlignFixtureTests and OPEN-2's in DefaultRowHeightTests.
        //
        // Whitespace-normalised because the documents wrap these sentences across lines, and the
        // claim is the words, not the line breaks.
        string text = Normalised(TextRepoPaths.Doc(path));

        text.ShouldContain(
            "yB + pos + t",
            customMessage: $"{path} no longer states FS-06 §8's accounting position ('y = yB + pos + t').");
        DecorationGeometry.AccountingOffsetThicknesses.ShouldBe(1.0);

        text.ShouldContain(
            "full cell content width",
            customMessage: $"{path} no longer states that the accounting span is the whole content width.");
        DecorationGeometry.AccountingEdgeGapPt.ShouldBe(0.0);

        text.ShouldContain(
            "+ 2t",
            customMessage: $"{path} no longer states the second rule's offset ('+ 2t').");
        DecorationGeometry.SecondLineOffsetThicknesses.ShouldBe(2.0);

        text.ShouldContain(
            "0.5pt",
            customMessage: $"{path} no longer states FS-06 §8's thickness floor ('0.5pt').");
        DecorationGeometry.MinimumUnderlineThicknessPt.ShouldBe(0.5);
    }

    /// <summary>
    /// FS-06 §8's rules for one declared run, recomputed from the font's own design units.
    /// </summary>
    /// <remarks>
    /// The oracle, and it is not this pipeline: the four fields come from <see cref="CarlitoTables"/>,
    /// read out of the vendored binary, and the formulas are §8's restated over
    /// <c>DecorationGeometry</c>'s named constants — which the OPEN-5 theory above holds to the FS's
    /// own prose. The two inputs that are §6's rather than §8's, the run's origin and its advance,
    /// come from the shaped line: §8's claim about them is that the ordinary spans are exactly the
    /// run's, which is what the assertions state.
    /// </remarks>
    /// <param name="rich">The declared run.</param>
    /// <param name="line">The shaped segment it is in.</param>
    /// <param name="index">Which styled run of that segment it is.</param>
    /// <returns>The rects §8 asks for, in paint order.</returns>
    private static List<IrRect> Rules(FixtureRichRun rich, ShapedLine line, int index)
    {
        double size = rich.VertAlign == VertAlignKind.Baseline
            ? rich.SizePt
            : VertAlignGeometry.ScaleFactor * rich.SizePt;
        double baseline = rich.VertAlign switch
        {
            VertAlignKind.Superscript => -(VertAlignGeometry.SuperscriptShiftFactor * rich.SizePt),
            VertAlignKind.Subscript => VertAlignGeometry.SubscriptShiftFactor * rich.SizePt,
            _ => 0.0,
        };

        double pos = Math.Abs(CarlitoTables.Pt(CarlitoTables.UnderlinePosition, size));
        double t = Math.Max(
            CarlitoTables.Pt(CarlitoTables.UnderlineThickness, size),
            DecorationGeometry.MinimumUnderlineThicknessPt);

        // The run's own origin, read off the first op it produced rather than summed from the earlier
        // runs' advances: floating-point addition is not associative, so a sum over
        // RunAdvancesPt would not be bit-identical to the pen the shaper actually carried across a
        // run FS-06 §6.4 had split. A run that produced no op at all is not decorated at all.
        ShapedRun? drawn = line.Runs.FirstOrDefault(shaped => shaped.StyledRunIndex == index);
        if (drawn is null)
        {
            return [];
        }

        double runX = drawn.Op.XPt;
        double runW = line.RunAdvancesPt[index];
        double acctX = TextFixtures.AccountingSpanXPt + DecorationGeometry.AccountingEdgeGapPt;
        double acctW = TextFixtures.AccountingSpanWidthPt - (2.0 * DecorationGeometry.AccountingEdgeGapPt);
        double acctY = baseline + pos + (DecorationGeometry.AccountingOffsetThicknesses * t);
        double second = DecorationGeometry.SecondLineOffsetThicknesses * t;

        List<IrRect> rules = [];
        switch (rich.Underline)
        {
            case UnderlineKind.None:
                break;
            case UnderlineKind.Single:
                rules.Add(new IrRect(runX, baseline + pos, runW, t));
                break;
            case UnderlineKind.Double:
                rules.Add(new IrRect(runX, baseline + pos, runW, t));
                rules.Add(new IrRect(runX, baseline + pos + second, runW, t));
                break;
            case UnderlineKind.SingleAccounting:
                rules.Add(new IrRect(acctX, acctY, acctW, t));
                break;
            case UnderlineKind.DoubleAccounting:
                rules.Add(new IrRect(acctX, acctY, acctW, t));
                rules.Add(new IrRect(acctX, acctY + second, acctW, t));
                break;
            default:
                throw new InvalidOperationException("unreachable: the fixture declares four kinds and none.");
        }

        if (rich.Strike)
        {
            rules.Add(new IrRect(
                runX,
                baseline - CarlitoTables.Pt(CarlitoTables.StrikeoutPosition, size),
                runW,
                CarlitoTables.Pt(CarlitoTables.StrikeoutSize, size)));
        }

        return rules;
    }

    /// <summary>The <c>u/@val</c> a run of one kind is expected to state, or null for none.</summary>
    /// <param name="underline">The kind.</param>
    /// <returns>The token, or <see langword="null"/> when the element must be absent.</returns>
    private static string? UnderlineToken(UnderlineKind underline) => underline switch
    {
        UnderlineKind.Single => "single",
        UnderlineKind.Double => "double",
        UnderlineKind.SingleAccounting => "singleAccounting",
        UnderlineKind.DoubleAccounting => "doubleAccounting",
        _ => null,
    };

    /// <summary>Shapes and decorates every cell of the fixture, in sheet order.</summary>
    /// <param name="run">The shaper run.</param>
    /// <returns>One op list per cell.</returns>
    private static IReadOnlyList<IrOp>[] DecorateTheCells(ShaperRun run) =>
    [
        .. Enumerable.Range(0, TextFixtures.UnderlineCells.Count)
            .Select(index => DecorateCell(run, index).Ops),
    ];

    /// <summary>
    /// Shapes and decorates one cell of the fixture, as one segment that is the whole of its cell.
    /// </summary>
    /// <remarks>
    /// One <c>Shape</c> and one <c>Decorate</c> per cell, because both stages count per cell: FS-06
    /// §6.7's missing glyphs and §8's feature entries. The runs and the decorations come from
    /// <c>TextFixtures.UnderlineCells</c>, the same declaration the committed workbook is generated
    /// from.
    /// </remarks>
    /// <param name="run">The shaper run.</param>
    /// <param name="cell">Which cell, 0-based.</param>
    /// <returns>The shaped segment and its decorated ops.</returns>
    private static (ShapedLine Line, IReadOnlyList<IrOp> Ops) DecorateCell(ShaperRun run, int cell)
    {
        IReadOnlyList<FixtureRichRun> declared = TextFixtures.UnderlineCells[cell];
        var location = ReportLocation.ForCell(
            TextFixtures.FontsSheet,
            FormattableString.Invariant($"A{cell + 1}"));

        ShapedLine line = run.Shaper.Shape(ShapedRuns.OfCell(declared), location);
        IReadOnlyList<IrOp> ops = run.Decorator.Decorate(
            new DecoratedSegment(
                line,
                ShapedRuns.DecorationsOfCell(declared),
                new CellContentSpan(TextFixtures.AccountingSpanXPt, TextFixtures.AccountingSpanWidthPt)),
            location);

        return (line, ops);
    }

    /// <summary>
    /// One <c>font</c> or <c>rPr</c> record states the decoration, size and family its declaration
    /// asks for.
    /// </summary>
    /// <param name="properties">The <c>font</c> or <c>rPr</c> element.</param>
    /// <param name="declared">What the fixture declares for it.</param>
    /// <param name="familyElement">
    /// What the family element is called here — <c>name</c> on a <c>font</c>, <c>rFont</c> on an
    /// <c>rPr</c>. The one difference between the two records for everything this fixture asserts.
    /// </param>
    /// <param name="where">Which cell or run, for the message.</param>
    private static void AssertDecoration(
        XElement properties,
        FixtureRichRun declared,
        string familyElement,
        string where)
    {
        Attribute(properties.Element(Main + "u"), "val").ShouldBe(
            UnderlineToken(declared.Underline),
            $"{where}: an undecorated record states no u at all.");
        (properties.Element(Main + "strike") is not null).ShouldBe(
            declared.Strike,
            $"{where}: the strikethrough is spelled by the element's presence.");
        Attribute(properties.Element(Main + "sz"), "val").ShouldBe(
            declared.SizePt.ToString(CultureInfo.InvariantCulture),
            $"{where}: FS-06 §8's pos and t are fractions of the size THIS record asks for.");
        Attribute(properties.Element(Main + familyElement), "val").ShouldBe(
            TextFixtures.ShapedFamily,
            $"{where}: the family the fixture's metric oracle was read from.");
    }

    /// <summary>Exactly the text that needs <c>xml:space="preserve"</c> carries it.</summary>
    /// <remarks>
    /// Both directions. Without the attribute a conforming reader may strip the trailing space, which
    /// is the very character FS-06 OPEN-6's case is about; with it everywhere, every other
    /// <c>TXT/</c> fixture's <c>sha256</c> would have moved.
    /// </remarks>
    /// <param name="text">The <c>t</c> element.</param>
    /// <param name="declared">What the fixture declares for it.</param>
    /// <param name="where">Which cell or run, for the message.</param>
    private static void AssertPreserved(XElement text, FixtureRichRun declared, string where)
    {
        bool preserved = string.Equals(
            text.Attribute(XNamespace.Xml + "space")?.Value,
            "preserve",
            StringComparison.Ordinal);

        preserved.ShouldBe(declared.Text.Length != declared.Text.Trim().Length, where);
    }

    /// <summary>Which cell an assertion failed on, for the message.</summary>
    /// <param name="cell">The 0-based cell index.</param>
    /// <returns>Its A1 reference.</returns>
    private static string Where(int cell) => FormattableString.Invariant($"A{cell + 1}");

    /// <summary>One part of a package, as its root element.</summary>
    /// <param name="package">The opened package.</param>
    /// <param name="partName">The part's name inside it.</param>
    /// <returns>The part's root element.</returns>
    /// <exception cref="InvalidOperationException">The package carries no such part.</exception>
    private static XElement ReadPart(ZipArchive package, string partName)
    {
        ZipArchiveEntry entry = package.GetEntry(partName)
            ?? throw new InvalidOperationException(
                $"{TextFixtures.UnderlineVariants}: the package carries no '{partName}' part.");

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
