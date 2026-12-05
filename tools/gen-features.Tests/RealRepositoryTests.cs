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
        // CI runs this as a non-blocking informational step, so it must not crash and must not
        // report anything other than REG002 — a structural or cross-check failure here would
        // mean the blocking `validate` above is passing for the wrong reason.
        ToolRun run = Run("validate", "--gate", "G1");

        run.Findings.ShouldAllBe(finding => finding.StartsWith("REG002:", StringComparison.Ordinal));
        run.Findings.ShouldNotBeEmpty();
    }

    /// <summary>
    /// AT-19 — REG017's reading list is the same list the harness census calls <c>CurrentReadings</c>.
    /// </summary>
    /// <remarks>
    /// <para>The two lists are two copies of one fact, and they are copies because this tool cannot
    /// reference a test assembly and the harness project references no tool. Left uncensused, a
    /// fourth reading committed to <c>docs/internal/corpus-intake/</c> would be measured by whichever
    /// side its author edited and silently unmeasured by the other — which is the same class of
    /// drift REG017 exists to catch, one level up.</para>
    /// <para>Deliberately set equality rather than a shared file: a manifest would be a third place
    /// to forget, and neither side gains anything from ordering.</para>
    /// </remarks>
    [Fact]
    public void AT19_the_readings_REG017_measures_are_the_ones_the_harness_census_calls_current()
    {
        string source = File.ReadAllText(
            Path.Combine(RepoRoot.Path, "tests", "Rendlio.Harness", "CorpusMeasurementLimitTests.cs"));

        // No matchTimeout: it is wall-clock, and this reads one small committed file linearly
        // (RegexMatchTimeoutPolicyTests).
        Match block = Regex.Match(source, @"CurrentReadings\s*\{\s*get;\s*\}\s*=\s*\[(?<body>[^\]]*)\]");

        // Positive control: a renamed or restructured property leaves the body empty, and the
        // comparison below would then red while blaming the tool's list rather than naming the file
        // whose shape actually moved.
        block.Success.ShouldBeTrue(
            "tests/Rendlio.Harness/CorpusMeasurementLimitTests.cs no longer declares a CurrentReadings "
            + "array literal, so this census read nothing out of it");

        string[] harness =
        [
            .. Regex.Matches(block.Groups["body"].Value, "\"(?<path>[^\"]+)\"")
                .Select(static match => match.Groups["path"].Value)
                .Order(StringComparer.Ordinal),
        ];

        harness.ShouldNotBeEmpty("CurrentReadings names no reading");
        harness.ShouldBe(
            [.. RegistryValidator.CorpusReadings.Order(StringComparer.Ordinal)],
            "the readings REG017 holds to the registry and the readings the harness census calls "
            + "current have drifted apart — a reading is measured by one of them and not the other");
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
