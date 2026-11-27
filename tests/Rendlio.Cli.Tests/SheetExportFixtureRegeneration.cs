namespace Rendlio.Cli.Tests;

/// <summary>
/// The regeneration entry point for the four sheet-export fixtures, and the checks that keep the
/// committed bytes and <see cref="SheetExportFixtures"/> in step.
/// </summary>
/// <remarks>
/// <para>
/// It writes nothing unless <c>RENDLIO_WRITE_FIXTURES=1</c> is set, so an ordinary test run can
/// never rewrite a fixture underneath the assertions that read it — a self-updating oracle proves
/// nothing. Same switch, and the same reason, as <c>Rendlio.Layout.Tests.LayoutFixtureRegeneration</c>;
/// one variable rebuilds every generated fixture in the tree.
/// <code>RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Cli.Tests --filter FullyQualifiedName~SheetExportFixtureRegeneration</code>
/// then review the diff, re-probe <c>spec/excel-verdicts.json</c> and commit the bytes.
/// </para>
/// <para>
/// <b>Three of the four are generated and the fourth is a copy.</b> <c>LAY/cli-split-sheets</c> is a
/// byte-for-byte copy of <c>LAY/paper-orientation</c> — the route <c>PNG/cli-pages</c> already takes,
/// and for its reason: a fixture whose subject is a <em>command line</em> over a multi-sheet workbook
/// needs no bytes of its own, and <c>paper-orientation</c> is the multi-sheet fixture in this tree
/// that paginates to one page per sheet. Its <c>spec/excel-verdicts.json</c> row is its own probe of
/// those bytes rather than a transcription of the source's, so the two rows agree on a
/// <c>sha256</c> because the files are identical and not because one was copied into the other.
/// <see cref="The_split_fixture_is_the_byte_for_byte_copy_its_ledger_row_says_it_is"/> is what keeps
/// that true: regenerating either file alone reds a named test rather than leaving two ledger rows
/// describing one hash neither file has.
/// </para>
/// </remarks>
public sealed class SheetExportFixtureRegeneration
{
    /// <summary>FS-10 §2's <c>--split-sheets</c> over a workbook that paginates to several sheets.</summary>
    internal const string SplitSheets = "LAY/cli-split-sheets";

    /// <summary>The fixture <see cref="SplitSheets"/> copies its bytes from.</summary>
    internal const string SplitSheetsSource = "LAY/paper-orientation";

    private const string OptIn = "RENDLIO_WRITE_FIXTURES";

    /// <summary>Every sheet-export fixture, generated and copied alike.</summary>
    internal static IReadOnlyList<string> All => [.. SheetExportFixtures.All, SplitSheets];

    [Fact]
    public void Rewrites_the_sheet_export_fixtures_only_when_asked()
    {
        if (!string.Equals(Environment.GetEnvironmentVariable(OptIn), "1", StringComparison.Ordinal))
        {
            foreach (string fixture in All)
            {
                Directory.Exists(Fixture(fixture)).ShouldBeTrue(fixture);
            }

            return;
        }

        foreach (string fixture in SheetExportFixtures.All)
        {
            Directory.CreateDirectory(Fixture(fixture));
            File.WriteAllBytes(FixtureFile(fixture, "input.xlsx"), SheetExportFixtures.Build(fixture));
        }

        Directory.CreateDirectory(Fixture(SplitSheets));
        File.Copy(
            FixtureFile(SplitSheetsSource, "input.xlsx"),
            FixtureFile(SplitSheets, "input.xlsx"),
            overwrite: true);
    }

    /// <summary>The committed bytes are the generator's, byte for byte.</summary>
    /// <remarks>
    /// Without this the generator is a comment: the sheets these fixtures are asserted against are
    /// declared in <see cref="SheetExportFixtures"/> and the workbook is written from them, so a
    /// change to a declaration that nobody regenerated would leave the committed package describing
    /// a different fixture with every test still green. It is also what makes the
    /// <c>spec/excel-verdicts.json</c> hash-pin reachable from here — that ledger says what desktop
    /// Excel does with these exact bytes, and only these.
    /// </remarks>
    [Fact]
    public void The_committed_bytes_are_what_the_generator_produces()
    {
        foreach (string fixture in SheetExportFixtures.All)
        {
            string path = FixtureFile(fixture, "input.xlsx");
            File.Exists(path).ShouldBeTrue(fixture);
            File.ReadAllBytes(path).ShouldBe(SheetExportFixtures.Build(fixture), fixture);
        }
    }

    /// <summary>
    /// <c>LAY/cli-split-sheets</c>' workbook is the copy its README says it is.
    /// </summary>
    /// <remarks>
    /// The two files have a <c>spec/excel-verdicts.json</c> row each and those rows carry the same
    /// <c>sha256</c>, which is true only while the files are identical — regenerate one alone and
    /// both rows go on describing a hash neither file has. The same pin
    /// <c>CliPagesFixtureTests</c> carries for its own copy of <c>LAY/paper-orientation</c>.
    /// </remarks>
    [Fact]
    public void The_split_fixture_is_the_byte_for_byte_copy_its_ledger_row_says_it_is()
    {
        byte[] copy = File.ReadAllBytes(FixtureFile(SplitSheets, "input.xlsx"));
        byte[] source = File.ReadAllBytes(FixtureFile(SplitSheetsSource, "input.xlsx"));

        copy.ShouldBe(
            source,
            $"{SplitSheets}/input.xlsx is a byte-for-byte copy of {SplitSheetsSource}/input.xlsx, "
            + "which is why their two spec/excel-verdicts.json rows carry one sha256. Regenerating "
            + "either one alone leaves both rows describing a hash neither file has.");
    }

    /// <summary>Every fixture directory carries the two files <c>gen-features</c> REG004 requires.</summary>
    [Fact]
    public void Every_fixture_directory_is_complete()
    {
        foreach (string fixture in All)
        {
            File.Exists(FixtureFile(fixture, "input.xlsx")).ShouldBeTrue(fixture);
            File.Exists(FixtureFile(fixture, "README.md")).ShouldBeTrue(fixture);
        }
    }

    /// <summary>
    /// The generated workbooks declare what the fixtures they are for are about.
    /// </summary>
    /// <remarks>
    /// The self-check every census in this repo owes: each of these three fixtures turns on one
    /// construct its workbook has to state, and a generator edit that dropped it would leave the
    /// behavioural tests asserting against a workbook that cannot exercise them — a hidden sheet
    /// that is not hidden would make "a named hidden sheet prints" true of an ordinary sheet.
    /// </remarks>
    [Fact]
    public void The_generated_workbooks_state_the_constructs_their_fixtures_turn_on()
    {
        SheetExportFixtures.HiddenSheets
            .Where(static sheet => sheet.State is not null)
            .Select(static sheet => sheet.State)
            .ShouldBe(["hidden", "veryHidden"]);

        SheetExportFixtures.HiddenSheets.ShouldAllBe(static sheet => sheet.Rows > 0);

        SheetExportFixtures.ActiveTab.ShouldNotBe(
            0,
            "@activeTab=0 is the schema's own default, so the flag would be indistinguishable from "
            + "'print the first sheet'.");

        SheetExportFixtures.ActiveTab.ShouldBeLessThan(SheetExportFixtures.ActiveSheets.Count - 1);

        SheetExportFixtures.RangeSheets
            .Count(static sheet => sheet.PrintArea is not null)
            .ShouldBe(1);
    }

    /// <summary>The directory of a fixture, as <c>AREA/name</c>.</summary>
    internal static string Fixture(string fixture) => Path.Combine(
        CliTestPaths.Root,
        "spec",
        "fixtures",
        fixture.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>A file inside a fixture's directory.</summary>
    internal static string FixtureFile(string fixture, string name) =>
        Path.Combine(Fixture(fixture), name);
}
