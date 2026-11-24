namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// FS-13 §4.2's gate arithmetic, on synthetic score sets.
/// </summary>
/// <remarks>
/// <para>Synthetic and not rendered, deliberately. The bands are RUBRIC §6's and are computed from a
/// file's own findings long before <see cref="NightlyGate"/> sees them — <c>RubricClassifierTests</c>
/// and the <c>spec/fixtures/HARNESS/</c> pairs are where that computation is held. What is under test
/// here is the comparison of two bands, which is a function of four numbers and a date and can
/// therefore be exercised over every shape §4.2 rule 3 names, including the ones no corpus in this
/// repository can produce today.</para>
/// <para>Every row states its own day. FS-13 §4.2 makes waiver expiry a function of the day the run
/// executes on, so a row that took the ambient one would pass or fail with the calendar.</para>
/// </remarks>
public sealed class NightlyGateTests
{
    private const string Rubric = "1.0.0";
    private const string Other = "1.1.0";
    private const string Profile = "ms-fonts";
    private const string Id = "PUB-0001";

    /// <summary>Every worsening FS-13 §4.2 rule 3 names, plus the multi-letter jumps it implies.</summary>
    /// <returns>Baseline band, measured band.</returns>
    public static TheoryData<char, char> Worsenings =>
        new()
        {
            { 'A', 'B' },
            { 'B', 'C' },
            { 'C', 'D' },
            { 'A', 'C' },
            { 'A', 'D' },
            { 'B', 'D' },
        };

    [Theory]
    [MemberData(nameof(Worsenings))]
    public void A_band_letter_worsening_is_a_regression(char baseline, char measured)
    {
        // "A→B, B→C, C→D, or any step spanning more than one letter" (RUBRIC §6). The letters order
        // themselves ordinally, so the multi-letter rows are not a second rule — they are here
        // because a comparison written as three equality tests would pass every one-letter row and
        // silently admit A→D.
        GateResult gate = Evaluate(
            Row(baseline),
            new MeasuredBand(Id, Profile, measured, Criticals(measured)));

        gate.Failed.ShouldBeTrue();
        gate.Regressions.Count.ShouldBe(1);
        gate.Regressions[0].Movement.ShouldBe(BandMovement.Regressed);
        gate.Diagnostics.Select(d => d.Code.Id).ShouldBe(["HRN017"]);
        gate.Diagnostics[0].Message.ShouldContain("baseline " + baseline);
        gate.Diagnostics[0].Message.ShouldContain("measured " + measured);
    }

    [Fact]
    public void A_new_critical_at_the_same_band_is_a_regression()
    {
        // FS-13 §4.2 rule 3's second disjunct, and the only shape where it is not already covered by
        // the letters: band D is "≥ 1 CRITICAL", so a file that goes from one to three moves no
        // letter and has lost fidelity three times over. OPEN-31 carries the reading.
        GateResult gate = Evaluate(
            new BandBaselineEntry(Id, Profile, Rubric, 'D', 1),
            new MeasuredBand(Id, Profile, 'D', 3));

        gate.Failed.ShouldBeTrue();
        gate.Regressions.Count.ShouldBe(1);
        gate.Diagnostics[0].Message.ShouldContain("baseline D (1 CRITICAL)");
        gate.Diagnostics[0].Message.ShouldContain("measured D (3 CRITICAL)");
    }

    [Fact]
    public void A_critical_count_that_falls_at_the_same_band_is_an_improvement()
    {
        // The mirror of the row above, and it has to be an improvement rather than "unchanged": the
        // baseline records the count, so leaving it at 3 would make the next run's fall to 1 look
        // like the same news twice and the next rise from 1 to 3 look like no news at all.
        GateResult gate = Evaluate(
            new BandBaselineEntry(Id, Profile, Rubric, 'D', 3),
            new MeasuredBand(Id, Profile, 'D', 1));

        gate.Failed.ShouldBeFalse();
        gate.Improvements.Count.ShouldBe(1);
        gate.Baseline.Entries.Single().Criticals.ShouldBe(1);
    }

    [Fact]
    public void An_improvement_updates_the_baseline_and_a_regression_does_not()
    {
        // FS-13 §4.2 rule 4 is the whole of the first half. The second is not in rule 4 at all and is
        // the point of testing them together: a regression that ratcheted the baseline down would
        // fail once and pass forever after, which is a gate that erases its own finding.
        GateResult gate = NightlyGate.Evaluate(
            [
                new MeasuredBand("PUB-0001", Profile, 'A', 0),
                new MeasuredBand("PUB-0002", Profile, 'C', 0),
            ],
            Baseline(
                new BandBaselineEntry("PUB-0001", Profile, Rubric, 'B', 0),
                new BandBaselineEntry("PUB-0002", Profile, Rubric, 'A', 0)),
            [],
            Rubric,
            FixedRunClock.DefaultDay);

        gate.Improvements.Single().FileId.ShouldBe("PUB-0001");
        gate.Regressions.Single().FileId.ShouldBe("PUB-0002");
        gate.BaselineMoved.ShouldBeTrue();

        BandBaseline.Find(gate.Baseline, "PUB-0001", Profile).ShouldNotBeNull().Band.ShouldBe('A');
        BandBaseline.Find(gate.Baseline, "PUB-0002", Profile).ShouldNotBeNull().Band.ShouldBe(
            'A',
            "a regression must never ratchet the baseline down to what it measured");
    }

    [Fact]
    public void An_unchanged_band_moves_nothing()
    {
        GateResult gate = Evaluate(Row('B'), new MeasuredBand(Id, Profile, 'B', 0));

        gate.Failed.ShouldBeFalse();
        gate.Rows.Single().Movement.ShouldBe(BandMovement.Unchanged);
        gate.BaselineMoved.ShouldBeFalse("a clean nightly must leave an empty diff");
        gate.Diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public void A_file_the_baseline_has_never_seen_is_recorded_and_is_not_a_regression()
    {
        // The populate path of FS-13 §4.2: the first clean signed run over an empty baseline sees
        // every file this way, and none of them may fail. A gate that read "no baseline" as "worse
        // than nothing" could never be given its first row.
        GateResult gate = NightlyGate.Evaluate(
            [new MeasuredBand(Id, Profile, 'C', 0)],
            Baseline(),
            [],
            Rubric,
            FixedRunClock.DefaultDay);

        gate.Failed.ShouldBeFalse();
        gate.Introduced.Single().FileId.ShouldBe(Id);
        gate.Rows.Single().BaselineBand.ShouldBeNull();
        gate.Baseline.Entries.Single().ShouldBe(new BandBaselineEntry(Id, Profile, Rubric, 'C', 0));
    }

    [Fact]
    public void A_band_recorded_under_another_rubric_version_is_not_comparable()
    {
        // FS-13 §4.2 rule 2 keys the comparison on the rubric version. A band computed under 1.0.0
        // and one computed under 1.1.0 answer two different questions, so the recorded row is read
        // as no baseline at all — and the row below would otherwise be the worst kind of red: a
        // whole-corpus regression on the day a rubric moves, caused by the move.
        GateResult gate = NightlyGate.Evaluate(
            [new MeasuredBand(Id, Profile, 'D', 2)],
            Baseline(new BandBaselineEntry(Id, Profile, Other, 'A', 0)),
            [],
            Rubric,
            FixedRunClock.DefaultDay);

        gate.Failed.ShouldBeFalse();
        gate.Regressions.ShouldBeEmpty();
        gate.RubricChanged.Single().BaselineRubricVersion.ShouldBe(Other);
        gate.Rows.Single().BaselineBand.ShouldBeNull(
            "a non-comparable row must not be presented as something this run was measured against");

        BandBaseline.Find(gate.Baseline, Id, Profile).ShouldNotBeNull()
            .ShouldBe(new BandBaselineEntry(Id, Profile, Rubric, 'D', 2));
    }

    [Fact]
    public void A_live_waiver_suppresses_the_failure_and_nothing_else()
    {
        GateResult gate = Evaluate(
            Row('A'),
            new MeasuredBand(Id, Profile, 'C', 0),
            Waiver(new DateOnly(2026, 12, 31)));

        gate.Failed.ShouldBeFalse();
        gate.Regressions.ShouldBeEmpty();
        gate.WaivedRegressions.Single().Movement.ShouldBe(
            BandMovement.Regressed,
            "a waived regression is still a regression, and the verdict still says so");
        gate.Diagnostics.ShouldBeEmpty();
        gate.BaselineMoved.ShouldBeFalse(
            "a dated, signed suspension must not become a permanent re-baseline");
    }

    [Fact]
    public void A_waiver_is_live_on_its_own_expiry_date_and_dead_the_day_after()
    {
        var expiry = new DateOnly(2026, 6, 30);

        Evaluate(Row('A'), Worse(), Waiver(expiry), expiry).Failed.ShouldBeFalse();
        Evaluate(Row('A'), Worse(), Waiver(expiry), expiry.AddDays(1)).Failed.ShouldBeTrue();
    }

    [Fact]
    public void An_expired_waiver_fails_the_run_again_and_says_that_it_lapsed()
    {
        // "expired waivers fail the run again" (FS-13 §4.2 rule 3). Two diagnostics and not one: the
        // HRN017 is the failure, and the HRN019 beside it is the fact that decides what to do about
        // it — renew the waiver or fix the file. Without the second, a run that had been green for
        // months reddens with no line saying why today is different.
        GateResult gate = Evaluate(
            Row('A'),
            Worse(),
            Waiver(new DateOnly(2026, 1, 31)));

        gate.Failed.ShouldBeTrue();
        gate.Diagnostics.Select(d => d.Code.Id).ShouldBe(["HRN017", "HRN019"]);
        gate.Diagnostics[1].Message.ShouldBe(
            "Waiver for " + Id + " under " + Profile + " expired on 2026-01-31");
    }

    [Fact]
    public void An_expired_waiver_covering_nothing_is_still_reported()
    {
        // Dead config: the file it named is clean now, so nothing fails — and nobody would ever look
        // at the row again if the run said nothing. The point of an expiry date is that somebody
        // looks.
        GateResult gate = Evaluate(
            Row('A'),
            new MeasuredBand(Id, Profile, 'A', 0),
            Waiver(new DateOnly(2026, 1, 31)));

        gate.Failed.ShouldBeFalse();
        gate.Diagnostics.Select(d => d.Code.Id).ShouldBe(["HRN019"]);
    }

    [Fact]
    public void A_waiver_covers_one_profile_and_leaves_the_other_alone()
    {
        // FS-13 §2.5's two profiles are two measurements: a regression under ms-fonts says nothing
        // about ofl-only, so waiving one may not waive the other. Two rows, two rationales, two sets
        // of signatures — which is what the waiver file's own format note says and what this pins.
        GateResult gate = NightlyGate.Evaluate(
            [
                new MeasuredBand(Id, "ms-fonts", 'C', 0),
                new MeasuredBand(Id, "ofl-only", 'C', 0),
            ],
            Baseline(
                new BandBaselineEntry(Id, "ms-fonts", Rubric, 'A', 0),
                new BandBaselineEntry(Id, "ofl-only", Rubric, 'A', 0)),
            [Waiver(new DateOnly(2026, 12, 31))],
            Rubric,
            FixedRunClock.DefaultDay);

        gate.WaivedRegressions.Single().Profile.ShouldBe("ms-fonts");
        gate.Regressions.Single().Profile.ShouldBe("ofl-only");
        gate.Failed.ShouldBeTrue();
    }

    [Fact]
    public void Rows_come_back_ordinal_by_file_then_profile_whatever_order_they_were_measured_in()
    {
        // Two runs over one corpus have to write identical bytes, and the profile legs run in the
        // order the config pins them — so an unsorted verdict would reorder the moment somebody
        // swapped two lines of spec/harness-config.yaml.
        GateResult gate = NightlyGate.Evaluate(
            [
                new MeasuredBand("PUB-0002", "ofl-only", 'A', 0),
                new MeasuredBand("PUB-0001", "ofl-only", 'A', 0),
                new MeasuredBand("PUB-0002", "ms-fonts", 'A', 0),
                new MeasuredBand("PUB-0001", "ms-fonts", 'A', 0),
            ],
            Baseline(),
            [],
            Rubric,
            FixedRunClock.DefaultDay);

        gate.Rows.Select(row => row.FileId + " " + row.Profile).ShouldBe(
            ["PUB-0001 ms-fonts", "PUB-0001 ofl-only", "PUB-0002 ms-fonts", "PUB-0002 ofl-only"],
            ignoreOrder: false);
    }

    [Fact]
    public void An_empty_run_concludes_nothing_and_moves_nothing()
    {
        // Not "everything passed": the caller is what decides whether an empty measurement set is
        // legitimate, and the verb refuses one. What this pins is that the arithmetic invents no
        // verdict of its own from it — no row, no diagnostic, and a baseline it leaves alone.
        GateResult gate = NightlyGate.Evaluate([], Baseline(), [], Rubric, FixedRunClock.DefaultDay);

        gate.Rows.ShouldBeEmpty();
        gate.Diagnostics.ShouldBeEmpty();
        gate.Failed.ShouldBeFalse();
        gate.BaselineMoved.ShouldBeFalse();
    }

    [Fact]
    public void The_day_the_gate_used_is_the_one_it_was_given()
    {
        NightlyGate.Evaluate([], Baseline(), [], Rubric, new DateOnly(2027, 2, 3))
            .AsOf.ShouldBe(new DateOnly(2027, 2, 3));
    }

    [Fact]
    public void Every_diagnostic_this_gate_emits_is_a_row_of_the_fs13_table()
    {
        // HrnTableTests holds Hrn.All against FS-13's own Warning-codes table; this holds the gate to
        // Hrn.All. A code invented at a call site would satisfy neither, but only this one would
        // notice a gate that emitted HRN012 for a band regression.
        string[] emitted =
        [
            .. Evaluate(Row('A'), Worse(), Waiver(new DateOnly(2026, 1, 1)))
                .Diagnostics
                .Select(diagnostic => diagnostic.Code.Id),
        ];

        emitted.ShouldAllBe(code => Hrn.All.Any(row => row.Id == code));
    }

    private static MeasuredBand Worse() => new(Id, Profile, 'C', 0);

    private static BandBaselineEntry Row(char band) =>
        new(Id, Profile, Rubric, band, Criticals(band));

    /// <summary>RUBRIC §6: band D is exactly the files with at least one CRITICAL.</summary>
    private static int Criticals(char band) => band == 'D' ? 1 : 0;

    private static RegressionWaiver Waiver(DateOnly expiry) =>
        new(Id, Profile, "a synthetic rationale", ["A. Maintainer", "B. Maintainer"], expiry);

    private static BandBaselineDocument Baseline(params BandBaselineEntry[] entries) =>
        new(BandBaseline.SupportedVersion, entries);

    private static GateResult Evaluate(
        BandBaselineEntry recorded,
        MeasuredBand measured,
        RegressionWaiver? waiver = null,
        DateOnly? asOf = null) =>
        NightlyGate.Evaluate(
            [measured],
            Baseline(recorded),
            waiver is null ? [] : [waiver],
            Rubric,
            asOf ?? FixedRunClock.DefaultDay);
}
