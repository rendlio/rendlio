using static Rendlio.Harness.Cli.Tests.RunVerbCorpus;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>FS-13 §4.1's smoke gate: which files it measures, what it writes, and its ten minutes.</summary>
public sealed class RunVerbSmokeTests
{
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
}
