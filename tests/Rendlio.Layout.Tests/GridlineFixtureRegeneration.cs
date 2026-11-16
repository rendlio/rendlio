using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The regeneration entry point for <c>spec/fixtures/LAY/gridlines-print</c> and
/// <c>spec/fixtures/LAY/grid-color</c>, and the checks that keep the committed workbooks, the one
/// golden and <see cref="GridlineFixtures"/> in step.
/// </summary>
/// <remarks>
/// <para>
/// It writes nothing unless <c>RENDLIO_WRITE_FIXTURES=1</c> is set — the same switch, and the same
/// reason, as <see cref="BorderFixtureRegeneration"/>: a self-updating oracle proves nothing.
/// <code>RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Layout.Tests --filter FullyQualifiedName~GridlineFixtureRegeneration</code>
/// then review the diff, re-probe <c>spec/excel-verdicts.json</c> for each workbook, and commit.
/// </para>
/// <para>
/// <b>Only <c>gridlines-print</c> carries a golden.</b> <c>grid-color</c> is FS-03 <b>OPEN-5</b>'s
/// discovery vehicle: its ground truth is a measurement of Excel's own print, which no run of this
/// engine can produce, and a golden of it would pin the provisional constant to itself. Its
/// expectation is the README's task and the assertions in
/// <see cref="GridColorFixtureTests"/>.
/// </para>
/// </remarks>
public sealed class GridlineFixtureRegeneration
{
    private const string OptIn = "RENDLIO_WRITE_FIXTURES";

    [Fact]
    public void Rewrites_the_gridline_fixtures_only_when_asked()
    {
        if (!string.Equals(Environment.GetEnvironmentVariable(OptIn), "1", StringComparison.Ordinal))
        {
            foreach (string fixture in GridlineFixtures.All)
            {
                Directory.Exists(RepoPaths.Fixture(fixture)).ShouldBeTrue(fixture);
            }

            return;
        }

        foreach (string fixture in GridlineFixtures.All)
        {
            Directory.CreateDirectory(RepoPaths.Fixture(fixture));
            File.WriteAllBytes(RepoPaths.FixtureFile(fixture, "input.xlsx"), GridlineFixtures.Workbook(fixture));
        }

        File.WriteAllBytes(
            LayoutEngineRun.GoldenPath(GridlineFixtures.GridlinesPrint),
            LayoutEngineRun.Layout(GridlineFixtures.GridlinesPrint).Canonical);
    }

    /// <summary>The committed bytes are the generator's, byte for byte.</summary>
    [Fact]
    public void The_committed_bytes_are_what_the_generator_produces()
    {
        foreach (string fixture in GridlineFixtures.All)
        {
            string path = RepoPaths.FixtureFile(fixture, "input.xlsx");
            File.Exists(path).ShouldBeTrue(fixture);
            File.ReadAllBytes(path).ShouldBe(GridlineFixtures.Workbook(fixture), fixture);
        }
    }

    /// <summary>The committed golden is the canonical IR the engine produces from the committed workbook.</summary>
    [Fact]
    public void The_committed_golden_is_the_canonical_IR_of_the_committed_workbook()
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(GridlineFixtures.GridlinesPrint);
        byte[] golden = File.ReadAllBytes(LayoutEngineRun.GoldenPath(GridlineFixtures.GridlinesPrint));

        run.Canonical.ShouldBe(golden);

        // The golden is its own canonical form and a valid IR 1.0 document (FS-08 §6, §7).
        IrJson.WriteUtf8(IrJson.ReadUtf8(golden)).ShouldBe(golden);
        IrValidator.Validate(run.Result.Ir).Errors.ShouldBeEmpty();
    }

    /// <summary>Every fixture directory carries the files <c>gen-features</c> REG004 and REG005 look for.</summary>
    /// <remarks>
    /// <c>grid-color</c> owes no <c>expected.ir.json</c> — REG005 takes a test reference instead, and
    /// <see cref="GridColorFixtureTests"/> is it.
    /// </remarks>
    [Fact]
    public void Every_fixture_directory_is_complete()
    {
        foreach (string fixture in GridlineFixtures.All)
        {
            File.Exists(RepoPaths.FixtureFile(fixture, "input.xlsx")).ShouldBeTrue(fixture);
            File.Exists(RepoPaths.FixtureFile(fixture, "README.md")).ShouldBeTrue(fixture);
        }

        File.Exists(LayoutEngineRun.GoldenPath(GridlineFixtures.GridlinesPrint)).ShouldBeTrue();
        File.Exists(LayoutEngineRun.GoldenPath(GridlineFixtures.GridColor)).ShouldBeFalse();
    }

    /// <summary>The declaration and the parse agree on what each workbook holds.</summary>
    /// <remarks>
    /// Sheet by sheet and style by style, because the fixture's whole subject is which cells carry a
    /// fill, which carry a border and which sheets state <c>printOptions</c>: a generator that wrote
    /// the wrong <c>fillId</c> into one <c>xf</c>, or the flag onto the wrong sheet, would produce a
    /// golden that agreed with the mistake.
    /// </remarks>
    [Theory]
    [InlineData(GridlineFixtures.GridlinesPrint)]
    [InlineData(GridlineFixtures.GridColor)]
    public void The_parsed_workbook_is_the_declared_one(string fixture)
    {
        LayoutFixtureRunResult run = LayoutFixtureRun.Read(fixture);
        IReadOnlyList<Sheet> declared = GridlineFixtures.Worksheets(fixture);

        run.ParseReport.Warnings.ShouldBeEmpty();
        run.Workbook.Sheets.Select(static sheet => sheet.Name)
            .ShouldBe(GridlineFixtures.SheetNames(fixture));

        run.Styles.Fills.ShouldBe(GridlineFixtures.FillRecords);
        run.Styles.Borders.ShouldBe(GridlineFixtures.BorderRecords);
        run.Styles.CellFormats.Select(static format => (format.FillId, format.BorderId))
            .ShouldBe([(0, 0), (0, 1), (2, 0)]);

        for (int index = 0; index < declared.Count; index++)
        {
            Sheet parsed = run.Workbook.Sheets[index];
            Sheet want = declared[index];

            parsed.Format.DefaultRowHeightPt.ShouldBe(GridlineFixtures.DefaultRowHeightPt);
            parsed.Merges.ShouldBeEmpty();
            parsed.Print!.PageSetup!.PaperSize.ShouldBe(9);
            parsed.Print!.PrintOptions?.Gridlines.ShouldBe(want.Print!.PrintOptions?.Gridlines);
            parsed.Print!.PrintOptions?.Headings.ShouldBe(want.Print!.PrintOptions?.Headings);
            (parsed.Print!.PrintOptions is null).ShouldBe(want.Print!.PrintOptions is null, want.Name);

            parsed.Columns.Select(static span => (span.Min, span.Max, span.Hidden))
                .ShouldBe(want.Columns.Select(static span => (span.Min, span.Max, span.Hidden)), want.Name);
            parsed.Rows.Select(static row => (row.Index1, row.Hidden))
                .ShouldBe(want.Rows.Select(static row => (row.Index1, row.Hidden)), want.Name);

            for (int at = 0; at < want.Rows.Count; at++)
            {
                parsed.Rows[at].Cells.Select(static cell => (cell.Ref, cell.XfIndex))
                    .ShouldBe(want.Rows[at].Cells.Select(static cell => (cell.Ref, cell.XfIndex)), want.Name);
            }
        }
    }
}
