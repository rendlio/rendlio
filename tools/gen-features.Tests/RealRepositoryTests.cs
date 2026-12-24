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

    /// <summary>
    /// AT-19 — REG017's reading list is the same list the harness census calls <c>CurrentReadings</c>.
    /// </summary>
    /// <remarks>
    /// <para>The two lists are two copies of one fact, and they are copies because this tool cannot
    /// reference a test assembly and the harness project references no tool. Left uncensused, a
    /// fourth reading added under <c>corpus-intake/</c> would be measured by whichever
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

        // The harness names each reading by file name and this tool by its path under the
        // unpublished corpus-intake/ directory, so the census compares file names.
        harness.ShouldBe(
            [.. RegistryValidator.CorpusReadings.Select(static path => Path.GetFileName(path)).Order(StringComparer.Ordinal)],
            "the readings REG017 holds to the registry and the readings the harness census calls "
            + "current have drifted apart — a reading is measured by one of them and not the other");
    }

    /// <summary>
    /// AT-19 — REG017's reader finds feature ids in the readings as they are actually committed.
    /// </summary>
    /// <remarks>
    /// <para>The check's own suite drives readings this suite wrote, in the shape it expected, so it
    /// proves the rule and not the reach. A reader that returns nothing for the real artifacts — a
    /// probe schema that moved the ids, or a subject path whose spelling resolves on this
    /// case-insensitive filesystem and on no runner — satisfies every one of those tests and then
    /// reports silence for ever. §6.8's "absent is silent" is deliberate and is exactly what makes
    /// that failure invisible, so the positive control belongs here, where the artifacts are real:
    /// the copy below throws rather than asserts if a subject is misspelled.</para>
    /// <para>Every entry promoted rather than one id named. Each reading measures at least one
    /// registered id — the harness census holds that directly — so under an all-M1 registry a reader
    /// that opens a reading at all must report REG017 against it. Nothing here depends on
    /// <em>which</em> ids a reading measures, so the re-take this whole check exists to prompt
    /// (§9a) leaves it alone.</para>
    /// </remarks>
    // The readings are unpublished and this repository does not carry them, so there is no real
    // artifact to read here; a maintainer checkout that holds them can drop the Skip.
    [Fact(Skip = "the corpus-intake readings are unpublished and not in this repository")]
    public void AT19_the_real_readings_are_ones_REG017s_reader_finds_ids_in()
    {
        string everythingPromoted = Regex.Replace(
            File.ReadAllText(Path.Combine(RepoRoot.Path, "spec", "features.yaml")),
            @"milestone:\s*[A-Za-z0-9]+",
            "milestone: M1");

        using var repo = TestRepo.WithRegistry(everythingPromoted);
        repo.Write("spec/gate.current", "none\n");
        foreach (string reading in RegistryValidator.CorpusReadings)
        {
            repo.Write(reading, File.ReadAllText(RepoLocator.Absolute(RepoRoot.Path, reading)));
        }

        string[] measured =
        [
            .. repo.Run("validate").Findings
                .Where(static finding => finding.StartsWith("REG017: ", StringComparison.Ordinal)),
        ];

        foreach (string reading in RegistryValidator.CorpusReadings)
        {
            measured.ShouldContain(
                finding => finding.StartsWith($"REG017: {reading}: measures F-", StringComparison.Ordinal),
                $"{reading} is committed and every id in the registry is at M1, so REG017's reader "
                + "found no feature id in it");
        }

        measured.Length.ShouldBe(RegistryValidator.CorpusReadings.Length);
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
