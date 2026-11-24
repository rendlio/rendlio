namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// FS-13 §1.3 rule 3's input: the set of ids <c>spec/features.yaml</c> declares.
/// </summary>
/// <remarks>
/// The cross-check that matters here compares two independent routes to the same registry — the
/// harness's read through <c>tools/gen-features</c>' loader, and <c>Rendlio.Report.Features</c>,
/// which <c>gen-features</c> generated from the same file and CI keeps in step. If they ever
/// disagree, either the generated file is stale or the loader changed meaning, and a corpus tag
/// rejected for either reason would send whoever read the diagnostic looking in the wrong file.
/// <para>
/// The reference to <c>Rendlio.Report</c> is test-only, and this assertion is one of the three it
/// exists for: the other two are FS-09 §3's status vocabulary
/// (<c>HonestFlaggingFixtureTests</c>) and the shape of the document the harness reads a run's
/// compat report out of (<c>CompatReportContractTests</c>). All three hold one contract from both
/// sides. The tool binds no type from it — <c>HrnTableTests</c> reads the tool assembly's own
/// reference list to say so, which is what keeps an HRN code unable to reach a compat report now
/// that <c>Rendlio.Ooxml</c> puts that assembly within transitive reach.
/// </para>
/// </remarks>
public sealed class FeatureRegistryTests
{
    [Fact]
    public void The_harness_reads_exactly_the_registry_the_engine_generated_its_constants_from()
    {
        FeatureRegistry.Result loaded = FeatureRegistry.Load(TestCorpus.RepoRoot);

        loaded.Findings.ShouldBeEmpty(
            "spec/features.yaml does not load — run gen-features validate; rule 3 cannot be applied "
                + "until it does.");
        IReadOnlySet<string> ids = loaded.Ids.ShouldNotBeNull();

        // Self-check: an empty set would make rule 3 reject every tag and this test pass on nothing.
        ids.Count.ShouldBeGreaterThan(100);

        string[] generatedButUnread =
        [
            .. Report.Features.All.Where(id => !ids.Contains(id)).Order(StringComparer.Ordinal),
        ];

        generatedButUnread.ShouldBeEmpty(
            "The engine's generated Features.All names ids the harness's read of spec/features.yaml "
                + "does not. Either src/Rendlio.Report/Features.g.cs is stale (regenerate: dotnet "
                + "run --project tools/gen-features) or the two readers no longer agree on what the "
                + "registry says. Rule 3 would reject a tag that is plainly in the file.");

        // The other direction is legitimately non-empty: the generator emits engine-scoped rows
        // only, while rule 3 says "exists in spec/features.yaml" and so accepts every row. The
        // difference is therefore exactly the `scope: service` rows — asserted rather than allowed,
        // so a narrowed reader cannot hide in the gap.
        int serviceScoped = File.ReadAllText(
                Path.Combine(TestCorpus.RepoRoot, "spec", "features.yaml"))
            .Split('\n')
            .Count(line => line.Contains("scope: service", StringComparison.Ordinal));

        (ids.Count - Report.Features.All.Count).ShouldBe(
            serviceScoped,
            "Every id the harness reads that the generator did not emit must be a `scope: service` "
                + "row of spec/features.yaml.");
    }

    [Fact]
    public void A_tag_the_registry_declares_is_accepted_and_a_near_miss_is_not()
    {
        FeatureRegistry.Result loaded = FeatureRegistry.Load(TestCorpus.RepoRoot);
        IReadOnlySet<string> ids = loaded.Ids.ShouldNotBeNull();

        ids.ShouldContain("F-NUM-locale");
        ids.ShouldNotContain("f-num-locale", "rule 3 is an ordinal check; a case-folded tag is a typo.");

        // The id below is deliberately absent from the registry — that IS the assertion. The
        // trailing token is gen-features' documented per-line escape hatch; without it the REG001
        // reference scan reads this as a real reference to a feature nobody registered.
        ids.ShouldNotContain("F-LAY-invented"); // registry:ignore
    }
}
