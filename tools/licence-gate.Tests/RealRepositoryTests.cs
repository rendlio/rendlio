using Rendlio.Tools.LicenceGate;

namespace LicenceGate.Tests;

/// <summary>
/// Runs the gate against THIS repository — the invocation CI gates on. Every other test in this
/// suite works on a synthetic graph on purpose, which keeps them stable as the dependency graph
/// grows; the cost is that nothing would cover the real invocation, and a policy/graph mismatch
/// could ship green. These tests close that hole: they fail for exactly the reasons CI would.
/// </summary>
public sealed class RealRepositoryTests
{
    [Fact]
    public void Check_passes_against_the_committed_dependency_graph()
    {
        ToolRun run = Run("check", "--require-nuspec");

        run.ExitCode.ShouldBe(
            0,
            $"licence-gate check failed against the real repo — CI runs this.\n{run.Stderr}");
        run.Stdout.ShouldContain("dependency policy clean");
    }

    [Fact]
    public void Self_test_passes_against_the_committed_policy()
    {
        ToolRun run = Run("self-test");

        run.ExitCode.ShouldBe(
            0,
            $"licence-gate self-test failed — CI runs this.\n{run.Stdout}\n{run.Stderr}");
        run.Stdout.ShouldContain("self-test passed");
    }

    [Fact]
    public void The_nuspec_cross_check_is_not_vacuous()
    {
        // A clean run that cross-checked zero licences would prove nothing. --require-nuspec makes
        // a missing cache entry a DEP013 failure, so a passing run means every resolved package's
        // own nuspec was compared against the policy's attestation.
        ToolRun run = Run("check", "--require-nuspec");

        run.ExitCode.ShouldBe(0, run.Stderr);
        run.Stdout.ShouldNotContain("0 nuspec licences cross-checked");
    }

    [Fact]
    public void Every_lock_file_in_the_repo_is_scanned()
    {
        // RestorePackagesWithLockFile is repo-wide (Directory.Build.props), so a project the walk
        // misses is a hole in the gate rather than a project with no dependencies.
        IReadOnlyList<string> scanned = RepoScanner.FindLockFiles(RepoRoot.Path);

        scanned.ShouldNotBeEmpty();
        scanned.ShouldAllBe(path => path.EndsWith("packages.lock.json", StringComparison.Ordinal));
        scanned.ShouldContain("tools/licence-gate/packages.lock.json");
        scanned.ShouldContain("tests/Rendlio.Harness/packages.lock.json");
        scanned.Count.ShouldBe(scanned.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void The_committed_policy_encodes_the_two_documented_FS_00_exceptions()
    {
        DependencyPolicy policy = LoadPolicy();

        // PdfPig: harness-only, and the allowed project list actually names the harness.
        PolicyPackage pdfPig = policy.Find("PdfPig").ShouldNotBeNull();
        pdfPig.Restriction.ShouldBe(Restriction.ProjectsOnly);
        pdfPig.Projects.ShouldBe(["tests/Rendlio.Harness"]);

        // veraPDF: CI-only, so it is not a package entry at all — it is an assertion that the id
        // never appears as a dependency anywhere.
        policy.Find("veraPDF").ShouldBeNull();
        policy.CiOnlyTools.ShouldContain(tool => tool.Id == "veraPDF");
    }

    [Fact]
    public void The_committed_policy_bans_what_FS_00_bans()
    {
        DependencyPolicy policy = LoadPolicy();

        policy.AllowedLicences.ShouldBe(["Apache-2.0", "BSD-2-Clause", "BSD-3-Clause", "MIT", "OFL-1.1"]);
        policy.BannedPackagePatterns.ShouldContain("iText*");
        policy.BannedPackagePatterns.ShouldContain("HyperFormula*");
        policy.BannedLicencePatterns.ShouldContain("GPL-*");
        policy.BannedLicencePatterns.ShouldContain("LGPL-*");
        policy.BannedLicencePatterns.ShouldContain("AGPL-*");
    }

    [Fact]
    public void Every_policy_entry_records_its_licence_evidence()
    {
        // The evidence field is the FS-00 §5 "licence check recorded" requirement in machine form.
        // A blank one would let a package in on nothing but a reviewer's memory.
        DependencyPolicy policy = LoadPolicy();

        policy.Packages.ShouldAllBe(entry => entry.Evidence.Length > 10);
        policy.CiOnlyTools.ShouldAllBe(tool => tool.Evidence.Length > 10);
    }

    private static DependencyPolicy LoadPolicy() =>
        PolicyLoader.Load(RepoRoot.Path).Policy.ShouldNotBeNull();

    private static ToolRun Run(params string[] args) => TestRepo.RunRaw([.. args, "--repo-root", RepoRoot.Path]);
}
