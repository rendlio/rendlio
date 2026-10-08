using Rendlio.Tools.GenCultures;

namespace GenCultures.Tests;

/// <summary>
/// The command line, and one end-to-end <c>generate</c> against a temp repo root — the invocation
/// a maintainer actually types, exercised without writing into <c>src/</c>.
/// </summary>
public sealed class ProgramTests
{
    [Fact]
    public void Generate_writes_the_snapshot_and_reports_what_it_wrote()
    {
        string root = ToolHarness.CreateTempRepo();
        try
        {
            ToolRun first = ToolHarness.Run(root);

            first.ExitCode.ShouldBe(0, first.Stderr);
            first.Stderr.ShouldBeEmpty();
            first.Stdout.ShouldStartWith($"gen-cultures: wrote {CultureDataFileGenerator.RelativePath} (26 cultures, ICU ");

            string written = ToolHarness.ReadRaw(
                Path.Combine(root, CultureDataFileGenerator.RelativePath.Replace('/', Path.DirectorySeparatorChar)));
            written.ShouldContain("internal static class CultureData");
            foreach (CultureTarget target in CultureTargets.All)
            {
                written.ShouldContain($"Bcp47: \"{target.Bcp47}\",", customMessage: target.Bcp47);
                written.ShouldContain($"new(0x{target.LocaleId:X4}, ", customMessage: target.Bcp47);
            }

            // Second run, same machine, same data: nothing to write, and it says so rather than
            // touching the file. That is what keeps a no-op regeneration out of a PR diff.
            ToolRun second = ToolHarness.Run(root, "generate");

            second.ExitCode.ShouldBe(0, second.Stderr);
            second.Stdout.ShouldStartWith(
                $"gen-cultures: {CultureDataFileGenerator.RelativePath} up to date (26 cultures, ICU ");
        }
        finally
        {
            ToolHarness.Delete(root);
        }
    }

    [Fact]
    public void The_repo_root_can_be_found_by_walking_up_instead_of_being_named()
    {
        string root = ToolHarness.CreateTempRepo();
        try
        {
            string nested = Path.Combine(root, "tools", "gen-cultures");
            Directory.CreateDirectory(nested);

            ToolRun run = ToolHarness.Run(nested);

            run.ExitCode.ShouldBe(0, run.Stderr);
            File.Exists(Path.Combine(
                root,
                CultureDataFileGenerator.RelativePath.Replace('/', Path.DirectorySeparatorChar))).ShouldBeTrue();
        }
        finally
        {
            ToolHarness.Delete(root);
        }
    }

    [Fact]
    public void An_unlocatable_repo_root_is_a_usage_error_rather_than_a_write_somewhere_odd()
    {
        string outside = Path.Combine(Path.GetTempPath(), "rendlio-gencultures-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outside);
        try
        {
            ToolRun run = ToolHarness.Run(outside);

            run.ExitCode.ShouldBe(3);
            run.Stderr.ShouldContain("usage: could not locate repo root");
            run.Stderr.ShouldContain("rendlio.sln");
        }
        finally
        {
            ToolHarness.Delete(outside);
        }
    }

    [Fact]
    public void An_explicit_repo_root_without_the_marker_is_refused()
    {
        string outside = Path.Combine(Path.GetTempPath(), "rendlio-gencultures-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outside);
        try
        {
            ToolRun run = ToolHarness.Run(Directory.GetCurrentDirectory(), "--repo-root", outside);

            run.ExitCode.ShouldBe(3);
            run.Stderr.ShouldContain("usage: could not locate repo root");
            Directory.Exists(Path.Combine(outside, "src")).ShouldBeFalse();
        }
        finally
        {
            ToolHarness.Delete(outside);
        }
    }

    /// <param name="args">A command line the tool must refuse.</param>
    /// <param name="expected">The usage line it must print.</param>
    [Theory]
    [InlineData(new[] { "check" }, "usage: unknown argument 'check'")]
    [InlineData(new[] { "generate", "generate" }, "usage: unknown argument 'generate'")]
    [InlineData(new[] { "--out", "x" }, "usage: unknown argument '--out'")]
    [InlineData(new[] { "--repo-root" }, "usage: --repo-root requires a value")]
    public void A_command_line_the_tool_does_not_accept_exits_3_with_the_reason(string[] args, string expected)
    {
        ToolRun run = ToolHarness.Run(Directory.GetCurrentDirectory(), args);

        run.ExitCode.ShouldBe(3);
        run.Stderr.ShouldStartWith(expected);
        run.Stdout.ShouldBeEmpty();
    }

    [Fact]
    public void There_is_no_check_verb_to_wire_into_CI()
    {
        // The absence is the contract, not an omission: a freshness gate would re-read the build
        // machine's ICU database, so it would fail on unrelated OS updates and would make rendered
        // output a function of the runner. Anyone adding one has to delete this test first, and
        // read why while doing it.
        ToolRun run = ToolHarness.Run(Directory.GetCurrentDirectory(), "check");

        run.ExitCode.ShouldBe(3);
    }
}
