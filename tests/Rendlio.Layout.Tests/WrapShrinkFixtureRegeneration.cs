using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The regeneration entry point for the four FS-03 §8.5 / §8.7 fixtures, and the checks that keep the
/// committed workbooks, their goldens and <see cref="WrapShrinkFixtures"/> in step.
/// </summary>
/// <remarks>
/// <para>
/// It writes nothing unless <c>RENDLIO_WRITE_FIXTURES=1</c> is set — the same switch, and the same
/// reason, as <see cref="AlignmentFixtureRegeneration"/>: a self-updating oracle proves nothing.
/// <code>RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Layout.Tests --no-build -f net10.0 --filter FullyQualifiedName~WrapShrinkFixtureRegeneration</code>
/// then review the diff, re-probe <c>spec/excel-verdicts.json</c> for any workbook whose bytes moved,
/// and commit. <b><c>-f net10.0</c> is not optional</b>: this project multi-targets, and without it
/// two test hosts write one <c>input.xlsx</c> concurrently with two runtimes' deflate tables.
/// </para>
/// <para>
/// <b>The golden is written from the workbook just written</b>, through the real FS-01 parse and the
/// engine, so <c>expected.ir.json</c> can never describe a declaration the committed bytes do not
/// carry. It is the canonical IR of FS-08 §6 and holds §12's layer 1, its clip frame and layer 6 —
/// the cell text of §8. Layer 2 (§7's gridlines) and layer 5 (§9's borders) are implemented and
/// contribute nothing here: none of the four workbooks declares a printed gridline or a styled
/// edge, so no golden holds a <c>line</c> op. Layers 3, 4 and 7 are still their own children's and
/// will regenerate these four; each README says so.
/// </para>
/// </remarks>
public sealed class WrapShrinkFixtureRegeneration
{
    private const string OptIn = "RENDLIO_WRITE_FIXTURES";

    [Fact]
    public void Rewrites_the_wrap_and_shrink_fixtures_only_when_asked()
    {
        if (!string.Equals(Environment.GetEnvironmentVariable(OptIn), "1", StringComparison.Ordinal))
        {
            foreach (string fixture in WrapShrinkFixtures.All)
            {
                Directory.Exists(RepoPaths.Fixture(fixture)).ShouldBeTrue(fixture);
            }

            return;
        }

        foreach (string fixture in WrapShrinkFixtures.All)
        {
            Directory.CreateDirectory(RepoPaths.Fixture(fixture));
            File.WriteAllBytes(RepoPaths.FixtureFile(fixture, "input.xlsx"), WrapShrinkFixtures.Workbook(fixture));
            File.WriteAllBytes(LayoutEngineRun.GoldenPath(fixture), LayoutEngineRun.Layout(fixture).Canonical);
        }
    }

    /// <summary>The committed bytes are the generator's, byte for byte.</summary>
    [Fact]
    public void The_committed_bytes_are_what_the_generator_produces()
    {
        foreach (string fixture in WrapShrinkFixtures.All)
        {
            string path = RepoPaths.FixtureFile(fixture, "input.xlsx");
            File.Exists(path).ShouldBeTrue(fixture);
            File.ReadAllBytes(path).ShouldBe(WrapShrinkFixtures.Workbook(fixture), fixture);
        }
    }

    /// <summary>Every committed golden is the canonical IR the engine produces from the committed workbook.</summary>
    [Theory]
    [InlineData(WrapShrinkFixtures.ShrinkToFit)]
    [InlineData(WrapShrinkFixtures.WrapDictionaryScript)]
    [InlineData(WrapShrinkFixtures.WrapGreedy)]
    [InlineData(WrapShrinkFixtures.WrapHardLf)]
    public void The_committed_golden_is_the_canonical_IR_of_the_committed_workbook(string fixture)
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(fixture);
        byte[] golden = File.ReadAllBytes(LayoutEngineRun.GoldenPath(fixture));

        run.Canonical.ShouldBe(golden, fixture);

        // The golden is its own canonical form and a valid IR 1.0 document (FS-08 §6, §7) — which is
        // what proves every text op's fontId addresses a face the document declares.
        IrJson.WriteUtf8(IrJson.ReadUtf8(golden)).ShouldBe(golden, fixture);
        IrValidator.Validate(run.Result.Ir).Errors.ShouldBeEmpty(fixture);
    }

    /// <summary>
    /// Two runs over one committed workbook serialize to the same bytes — FS-03 §1's determinism, and
    /// the double-run IR diff §8.5's and §8.7's DoD asks for.
    /// </summary>
    /// <remarks>
    /// It bears more here than on the §8.1–§8.4 fixtures: §8.7 chooses a size by a twenty-iteration
    /// search over floating-point midpoints, and §8.5 divides a string into lists. A search that
    /// carried anything between cells, or a division that depended on a dictionary's enumeration
    /// order, would show up as two different sets of bytes for one workbook.
    /// </remarks>
    [Theory]
    [InlineData(WrapShrinkFixtures.ShrinkToFit)]
    [InlineData(WrapShrinkFixtures.WrapDictionaryScript)]
    [InlineData(WrapShrinkFixtures.WrapGreedy)]
    [InlineData(WrapShrinkFixtures.WrapHardLf)]
    public void Two_runs_over_one_workbook_serialize_alike(string fixture)
    {
        // Both runs build their own font resolver, so this also pins that the IrFontIds a run
        // assigns depend on the order the cells ask and not on anything carried between runs.
        LayoutEngineRun.Layout(fixture).Canonical.ShouldBe(LayoutEngineRun.Layout(fixture).Canonical, fixture);
    }

    /// <summary>Each fixture declares the sheets its <see cref="WrapShrinkFixtures.SheetNames"/> row names.</summary>
    [Fact]
    public void The_declared_sheet_names_are_the_workbooks_own()
    {
        foreach (string fixture in WrapShrinkFixtures.All)
        {
            WrapShrinkFixtures.Worksheets(fixture).Select(static sheet => sheet.Name)
                .ShouldBe(WrapShrinkFixtures.SheetNames(fixture), fixture);
        }
    }

    /// <summary>
    /// Every <c>cellXfs</c> index the generator names resolves, through the real FS-01 style read, to
    /// the <see cref="CellFormat"/> it declared beside the markup.
    /// </summary>
    /// <remarks>
    /// The declaration is two spellings of one thing — a record and an <c>xf</c> element — and this
    /// is what keeps them one. Without it a fixture could state <c>shrinkToFit="1"</c> in the markup,
    /// declare <c>WrapText</c> in the record, and pass every assertion below by asserting the wrong
    /// alignment consistently.
    /// </remarks>
    [Fact]
    public void Every_declared_cell_format_is_what_the_style_read_resolves()
    {
        // One fixture is enough: both share the styles part.
        LayoutFixtureRunResult parse = LayoutFixtureRun.Read(WrapShrinkFixtures.WrapHardLf);
        IReadOnlyList<CellFormat> declared = WrapShrinkFixtures.Formats();

        for (int index = 0; index < declared.Count; index++)
        {
            parse.Styles.Resolve(index).ShouldBe(declared[index], $"cellXfs[{index}]");
        }
    }

    /// <summary>The named <c>…Xf</c> constants address the rows they claim to.</summary>
    /// <remarks>
    /// <c>WrapShrinkFixtures.CellFormats</c> is positional, so a row inserted above one of
    /// these would renumber every cell that addresses it and every sheet would still write valid
    /// markup. This is the one assertion that would notice.
    /// </remarks>
    [Fact]
    public void Each_named_index_states_the_alignment_its_name_claims()
    {
        IReadOnlyList<CellFormat> formats = WrapShrinkFixtures.Formats();

        Alignment(formats, WrapShrinkFixtures.WrapXf).ShouldBe((true, false, VerticalAlignment.Bottom));
        Alignment(formats, WrapShrinkFixtures.ShrinkXf).ShouldBe((false, true, VerticalAlignment.Bottom));
        Alignment(formats, WrapShrinkFixtures.ShrinkWrapXf).ShouldBe((true, true, VerticalAlignment.Bottom));
        Alignment(formats, WrapShrinkFixtures.TopXf).ShouldBe((false, false, VerticalAlignment.Top));
        Alignment(formats, WrapShrinkFixtures.WrapTopXf).ShouldBe((true, false, VerticalAlignment.Top));
        Alignment(formats, WrapShrinkFixtures.JustifyTopXf).ShouldBe((false, false, VerticalAlignment.Top));
        Alignment(formats, WrapShrinkFixtures.DistributedTopXf).ShouldBe((false, false, VerticalAlignment.Top));
        Alignment(formats, WrapShrinkFixtures.WrapIndentTopXf).ShouldBe((true, false, VerticalAlignment.Top));

        // Index 0 is the Normal xf every unstyled cell takes, and states no alignment at all.
        Alignment(formats, 0).ShouldBe((false, false, VerticalAlignment.Bottom));

        // The three §8.5-step-2 rows differ from their neighbours on the horizontal axis and on the
        // indent, neither of which the tuple above carries — so they are asked for separately, and
        // the cells that address them would otherwise pass while pointing at the wrong row.
        Horizontal(formats, WrapShrinkFixtures.JustifyTopXf).ShouldBe((HorizontalAlignment.Justify, 0));
        Horizontal(formats, WrapShrinkFixtures.DistributedTopXf).ShouldBe((HorizontalAlignment.Distributed, 0));
        Horizontal(formats, WrapShrinkFixtures.WrapIndentTopXf)
            .ShouldBe((HorizontalAlignment.Left, WrapShrinkFixtures.GreedyIndent));
        Horizontal(formats, WrapShrinkFixtures.WrapTopXf).ShouldBe((HorizontalAlignment.General, 0));
    }

    private static (bool WrapText, bool ShrinkToFit, VerticalAlignment Vertical) Alignment(
        IReadOnlyList<CellFormat> formats,
        int index) =>
        (formats[index].Alignment.WrapText, formats[index].Alignment.ShrinkToFit, formats[index].Alignment.Vertical);

    private static (HorizontalAlignment Horizontal, int Indent) Horizontal(
        IReadOnlyList<CellFormat> formats,
        int index) =>
        (formats[index].Alignment.Horizontal, formats[index].Alignment.Indent);
}
