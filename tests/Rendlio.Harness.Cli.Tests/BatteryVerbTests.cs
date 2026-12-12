using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// FS-13 §7's <c>harness battery</c> and §1.8's three modes, driven in process.
/// </summary>
/// <remarks>
/// <para>The machine name is what puts a run into confidential mode, and every row that needs a
/// store names one — so the store this suite writes into is a temporary directory a
/// <see cref="SyntheticRepo"/> made, on either operating system. Nothing here touches the registered
/// machine, and nothing here reads a directory of real third-party files.</para>
/// <para>Step 1 is the pair adapter, which is the seam <c>ScoreRun</c> already exposes: FS-13 §1.8's
/// <c>--score</c> takes the same factory, so a run measures two committed PDFs rather than starting
/// the engine.</para>
/// </remarks>
public sealed class BatteryVerbTests
{
    /// <summary>The machine a synthetic repository registers as its confidential store.</summary>
    private const string Machine = "battery-suite";

    [Fact]
    public async Task A_machine_that_is_not_the_registered_store_is_refused_before_anything_is_walked()
    {
        // FS-13 §1.8's first rule, and the reason it is first: the population may be read on one
        // machine, and a refusal after the walk would have read a quarter of a million third-party
        // files to say so. The repository below registers no store at all, which is what every
        // machine but the operator's looks like to this verb.
        using var repo = new SyntheticRepo(signed: true);

        (int exit, string stdout, string stderr) = await repo.Battery(
            new BatteryRun.Options(BatteryMode.Plan, "nowhere", "d", 1, "s", null, null, null));

        exit.ShouldBe(Program.ExitInfrastructure);
        stdout.ShouldBeEmpty();
        stderr.ShouldContain("runs only on the registered confidential machine");
    }

    [Theory]
    [InlineData("--plan", "--dir")]
    [InlineData("--score", "--run")]
    [InlineData("--aggregate", "--run")]
    public async Task A_mode_missing_what_fs13_asks_of_it_is_a_usage_error(string mode, string option)
    {
        // The mode arrives as its FS-13 §7 spelling rather than as the enum: a public theory method
        // may not take an internal parameter type, and the option name is what §7's row states
        // anyway.
        using var repo = new SyntheticRepo(signed: true, confidentialMachine: Machine);

        (int exit, _, string stderr) = await repo.Battery(
            new BatteryRun.Options(Mode(mode), null, null, null, null, null, null, null));

        exit.ShouldBe(Program.ExitInfrastructure);
        stderr.ShouldContain(option);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(10000)]
    [InlineData(int.MaxValue)]
    public async Task A_sample_outside_the_handle_grammar_is_refused_before_anything_is_walked(
        int sample)
    {
        // Bounded at BOTH ends, and both at parse time. The ceiling is FS-13 §1.8 rule 4's
        // four-digit handle: position 10000 has no handle, and `BatteryPopulation.Handle` throws
        // there. But the walk and the screen run before the first handle is minted, so a ceiling
        // left to that throw would classify a quarter of a million files, guard-parse the first
        // 9,999 of them, and then exit 2 on a stack trace with no ledger and nothing naming the
        // limit — the one unhandled-exception shape available in a verb whose rule is that every
        // diagnostic is an `Hrn` code or a named usage error.
        //
        // The directory is real and non-empty, so a refusal here is the bound and not a missing
        // --dir: this arrangement would otherwise pass for the wrong reason.
        using var repo = new SyntheticRepo(signed: true, confidentialMachine: Machine);
        using var population = new TempDirectory();

        Populate(population);

        (int exit, string stdout, string stderr) = await Plan(repo, population, sample, seed: "1");

        exit.ShouldBe(Program.ExitInfrastructure);
        stderr.ShouldContain("--sample is " + sample.ToString(CultureInfo.InvariantCulture));
        stdout.ShouldBeEmpty();

        // Nothing was written: a refused plan mints no run directory, so there is no half-run for a
        // later `--score` or `battery-export` to find. The store's `battery/` is created by the
        // first run that writes one, so its absence is the same answer as its emptiness.
        string[] minted = Directory.Exists(repo.Store!.Battery)
            ? Directory.GetDirectories(repo.Store.Battery)
            : [];

        minted.ShouldBeEmpty();
    }

    /// <summary>FS-13 §7's spelling of a mode, as the verb's own options carry it.</summary>
    private static BatteryMode Mode(string option) => option switch
    {
        Verbs.PlanOption => BatteryMode.Plan,
        Verbs.ScoreOption => BatteryMode.Score,
        _ => BatteryMode.Aggregate,
    };

    [Fact]
    public async Task A_plan_writes_a_ledger_a_second_plan_reproduces_byte_for_byte()
    {
        // FS-13 §1.8 rule 2's whole claim: the sample is a pure function of the directory, the seed
        // and the count, so two plans over one unchanged directory land in the same run directory
        // and write the same bytes. There is no committed record to check a battery run against —
        // this property is what stands in for one.
        using var repo = new SyntheticRepo(signed: true, confidentialMachine: Machine);
        using var population = new TempDirectory();

        Populate(population);

        (int first, string stdout, _) = await Plan(repo, population, sample: 3, seed: "1");
        first.ShouldBe(Program.ExitPass);

        string runId = RunId(repo);
        string ledger = Path.Combine(
            BatteryRunPaths.Root(repo.Store!, runId),
            BatteryLedger.FileName);
        byte[] once = File.ReadAllBytes(ledger);
        byte[] plan = File.ReadAllBytes(
            Path.Combine(BatteryRunPaths.Root(repo.Store!, runId), BatteryDocuments.PlanFileName));

        (int second, string again, _) = await Plan(repo, population, sample: 3, seed: "1");

        second.ShouldBe(Program.ExitPass);
        again.ShouldBe(stdout);
        File.ReadAllBytes(ledger).ShouldBe(once);
        File.ReadAllBytes(
                Path.Combine(BatteryRunPaths.Root(repo.Store!, runId), BatteryDocuments.PlanFileName))
            .ShouldBe(plan);

        // Three handles, ordinal by relative path, and the run id is the ledger's own digest.
        BatteryLedger.TryRead(
                Encoding.UTF8.GetString(once),
                out IReadOnlyList<BatteryLedgerRow>? rows,
                out string? reason)
            .ShouldBeTrue(reason);

        rows.ShouldNotBeNull().Count.ShouldBe(3);
        rows.Select(row => row.Handle).ShouldBe(["BAT-0001", "BAT-0002", "BAT-0003"], ignoreOrder: false);
        rows.Select(row => row.RelativePath).ShouldBe(
            [.. rows.Select(row => row.RelativePath).Order(StringComparer.Ordinal)],
            ignoreOrder: false);
        BatteryLedger.RunId(rows).ShouldBe(runId);
    }

    [Fact]
    public async Task The_plan_counts_every_class_and_excludes_the_macro_enabled_package()
    {
        using var repo = new SyntheticRepo(signed: true, confidentialMachine: Machine);
        using var population = new TempDirectory();

        Populate(population);

        (int exit, string stdout, _) = await Plan(repo, population, sample: 3, seed: "1");
        exit.ShouldBe(Program.ExitPass);

        BatteryPlanDocument document = BatteryDocuments
            .ReadPlan(File.ReadAllText(Path.Combine(
                BatteryRunPaths.Root(repo.Store!, RunId(repo)),
                BatteryDocuments.PlanFileName)))
            .ShouldNotBeNull();

        document.Enumerated.ShouldBe(6);
        document.InScope.ShouldBe(3);
        document.MacroExcluded.ShouldBe(1);
        document.Classes.Sum(row => row.Files).ShouldBe(document.Enumerated);
        document.Classes.Single(row => row.Class == nameof(BatteryFileClass.Ole2)).Files.ShouldBe(1);

        // The verdict is counts and the run id and nothing else — no path, no name, no digest.
        stdout.ShouldContain("6 files enumerated");
        stdout.ShouldContain("3 files in scope");
        stdout.ShouldContain("1 file macro-excluded");
        stdout.ShouldContain("oracle-runner battery-export --run " + RunId(repo));
    }

    [Fact]
    public async Task A_sampled_file_the_screen_refuses_reaches_the_ledger_with_its_w_code()
    {
        // FS-13 §1.8 rule 3. The file below is a ZIP whose `xl/workbook.xml` is not well-formed XML,
        // which is FS-13 OPEN-13's arm of the screen: the container is sound, the marker is there,
        // so the sniff admits it and the guarded parse does not. It is counted, it carries what the
        // screen concluded, and the export runner will never queue it.
        using var repo = new SyntheticRepo(signed: true, confidentialMachine: Machine);
        using var population = new TempDirectory();

        Workbook(population, "only", wellFormed: false);

        (int exit, string stdout, _) = await Plan(repo, population, sample: 1, seed: "1");
        exit.ShouldBe(Program.ExitPass);

        BatteryLedger.TryRead(
                File.ReadAllText(Path.Combine(
                    BatteryRunPaths.Root(repo.Store!, RunId(repo)),
                    BatteryLedger.FileName)),
                out IReadOnlyList<BatteryLedgerRow>? rows,
                out string? reason)
            .ShouldBeTrue(reason);

        BatteryLedgerRow row = rows.ShouldNotBeNull().ShouldHaveSingleItem();
        row.ParsedCleanly.ShouldBeFalse();

        // Which outcome the guard reaches is FS-12 §5's business and not this row's — what §1.8
        // rule 3 requires is that whatever it concluded is in the ledger, that the file is counted,
        // and that it never reaches the rig.
        row.Screen.ShouldNotBe(BatteryLedger.ParseOk);
        row.Class.ShouldBe(BatteryFileClass.InScope);

        BatteryDocuments
            .ReadPlan(File.ReadAllText(Path.Combine(
                BatteryRunPaths.Root(repo.Store!, RunId(repo)),
                BatteryDocuments.PlanFileName)))
            .ShouldNotBeNull()
            .ScreenedOut.ShouldHaveSingleItem()
            .Files.ShouldBe(1);

        stdout.ShouldContain("1 file screened out");
    }

    [Fact]
    public async Task A_score_measures_every_opened_handle_and_writes_the_three_artefacts()
    {
        using var repo = new SyntheticRepo(signed: true, confidentialMachine: Machine);

        string runId = repo.WriteBatteryRun(
            [("BAT-0001", true, true), ("BAT-0002", true, false), ("BAT-0003", false, false)]);

        (int exit, string stdout, string stderr) = await repo.Battery(
            new BatteryRun.Options(BatteryMode.Score, null, null, null, null, runId, repo.Profile, null));

        exit.ShouldBe(Program.ExitPass, stderr);
        stdout.ShouldContain("1 file scored under " + repo.Profile);

        // Only the opened, parse-clean handle: a refused one is counted and never scored (rule 6),
        // and a screened-out one never reached the rig at all (rule 3).
        string directory = Path.Combine(
            BatteryRunPaths.Root(repo.Store!, runId),
            repo.Profile,
            "BAT-0001");

        // The two artefacts THIS side writes. FS-13 §1.8's third — `report.json` — is the engine's
        // own `--report` output and is written by the CLI adapter, which this run does not use: the
        // pair adapter stands in for step 1 and returns a committed PDF. The fixture row is where a
        // populated compat report is read, and `ScoreVerbTests` is where the real adapter's shape is.
        foreach (string fileName in new[] { "candidate.pdf", "score.json" })
        {
            File.Exists(Path.Combine(directory, fileName)).ShouldBeTrue(fileName);
        }

        Directory.Exists(Path.Combine(BatteryRunPaths.Root(repo.Store!, runId), repo.Profile, "BAT-0002"))
            .ShouldBeFalse();
        repo.Renders.ShouldBe(1);

        // The document names the handle where a corpus score names an id, and the band follows from
        // an identical pair.
        using var json = System.Text.Json.JsonDocument.Parse(
            File.ReadAllText(Path.Combine(directory, "score.json")));
        json.RootElement.GetProperty("corpusId").GetString().ShouldBe("BAT-0001");
        json.RootElement.GetProperty("verdict").GetProperty("band").GetString().ShouldBe("A");
    }

    [Fact]
    public async Task A_score_refuses_before_rendering_when_rubric_twelve_is_unsigned()
    {
        // FS-13 §3.1's gate is checked before the oracle pin, before the font profile and before any
        // candidate is rendered — `score`'s order, and for `score`'s reason. A population with no
        // licence is not a reason to relax a rule about what this engine may claim.
        using var repo = new SyntheticRepo(signed: false, confidentialMachine: Machine);

        string runId = repo.WriteBatteryRun([("BAT-0001", true, true)]);

        (int exit, string stdout, string stderr) = await repo.Battery(
            new BatteryRun.Options(BatteryMode.Score, null, null, null, null, runId, repo.Profile, null));

        exit.ShouldBe(Program.ExitInfrastructure);
        stdout.ShouldBeEmpty();
        stderr.ShouldContain("RUBRIC §12");
        repo.Renders.ShouldBe(0);
    }

    [Fact]
    public async Task A_score_over_a_run_with_no_export_document_says_which_verb_comes_first()
    {
        using var repo = new SyntheticRepo(signed: true, confidentialMachine: Machine);

        string runId = repo.WriteBatteryRun([("BAT-0001", true, true)]);
        File.Delete(Path.Combine(
            BatteryRunPaths.Root(repo.Store!, runId),
            BatteryDocuments.ExportFileName));

        (int exit, _, string stderr) = await repo.Battery(
            new BatteryRun.Options(BatteryMode.Score, null, null, null, null, runId, repo.Profile, null));

        exit.ShouldBe(Program.ExitInfrastructure);
        stderr.ShouldContain("oracle-runner battery-export --run " + runId);
    }

    [Fact]
    public async Task An_aggregate_composes_counts_and_writes_both_renderings()
    {
        using var repo = new SyntheticRepo(signed: true, confidentialMachine: Machine);

        string runId = repo.WriteBatteryRun(
            [("BAT-0001", true, true), ("BAT-0002", true, false), ("BAT-0003", false, false)]);

        (int scored, _, string scoreError) = await repo.Battery(
            new BatteryRun.Options(BatteryMode.Score, null, null, null, null, runId, repo.Profile, null));
        scored.ShouldBe(Program.ExitPass, scoreError);

        using var reports = new TempDirectory();
        string report = Path.Combine(reports.Path, "synthetic-" + runId + ".json");

        (int exit, string stdout, string stderr) = await repo.Battery(
            new BatteryRun.Options(BatteryMode.Aggregate, null, null, null, null, runId, null, report));

        exit.ShouldBe(Program.ExitPass, stderr);
        File.Exists(report).ShouldBeTrue();
        File.Exists(report + BatteryRun.MarkdownSuffix).ShouldBeTrue();

        string json = File.ReadAllText(report);
        json.ShouldBe(
            File.ReadAllText(Path.Combine(
                BatteryRunPaths.Root(repo.Store!, runId),
                BatteryDocuments.AggregateFileName)));

        // Counts, and no identity of any kind — the shape §1.8 rule 7 fixes.
        json.ShouldNotContain("BAT-");
        json.ShouldNotContain(repo.BatteryPopulation!.Replace('\\', '/'));
        stdout.ShouldContain("1 file opened by Excel");
        stdout.ShouldContain("1 file not opened (HRN021)");
    }

    [Fact]
    public async Task An_export_that_stopped_part_way_may_not_be_aggregated()
    {
        // FS-13 §1.8's aggregate is the one artefact of a battery run that may leave the store, and
        // its whole claim is that the counts are over the sample. A run whose rig died part-way
        // through the queue has no such counts: RE-1278 measured one that scored 1,379 handles while
        // reporting a 1,997-file sample, the missing 618 published as refusals of which 11 were
        // real. Refused here rather than footnoted, because a document of counts has nowhere to put
        // a qualifier a reader of the JSON would see.
        using var repo = new SyntheticRepo(signed: true, confidentialMachine: Machine);

        string runId = repo.WriteBatteryRun([("BAT-0001", true, true), ("BAT-0002", true, false)]);

        (int scored, _, string scoreError) = await repo.Battery(
            new BatteryRun.Options(BatteryMode.Score, null, null, null, null, runId, repo.Profile, null));
        scored.ShouldBe(Program.ExitPass, scoreError);

        // The document the runner would have written had the rig gone at BAT-0002, produced by
        // re-rendering the one this run wrote: everything else about the run is untouched, so the
        // only thing this row can be failing on is the member under test.
        string path = Path.Combine(
            BatteryRunPaths.Root(repo.Store!, runId),
            BatteryDocuments.ExportFileName);

        BatteryExportDocument export = BatteryDocuments
            .ReadExport(File.ReadAllText(path))
            .ShouldNotBeNull();

        File.WriteAllText(
            path,
            BatteryDocuments.Render(export with
            {
                Abandoned = "the rig stopped at BAT-0002 (Excel stopped answering — The RPC server "
                    + "is unavailable. (0x800706BA)) and a fresh Excel stopped the same way",
            }));

        using var reports = new TempDirectory();
        string report = Path.Combine(reports.Path, "synthetic-" + runId + ".json");

        (int exit, _, string stderr) = await repo.Battery(
            new BatteryRun.Options(BatteryMode.Aggregate, null, null, null, null, runId, null, report));

        exit.ShouldBe(Program.ExitInfrastructure);
        stderr.ShouldContain("did not finish its export");
        stderr.ShouldContain("oracle-runner battery-export --run " + runId);

        // Neither rendering, and neither destination: the refusal is ahead of the composition, so
        // there is no partial aggregate under the store for a later reader to find either.
        File.Exists(report).ShouldBeFalse();
        File.Exists(report + BatteryRun.MarkdownSuffix).ShouldBeFalse();
        File.Exists(Path.Combine(
            BatteryRunPaths.Root(repo.Store!, runId),
            BatteryDocuments.AggregateFileName)).ShouldBeFalse();
    }

    [Fact]
    public async Task A_score_over_an_export_that_stopped_scores_only_what_opened()
    {
        // FS-13 §1.8's other half of the refusal above: `--score` is NOT refused for a run that
        // stopped, because every handle it scores has a real PDF and sidecar and the verb makes no
        // claim about the population. What it may not do is score a handle the rig never answered
        // for — and the arrangement makes that bite: BAT-0002's oracle pair is still on disk from
        // the synthetic export, as a PDF from an earlier attempt would be, so only its row's
        // `not-attempted` keeps it out.
        using var repo = new SyntheticRepo(signed: true, confidentialMachine: Machine);

        string runId = repo.WriteBatteryRun([("BAT-0001", true, true), ("BAT-0002", true, true)]);

        string path = Path.Combine(
            BatteryRunPaths.Root(repo.Store!, runId),
            BatteryDocuments.ExportFileName);

        BatteryExportDocument export = BatteryDocuments
            .ReadExport(File.ReadAllText(path))
            .ShouldNotBeNull();

        File.WriteAllText(
            path,
            BatteryDocuments.Render(export with
            {
                Opened = 1,
                Abandoned = "the rig stopped at BAT-0002 (Excel stopped answering — The RPC server "
                    + "is unavailable. (0x800706BA)) and a fresh Excel stopped the same way",
                Handles =
                [
                    export.Handles[0],
                    export.Handles[1] with { Outcome = BatteryExport.NotAttempted },
                ],
            }));

        string stale = Path.Combine(
            BatteryRunPaths.Oracle(BatteryRunPaths.Root(repo.Store!, runId)),
            "BAT-0002" + OracleRecord.PdfSuffix);
        File.Exists(stale).ShouldBeTrue("without the stale pair this row would pass for want of one");

        (int exit, string stdout, string stderr) = await repo.Battery(
            new BatteryRun.Options(BatteryMode.Score, null, null, null, null, runId, repo.Profile, null));

        exit.ShouldBe(Program.ExitPass, stderr);
        stdout.ShouldContain("1 file scored under " + repo.Profile);
        stdout.ShouldContain("of 1 file opened and parse-clean.");
        repo.Renders.ShouldBe(1);
        Directory.Exists(Path.Combine(BatteryRunPaths.Root(repo.Store!, runId), repo.Profile, "BAT-0002"))
            .ShouldBeFalse();
    }

    [Fact]
    public async Task Two_aggregates_of_one_run_write_identical_bytes()
    {
        using var repo = new SyntheticRepo(signed: true, confidentialMachine: Machine);

        string runId = repo.WriteBatteryRun([("BAT-0001", true, true)]);
        (int scored, _, string scoreError) = await repo.Battery(
            new BatteryRun.Options(BatteryMode.Score, null, null, null, null, runId, repo.Profile, null));
        scored.ShouldBe(Program.ExitPass, scoreError);

        string path = Path.Combine(
            BatteryRunPaths.Root(repo.Store!, runId),
            BatteryDocuments.AggregateFileName);

        (int first, string once, _) = await Aggregate(repo, runId);
        byte[] bytes = File.ReadAllBytes(path);

        (int second, string again, _) = await Aggregate(repo, runId);

        first.ShouldBe(Program.ExitPass);
        second.ShouldBe(Program.ExitPass);
        again.ShouldBe(once);
        File.ReadAllBytes(path).ShouldBe(bytes);
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public async Task The_whole_run_is_the_same_under_any_culture(string culture)
    {
        // The eleventh verb surface, answering for itself the way `DeterminismTests` makes each of
        // the first six and `ScoreVerbTests` makes `score`: a verb does not inherit the answer,
        // because each formats numbers of its own. This one formats three kinds — counts in every
        // verdict, a FRACTIONAL percentage in the aggregate and in the markdown beside it, and the
        // four band numbers — and FS-13 §1.8's whole claim about a second reader is a claim about
        // bytes. A percentage written through the current culture reads "100,0 %" on a German box,
        // and a published fidelity-battery record is a committed pair nobody could then diff.
        using var repo = new SyntheticRepo(signed: true, confidentialMachine: Machine);
        using var population = new TempDirectory();
        using var reports = new TempDirectory();

        Populate(population);

        string runId = repo.WriteBatteryRun([("BAT-0001", true, true), ("BAT-0002", true, false)]);
        string report = Path.Combine(reports.Path, "synthetic.json");

        (int exit, string stdout, string stderr) =
            await WithCulture(CultureInfo.InvariantCulture, () => Run(repo, population, runId, report));

        byte[] json = File.ReadAllBytes(report);
        byte[] markdown = File.ReadAllBytes(report + BatteryRun.MarkdownSuffix);
        byte[] ledger = File.ReadAllBytes(Path.Combine(
            BatteryRunPaths.Root(repo.Store!, runId),
            BatteryLedger.FileName));

        (int localisedExit, string localisedStdout, string localisedStderr) = await WithCulture(
            CultureInfo.GetCultureInfo(culture),
            () => Run(repo, population, runId, report));

        localisedExit.ShouldBe(exit);
        localisedStdout.ShouldBe(stdout);
        localisedStderr.ShouldBe(stderr);
        File.ReadAllBytes(report).ShouldBe(json);
        File.ReadAllBytes(report + BatteryRun.MarkdownSuffix).ShouldBe(markdown);
        File.ReadAllBytes(Path.Combine(
                BatteryRunPaths.Root(repo.Store!, runId),
                BatteryLedger.FileName))
            .ShouldBe(ledger);

        // And the fractional number itself, so that two runs which agreed because neither carried a
        // percentage could not satisfy this row. The markdown is where §1.8 renders one for a reader.
        string text = Encoding.UTF8.GetString(markdown);
        text.ShouldContain(".0 %");
        text.ShouldNotContain(",0 %");
    }

    [Fact]
    public async Task A_score_given_a_cancelled_token_measures_nothing_and_writes_nothing()
    {
        // The token is threaded into every handle, and the loop asks before the first one — so an
        // already-cancelled token is a run that renders nothing rather than one that renders the
        // first file and then stops. The three gates ahead of the loop have already passed here,
        // which is what makes this a statement about the loop and not about a refusal.
        //
        // `Program` passes no token today (its own dispatch is synchronous), so this is the
        // library contract rather than a command line anybody can type: a caller that supplies one
        // gets .NET's answer to it, and a handle that was half-scored would leave a `score.json`
        // under the store for `--aggregate` to count.
        using var repo = new SyntheticRepo(signed: true, confidentialMachine: Machine);

        string runId = repo.WriteBatteryRun([("BAT-0001", true, true)]);

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(async () => await repo.Battery(
            new BatteryRun.Options(BatteryMode.Score, null, null, null, null, runId, repo.Profile, null),
            host: null,
            cancelled.Token));

        repo.Renders.ShouldBe(0);
        Directory.Exists(Path.Combine(BatteryRunPaths.Root(repo.Store!, runId), repo.Profile))
            .ShouldBeFalse();
    }

    [Fact]
    public async Task Every_battery_render_is_invoked_under_en_us()
    {
        // FS-13 §1.8 fixes one culture for the whole population because a battery file has no
        // sidecar to read its own from, and names the bias that buys: a file whose numbers Excel
        // formatted under another locale compares two regional shapes and lands at band D. That is
        // a STATED property of the score, so it is asserted against the render the verb actually
        // asked for rather than against the constant that is supposed to reach it.
        using var repo = new SyntheticRepo(signed: true, confidentialMachine: Machine);

        string runId = repo.WriteBatteryRun([("BAT-0001", true, true)]);

        (int exit, _, string stderr) = await repo.Battery(
            new BatteryRun.Options(BatteryMode.Score, null, null, null, null, runId, repo.Profile, null));

        exit.ShouldBe(Program.ExitPass, stderr);
        repo.Renders.ShouldBe(1);

        CandidateRenderOptions render = repo.LastRender.ShouldNotBeNull();
        render.Culture.ShouldBe("en-US");
        render.Culture.ShouldBe(BatteryRun.BatteryCulture);
        render.FontProfileName.ShouldBe(repo.Profile);
    }

    [Fact]
    public async Task An_aggregate_that_would_name_the_machine_is_hrn022_and_is_not_written()
    {
        // The guard's arms are unit-tested against `BatteryLeakGuard` directly; this is the one row
        // that asks whether the verb consults it before the bytes reach the disk. The machine name
        // is the arm that can be driven end to end without inventing a document: `Program` reads
        // `Environment.MachineName` at the entry point and hands it down, and a box named after the
        // dataset it is measuring is a leak this aggregate must refuse rather than publish.
        using var repo = new SyntheticRepo(signed: true, confidentialMachine: Machine);

        string runId = repo.WriteBatteryRun([("BAT-0001", true, true)]);
        (int scored, _, string scoreError) = await repo.Battery(
            new BatteryRun.Options(BatteryMode.Score, null, null, null, null, runId, repo.Profile, null));
        scored.ShouldBe(Program.ExitPass, scoreError);

        string aggregate = Path.Combine(
            BatteryRunPaths.Root(repo.Store!, runId),
            BatteryDocuments.AggregateFileName);

        (int exit, string stdout, string stderr) = await repo.Battery(
            new BatteryRun.Options(BatteryMode.Aggregate, null, null, null, null, runId, null, null),
            new BatteryRun.Host(Dataset, null));

        exit.ShouldBe(Program.ExitGateFailure);
        stdout.ShouldBeEmpty();
        stderr.ShouldContain("HRN022");
        stderr.ShouldContain("the machine name");

        // The refusal is worth nothing if the document it refused is on the disk anyway.
        File.Exists(aggregate).ShouldBeFalse();

        // And the clause never quotes what it found: a diagnostic that printed the leaked value
        // would move the leak from the artefact into the log.
        stderr.ShouldNotContain(Dataset);
    }

    [Fact]
    public async Task A_plan_verdict_that_would_name_the_account_is_hrn022_and_prints_nothing()
    {
        // The verdict goes through the same guard as the aggregate, because a verdict is a thing an
        // operator pastes. The account name is the sixth arm, and the one `Program` reads for this
        // and for nothing else.
        //
        // The ledger and the plan are written before the verdict is composed, and they stay: both
        // live under the registered store, which is where FS-13 §1.8 puts every per-file record it
        // keeps. What the guard stops is the line that would have left it.
        using var repo = new SyntheticRepo(signed: true, confidentialMachine: Machine);
        using var population = new TempDirectory();

        Populate(population);

        (int exit, string stdout, string stderr) = await repo.Battery(
            new BatteryRun.Options(BatteryMode.Plan, population.Path, Dataset, 3, "1", null, null, null),
            new BatteryRun.Host(null, Dataset));

        exit.ShouldBe(Program.ExitGateFailure);
        stdout.ShouldBeEmpty();
        stderr.ShouldContain("HRN022");
        stderr.ShouldContain("the account name");
        stderr.ShouldNotContain(Dataset);
    }

    /// <summary>The dataset name every row here reports a synthetic population under.</summary>
    private const string Dataset = "synthetic";

    /// <summary>
    /// One whole battery run over this repository: a plan, a score and an aggregate with a report.
    /// </summary>
    /// <remarks>
    /// The plan walks its own temporary population and mints its own run id; the score and the
    /// aggregate act on the run <c>WriteBatteryRun</c> laid down, which is the one that has an
    /// export document. Two run ids in one repository is what the store's layout is for, and it is
    /// what lets one call exercise all three modes' number formatting.
    /// </remarks>
    private static async Task<(int Exit, string Stdout, string Stderr)> Run(
        SyntheticRepo repo,
        TempDirectory population,
        string runId,
        string report)
    {
        (int planned, string planOut, string planError) = await Plan(repo, population, 3, "1");
        planned.ShouldBe(Program.ExitPass, planError);

        (int scored, string scoreOut, string scoreError) = await repo.Battery(
            new BatteryRun.Options(BatteryMode.Score, null, null, null, null, runId, repo.Profile, null));
        scored.ShouldBe(Program.ExitPass, scoreError);

        (int exit, string stdout, string stderr) = await repo.Battery(
            new BatteryRun.Options(BatteryMode.Aggregate, null, null, null, null, runId, null, report));

        return (exit, planOut + scoreOut + stdout, planError + scoreError + stderr);
    }

    /// <summary>Runs <paramref name="body"/> under <paramref name="culture"/>.</summary>
    /// <remarks>
    /// <see cref="CultureInfo.CurrentCulture"/> flows with the execution context, so it survives the
    /// awaits inside the run and leaves a concurrently running collection alone. The self-check is
    /// <c>ScoreVerbTests</c>' and is what keeps this row from going quietly vacuous if this project
    /// ever moves back to globalization-invariant mode: a culture that formats numbers exactly as
    /// the invariant one does can prove nothing about a percentage.
    /// </remarks>
    private static async Task<(int Exit, string Stdout, string Stderr)> WithCulture(
        CultureInfo culture,
        Func<Task<(int Exit, string Stdout, string Stderr)>> body)
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = culture;

            if (!ReferenceEquals(culture, CultureInfo.InvariantCulture))
            {
                1.5.ToString(CultureInfo.CurrentCulture).ShouldNotBe(
                    "1.5",
                    "the culture this row runs under formats numbers exactly as the invariant one "
                        + "does, so it can prove nothing about a percentage.");
            }

            return await body();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    private static async Task<(int Exit, string Stdout, string Stderr)> Aggregate(
        SyntheticRepo repo,
        string runId) =>
        await repo.Battery(
            new BatteryRun.Options(BatteryMode.Aggregate, null, null, null, null, runId, null, null));

    private static async Task<(int Exit, string Stdout, string Stderr)> Plan(
        SyntheticRepo repo,
        TempDirectory population,
        int sample,
        string seed) =>
        await repo.Battery(
            new BatteryRun.Options(
                BatteryMode.Plan,
                population.Path,
                "synthetic",
                sample,
                seed,
                null,
                null,
                null));

    /// <summary>The one run directory a plan over this repository's store minted.</summary>
    private static string RunId(SyntheticRepo repo) =>
        Directory.EnumerateDirectories(repo.Store!.Battery)
            .Select(Path.GetFileName)
            .OfType<string>()
            .Order(StringComparer.Ordinal)
            .ShouldHaveSingleItem();

    /// <summary>
    /// Six files: three macro-free packages, one macro-enabled, one OLE2 container and one that is
    /// neither. Enough for every class the verdict prints to be a number a reader can check.
    /// </summary>
    private static void Populate(TempDirectory population)
    {
        for (int index = 1; index <= 3; index++)
        {
            Workbook(population, "book-" + index.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        Workbook(population, "macro", macros: true);
        File.WriteAllBytes(
            Path.Combine(population.Path, "legacy"),
            [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 0x00, 0x00]);
        File.WriteAllBytes(Path.Combine(population.Path, "noise"), [0x7F, 0x45, 0x4C, 0x46, 0x02, 0x01, 0x01, 0x00]);
    }

    /// <summary>
    /// A minimal spreadsheet package: the parts FS-01 §1.1's identity rule and the guarded screen
    /// need, and nothing else.
    /// </summary>
    /// <param name="population">Where it goes.</param>
    /// <param name="name">Its file name, with no extension — as the population's files have none.</param>
    /// <param name="macros">Whether to add the macro project that excludes it (§1.8 rule 1).</param>
    /// <param name="wellFormed">
    /// Whether <c>xl/workbook.xml</c> is well-formed. False is FS-13 OPEN-13's arm of the screen: a
    /// sound container the guarded parse refuses, which the sniff has no way to see.
    /// </param>
    private static void Workbook(
        TempDirectory population,
        string name,
        bool macros = false,
        bool wellFormed = true)
    {
        using var stream = new FileStream(Path.Combine(population.Path, name), FileMode.Create);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create);

        Part(
            archive,
            "[Content_Types].xml",
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?>"
                + "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">"
                + "<Default Extension=\"xml\" ContentType=\"application/xml\"/></Types>");
        Part(
            archive,
            "_rels/.rels",
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?>"
                + "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
                + "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/"
                + "2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
        Part(
            archive,
            "xl/workbook.xml",
            wellFormed
                ? "<?xml version=\"1.0\" encoding=\"UTF-8\"?><workbook><sheets/></workbook>"
                : "<?xml version=\"1.0\" encoding=\"UTF-8\"?><workbook><sheets>");

        if (macros)
        {
            Part(archive, "xl/vbaProject.bin", "not a macro project, and nothing reads it");
        }
    }

    private static void Part(ZipArchive archive, string name, string text)
    {
        using Stream writer = archive.CreateEntry(name).Open();
        writer.Write(Encoding.UTF8.GetBytes(text));
    }
}
