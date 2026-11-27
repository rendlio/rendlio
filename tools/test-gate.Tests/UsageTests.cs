namespace TestGate.Tests;

/// <summary>The command surface <c>build.yml</c> and <c>CONTRIBUTING.md</c> invoke.</summary>
public class UsageTests
{
    [Fact]
    public void No_command_is_a_usage_error_rather_than_a_default_run()
    {
        // A bare `test-gate` must not quietly mean `check`. The two commands differ in whether they
        // rewrite a committed file, and a typo should never be the thing that decides which.
        ToolRun run = TestRepo.RunRaw([]);

        run.ExitCode.ShouldBe(3);
        run.Stderr.ShouldContain("usage: test-gate <check|update|space>");
    }

    [Fact]
    public void Help_goes_to_stdout_and_succeeds()
    {
        ToolRun run = TestRepo.RunRaw(["--help"]);

        run.ExitCode.ShouldBe(0);
        run.Stdout.ShouldContain("usage: test-gate <check|update|space>");
        run.Stderr.ShouldBeEmpty();
    }

    [Fact]
    public void An_unknown_command_is_a_usage_error()
    {
        ToolRun run = TestRepo.RunRaw(["validate"]);

        run.ExitCode.ShouldBe(3);
        run.Stderr.ShouldContain("unknown command 'validate'");
    }

    [Fact]
    public void An_unknown_option_is_a_usage_error()
    {
        ToolRun run = TestRepo.RunRaw(["check", "--strict"]);

        run.ExitCode.ShouldBe(3);
        run.Stderr.ShouldContain("unknown option '--strict'");
    }

    [Fact]
    public void An_option_without_its_value_is_a_usage_error()
    {
        ToolRun run = TestRepo.RunRaw(["check", "--results"]);

        run.ExitCode.ShouldBe(3);
        run.Stderr.ShouldContain("--results requires a value");
    }

    [Theory]
    [InlineData("--results")]
    [InlineData("--repo-root")]
    [InlineData("--min-free-mb")]
    public void An_empty_option_value_is_a_usage_error_not_an_internal_one(string option)
    {
        // An empty value would otherwise reach Path.GetFullPath and come back as a stack trace
        // under exit 4, which in CI reads as "the tool broke" rather than "the invocation is wrong".
        ToolRun run = TestRepo.RunRaw(["check", option, "  "]);

        run.ExitCode.ShouldBe(3);
        run.Stderr.ShouldContain(option + " was given an empty value");
    }

    [Fact]
    public void A_directory_with_no_repo_above_it_is_a_usage_error_naming_the_marker()
    {
        ToolRun run = TestRepo.RunRaw(["check"], currentDirectory: Path.GetTempPath());

        run.ExitCode.ShouldBe(3);
        run.Stderr.ShouldContain("could not locate repo root (no rendlio.sln above");
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("1.5")]
    [InlineData("1gb")]
    [InlineData("1 024")]
    public void A_floor_that_is_not_a_whole_number_of_mebibytes_is_a_usage_error(string value)
    {
        // NumberStyles.None on purpose. A `-1` that parsed would switch the precondition off
        // while reading as a floor, and a `1.5` that parsed under one culture and not another
        // would put the machine back into the verdict by the side door.
        ToolRun run = TestRepo.RunRaw(["check", "--min-free-mb", value]);

        run.ExitCode.ShouldBe(3);
        run.Stderr.ShouldContain("--min-free-mb wants a whole number of mebibytes, not '" + value + "'");
    }

    [Fact]
    public void The_free_space_floor_is_named_in_the_usage_text()
    {
        // The default is a chosen margin, so the one place a reader meets it without opening
        // FreeSpace.cs has to say what it is.
        ToolRun run = TestRepo.RunRaw(["--help"]);

        run.ExitCode.ShouldBe(0);
        run.Stdout.ShouldContain("--min-free-mb defaults to 1024; 0 switches the precondition off.");
    }

    [Fact]
    public void The_results_directory_defaults_to_the_one_CI_writes()
    {
        // build.yml's Test step writes artifacts/test-results and the gate step reads it without
        // repeating the path. If the default moved, the CI step would silently gate on nothing.
        Rendlio.Tools.TestGate.Program.DefaultResultsDirectory.ShouldBe("artifacts/test-results");
    }
}
