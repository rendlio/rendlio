using Rendlio.Tools.LicenceGate;

namespace LicenceGate.Tests;

/// <summary>
/// The failing verdict, end to end through real files. Every other suite either drives the pure
/// evaluator or asserts that the committed graph passes, so the whole reason the gate exists —
/// a bad dependency makes the process exit non-zero and CI go red — was never exercised: a
/// regression that returned 0 alongside its findings would have left every test green.
/// <para>
/// These run the tool the way <c>build.yml</c> does (<see cref="Program.Run"/> over a repo root
/// on disk), so the lock-file walk, the pins reader, the evaluator, the summary line and the
/// exit code are all in the path. The two FS-00 §5 exceptions get the same treatment: the
/// self-test injects them into an in-memory graph, and the cases below prove they also survive
/// the trip through the readers.
/// </para>
/// </summary>
public sealed class GateFailureTests
{
    [Fact]
    public void A_gpl_licence_on_a_resolved_package_fails_the_gate_with_exit_1()
    {
        using TestRepo repo = Repo(Package("Contoso.Copyleft", "GPL-3.0-only"));
        repo.Write("src/Rendlio.Ooxml/packages.lock.json", Lock(("Contoso.Copyleft", "1.0.0")));

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(1, "a GPL dependency must fail the build, not merely be reported");
        run.Findings.ShouldHaveSingleItem().ShouldStartWith(
            "DEP005: src/Rendlio.Ooxml/packages.lock.json: 'Contoso.Copyleft' 1.0.0:");
        run.Stdout.ShouldBe("licence-gate: 1 error(s) — dependency policy violated\n");
    }

    [Fact]
    public void A_gpl_licence_on_a_pin_nothing_references_fails_the_gate_with_exit_1()
    {
        // The pin surface reaches no lock file, so this is the one violation the resolved-graph
        // path structurally cannot see. Central transitive pinning makes it live: the pin enters
        // the graph the moment anything in the repo requests that id.
        using TestRepo repo = Repo(
            Package("Contoso.Copyleft", "GPL-3.0-only") + "," + Package("Contoso.Fine", "MIT"),
            """
            <Project>
              <ItemGroup>
                <PackageVersion Include="Contoso.Copyleft" Version="1.0.0" />
              </ItemGroup>
            </Project>
            """);
        repo.Write("src/Rendlio.Ooxml/packages.lock.json", Lock(("Contoso.Fine", "1.0.0")));

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldHaveSingleItem().ShouldStartWith(
            "DEP005: Directory.Packages.props: 'Contoso.Copyleft' 1.0.0:");
        run.Stdout.ShouldBe("licence-gate: 1 error(s) — dependency policy violated\n");
    }

    [Theory]
    [InlineData("iText7")]
    [InlineData("itext7.bouncy-castle-adapter")]
    [InlineData("HyperFormula.Net")]
    public void A_banned_package_id_reaching_a_real_lock_file_fails_the_gate_with_exit_1(string id)
    {
        using TestRepo repo = Repo(Package("Contoso.Fine", "MIT"));
        repo.Write("src/Rendlio.Render.Pdf/packages.lock.json", Lock(("Contoso.Fine", "1.0.0"), (id, "8.0.5")));

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldContain(finding => finding.StartsWith("DEP006:", StringComparison.Ordinal));
        run.Stdout.ShouldBe("licence-gate: 2 error(s) — dependency policy violated\n");
    }

    [Fact]
    public void The_harness_only_exception_is_executed_by_the_gate_not_merely_documented()
    {
        // FS-00 §5 exception 1 in its simplest shape: a projects-only package may appear ONLY
        // inside the graph its entry names. The synthetic policy below scopes PdfPig to one
        // directory; the committed one names the whole six-project harness family, and
        // RealRepositoryTests is where that list is held.
        using TestRepo repo = Repo(HarnessOnly("PdfPig", "Apache-2.0"));
        repo.Write("src/Rendlio.Render.Pdf/packages.lock.json", Lock(("PdfPig", "0.1.15")));

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldHaveSingleItem().ShouldBe(
            "DEP008: src/Rendlio.Render.Pdf/packages.lock.json: 'PdfPig' 0.1.15 is restricted to "
            + "tests/Rendlio.Harness but appears in the dependency graph of src/Rendlio.Render.Pdf");
    }

    [Fact]
    public void The_harness_only_exception_still_allows_the_harness()
    {
        // The other half of the assertion: a restriction that rejected the allowed project too
        // would pass the test above while making the exception unusable.
        using TestRepo repo = Repo(HarnessOnly("PdfPig", "Apache-2.0"));
        repo.Write("tests/Rendlio.Harness/packages.lock.json", Lock(("PdfPig", "0.1.15")));

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(0, run.Stderr);
    }

    [Fact]
    public void The_ci_only_exception_is_executed_by_the_gate_not_merely_documented()
    {
        // FS-00 §5 exception 2: veraPDF is invoked by the pipeline, never referenced. A src/
        // project taking it as a NuGet dependency would ship GPL to a consumer.
        using TestRepo repo = Repo(Package("Contoso.Fine", "MIT"));
        repo.Write(
            "src/Rendlio.Engine/packages.lock.json",
            Lock(("Contoso.Fine", "1.0.0"), ("org.verapdf.verapdf", "1.26.2")));

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldHaveSingleItem().ShouldBe(
            "DEP009: src/Rendlio.Engine/packages.lock.json: 'org.verapdf.verapdf' makes CI-only tool "
            + "veraPDF a NuGet dependency of src/Rendlio.Engine — a src/ project, so it would ship to "
            + "consumers — veraPDF is invoked by the pipeline only, never referenced");
    }

    [Fact]
    public void The_ci_only_exception_covers_test_projects_too()
    {
        using TestRepo repo = Repo(Package("Contoso.Fine", "MIT"));
        repo.Write(
            "tests/Rendlio.Harness/packages.lock.json",
            Lock(("Contoso.Fine", "1.0.0"), ("veraPDF.Cli", "1.26.2")));

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldHaveSingleItem().ShouldStartWith("DEP009:");
    }

    [Fact]
    public void The_self_test_verb_exits_1_when_the_gate_stops_catching_what_it_claims_to_catch()
    {
        // The self-test is the gate's own non-vacuity proof, so its FAILING path needs a proof of
        // its own: if a broken matrix still exited 0, CI would report the evidence as produced
        // when nothing was checked. Same repo twice — only the banned-id patterns are swapped for
        // ones that match nothing, which is how a disarmed policy would realistically look (the
        // loader refuses an empty list outright — see the test below).
        using TestRepo intact = SelfTestRepo(BannedIds);
        using TestRepo neutered = SelfTestRepo("\"Contoso.NothingMatchesThis*\"");

        ToolRun healthy = intact.Run("self-test");
        ToolRun broken = neutered.Run("self-test");

        healthy.ExitCode.ShouldBe(0, $"{healthy.Stdout}\n{healthy.Stderr}");
        healthy.Stdout.ShouldContain("self-test passed");

        broken.ExitCode.ShouldBe(1, broken.Stdout);
        broken.Stdout.ShouldContain("FAIL  banned-id-itext -> expected DEP003, DEP006, got DEP003");
        broken.Stdout.ShouldContain("licence-gate: self-test FAILED");
    }

    [Fact]
    public void A_policy_that_bans_nothing_is_rejected_rather_than_loaded_disarmed()
    {
        // The banned lists are the gate's teeth, and the policy file is editable data. Emptying
        // one is the cheapest way to make every later check pass, so the loader treats an empty
        // required list as a missing one — the gate refuses to run rather than running toothless.
        foreach (string list in new[] { "allowedLicences", "bannedLicencePatterns", "bannedPackagePatterns" })
        {
            using TestRepo repo = Repo(Package("Contoso.Fine", "MIT"));
            repo.Write(
                Message.PolicyRelativePath,
                Policy(Package("Contoso.Fine", "MIT"), BannedIds)
                    .Replace($"\"{list}\": [", $"\"{list}\": [], \"unused\": [", StringComparison.Ordinal));

            ToolRun run = repo.Run("check");

            run.ExitCode.ShouldNotBe(0, $"an empty '{list}' must not produce a clean verdict");
            run.Findings.ShouldContain(
                finding => finding.StartsWith("DEP002:", StringComparison.Ordinal),
                $"emptying '{list}' should be a malformed policy, not a permissive one");
        }
    }

    /// <summary>
    /// Banned-id patterns for the synthetic policies below, as a JSON array body. Three of the
    /// committed policy's, not a mirror of it: these repos are built to make one matched pattern
    /// (<c>iText*</c>) fire, so a pattern the committed file gains for a decision this suite knows
    /// nothing about — <c>Microsoft.Office.Interop.*</c>, ADR-013 — belongs there and not here.
    /// </summary>
    private const string BannedIds = "\"*GPL*\", \"HyperFormula*\", \"iText*\"";

    /// <summary>A repo whose graph the whole self-test matrix can run against cleanly.</summary>
    private static TestRepo SelfTestRepo(string bannedPackagePatterns)
    {
        TestRepo repo = Repo(
            string.Join(
                ",",
                Package("Contoso.Fine", "MIT"),
                HarnessOnly("Contoso.HarnessOnly", "Apache-2.0"),
                Package("Contoso.TestOnly", "MIT", "not-in-src")),
            bannedPackagePatterns: bannedPackagePatterns);
        repo.Write("src/Rendlio.Ooxml/packages.lock.json", Lock(("Contoso.Fine", "1.0.0")));
        repo.Write(
            "tests/Rendlio.Harness/packages.lock.json",
            Lock(("Contoso.HarnessOnly", "2.0.0"), ("Contoso.TestOnly", "3.0.0")));
        return repo;
    }

    private static TestRepo Repo(
        string packages,
        string pins = "<Project />",
        string bannedPackagePatterns = BannedIds)
    {
        var repo = TestRepo.WithPolicy(Policy(packages, bannedPackagePatterns));
        repo.Write(Message.PinsRelativePath, pins);
        return repo;
    }

    /// <summary>A policy mirroring the committed one's rules, over the packages a test supplies.</summary>
    private static string Policy(string packages, string bannedPackagePatterns) => $$"""
        {
          "version": 1,
          "allowedLicences": ["Apache-2.0", "BSD-3-Clause", "MIT", "OFL-1.1"],
          "bannedLicencePatterns": ["AGPL-*", "GPL-*", "LGPL-*", "Proprietary", "SSPL-*"],
          "bannedPackagePatterns": [{{bannedPackagePatterns}}],
          "ciOnlyTools": [
            {
              "id": "CycloneDX",
              "patterns": ["CycloneDX", "CycloneDX.*"],
              "licence": "Apache-2.0",
              "evidence": "acceptance fixture mirroring spec/dependency-policy.json"
            },
            {
              "id": "veraPDF",
              "patterns": ["*verapdf*"],
              "licence": "GPL-3.0-or-later",
              "evidence": "acceptance fixture mirroring spec/dependency-policy.json"
            }
          ],
          "vendoredAssets": [],
          "nativeComponents": [],
          "packagedNatives": [],
          "packages": [{{packages}}]
        }
        """;

    private static string Package(string id, string licence, string restriction = "none") => $$"""
        {
          "id": "{{id}}",
          "licence": "{{licence}}",
          "evidence": "acceptance fixture, not a real dependency",
          "restriction": "{{restriction}}"
        }
        """;

    private static string HarnessOnly(string id, string licence) => $$"""
        {
          "id": "{{id}}",
          "licence": "{{licence}}",
          "evidence": "acceptance fixture, not a real dependency",
          "restriction": "projects-only",
          "projects": ["tests/Rendlio.Harness"]
        }
        """;

    /// <summary>A single-framework NuGet lock file resolving the given packages as direct references.</summary>
    private static string Lock(params (string Id, string Version)[] packages)
    {
        string entries = string.Join(
            ",\n      ",
            packages.Select(package =>
                $$"""
                "{{package.Id}}": { "type": "Direct", "requested": "[{{package.Version}}, )", "resolved": "{{package.Version}}" }
                """));

        return $$"""
            {
              "version": 2,
              "dependencies": {
                "net10.0": {
                  {{entries}}
                }
              }
            }
            """;
    }
}
