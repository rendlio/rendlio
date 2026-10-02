namespace Rendlio.Tools.LicenceGate;

/// <summary>
/// The gate's non-vacuity proof. A licence gate that never sees a bad dependency is
/// indistinguishable from a gate that cannot detect one, so <c>self-test</c> takes the REAL
/// policy and the REAL graph, injects one deliberate violation per scenario, and asserts the
/// exact DEP codes come out. It runs in CI next to <c>check</c>, so the evidence that a GPL
/// package, an iText package, a PdfPig outside the harness and a veraPDF dependency all fail is
/// produced on every build rather than claimed once in a PR description.
///
/// Every scenario runs through <see cref="PolicyEvaluator.Evaluate"/> — the same code path
/// <c>check</c> uses. Nothing here is a mock.
/// </summary>
internal static class SelfTest
{
    /// <summary>One deliberate violation and the codes it must produce.</summary>
    /// <param name="Name">Scenario id, printed in the run log.</param>
    /// <param name="Policy">The policy to evaluate against — usually the real one, sometimes mutated.</param>
    /// <param name="Graph">The graph to evaluate — usually the real one plus an injected package.</param>
    /// <param name="Observed">Stand-in nuspec licences, so the scenario needs no restored cache.</param>
    /// <param name="RequireNuspec">Whether the scenario runs with <c>--require-nuspec</c> semantics.</param>
    /// <param name="ExpectedCodes">The distinct DEP codes, ordinally sorted, the scenario must produce.</param>
    internal sealed record Scenario(
        string Name,
        DependencyPolicy Policy,
        DependencyGraph Graph,
        IReadOnlyDictionary<string, NuspecLicence> Observed,
        bool RequireNuspec,
        IReadOnlyList<string> ExpectedCodes);

    /// <summary>Runs every scenario. Returns the number that did not produce the expected codes.</summary>
    internal static int Run(
        DependencyPolicy policy,
        DependencyGraph graph,
        TextWriter stdout,
        TextWriter stderr)
    {
        IReadOnlyList<Scenario> scenarios = Build(policy, graph);
        int failed = 0;

        foreach (Scenario scenario in scenarios)
        {
            IReadOnlyList<Finding> findings = PolicyEvaluator.Evaluate(
                scenario.Policy,
                scenario.Graph,
                scenario.Observed,
                scenario.RequireNuspec);

            string[] actual =
            [
                .. findings
                    .Select(static finding => finding.Code)
                    .Distinct(StringComparer.Ordinal)
                    .Order(StringComparer.Ordinal),
            ];

            bool passed = actual.SequenceEqual(scenario.ExpectedCodes, StringComparer.Ordinal);
            if (!passed)
            {
                failed++;
                foreach (Finding finding in findings)
                {
                    stderr.WriteLine(finding.Text);
                }
            }

            stdout.WriteLine(Message.SelfTestScenario(
                scenario.Name,
                passed,
                Render(scenario.ExpectedCodes),
                Render(actual)));
        }

        stdout.WriteLine(failed == 0
            ? Message.SelfTestPassed(scenarios.Count)
            : Message.SelfTestFailed(failed, scenarios.Count));
        return failed;
    }

    /// <summary>The scenario matrix. Exposed so the test suite can assert its coverage.</summary>
    internal static IReadOnlyList<Scenario> Build(DependencyPolicy policy, DependencyGraph graph)
    {
        Dictionary<string, NuspecLicence> observed = ObservedFromPolicy(policy, graph);

        // A real entry with restriction not-in-src, and the real harness-only exception. Taking
        // them from the policy rather than hardcoding names keeps the matrix honest if the
        // policy is edited.
        string testOnly = FirstWithRestriction(policy, Restriction.NotInSrc);
        PolicyPackage harnessOnly = policy.Packages.First(static entry =>
            entry.Restriction == Restriction.ProjectsOnly);
        PackageUse sample = PolicyEvaluator.DistinctPackages(graph)[0];

        return
        [
            new Scenario(
                "clean-repository",
                policy,
                graph,
                observed,
                RequireNuspec: true,
                []),

            new Scenario(
                "unrecorded-package",
                policy,
                graph.With(Use("src/Rendlio.Ooxml", "Contoso.Unrecorded", "1.0.0")),
                observed,
                RequireNuspec: false,
                ["DEP003"]),

            new Scenario(
                "gpl-licence-recorded",
                policy.With(Entry("Contoso.Copyleft", "GPL-3.0-only")),
                graph.With(Use("src/Rendlio.Ooxml", "Contoso.Copyleft", "1.0.0")),
                observed,
                RequireNuspec: false,
                ["DEP005"]),

            new Scenario(
                "licence-outside-allow-list",
                policy.With(Entry("Contoso.Weak", "EPL-2.0")),
                graph.With(Use("src/Rendlio.Ooxml", "Contoso.Weak", "1.0.0")),
                observed,
                RequireNuspec: false,
                ["DEP004"]),

            // The pin surface needs its own licence scenarios, not just the id one below: a pin
            // appears in no lock file, so nothing in the resolved-graph path can reach it. Round-1
            // review proved this exact case passed the gate before CheckPins ran the licence rules.
            new Scenario(
                "gpl-licence-recorded-on-a-pin-nothing-references",
                policy.With(Entry("Contoso.Copyleft.Pinned", "GPL-3.0-only")),
                graph.WithPins(new PinnedPackage("Contoso.Copyleft.Pinned", "1.0.0")),
                observed,
                RequireNuspec: false,
                ["DEP005"]),

            new Scenario(
                "licence-outside-allow-list-on-a-pin-nothing-references",
                policy.With(Entry("Contoso.Weak.Pinned", "EPL-2.0")),
                graph.WithPins(new PinnedPackage("Contoso.Weak.Pinned", "1.0.0")),
                observed,
                RequireNuspec: false,
                ["DEP004"]),

            new Scenario(
                "allow-list-widened-to-copyleft",
                policy with { AllowedLicences = [.. policy.AllowedLicences, "LGPL-2.1-only"] },
                graph,
                observed,
                RequireNuspec: false,
                ["DEP005"]),

            new Scenario(
                "banned-id-itext",
                policy,
                graph.With(Use("src/Rendlio.Render.Pdf", "iText7", "8.0.5")),
                observed,
                RequireNuspec: false,
                ["DEP003", "DEP006"]),

            new Scenario(
                "banned-id-hyperformula-pinned",
                policy,
                graph.WithPins(new PinnedPackage("HyperFormula", "3.0.0")),
                observed,
                RequireNuspec: false,
                ["DEP003", "DEP006"]),

            new Scenario(
                "banned-id-gpl-in-the-name",
                policy,
                graph.With(Use("tests/Rendlio.Harness", "Contoso.GPL.Bindings", "1.0.0")),
                observed,
                RequireNuspec: false,
                ["DEP003", "DEP006"]),

            new Scenario(
                "test-only-package-in-src",
                policy,
                graph.With(Use("src/Rendlio.Engine", testOnly, "1.0.0")),
                observed,
                RequireNuspec: false,
                ["DEP007"]),

            new Scenario(
                "harness-only-package-in-src",
                policy,
                graph.With(Use("src/Rendlio.Render.Pdf", harnessOnly.Id, "0.0.0")),
                observed,
                RequireNuspec: false,
                ["DEP008"]),

            new Scenario(
                "harness-only-package-in-another-test-project",
                policy,
                graph.With(Use("tests/Rendlio.Ooxml.Tests", harnessOnly.Id, "0.0.0")),
                observed,
                RequireNuspec: false,
                ["DEP008"]),

            new Scenario(
                "harness-only-package-in-the-harness",
                policy,
                graph.With(Use(harnessOnly.Projects[0], harnessOnly.Id, "0.0.0")),
                observed,
                RequireNuspec: false,
                []),

            new Scenario(
                "ci-only-verapdf-as-a-src-dependency",
                policy,
                graph.With(Use("src/Rendlio.Engine", "org.verapdf.verapdf", "1.26.2")),
                observed,
                RequireNuspec: false,
                ["DEP009"]),

            new Scenario(
                "ci-only-verapdf-as-a-test-dependency",
                policy,
                graph.With(Use("tests/Rendlio.Harness", "veraPDF.Cli", "1.26.2")),
                observed,
                RequireNuspec: false,
                ["DEP009"]),

            new Scenario(
                "ci-only-cyclonedx-as-a-tool-dependency",
                policy,
                graph.With(Use("tools/gen-features", "CycloneDX", "6.2.0")),
                observed,
                RequireNuspec: false,
                ["DEP009"]),

            new Scenario(
                "ci-only-tool-listed-as-a-package",
                policy.With(Entry("veraPDF.Validator", "Apache-2.0")),
                graph,
                observed,
                RequireNuspec: false,
                ["DEP009", "DEP010"]),

            new Scenario(
                "package-relicensed-under-gpl",
                policy,
                graph,
                Override(observed, sample.CacheKey, new NuspecLicence("GPL-3.0-only", DeclaresNothing: false)),
                RequireNuspec: false,
                ["DEP011"]),

            new Scenario(
                "package-declares-no-licence-at-all",
                policy,
                graph,
                Override(observed, sample.CacheKey, new NuspecLicence(null, DeclaresNothing: true)),
                RequireNuspec: false,
                ["DEP012"]),

            new Scenario(
                "package-not-restored-so-not-cross-checked",
                policy,
                graph,
                Without(observed, sample.CacheKey),
                RequireNuspec: true,
                ["DEP013"]),

            new Scenario(
                "stale-policy-entry",
                policy.With(Entry("Contoso.Removed", "MIT")),
                graph,
                observed,
                RequireNuspec: false,
                ["DEP010"]),
        ];
    }

    private static string FirstWithRestriction(DependencyPolicy policy, Restriction restriction) =>
        policy.Packages.First(entry => entry.Restriction == restriction).Id;

    private static PolicyPackage Entry(string id, string licence) =>
        new(id, licence, "deliberate self-test fixture — not a real dependency", Restriction.None, [], null);

    private static PackageUse Use(string projectDirectory, string id, string version) =>
        new(projectDirectory, $"{projectDirectory}/packages.lock.json", "net10.0", id, version);

    private static Dictionary<string, NuspecLicence> ObservedFromPolicy(
        DependencyPolicy policy,
        DependencyGraph graph)
    {
        var map = new Dictionary<string, NuspecLicence>(StringComparer.Ordinal);
        foreach (PackageUse use in PolicyEvaluator.DistinctPackages(graph))
        {
            if (policy.Find(use.Id) is { } entry)
            {
                map[use.CacheKey] = new NuspecLicence(entry.Licence, DeclaresNothing: false);
            }
        }

        return map;
    }

    private static Dictionary<string, NuspecLicence> Override(
        IReadOnlyDictionary<string, NuspecLicence> observed,
        string key,
        NuspecLicence licence)
    {
        var copy = new Dictionary<string, NuspecLicence>(observed, StringComparer.Ordinal)
        {
            [key] = licence,
        };
        return copy;
    }

    private static Dictionary<string, NuspecLicence> Without(
        IReadOnlyDictionary<string, NuspecLicence> observed,
        string key)
    {
        var copy = new Dictionary<string, NuspecLicence>(observed, StringComparer.Ordinal);
        copy.Remove(key);
        return copy;
    }

    private static string Render(IReadOnlyList<string> codes) =>
        codes.Count == 0 ? "(no findings)" : string.Join(", ", codes);
}
