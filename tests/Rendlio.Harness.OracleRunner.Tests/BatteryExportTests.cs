using System.Text;
using Rendlio.Harness.Cli;

namespace Rendlio.Harness.OracleRunner.Tests;

/// <summary>
/// FS-13 §1.8 rule 6's export half: <c>oracle-runner battery-export</c> against the fake rig.
/// </summary>
/// <remarks>
/// <para>No Excel is started by anything here. <see cref="FakeRig"/> is the same seam every other
/// export row in this suite uses, so the whole of §2.2 rule 1's loop — the budget, the
/// kill-and-retry-once, the HRN001 on a second failure, the run continuing past a bad file — is
/// exercised on either operating system over a battery queue instead of a corpus one.</para>
/// <para>Every row names its own machine. The store is what admits a battery run at all (§1.8), and
/// a suite that read <see cref="Environment.MachineName"/> would pass on one box and be unreachable
/// on every other.</para>
/// </remarks>
public sealed class BatteryExportTests
{
    /// <summary>The machine these configurations register. Not this one, ever.</summary>
    private const string RegisteredMachine = "SYNTHETIC-BATTERY-HOST";

    private static RigFactory Rig(IOracleRig rig) =>
        (OracleBaseline pin, out string? failure) =>
        {
            failure = null;
            return rig;
        };

    private static readonly RigFactory UnusedRig = (OracleBaseline pin, out string? failure) =>
    {
        failure = "oracle-runner: this invocation must not start a rig at all.";
        return null;
    };

    [Fact]
    public void A_machine_that_is_not_the_registered_store_is_refused()
    {
        using var repo = new TestRepo(confidentialMachine: RegisteredMachine);

        RunnerRun run = repo.Run(UnusedRig, null, Program.BatteryExportVerb, "--run", "abcdef012345");

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stderr.ShouldContain("runs only on the registered confidential machine");
    }

    [Fact]
    public void A_run_id_with_no_ledger_under_it_names_the_verb_that_mints_one()
    {
        using var repo = new TestRepo(confidentialMachine: RegisteredMachine);

        RunnerRun run = repo.RunOn(
            RegisteredMachine,
            UnusedRig,
            null,
            Program.BatteryExportVerb,
            "--run",
            "abcdef012345");

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stderr.ShouldContain("harness battery --plan");
    }

    [Fact]
    public void The_verb_takes_no_corpus_and_no_build()
    {
        // FS-13 §1.8's population is neither a corpus nor a tier and its run id is not a build. Kept
        // apart in the parser rather than ignored downstream, so a line that mixed the two
        // vocabularies is answered as the usage error it is instead of planning something else.
        using var repo = new TestRepo(confidentialMachine: RegisteredMachine);

        foreach (string option in new[] { "--corpus", "--build" })
        {
            RunnerRun run = repo.RunOn(
                RegisteredMachine,
                UnusedRig,
                null,
                Program.BatteryExportVerb,
                option,
                "x");

            run.ExitCode.ShouldBe(Program.ExitInfrastructure);
            run.Stderr.ShouldContain("takes no option '" + option + "'");
        }

        RunnerRun corpus = repo.RunOn(RegisteredMachine, UnusedRig, null, "plan", "--run", "x");
        corpus.ExitCode.ShouldBe(Program.ExitInfrastructure);
        corpus.Stderr.ShouldContain("--run belongs to '" + Program.BatteryExportVerb + "'");
    }

    [Fact]
    public void Only_a_parse_clean_handle_is_queued()
    {
        // The rig-safety condition of FS-13 §2.1's amendment, enforced where it has to be: before
        // Excel is started. A handle the screen refused is in the ledger, is counted by the
        // aggregate, and is handed to no rig on any machine.
        using var repo = new TestRepo(confidentialMachine: RegisteredMachine);
        string runId = Ledger(repo, [("BAT-0001", true), ("BAT-0002", false), ("BAT-0003", true)]);

        using var rig = new FakeRig(TestRepo.State, ScriptedAttempt.Exported, ScriptedAttempt.Exported);
        RunnerRun run = repo.RunOn(
            RegisteredMachine,
            Rig(rig),
            null,
            Program.BatteryExportVerb,
            "--run",
            runId);

        run.ExitCode.ShouldBe(Program.ExitPass);
        run.Stdout.ShouldContain("2 files to export");
        run.Stdout.ShouldContain("1 file screened out and never opened");
        rig.Calls.ShouldBe(["export BAT-0001", "export BAT-0003", "dispose"], ignoreOrder: false);
    }

    [Theory]
    [InlineData("MacroEnabled")]
    [InlineData("Ole2")]
    [InlineData("ZipNonSpreadsheet")]
    public void A_parse_clean_handle_that_is_not_in_scope_is_withheld_too(string className)
    {
        // The OTHER of FS-13 §2.1's two ledger-recorded conditions, and the one a screen verdict
        // cannot stand in for: `HostileFileScreen` reads OOXML parts and has no opinion about
        // `xl/vbaProject.bin`, so a macro-enabled package is `ParseOk` — the exact row that would
        // ride a ParseOk-only filter onto the registered workstation.
        //
        // `--plan` cannot mint this row: it samples from the in-scope set and hard-codes `InScope`.
        // That is why the arrangement writes the ledger by hand, and why the check is worth having
        // — the ledger is a hand-readable TSV under the store that §1.8 invites an operator to read,
        // and an earlier or later build could have written it.
        //
        // The class arrives as its ledger spelling rather than as the enum, for the reason
        // BatteryVerbTests states about modes: a public theory method may not take an internal
        // parameter type, and the name is what the `class` column holds anyway.
        BatteryFileClass measured = Enum.Parse<BatteryFileClass>(className);

        using var repo = new TestRepo(confidentialMachine: RegisteredMachine);
        string runId = Ledger(
            repo,
            [
                ("BAT-0001", true, BatteryFileClass.InScope),
                ("BAT-0002", true, measured),
            ]);

        using var rig = new FakeRig(TestRepo.State, ScriptedAttempt.Exported);
        RunnerRun run = repo.RunOn(
            RegisteredMachine,
            Rig(rig),
            null,
            Program.BatteryExportVerb,
            "--run",
            runId);

        run.ExitCode.ShouldBe(Program.ExitPass);
        rig.Calls.ShouldBe(["export BAT-0001", "dispose"], ignoreOrder: false);

        // And the verdict says where the second row went, rather than dropping it out of an
        // arithmetic a reader is invited to check against the ledger's length.
        run.Stdout.ShouldContain("1 file to export");
        run.Stdout.ShouldContain("1 file withheld as not macro-free");
    }

    [Fact]
    public void An_opened_handle_gets_a_pdf_and_a_sidecar_the_battery_reader_reads_back()
    {
        using var repo = new TestRepo(confidentialMachine: RegisteredMachine);
        string runId = Ledger(repo, [("BAT-0001", true)]);

        using var rig = new FakeRig(TestRepo.State, ScriptedAttempt.Exported);
        RunnerRun run = repo.RunOn(
            RegisteredMachine,
            Rig(rig),
            null,
            Program.BatteryExportVerb,
            "--run",
            runId);

        run.ExitCode.ShouldBe(Program.ExitPass);

        string oracle = BatteryRunPaths.Oracle(BatteryRunPaths.Root(repo.Store!, runId));
        File.Exists(Path.Combine(oracle, "BAT-0001" + OracleRecord.PdfSuffix)).ShouldBeTrue();

        string sidecar = Path.Combine(oracle, "BAT-0001" + OracleRecord.FileSuffix);
        File.Exists(sidecar).ShouldBeTrue();

        // Under the handle grammar, which is the whole reason `TryRead` takes one: the corpus
        // grammar would refuse a sidecar the runner correctly wrote.
        OracleRecord.TryRead(
                File.ReadAllText(sidecar),
                OracleIdGrammar.BatteryHandle,
                out OracleRecord? record,
                out string? reason)
            .ShouldBeTrue(reason);
        record.ShouldNotBeNull().CorpusId.ShouldBe("BAT-0001");

        OracleRecord.TryRead(File.ReadAllText(sidecar), out _, out _).ShouldBeFalse();
    }

    [Fact]
    public void A_handle_excel_refuses_is_hrn021_beside_the_runners_own_hrn001()
    {
        // FS-13 §1.8 rule 6: a failed attempt is Excel declining the file. The runner records HRN001
        // for why; the battery records HRN021 to say the handle is not in the scored population. Both
        // are emitted, and the export document carries both counts.
        using var repo = new TestRepo(confidentialMachine: RegisteredMachine);
        string runId = Ledger(repo, [("BAT-0001", true), ("BAT-0002", true)]);

        using var rig = new FakeRig(
            TestRepo.State,
            ScriptedAttempt.Exported,
            ScriptedAttempt.Failed("Excel would not open the file"));

        RunnerRun run = repo.RunOn(
            RegisteredMachine,
            Rig(rig),
            null,
            Program.BatteryExportVerb,
            "--run",
            runId);

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Codes.ShouldBe(["HRN001", "HRN021"], ignoreOrder: false);
        run.Stderr.ShouldContain("Battery file BAT-0002 not opened by Excel");

        BatteryExportDocument document = BatteryDocuments
            .ReadExport(File.ReadAllText(Path.Combine(
                BatteryRunPaths.Root(repo.Store!, runId),
                BatteryDocuments.ExportFileName)))
            .ShouldNotBeNull();

        document.Opened.ShouldBe(1);
        document.Refused.ShouldBe(1);
        document.Hrn001.ShouldBe(1);
        document.Handles.Single(row => row.Handle == "BAT-0002").Outcome.ShouldBe(BatteryExport.Refused);
        document.Handles.Single(row => row.Handle == "BAT-0001").Detail.ShouldBeNull();
    }

    [Fact]
    public void A_timeout_costs_a_restart_and_exactly_one_more_attempt()
    {
        // §2.2 rule 1 over a battery queue, unchanged. The loop is `ExportRun.Execute` and not a
        // second copy of it, which is what this row is here to keep true: a battery export that grew
        // its own retry policy would be a second reading of the rule the corpus path already has.
        using var repo = new TestRepo(confidentialMachine: RegisteredMachine);
        string runId = Ledger(repo, [("BAT-0001", true)]);

        using var rig = new FakeRig(TestRepo.State, ScriptedAttempt.TimedOut, ScriptedAttempt.Exported);
        RunnerRun run = repo.RunOn(
            RegisteredMachine,
            Rig(rig),
            null,
            Program.BatteryExportVerb,
            "--run",
            runId);

        run.ExitCode.ShouldBe(Program.ExitPass);
        rig.Calls.ShouldBe(["export BAT-0001", "restart", "export BAT-0001", "dispose"], ignoreOrder: false);
    }

    [Fact]
    public void The_log_names_the_handle_and_never_the_workbook()
    {
        // §1.8 gives the population no ids and keeps its paths in the ledger. A runner log is not
        // the ledger, so a diagnostic naming the file would be the leak HRN022 refuses one document
        // over — written by the code that refuses it.
        using var repo = new TestRepo(confidentialMachine: RegisteredMachine);
        string runId = Ledger(repo, [("BAT-0001", true)]);

        using var rig = new FakeRig(TestRepo.State, ScriptedAttempt.Failed("Excel declined it"));
        RunnerRun run = repo.RunOn(
            RegisteredMachine,
            Rig(rig),
            null,
            Program.BatteryExportVerb,
            "--run",
            runId);

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Stdout.ShouldNotContain(Population(repo));
        run.Stderr.ShouldNotContain(Population(repo));
        run.Stdout.ShouldContain("BAT-0001");
    }

    [Fact]
    public void Off_the_rig_it_prints_the_queue_and_exits_two()
    {
        // `plan`'s dry print exists because planning is a pure function of committed inputs, and
        // exporting is not — so a dry run that exited 0 would be indistinguishable from one that
        // exported. Only assertable where the real Windows path would otherwise be taken.
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var repo = new TestRepo(confidentialMachine: RegisteredMachine);
        string runId = Ledger(repo, [("BAT-0001", true)]);

        RunnerRun run = repo.RunOn(
            RegisteredMachine,
            rig: null,
            clock: null,
            Program.BatteryExportVerb,
            "--run",
            runId);

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stdout.ShouldContain("BAT-0001");
        run.Stderr.ShouldContain("nothing was exported");
    }

    [Fact]
    public void The_usage_text_names_the_verb_and_its_one_option()
    {
        using var repo = new TestRepo(confidentialMachine: RegisteredMachine);

        RunnerRun run = repo.Run(UnusedRig, null, "--help");

        run.ExitCode.ShouldBe(Program.ExitPass);
        run.Stdout.ShouldContain("oracle-runner " + Program.BatteryExportVerb);
        run.Stdout.ShouldContain(RunnerCommandLine.RunOption);
    }

    /// <summary>
    /// The population directory a ledger's relative paths are under.
    /// </summary>
    /// <remarks>
    /// Under the store, which is not where FS-13 §1.8 puts a real population — that one is wherever
    /// the operator downloaded it — but is where a temporary one can live and be swept up:
    /// <see cref="TestRepo.Dispose"/> deletes the store, and a population left in <c>%TEMP%</c>
    /// after a suite is the one directory on this box that would look like a real battery
    /// population to somebody reading the disk.
    /// </remarks>
    private static string Population(TestRepo repo) => Path.Combine(repo.Store!.Root, "population");

    /// <summary>
    /// Writes one FS-13 §1.8 ledger and plan into the store, with a file per handle in a population
    /// directory beside the repo.
    /// </summary>
    /// <param name="repo">The repo, which must have registered a store.</param>
    /// <param name="handles">The handle and whether the screen passed it.</param>
    /// <returns>The run id the ledger produces.</returns>
    /// <summary>A ledger whose every row is in scope — the only shape <c>--plan</c> mints.</summary>
    private static string Ledger(TestRepo repo, IReadOnlyList<(string Handle, bool ParseOk)> handles) =>
        Ledger(
            repo,
            [.. handles.Select(row => (row.Handle, row.ParseOk, BatteryFileClass.InScope))]);

    /// <summary>A ledger whose rows carry a stated class, including one no <c>--plan</c> writes.</summary>
    private static string Ledger(
        TestRepo repo,
        IReadOnlyList<(string Handle, bool ParseOk, BatteryFileClass Class)> handles)
    {
        string population = Population(repo);
        Directory.CreateDirectory(population);

        var rows = new List<BatteryLedgerRow>();
        foreach ((string handle, bool parseOk, BatteryFileClass measured) in handles)
        {
            string relativePath = "batch/" + handle.ToLowerInvariant();
            byte[] bytes = Encoding.UTF8.GetBytes("synthetic battery file for " + handle);
            string absolute = Path.Combine(
                population,
                relativePath.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(absolute)!);
            File.WriteAllBytes(absolute, bytes);

            rows.Add(new BatteryLedgerRow(
                handle,
                relativePath,
                TestRepo.Sha256(bytes),
                measured,
                parseOk ? BatteryLedger.ParseOk : "LimitTrip",
                parseOk ? null : "W8003"));
        }

        string runId = BatteryLedger.RunId(rows);
        string directory = BatteryRunPaths.Root(repo.Store!, runId);
        Directory.CreateDirectory(directory);

        var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        File.WriteAllBytes(
            Path.Combine(directory, BatteryLedger.FileName),
            utf8.GetBytes(BatteryLedger.Render(rows)));
        File.WriteAllBytes(
            Path.Combine(directory, BatteryDocuments.PlanFileName),
            utf8.GetBytes(BatteryDocuments.Render(new BatteryPlanDocument(
                BatteryDocuments.SchemaVersion,
                "synthetic",
                population.Replace('\\', '/'),
                runId,
                rows.Count,
                [new BatteryClassCount(nameof(BatteryFileClass.InScope), rows.Count)],
                rows.Count,
                0,
                rows.Count,
                "1",
                []))));

        return runId;
    }
}
