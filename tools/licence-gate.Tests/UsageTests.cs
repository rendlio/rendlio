using Rendlio.Tools.LicenceGate;

namespace LicenceGate.Tests;

/// <summary>Usage errors and the self-test matrix — the tool's CLI contract (README §4, §7).</summary>
public sealed class UsageTests
{
    [Fact]
    public void An_unknown_verb_is_rejected()
    {
        ToolRun run = TestRepo.RunRaw(["validate", "--repo-root", RepoRoot.Path]);

        run.ExitCode.ShouldBe(3);
        run.Stderr.ShouldBe("usage: unknown verb 'validate' (expected check or self-test)\n");
    }

    [Fact]
    public void An_option_without_its_value_is_rejected()
    {
        ToolRun run = TestRepo.RunRaw(["--repo-root"]);

        run.ExitCode.ShouldBe(3);
        run.Stderr.ShouldBe("usage: --repo-root requires a value\n");
    }

    [Fact]
    public void The_two_nuspec_flags_are_mutually_exclusive()
    {
        ToolRun run = TestRepo.RunRaw(["check", "--require-nuspec", "--no-nuspec-check"]);

        run.ExitCode.ShouldBe(3);
        run.Stderr.ShouldBe("usage: --require-nuspec and --no-nuspec-check are mutually exclusive\n");
    }

    [Fact]
    public void An_unlocatable_repo_root_is_rejected()
    {
        string outside = Path.Combine(Path.GetTempPath(), "rendlio-not-a-repo-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outside);
        try
        {
            ToolRun run = TestRepo.RunRaw([], outside);

            run.ExitCode.ShouldBe(3);
            run.Stderr.ShouldBe(
                $"usage: could not locate repo root (no spec/dependency-policy.json above {outside}) "
                + "— pass --repo-root\n");
        }
        finally
        {
            Directory.Delete(outside, recursive: true);
        }
    }

    [Fact]
    public void The_repo_root_is_found_by_walking_up_from_the_current_directory()
    {
        ToolRun run = TestRepo.RunRaw(["check"], Path.Combine(RepoRoot.Path, "src", "Rendlio.Report"));

        run.ExitCode.ShouldBe(0, run.Stderr);
    }

    [Fact]
    public void Check_is_the_default_verb()
    {
        ToolRun explicitVerb = TestRepo.RunRaw(["check", "--repo-root", RepoRoot.Path]);
        ToolRun implicitVerb = TestRepo.RunRaw(["--repo-root", RepoRoot.Path]);

        implicitVerb.ExitCode.ShouldBe(explicitVerb.ExitCode);
        implicitVerb.Stdout.ShouldBe(explicitVerb.Stdout);
    }

    [Fact]
    public void The_self_test_matrix_covers_every_code_the_evaluator_can_emit()
    {
        // A scenario matrix that quietly stops covering a rule is the failure mode this whole
        // verb exists to prevent, so the matrix's own coverage is asserted rather than trusted.
        DependencyPolicy policy = PolicyLoader.Load(RepoRoot.Path).Policy.ShouldNotBeNull();
        RepoScanner.Result scanned = RepoScanner.Scan(RepoRoot.Path);

        string[] covered =
        [
            .. SelfTest.Build(policy, scanned.Graph)
                .SelectMany(scenario => scenario.ExpectedCodes)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];

        covered.ShouldBe(
        [
            "DEP003", "DEP004", "DEP005", "DEP006", "DEP007",
            "DEP008", "DEP009", "DEP010", "DEP011", "DEP012", "DEP013",
        ]);
    }

    [Fact]
    public void Self_test_scenarios_detect_violations_because_of_the_policy_not_a_hardcoded_expectation()
    {
        // Mutation check. If the expectations were hardcoded rather than derived from the policy,
        // the self-test would stay green after the policy stopped banning anything — which is the
        // one failure mode a self-test cannot report on itself. Strip the banned-package patterns
        // and the iText scenario must stop finding DEP006.
        DependencyPolicy policy = PolicyLoader.Load(RepoRoot.Path).Policy.ShouldNotBeNull();
        RepoScanner.Result scanned = RepoScanner.Scan(RepoRoot.Path);
        SelfTest.Scenario itext = SelfTest.Build(policy, scanned.Graph)
            .First(scenario => scenario.Name == "banned-id-itext");

        Codes(itext).ShouldContain("DEP006");
        Codes(itext with { Policy = policy with { BannedPackagePatterns = [] } }).ShouldNotContain("DEP006");
    }

    private static string[] Codes(SelfTest.Scenario scenario) =>
    [
        .. PolicyEvaluator
            .Evaluate(scenario.Policy, scenario.Graph, scenario.Observed, scenario.RequireNuspec)
            .Select(finding => finding.Code),
    ];
}
