using Rendlio.Ir;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The regeneration entry point for the four FS-03 §8.1–§8.4 fixtures, and the checks that keep the
/// committed workbooks, their goldens and <see cref="AlignmentFixtures"/> in step.
/// </summary>
/// <remarks>
/// <para>
/// It writes nothing unless <c>RENDLIO_WRITE_FIXTURES=1</c> is set — the same switch, and the same
/// reason, as <see cref="PaginationFixtureRegeneration"/>: a self-updating oracle proves nothing.
/// <code>RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Layout.Tests --no-build -f net10.0 --filter FullyQualifiedName~AlignmentFixtureRegeneration</code>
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
public sealed class AlignmentFixtureRegeneration
{
    private const string OptIn = "RENDLIO_WRITE_FIXTURES";

    [Fact]
    public void Rewrites_the_alignment_fixtures_only_when_asked()
    {
        if (!string.Equals(Environment.GetEnvironmentVariable(OptIn), "1", StringComparison.Ordinal))
        {
            foreach (string fixture in AlignmentFixtures.All)
            {
                Directory.Exists(RepoPaths.Fixture(fixture)).ShouldBeTrue(fixture);
            }

            return;
        }

        foreach (string fixture in AlignmentFixtures.All)
        {
            Directory.CreateDirectory(RepoPaths.Fixture(fixture));
            File.WriteAllBytes(RepoPaths.FixtureFile(fixture, "input.xlsx"), AlignmentFixtures.Workbook(fixture));
            File.WriteAllBytes(LayoutEngineRun.GoldenPath(fixture), LayoutEngineRun.Layout(fixture).Canonical);
        }
    }

    /// <summary>The committed bytes are the generator's, byte for byte.</summary>
    [Fact]
    public void The_committed_bytes_are_what_the_generator_produces()
    {
        foreach (string fixture in AlignmentFixtures.All)
        {
            string path = RepoPaths.FixtureFile(fixture, "input.xlsx");
            File.Exists(path).ShouldBeTrue(fixture);
            File.ReadAllBytes(path).ShouldBe(AlignmentFixtures.Workbook(fixture), fixture);
        }
    }

    /// <summary>Every committed golden is the canonical IR the engine produces from the committed workbook.</summary>
    [Theory]
    [InlineData(AlignmentFixtures.HalignGeneral)]
    [InlineData(AlignmentFixtures.HalignFill)]
    [InlineData(AlignmentFixtures.CenterContinuous)]
    [InlineData(AlignmentFixtures.IndentUnits)]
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
    /// the double-run IR diff §8's DoD asks for.
    /// </summary>
    [Theory]
    [InlineData(AlignmentFixtures.HalignGeneral)]
    [InlineData(AlignmentFixtures.HalignFill)]
    [InlineData(AlignmentFixtures.CenterContinuous)]
    [InlineData(AlignmentFixtures.IndentUnits)]
    public void Two_runs_over_one_workbook_serialize_alike(string fixture)
    {
        // Both runs build their own font resolver, so this also pins that the IrFontIds a run
        // assigns depend on the order the cells ask and not on anything carried between runs.
        LayoutEngineRun.Layout(fixture).Canonical.ShouldBe(LayoutEngineRun.Layout(fixture).Canonical, fixture);
    }

    /// <summary>Each fixture declares the sheets its <see cref="AlignmentFixtures.SheetNames"/> row names.</summary>
    [Fact]
    public void The_declared_sheet_names_are_the_workbooks_own()
    {
        foreach (string fixture in AlignmentFixtures.All)
        {
            AlignmentFixtures.Worksheets(fixture).Select(static sheet => sheet.Name)
                .ShouldBe(AlignmentFixtures.SheetNames(fixture), fixture);
        }
    }

    /// <summary>
    /// Every <c>cellXfs</c> index the generator names resolves, through the real FS-01 style read, to
    /// the <see cref="Rendlio.Model.CellFormat"/> it declared beside the markup.
    /// </summary>
    /// <remarks>
    /// The declaration is two spellings of one thing — a record and an <c>xf</c> element — and this
    /// is what keeps them one. Without it a fixture could state <c>horizontal="centerContinuous"</c>
    /// in the markup, declare <c>Center</c> in the record, and pass every assertion below by
    /// asserting the wrong alignment consistently.
    /// </remarks>
    [Fact]
    public void Every_declared_cell_format_is_what_the_style_read_resolves()
    {
        // One fixture is enough: all four share the styles part.
        LayoutFixtureRunResult parse = LayoutFixtureRun.Read(AlignmentFixtures.HalignGeneral);
        IReadOnlyList<Rendlio.Model.CellFormat> declared = AlignmentFixtures.Formats();

        for (int index = 0; index < declared.Count; index++)
        {
            parse.Styles.Resolve(index).ShouldBe(declared[index], $"cellXfs[{index}]");
        }
    }
}
