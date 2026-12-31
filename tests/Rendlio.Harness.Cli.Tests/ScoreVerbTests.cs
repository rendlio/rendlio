using System.Text.Json;
using static Rendlio.Harness.Cli.Tests.ScoreVerbCorpus;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// FS-13 §7's <c>harness score</c>: the rubric-signature gate in front of it, and steps 1–6 behind
/// it.
/// </summary>
/// <remarks>
/// <para><strong>Nothing here scores a corpus file.</strong> Two of the gates in front of that were
/// cleared on 2026-11-27: RUBRIC §12 was signed (RE-1144) and the oracle build was pinned at the
/// rig's commissioning (RE-1143). What refuses the committed configuration today is the gate behind
/// both, FS-13 §2.5's font-profile lock, and the rows that used to assert the signature now assert
/// that one and assert that the signature is gone. That is the same fact the old rows carried and
/// not a weaker one: what they were really pinning is that a corpus run gets no further than a gate,
/// and which gate it is has moved without the rows' subject changing. The ordering the
/// signature gate is built for — signature ahead of oracle pin — survives on a synthetic repository
/// where both are missing at once, because that is the only place it is still observable.</para>
/// <para><strong>The committed-config rows run where no profile is materialised.</strong> Both locks are
/// recorded, <c>ms-fonts</c> since 2026-12-30, so what stops a run is that the fonts themselves are not
/// there (<c>FNT001</c>), and <c>fonts/</c> is git-ignored: on a machine that has bound or fetched a
/// profile the same run goes on. <see cref="TestCorpus.CheckoutWithoutFonts"/> is the committed files
/// without that folder, and there the answer is the same on every machine.</para>
/// <para>The pass-through rows run against a
/// <em>synthetic repository</em> built in a temp directory: a two-PDF pair copied out of
/// <c>spec/fixtures/HARNESS/</c>, an attestation that is true of nothing outside that directory,
/// and a font profile of one fabricated file. No corpus workbook, no Excel oracle, no artefact that
/// outlives the test. What is under test is the wiring — that the verb really runs steps 1–6 and
/// really writes a <c>score.json</c> — and there is no other way to see it while no corpus file may
/// be scored.</para>
/// <para><strong>The verb is driven through <see cref="ScoreRun.ExecuteAsync"/> where the assertion
/// is about ordering</strong>, because a counting adapter is the only way to say "the engine was
/// never started" rather than "no output appeared".</para>
/// </remarks>
public sealed class ScoreVerbTests
{
    [Fact]
    public void The_committed_config_clears_the_signature_gate_and_the_pin_and_stops_at_the_profile_lock()
    {
        using var corpus = new TestCorpus();
        corpus.WriteValidPublicEntry(Id);

        ToolRun run = TestCorpus.Run(
            "score",
            "--profile",
            CommittedProfile,
            "--corpus",
            corpus.Root,
            "--repo-root",
            corpus.CheckoutWithoutFonts());

        // 2, not 1: FS-13 §4.2's gate failure means the corpus said no, and it was never asked.
        // Still 2 after the signature and after the pin, because the reason moved rather than lifted.
        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stdout.ShouldBeEmpty("a run that judged nothing must not write a verdict");

        // Both cleared gates are asserted as ABSENCES, because that is what changed about them and
        // a row that only asserted the new message would still pass if an old refusal came back
        // alongside it. The signature (RE-1144) …
        run.Stderr.ShouldNotContain("rubric.signedDate", Case.Sensitive);
        run.Stderr.ShouldNotContain("RUBRIC §12", Case.Sensitive);

        // … and the oracle pin behind it, set at the rig's commissioning (RE-1143). This row
        // asserted that refusal for one day; it is the second gate in a row to be cleared without
        // the row's actual subject — that a corpus run gets no further than a gate — changing.
        run.Stderr.ShouldNotContain("pins no oracle build", Case.Sensitive);

        // What answers today is the gate behind both: FS-13 §2.5's font profile. The committed lock
        // of `ms-fonts` records its fonts; the fonts are Microsoft's and are in no clone, so until
        // they are bound nothing may be scored under it.
        run.Stderr.ShouldContain("FNT001");
        run.Stderr.ShouldContain(CommittedProfile);
    }

    [Fact]
    public async Task The_refusal_happens_before_the_engine_is_asked_for_anything()
    {
        // The whole point of the gate. A refusal that arrived after the candidate had been rendered
        // into runs/ would be a refusal to publish, and M1-WORK-PLAN §1.2 forbids producing the
        // result at all.
        using var corpus = new TestCorpus();
        corpus.WriteValidPublicEntry(Id);

        var adapter = new CountingAdapter();
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        string checkout = corpus.CheckoutWithoutFonts();
        ScoreRun.Outcome outcome = await ScoreRun.ExecuteAsync(
            checkout,
            Committed,
            TierRoots.PublicOnly(checkout, Committed, corpus.Root, "temp-corpus"),
            IsolationPolicy.Public,
            new ScoreRun.Options(CommittedProfile, null),
            stdout,
            stderr,
            _ => adapter);

        outcome.ExitCode.ShouldBe(Program.ExitInfrastructure);
        outcome.Scored.ShouldBeEmpty("a run that judged nothing has no band for a gate to compare");
        adapter.Renders.ShouldBe(0, "the engine must not run for a corpus file the gate refused");
        stdout.ToString().ShouldBeEmpty();

        // Which gate stops it has moved twice — the signature until RE-1144, the oracle pin until
        // RE-1143, FS-13 §2.5's font profile now. What this row is about is unchanged by any of
        // that, because all three sit ahead of the first render and the assertion that matters is
        // the counting adapter above.
        stderr.ToString().ShouldContain("FNT001");
        stderr.ToString().ShouldNotContain("rubric.signedDate", Case.Sensitive);
    }

    [Fact]
    public async Task The_signature_gate_answers_ahead_of_the_oracle_pin_when_both_are_missing()
    {
        // The ordering FS-13 §3.1 insists on, and the one row that can still see it. Until RE-1144
        // the committed configuration was unsigned AND unpinned, so every run over it demonstrated
        // this for free; now that it is signed, the two gates can only be made to disagree here.
        //
        // It is not a preference about messages. An operator who reads "pins no oracle build" goes
        // and registers a rig, and on the day they finish, a repository whose RUBRIC §12 nobody had
        // signed would start scoring — the signature gate passed silently, because it was never the
        // thing that spoke. So when both are missing, the signature is what is named.
        using var repo = new SyntheticRepo(signed: false, pinned: false);
        repo.WriteEntry(Id, IdenticalPair);

        (int exit, string stdout, string stderr) = await repo.Score();

        exit.ShouldBe(Program.ExitInfrastructure);
        stdout.ShouldBeEmpty();
        stderr.ShouldContain("RUBRIC §12");
        stderr.ShouldContain("rubric.signedDate");
        stderr.ShouldNotContain("pins no oracle build", Case.Sensitive);
        repo.Renders.ShouldBe(0);
        Directory.Exists(Path.Combine(repo.Root, "runs")).ShouldBeFalse();
    }

    [Fact]
    public void An_id_no_entry_carries_is_an_infrastructure_error()
    {
        using var corpus = new TestCorpus();
        corpus.WriteValidPublicEntry(Id);

        ToolRun run = TestCorpus.Run(
            "score",
            "--profile",
            Profile,
            "--ids",
            "PUB-9999",
            "--corpus",
            corpus.Root,
            "--repo-root",
            TestCorpus.RepoRoot);

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stderr.ShouldContain("no corpus entry is called PUB-9999");
    }

    [Fact]
    public void An_empty_tree_is_an_infrastructure_error_rather_than_a_clean_run()
    {
        using var corpus = new TestCorpus();

        ToolRun run = TestCorpus.Run(
            "score", "--profile", Profile, "--corpus", corpus.Root, "--repo-root", TestCorpus.RepoRoot);

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stderr.ShouldContain("there is nothing to score");
    }

    [Fact]
    public async Task An_attested_run_scores_steps_1_to_6_and_writes_the_document()
    {
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Id, IdenticalPair);

        (int exit, string stdout, string stderr) = await repo.Score();

        exit.ShouldBe(Program.ExitPass, stderr);
        stdout.ShouldContain(Id + " band A");

        // FS-13 §1.2's run layout: runs/<engineVersion>/<profile>/<id>/.
        string document = repo.Read(Id, ScoreDocument.FileName);

        using var parsed = JsonDocument.Parse(document);
        JsonElement root = parsed.RootElement;

        root.GetProperty("corpusId").GetString().ShouldBe(Id);
        root.GetProperty("fontProfile").GetString().ShouldBe(Profile);
        root.GetProperty("rubricVersion").GetString().ShouldBe(repo.RubricVersion);
        root.GetProperty("engine").GetProperty("name").GetString().ShouldBe(SyntheticRepo.EngineName);
        root.GetProperty("engine").GetProperty("version").GetString().ShouldBe(
            SyntheticRepo.EngineVersion,
            "the engine under test records the version the render reported, not a pin — FS-13 §6 "
                + "rule 3's pinned-version rule is the competitor side of that branch");
        root.GetProperty("oracle").GetProperty("excelBuild").GetString().ShouldBe(SyntheticRepo.Build);
        root.GetProperty("oracle").GetProperty("channel").GetString().ShouldBe(SyntheticRepo.Channel);
        root.GetProperty("pages").GetProperty("oracle").GetInt32().ShouldBe(1);
        root.GetProperty("findings").GetArrayLength().ShouldBe(0);
        root.GetProperty("verdict").GetProperty("band").GetString().ShouldBe("A");

        // HRN010 passes over the bytes that were written, which is what the verb itself checked.
        ScoreSchema.Validate(document, Id).ShouldBeNull();

        // The candidate the engine produced is beside it, and step 5a's two extractions are stored,
        // so a finding is reproducible "from the stored rasters and text extractions" (RUBRIC §1.3).
        File.Exists(repo.RunFile(Id, "candidate.pdf")).ShouldBeTrue();
        File.Exists(repo.ExtractionFile(Id, TextExtractionStore.OracleFileName)).ShouldBeTrue();
        File.Exists(repo.ExtractionFile(Id, TextExtractionStore.CandidateFileName)).ShouldBeTrue();

        // Step 4's third region source reads the entry's own workbook. These bytes are a string,
        // not a package, so the workbook half refuses and names the file — and that is an HRN013
        // rather than an empty region list.
        stderr.ShouldContain("HRN013");
        stderr.ShouldContain(RegionSources.WorkbookProbesName);
        stderr.ShouldContain(CorpusScanner.WorkbookFileName);

        // What it must not say. `RegionSources.WorkbookProbes()` — the no-argument factory this verb
        // used until RE-1077 — reports "this run has no workbook to probe", which its own remarks
        // call false of a run that has one, and every score run reaches step 4 past a
        // `workbook.Path is null` return. A regression to it would leave the operator reading a true
        // code with a false reason, which no other assertion here can see.
        stderr.ShouldNotContain("no workbook to probe");

        // Nothing to adjudicate: no chart frame and no CF range was probed, so FS-13 OPEN-4's review
        // report is absent rather than empty. Its contents are held in RubricClassifierTests.
        File.Exists(repo.RunFile(Id, ChartCfAdjudication.FileName)).ShouldBeFalse();
    }

    [Fact]
    public async Task A_scoring_run_makes_step_3s_per_sheet_comparison_from_the_sidecar_it_read()
    {
        // FS-13 §7's `pagecount` amendment declines a `run --smoke` leg of its own on the ground
        // that the measurement is step 3's and the smoke gate's SCORING legs already make it. That
        // sentence rests on one argument position — ScoreRun handing the sidecar's `sheetPages` to
        // the pipeline request — and nothing asserted it: every row that sets SheetPagesOf drives
        // `pagecount`, so a run that dropped it would leave `harness score` making no per-sheet
        // comparison at all while `harness pagecount` made one, and the whole cheap gate would be
        // reachable only from the verb the CI job does not call.
        using var repo = new SyntheticRepo(signed: true);
        repo.SheetPagesOf[Id] =
        [
            new OracleSheetPages("Summary", true, 2),
            new OracleSheetPages("Detail", true, 4),
        ];
        repo.WriteEntry(Id, IdenticalPair);
        repo.ReportOf[Id] = CompatReportFacts.Empty with
        {
            Sheets =
            [
                new ReportedSheet("Summary", 0, true, 3),
                new ReportedSheet("Detail", 1, true, 3),
            ],
        };

        (int exit, string stdout, string stderr) = await repo.Score();

        // Exit 0, like every other scoring run: a band is a MEASUREMENT and `score` fails only on
        // an error-severity diagnostic — FS-13 §4.2's gate is `run`, which compares the band this
        // document carries. So the band below is the assertion, and the exit code is here to say
        // that nothing went wrong on the way to it.
        exit.ShouldBe(Program.ExitPass, stderr);
        stdout.ShouldContain(Id + " band D");

        string document = repo.Read(Id, ScoreDocument.FileName);
        using var parsed = JsonDocument.Parse(document);
        JsonElement root = parsed.RootElement;

        // The pair is identical, so the two rasters agree at one page each and the document-level
        // half of step 3 says nothing. Everything below is the per-sheet half alone — which is the
        // arrangement the amendment exists for and the one a document total cannot report.
        root.GetProperty("pages").GetProperty("oracle").GetInt32().ShouldBe(1);
        root.GetProperty("pages").GetProperty("candidate").GetInt32().ShouldBe(1);

        string[] codes =
        [
            .. root.GetProperty("findings").EnumerateArray()
                .Select(finding => finding.GetProperty("code").GetString()!),
        ];

        codes.ShouldBe([FindingCodes.SheetPageCount, FindingCodes.SheetPageCount], ignoreOrder: false);
        root.GetProperty("verdict").GetProperty("band").GetString().ShouldBe("D");

        // Step 4 never ran, so ssimPerPage is empty — and the written bytes still have to pass
        // HRN010. This is the end-to-end shape of ScoreDocument's `stopped` predicate: without its
        // second disjunct every `harness score`, and so every `run --smoke`, would refuse its own
        // output on exactly the files this amendment exists to report.
        root.GetProperty("ssimPerPage").GetArrayLength().ShouldBe(0);
        ScoreSchema.Validate(document, Id).ShouldBeNull();
        stderr.ShouldNotContain("HRN010");
    }

    [Fact]
    public async Task An_attested_run_over_a_real_package_probes_it_and_records_no_hrn013()
    {
        // FS-13 §3 step 4 as a workbook-backed run stands since RE-1086: both halves answer. The
        // entry's workbook is a committed package holding three `conditionalFormatting/@sqref`
        // rectangles, so the workbook half finds ranges, the geometry half is asked, and FS-01
        // §3.1's report-free intake plus FS-03 §13.1's probe place them on pages.
        //
        // The row above is the control and must stay one: it writes the same entry with bytes that
        // are NOT a package, and asserts the HRN013. A run that had lost the geometry half would
        // pass there and fail here, which is the whole point of keeping both.
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Id, IdenticalPair, workbookFrom: CfWorkbook);

        (int exit, string stdout, string stderr) = await repo.Score();

        exit.ShouldBe(Program.ExitPass, stderr);
        stdout.ShouldContain(Id + " band A");

        // The claim, stated the way FS-13 §3 step 4 states it.
        stderr.ShouldNotContain("HRN013");

        // And a control on the control: the workbook half really did read this package, so the
        // silence above is two halves answering rather than a source that never ran. `Collect` asks
        // the geometry once per sheet the probe set names, so a set with no ranges would also be
        // silent — which is why the assertion is on the reader rather than on the stderr.
        WorkbookProbeOutcome probed = new WorkbookProbeReader(
            Path.Combine(repo.CorpusRoot, "public", Id, CorpusScanner.WorkbookFileName)).Read();

        probed.Available.ShouldBeTrue(probed.UnavailableReason);
        probed.Set.ShouldNotBeNull().CfRanges.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task An_attested_run_over_a_differing_pair_scores_the_band_its_findings_give_it()
    {
        // The other end of the range, so the pass-through row above cannot be satisfied by a verb
        // that emits band A whatever it measured.
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Id, NumberTypoPair);

        (int exit, string stdout, string stderr) = await repo.Score();

        exit.ShouldBe(Program.ExitPass, stderr);
        stdout.ShouldContain(Id + " band D");

        using var parsed = JsonDocument.Parse(repo.Read(Id, ScoreDocument.FileName));
        JsonElement findings = parsed.RootElement.GetProperty("findings");

        findings.GetArrayLength().ShouldBeGreaterThan(0);
        findings.EnumerateArray()
            .Select(finding => finding.GetProperty("code").GetString())
            .ShouldContain(FindingCodes.TextNum);
    }

    [Fact]
    public async Task An_unattested_synthetic_run_refuses_and_writes_no_document()
    {
        // The same synthetic repository with the attestation removed: same corpus, same oracle, same
        // adapter — and no score.json, no candidate render, no run directory at all.
        using var repo = new SyntheticRepo(signed: false);
        repo.WriteEntry(Id, IdenticalPair);

        (int exit, string stdout, string stderr) = await repo.Score();

        exit.ShouldBe(Program.ExitInfrastructure);
        stdout.ShouldBeEmpty();
        stderr.ShouldContain("RUBRIC §12");
        repo.Renders.ShouldBe(0);
        Directory.Exists(Path.Combine(repo.Root, "runs")).ShouldBeFalse();
    }

    [Fact]
    public async Task An_attestation_for_a_version_the_document_does_not_state_is_refused()
    {
        using var repo = new SyntheticRepo(signed: true, attestedVersion: "9.9.9");
        repo.WriteEntry(Id, IdenticalPair);

        (int exit, _, string stderr) = await repo.Score();

        exit.ShouldBe(Program.ExitInfrastructure);
        stderr.ShouldContain("9.9.9");
        stderr.ShouldContain(repo.RubricVersion);
    }

    [Fact]
    public async Task An_unpinned_oracle_build_is_an_infrastructure_error()
    {
        using var repo = new SyntheticRepo(signed: true, pinned: false);
        repo.WriteEntry(Id, IdenticalPair);

        (int exit, _, string stderr) = await repo.Score();

        exit.ShouldBe(Program.ExitInfrastructure);
        stderr.ShouldContain("pins no oracle build");
    }

    [Fact]
    public async Task An_entry_with_no_oracle_is_queued_rather_than_scored()
    {
        // HRN002 is warn: an oracle nobody has exported yet is a backlog item, not a fidelity
        // result. Nothing was judged, so the run is an infrastructure error rather than a pass.
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Id, IdenticalPair, oracle: false);

        (int exit, _, string stderr) = await repo.Score();

        exit.ShouldBe(Program.ExitInfrastructure);
        stderr.ShouldContain("HRN002");
        stderr.ShouldContain("nothing was scored");
    }

    /// <summary>The committed configuration, as this repository's own reader loads it. What it
    /// attests has moved twice and is the class remarks' subject, so it is not restated here.</summary>
    private static HarnessConfig Committed
    {
        get
        {
            HarnessConfigReader.Result loaded = HarnessConfigReader.Load(TestCorpus.RepoRoot);
            loaded.Findings.ShouldBeEmpty();
            return loaded.Config.ShouldNotBeNull();
        }
    }

    /// <summary>An adapter that counts what it was asked to render and renders nothing.</summary>
    private sealed class CountingAdapter : ICandidateAdapter
    {
        internal int Renders { get; private set; }

        public string Name => "counting";

        public string Version => "0.0.0";

        public string CacheIdentity => "counting";

        public Task<AdapterResult> ConvertAsync(string xlsxPath, string pdfOutPath, CancellationToken ct)
        {
            Renders++;
            throw new InvalidOperationException(
                "This adapter exists to prove it is never called on a refused run.");
        }
    }
}
