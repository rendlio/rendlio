using System.Text;
using Rendlio.Harness.Cli;
using Rendlio.Harness.Pipeline;

namespace Rendlio.Harness.OracleRunner.Tests;

/// <summary>
/// <c>oracle-runner &lt;verb&gt;</c> end to end, in-process, over a temp repo and a fake rig.
/// </summary>
/// <remarks>
/// The exit ladder under test is FS-13 §4.2's — 0 pass, 1 gate failure, 2 infrastructure error — and
/// not the engine's of FS-10 §4, which collides with it on both non-zero codes with different
/// meanings. A workflow reading a 2 here as "unsupported content" would treat a missing corpus as a
/// fidelity result.
/// </remarks>
public sealed class RunnerCliTests
{
    /// <summary>
    /// A rig factory that refuses to produce a rig. Every path that must not start Excel is asserted
    /// with this one: had it been a working fake, "the rig was never started" would have had to be
    /// checked by reading the fake's call log afterwards, and a path that started one would fail on
    /// the log rather than at the moment it did the thing.
    /// </summary>
    private static readonly RigFactory UnusedRig = (OracleBaseline pin, out string? failure) =>
    {
        failure = "oracle-runner: this invocation must not start a rig at all.";
        return null;
    };

    [Fact]
    public void Plan_lists_the_files_with_no_oracle_under_the_pinned_build()
    {
        using var repo = new TestRepo();
        repo.WithEntry("public", "PUB-0001").WithEntry("public", "PUB-0002").WithOracle("PUB-0001");

        RunnerRun run = repo.Run(UnusedRig, null, "plan");

        run.ExitCode.ShouldBe(Program.ExitPass);
        run.Stdout.ShouldContain("1 file to export of 2 files in the corpus.");
        run.Stdout.ShouldContain("public/PUB-0002 -> PUB-0002.pdf");
        run.Stdout.ShouldNotContain("PUB-0001 ->");
    }

    [Fact]
    public void Plan_never_starts_a_rig_so_it_needs_no_excel_and_no_windows()
    {
        // ADR-013's scope limit, asserted rather than asserted about: "Any project carrying [the COM
        // path] keeps a non-Excel verb that builds and runs everywhere, as tools/fixture-verdicts
        // check does." UnusedRig cannot produce a rig, so a `plan` that tried would exit 2 here —
        // and this test runs on the Linux leg, where there is no Excel to fall back on.
        using var repo = new TestRepo();
        repo.WithEntry("public", "PUB-0001");

        RunnerRun run = repo.Run(UnusedRig, null, "plan");

        run.ExitCode.ShouldBe(Program.ExitPass);
        run.Stderr.ShouldNotContain("must not start a rig");
    }

    [Fact]
    public void Export_writes_a_pdf_and_a_sidecar_for_every_queued_file()
    {
        using var repo = new TestRepo();
        repo.WithEntry("public", "PUB-0001").WithEntry("public", "PUB-0002");

        using var rig = new FakeRig(TestRepo.State, ScriptedAttempt.Exported, ScriptedAttempt.Exported);
        RunnerRun run = repo.Run(Rig(rig), null, "export");

        run.ExitCode.ShouldBe(Program.ExitPass);
        run.Stdout.ShouldContain("2 files exported, 0 files failed, on RIG-01.");
        File.Exists(Path.Combine(repo.Tree, "PUB-0001.oracle.json")).ShouldBeTrue();
        File.Exists(Path.Combine(repo.Tree, "PUB-0002.pdf")).ShouldBeTrue();

        // The rig is reaped whatever happened: an Excel left holding a workbook handle blocks the
        // next run, and in a git worktree blocks the worktree being removed at all.
        rig.Calls[^1].ShouldBe("dispose");
    }

    [Fact]
    public void Export_opens_the_macro_enabled_workbook_an_entry_actually_holds()
    {
        // FS-13 §2.2 rule 2 is about exactly this file — "workbook.xlsm files are opened with macros
        // force-disabled" — so a queue that hardcoded §1.2's .xlsx spelling would hand Excel a path
        // that is not there for every macro-enabled entry. The fake rig writes the file name it was
        // given into the PDF, which is how the path reaches an assertion.
        using var repo = new TestRepo();
        repo.WithEntry("public", "PUB-0001", CorpusScanner.MacroWorkbookFileName);

        using var rig = new FakeRig(TestRepo.State, ScriptedAttempt.Exported);
        RunnerRun run = repo.Run(Rig(rig), null, "export");

        run.ExitCode.ShouldBe(Program.ExitPass);
        Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(repo.Tree, "PUB-0001.pdf")))
            .ShouldBe("%PDF-1.7 " + CorpusScanner.MacroWorkbookFileName);
    }

    [Fact]
    public void An_entry_holding_both_workbook_spellings_is_HRN005_and_is_never_exported()
    {
        // FS-13 §1.2: both names at once is HRN005, because the sidecar records one sha256 and one
        // sizeClass and neither says which of the two files it describes — "a run that picked one
        // would score a file nobody chose". This is the verb that has to refuse it: `oracle-export`
        // documents that it does not validate, and docs/ops/oracle-rig.md §7 runs plan then export
        // with no validate between them.
        //
        // Measured against this tree with the fallback put back: the queue resolved to §1.2's .xlsx
        // spelling, which in this state EXISTS, so PUB-0002 was exported — exit 0, no HRN on stderr,
        // and a PUB-0002.pdf holding "%PDF-1.7 workbook.xlsx". The rig is scripted for both entries
        // deliberately: with one attempt the second export fails as HRN001 for want of a script, and
        // this would red on the wrong reason.
        using var repo = new TestRepo();
        repo.WithEntry("public", "PUB-0001")
            .WithEntry("public", "PUB-0002")
            .WithEntry("public", "PUB-0002", CorpusScanner.MacroWorkbookFileName);

        using var rig = new FakeRig(TestRepo.State, ScriptedAttempt.Exported, ScriptedAttempt.Exported);
        RunnerRun run = repo.Run(Rig(rig), null, "export");

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Codes.ShouldBe(["HRN005"]);
        rig.Calls.ShouldBe(["export PUB-0001", "dispose"]);
        File.Exists(Path.Combine(repo.Tree, "PUB-0002.pdf")).ShouldBeFalse();
        File.Exists(Path.Combine(repo.Tree, "PUB-0002.oracle.json")).ShouldBeFalse();
    }

    [Fact]
    public void Plan_also_fails_on_an_entry_holding_both_spellings_rather_than_picking_one()
    {
        using var repo = new TestRepo();
        repo.WithEntry("public", "PUB-0001")
            .WithEntry("public", "PUB-0001", CorpusScanner.MacroWorkbookFileName);

        RunnerRun run = repo.Run(UnusedRig, null, "plan");

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Codes.ShouldBe(["HRN005"]);

        // The reason names the state that happened, not the pair it belongs to: the operator's next
        // move is to delete one of two files, and which one is not a thing a diagnostic can guess.
        run.Stderr.ShouldContain("holds both workbook.xlsx / workbook.xlsm");
        run.Stdout.ShouldNotContain("PUB-0001.pdf");
    }

    [Fact]
    public void An_entry_with_no_workbook_at_all_is_HRN005_and_is_never_queued()
    {
        // FS-13 OPEN-9's documented fallback — HRN005, the entry excluded and the run failed. The
        // distinction is when: measured with the fallback put back, PUB-0002 was queued, the rig WAS
        // asked to export it, and the run failed as HRN001 only afterwards, out of Record() hashing
        // a workbook that is not there. So the plan's count claimed an export that could not happen
        // and Excel was started for it before anything said so. The rig is scripted for both entries
        // for the reason given above.
        using var repo = new TestRepo();
        repo.WithEntry("public", "PUB-0001");
        Directory.CreateDirectory(Path.Combine(repo.CorpusRoot, "public", "PUB-0002"));

        using var rig = new FakeRig(TestRepo.State, ScriptedAttempt.Exported, ScriptedAttempt.Exported);
        RunnerRun run = repo.Run(Rig(rig), null, "export");

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Codes.ShouldBe(["HRN005"]);
        run.Stderr.ShouldContain("neither workbook.xlsx / workbook.xlsm is there");
        rig.Calls.ShouldBe(["export PUB-0001", "dispose"]);
    }

    [Fact]
    public void Export_re_running_after_a_clean_pass_has_nothing_left_to_do()
    {
        // The backlog is what makes an interrupted overnight run resumable, which is the property
        // §2.4's re-baseline procedure leans on: a full-corpus re-export that dies at file 300 is
        // resumed rather than restarted.
        using var repo = new TestRepo();
        repo.WithEntry("public", "PUB-0001");

        using (var first = new FakeRig(TestRepo.State, ScriptedAttempt.Exported))
        {
            repo.Run(Rig(first), null, "export").ExitCode.ShouldBe(Program.ExitPass);
        }

        // A rig that cannot start: an empty queue must not reach the factory at all.
        RunnerRun run = repo.Run(UnusedRig, null, "export");

        run.ExitCode.ShouldBe(Program.ExitPass);
        run.Stdout.ShouldContain("nothing to export");
    }

    [Fact]
    public void A_failed_export_is_HRN001_and_a_gate_failure()
    {
        using var repo = new TestRepo();
        repo.WithEntry("public", "PUB-0001").WithEntry("public", "PUB-0002");

        using var rig = new FakeRig(
            TestRepo.State,
            ScriptedAttempt.Failed("refused"),
            ScriptedAttempt.Exported);
        RunnerRun run = repo.Run(Rig(rig), null, "export");

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Codes.ShouldBe(["HRN001"]);
        run.Stdout.ShouldContain("1 file exported, 1 file failed");
    }

    [Fact]
    public void An_export_the_rig_did_not_survive_exits_two_and_leaves_the_rest_to_the_backlog()
    {
        // FS-13 §2.2's amendment of 2026-12-09 on the corpus side, through the verb rather than the
        // loop. The rig dies on PUB-0002 and again on the fresh instance, so the run stops there:
        // what exported stands, nothing is recorded about the two files it got no answer for, and
        // the exit is the machine's code — a 1 would say two files were Excel declining them. The
        // backlog is what makes stopping cheap, so the row ends by asking it: both are queued again.
        using var repo = new TestRepo();
        repo.WithEntry("public", "PUB-0001").WithEntry("public", "PUB-0002").WithEntry("public", "PUB-0003");

        using var rig = new FakeRig(
            TestRepo.State,
            ScriptedAttempt.Exported,
            ScriptedAttempt.RigLost,
            ScriptedAttempt.RigLost);
        RunnerRun run = repo.Run(Rig(rig), null, "export");

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Codes.ShouldBeEmpty();
        run.Stdout.ShouldContain("1 file exported, 0 files failed, 2 files not attempted, on RIG-01.");
        run.Stderr.ShouldContain("oracle-runner export: the rig stopped at PUB-0002");
        run.Stderr.ShouldContain("2 files were not attempted and nothing is recorded about them.");
        rig.Calls.ShouldBe(["export PUB-0001", "export PUB-0002", "restart", "export PUB-0002", "dispose"]);
        File.Exists(Path.Combine(repo.Tree, "PUB-0001.oracle.json")).ShouldBeTrue();
        File.Exists(Path.Combine(repo.Tree, "PUB-0002.oracle.json")).ShouldBeFalse();

        RunnerRun plan = repo.Run(UnusedRig, null, "plan");

        plan.ExitCode.ShouldBe(Program.ExitPass);
        plan.Stdout.ShouldContain("2 files to export of 3 files in the corpus.");
        plan.Stdout.ShouldContain("public/PUB-0002 -> PUB-0002.pdf");
        plan.Stdout.ShouldContain("public/PUB-0003 -> PUB-0003.pdf");
    }

    [Fact]
    public void A_stopped_run_exits_two_even_after_a_file_excel_declined()
    {
        // The machine outranks the corpus. The refusal before the stop is real and keeps its
        // HRN001, but a 1 would tell a workflow the corpus had spoken for the whole queue, when the
        // rig stopped answering for part of it.
        using var repo = new TestRepo();
        repo.WithEntry("public", "PUB-0001").WithEntry("public", "PUB-0002");

        using var rig = new FakeRig(
            TestRepo.State,
            ScriptedAttempt.Failed("refused"),
            ScriptedAttempt.RigLost,
            ScriptedAttempt.RigLost);
        RunnerRun run = repo.Run(Rig(rig), null, "export");

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Codes.ShouldBe(["HRN001"]);
        run.Stdout.ShouldContain("0 files exported, 1 file failed, 1 file not attempted, on RIG-01.");
    }

    [Fact]
    public void A_confidential_entry_is_HRN008_and_is_never_queued()
    {
        // FS-13 §1.2 puts the oracle tree in blob container corpus-public and §1.6 says any
        // invocation that would copy a CNF- file outside the confidential paths aborts with HRN008.
        // Queuing one would instruct the rig to write real Excel output derived from a permissioned
        // user file into the public container.
        using var repo = new TestRepo();
        repo.WithEntry("public", "PUB-0001").WithEntry("confidential", "CNF-0001");

        using var rig = new FakeRig(TestRepo.State, ScriptedAttempt.Exported);
        RunnerRun run = repo.Run(Rig(rig), null, "export");

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Codes.ShouldBe(["HRN008"]);
        rig.Calls.ShouldBe(["export PUB-0001", "dispose"]);
        File.Exists(Path.Combine(repo.Tree, "CNF-0001.pdf")).ShouldBeFalse();
    }

    [Fact]
    public void A_confidential_id_misfiled_under_the_public_tier_is_never_exported()
    {
        // The runner is the end of the line: `plan` and `export` are what docs/ops/oracle-rig.md
        // §7.2 has the operator run on the rig, with no `harness validate` in front of either. A
        // CNF- id under public/ keyed on the directory would be exported here and its PDF written
        // into the tree §1.2 places in container corpus-public.
        using var repo = new TestRepo();
        repo.WithEntry("public", "PUB-0001").WithEntry("public", "CNF-0007");

        using var rig = new FakeRig(TestRepo.State, ScriptedAttempt.Exported);
        RunnerRun run = repo.Run(Rig(rig), null, "export");

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Codes.ShouldBe(["HRN008"]);
        rig.Calls.ShouldBe(["export PUB-0001", "dispose"]);
        File.Exists(Path.Combine(repo.Tree, "CNF-0007.pdf")).ShouldBeFalse();
        File.Exists(Path.Combine(repo.Tree, "CNF-0007.oracle.json")).ShouldBeFalse();
    }

    [Fact]
    public void A_lower_case_confidential_id_is_never_exported_either()
    {
        // The runner is the end of the line — §7.2 runs plan then export on the rig with no
        // `harness validate` in front of either — so a case-variant that reached the queue would be
        // exported. Measured against the built binary before the fix: `plan` listed
        // "public/cnf-0007 -> cnf-0007.pdf", exit 0, no HRN008.
        using var repo = new TestRepo();
        repo.WithEntry("public", "PUB-0001").WithEntry("public", "cnf-0007");

        using var rig = new FakeRig(TestRepo.State, ScriptedAttempt.Exported);
        RunnerRun run = repo.Run(Rig(rig), null, "export");

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Codes.ShouldBe(["HRN008"]);
        rig.Calls.ShouldBe(["export PUB-0001", "dispose"]);
        File.Exists(Path.Combine(repo.Tree, "cnf-0007.pdf")).ShouldBeFalse();
        File.Exists(Path.Combine(repo.Tree, "cnf-0007.oracle.json")).ShouldBeFalse();
    }

    [Fact]
    public void Plan_also_fails_on_a_confidential_entry_rather_than_quietly_omitting_it()
    {
        using var repo = new TestRepo();
        repo.WithEntry("confidential", "CNF-0001");

        RunnerRun run = repo.Run(UnusedRig, null, "plan");

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Codes.ShouldBe(["HRN008"]);
    }

    [Fact]
    public void A_build_other_than_the_pinned_one_is_HRN003_before_anything_is_opened()
    {
        // §2.3: the config pins exactly one current build and scoring against any other is HRN003.
        // Checked before Excel is started, because starting it holds an interactive session and has
        // to be reaped — every reason an invocation cannot proceed is worth finding for free. The
        // rig factory below would fail the run if it were reached.
        using var repo = new TestRepo();
        repo.WithEntry("public", "PUB-0001");

        RunnerRun run = repo.Run(UnusedRig, null, "export", "--build", "16.0.20228.20190-MEC");

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.StderrLines.ShouldBe(
            ["HRN003: Excel build 16.0.20228.20190-MEC does not match pinned baseline 16.0.19029.20144-MEC"]);
    }

    [Fact]
    public void The_pinned_build_may_be_named_explicitly()
    {
        using var repo = new TestRepo();
        repo.WithEntry("public", "PUB-0001");

        RunnerRun run = repo.Run(UnusedRig, null, "plan", "--build", "16.0.19029.20144-MEC");

        run.ExitCode.ShouldBe(Program.ExitPass);
        run.Codes.ShouldBeEmpty();
    }

    [Fact]
    public void An_unpinned_config_is_an_infrastructure_error_and_not_HRN003()
    {
        // HRN003's template names the baseline the run does not match, and an unregistered rig has
        // none. FS-13 §4.2 puts everything upstream of the corpus having spoken at exit 2.
        using var repo = new TestRepo(build: null, channel: null);
        repo.WithEntry("public", "PUB-0001");

        RunnerRun run = repo.Run(UnusedRig, null, "plan");

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Codes.ShouldBeEmpty();
        run.Stderr.ShouldContain("pins no oracle build");
        run.Stderr.ShouldContain("docs/ops/oracle-rig.md");
    }

    [Fact]
    public void The_committed_repo_resolves_its_pin_and_stops_at_the_corpus_it_does_not_have()
    {
        // The one test here that reads the committed configuration. Until 2026-11-27
        // spec/harness-config.yaml deliberately pinned nothing, because FS-13 §2.1's rig was not
        // registered, and the message an operator met was "pins no oracle build". RE-1143
        // registered it; the runner now gets past the pin to the corpus, which is not in this
        // repository and is fetched rather than committed (FS-13 §1.1).
        //
        // Same exit code, stronger assertion: reaching the corpus check means the config loaded and
        // the build parsed into a <build>-<channelCode> the runner could name a tree with.
        //
        // Over a copy of that configuration rather than this checkout's own root, because the
        // corpus absence is the other half of the claim and the live root does not guarantee it —
        // the rig fetches a corpus, and the tools/oracle-probe drivers that write at FS-13 §1.2's
        // probe tier leave one behind: fs02-probe-inputs.ps1 and fs19-open-rows.ps1 today.
        // See TestRepo.WithCommittedConfig.
        using var repo = TestRepo.WithCommittedConfig();

        RunnerRun run = repo.Run(UnusedRig, null, "plan");

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stderr.ShouldNotContain(
            "pins no oracle build",
            customMessage: "the committed config pins a build since the rig was registered; this "
                + "message means the pin was dropped rather than that the corpus is absent.");
        run.Stderr.ShouldContain("no corpus at");
    }

    [Fact]
    public void A_missing_corpus_is_an_infrastructure_error()
    {
        using var repo = new TestRepo();

        RunnerRun run = repo.Run(UnusedRig, null, "plan");

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stderr.ShouldContain("no corpus at");
    }

    [Fact]
    public void An_empty_corpus_tree_is_an_infrastructure_error_and_never_a_clean_pass()
    {
        // A run that looked at nothing must not report that nothing is outstanding: an empty corpus
        // and a fully-exported one would otherwise print the same reassuring line. The same rule
        // tools/test-gate exists for.
        using var repo = new TestRepo();
        Directory.CreateDirectory(Path.Combine(repo.CorpusRoot, "public"));

        RunnerRun run = repo.Run(UnusedRig, null, "plan");

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stderr.ShouldContain("no export queue could be built");
    }

    [Theory]
    [InlineData("16.0.19029.20144")]
    [InlineData("MEC")]
    [InlineData("16.0.19029.20144-MEC-x")]
    [InlineData("-MEC")]
    public void A_build_that_is_not_a_build_and_channel_pair_is_a_usage_error(string build)
    {
        using var repo = new TestRepo();
        repo.WithEntry("public", "PUB-0001");

        RunnerRun run = repo.Run(UnusedRig, null, "plan", "--build", build);

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stderr.ShouldContain("<build>-<channelCode>");
    }

    [Theory]
    [InlineData(new string[0], "no verb given")]
    [InlineData(new[] { "exprot" }, "unknown verb")]
    [InlineData(new[] { "plan", "--nope" }, "unknown option")]
    [InlineData(new[] { "plan", "--build" }, "requires a value")]
    [InlineData(new[] { "plan", "--build", "--corpus" }, "the next argument is")]
    [InlineData(new[] { "plan", "--build", "a-b", "--build", "c-d" }, "given twice")]
    public void A_line_that_does_not_parse_is_an_infrastructure_error_with_the_grammar(
        string[] args,
        string expected)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        int exit = Program.Run(args, stdout, stderr, Path.GetTempPath(), UnusedRig, null);

        exit.ShouldBe(Program.ExitInfrastructure);
        stderr.ToString().ShouldContain(expected);
        stderr.ToString().ShouldContain("usage: oracle-runner <verb> [options]");
    }

    [Theory]
    [InlineData("--help")]
    [InlineData("-h")]
    public void Help_is_answered_before_anything_is_parsed(string flag)
    {
        // Anywhere on the line and before the verb, the same rule `harness` follows: a usage request
        // typed after a failure has to be answered rather than parsed.
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        int exit = Program.Run(["export", flag], stdout, stderr, Path.GetTempPath(), UnusedRig, null);

        exit.ShouldBe(Program.ExitPass);
        stdout.ToString().ShouldContain("oracle-runner plan");
        stdout.ToString().ShouldContain("oracle-runner export");
        stdout.ToString().ShouldContain("0 pass, 1 gate failure, 2 infrastructure error");
        stderr.ToString().ShouldBeEmpty();
    }

    [Fact]
    public void A_rig_that_will_not_start_is_an_infrastructure_error()
    {
        using var repo = new TestRepo();
        repo.WithEntry("public", "PUB-0001");

        RunnerRun run = repo.Run(
            Failing("oracle-runner: Excel would not start — no ProgID"),
            null,
            "export");

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stderr.ShouldContain("Excel would not start");
    }

    [Fact]
    public void A_rig_whose_build_disagrees_with_the_pin_is_a_gate_failure()
    {
        // The rig raised the HRN itself: the machine spoke and disagreed with the pin, which is a
        // corpus-level verdict rather than a broken tool. §2.2 rule 3 and §2.3 together.
        using var repo = new TestRepo();
        repo.WithEntry("public", "PUB-0001");

        RunnerRun run = repo.Run(
            Failing(Hrn.BuildNotPinned("16.0.20228.20190", "16.0.19029.20144").Line),
            null,
            "export");

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Codes.ShouldBe(["HRN003"]);
    }

    [Fact]
    public void Rig_state_prints_the_four_values_the_registration_record_holds()
    {
        // The producer for §1's side of the cross-check docs/ops/oracle-rig.md §7.2 step 4 performs.
        // Without it the operator hand-rolls a digest — which disagrees for a reason that is not
        // drift — or fills §1 by copying a sidecar, which makes the cross-check tautological.
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        int exit = Program.Run(
            ["rig-state"],
            stdout,
            stderr,
            Path.GetTempPath(),
            UnusedRig,
            null,
            () => new RigMachineState("RIG-01", @"C:\Windows\Fonts", "aa", "bb", TestRepo.Regional));

        exit.ShouldBe(Program.ExitPass);
        stderr.ToString().ShouldBeEmpty();

        // Whole output, not a Contains: the block docs/ops/oracle-rig.md §1 is filled from is these
        // lines and nothing else, so a row that stopped being printed has to redden here.
        stdout.ToString().Replace("\r\n", "\n", StringComparison.Ordinal).ShouldBe(
            "machine\tRIG-01\nfontDirectory\tC:\\Windows\\Fonts\nfontListHash\taa\n"
                + "resolvedPaletteHash\tbb\n"
                + "regional.shortDate\tM-d-yy\n"
                + "regional.longDate\tdddd, MMMM d, yyyy\n"
                + "regional.shortTime\th:mm tt\n"
                + "regional.dateSeparator\t-\n"
                + "regional.timeSeparator\t:\n"
                + "regional.listSeparator\t,\n"
                + "regional.currencySymbol\t$\n"
                + "regional.decimalSeparator\t.\n"
                + "regional.groupSeparator\t,\n"
                + "regional.lcid\t00000409\n");
    }

    [Fact]
    public void Rig_state_needs_no_repo_and_no_pinned_build()
    {
        // Commissioning items 6, 7 and 7a run BEFORE item 4 pins a build, so a rig-state that
        // built a plan first would answer "pins no oracle build" to the one command whose output
        // goes into the record that pin is copied from. Driven from a temp directory that is not a
        // repo at all: no rendlio.sln above it, no config anywhere.
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        int exit = Program.Run(
            ["rig-state"],
            stdout,
            stderr,
            Path.GetTempPath(),
            UnusedRig,
            null,
            () => new RigMachineState("RIG-01", "F", "aa", "bb", TestRepo.Regional));

        exit.ShouldBe(Program.ExitPass);
        stderr.ToString().ShouldNotContain("repo root");
        stderr.ToString().ShouldNotContain("pins no oracle build");
    }

    [Fact]
    public void Rig_state_reports_a_machine_it_cannot_read_rather_than_a_partial_reading()
    {
        // The same refusal ExcelOracleRig.Start makes. A partial reading recorded as though it were
        // whole is precisely the failure these two hashes exist to catch.
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        int exit = Program.Run(
            ["rig-state"],
            stdout,
            stderr,
            Path.GetTempPath(),
            UnusedRig,
            null,
            () => throw new InvalidOperationException("HKCU\\Control Panel\\Colors carries no readable 'Hilight'"));

        exit.ShouldBe(Program.ExitInfrastructure);
        stdout.ToString().ShouldBeEmpty();
        stderr.ToString().ShouldContain("could not be read");
        stderr.ToString().ShouldContain("Hilight");
    }

    [Theory]
    [InlineData("--build", "16.0.19029.20144-MEC")]
    [InlineData("--corpus", "somewhere")]
    [InlineData("--repo-root", "somewhere")]
    public void Rig_state_takes_no_options(string option, string value)
    {
        // Accepting one and ignoring it would answer an operator who thinks they scoped the
        // reading; the reading has no scope to give.
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        int exit = Program.Run(["rig-state", option, value], stdout, stderr, Path.GetTempPath(), UnusedRig, null);

        exit.ShouldBe(Program.ExitInfrastructure);
        stderr.ToString().ShouldContain("'rig-state' takes no option '" + option + "'");
    }

    [Fact]
    public void Rig_state_is_in_the_grammar_and_in_the_usage()
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        Program.Run(["--help"], stdout, stderr, Path.GetTempPath(), UnusedRig, null).ShouldBe(Program.ExitPass);
        stdout.ToString().ShouldContain("oracle-runner rig-state");

        using var unknownOut = new StringWriter();
        using var unknownErr = new StringWriter();
        Program.Run(["rigstate"], unknownOut, unknownErr, Path.GetTempPath(), UnusedRig, null)
            .ShouldBe(Program.ExitInfrastructure);

        // The whole grammar, not just this verb's row in it. The list is joined from the verb
        // constants rather than written out as prose, so what an assertion on one name would pin is
        // that the name exists — and what a reader of this message needs is that it is complete.
        // FS-13 §1.8's `battery-export` is the fourth, and it arrived without this line noticing.
        unknownErr.ToString().ShouldContain("plan, export, rig-state, battery-export");
    }

    [Fact]
    public void The_regional_read_resolves_every_field_the_block_declares()
    {
        // WindowsMachineState.Regional() maps OracleRegionalSettings' ten field names onto ten
        // HKCU\Control Panel\International value names by hand, and OracleRegionalSettings.From
        // then INDEXES the result by field name. So a rename on either side compiles, passes every
        // rig-state row above — each of those injects a RigMachineState and never reaches the
        // reader — and throws KeyNotFoundException on the rig, during the one commissioning run
        // that fills docs/ops/oracle-rig.md §1 item 7a. Nothing else in this tree calls it.
        //
        // Windows-only, like the class it lives on: the reader IS the registry. The inverse of
        // Export_with_no_injected_rig_refuses_on_a_machine_that_is_not_windows below, and the Linux
        // leg early-returns here for the same reason that row early-returns on Windows.
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        // Returning at all is the assertion. Every declared entry is read or refused — an absent
        // one is the documented InvalidOperationException naming it — so a record in hand says the
        // mapping resolved and all ten values were there.
        OracleRegionalSettings regional = WindowsMachineState.Regional();

        // Twice, and equal: the reader holds no state and consults no clock, which is what makes a
        // sidecar's `regional` attributable to the MACHINE rather than to the run that wrote it.
        // Nothing here pins a value — those are this box's, and recording them is the whole point.
        WindowsMachineState.Regional().ShouldBe(regional);
    }

    [Fact]
    public void Export_with_no_injected_rig_refuses_on_a_machine_that_is_not_windows()
    {
        // The one branch in Program that no test supplying a factory can reach. It fires only where
        // OperatingSystem.IsWindows() is false, so the Linux leg is what covers it —
        // `pwsh -File tools/linux-gate/linux-gate.ps1 engine` runs this assembly.
        //
        // On Windows it returns early, and that is a deliberate refusal rather than laziness: with
        // no factory the run reaches ExcelOracleRig.Start, which on a machine that HAS a licensed
        // Excel — this repo's operator box is the rig — creates a real out-of-process COM server and
        // then reaps it. Measured here: 5 s, and an exit code of 1 rather than 2, because Excel
        // started, reported its build, and disagreed with this temp repo's fictional pin (HRN003).
        // A suite that launches Excel as a side effect of asserting a Linux-only branch is a suite
        // that leaks processes on every developer box that runs it.
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var repo = new TestRepo();
        repo.WithEntry("public", "PUB-0001");

        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        int exit = Program.Run(
            ["export", "--repo-root", repo.Root],
            stdout,
            stderr,
            repo.Root,
            rig: null,
            clock: null);

        exit.ShouldBe(Program.ExitInfrastructure);
        stderr.ToString().ShouldContain("the rig is a Windows machine");
        stderr.ToString().ShouldContain("oracle-runner plan");
        stdout.ToString().ShouldBeEmpty();
    }

    private static RigFactory Rig(IOracleRig rig) =>
        (OracleBaseline pin, out string? failure) =>
        {
            failure = null;
            return rig;
        };

    private static RigFactory Failing(string message) =>
        (OracleBaseline pin, out string? failure) =>
        {
            failure = message;
            return null;
        };
}
