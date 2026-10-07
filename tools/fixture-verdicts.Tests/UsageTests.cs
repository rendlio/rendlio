namespace FixtureVerdicts.Tests;

/// <summary>
/// The command line. Exit 3 is reserved for "you typed something wrong", so a usage error can never
/// be mistaken for a clean gate — which matters most for the two probe-only options, since a CI
/// script that silently accepted them would look like it was checking Excel and never be.
/// </summary>
public sealed class UsageTests
{
    [Fact]
    public void No_verb_means_check()
    {
        using var repo = TestRepo.Clean();

        repo.Run().Stdout.ShouldContain("ledger clean");
    }

    [Fact]
    public void An_unknown_verb_is_rejected()
    {
        ToolRun run = TestRepo.RunRaw(["refresh"]);

        run.ExitCode.ShouldBe(3);
        run.Stderr.ShouldBe("usage: unknown verb 'refresh' (expected check or probe)\n");
    }

    [Fact]
    public void A_second_verb_is_rejected()
    {
        TestRepo.RunRaw(["check", "probe"]).ExitCode.ShouldBe(3);
    }

    [Theory]
    [InlineData("--repo-root")]
    [InlineData("--path")]
    public void An_option_missing_its_value_is_rejected(string option)
    {
        ToolRun run = TestRepo.RunRaw(["probe", option]);

        run.ExitCode.ShouldBe(3);
        run.Stderr.ShouldBe($"usage: {option} requires a value\n");
    }

    [Theory]
    [InlineData("--include-unsafe")]
    [InlineData("--path")]
    public void A_probe_only_option_is_refused_on_check_rather_than_ignored(string option)
    {
        // Ignoring it would be the dangerous choice: `check --include-unsafe` in a CI script would
        // read as "we verify hostile fixtures against Excel here", and check never opens anything.
        string[] args = option == "--path" ? ["check", option, TestRepo.DefaultWorkbook] : ["check", option];

        ToolRun run = TestRepo.RunRaw(args);

        run.ExitCode.ShouldBe(3);
        run.Stderr.ShouldBe($"usage: {option} applies to the probe verb only\n");
    }

    [Fact]
    public void A_missing_repo_root_is_a_usage_error_naming_the_ledger()
    {
        ToolRun run = TestRepo.RunRaw(["check", "--repo-root", Path.Combine(Path.GetTempPath(), "no-such-repo")]);

        run.ExitCode.ShouldBe(3);
        run.Stderr.ShouldContain("no spec/excel-verdicts.json above");
        run.Stderr.ShouldContain("pass --repo-root");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void A_repo_root_that_is_not_a_path_at_all_is_a_usage_error_and_not_a_stack_trace(string root)
    {
        // Path.GetFullPath throws on these, and the exit-4 catch-all would answer with a stack trace
        // carrying the absolute worktree path — the machine and user name README §5 promises this
        // tool never emits.
        ToolRun run = TestRepo.RunRaw(["check", "--repo-root", root]);

        run.ExitCode.ShouldBe(3);
        run.Findings.ShouldHaveSingleItem().ShouldBe(
            $"usage: could not locate repo root (no spec/excel-verdicts.json above '{root}') — pass --repo-root");
        run.Stderr.ShouldNotContain("Exception");
    }

    [Fact]
    public void The_repo_root_is_found_by_walking_up_from_the_current_directory()
    {
        using var repo = TestRepo.Clean();
        string deep = repo.Absolute("spec/fixtures/PARSE/thing");

        ToolRun run = TestRepo.RunRaw(["check"], currentDirectory: deep);

        run.ExitCode.ShouldBe(0);
        run.Stdout.ShouldContain("ledger clean");
    }

    [Fact]
    public void Probe_refuses_a_path_that_is_not_a_committed_workbook()
    {
        // Asserted through the path filter rather than through Excel: the check runs before any COM
        // call, so it is reachable on a machine with no Office at all.
        using var repo = TestRepo.Clean();

        ToolRun run = repo.Run("probe", "--path", "spec/fixtures/PARSE/nope/input.xlsx");

        run.ExitCode.ShouldBe(3);
        run.Stderr.ShouldContain("is not a committed workbook under spec/");
    }
}
