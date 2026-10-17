using System.Reflection;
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
        run.Stderr.ShouldBe("usage: unknown verb 'validate' (expected check, self-test or sbom-merge)\n");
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
    public void The_self_test_matrix_covers_every_policy_violation_code_the_gate_can_emit()
    {
        // A scenario matrix that quietly stops covering a rule is the failure mode this whole verb
        // exists to prevent, so the matrix's coverage is asserted rather than trusted — and the
        // expected set is DERIVED from Message's own members, not hardcoded. Adding a Dep014…
        // message without a scenario to exercise it fails here.
        //
        // DEP001/DEP002 are excluded by design: they report an unreadable or malformed *input*
        // rather than a bad dependency, so they need a broken file, not a broken graph.
        // PolicyLoaderTests and ReaderTests cover them.
        string[] emittable =
        [
            .. typeof(Message)
                .GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                .Select(method => method.Name)
                .Where(name => name.StartsWith("Dep", StringComparison.Ordinal) && name.Length >= 6)
                .Select(name => "DEP" + name[3..6])
                .Where(code => code is not "DEP001" and not "DEP002")
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];

        DependencyPolicy policy = PolicyLoader.Load(RepoRoot.Path).Policy.ShouldNotBeNull();
        RepoScanner.Result scanned = RepoScanner.Scan(RepoRoot.Path);

        string[] covered =
        [
            .. SelfTest.Build(policy, scanned.Graph, Vendored(policy))
                .SelectMany(scenario => scenario.ExpectedCodes)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];

        emittable.ShouldNotBeEmpty("reflection over Message found no DEP codes — the derivation broke");
        covered.ShouldBe(emittable);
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
        SelfTest.Scenario itext = SelfTest.Build(policy, scanned.Graph, Vendored(policy))
            .First(scenario => scenario.Name == "banned-id-itext");

        Codes(itext).ShouldContain("DEP006");
        Codes(itext with { Policy = policy with { BannedPackagePatterns = [] } }).ShouldNotContain("DEP006");
    }

    private static string[] Codes(SelfTest.Scenario scenario) =>
    [
        .. PolicyEvaluator
            .Evaluate(scenario.Policy, scenario.Graph, scenario.Observed, scenario.RequireNuspec, scenario.Vendored)
            .Select(finding => finding.Code),
    ];

    private static VendoredInventory Vendored(DependencyPolicy policy) =>
        VendoredAssetScanner.Scan(RepoRoot.Path, policy).Inventory;
}
