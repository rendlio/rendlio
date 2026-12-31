using System.Text.RegularExpressions;
using Rendlio.Tools.GenFeatures;

namespace GenFeatures.Tests;

/// <summary>
/// Runs the tool against THIS repository — the invocation CI gates on. Every other test in
/// this suite works in a temp tree on purpose, which keeps them stable as the registry grows;
/// the cost is that nothing covered the real invocation, and a registry/tooling mismatch could
/// ship green. These tests close that hole: they fail for exactly the reasons CI would.
/// </summary>
public sealed class RealRepositoryTests
{
    [Fact]
    public void Check_passes_against_the_committed_registry()
    {
        ToolRun run = Run("check");

        run.ExitCode.ShouldBe(
            0,
            $"gen-features check failed against the real repo — CI runs this.\n{run.Stderr}");
        run.Stdout.ShouldContain("is fresh");
    }

    [Fact]
    public void Validate_passes_against_the_committed_registry_at_the_committed_gate()
    {
        ToolRun run = Run("validate");

        run.ExitCode.ShouldBe(
            0,
            $"gen-features validate failed against the real repo — CI runs this.\n{run.Stderr}");
        run.Stdout.ShouldContain("registry valid");
    }

    [Fact]
    public void The_committed_gate_file_holds_a_gate_this_tool_accepts()
    {
        string gate = File.ReadAllText(Path.Combine(RepoRoot.Path, "spec", "gate.current")).Trim();

        Rendlio.Tools.GenFeatures.Gate.IsValid(gate).ShouldBeTrue($"spec/gate.current holds '{gate}'");
    }

    [Fact]
    public void The_fixture_backlog_toward_G1_still_runs_and_reports_only_coverage_gaps()
    {
        // The command a maintainer runs by hand to see the backlog. It must not crash and must not
        // report anything other than REG002 — a structural or cross-check failure here would
        // mean the blocking `validate` above is passing for the wrong reason.
        ToolRun run = Run("validate", "--gate", "G1");

        run.Findings.ShouldAllBe(finding => finding.StartsWith("REG002:", StringComparison.Ordinal));
        run.Findings.ShouldNotBeEmpty();
    }

    /// <summary>AT-19 — the section REG017 sends the promoter to is really in the document.</summary>
    /// <remarks>
    /// The pointer is the finding's payload: REG017 names the readings, and only that section names
    /// the recipe that re-takes them. A renumbered heading would leave every finding pointing at
    /// nothing, and this is the only assertion in the tree that reads that document.
    /// </remarks>
    [Fact]
    public void AT19_the_section_REG017_points_the_promoter_at_resolves()
    {
        Match citation = Regex.Match(
            Message.Reg017("<reading>", "<ids>"),
            @"docs/(?<file>[A-Za-z0-9.-]+\.md) §(?<section>[0-9]+[a-z]?)$");

        // Positive control: a reworded message carrying no citation would satisfy any search below.
        citation.Success.ShouldBeTrue(
            "REG017 no longer ends in a 'docs/<file>.md §<section>' citation, so this read no "
            + "pointer out of it");

        string document = File.ReadAllText(Path.Combine(RepoRoot.Path, "docs", citation.Groups["file"].Value));

        document.Contains($"\n## {citation.Groups["section"].Value}. ", StringComparison.Ordinal).ShouldBeTrue(
            $"REG017 sends the promoter to docs/{citation.Groups["file"].Value} "
            + $"§{citation.Groups["section"].Value}, which has no such heading");
    }

    private static ToolRun Run(params string[] args) => TestRepo.RunRaw([.. args, "--repo-root", RepoRoot.Path]);
}

/// <summary>
/// Locates the repo root by walking up from the test assembly to <c>rendlio.sln</c>. Not from a
/// compile-time source path: CI's deterministic-source-path rewriting would break that.
/// </summary>
internal static class RepoRoot
{
    internal static string Path { get; } = Locate();

    private static string Locate()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(System.IO.Path.Combine(directory.FullName, "rendlio.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException($"Could not find rendlio.sln above '{AppContext.BaseDirectory}'.");
    }
}
