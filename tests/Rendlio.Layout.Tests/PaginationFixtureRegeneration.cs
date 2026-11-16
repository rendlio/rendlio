using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The regeneration entry point for the seven FS-03 §5.3 and §6 fixtures, and the checks that keep the committed
/// workbooks, their goldens and <see cref="PaginationFixtures"/> in step.
/// </summary>
/// <remarks>
/// <para>
/// It writes nothing unless <c>RENDLIO_WRITE_FIXTURES=1</c> is set — the same switch, and the same
/// reason, as <see cref="LayoutFixtureRegeneration"/>: a self-updating oracle proves nothing.
/// <code>RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Layout.Tests --filter FullyQualifiedName~PaginationFixtureRegeneration</code>
/// then review the diff, re-probe <c>spec/excel-verdicts.json</c> for any workbook whose bytes moved,
/// and commit.
/// </para>
/// <para>
/// <b>The golden is written from the workbook just written</b>, through the real FS-01 parse and the
/// engine, so <c>expected.ir.json</c> can never describe a declaration the committed bytes do not
/// carry. It is the canonical IR of FS-08 §6 and holds §12's layer 1 and clip frame per page; the
/// §12 assembly child regenerates it when content layers land, and each README says so.
/// </para>
/// </remarks>
public sealed class PaginationFixtureRegeneration
{
    private const string OptIn = "RENDLIO_WRITE_FIXTURES";

    [Fact]
    public void Rewrites_the_pagination_fixtures_only_when_asked()
    {
        if (!string.Equals(Environment.GetEnvironmentVariable(OptIn), "1", StringComparison.Ordinal))
        {
            foreach (string fixture in PaginationFixtures.All)
            {
                Directory.Exists(RepoPaths.Fixture(fixture)).ShouldBeTrue(fixture);
            }

            return;
        }

        foreach (string fixture in PaginationFixtures.All)
        {
            Directory.CreateDirectory(RepoPaths.Fixture(fixture));
            File.WriteAllBytes(RepoPaths.FixtureFile(fixture, "input.xlsx"), PaginationFixtures.Workbook(fixture));
            File.WriteAllBytes(LayoutEngineRun.GoldenPath(fixture), LayoutEngineRun.Layout(fixture).Canonical);
        }
    }

    /// <summary>The committed bytes are the generator's, byte for byte.</summary>
    [Fact]
    public void The_committed_bytes_are_what_the_generator_produces()
    {
        foreach (string fixture in PaginationFixtures.All)
        {
            string path = RepoPaths.FixtureFile(fixture, "input.xlsx");
            File.Exists(path).ShouldBeTrue(fixture);
            File.ReadAllBytes(path).ShouldBe(PaginationFixtures.Workbook(fixture), fixture);
        }
    }

    /// <summary>Every committed golden is the canonical IR the engine produces from the committed workbook.</summary>
    [Theory]
    [InlineData(PaginationFixtures.TitlesRepeat)]
    [InlineData(PaginationFixtures.ManualBreaks)]
    [InlineData(PaginationFixtures.PaginationBasic)]
    [InlineData(PaginationFixtures.OversizeColumn)]
    [InlineData(PaginationFixtures.PageOrder)]
    [InlineData(PaginationFixtures.Centering)]
    [InlineData(PaginationFixtures.FitToWidth)]
    public void The_committed_golden_is_the_canonical_IR_of_the_committed_workbook(string fixture)
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(fixture);
        byte[] golden = File.ReadAllBytes(LayoutEngineRun.GoldenPath(fixture));

        run.Canonical.ShouldBe(golden, fixture);

        // The golden is its own canonical form and a valid IR 1.0 document (FS-08 §6, §7).
        IrJson.WriteUtf8(IrJson.ReadUtf8(golden)).ShouldBe(golden, fixture);
        IrValidator.Validate(run.Result.Ir).Errors.ShouldBeEmpty(fixture);
    }

    /// <summary>Every fixture directory carries the files <c>gen-features</c> REG004 and REG005 look for.</summary>
    [Fact]
    public void Every_fixture_directory_is_complete()
    {
        foreach (string fixture in PaginationFixtures.All)
        {
            File.Exists(RepoPaths.FixtureFile(fixture, "input.xlsx")).ShouldBeTrue(fixture);
            File.Exists(RepoPaths.FixtureFile(fixture, "README.md")).ShouldBeTrue(fixture);
            File.Exists(RepoPaths.FixtureFile(fixture, "expected.ir.json")).ShouldBeTrue(fixture);
        }
    }

    /// <summary>The declaration and the parse agree on what each workbook holds.</summary>
    [Theory]
    [InlineData(PaginationFixtures.TitlesRepeat)]
    [InlineData(PaginationFixtures.ManualBreaks)]
    [InlineData(PaginationFixtures.PaginationBasic)]
    [InlineData(PaginationFixtures.OversizeColumn)]
    [InlineData(PaginationFixtures.PageOrder)]
    [InlineData(PaginationFixtures.Centering)]
    [InlineData(PaginationFixtures.FitToWidth)]
    public void The_parsed_workbook_is_the_declared_one(string fixture)
    {
        LayoutFixtureRunResult run = LayoutFixtureRun.Read(fixture);
        IReadOnlyList<Sheet> declared = PaginationFixtures.Worksheets(fixture);

        run.ParseReport.Warnings.ShouldBeEmpty(fixture);
        run.Workbook.Sheets.Select(static sheet => sheet.Name).ShouldBe(PaginationFixtures.SheetNames(fixture));
        run.Workbook.DefinedNames.Select(static name => (name.Name, name.LocalSheetId, name.Text))
            .ShouldBe(PaginationFixtures.DefinedNames(fixture).Select(static name => (name.Name, name.LocalSheetId, name.Text)));

        for (int index = 0; index < declared.Count; index++)
        {
            Sheet parsed = run.Workbook.Sheets[index];
            parsed.Columns.Select(static span => (span.Min, span.Max, span.WidthChars, span.Hidden))
                .ShouldBe(declared[index].Columns.Select(static span => (span.Min, span.Max, span.WidthChars, span.Hidden)), fixture);
            parsed.Rows.Select(static row => (row.Index1, row.HeightPt, row.Hidden, row.CustomHeight))
                .ShouldBe(declared[index].Rows.Select(static row => (row.Index1, row.HeightPt, row.Hidden, row.CustomHeight)), fixture);
            parsed.Format.DefaultRowHeightPt.ShouldBe(PaginationFixtures.DefaultRowHeightPt);

            PrintSettings print = parsed.Print.ShouldNotBeNull(fixture);
            print.PageSetup!.PaperSize.ShouldBe(9);
            print.PageSetup.PageOrder.ShouldBe(declared[index].Print!.PageSetup!.PageOrder);

            // FS-03 §5.3's three fit attributes, which live in two different elements: the flag under
            // sheetPr/pageSetUpPr and the targets on pageSetup. A generator that wrote the flag
            // where the targets are would leave the sheet in step 1's branch and every fit assertion
            // below would be measuring a fixed-scale sheet.
            print.FitToPage.ShouldBe(declared[index].Print!.FitToPage, fixture);
            print.PageSetup.FitToWidth.ShouldBe(declared[index].Print!.PageSetup!.FitToWidth, fixture);
            print.PageSetup.FitToHeight.ShouldBe(declared[index].Print!.PageSetup!.FitToHeight, fixture);
            print.RowBreaks.Select(static brk => (brk.Id, brk.Manual == true))
                .ShouldBe(declared[index].Print!.RowBreaks.Select(static brk => (brk.Id, brk.Manual == true)), fixture);
            print.ColumnBreaks.Select(static brk => (brk.Id, brk.Manual == true))
                .ShouldBe(declared[index].Print!.ColumnBreaks.Select(static brk => (brk.Id, brk.Manual == true)), fixture);
            (print.PrintOptions?.HorizontalCentered == true).ShouldBe(declared[index].Print!.PrintOptions?.HorizontalCentered == true);
            (print.PrintOptions?.VerticalCentered == true).ShouldBe(declared[index].Print!.PrintOptions?.VerticalCentered == true);
        }
    }

    [Fact]
    public void Every_declared_address_survives_the_round_trip()
    {
        int seen = 0;
        foreach (string fixture in PaginationFixtures.All)
        {
            foreach (Sheet sheet in PaginationFixtures.Worksheets(fixture))
            {
                foreach (Row row in sheet.Rows)
                {
                    foreach (Cell cell in row.Cells)
                    {
                        TestSheets.Ref(cell.Ref.ToA1()).ShouldBe(cell.Ref, cell.Ref.ToA1());
                        seen++;
                    }
                }
            }
        }

        seen.ShouldBeGreaterThan(30);
    }
}
