using System.Text.Json;
using static Rendlio.Harness.Cli.Tests.RunVerbCorpus;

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
    [InlineData("--nightly")]
    [InlineData("--smoke")]
    public void A_typed_command_line_reaches_the_gate_through_the_real_entry_point(string mode)
    {
        // The rows above prove the verb behaves. What none of them says is that `Program.Run` composes
        // the dispatcher, the corpus resolution, the config load and the verb.
        string[] args = [Verbs.RunVerb, mode];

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
}
