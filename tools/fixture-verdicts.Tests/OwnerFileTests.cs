using Rendlio.Tools.FixtureVerdicts;

namespace FixtureVerdicts.Tests;

/// <summary>
/// The one carve-out in the census: Office's <c>~$…</c> owner file. <c>spec/fixtures/README.md</c>
/// tells a developer to open a SEC fixture in Excel and see the repair prompt for themselves — which
/// is how this work item started — and for as long as that file is open, Office keeps an owner file
/// beside it. The name carries a workbook extension and <c>Directory.EnumerateFiles</c> returns it
/// (it is hidden, not excluded), so without the carve-out the gate would demand a ledger row for a
/// file that is not committed, is not the developer's to declare, and will not exist tomorrow.
/// </summary>
/// <remarks>
/// Nothing covered the carve-out before this class, in either direction, so a simplification of the
/// walk's <c>Where</c> clause would have passed the whole suite and then failed on the desk of the
/// next developer who did what the taxonomy told them to.
/// </remarks>
public sealed class OwnerFileTests
{
    /// <summary>What Office actually drops beside <c>input.xlsx</c>.</summary>
    private const string OwnerFile = "spec/fixtures/PARSE/thing/~$input.xlsx";

    [Fact]
    public void A_fixture_open_in_excel_does_not_red_the_gate()
    {
        using var repo = TestRepo.Clean();
        repo.Write(OwnerFile, "owner");

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(0, run.Stderr);
        run.Codes.ShouldBeEmpty();
        run.Stdout.ShouldContain("ledger clean");
    }

    [Fact]
    public void An_owner_file_is_kept_out_of_the_census_entirely()
    {
        using var repo = TestRepo.Clean();
        repo.Write(OwnerFile, "owner");

        // Also the shape left behind when Excel or the machine dies with a fixture open: an owner
        // file whose workbook is not even beside it any more.
        repo.Write("spec/fixtures/SEC/duplicate-part/~$input.xlsx", "orphaned owner");

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(0, run.Stderr);

        // Anchored on the separator rather than the bare digit, for the reason
        // GateFailureTests.A_non_workbook_under_spec_is_ignored records.
        run.Stdout.ShouldContain("— 1 committed workbooks under spec/");
    }

    [Fact]
    public void An_owner_file_cannot_be_smuggled_into_the_ledger()
    {
        // The carve-out cuts both ways. Because the walk never sees an owner file, a row claiming one
        // pins bytes the gate cannot check — so it has to be reported, not quietly believed.
        using var repo = TestRepo.Create();
        string sha = repo.WriteWorkbook(OwnerFile, "owner");
        repo.WriteLedger(TestRepo.Row(OwnerFile, sha));

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(1);
        run.Codes.ShouldBe(["XLV031"]);
        run.Stderr.ShouldContain(OwnerFile);
    }

    [Fact]
    public void The_carve_out_is_the_file_name_and_not_the_path()
    {
        // Guards the predicate's precision rather than a tree anybody will author: a
        // Contains("~$") over the whole path would skip every workbook under such a directory, and a
        // silently skipped workbook is the one failure this gate cannot report on itself.
        using var repo = TestRepo.Create();
        repo.WriteWorkbook("spec/fixtures/PARSE/~$held/input.xlsx", "workbook-under-an-odd-directory");

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(1);
        run.Codes.ShouldBe(["XLV030"]);
        run.Stderr.ShouldContain("spec/fixtures/PARSE/~$held/input.xlsx");
    }

    [Fact]
    public void Gitignore_still_excludes_the_owner_file_in_the_real_repo()
    {
        // The second half of the carve-out's safety argument, and the load-bearing half: the census
        // SKIPS ~$…, so a COMMITTED owner file would be a workbook the gate never asks about at all.
        // .gitignore is what makes that unreachable, which is why it is asserted rather than assumed.
        string gitignore = File.ReadAllText(RepoLocator.Absolute(RepoRoot.Path, ".gitignore"));

        gitignore.ShouldContain("~$*");
        WorkbookCensus.IsOfficeOwnerFile(OwnerFile).ShouldBeTrue();
        WorkbookCensus.IsOfficeOwnerFile("spec/fixtures/PARSE/thing/input.xlsx").ShouldBeFalse();
    }
}
