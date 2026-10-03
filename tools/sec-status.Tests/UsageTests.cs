namespace SecStatus.Tests;

/// <summary>
/// The command surface `.github/workflows/security-status.yml` invokes, plus the one design
/// decision worth pinning: <c>--now</c> is required, because this tool reads no clock.
/// </summary>
public class UsageTests
{
    [Fact]
    public void Now_is_required()
    {
        // Not defaulted to UtcNow. A default would make the artifact depend on when it was
        // produced rather than on what the caller asked about, and would put an ambient clock
        // in a repo whose determinism rules exist to keep them out.
        using var repo = TestRepo.Create();

        ToolRun run = repo.Run();

        run.ExitCode.ShouldBe(3);
        run.Stderr.ShouldContain("--now <ISO-8601 instant> is required");
    }

    [Fact]
    public void An_uninterpretable_now_is_a_usage_error_naming_the_value()
    {
        using var repo = TestRepo.Create();

        ToolRun run = repo.Run("--now", "friday");

        run.ExitCode.ShouldBe(3);
        run.Stderr.ShouldContain("--now 'friday' is not an ISO-8601 instant");
    }

    [Fact]
    public void An_unknown_option_is_a_usage_error()
    {
        using var repo = TestRepo.Create();

        ToolRun run = repo.Run("--since", "2026-08-01");

        run.ExitCode.ShouldBe(3);
        run.Stderr.ShouldContain("unknown option '--since'");
    }

    [Fact]
    public void An_option_without_its_value_is_a_usage_error()
    {
        ToolRun run = TestRepo.RunRaw(["--now"]);

        run.ExitCode.ShouldBe(3);
        run.Stderr.ShouldContain("--now requires a value");
    }

    [Theory]
    [InlineData("--out")]
    [InlineData("--repo-root")]
    [InlineData("--now")]
    public void An_empty_option_value_is_a_usage_error_not_an_internal_one(string option)
    {
        // `--out ""` used to reach Path.GetFullPath and come back as an ArgumentException under
        // exit 4 with a stack trace, contradicting the exit table in the tool README. Exit 4 in CI
        // reads as "the tool broke"; this is "the invocation is wrong", which is 3.
        ToolRun run = TestRepo.RunRaw(["--now", "2026-08-21T00:00:00Z", option, string.Empty]);

        run.ExitCode.ShouldBe(3, run.Stderr);
        run.Stderr.ShouldContain(option + " was given an empty value");
    }

    [Fact]
    public void An_unlocatable_repo_root_is_a_usage_error()
    {
        ToolRun run = TestRepo.RunRaw(["--now", "2026-08-21T00:00:00Z"], Path.GetTempPath());

        run.ExitCode.ShouldBe(3);
        run.Stderr.ShouldContain("could not locate repo root");
    }

    [Fact]
    public void Help_explains_the_invocation()
    {
        ToolRun run = TestRepo.RunRaw(["--help"]);

        run.ExitCode.ShouldBe(0);
        run.Stdout.ShouldContain("--now <ISO-8601 instant>");
        run.Stderr.ShouldBeEmpty();
    }

    [Fact]
    public void Out_writes_the_document_with_LF_endings_and_a_trailing_newline()
    {
        // The artifact is read by machines and diffed by people. CRLF from a Windows run would
        // make two identical statuses look different, which is the one thing it exists not to do.
        using var repo = TestRepo.Create();
        string outPath = Path.Combine(repo.Root, "artifacts", "security-status.json");

        ToolRun run = repo.Run("--now", "2026-08-21T00:00:00Z", "--out", outPath);
        string written = File.ReadAllText(outPath);

        run.ExitCode.ShouldBe(0, run.Stderr);
        written.ShouldNotContain("\r");
        written.ShouldEndWith("}\n");
        File.ReadAllBytes(outPath)[..3].ShouldNotBe(new byte[] { 0xEF, 0xBB, 0xBF }, "no BOM");
    }

    [Fact]
    public void Out_also_prints_a_one_line_summary_for_the_CI_log()
    {
        using var repo = TestRepo.Create();
        string outPath = Path.Combine(repo.Root, "artifacts", "security-status.json");

        ToolRun run = repo.Run("--now", "2026-08-21T00:00:00Z", "--out", outPath);

        run.Stdout.ShouldContain("SEC fixtures 1/2 covered");
        run.Stdout.ShouldContain("open fuzz crashes 0");
        run.Stdout.ShouldContain("release clear");
    }

    [Fact]
    public void The_summary_says_BLOCKED_when_a_crash_is_open()
    {
        using var repo = TestRepo.Create();
        repo.WriteLedger(
            """
            [{ "id": "zip-eocd-overflow", "target": "OoxmlPackage", "state": "open",
               "discoveredUtc": "2026-08-20T00:00:00Z", "summary": "central directory offset past EOF" }]
            """);
        string outPath = Path.Combine(repo.Root, "artifacts", "security-status.json");

        ToolRun run = repo.Run("--now", "2026-08-21T09:30:00Z", "--out", outPath);

        run.Stdout.ShouldContain("open fuzz crashes 1 (oldest 33 h)");
        run.Stdout.ShouldContain("release BLOCKED");

        // Still exit 0: a tracked, filed crash is a status, not a tool failure. Exiting non-zero
        // here would make the weekly job red for doing its job, and the signal would be ignored.
        run.ExitCode.ShouldBe(0);
    }
}
