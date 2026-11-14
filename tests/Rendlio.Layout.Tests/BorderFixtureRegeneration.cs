using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The regeneration entry point for <c>spec/fixtures/LAY/border-conflict</c>, and the checks that
/// keep the committed workbook, its golden and <see cref="BorderFixtures"/> in step.
/// </summary>
/// <remarks>
/// <para>
/// It writes nothing unless <c>RENDLIO_WRITE_FIXTURES=1</c> is set — the same switch, and the same
/// reason, as <see cref="PaginationFixtureRegeneration"/>: a self-updating oracle proves nothing.
/// <code>RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Layout.Tests --filter FullyQualifiedName~BorderFixtureRegeneration</code>
/// then review the diff, re-probe <c>spec/excel-verdicts.json</c> for the workbook, and commit.
/// </para>
/// <para>
/// <b>The golden is written from the workbook just written</b>, through the real FS-01 parse and the
/// engine, so <c>expected.ir.json</c> can never describe a declaration the committed bytes do not
/// carry.
/// </para>
/// </remarks>
public sealed class BorderFixtureRegeneration
{
    private const string OptIn = "RENDLIO_WRITE_FIXTURES";

    [Fact]
    public void Rewrites_the_border_fixtures_only_when_asked()
    {
        if (!string.Equals(Environment.GetEnvironmentVariable(OptIn), "1", StringComparison.Ordinal))
        {
            foreach (string fixture in BorderFixtures.All)
            {
                Directory.Exists(RepoPaths.Fixture(fixture)).ShouldBeTrue(fixture);
            }

            return;
        }

        foreach (string fixture in BorderFixtures.All)
        {
            Directory.CreateDirectory(RepoPaths.Fixture(fixture));
            File.WriteAllBytes(RepoPaths.FixtureFile(fixture, "input.xlsx"), BorderFixtures.Workbook(fixture));
            File.WriteAllBytes(LayoutEngineRun.GoldenPath(fixture), LayoutEngineRun.Layout(fixture).Canonical);
        }
    }

    /// <summary>The committed bytes are the generator's, byte for byte.</summary>
    [Fact]
    public void The_committed_bytes_are_what_the_generator_produces()
    {
        foreach (string fixture in BorderFixtures.All)
        {
            string path = RepoPaths.FixtureFile(fixture, "input.xlsx");
            File.Exists(path).ShouldBeTrue(fixture);
            File.ReadAllBytes(path).ShouldBe(BorderFixtures.Workbook(fixture), fixture);
        }
    }

    /// <summary>The committed golden is the canonical IR the engine produces from the committed workbook.</summary>
    [Fact]
    public void The_committed_golden_is_the_canonical_IR_of_the_committed_workbook()
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(BorderFixtures.BorderConflict);
        byte[] golden = File.ReadAllBytes(LayoutEngineRun.GoldenPath(BorderFixtures.BorderConflict));

        run.Canonical.ShouldBe(golden);

        // The golden is its own canonical form and a valid IR 1.0 document (FS-08 §6, §7).
        IrJson.WriteUtf8(IrJson.ReadUtf8(golden)).ShouldBe(golden);
        IrValidator.Validate(run.Result.Ir).Errors.ShouldBeEmpty();
    }

    /// <summary>Every fixture directory carries the files <c>gen-features</c> REG004 and REG005 look for.</summary>
    [Fact]
    public void Every_fixture_directory_is_complete()
    {
        foreach (string fixture in BorderFixtures.All)
        {
            File.Exists(RepoPaths.FixtureFile(fixture, "input.xlsx")).ShouldBeTrue(fixture);
            File.Exists(RepoPaths.FixtureFile(fixture, "README.md")).ShouldBeTrue(fixture);
            File.Exists(RepoPaths.FixtureFile(fixture, "expected.ir.json")).ShouldBeTrue(fixture);
        }
    }

    /// <summary>The declaration and the parse agree on what the workbook holds.</summary>
    /// <remarks>
    /// Cell by cell and border by border, because the whole fixture <em>is</em> a style table: a
    /// generator that wrote the wrong <c>borderId</c> into one <c>xf</c>, or the two sides of one
    /// record the wrong way round, would produce a golden that agreed with the mistake.
    /// </remarks>
    [Fact]
    public void The_parsed_workbook_is_the_declared_one()
    {
        LayoutFixtureRunResult run = LayoutFixtureRun.Read(BorderFixtures.BorderConflict);
        Sheet declared = BorderFixtures.Worksheets(BorderFixtures.BorderConflict).ShouldHaveSingleItem();

        run.ParseReport.Warnings.ShouldBeEmpty();
        run.Workbook.Sheets.Select(static sheet => sheet.Name)
            .ShouldBe(BorderFixtures.SheetNames(BorderFixtures.BorderConflict));

        Sheet parsed = run.Workbook.Sheets.ShouldHaveSingleItem();
        parsed.Format.DefaultRowHeightPt.ShouldBe(BorderFixtures.DefaultRowHeightPt);
        parsed.Columns.ShouldBeEmpty();
        parsed.Merges.ShouldBeEmpty();
        parsed.Print!.PageSetup!.PaperSize.ShouldBe(9);

        parsed.Rows.Select(static row => row.Index1).ShouldBe(declared.Rows.Select(static row => row.Index1));
        for (int index = 0; index < declared.Rows.Count; index++)
        {
            parsed.Rows[index].Cells.Select(static cell => (cell.Ref, cell.XfIndex))
                .ShouldBe(declared.Rows[index].Cells.Select(static cell => (cell.Ref, cell.XfIndex)));
        }

        run.Styles.Borders.ShouldBe(BorderFixtures.BorderRecords);
        run.Styles.CellFormats.Select(static format => format.BorderId)
            .ShouldBe(Enumerable.Range(0, BorderFixtures.BorderRecords.Count));
    }

    /// <summary>
    /// The grid's own arithmetic: fourteen rows, fifteen columns, and every ordered pair of the
    /// fourteen styles on exactly one interior vertical boundary.
    /// </summary>
    /// <remarks>
    /// The claim FS-03's fixture table makes ("14×14 conflict grid") stated as a test, because a
    /// generator that lost a row or shifted a column would still produce a plausible golden.
    /// </remarks>
    [Fact]
    public void Every_ordered_pair_of_the_fourteen_styles_meets_on_exactly_one_boundary()
    {
        IReadOnlyList<BorderRecord> borders = BorderFixtures.BorderRecords;
        HashSet<(BorderStyle Left, BorderStyle Right)> seen = [];

        BorderFixtures.RowStyles.Count.ShouldBe(BorderFixtures.Rows);
        BorderFixtures.Columns.ShouldBe(BorderFixtures.Rows + 1);

        for (int row = 1; row <= BorderFixtures.Rows; row++)
        {
            for (int boundary = 1; boundary < BorderFixtures.Columns; boundary++)
            {
                BorderRecord left = borders[BorderFixtures.StyleIndex(row, boundary)];
                BorderRecord right = borders[BorderFixtures.StyleIndex(row, boundary + 1)];

                left.Right.Style.ShouldBe(BorderFixtures.Style(BorderFixtures.RowStyles[row - 1]));
                right.Left.Style.ShouldBe(BorderFixtures.Style(BorderFixtures.RowStyles[boundary - 1]));
                seen.Add((left.Right.Style, right.Left.Style)).ShouldBeTrue(
                    $"({left.Right.Style}, {right.Left.Style}) meets on more than one boundary");
            }
        }

        seen.Count.ShouldBe(BorderFixtures.Rows * BorderFixtures.Rows);
    }
}
