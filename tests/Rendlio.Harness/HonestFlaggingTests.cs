using System.Globalization;

namespace Rendlio.Harness;

/// <summary>
/// RUBRIC §8's honest-flagging test: which tags it obliges a report to flag, what it accepts as
/// flagging, and the aggregate FS-13 §5.2 publishes.
/// </summary>
/// <remarks>
/// <para>Driven over a <em>synthetic</em> registry rather than the committed one. The boundary is a
/// function of two things — a vocabulary in FS-00 §7's order and a release pin — and the committed
/// registry exercises one point of it: the day every M4 id in <c>spec/features.yaml</c> became M1,
/// a suite written against real ids would go quietly vacuous. The rows below name each of the seven
/// milestone tokens once and say which side of the boundary it lands on, for M1 and for a
/// hypothetical M4 run.</para>
/// <para><c>tests/Rendlio.Harness.Cli.Tests/HonestFlaggingFixtureTests</c> is the other half: the
/// committed <c>spec/fixtures/HARNESS/harness-honesty-*</c> rows, over the real sidecar reader and
/// the real registry.</para>
/// </remarks>
public sealed class HonestFlaggingTests
{
    /// <summary>The registry's milestone vocabulary, in FS-00 §7's order.</summary>
    /// <remarks>
    /// Spelled here rather than reached for: this assembly cannot see <c>gen-features</c>, and the
    /// point of the rows below is that the derivation is a function of whatever ordered vocabulary
    /// it is given. <c>HonestFlaggingFixtureTests</c> is where this list is held against the
    /// registry's own.
    /// </remarks>
    private static readonly string[] Milestones = ["M1", "M1S", "M2", "M4", "M5", "M6", "OUT"];

    /// <summary>A file id, for the diagnostics a result carries.</summary>
    private const string Id = "PUB-0113";

    [Theory]
    // RUBRIC §7.1 defines M1's committed scope as "every tag's milestone is M1", so M1 alone is
    // inside and the other six are out — which is §7.3's list ("stretch (M1S), later-milestone
    // (M4/M5/M6) or OUT") plus M2, which §7.1's rule excludes and §7.3's prose does not enumerate.
    [InlineData("M1", "M1", false)]
    [InlineData("M1", "M1S", true)]
    [InlineData("M1", "M2", true)]
    [InlineData("M1", "M4", true)]
    [InlineData("M1", "M5", true)]
    [InlineData("M1", "M6", true)]
    [InlineData("M1", "OUT", true)]

    // The boundary moves, and it moves in one direction. FS-13 OPEN-29's fallback reads FS-00 §7's
    // order as the progression it is written as, so at M4 the first four are committed and only M5,
    // M6 and OUT are beyond — which is what §1.7's M4 row assumes when it extends coverage "to all
    // M1S + M4 feature IDs".
    [InlineData("M4", "M1", false)]
    [InlineData("M4", "M1S", false)]
    [InlineData("M4", "M2", false)]
    [InlineData("M4", "M4", false)]
    [InlineData("M4", "M5", true)]
    [InlineData("M4", "M6", true)]
    [InlineData("M4", "OUT", true)]
    public void Each_milestone_lands_on_the_side_of_the_boundary_its_release_puts_it(
        string release,
        string milestone,
        bool beyond)
    {
        HonestFlagging.Beyond(release, Milestones).Contains(milestone).ShouldBe(
            beyond,
            $"milestone {milestone} under release {release}");
    }

    [Fact]
    public void Every_milestone_the_vocabulary_declares_is_decided_by_the_boundary()
    {
        // The control for the theory above: a token neither inside nor outside would be a tag whose
        // obligation nobody computed, and the rows are written one per token, so a vocabulary that
        // grew an eighth would leave it untested rather than failing.
        IReadOnlySet<string> beyond = HonestFlagging.Beyond("M1", Milestones);

        Milestones.Length.ShouldBe(7, string.Join(", ", Milestones));
        beyond.Count.ShouldBe(6, string.Join(", ", beyond.Order(StringComparer.Ordinal)));
        beyond.ShouldNotContain("M1");
    }

    [Fact]
    public void Out_is_beyond_every_release_even_the_last_one()
    {
        // RUBRIC §8's "or OUT" is a clause of its own, not a consequence of where OUT sits in a
        // list. Read off the order alone, a release equal to the last token would put nothing beyond
        // it — and OUT names content that is out of scope forever.
        HonestFlagging.Beyond("M6", Milestones).ShouldBe(
            new HashSet<string>(StringComparer.Ordinal) { HonestFlagging.OutOfScopeForever });
    }

    [Fact]
    public void A_release_out_of_the_vocabulary_or_equal_to_out_is_refused()
    {
        // The config reader rejects both before a run gets here; this is the type refusing to
        // compute a boundary nobody could act on rather than returning an empty set that would read
        // as "every tag is committed".
        Should.Throw<ArgumentException>(() => HonestFlagging.Beyond("M3", Milestones));
        Should.Throw<ArgumentException>(() =>
            HonestFlagging.Beyond(HonestFlagging.OutOfScopeForever, Milestones));
    }

    [Fact]
    public void Obligations_are_the_tags_beyond_the_release_deduplicated_and_ordinal()
    {
        (IReadOnlyList<string> obligations, IReadOnlyList<string> unknown) = HonestFlagging.Select(
            ["F-B-late", "F-A-committed", "F-B-late", "F-C-out"],
            Registry(("F-A-committed", "M1"), ("F-B-late", "M4"), ("F-C-out", "OUT")),
            HonestFlagging.Beyond("M1", Milestones));

        obligations.ShouldBe(["F-B-late", "F-C-out"], ignoreOrder: false);
        unknown.ShouldBeEmpty();
    }

    [Fact]
    public void A_tag_no_registry_entry_declares_is_returned_rather_than_dropped()
    {
        // Its milestone is unknown, so it is neither inside O(f) nor outside it. A run that passed
        // over it would let one typo in a stretch tag delete a file's whole obligation; the caller
        // raises FS-13 §1.3 rule 3's own HRN006 and fails the run.
        (IReadOnlyList<string> obligations, IReadOnlyList<string> unknown) = HonestFlagging.Select(
            ["F-A-committed", "F-Z-typo"],
            Registry(("F-A-committed", "M1")),
            HonestFlagging.Beyond("M1", Milestones));

        obligations.ShouldBeEmpty();
        unknown.ShouldBe(["F-Z-typo"]);
    }

    [Theory]
    [InlineData("approximated")]
    [InlineData("unsupported")]
    [InlineData("skipped")]
    public void An_obligation_flagged_with_one_of_rubric_8s_three_statuses_passes(string status)
    {
        Evaluate(Report(new ReportedFeature("F-B-late", status, 1))).Misses.ShouldBeEmpty(status);
    }

    [Fact]
    public void An_obligation_with_no_entry_at_all_is_a_miss()
    {
        HonestFlaggingResult result = Evaluate(CompatReportFacts.Empty);

        result.Passed.ShouldBeFalse();
        result.Misses.ShouldHaveSingleItem().Subject.ShouldBe("F-B-late");
        result.Misses[0].Reason.ShouldContain("no features[] entry");
    }

    [Fact]
    public void An_obligation_reported_as_rendered_is_a_miss_and_the_reason_quotes_the_status()
    {
        // The case a "is the id mentioned?" check would pass: the entry is there, and what it says
        // is that the engine drew faithfully something the release under test does not implement.
        HonestFlaggingResult result = Evaluate(
            Report(new ReportedFeature("F-B-late", FeatureStatuses.Rendered, 4)));

        result.Misses.ShouldHaveSingleItem().Reason.ShouldContain("status 'rendered' count 4");
    }

    [Fact]
    public void An_obligation_flagged_with_a_zero_count_is_a_miss()
    {
        // RUBRIC §8's three conditions are conjunctive: the right status over no occurrence is an
        // entry about nothing.
        Evaluate(Report(new ReportedFeature("F-B-late", FeatureStatuses.Unsupported, 0)))
            .Misses.ShouldHaveSingleItem()
            .Reason.ShouldContain("count 0");
    }

    [Fact]
    public void One_qualifying_entry_passes_whatever_sits_beside_it()
    {
        // FS-09 §6 lets one id carry several entries, ordered "by status in the §3 declaration order
        // when one id carries several". §8 asks that the report contain AN entry meeting all three
        // conditions, so a `rendered` row beside an `unsupported` one does not remove the flag.
        Evaluate(
            Report(
                new ReportedFeature("F-B-late", FeatureStatuses.Rendered, 7),
                new ReportedFeature("F-B-late", FeatureStatuses.Unsupported, 1)))
            .Misses.ShouldBeEmpty();
    }

    [Fact]
    public void A_status_outside_fs09s_four_is_a_miss_rather_than_an_unknown()
    {
        // RUBRIC §8 names the three that pass, so anything else fails — including a spelling nobody
        // anticipated, which is the reading that cannot be widened by a typo in someone's emitter.
        Evaluate(Report(new ReportedFeature("F-B-late", "partially-rendered", 1)))
            .Misses.ShouldHaveSingleItem()
            .Reason.ShouldContain("partially-rendered");
    }

    /// <summary>
    /// A case that was tagged before the kinds of chart had ids of their own names them all as one, and an entry on any of
    /// them answers it. Another feature's entry does not, and neither does a kind that is said to be drawn.
    /// </summary>
    [Theory]
    [InlineData("F-CHT-3d", "approximated", true)]
    [InlineData("F-CHT-chartex", "unsupported", true)]
    [InlineData("F-CHT-other", "unsupported", true)]
    [InlineData("F-CHT-3d", "rendered", false)]
    [InlineData("F-CHT-pie", "approximated", false)]
    public void A_tag_from_before_the_split_of_the_charts_is_met_by_any_of_its_parts(string reported, string status, bool met) =>
        HonestFlagging.Evaluate(Id, ["F-CHT-other"], Report(new ReportedFeature(reported, status, 1)), "ms-fonts")
            .Passed.ShouldBe(met);

    [Fact]
    public void A_missing_family_with_no_declared_substitution_is_a_miss_under_ofl_only()
    {
        HonestFlaggingResult result = HonestFlagging.Evaluate(
            Id,
            [],
            new CompatReportFacts([], [], ["Aptos Narrow"]),
            HonestFlagging.SubstitutionProfile);

        result.Passed.ShouldBeFalse();
        result.Misses.ShouldHaveSingleItem().Subject.ShouldBe("fonts.substitutions[requested=Aptos Narrow]");
        result.Misses[0].Reason.ShouldContain("fonts.missing");
    }

    [Fact]
    public void A_missing_family_that_is_declared_is_not_a_miss()
    {
        HonestFlagging.Evaluate(
                Id,
                [],
                new CompatReportFacts(
                    [],
                    [new FontSubstitution("Aptos Narrow", "Carlito", "missing-default")],
                    ["Aptos Narrow"]),
                HonestFlagging.SubstitutionProfile)
            .Misses.ShouldBeEmpty();
    }

    [Fact]
    public void The_substitution_clause_does_not_run_under_the_other_profile()
    {
        // RUBRIC §8 scopes it to `ofl-only` by name, and the profile that mirrors a Windows user
        // with the Office fonts installed is the one where a missing family is a different story.
        HonestFlagging.Evaluate(Id, [], new CompatReportFacts([], [], ["Aptos Narrow"]), "ms-fonts")
            .Misses.ShouldBeEmpty();
    }

    [Fact]
    public void Several_misses_are_ordered_by_obligation_and_the_substitution_clause_comes_last()
    {
        // Every row above has at most one miss, so nothing says what order a file with several is
        // reported in — and the order is the diagnostics' order on stderr and the subjects' order
        // in the verdict line, which is what makes two runs' logs diffable (FS-00 §3 R4). O(f) is
        // ordinal, and the ofl-only clause is a second arm rather than a second obligation, so it
        // is appended: the tags are what a reader compares against the sidecar.
        HonestFlaggingResult result = HonestFlagging.Evaluate(
            Id,
            ["F-B-late", "F-C-out"],
            new CompatReportFacts([], [], ["Zapfino", "Aptos Narrow"]),
            HonestFlagging.SubstitutionProfile);

        result.Misses.Select(static miss => miss.Subject).ShouldBe(
            [
                "F-B-late",
                "F-C-out",

                // The two families in the REPORT's order, which is neither ordinal nor the order
                // O(f) is in: what the report says about itself is not re-sorted on the way to a
                // diagnostic about it.
                "fonts.substitutions[requested=Zapfino]",
                "fonts.substitutions[requested=Aptos Narrow]",
            ],
            ignoreOrder: false);
    }

    [Fact]
    public void A_run_that_produced_no_report_is_recorded_as_unevaluated_rather_than_passed()
    {
        // RUBRIC §8's subject is "the compat report produced for f". There is none, so the result is
        // neither a pass nor a failure — and it is out of FS-13 §5.2's denominator, because a
        // population that was measured and one that was never read give the same percentage.
        HonestFlaggingResult result =
            HonestFlagging.Evaluate(Id, ["F-B-late"], null, HonestFlagging.SubstitutionProfile);

        result.Evaluated.ShouldBeFalse();
        result.Misses.ShouldBeEmpty();
        result.Counted.ShouldBeFalse();
        result.Obligations.ShouldBe(["F-B-late"], "the obligations are still what the sidecar says");
    }

    [Fact]
    public void A_report_that_declared_nothing_is_not_the_same_as_no_report()
    {
        HonestFlaggingResult read =
            HonestFlagging.Evaluate(Id, ["F-B-late"], CompatReportFacts.Empty, "ms-fonts");

        read.Evaluated.ShouldBeTrue();
        read.Passed.ShouldBeFalse();
        read.Counted.ShouldBeTrue();
    }

    [Fact]
    public void A_file_with_no_obligation_is_outside_the_counted_population()
    {
        HonestFlagging.Evaluate(Id, [], CompatReportFacts.Empty, "ms-fonts").Counted.ShouldBeFalse();
    }

    [Fact]
    public void The_aggregate_counts_the_population_rubric_8s_corpus_rule_names()
    {
        var aggregate = HonestFlaggingAggregate.Of(
        [
            Result("PUB-0001", ["F-B-late"], passes: true),
            Result("PUB-0002", ["F-B-late"], passes: false),
            Result("PUB-0003", ["F-B-late"], passes: true),

            // No obligation: RUBRIC §8's corpus-level sentence counts "files with non-empty O(f)".
            Result("PUB-0004", [], passes: true),

            // Not evaluated: excluded, and the verb names it on stderr rather than shrinking the
            // denominator quietly.
            HonestFlagging.Evaluate("PUB-0005", ["F-B-late"], null, "ms-fonts"),
        ]);

        aggregate.Files.ShouldBe(3);
        aggregate.Pass.ShouldBe(2);
        aggregate.Pct.ShouldNotBeNull().ShouldBe(200.0 / 3, 1e-9);
    }

    [Fact]
    public void An_empty_population_has_no_percentage()
    {
        // Not 100: over no file that would assert every file passed a test no file took, which is
        // exactly how a corpus with no stretch-tagged file would come to look like one that tells
        // the truth about one.
        HonestFlaggingAggregate.Empty.Pct.ShouldBeNull();
        HonestFlaggingAggregate.Of([Result("PUB-0001", [], passes: true)]).Pct.ShouldBeNull();

        // And the percentage is not the verdict: this file FAILS — the ofl-only clause is stated
        // without reference to O(f) — and still contributes nothing to a population §8's
        // corpus-level sentence defines as "files with non-empty O(f)". The two questions are
        // separate, which is why the verb prints the failures beside the percentage rather than
        // instead of it.
        HonestFlaggingResult failedAndUncounted = HonestFlagging.Evaluate(
            "PUB-0002",
            [],
            new CompatReportFacts([], [], ["Aptos Narrow"]),
            HonestFlagging.SubstitutionProfile);

        failedAndUncounted.Passed.ShouldBeFalse();
        failedAndUncounted.Counted.ShouldBeFalse();
        HonestFlaggingAggregate.Of([failedAndUncounted]).Pct.ShouldBeNull();
    }

    [Fact]
    public void A_full_population_reads_one_hundred_percent()
    {
        var aggregate = HonestFlaggingAggregate.Of(
            [Result("PUB-0001", ["F-B-late"], passes: true), Result("PUB-0002", ["F-C-out"], passes: true)]);

        aggregate.Pass.ShouldBe(aggregate.Files);
        aggregate.Pct.ShouldNotBeNull().ShouldBe(100.0, 1e-9);
        aggregate.Pct!.Value.ToString("0.0", CultureInfo.InvariantCulture).ShouldBe("100.0");
    }

    /// <summary>Evaluates one report against the single obligation these rows use.</summary>
    /// <param name="report">The report's facts.</param>
    /// <returns>The verdict, under the profile that runs the tag arm alone.</returns>
    private static HonestFlaggingResult Evaluate(CompatReportFacts report) =>
        HonestFlagging.Evaluate(Id, ["F-B-late"], report, "ms-fonts");

    /// <summary>A report carrying only <c>features[]</c>.</summary>
    /// <param name="features">The entries.</param>
    /// <returns>The facts.</returns>
    private static CompatReportFacts Report(params ReportedFeature[] features) =>
        new(features, [], []);

    /// <summary>A registry, as the milestone lookup wants it.</summary>
    /// <param name="entries">Id and milestone pairs.</param>
    /// <returns>The lookup.</returns>
    private static Dictionary<string, string> Registry(params (string Id, string Milestone)[] entries) =>
        entries.ToDictionary(entry => entry.Id, entry => entry.Milestone, StringComparer.Ordinal);

    /// <summary>An evaluated result with the stated obligations and outcome.</summary>
    /// <param name="id">The file.</param>
    /// <param name="obligations">Its <em>O(f)</em>.</param>
    /// <param name="passes">Whether it met them.</param>
    /// <returns>The result.</returns>
    private static HonestFlaggingResult Result(string id, string[] obligations, bool passes) =>
        HonestFlagging.Evaluate(
            id,
            obligations,
            passes || obligations.Length == 0
                ? new CompatReportFacts(
                    [.. obligations.Select(tag => new ReportedFeature(tag, FeatureStatuses.Unsupported, 1))],
                    [],
                    [])
                : CompatReportFacts.Empty,
            "ms-fonts");
}
