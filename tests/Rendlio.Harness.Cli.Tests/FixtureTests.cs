namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// FS-13's §Fixtures row 11 — <c>harness-meta-invalid</c>: a broken sidecar, <c>HRN005</c>, run
/// fails.
/// </summary>
/// <remarks>
/// The temp trees in <see cref="ValidateTests"/> cover each rule in isolation. What no temp tree can
/// pin is that the <em>committed</em> tree holds a case the gate actually fails on — a validator that
/// stopped reporting would leave every negative temp-tree assertion passing on a corpus it never
/// built. So this suite drives the fixture exactly as an operator would.
/// </remarks>
public sealed class FixtureTests
{
    /// <summary>The fixture directory, which is itself the corpus root (FS-13 §1.2 tier shape).</summary>
    private const string Fixture = "spec/fixtures/HARNESS/harness-meta-invalid";

    [Fact]
    public void The_fixture_is_committed_in_the_shape_the_readme_documents()
    {
        // Self-check for everything below: a moved or renamed fixture would otherwise make the run
        // fail as "no corpus", which is also a non-zero exit and would read as the fixture working.
        Directory.Exists(Absolute(Fixture)).ShouldBeTrue(Fixture);
        File.Exists(Absolute(Fixture + "/README.md")).ShouldBeTrue();
        File.Exists(Absolute(Fixture + "/public/PUB-0001/meta.yaml")).ShouldBeTrue();
    }

    [Fact]
    public void The_fixture_commits_no_workbook_so_it_needs_no_excel_verdict_row()
    {
        // Every committed workbook under spec/ carries a spec/excel-verdicts.json row declaring what
        // desktop Excel does with it (DEVELOPMENT §2.2). There is no honest verdict to declare for
        // bytes that exist only to be ignored, and validate never reaches them: the sidecar fails to
        // parse and the entry is excluded before rule 2 runs.
        string[] workbooks =
        [
            .. Directory
                .EnumerateFiles(Absolute(Fixture), "*.xls*", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(TestCorpus.RepoRoot, path)),
        ];

        workbooks.ShouldBeEmpty();
    }

    [Fact]
    public void Validate_fails_the_run_with_one_hrn005()
    {
        ToolRun run = TestCorpus.Run(
            "validate",
            "--corpus",
            Absolute(Fixture),
            "--repo-root",
            TestCorpus.RepoRoot);

        // 1, not 2: the corpus was read and it said no. That distinction is the whole of FS-13 §4.2.
        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Stdout.ShouldBeEmpty("a failing gate must not also write a verdict");

        run.Codes.ShouldBe(["HRN005"]);
        run.Stderr.ShouldContain("public/PUB-0001");

        // The YAML scanner's own words, so whoever reads the log can fix the file rather than guess.
        run.StderrLines.ShouldHaveSingleItem();
        run.StderrLines[0].ShouldContain("line ");
    }

    [Fact]
    public void No_hrn006_is_reported_for_a_document_that_never_parsed()
    {
        // The fixture's unreachable text names a real feature tag, but reporting on any of it would
        // mean the reader trusted a document the scanner never finished. §1.3 excludes the entry.
        ToolRun run = TestCorpus.Run(
            "validate",
            "--corpus",
            Absolute(Fixture),
            "--repo-root",
            TestCorpus.RepoRoot);

        run.Stderr.ShouldNotContain("HRN006");
    }

    private static string Absolute(string relativePath) =>
        Path.Combine(TestCorpus.RepoRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));
}
