using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The regeneration entry point for <c>spec/fixtures/LAY/*</c>, and the checks that keep the
/// committed bytes and <see cref="LayoutFixtures"/> in step.
/// </summary>
/// <remarks>
/// It writes nothing unless <c>RENDLIO_WRITE_FIXTURES=1</c> is set, so an ordinary test run can
/// never rewrite a fixture underneath the assertions that read it — a self-updating oracle proves
/// nothing. Same switch, and the same reason, as <c>Rendlio.Text.Tests.TextFixtureRegeneration</c>
/// and <c>Rendlio.Ooxml.Tests.FixtureRegeneration</c>; one variable rebuilds every generated
/// fixture in the tree.
/// <code>RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Layout.Tests --filter FullyQualifiedName~LayoutFixtureRegeneration</code>
/// then review the diff, re-probe <c>spec/excel-verdicts.json</c> and commit the bytes.
/// </remarks>
public sealed class LayoutFixtureRegeneration
{
    private const string OptIn = "RENDLIO_WRITE_FIXTURES";

    [Fact]
    public void Rewrites_the_LAY_fixtures_only_when_asked()
    {
        if (!string.Equals(Environment.GetEnvironmentVariable(OptIn), "1", StringComparison.Ordinal))
        {
            foreach (string fixture in LayoutFixtures.All)
            {
                Directory.Exists(RepoPaths.Fixture(fixture)).ShouldBeTrue(fixture);
            }

            return;
        }

        foreach (string fixture in LayoutFixtures.All)
        {
            Directory.CreateDirectory(RepoPaths.Fixture(fixture));
            File.WriteAllBytes(RepoPaths.FixtureFile(fixture, "input.xlsx"), LayoutFixtures.Workbook(fixture));
        }
    }

    /// <summary>The committed bytes are the generator's, byte for byte.</summary>
    /// <remarks>
    /// Without this the generator is a comment: the model these fixtures are asserted against is
    /// declared in <see cref="LayoutFixtures"/> and the workbook is written from it, so a change to
    /// the declaration that nobody regenerated would leave the committed package describing a
    /// different fixture with every test still green. It is also what makes the
    /// <c>spec/excel-verdicts.json</c> hash-pin reachable from here — that ledger says what desktop
    /// Excel does with these exact bytes, and only these.
    /// </remarks>
    [Fact]
    public void The_committed_bytes_are_what_the_generator_produces()
    {
        foreach (string fixture in LayoutFixtures.All)
        {
            string path = RepoPaths.FixtureFile(fixture, "input.xlsx");
            File.Exists(path).ShouldBeTrue(fixture);
            File.ReadAllBytes(path).ShouldBe(LayoutFixtures.Workbook(fixture), fixture);
        }
    }

    /// <summary>Every fixture directory carries the two files <c>gen-features</c> REG004 requires.</summary>
    [Fact]
    public void Every_fixture_directory_is_complete()
    {
        foreach (string fixture in LayoutFixtures.All)
        {
            File.Exists(RepoPaths.FixtureFile(fixture, "input.xlsx")).ShouldBeTrue(fixture);
            File.Exists(RepoPaths.FixtureFile(fixture, "README.md")).ShouldBeTrue(fixture);
        }
    }

    /// <summary>
    /// Every address the fixtures are written in round-trips through
    /// <see cref="TestSheets.Ref"/> and <see cref="CellRef.ToA1"/>.
    /// </summary>
    /// <remarks>
    /// The fixtures read as A1 references and are asserted as row/column numbers, and the ten lines
    /// of bijective base-26 between the two are hand-written. A cell that silently landed one
    /// column over would move the expected rectangle with it, and every assertion would agree.
    /// </remarks>
    [Fact]
    public void Every_declared_address_survives_the_round_trip()
    {
        List<string> seen = [];
        foreach (string fixture in LayoutFixtures.All)
        {
            foreach (Sheet sheet in LayoutFixtures.Worksheets(fixture))
            {
                foreach (Row row in sheet.Rows)
                {
                    foreach (Cell cell in row.Cells)
                    {
                        string a1 = cell.Ref.ToA1();
                        TestSheets.Ref(a1).ShouldBe(cell.Ref, a1);
                        seen.Add(a1);
                    }
                }
            }
        }

        // The sweep is only worth having if it swept something, and a fixture whose cells all
        // vanished would otherwise pass it in silence. Forty-two: the twenty the three §4
        // workbooks carry, plus LAY/print-area-whole-column's eight, plus LAY/drawing-extent's two
        // and LAY/drawing-frame-pages' four per sheet — those last two state their own edges in
        // anchors rather than in cells, which is the point of them, and the eight cells the page
        // fixture does carry are one label and the three numbers its chart parts cache — plus
        // LAY/hidden-row-extent's four, one per hidden row (RE-1455) — plus LAY/chartsheet-page's
        // eight, the data worksheet its chartsheet's chart quotes; the chartsheet itself has none
        // (RE-1941).
        seen.Count.ShouldBe(50);
        seen.ShouldContain("K3");
        seen.ShouldContain("E6");
        seen.ShouldContain("C4");

        // The two-digit row of LAY/print-area-whole-column: bijective base-26 is the half the
        // round-trip exercises on a column letter, and a row number past nine is the other half.
        seen.ShouldContain("B43");
    }
}
