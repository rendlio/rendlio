using Rendlio.Tools.LicenceGate;

namespace LicenceGate.Tests;

/// <summary>
/// One test per DEP code the evaluator can emit, on a minimal synthetic graph. The gate's own
/// <c>self-test</c> verb proves the same codes fire against the REAL policy and graph; these
/// tests pin the semantics of each code in isolation, so a regression says which rule broke.
/// </summary>
public sealed class PolicyEvaluatorTests
{
    [Fact]
    public void A_clean_graph_produces_no_findings()
    {
        IReadOnlyList<Finding> findings = Evaluate(
            Policy(Entry("Contoso.Fine", "MIT", Restriction.None)),
            Graph(Use("src/Rendlio.Ooxml", "Contoso.Fine")));

        findings.ShouldBeEmpty();
    }

    [Fact]
    public void DEP003_an_unrecorded_resolved_package_fails()
    {
        Codes(Evaluate(Policy(), Graph(Use("src/Rendlio.Ooxml", "Contoso.New")))).ShouldBe(["DEP003"]);
    }

    [Fact]
    public void DEP003_an_unrecorded_pin_fails_even_though_nothing_references_it()
    {
        // Central package management makes the pin the decision point: central transitive pinning
        // means a pin enters the graph as soon as anything in the repo requests that id.
        var graph = new DependencyGraph(
            [Use("src/Rendlio.Ooxml", "Contoso.Fine")],
            [new PinnedPackage("Contoso.Later", "1.0.0")]);

        IReadOnlyList<Finding> findings = Evaluate(
            Policy(Entry("Contoso.Fine", "MIT", Restriction.None)),
            graph);

        Codes(findings).ShouldBe(["DEP003"]);
        findings[0].File.ShouldBe("Directory.Packages.props");
        findings[0].Text.ShouldContain("Contoso.Later");
    }

    [Fact]
    public void DEP004_a_licence_outside_the_allowed_list_fails()
    {
        Codes(Evaluate(
            Policy(Entry("Contoso.Weak", "EPL-2.0", Restriction.None)),
            Graph(Use("src/Rendlio.Ooxml", "Contoso.Weak")))).ShouldBe(["DEP004"]);
    }

    [Theory]
    [InlineData("EPL-2.0", "DEP004")]
    [InlineData("GPL-3.0-only", "DEP005")]
    public void The_licence_rules_reach_a_pin_that_nothing_references(string licence, string expected)
    {
        // Round-1 review found this hole: a pin appears in no lock file, so the resolved-graph path
        // cannot see it, and CheckPins used to check only the id and the entry's existence. A pin
        // carrying a GPL attestation therefore passed the gate — with PdfPig, the repo's only
        // unreferenced pin, as the live instance.
        var graph = new DependencyGraph([], [new PinnedPackage("Contoso.Pinned", "1.0.0")]);

        IReadOnlyList<Finding> findings = Evaluate(
            Policy(Entry("Contoso.Pinned", licence, Restriction.None)),
            graph);

        Codes(findings).ShouldBe([expected]);
        findings[0].File.ShouldBe("Directory.Packages.props");
    }

    [Fact]
    public void A_package_that_is_both_pinned_and_resolved_is_reported_once()
    {
        // The resolved path sees richer evidence (which project's graph, plus the nuspec
        // cross-check), so the pin path skips ids it already covered rather than double-reporting.
        var graph = new DependencyGraph(
            [Use("src/Rendlio.Ooxml", "Contoso.Weak")],
            [new PinnedPackage("Contoso.Weak", "1.0.0")]);

        IReadOnlyList<Finding> findings = Evaluate(Policy(Entry("Contoso.Weak", "EPL-2.0", Restriction.None)), graph);

        Codes(findings).ShouldBe(["DEP004"]);
        findings[0].File.ShouldBe("src/Rendlio.Ooxml/packages.lock.json");
    }

    [Theory]
    [InlineData("GPL-3.0-only")]
    [InlineData("LGPL-2.1-or-later")]
    [InlineData("AGPL-3.0-only")]
    [InlineData("SSPL-1.0")]
    [InlineData("Proprietary")]
    public void DEP005_a_banned_licence_family_fails(string licence)
    {
        Codes(Evaluate(
            Policy(Entry("Contoso.Copyleft", licence, Restriction.None)),
            Graph(Use("src/Rendlio.Ooxml", "Contoso.Copyleft")))).ShouldBe(["DEP005"]);
    }

    [Fact]
    public void DEP005_widening_the_allowed_list_to_a_banned_family_fails()
    {
        DependencyPolicy policy = Policy() with { AllowedLicences = ["MIT", "GPL-3.0-only"] };

        IReadOnlyList<Finding> findings = Evaluate(policy, DependencyGraph.Empty);

        Codes(findings).ShouldBe(["DEP005"]);
        findings[0].File.ShouldBe("spec/dependency-policy.json");
    }

    [Theory]
    [InlineData("iText7")]
    [InlineData("itext7.bouncy-castle-adapter")]
    [InlineData("HyperFormula")]
    [InlineData("Contoso.GPL.Bindings")]
    public void DEP006_a_banned_package_id_fails(string id)
    {
        Codes(Evaluate(Policy(), Graph(Use("src/Rendlio.Ooxml", id)))).ShouldBe(["DEP003", "DEP006"]);
    }

    [Fact]
    public void DEP007_a_not_in_src_package_may_not_reach_a_src_project()
    {
        DependencyPolicy policy = Policy(Entry("Contoso.TestOnly", "MIT", Restriction.NotInSrc));

        Codes(Evaluate(policy, Graph(Use("tests/Rendlio.Ooxml.Tests", "Contoso.TestOnly")))).ShouldBeEmpty();
        Codes(Evaluate(policy, Graph(Use("src/Rendlio.Ooxml", "Contoso.TestOnly")))).ShouldBe(["DEP007"]);
    }

    [Fact]
    public void DEP008_a_projects_only_package_may_appear_nowhere_else()
    {
        DependencyPolicy policy = Policy(
            Entry("PdfPig", "Apache-2.0", Restriction.ProjectsOnly, ["tests/Rendlio.Harness"]));

        Codes(Evaluate(policy, Graph(Use("tests/Rendlio.Harness", "PdfPig")))).ShouldBeEmpty();
        Codes(Evaluate(policy, Graph(Use("tests/Rendlio.Ooxml.Tests", "PdfPig")))).ShouldBe(["DEP008"]);
        Codes(Evaluate(policy, Graph(Use("src/Rendlio.Render.Pdf", "PdfPig")))).ShouldBe(["DEP008"]);
    }

    [Theory]
    [InlineData("src/Rendlio.Engine", true)]
    [InlineData("tests/Rendlio.Harness", false)]
    [InlineData("tools/gen-features", false)]
    public void DEP009_a_ci_only_tool_may_never_be_a_dependency(string project, bool namesSrc)
    {
        IReadOnlyList<Finding> findings = Evaluate(Policy(), Graph(Use(project, "org.verapdf.verapdf")));

        Codes(findings).ShouldBe(["DEP009"]);
        findings[0].Text.Contains("would ship to consumers", StringComparison.Ordinal).ShouldBe(namesSrc);
    }

    [Fact]
    public void DEP010_a_policy_entry_for_a_package_nothing_uses_fails()
    {
        Codes(Evaluate(Policy(Entry("Contoso.Removed", "MIT", Restriction.None)), DependencyGraph.Empty))
            .ShouldBe(["DEP010"]);
    }

    [Fact]
    public void DEP011_a_relicensed_package_fails_even_though_the_policy_still_says_MIT()
    {
        PackageUse use = Use("src/Rendlio.Ooxml", "Contoso.Relicensed");

        IReadOnlyList<Finding> findings = Evaluate(
            Policy(Entry("Contoso.Relicensed", "MIT", Restriction.None)),
            Graph(use),
            observed: new Dictionary<string, NuspecLicence>(StringComparer.Ordinal)
            {
                [use.CacheKey] = new NuspecLicence("GPL-3.0-only", DeclaresNothing: false),
            });

        Codes(findings).ShouldBe(["DEP011"]);
    }

    [Fact]
    public void DEP011_does_not_fire_when_the_recorded_licence_is_one_disjunct_of_a_dual_licence()
    {
        PackageUse use = Use("src/Rendlio.Ooxml", "Contoso.Dual");

        IReadOnlyList<Finding> findings = Evaluate(
            Policy(Entry("Contoso.Dual", "MIT", Restriction.None)),
            Graph(use),
            observed: new Dictionary<string, NuspecLicence>(StringComparer.Ordinal)
            {
                [use.CacheKey] = new NuspecLicence("Apache-2.0 OR MIT", DeclaresNothing: false),
            });

        findings.ShouldBeEmpty();
    }

    [Fact]
    public void DEP012_a_package_that_declares_no_licence_at_all_fails()
    {
        PackageUse use = Use("src/Rendlio.Ooxml", "Contoso.Silent");

        IReadOnlyList<Finding> findings = Evaluate(
            Policy(Entry("Contoso.Silent", "MIT", Restriction.None)),
            Graph(use),
            observed: new Dictionary<string, NuspecLicence>(StringComparer.Ordinal)
            {
                [use.CacheKey] = new NuspecLicence(null, DeclaresNothing: true),
            });

        Codes(findings).ShouldBe(["DEP012"]);
    }

    [Fact]
    public void DEP013_only_fires_when_the_cross_check_is_demanded()
    {
        DependencyPolicy policy = Policy(Entry("Contoso.Fine", "MIT", Restriction.None));
        DependencyGraph graph = Graph(Use("src/Rendlio.Ooxml", "Contoso.Fine"));

        Codes(Evaluate(policy, graph)).ShouldBeEmpty();
        Codes(Evaluate(policy, graph, requireNuspec: true)).ShouldBe(["DEP013"]);
    }

    [Fact]
    public void Findings_are_ordered_deterministically_by_file_then_code()
    {
        IReadOnlyList<Finding> findings = Evaluate(
            Policy(),
            Graph(
                Use("tests/Rendlio.Ooxml.Tests", "Contoso.B"),
                Use("src/Rendlio.Ooxml", "iText7"),
                Use("src/Rendlio.Ooxml", "Contoso.A")));

        findings
            .Select(finding => (finding.File, finding.Code))
            .ShouldBe(
            [
                ("src/Rendlio.Ooxml/packages.lock.json", "DEP003"),
                ("src/Rendlio.Ooxml/packages.lock.json", "DEP003"),
                ("src/Rendlio.Ooxml/packages.lock.json", "DEP006"),
                ("tests/Rendlio.Ooxml.Tests/packages.lock.json", "DEP003"),
            ]);
    }

    private static IReadOnlyList<Finding> Evaluate(
        DependencyPolicy policy,
        DependencyGraph graph,
        Dictionary<string, NuspecLicence>? observed = null,
        bool requireNuspec = false,
        VendoredInventory? vendored = null) =>
        PolicyEvaluator.Evaluate(
            policy,
            graph,
            observed ?? new Dictionary<string, NuspecLicence>(StringComparer.Ordinal),
            requireNuspec,
            vendored ?? VendoredInventory.Empty,
            NativeInventory.Empty);

    private static string[] Codes(IEnumerable<Finding> findings) => [.. findings.Select(finding => finding.Code)];

    private static DependencyPolicy Policy(params PolicyPackage[] packages) =>
        new(
            ["Apache-2.0", "BSD-2-Clause", "BSD-3-Clause", "MIT", "OFL-1.1"],
            ["AGPL-*", "GPL-*", "LGPL-*", "Proprietary", "SSPL-*"],
            ["*GPL*", "HyperFormula*", "iText*"],
            [new CiOnlyTool("veraPDF", ["*verapdf*"], "GPL-3.0-or-later", "FS-00 §5: CI-only", null)],
            [],
            [],
            packages);

    private static PolicyPackage Entry(
        string id,
        string licence,
        Restriction restriction,
        IReadOnlyList<string>? projects = null) =>
        new(id, licence, "test fixture evidence", restriction, projects ?? [], null);

    private static DependencyGraph Graph(params PackageUse[] uses) => new(uses, []);

    private static PackageUse Use(string project, string id) =>
        new(project, $"{project}/packages.lock.json", "net10.0", id, "1.0.0");
}
