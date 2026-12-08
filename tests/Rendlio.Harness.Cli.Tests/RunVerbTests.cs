using System.Text;
using System.Text.Json;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// FS-13 §7's <c>harness run (--nightly | --smoke)</c>, driven end to end over a synthetic
/// repository — the two gates of FS-13 §4 as a caller meets them.
/// </summary>
/// <remarks>
/// <para><see cref="NightlyGateTests"/> holds the arithmetic; this holds everything around it: which
/// files each mode selects, which documents each writes and which it must not, the budget, the
/// refusals, and FS-13 §1.6 over every artefact. The same <see cref="SyntheticRepo"/>
/// <c>ScoreVerbTests</c> and <c>CompetitorVerbTests</c> use, for the same reason — a second copy of
/// the tree would let the three verbs quietly stop agreeing about what a corpus is.</para>
/// <para>The clock is always a <see cref="FixedRunClock"/>. FS-13 §4.1's budget and §4.2's expiry are
/// the two things a run reads a clock for, and a row that took the real one would pass or fail with
/// the calendar and the runner's speed.</para>
/// </remarks>
public sealed class RunVerbTests
{
    private const string Smoke = "PUB-0001";
    private const string NotSmoke = "PUB-0002";

    /// <summary>The id whose render throws, for the rows that drive the crash class.</summary>
    /// <remarks>
    /// Ahead of <see cref="Trailing"/> in id order, because the corpus is walked in that order and
    /// the whole point of the id after it is that a run which died here never reaches it.
    /// </remarks>
    private const string Crashing = "PUB-0003";

    /// <summary>The id after <see cref="Crashing"/> — the proof the loop carried on.</summary>
    private const string Trailing = "PUB-0004";

    /// <summary>
    /// The id whose render blocks past FS-13 §3's budget, for the rows that drive the timeout class.
    /// </summary>
    /// <remarks>
    /// Shares <see cref="Crashing"/>'s position in id order and for its reason: the row that uses it
    /// still needs an id after it, and <see cref="Trailing"/> is that id in both cases. The two
    /// cannot appear in one corpus, which no row needs — they are two reasons for one outcome, and a
    /// corpus carrying both would assert nothing the two rows do not assert apart.
    /// </remarks>
    private const string Blocking = "PUB-0003";

    [Fact]
    public async Task A_nightly_over_a_signed_repository_records_every_band_it_measured()
    {
        // The populate path of FS-13 §4.2, which is also the first thing that will ever happen to
        // the committed baseline: an empty baseline, a clean corpus, every file `Introduced`, and a
        // baseline that now has rows. Two profiles, because §4.2 says "both profiles" and a gate
        // measured under one would be half a gate.
        using var repo = new SyntheticRepo(signed: true, secondProfile: "ms-fonts");
        repo.WriteEntry(Smoke, SyntheticRepo.IdenticalPair);

        (int exit, string stdout, string stderr) = await repo.Run(RunMode.Nightly);

        exit.ShouldBe(Program.ExitPass, stderr);
        stdout.ShouldContain("2 bands compared against " + BandBaseline.RelativePath);
        stdout.ShouldContain("new to the baseline 2");
        stdout.ShouldContain("merge freeze: off.");

        repo.Baseline().Entries.Select(row => row.Profile + " " + row.Band).ShouldBe(
            ["ms-fonts A", "ofl-only A"],
            ignoreOrder: false);
    }

    [Fact]
    public async Task A_nightly_that_regresses_fails_freezes_and_writes_the_issue()
    {
        // FS-13 §4.2 rule 3's three consequences, together, because they are one sentence in the FS
        // and a run that did two of them would look like it had worked.
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Smoke, SyntheticRepo.NumberTypoPair);
        repo.WriteBaseline(new BandBaselineEntry(Smoke, repo.Profile, repo.RubricVersion, 'A', 0));

        (int exit, string stdout, string stderr) = await repo.Run(RunMode.Nightly);

        exit.ShouldBe(Program.ExitGateFailure);
        stderr.ShouldContain("HRN017: Band regression for " + Smoke);
        stdout.ShouldContain("REGRESSION " + Smoke);
        stdout.ShouldContain("merge freeze: ON");

        MergeFreezeDocument marker = repo.Freeze();
        marker.Frozen.ShouldBeTrue();
        marker.Since.ShouldBe(FixedRunClock.DefaultDay);
        marker.Files.ShouldBe([new MergeFreezeEntry(Smoke, repo.Profile)]);

        string issue = repo.ReadGate(RunMode.Nightly, NightlyRun.IssueFileName);
        issue.ShouldContain("FS-13 §4.2 rule 3 freezes merges to main");
        issue.ShouldContain("### " + Smoke + " — " + repo.Profile);
        issue.ShouldContain(
            "C-TEXT-NUM",
            customMessage: "the auto-filed issue carries the worstFindings (FS-13 §4.2 rule 3)");

        repo.Baseline().Entries.Single().Band.ShouldBe(
            'A',
            "a regression never ratchets the baseline down");
    }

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

        // And last night's issue body is GONE. The nightly runs on a self-hosted runner whose
        // workspace persists, the workflow files an issue from this file's presence, and issue.md is
        // the one document a run writes conditionally — so a clean gate that left it behind would
        // re-file a regression whose freeze it had just lifted.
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
    public async Task A_nightly_that_crashed_on_one_file_still_gates_the_files_it_measured()
    {
        // THE DISTINCTION THE ROW ABOVE CANNOT MAKE, and the reason this one exists. Until a crash
        // could be survived, exit 2 out of a score leg meant the leg had judged NOTHING — every one
        // came from `ScoreRun.Refused()`, which returns no rows — so this verb read the code and
        // returned. A leg that scores two files and crashes on a third exits 2 with two real bands,
        // and returning on the code would have thrown all of them away: no `NightlyGate`, so a
        // genuine regression among the files that DID score goes unreported, unfiled and out of
        // `gate.json`; no rule 4 ratchet; and — worst — no carry-forward, so the crashed pair is not
        // recorded as unmeasured either. Every one of those is asserted below.
        //
        // The crash sits in the MIDDLE of the corpus on purpose: the corpus is walked in id order,
        // so `Trailing` is an id a run that died on `Crashing` would never have reached, and its row
        // in the baseline afterwards is proof the loop went on — proof no stream assertion can give.
        //
        // One pair for all three: `SyntheticRepo.Pair` is repo-wide and the last `WriteEntry` sets
        // what the adapter renders for every id, so a corpus written with two of them would score
        // the whole of it as the second — which is how the first draft of this row got a clean
        // PUB-0001 and no regression at all. The baseline below is what makes the ids differ: the
        // first has a row to be compared against and regress from, the last has none and is
        // Introduced.
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Smoke, SyntheticRepo.NumberTypoPair);
        repo.WriteEntry(Crashing, SyntheticRepo.NumberTypoPair);
        repo.WriteEntry(Trailing, SyntheticRepo.NumberTypoPair);
        repo.WriteBaseline(new BandBaselineEntry(Smoke, repo.Profile, repo.RubricVersion, 'A', 0));
        repo.ThrowOnRenderOf.Add(Crashing);

        (int exit, string stdout, string stderr) = await repo.Run(RunMode.Nightly);

        // Exit 2 and not 1, THOUGH a file regressed: the run did not measure part of the corpus, so
        // it has not gated that part, and exit 1 would report a partial gate as a complete one.
        exit.ShouldBe(Program.ExitInfrastructure, stderr);

        // The gate ran, over exactly the two pairs there were bands for.
        stdout.ShouldContain("2 bands compared against " + BandBaseline.RelativePath);

        // The regression among the survivors is reported, filed and frozen — none of which happened
        // when the verb returned on the leg's code.
        stderr.ShouldContain("HRN017: Band regression for " + Smoke);
        stdout.ShouldContain("REGRESSION " + Smoke);
        File.Exists(repo.GateFile(RunMode.Nightly, NightlyRun.IssueFileName)).ShouldBeTrue(
            "a regression among the files that did score is still a regression somebody must act on");

        MergeFreezeDocument marker = repo.Freeze();
        marker.Frozen.ShouldBeTrue();
        marker.Files.ShouldBe([new MergeFreezeEntry(Smoke, repo.Profile)]);

        // The crashed pair is NAMED, and named as what it is. It is not among the bands counted
        // above, and it froze nothing on its own: §4.2 rule 3's freeze is for a regression, and a
        // file with no band has not regressed.
        stdout.ShouldContain(Crashing + " (" + repo.Profile + ")");
        stdout.ShouldContain(
            "could not be measured — FS-13 §3 threw, or the file was still inside it when §3's"
                + " budget expired");

        using var gate = JsonDocument.Parse(repo.ReadGate(RunMode.Nightly, NightlyRun.GateFileName));
        gate.RootElement.GetProperty("frozen").GetBoolean().ShouldBeTrue();

        // Rule 4's ratchet reached the id after the crash: the loop went on, and the run wrote back
        // what it measured there.
        repo.Baseline().Entries.Select(row => row.FileId).ShouldContain(Trailing);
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
    public async Task A_nightly_over_a_file_that_outlasts_its_budget_terminates_and_gates_the_rest()
    {
        // THE OTHER HALF OF THE MEASURED FAULT, and the half the two rows above cannot reach. FS-13
        // OPEN-37: on 2026-12-04 a nightly over the 360-entry public mirror scored two files that an
        // earlier capped pass had cut off, then reached `PUB-0289` and was STILL on that one
        // document twenty-five minutes later, with no per-file cap to stop it, when it was killed. A
        // run that never returns has no verdict, no gate, no freeze and no exit code — strictly
        // worse than the crash, and invisible to every assertion a completed run can make. So what
        // this row asserts first is that the run came back at all.
        //
        // The blocked render IGNORES its token, because `Conversion.ToImage` takes none: a budget
        // that only bounded cooperative work would not bound the case it exists for. What the run
        // therefore does is stop waiting rather than stop the work — and everything below is what a
        // run that stopped waiting still owes.
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Smoke, SyntheticRepo.NumberTypoPair);
        repo.WriteEntry(Blocking, SyntheticRepo.NumberTypoPair);
        repo.WriteEntry(Trailing, SyntheticRepo.NumberTypoPair);
        repo.WriteBaseline(new BandBaselineEntry(Smoke, repo.Profile, repo.RubricVersion, 'A', 0));
        repo.BlockOnRenderOf.Add(Blocking);

        (int exit, string stdout, string stderr) =
            await repo.Run(RunMode.Nightly, fileBudget: SyntheticRepo.ShortBudget);

        exit.ShouldBe(Program.ExitInfrastructure, stderr);

        // The gate ran over exactly the two pairs there were bands for, and `Trailing` — the id
        // after the one the run gave up on — is in the baseline, which is the proof the loop moved.
        stdout.ShouldContain("2 bands compared against " + BandBaseline.RelativePath);
        repo.Baseline().Entries.Select(row => row.FileId).ShouldContain(Trailing);

        // HRN024 on stderr where it happened, naming this run's budget and not the shipped one.
        stderr.ShouldContain(
            "HRN024: Scoring budget exceeded for " + Blocking + ": FS-13 §3 was still running after"
                + " the 20 s budget");

        // The regression among the files that DID score is reported, filed and frozen: a nightly
        // that gave up on one document still gates the rest of the corpus.
        stderr.ShouldContain("HRN017: Band regression for " + Smoke);
        File.Exists(repo.GateFile(RunMode.Nightly, NightlyRun.IssueFileName)).ShouldBeTrue();

        // And the abandoned pair is carried, under §4.2 rule 4's fourth ordinary way. It freezes
        // nothing on its own — a file with no band has not regressed — so the marker names the
        // regression and not it.
        stdout.ShouldContain(Blocking + " (" + repo.Profile + ")");
        stdout.ShouldContain(
            "could not be measured — FS-13 §3 threw, or the file was still inside it when §3's"
                + " budget expired");
        repo.Freeze().Files.ShouldBe([new MergeFreezeEntry(Smoke, repo.Profile)]);
    }

    [Fact]
    public async Task A_nightly_whose_second_profile_scored_nothing_says_so_in_the_verdict()
    {
        // The disclosure the partial-leg path made necessary, and it is about a PROFILE rather than
        // a file. §2.5's lock is per profile and `ScoreRun` refuses per leg, so one profile's lock
        // failing while the other scores the whole corpus now gives `legs == 2` with bands to gate —
        // which writes `gate.json`, ratchets the baseline and rewrites the marker where, before the
        // early return was narrowed, it returned having written nothing.
        //
        // Nothing is corrupted by that and this row does not claim otherwise: the unscored profile's
        // pairs are unmeasured, so they are carried and cannot lift a freeze. The gap is REPORTING —
        // `Refused()` carries no unmeasured ids, so the not-measured block never fires, and stdout
        // would otherwise read "1 band compared" for a run in which half the gate never happened.
        using var repo = new SyntheticRepo(signed: true, secondProfile: "ms-fonts");
        repo.WriteEntry(Smoke, SyntheticRepo.IdenticalPair);
        repo.BreakFontProfile("ms-fonts");

        (int exit, string stdout, string stderr) = await repo.Run(RunMode.Nightly);

        exit.ShouldBe(Program.ExitInfrastructure, stderr);

        // Half the gate: one band where a two-profile run states two.
        stdout.ShouldContain("1 band compared against " + BandBaseline.RelativePath);

        // THE ASSERTION. Without it the line above is the whole story a reader gets.
        stdout.ShouldContain("1 profile produced no band at all: ms-fonts.");
        stdout.ShouldContain(
            "The counts above are a gate over the profiles that did score and not over corpus, and"
                + " every pair under the one that did not is unmeasured — carried forward under"
                + " FS-13 §4.2 rule 4");

        // The profile that did score is ratcheted, and the one that did not has no row — so a later
        // run under it compares against nothing rather than against a band nobody measured.
        repo.Baseline().Entries.Select(row => row.Profile).ShouldBe(["ofl-only"]);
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
    public async Task A_rubric_bump_re_opens_the_baseline_and_the_summary_says_so()
    {
        // FS-13 §4.2's amendment point 1, at the verb: a recorded band whose rubricVersion is not
        // this run's is not comparable, so a WORSE letter under a new rubric is not a regression —
        // it is recorded afresh under its own count. NightlyGateTests holds the arithmetic; what
        // this adds is the two places §4.2 requires it to be said, because a nightly that silently
        // re-recorded every band on the day a rubric moved would look exactly like a clean one.
        const string superseded = "0.9.0";

        using var repo = new SyntheticRepo(signed: true);
        repo.RubricVersion.ShouldNotBe(
            superseded,
            "the committed rubric must not BE the superseded version, or this row compares a "
                + "version against itself and asserts nothing");

        repo.WriteEntry(Smoke, SyntheticRepo.NumberTypoPair);
        repo.WriteBaseline(new BandBaselineEntry(Smoke, repo.Profile, superseded, 'A', 0));

        (int exit, string stdout, string stderr) = await repo.Run(RunMode.Nightly);

        exit.ShouldBe(Program.ExitPass, stderr);
        stderr.ShouldNotContain(
            "HRN017",
            customMessage: "refusing to compare across rubric versions while still calling the "
                + "difference a regression would fail the whole corpus the day a rubric moves");

        stdout.ShouldContain("re-opened by a rubric change 1");
        stdout.ShouldContain("is not comparable");
        repo.ReadGate(RunMode.Nightly, NightlyRun.SummaryFileName)
            .ShouldContain("- re-opened by a rubric change: 1");
        repo.Freeze().Frozen.ShouldBeFalse();

        BandBaselineEntry recorded = repo.Baseline().Entries.Single();
        recorded.RubricVersion.ShouldBe(repo.RubricVersion, "the row is re-keyed to this run's rubric");
        recorded.Band.ShouldBe('D', "and carries the band this run measured, whatever the old one said");
        recorded.Criticals.ShouldBe(1, "with the CRITICAL count rule 3's second disjunct needs");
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
    public async Task A_smoke_run_measures_the_smoke_set_and_nothing_else()
    {
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Smoke, SyntheticRepo.IdenticalPair);
        repo.WriteEntry(NotSmoke, SyntheticRepo.IdenticalPair);
        MarkSmoke(repo, Smoke);

        (int exit, string stdout, string stderr) = await repo.Run(RunMode.Smoke);

        exit.ShouldBe(Program.ExitPass, stderr);
        stdout.ShouldContain("1 band compared");
        stdout.ShouldNotContain(NotSmoke);
        Rows(repo, RunMode.Smoke).Select(row => row.GetProperty("fileId").GetString())
            .ShouldBe([Smoke]);
    }

    [Fact]
    public async Task A_smoke_run_writes_neither_the_baseline_nor_the_freeze_marker()
    {
        // FS-13 §4.1 is a READ of §4.2's baseline. A pull-request branch that ratcheted it would be
        // a branch raising its own bar, and one that froze main would let any branch stop the queue.
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Smoke, SyntheticRepo.NumberTypoPair);
        MarkSmoke(repo, Smoke);
        repo.WriteBaseline(new BandBaselineEntry(Smoke, repo.Profile, repo.RubricVersion, 'A', 0));

        (int exit, string stdout, string _) = await repo.Run(RunMode.Smoke);

        exit.ShouldBe(Program.ExitGateFailure, "a file below its baseline band fails the PR (§4.1)");
        repo.Baseline().Entries.Single().Band.ShouldBe('A');
        repo.Freeze().Frozen.ShouldBeFalse();
        File.Exists(repo.GateFile(RunMode.Smoke, NightlyRun.IssueFileName)).ShouldBeFalse(
            "§4.1 files no issue; the failing check IS the notification");
        stdout.ShouldNotContain("merge freeze");
    }

    [Fact]
    public async Task A_smoke_run_over_a_corpus_with_no_smoke_entry_judges_nothing()
    {
        // A gate that measured nothing must never come back green — the rule `validate`, `intake`
        // and `score` all apply, and here it is likelier than anywhere else: the selection is a
        // sidecar field, so one unreadable sidecar silently shrinks the set this gate is made of.
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(NotSmoke, SyntheticRepo.IdenticalPair);

        (int exit, string stdout, string stderr) = await repo.Run(RunMode.Smoke);

        exit.ShouldBe(Program.ExitInfrastructure);
        stderr.ShouldContain("carries `smoke: true`");
        stdout.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_smoke_run_past_its_budget_fails_and_names_the_budget()
    {
        // FS-13 §4.1's "budget < 10 minutes", enforced in the verb. A workflow timeout would cancel
        // the job instead: no verdict, no artefact, and no sentence saying what the budget was.
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Smoke, SyntheticRepo.IdenticalPair);
        MarkSmoke(repo, Smoke);

        (int exit, _, string stderr) = await repo.Run(
            RunMode.Smoke,
            FixedRunClock.After(TimeSpan.FromMinutes(11)));

        exit.ShouldBe(Program.ExitGateFailure);
        stderr.ShouldContain("HRN018: Smoke budget exceeded: 660 s against the 600 s budget");
        stderr.ShouldContain("FS-13 §4.1 rule 2 budgets the smoke set");
    }

    [Fact]
    public async Task A_smoke_gates_documents_carry_no_elapsed_time()
    {
        // The precise half of IRunClock's determinism claim. The elapsed time is genuinely useful on
        // stdout — it is the only warning anybody gets that the set is creeping toward ten minutes —
        // and it must not reach a document, because two runs of one gate that produced two different
        // gate.json files would be undiffable for a reason that says nothing about the corpus.
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Smoke, SyntheticRepo.IdenticalPair);
        MarkSmoke(repo, Smoke);

        (int fast, string fastOut, _) = await repo.Run(RunMode.Smoke, FixedRunClock.After(TimeSpan.FromSeconds(7)));
        string[] documents = Documents(repo, RunMode.Smoke);

        (int slow, string slowOut, _) = await repo.Run(RunMode.Smoke, FixedRunClock.After(TimeSpan.FromMinutes(9)));

        slow.ShouldBe(fast);
        Documents(repo, RunMode.Smoke).ShouldBe(documents, ignoreOrder: false);

        // ...and the stdout line that legitimately differs is the budget line and only it.
        fastOut.ShouldContain("budget: 7 s of 600 s");
        slowOut.ShouldContain("budget: 540 s of 600 s");
        Lines(fastOut, "budget:").ShouldBe(Lines(slowOut, "budget:"), ignoreOrder: false);
    }

    [Fact]
    public async Task A_nightly_has_no_budget_however_long_it_takes()
    {
        // §4.1 budgets the smoke set; §4.2 budgets nothing, and a full corpus on a self-hosted runner
        // is expected to take hours. A budget that leaked into the nightly would fail every real run.
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Smoke, SyntheticRepo.IdenticalPair);

        (int exit, _, string stderr) = await repo.Run(
            RunMode.Nightly,
            FixedRunClock.After(TimeSpan.FromHours(3)));

        exit.ShouldBe(Program.ExitPass, stderr);
        stderr.ShouldNotContain("HRN018");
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
    public async Task A_waiver_file_that_will_not_read_stops_the_run_before_anything_is_scored()
    {
        // Exit 2 and not 1: FS-13 §4.2's three requirements are not optional, and a run that had an
        // opinion about a malformed waiver would be having it in one of two wrong directions.
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Smoke, SyntheticRepo.IdenticalPair);
        repo.WriteWaivers(
            "version: 1\n"
                + "waivers:\n"
                + "  - id: " + Smoke + "\n"
                + "    profile: " + repo.Profile + "\n"
                + "    rationale: signed by one\n"
                + "    approvers:\n"
                + "      - A. Maintainer\n"
                + "    expiry: 2026-12-31\n");

        (int exit, string stdout, string stderr) = await repo.Run(RunMode.Nightly);

        exit.ShouldBe(Program.ExitInfrastructure);
        stderr.ShouldContain("1 distinct maintainer(s); FS-13 §4.2 rule 3 requires 2");
        stdout.ShouldBeEmpty("a run that judged nothing writes no verdict");
        File.Exists(repo.GateFile(RunMode.Nightly, NightlyRun.GateFileName)).ShouldBeFalse();
    }

    [Fact]
    public async Task An_unsigned_rubric_blocks_the_gate_and_says_so_rather_than_reporting_a_clean_corpus()
    {
        // The scoring legs refuse first (FS-13 §3.1's rubric-signature gate); the verb's own line
        // is what makes a workflow log say why, instead of leaving a reader to work it out from a
        // leg's message. Driven on a synthetic unsigned repository because RUBRIC §12 was signed on
        // 2026-11-27 (RE-1144) — over the committed config this verb refuses further down, at FS-13
        // §2.5's font-profile lock, the oracle pin between the two having been set the same day
        // (RE-1143). The verb's own line is deliberately the same whichever gate answered, which is
        // why it no longer names one.
        using var repo = new SyntheticRepo(signed: false);
        repo.WriteEntry(Smoke, SyntheticRepo.IdenticalPair);

        (int exit, string stdout, string stderr) = await repo.Run(RunMode.Nightly);

        exit.ShouldBe(Program.ExitInfrastructure);
        stderr.ShouldContain("RUBRIC §12 is unsigned as far as this repository records it");
        stderr.ShouldContain("no band was produced");
        stderr.ShouldContain("the reason is the refusal above", Case.Insensitive);
        stdout.ShouldBeEmpty();
        repo.Baseline().Entries.ShouldBeEmpty("a run that judged nothing may not populate a baseline");
        File.Exists(repo.GateFile(RunMode.Nightly, NightlyRun.GateFileName)).ShouldBeFalse();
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
    public async Task A_confidential_entry_stops_the_run_and_reaches_no_document_it_writes()
    {
        // FS-13 §1.6 over the whole verb, driven by a synthetic CNF- entry planted in the checkout.
        // What happens is NOT that the file is scored and reported as a count: the run refuses the
        // entry outright (the oracle backlog, HRN008). Since RE-1274 that refusal has two
        // independent reasons and the row holds on either — a nightly reads the public tier and no
        // store on every machine (FS-13 OPEN-34), and this entry is in a checkout rather than in
        // the registered store, which is refused even on the registered machine. So the run fails,
        // no band exists for the id, and — the part this row is for — not one of the documents the
        // nightly leaves behind names it.
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry("CNF-0001", SyntheticRepo.IdenticalPair);

        (int exit, string stdout, string stderr) = await repo.Run(RunMode.Nightly);

        exit.ShouldBe(Program.ExitGateFailure);
        stderr.ShouldContain(
            "HRN008: Confidential file CNF-0001",
            customMessage: "stderr names it: FS-13 OPEN-15 exempts diagnostics, because a file "
                + "nobody may name is one nobody could fix");

        stdout.ShouldNotContain("CNF-0001");
        foreach (string document in Documents(repo, RunMode.Nightly))
        {
            document.ShouldNotContain("CNF-0001");
        }

        repo.Baseline().Entries.ShouldBeEmpty(
            "spec/corpus-baseline.json is committed and published; §1.6 keeps a per-file row for "
                + "that tier out of it");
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

    [Fact]
    public async Task The_gate_report_records_the_day_and_the_profiles_the_run_used()
    {
        using var repo = new SyntheticRepo(signed: true, secondProfile: "ms-fonts");
        repo.WriteEntry(Smoke, SyntheticRepo.IdenticalPair);

        await repo.Run(RunMode.Nightly, FixedRunClock.On(2026, 8, 4));

        using var gate = JsonDocument.Parse(
            repo.ReadGate(RunMode.Nightly, NightlyRun.GateFileName));
        JsonElement root = gate.RootElement;

        root.GetProperty("mode").GetString().ShouldBe("nightly");
        root.GetProperty("asOf").GetString().ShouldBe("2026-08-04");
        root.GetProperty("rubricVersion").GetString().ShouldBe(repo.RubricVersion);
        root.GetProperty("profiles").EnumerateArray().Select(item => item.GetString())
            .ShouldBe(["ofl-only", "ms-fonts"], ignoreOrder: false);
    }

    [Fact]
    public async Task Two_runs_on_one_day_write_identical_documents()
    {
        // The determinism claim, stated precisely: identical WITHIN a UTC day. IRunClock's whole
        // carve-out is that a day boundary may legitimately change a verdict, and nothing narrower
        // than "same day" is promised — so this is the property that is actually asserted.
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Smoke, SyntheticRepo.IdenticalPair);

        // Settled first, and that is not a workaround: the first run over an empty baseline RECORDS
        // the band it measured (rule 4's populate path), so run one and run two legitimately reach
        // different verdicts. What has to be identical is two runs from one state, which is what a
        // nightly does every night after the first.
        await repo.Run(RunMode.Nightly);

        (int firstExit, string firstOut, _) = await repo.Run(RunMode.Nightly);
        string[] first = Documents(repo, RunMode.Nightly);

        (int secondExit, string secondOut, _) = await repo.Run(RunMode.Nightly);

        secondExit.ShouldBe(firstExit);
        secondOut.ShouldBe(firstOut);
        Documents(repo, RunMode.Nightly).ShouldBe(first, ignoreOrder: false);
    }

    [Fact]
    public void The_verb_refuses_a_line_that_names_neither_mode_or_both()
    {
        TestCorpus.Run("run", "--repo-root", TestCorpus.RepoRoot).Stderr.ShouldContain(
            "'run' takes exactly one of --nightly or --smoke and was given neither");

        TestCorpus.Run("run", "--nightly", "--smoke", "--repo-root", TestCorpus.RepoRoot)
            .Stderr
            .ShouldContain("'run' takes exactly one of --nightly or --smoke and was given both");
    }

    [Theory]
    [InlineData(".github/workflows/corpus-nightly.yml", "run --nightly")]
    [InlineData(".github/workflows/corpus-smoke.yml", "run --smoke")]
    public void The_command_line_the_workflow_writes_reaches_the_gate_through_the_real_entry_point(
        string workflow,
        string invocation)
    {
        // The argv comes OUT OF THE WORKFLOW, not out of this file. NightlyWorkflowTests and
        // SmokeWorkflowTests prove those lines parse; the rows above prove the verb behaves. What
        // neither says is that `Program.Run` composes the two — the dispatcher, the corpus
        // resolution, the config load and the verb — for the exact line a scheduled job will type.
        string[] args = [.. WorkflowInvocation(workflow, invocation)];

        using var repo = new SyntheticRepo(signed: false);
        repo.WriteEntry(Smoke, SyntheticRepo.IdenticalPair);
        MarkSmoke(repo, Smoke);

        ToolRun run = TestCorpus.Run([.. args, "--corpus", repo.CorpusRoot, "--repo-root", repo.Root]);

        // The rubric-signature refusal, reached before any candidate is rendered — so this row
        // needs no adapter and no engine. It is this repository's refusal because the repository is
        // built unsigned; over the committed config FS-13 §2.5's font-profile lock answers instead,
        // two gates later and with the same exit code.
        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stderr.ShouldContain("RUBRIC §12 is unsigned as far as this repository records it");
        run.Stderr.ShouldContain("no band was produced");
        run.Stdout.ShouldBeEmpty();
    }

    /// <summary>The named invocation's arguments, confirmed against the workflow that writes them.</summary>
    /// <param name="workflow">The workflow, repo-relative.</param>
    /// <param name="invocation">The command line, as the workflow writes it after the <c>--</c>.</param>
    /// <returns>Its arguments, verb first.</returns>
    /// <remarks>
    /// The confirmation is what makes this the workflow's line rather than a copy of it: the theory
    /// data is only a locator, and a workflow that stopped writing that exact line reddens here
    /// instead of leaving this row exercising an invocation nothing runs.
    /// </remarks>
    private static string[] WorkflowInvocation(string workflow, string invocation)
    {
        File.ReadAllText(
                Path.Combine(TestCorpus.RepoRoot, workflow.Replace('/', Path.DirectorySeparatorChar)))
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .ShouldContain(
                "-- \\\n            " + invocation + "\n",
                customMessage: $"{workflow} no longer runs `harness {invocation}` as its own "
                    + "continuation line, so this row is no longer replaying what it runs.");

        return [.. invocation.Split(' ', StringSplitOptions.RemoveEmptyEntries)];
    }

    [Theory]
    [InlineData("--nightly")]
    [InlineData("--smoke")]
    public void Both_modes_route_and_report_a_corpus_that_is_not_there(string mode)
    {
        // Over the committed configuration with no corpus under it (FS-13 §1.1) — the shape a
        // developer's box and a PR runner are both in. Exit 2 and not 1: the corpus said nothing.
        //
        // A copy of that configuration rather than this checkout's own root: the absence is half of
        // what this row asserts, and the live root does not guarantee it. The rig fetches a corpus,
        // and the tools/oracle-probe drivers that write at FS-13 §1.2's probe tier leave one behind
        // — fs02-probe-inputs.ps1 and fs19-open-rows.ps1 today. Against either of those both modes
        // route exactly as this row says they do and then report the emptiness one step further on,
        // so the row went red for a reason outside its own subject.
        using var repo = new CommittedConfigRepo();

        ToolRun run = TestCorpus.Run("run", mode, "--repo-root", repo.Root);

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stderr.ShouldContain("no corpus at");
        run.Stdout.ShouldBeEmpty();
    }

    /// <summary>Rewrites one entry's sidecar so FS-13 §4.1's selection picks it up.</summary>
    private static void MarkSmoke(SyntheticRepo repo, string id)
    {
        string sidecar = Path.Combine(
            repo.CorpusRoot,
            CorpusScanner.PublicTierDirectory,
            id,
            CorpusScanner.SidecarFileName);

        File.WriteAllBytes(
            sidecar,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(
                File.ReadAllText(sidecar).Replace("smoke: false", "smoke: true", StringComparison.Ordinal)));
    }

    /// <summary>Puts a repository into a freeze held by a confidential count and no named pair.</summary>
    /// <param name="repo">The repository.</param>
    /// <param name="count">How many confidential-tier regressions a previous run recorded.</param>
    private static void FrozenOnConfidential(SyntheticRepo repo, int count) =>
        Write(
            repo,
            new MergeFreezeDocument(
                MergeFreeze.SupportedVersion,
                Frozen: true,
                Since: new DateOnly(2026, 1, 1),
                Reason: "confidential-tier regressions a previous run recorded",
                Files: [],
                ConfidentialFiles: count));

    /// <summary>Puts a repository into the frozen state a previous nightly would have left.</summary>
    private static void Frozen(SyntheticRepo repo, params MergeFreezeEntry[] files) =>
        Write(
            repo,
            new MergeFreezeDocument(
                MergeFreeze.SupportedVersion,
                Frozen: true,
                Since: new DateOnly(2026, 1, 1),
                Reason: "a regression a previous run recorded",
                Files: [.. files],
                ConfidentialFiles: 0));

    /// <summary>Writes a marker into a repository, the way a previous run's commit would have.</summary>
    /// <param name="repo">The repository.</param>
    /// <param name="marker">The state to leave it in.</param>
    private static void Write(SyntheticRepo repo, MergeFreezeDocument marker) =>
        File.WriteAllBytes(
            Path.Combine(repo.Root, MergeFreeze.RelativePath.Replace('/', Path.DirectorySeparatorChar)),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
                .GetBytes(MergeFreeze.Render(marker)));

    /// <summary>A verdict's lines, less the one whose prefix is given.</summary>
    /// <param name="verdict">The whole of stdout.</param>
    /// <param name="prefix">The prefix of the line to drop, after trimming.</param>
    /// <returns>Every other line.</returns>
    private static string[] Lines(string verdict, string prefix) =>
    [
        .. verdict
            .Split('\n')
            .Where(line => !line.TrimStart().StartsWith(prefix, StringComparison.Ordinal)),
    ];

    /// <summary>Every document one gate mode left behind, in a fixed order.</summary>
    private static string[] Documents(SyntheticRepo repo, RunMode mode) =>
    [
        .. new[] { NightlyRun.GateFileName, NightlyRun.SummaryFileName, NightlyRun.IssueFileName }
            .Where(name => File.Exists(repo.GateFile(mode, name)))
            .Select(name => repo.ReadGate(mode, name)),
    ];

    /// <summary>The per-file rows of one gate report.</summary>
    private static JsonElement[] Rows(SyntheticRepo repo, RunMode mode)
    {
        using var gate = JsonDocument.Parse(repo.ReadGate(mode, NightlyRun.GateFileName));
        return [.. gate.RootElement.GetProperty("rows").EnumerateArray().Select(row => row.Clone())];
    }
}
