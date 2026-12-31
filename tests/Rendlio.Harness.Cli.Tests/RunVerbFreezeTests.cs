using System.Text.Json;
using static Rendlio.Harness.Cli.Tests.RunVerbCorpus;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// The merge freeze of FS-13 §4.2 as a nightly run sets it, keeps it and lifts it, with the waivers and the
/// change of the rubric that move it.
/// </summary>
public sealed class RunVerbFreezeTests
{
    [Fact]
    public async Task A_clean_nightly_lifts_a_freeze_the_previous_one_left()
    {
        // "until the regression is fixed" (FS-13 §4.2 rule 3), mechanised. Without this the marker
        // is a one-way switch somebody has to remember to flip back, which is the class of rule the
        // whole section exists to replace.
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Smoke, SyntheticRepo.NumberTypoPair);
        repo.WriteBaseline(new BandBaselineEntry(Smoke, repo.Profile, repo.RubricVersion, 'A', 0));

        (int first, _, _) = await repo.Run(RunMode.Nightly);
        first.ShouldBe(Program.ExitGateFailure);
        repo.Freeze().Frozen.ShouldBeTrue();

        // The band the run measured, recorded by hand: this is the "legitimately re-approved" arm of
        // rule 3 rather than a fix, and it is the arm a test can produce without a second engine.
        repo.WriteBaseline(new BandBaselineEntry(Smoke, repo.Profile, repo.RubricVersion, 'D', 2));

        (int second, string stdout, string stderr) = await repo.Run(RunMode.Nightly);

        second.ShouldBe(Program.ExitPass, stderr);
        stdout.ShouldContain("merge freeze: off.");
        repo.Freeze().Frozen.ShouldBeFalse();

        // And the last run's issue body is GONE. A checkout keeps its files, and issue.md is the one
        // document a run writes conditionally — so a clean gate that left it behind would have a
        // regression filed whose freeze it had just lifted.
        File.Exists(repo.GateFile(RunMode.Nightly, NightlyRun.IssueFileName)).ShouldBeFalse(
            "a clean nightly must remove the previous run's issue body, not merely stop writing one");
    }

    [Fact]
    public async Task A_green_nightly_that_never_measured_the_frozen_file_keeps_the_freeze()
    {
        // The distinction the row above cannot make: there the frozen file WAS re-measured, so
        // "fixed" and "not looked at" are the same shape to it. FS-13 §4.2 rule 3 lifts a freeze when
        // the regression is FIXED, and a run establishes that for a file only by comparing it.
        //
        // Built as the route actually is, not as a file simply missing from the tree: PUB-0009 IS in
        // the corpus and has no oracle yet, which is HRN002 at *warn* — the file is skipped, the leg
        // is not failed, and the run exits 0. Mid-§2.4 re-baseline, or a partial blob fetch, is
        // exactly this, which is what makes it the ordinary case rather than an exotic one.
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Smoke, SyntheticRepo.IdenticalPair);
        repo.WriteEntry("PUB-0009", SyntheticRepo.IdenticalPair, oracle: false);
        Frozen(repo, new MergeFreezeEntry("PUB-0009", repo.Profile));

        (int exit, string stdout, string stderr) = await repo.Run(RunMode.Nightly);

        exit.ShouldBe(Program.ExitPass, stderr);
        stdout.ShouldContain("merge freeze: ON");
        stdout.ShouldContain("PUB-0009 (" + repo.Profile + ")");
        stdout.ShouldContain("went unmeasured");

        MergeFreezeDocument marker = repo.Freeze();
        marker.Frozen.ShouldBeTrue("a pair nobody looked at cannot have been fixed");
        marker.Files.ShouldBe([new MergeFreezeEntry("PUB-0009", repo.Profile)]);
        marker.Since.ShouldBe(
            new DateOnly(2026, 1, 1),
            "a carried freeze keeps the day it began; re-dating it loses how long main has been shut");
        marker.Reason.ShouldNotBeNull().ShouldContain("did not measure");

        // No issue: this freeze was filed on the night it was recorded, and re-filing it every night
        // a file goes unmeasured would bury the one issue somebody has to act on.
        File.Exists(repo.GateFile(RunMode.Nightly, NightlyRun.IssueFileName)).ShouldBeFalse();

        using var gate = JsonDocument.Parse(repo.ReadGate(RunMode.Nightly, NightlyRun.GateFileName));
        gate.RootElement.GetProperty("carriedFrozen").GetInt32().ShouldBe(1);
        gate.RootElement.GetProperty("frozen").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task A_red_nightly_that_never_measured_the_frozen_file_keeps_the_freeze()
    {
        // The second route, and the one that reads worst in a log: the run FAILS and the old code
        // cleared the marker anyway, because `frozen` followed the gate's own regressions alone. A
        // run that failed and lifted the freeze in the same breath is what this row makes impossible.
        //
        // The red-with-no-band shape here is a confidential entry: the oracle backlog refuses it
        // under HRN008, which fails the leg (exit 1) and produces no band — the same position an
        // errored render leaves a file in, and the one this suite can construct.
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry("CNF-0001", SyntheticRepo.IdenticalPair);
        Frozen(repo, new MergeFreezeEntry("PUB-0009", repo.Profile));

        (int exit, string stdout, string stderr) = await repo.Run(RunMode.Nightly);

        exit.ShouldBe(Program.ExitGateFailure);
        stderr.ShouldContain("HRN008: Confidential file CNF-0001");
        stdout.ShouldContain("merge freeze: ON");
        stdout.ShouldContain("went unmeasured");

        MergeFreezeDocument marker = repo.Freeze();
        marker.Frozen.ShouldBeTrue("a failing run must not lift a freeze it established nothing about");
        marker.Files.ShouldBe([new MergeFreezeEntry("PUB-0009", repo.Profile)]);

        // §1.6 holds over the carry-forward too: the run named a confidential id on stderr and in no
        // document it wrote.
        foreach (string document in Documents(repo, RunMode.Nightly))
        {
            document.ShouldNotContain("CNF-0001");
        }
    }

    [Fact]
    public async Task A_nightly_that_judged_nothing_at_all_leaves_the_marker_untouched()
    {
        // The all-or-nothing guard, which is the OTHER half of the rule and predates the carry: a run
        // that produced no band returns before the writer, so an infrastructure refusal cannot lift a
        // freeze — or write one. Here the single entry has no oracle, so nothing is scorable.
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Smoke, SyntheticRepo.IdenticalPair, oracle: false);
        Frozen(repo, new MergeFreezeEntry("PUB-0009", repo.Profile));

        (int exit, _, _) = await repo.Run(RunMode.Nightly);

        exit.ShouldBe(Program.ExitInfrastructure);
        repo.Freeze().Frozen.ShouldBeTrue();
        File.Exists(repo.GateFile(RunMode.Nightly, NightlyRun.GateFileName)).ShouldBeFalse(
            "a run that judged nothing writes no gate verdict either");
    }

    [Fact]
    public async Task A_nightly_cannot_lift_a_freeze_with_the_file_it_crashed_on()
    {
        // The carry-forward over the crash class, which is the half of FS-13 §4.2 rule 4 a run that
        // returned on the leg's code could never reach. §4.2 rule 4: "a nightly carries forward every
        // pair it did not measure" — and a pair whose render threw is as unmeasured as one whose
        // oracle was never exported. A run that crashed on the file holding the freeze and cleared
        // the marker anyway would let that file lift its own freeze by failing to be measurable.
        //
        // The crashing entry is ALSO the frozen one here, which the two rows above cannot say: there
        // the frozen pair was clean, or absent from the corpus entirely.
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Smoke, SyntheticRepo.IdenticalPair);
        repo.WriteEntry(Crashing, SyntheticRepo.IdenticalPair);
        Frozen(repo, new MergeFreezeEntry(Crashing, repo.Profile));
        repo.ThrowOnRenderOf.Add(Crashing);

        (int exit, string stdout, string stderr) = await repo.Run(RunMode.Nightly);

        exit.ShouldBe(Program.ExitInfrastructure, stderr);
        stdout.ShouldContain("merge freeze: ON");
        stdout.ShouldContain("went unmeasured");

        MergeFreezeDocument marker = repo.Freeze();
        marker.Frozen.ShouldBeTrue("a pair whose render threw has not been shown to be fixed");
        marker.Files.ShouldBe([new MergeFreezeEntry(Crashing, repo.Profile)]);
        marker.Since.ShouldBe(
            new DateOnly(2026, 1, 1),
            "a carried freeze keeps the day it began, whatever stopped this run measuring it");

        // No issue: this freeze was filed the night it was recorded, and a crash is not a new
        // regression to file — the same rule the unmeasured-oracle row holds to.
        File.Exists(repo.GateFile(RunMode.Nightly, NightlyRun.IssueFileName)).ShouldBeFalse();

        // The pair is named under BOTH things that are true of it: carried, and crashed.
        stdout.ShouldContain(
            "could not be measured — FS-13 §3 threw, or the file was still inside it when §3's"
                + " budget expired");

        using var gate = JsonDocument.Parse(repo.ReadGate(RunMode.Nightly, NightlyRun.GateFileName));
        gate.RootElement.GetProperty("carriedFrozen").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task A_freeze_lifts_for_the_pair_it_named_once_that_pair_is_measured_clean()
    {
        // The other direction, so the carry-forward is not just "the freeze never lifts". The frozen
        // pair IS in this corpus and comes back clean, so it leaves the marker — which is rule 3's
        // "until the regression is fixed", earned.
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Smoke, SyntheticRepo.IdenticalPair);
        Frozen(repo, new MergeFreezeEntry(Smoke, repo.Profile));

        (int exit, string stdout, string stderr) = await repo.Run(RunMode.Nightly);

        exit.ShouldBe(Program.ExitPass, stderr);
        stdout.ShouldContain("merge freeze: off.");
        repo.Freeze().Frozen.ShouldBeFalse();
    }

    [Fact]
    public async Task A_recorded_waiver_lifts_the_freeze_the_pair_was_held_by()
    {
        // Rule 3's THIRD ending, and the one no row above reaches: the two lifts already covered are
        // "the regression is fixed" and "the baseline is legitimately re-approved". A waiver lifts a
        // freeze while the pair is STILL regressing, which is a different route through the writer —
        // the row is measured, so nothing carries it forward, and it is waived, so it is not in
        // gate.Regressions either. A Carried that ever narrowed to "rows that did not regress" would
        // silently take this ending away, and only this row would say so.
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Smoke, SyntheticRepo.NumberTypoPair);
        repo.WriteBaseline(new BandBaselineEntry(Smoke, repo.Profile, repo.RubricVersion, 'A', 0));
        Frozen(repo, new MergeFreezeEntry(Smoke, repo.Profile));
        repo.WriteWaivers(
            "version: 1\n"
                + "waivers:\n"
                + "  - id: " + Smoke + "\n"
                + "    profile: " + repo.Profile + "\n"
                + "    rationale: the oracle re-export is queued behind the rig window\n"
                + "    approvers:\n"
                + "      - A. Maintainer\n"
                + "      - B. Maintainer\n"
                + "    expiry: 2026-06-30\n");

        (int exit, string stdout, string stderr) =
            await repo.Run(RunMode.Nightly, FixedRunClock.On(2026, 6, 30));

        exit.ShouldBe(Program.ExitPass, stderr);
        stdout.ShouldContain("waived " + Smoke);
        stdout.ShouldContain("merge freeze: off.");
        repo.Freeze().Frozen.ShouldBeFalse(
            "a waiver recorded in spec/corpus-waivers.yaml is one of rule 3's three endings");

        repo.Baseline().Entries.Single().Band.ShouldBe(
            'A',
            "a live waiver suppresses the failure and nothing else: a waived regression that "
                + "ratcheted the baseline would make a dated, signed suspension permanent the day "
                + "it expired");

        File.Exists(repo.GateFile(RunMode.Nightly, NightlyRun.IssueFileName)).ShouldBeFalse(
            "the regression is waived, so there is nothing for rule 3 to file");
    }

    [Fact]
    public async Task A_cancelled_nightly_writes_nothing_and_lifts_no_freeze()
    {
        // The same tree as A_freeze_lifts_for_the_pair_it_named_once_that_pair_is_measured_clean,
        // with one difference: the run is cancelled before it measures anything. That run lifts the
        // freeze and this one must not — a run that was stopped has established nothing about any
        // pair, which is the rule An_unsigned_rubric_cannot_lift_a_freeze holds for a refusal.
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Smoke, SyntheticRepo.IdenticalPair);
        Frozen(repo, new MergeFreezeEntry(Smoke, repo.Profile));

        await Should.ThrowAsync<OperationCanceledException>(
            () => repo.Run(RunMode.Nightly, ct: new CancellationToken(canceled: true)));

        repo.Renders.ShouldBe(0, "the token is checked before the first scoring leg");
        repo.Freeze().Frozen.ShouldBeTrue();
        repo.Baseline().Entries.ShouldBeEmpty();
        File.Exists(repo.GateFile(RunMode.Nightly, NightlyRun.GateFileName)).ShouldBeFalse();
    }

    [Fact]
    public async Task A_freeze_held_by_a_confidential_count_is_never_lifted_by_a_run()
    {
        // §1.6 records no id behind that number, so nothing can re-measure it and no run may decide
        // it was fixed. Unreachable today — a confidential entry is refused before a band exists —
        // and asserted so that the day it is reachable, the freeze is not lifted by a run that could
        // not have looked.
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Smoke, SyntheticRepo.IdenticalPair);
        FrozenOnConfidential(repo, count: 2);

        (int exit, string stdout, string stderr) = await repo.Run(RunMode.Nightly);

        exit.ShouldBe(Program.ExitPass, stderr);
        stdout.ShouldContain("merge freeze: ON");

        MergeFreezeDocument marker = repo.Freeze();
        marker.Frozen.ShouldBeTrue();
        marker.Files.ShouldBeEmpty();
        marker.ConfidentialFiles.ShouldBe(2);
    }

    [Fact]
    public async Task An_expired_waiver_reopens_the_regression_it_covered()
    {
        // The whole of FS-13 §4.2's waiver clause through the verb, on the two days that decide it.
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Smoke, SyntheticRepo.NumberTypoPair);
        repo.WriteBaseline(new BandBaselineEntry(Smoke, repo.Profile, repo.RubricVersion, 'A', 0));
        repo.WriteWaivers(
            "version: 1\n"
                + "waivers:\n"
                + "  - id: " + Smoke + "\n"
                + "    profile: " + repo.Profile + "\n"
                + "    rationale: the oracle re-export is queued behind the rig window\n"
                + "    approvers:\n"
                + "      - A. Maintainer\n"
                + "      - B. Maintainer\n"
                + "    expiry: 2026-06-30\n");

        (int live, string stdout, _) = await repo.Run(RunMode.Nightly, FixedRunClock.On(2026, 6, 30));
        live.ShouldBe(Program.ExitPass);
        stdout.ShouldContain("waived " + Smoke);
        repo.Freeze().Frozen.ShouldBeFalse();

        (int expired, _, string stderr) = await repo.Run(RunMode.Nightly, FixedRunClock.On(2026, 7, 1));
        expired.ShouldBe(Program.ExitGateFailure);
        stderr.ShouldContain("HRN017: Band regression for " + Smoke);
        stderr.ShouldContain("HRN019: Waiver for " + Smoke);
        repo.Freeze().Frozen.ShouldBeTrue();
    }

    [Fact]
    public async Task An_unsigned_rubric_cannot_lift_a_freeze()
    {
        // The direction that matters: an infrastructure failure must never end a freeze, or a corpus
        // that stopped being fetchable would clear every regression it had recorded.
        using var repo = new SyntheticRepo(signed: false);
        repo.WriteEntry(Smoke, SyntheticRepo.IdenticalPair);
        Frozen(repo);

        (int exit, _, _) = await repo.Run(RunMode.Nightly);

        exit.ShouldBe(Program.ExitInfrastructure);
        repo.Freeze().Frozen.ShouldBeTrue();
    }

    [Fact]
    public void A_confidential_regression_would_hold_the_freeze_as_a_count_and_never_as_a_row()
    {
        // The other half of §1.6, at the layer that can be driven today. The verb cannot produce a
        // confidential band at all (the row above), so this composes the gate result one would make
        // and asserts what the three published documents do with it: counts, never rows. Written now
        // rather than when the confidential runner exists, because the day it does the first thing
        // that happens is a run — and the mistake this guards is irreversible.
        using var repo = new SyntheticRepo(signed: true);

        GateResult gate = NightlyGate.Evaluate(
            [
                new MeasuredBand("CNF-0001", repo.Profile, 'C', 0),
                new MeasuredBand("PUB-0001", repo.Profile, 'C', 0),
            ],
            new BandBaselineDocument(
                BandBaseline.SupportedVersion,
                [
                    new BandBaselineEntry("CNF-0001", repo.Profile, repo.RubricVersion, 'A', 0),
                    new BandBaselineEntry("PUB-0001", repo.Profile, repo.RubricVersion, 'A', 0),
                ]),
            [],
            repo.RubricVersion,
            FixedRunClock.DefaultDay);

        gate.Regressions.Count.ShouldBe(2, "a confidential regression is a regression");

        MergeFreezeDocument marker = NightlyRun.Marker(
            gate,
            carried: [],
            MergeFreeze.Clear,
            FixedRunClock.DefaultDay);
        marker.Frozen.ShouldBeTrue();
        marker.Files.ShouldBe([new MergeFreezeEntry("PUB-0001", repo.Profile)], ignoreOrder: false);
        marker.ConfidentialFiles.ShouldBe(1);

        GateReport report = NightlyRun.Report(
            repo.Config(),
            RunMode.Nightly,
            gate,
            carried: [],
            frozen: true);
        report.Rows.Select(row => row.FileId).ShouldBe(["PUB-0001"], ignoreOrder: false);
        report.ConfidentialMeasured.ShouldBe(1);
        report.ConfidentialRegressions.ShouldBe(1);

        // The bytes, not the record: the isolation guard runs over a rendered document, and a field
        // that carried an id into some other string would pass every assertion above.
        foreach (string rendered in new[]
        {
            MergeFreeze.Render(marker),
            HarnessReports.Render(report),
            string.Join(
                Environment.NewLine,
                NightlyRun.Issue(gate, new Dictionary<string, IReadOnlyList<ScoreFinding>>(StringComparer.Ordinal))),
        })
        {
            ConfidentialIsolation.Find(rendered).ShouldBeNull(rendered);
        }
    }
}
