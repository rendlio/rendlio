using System.Globalization;
using System.Text;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// <c>harness coverage</c> — FS-13 §1.7's M1 row: every <c>milestone: M1</c> feature tagged in at
/// least three corpus files, satisfied by the public tier alone.
/// </summary>
/// <remarks>
/// The registry these run against is the committed one, not a stand-in: the rule is stated over
/// <c>spec/features.yaml</c>, and a suite that invented its own registry would prove the arithmetic
/// and nothing about the gate. That is why the satisfied case below tags every M1 id it reads out of
/// the real file rather than a handful chosen here — it is the only way the pass arm exists at all
/// while the corpus is empty.
/// </remarks>
public sealed class CoverageTests
{
    /// <summary>Every <c>milestone: M1</c> id in the committed registry, ordinal.</summary>
    private static readonly string[] M1Features =
    [
        .. FeatureRegistry.Load(TestCorpus.RepoRoot).Milestones
            .Where(entry => string.Equals(entry.Milestone, CoverageMatrix.Milestone, StringComparison.Ordinal))
            .Select(entry => entry.Id)
            .Order(StringComparer.Ordinal),
    ];

    /// <summary>
    /// The committed redacted index's row count — the confidential number <c>coverage</c> prints in
    /// its verdict when the corpus root is overridden, because off the registered store that file is
    /// the only thing a run can see (FS-13 §1.6).
    /// </summary>
    /// <remarks>
    /// Read rather than pinned. The index was empty until the first batch landed on 2026-12-04
    /// (RE-1275), and a literal here would red every later batch on a test about the PUBLIC tier —
    /// which is the only tier §1.7's verdict is judged on. Where a case needs the number to
    /// discriminate something, it says so at the assertion.
    /// </remarks>
    /// <returns>The row count, as the verdict line spells it.</returns>
    private static string CommittedIndexRows() =>
        ConfidentialIndex.Load(TestCorpus.RepoRoot).Entries
            .ShouldNotBeNull("the committed index must read, or every count below is a guess.")
            .Count.ToString(CultureInfo.InvariantCulture);

    [Fact]
    public void The_registry_has_m1_features_to_measure()
    {
        // Self-check. An empty set would make every assertion below pass over nothing — and the
        // satisfied case would "cover" a milestone with no features in it.
        M1Features.ShouldNotBeEmpty();
        M1Features.ShouldContain("F-NUM-locale");
    }

    [Fact]
    public void A_feature_under_three_public_files_is_a_gap_and_the_run_fails()
    {
        using var corpus = new TestCorpus();
        corpus.WriteValidPublicEntry("PUB-0001");
        corpus.WriteValidPublicEntry("PUB-0002");

        ToolRun run = corpus.Coverage();

        // Exit 1 on any gap. HRN007 is warn severity — that is about the diagnostic, not about the
        // verdict: FS-13 §4.2 names coverage as a gate failure and §1.7 has the check blocking every
        // milestone gate review until it is clean.
        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Stderr.ShouldContain("HRN007: Coverage gap: F-NUM-locale tagged in 2 corpus files (<3)");
    }

    [Fact]
    public void Three_public_files_satisfy_the_rule_for_that_feature()
    {
        using var corpus = new TestCorpus();
        for (int index = 1; index <= CoverageMatrix.MinimumFiles; index++)
        {
            corpus.WriteValidPublicEntry("PUB-000" + index);
        }

        ToolRun run = corpus.Coverage("--report", corpus.ReportPath);

        // Still a gate failure — the other 100-odd M1 features are untagged — but not for this one.
        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Stderr.ShouldNotContain("Coverage gap: F-NUM-locale");
        corpus.Report().ShouldContain(
            "\"featureId\": \"F-NUM-locale\",\n      \"publicFiles\": 3,\n      \"confidentialFiles\": 0,"
                + "\n      \"satisfied\": true");
    }

    [Fact]
    public void A_corpus_covering_every_m1_feature_passes()
    {
        using var corpus = new TestCorpus();
        for (int index = 1; index <= CoverageMatrix.MinimumFiles; index++)
        {
            byte[] workbook = Encoding.UTF8.GetBytes("covering workbook " + index);
            corpus.Write(
                CorpusScanner.PublicTierDirectory,
                "PUB-000" + index,
                TestCorpus.ValidSidecar("PUB-000" + index, TestCorpus.Hash(workbook), "S", M1Features),
                workbook);
        }

        ToolRun run = corpus.Coverage("--report", corpus.ReportPath);

        run.ExitCode.ShouldBe(Program.ExitPass);
        run.Stderr.ShouldBeEmpty();
        run.Stdout.ShouldContain(
            "at milestone M1 tagged in ≥ 3 public-tier files, over 3 public and "
                + CommittedIndexRows() + " confidential");
        corpus.Report().ShouldContain("\"gaps\": 0");
    }

    [Fact]
    public void A_tag_no_registry_entry_declares_is_hrn006_and_fails_the_run()
    {
        using var corpus = new TestCorpus();
        byte[] workbook = Encoding.UTF8.GetBytes("one workbook");
        corpus.Write(
            CorpusScanner.PublicTierDirectory,
            "PUB-0001",
            TestCorpus.ValidSidecar("PUB-0001", TestCorpus.Hash(workbook), "S", "F-LAY-invented"), // registry:ignore
            workbook);

        ToolRun run = corpus.Coverage("--report", corpus.ReportPath);

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Codes.ShouldContain("HRN006");

        // The report names the feature and not the file that carried it: a confidential file's
        // unknown tag has to be reportable without the file appearing in an artefact (FS-13 §1.6).
        string report = corpus.Report();
        report.ShouldContain("\"unknownTags\": [\n    \"F-LAY-invented\"\n  ]"); // registry:ignore
        report.ShouldNotContain("PUB-0001");
    }

    [Fact]
    public void A_sidecar_that_does_not_read_fails_the_run_rather_than_shrinking_the_corpus()
    {
        using var corpus = new TestCorpus();
        corpus.Write(CorpusScanner.PublicTierDirectory, "PUB-0001", "id: [", [1, 2, 3]);

        ToolRun run = corpus.Coverage();

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Codes.ShouldContain("HRN005");
        run.Stderr.ShouldContain("cannot be counted");
        run.Stderr.ShouldContain("run harness validate");
    }

    [Fact]
    public void The_confidential_tier_is_counted_through_the_index_and_never_off_the_disk()
    {
        // Two sources for one count would eventually disagree, and the disagreement would be
        // invisible. The tier directory is deliberately not scanned, so an entry sitting in it
        // contributes nothing — and, not being named anywhere, trips no isolation guard either.
        using var corpus = new TestCorpus();
        corpus.WriteValidPublicEntry("PUB-0001");
        byte[] workbook = Encoding.UTF8.GetBytes("a confidential workbook");
        corpus.Write(
            CorpusScanner.ConfidentialTierDirectory,
            "CNF-0001",
            TestCorpus.ValidSidecar("CNF-0001", TestCorpus.Hash(workbook)),
            workbook);

        ToolRun run = corpus.Coverage("--report", corpus.ReportPath);

        run.ExitCode.ShouldBe(Program.ExitGateFailure);

        // The committed index's row count, and not one more: the entry written above sits in the
        // tier directory of the corpus under test, so a run that scanned the disk as well would
        // print one more than this. That is what makes reading the index here discriminating rather
        // than circular — the two sources differ by exactly the file this test planted.
        run.Stdout.ShouldContain("over 1 public and " + CommittedIndexRows() + " confidential");
        corpus.Report().ShouldNotContain("CNF-");
    }

    [Fact]
    public void An_index_entry_counts_towards_the_matrix_but_never_towards_the_m1_verdict()
    {
        // Driven through the matrix directly, with rows this test wrote: the committed index has
        // carried the first batch since 2026-12-04 (RE-1275), and a test that read it instead would
        // measure whichever batch landed last rather than the accounting rule.
        using var corpus = new TestCorpus();
        corpus.WriteValidPublicEntry("PUB-0001");

        CoverageMatrix.Result result = CoverageMatrix.Compute(
            CorpusScanner.Scan(corpus.Root),
            store: null,
            [
                new ConfidentialIndexEntry("CNF-0001", SizeClass.M, "de-DE", ["F-NUM-locale"]),
                new ConfidentialIndexEntry("CNF-0002", SizeClass.M, "de-DE", ["F-NUM-locale"]),
            ],
            FeatureRegistry.Load(TestCorpus.RepoRoot).Milestones);

        FeatureCoverage row = result.Rows.Single(candidate =>
            string.Equals(candidate.FeatureId, "F-NUM-locale", StringComparison.Ordinal));

        row.PublicFiles.ShouldBe(1);
        row.ConfidentialFiles.ShouldBe(2);
        row.TotalFiles.ShouldBe(3);
        row.Satisfied.ShouldBeFalse(
            "§1.7: the public tier alone must satisfy the M1 rule, so the scoreboard is reproducible "
                + "from public data.");
    }

    [Fact]
    public void A_tag_listed_twice_in_one_sidecar_is_one_file()
    {
        // §1.7 counts files, not tags. `harness validate` owns what a duplicated tag means for the
        // sidecar; here it must not become a second file that does not exist.
        using var corpus = new TestCorpus();
        byte[] workbook = Encoding.UTF8.GetBytes("one workbook");
        corpus.Write(
            CorpusScanner.PublicTierDirectory,
            "PUB-0001",
            TestCorpus.ValidSidecar(
                "PUB-0001", TestCorpus.Hash(workbook), "S", "F-NUM-locale", "F-NUM-locale"),
            workbook);

        ToolRun run = corpus.Coverage();

        run.Stderr.ShouldContain("HRN007: Coverage gap: F-NUM-locale tagged in 1 corpus files (<3)");
    }

    [Fact]
    public void The_gap_report_is_the_same_bytes_on_a_second_run()
    {
        using var corpus = new TestCorpus();
        corpus.WriteValidPublicEntry("PUB-0001");

        corpus.Coverage("--report", corpus.ReportPath);
        string first = corpus.Report();
        corpus.Coverage("--report", corpus.ReportPath);

        corpus.Report().ShouldBe(first);
        first.ShouldContain("\"milestone\": \"M1\"");
        first.ShouldContain("\"minimumFiles\": 3");
        first.ShouldEndWith("}\n");
    }

    [Fact]
    public void The_m4_and_m5_rows_of_the_table_are_not_measured_yet()
    {
        // §1.7 extends the rule at M4 (M1S + M4 ids) and M5. Writing them now would mean a gate
        // failing today for a requirement that is not due, which is how a gate gets switched off.
        CoverageMatrix.Milestone.ShouldBe("M1");

        CoverageMatrix.Result result = CoverageMatrix.Compute(
            CorpusScanner.Scan(Path.Combine(
                Path.GetTempPath(),
                "rh-absent-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture))),
            store: null,
            [],
            FeatureRegistry.Load(TestCorpus.RepoRoot).Milestones);

        result.Rows.Select(row => row.FeatureId).ShouldBe(M1Features, ignoreOrder: false);
    }
}
