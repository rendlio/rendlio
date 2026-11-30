using System.Reflection;
using Rendlio.Tools.LicenceGate;

namespace LicenceGate.Tests;

/// <summary>Usage errors, the self-test matrix and the code table — the tool's CLI contract (README §4, §5, §7).</summary>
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
        string[] emittable = [.. EmittableCodes().Where(code => code is not "DEP001" and not "DEP002")];

        DependencyPolicy policy = PolicyLoader.Load(RepoRoot.Path).Policy.ShouldNotBeNull();
        RepoScanner.Result scanned = RepoScanner.Scan(RepoRoot.Path);

        string[] covered =
        [
            .. SelfTest.Build(policy, scanned.Graph, Vendored(policy), Native(policy))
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
        SelfTest.Scenario itext = SelfTest.Build(policy, scanned.Graph, Vendored(policy), Native(policy))
            .First(scenario => scenario.Name == "banned-id-itext");

        Codes(itext).ShouldContain("DEP006");
        Codes(itext with { Policy = policy with { BannedPackagePatterns = [] } }).ShouldNotContain("DEP006");
    }

    [Fact]
    public void Every_failure_code_the_gate_can_emit_has_a_row_in_the_README_code_table()
    {
        // The sibling of the matrix test above, one level up: that one pins scenario coverage, this
        // one pins documentation. README §5 is the table FS-12 §15.6 points at BY CODE RANGE, so a
        // code with no row turns that reference into a dead end for whoever meets the code in a CI
        // log first. That is not hypothetical — §5 stopped at DEP013 for the whole commit in which
        // the gate began emitting DEP014, DEP015 and DEP016.
        //
        // DEP001/DEP002 are included where the matrix excludes them. The reason to exclude them
        // there is that they need a broken file rather than a broken graph, which says nothing
        // about whether they are documented — and both have had a row since the table's first
        // version.
        string[] emittable = EmittableCodes();
        string section = Section(
            File.ReadAllText(Path.Combine(RepoRoot.Path, "tools", "licence-gate", "README.md")),
            "## 5. Failure codes");

        emittable.ShouldNotBeEmpty("reflection over Message found no DEP codes — the derivation broke");
        foreach (string code in emittable)
        {
            section.ShouldContain(
                $"| {code} |",
                customMessage:
                $"{code} is emittable but has no row in tools/licence-gate/README.md §5 — the message "
                + "table is a contract, and a code the operator cannot look up is half a contract");
        }
    }

    /// <summary>
    /// Every DEPnnn the tool can emit, derived from <c>Message</c>'s own members rather than
    /// listed — a hardcoded list is the thing both callers exist to stop rotting.
    /// </summary>
    private static string[] EmittableCodes() =>
    [
        .. typeof(Message)
            .GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            .Select(method => method.Name)
            .Where(name => name.StartsWith("Dep", StringComparison.Ordinal) && name.Length >= 6)
            .Select(name => "DEP" + name[3..6])
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal),
    ];

    /// <summary>The markdown under <paramref name="heading"/>, up to the next same-level heading.</summary>
    private static string Section(string markdown, string heading)
    {
        int start = markdown.IndexOf(heading, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, $"'{heading}' is not in the README");

        int next = markdown.IndexOf("\n## ", start + heading.Length, StringComparison.Ordinal);
        return next < 0 ? markdown[start..] : markdown[start..next];
    }

    private static string[] Codes(SelfTest.Scenario scenario) =>
    [
        .. PolicyEvaluator
            .Evaluate(
                scenario.Policy,
                scenario.Graph,
                scenario.Observed,
                scenario.RequireNuspec,
                scenario.Vendored,
                scenario.Native)
            .Select(finding => finding.Code),
    ];

    private static VendoredInventory Vendored(DependencyPolicy policy) =>
        VendoredAssetScanner.Scan(RepoRoot.Path, policy).Inventory;

    private static NativeInventory Native(DependencyPolicy policy) =>
        NativeComponentScanner.Scan(RepoRoot.Path, policy).Inventory;
}
