using System.Globalization;
using System.Text.Json;
using Rendlio.Tools.FontProfiles;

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
/// and which gate it is has moved twice without the rows' subject changing. The ordering the
/// signature gate is built for — signature ahead of oracle pin — survives on a synthetic repository
/// where both are missing at once, because that is the only place it is still observable.</para>
/// <para><strong>The committed-config rows ask for <c>ms-fonts</c>, and that choice is load-bearing.</strong>
/// Its refusal is a committed fact — <c>spec/font-profiles/ms-fonts/fonts.lock.json</c> records
/// <c>"state": "unregistered"</c> and an empty <c>fonts</c> array, so the answer is the same on every
/// machine. <c>ofl-only</c>'s is not: its lock is recorded, and whether the run then stops at
/// <c>FNT001</c> depends on whether that box has fetched the git-ignored ~51 MB under
/// <c>fonts/ofl-only</c> (ADR-014). A row keyed on the second would pass here and fail on a
/// developer's box that had run <c>fetch.ps1</c>.</para>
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
    private const string Profile = SyntheticRepo.DefaultProfile;

    /// <summary>
    /// The profile the rows driven against the <em>committed</em> configuration ask for.
    /// </summary>
    /// <remarks>
    /// <c>ms-fonts</c> rather than <see cref="Profile"/>, because its FS-13 §2.5 refusal is a
    /// committed fact and <c>ofl-only</c>'s is not — the class remarks give the reasoning. It is
    /// also the profile the release threshold is read on (RUBRIC §12, Profile binding).
    /// </remarks>
    private const string CommittedProfile = FontProfile.MsFonts;

    private const string Id = "PUB-0001";

    /// <summary>The release the synthetic repository pins — RUBRIC §8's release under test.</summary>
    private const string Release = SyntheticRepo.Release;

    /// <summary>
    /// A registered feature whose milestone is beyond <see cref="Release"/>, so a file tagged with
    /// it carries an obligation under RUBRIC §8.
    /// </summary>
    /// <remarks>
    /// Named rather than derived, and held against the committed registry by
    /// <see cref="The_stretch_tag_these_rows_use_is_still_beyond_the_release_under_test"/> — a row
    /// that picked its own tag out of the registry would re-derive the rule it is testing.
    /// </remarks>
    private const string StretchTag = "F-CHT-area";

    /// <summary>
    /// A tag no registry entry declares, and so one with no milestone at all — FS-13 §1.3 rule 3's
    /// subject, and the input RUBRIC §8 cannot do without.
    /// </summary>
    /// <remarks>
    /// <c>BOGUS</c> is not one of the areas <c>RegistryAreas.FeatureIdReference()</c> alternates
    /// over, so this literal is invisible to REG001's reference scan and needs no
    /// <c>registry:ignore</c> line — which <c>docs/FEATURE-REGISTRY-TOOLING.md</c> §6.4 tells
    /// reviewers to read as a red flag in a <c>.cs</c> file anyway. Same literal, same reason, as
    /// <see cref="ConfidentialIsolationTests"/>' use of it against <c>coverage</c>.
    /// </remarks>
    private const string BogusTag = "F-BOGUS-nope";

    /// <summary>
    /// A registered feature whose milestone is <c>OUT</c> — the other half of RUBRIC §8's selector,
    /// and the one no release can ever commit to.
    /// </summary>
    /// <remarks>
    /// <c>HonestFlagging.Beyond</c> adds <c>OUT</c> by name rather than by position, and
    /// <c>HonestFlaggingTests</c> proves that against a synthetic vocabulary;
    /// <see cref="MixedHonestyCorpus"/> is what drives it through the committed
    /// <c>spec/features.yaml</c>, where the token has to be read off a real registry entry.
    /// </remarks>
    private const string OutTag = "F-PARSE-macros";

    /// <summary>The two further corpus ids the multi-file rows write, ordinally after <see cref="Id"/>.</summary>
    private const string SecondId = "PUB-0002";

    /// <inheritdoc cref="SecondId"/>
    private const string ThirdId = "PUB-0003";

    /// <summary>A family a report lists as missing without declaring what it used instead.</summary>
    private const string MissingFamily = "Aptos Narrow";

    // The two committed pairs this suite borrows two PDFs from are named on SyntheticRepo, which
    // copies them: this project compiles three of tests/Rendlio.Harness's files in and takes no
    // ProjectReference to it (see the csproj), so HarnessPairs is not reachable and the names are
    // spelled once here instead. HarnessFixtureManifestTests holds the tree against FS-13
    // §Fixtures, so a renamed row reddens there.
    private const string IdenticalPair = SyntheticRepo.IdenticalPair;
    private const string NumberTypoPair = SyntheticRepo.NumberTypoPair;

    /// <summary>
    /// A committed package with three `conditionalFormatting/@sqref` rectangles on one sheet — the
    /// workbook FS-13 §3 step 4 has something to probe on.
    /// </summary>
    private const string CfWorkbook = "spec/fixtures/CF/dup-unique/input.xlsx";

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
            TestCorpus.RepoRoot);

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

        // What answers today is the gate behind both: FS-13 §2.5's font-profile lock. `ms-fonts` is
        // unregistered — its committed lock records no font, because `font-profiles record` refused
        // on a rig with no Aptos — so nothing may be scored under it.
        run.Stderr.ShouldContain("FNT003");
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

        ScoreRun.Outcome outcome = await ScoreRun.ExecuteAsync(
            TestCorpus.RepoRoot,
            Committed,
            TierRoots.PublicOnly(TestCorpus.RepoRoot, Committed, corpus.Root, "temp-corpus"),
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
        // RE-1143, FS-13 §2.5's profile lock now. What this row is about is unchanged by any of
        // that, because all three sit ahead of the first render and the assertion that matters is
        // the counting adapter above.
        stderr.ToString().ShouldContain("FNT003");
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

    [Fact]
    public void The_stretch_tag_these_rows_use_is_still_beyond_the_release_under_test()
    {
        // The control for the rows below. A registry move that brought F-CHT-area into M1 would
        // leave every one of them asserting RUBRIC §8 over a file with no obligation — which
        // passes, silently, for the wrong reason.
        HonestFlaggingPolicy.Result loaded = HonestFlaggingPolicy.Load(TestCorpus.RepoRoot, Release);
        loaded.Findings.ShouldBeEmpty();

        HonestFlaggingPolicy policy = loaded.Policy.ShouldNotBeNull();
        string milestone = policy.MilestoneOf[StretchTag];

        policy.Beyond.ShouldContain(
            milestone,
            $"{StretchTag} is milestone {milestone}, which {Release} now commits to. Pick a tag "
                + "whose milestone is still beyond the release under test, or the rows below test "
                + "nothing.");
    }

    [Fact]
    public async Task A_stretch_tagged_file_whose_report_flags_it_passes_and_is_counted()
    {
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Id, IdenticalPair, oracle: true, features: [StretchTag]);
        repo.Report = new CompatReportFacts(
            [new ReportedFeature(StretchTag, FeatureStatuses.Unsupported, 1)],
            [],
            []);

        (int exit, string stdout, string stderr) = await repo.Score();

        exit.ShouldBe(Program.ExitPass, stderr);
        stderr.ShouldNotContain("HRN012");
        stdout.ShouldContain(Id + " band A, §8 pass");
        stdout.ShouldContain("honest flagging (RUBRIC §8, beyond " + Release + "): 1 of 1 file pass — 100.0 %");
    }

    [Fact]
    public async Task A_stretch_tagged_file_whose_report_hides_it_is_hrn012_and_exit_1()
    {
        // G1's second criterion, end to end: the file renders perfectly — the identical pair scores
        // band A — and the run still fails, because the report did not say the engine cannot draw
        // what the file contains.
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Id, IdenticalPair, oracle: true, features: [StretchTag]);
        repo.Report = CompatReportFacts.Empty;

        (int exit, string stdout, string stderr) = await repo.Score();

        exit.ShouldBe(Program.ExitGateFailure, stderr);
        // The visual score is irrelevant to RUBRIC §8: the pair is byte-identical, so the file is
        // band A and the run fails anyway.
        stdout.ShouldContain(Id + " band A, §8 fail");
        stderr.ShouldContain(
            "HRN012: Honest-flagging failure: " + StretchTag + " not reported in compat report of " + Id);
        stdout.ShouldContain("honest flagging (RUBRIC §8, beyond " + Release + "): 0 of 1 file pass — 0.0 %");
        stdout.ShouldContain("  " + Id + " fails: " + StretchTag);
    }

    [Fact]
    public async Task A_stretch_tagged_file_reported_as_rendered_is_hrn012()
    {
        // The sneaky case: the id is in the report, so a check that only asked "is it mentioned"
        // would pass it — while the entry claims the engine drew faithfully something the release
        // under test does not implement.
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Id, IdenticalPair, oracle: true, features: [StretchTag]);
        repo.Report = new CompatReportFacts(
            [new ReportedFeature(StretchTag, FeatureStatuses.Rendered, 3)],
            [],
            []);

        (int exit, _, string stderr) = await repo.Score();

        exit.ShouldBe(Program.ExitGateFailure, stderr);
        stderr.ShouldContain("HRN012: Honest-flagging failure: " + StretchTag);
        stderr.ShouldContain("status '" + FeatureStatuses.Rendered + "' count 3");
    }

    [Fact]
    public async Task An_undeclared_substitution_under_ofl_only_is_hrn012_on_a_file_with_no_stretch_tag()
    {
        // RUBRIC §8's ofl-only clause is stated without reference to O(f), so it is tested on this
        // file too — whose only tag is an M1 one. The aggregate still counts the population §8's
        // corpus-level sentence names, which is none of them, so the two numbers say different
        // things and the run fails on the one that is a failure.
        Profile.ShouldBe(HonestFlagging.SubstitutionProfile);

        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Id, IdenticalPair);
        repo.Report = new CompatReportFacts([], [], ["Aptos Narrow"]);

        (int exit, string stdout, string stderr) = await repo.Score();

        exit.ShouldBe(Program.ExitGateFailure, stderr);
        stderr.ShouldContain(
            "HRN012: Honest-flagging failure: fonts.substitutions[requested=Aptos Narrow] not "
                + "reported in compat report of " + Id);
        stdout.ShouldContain("no scored file carries a tag beyond " + Release);
        stdout.ShouldContain("  " + Id + " fails: fonts.substitutions[requested=Aptos Narrow]");
    }

    [Fact]
    public async Task A_stretch_tagged_file_whose_run_wrote_no_report_is_recorded_rather_than_judged()
    {
        // RUBRIC §8's subject is "the compat report produced for f". There is none, so there is
        // nothing to fail — and nothing to count, either: a denominator that quietly shrank would
        // report a percentage over a population nobody measured.
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Id, IdenticalPair, oracle: true, features: [StretchTag]);
        repo.Report = null;

        (int exit, string stdout, string stderr) = await repo.Score();

        exit.ShouldBe(Program.ExitPass, stderr);
        stderr.ShouldNotContain("HRN012");
        stderr.ShouldContain(Id + " was not tested against RUBRIC §8");
        stdout.ShouldContain(Id + " band A, §8 not tested");
        stdout.ShouldContain("no scored file carries a tag beyond " + Release);
        stdout.ShouldContain("  " + Id + " not tested: the run produced no compat report");
    }

    [Fact]
    public async Task A_tag_no_registry_entry_declares_stops_the_run_rather_than_shrinking_the_obligation()
    {
        // FS-13 §3.1's amendment, end to end. The tag has no milestone, so it can be neither inside
        // O(f) nor outside it — and a run that passed over it would let one typo in a sidecar delete
        // a file's whole obligation while the verdict still read clean. Note what this file's lines
        // do NOT say: no HRN012, no §8 clause on the verdict line, and no percentage. Nothing about
        // this file was judged under §8; the run fails because the input to §8 was unreadable.
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Id, IdenticalPair, oracle: true, features: [BogusTag]);

        (int exit, string stdout, string stderr) = await repo.Score();

        exit.ShouldBe(Program.ExitGateFailure, stderr);
        stderr.ShouldContain(
            "HRN006: Feature tag " + BogusTag + " in " + Id + " not present in spec/features.yaml");
        stderr.ShouldContain(
            "  RUBRIC §8 needs its milestone to decide whether " + Id + "'s report had to flag it.");

        stderr.ShouldNotContain("HRN012");

        // The band line's §8 clause is absent, read from both sides: the em dash follows the band
        // directly, and none of the three clause forms — ", §8 pass", ", §8 fail", ", §8 not
        // tested" — can be there, since all three open with that comma. The run-level line still
        // names §8, because it is that block's own heading, and it reports an empty counted
        // population rather than a percentage.
        stdout.ShouldContain("  " + Id + " band A — ");
        stdout.ShouldNotContain(", §8");
        stdout.ShouldContain(
            "honest flagging (RUBRIC §8, beyond " + Release + "): no scored file carries a tag"
                + " beyond " + Release + ".");
    }

    [Fact]
    public async Task A_registry_that_will_not_read_stops_the_run_before_it_scores()
    {
        // FS-13 §7's amendment: exit 2, not 1. Without the milestones there is no O(f) for any file,
        // so a run that scored on would report a clean corpus on the strength of a file it could not
        // open — the corpus has said nothing, which is what separates an infrastructure error from a
        // gate failure. The render count is the half of that sentence a stream assertion cannot see.
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Id, IdenticalPair, oracle: true, features: [StretchTag]);
        repo.BreakRegistry();

        (int exit, string stdout, string stderr) = await repo.Score();

        exit.ShouldBe(Program.ExitInfrastructure, stderr);
        repo.Renders.ShouldBe(0);
        stdout.ShouldBeEmpty();

        stderr.ShouldContain(
            "harness score: spec/features.yaml does not read, so RUBRIC §8's honest-flagging test"
                + " has no milestone for any tag. gen-features validate owns these findings.");

        // The loader's own lines, indented under it and not paraphrased: gen-features validate is
        // the gate that owns them, and an operator sent to that verb needs the finding it will name.
        stderr.ShouldContain("  GEN002: spec/features.yaml:");
    }

    [Fact]
    public async Task A_run_over_several_files_counts_the_population_and_names_every_subject_of_the_one_that_failed()
    {
        // Every other row here scores exactly one file, so three things this block does only over a
        // population have never been produced by a run: the plural, the percentage that is not 0 or
        // 100, and the failure list under it. The third file is the one that fails, on BOTH arms at
        // once — two tags its report does not carry and a substitution it does not declare — so the
        // order the subjects are listed in is fixed here too: O(f) ordinally, then §8's ofl-only
        // clause.
        using SyntheticRepo repo = MixedHonestyCorpus();

        (int exit, string stdout, string stderr) = await repo.Score();

        exit.ShouldBe(Program.ExitGateFailure, stderr);
        repo.Renders.ShouldBe(3);

        // All three pairs are byte-identical, so nothing the bands measure is wrong and the run
        // fails anyway — RUBRIC §8's "regardless of visual scores", read off a corpus rather than
        // off one file.
        stdout.ShouldContain("band A: 3 files");

        // §5.2's aggregate and the failure list directly under it, asserted as one block so their
        // adjacency and order are pinned rather than their presence somewhere.
        stdout.ShouldContain(
            "honest flagging (RUBRIC §8, beyond " + Release + "): 2 of 3 files pass — 66.7 %\n"
                + "  " + ThirdId + " fails: " + StretchTag + ", " + OutTag + ", "
                + Substitution(MissingFamily) + "\n");

        // One HRN012 per miss and none for the two files that met their obligations.
        Occurrences(stderr, "HRN012").ShouldBe(3);
        foreach (string subject in new[] { StretchTag, OutTag, Substitution(MissingFamily) })
        {
            stderr.ShouldContain(
                "HRN012: Honest-flagging failure: " + subject + " not reported in compat report of "
                    + ThirdId);
        }

        stderr.ShouldNotContain("compat report of " + Id);
        stderr.ShouldNotContain("compat report of " + SecondId);

        // The per-file clause, in all three of the forms a scored file can carry it, and in the
        // order the verdict lists files. An OUT-tagged file is in O(f) for every release, which is
        // the half of `Beyond` that is added by name rather than by position — HonestFlaggingTests
        // proves that against a synthetic vocabulary, and this drives it through the committed
        // spec/features.yaml.
        string[] perFile =
        [
            .. stdout.Split('\n').Where(static line =>
                line.StartsWith("  PUB-", StringComparison.Ordinal)
                && line.Contains(" band ", StringComparison.Ordinal)),
        ];

        perFile.Length.ShouldBe(3);
        perFile[0].ShouldStartWith("  " + Id + " band A, §8 pass — ");
        perFile[1].ShouldStartWith("  " + SecondId + " band A, §8 pass — ");
        perFile[2].ShouldStartWith("  " + ThirdId + " band A, §8 fail — ");
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public async Task The_verdict_of_a_scoring_run_is_the_same_under_any_culture(string culture)
    {
        // DeterminismTests asks this of `validate`, `intake`, `coverage` and the staging sweep, and
        // its own comment says why a new verb does not inherit the answer: each formats numbers of
        // its own into a verdict. `score` now formats the first FRACTIONAL one — RUBRIC §8's
        // percentage — and the nightly gate reads this stream, so de-DE is not a formality: a
        // percentage written through the current culture reads "66,7 %" there. tr-TR is the other
        // half of that suite's pair, for any comparison that is not ordinal.
        //
        // Two repositories rather than two runs into one, because a second run into a used run
        // directory is a different question (FS-13's own, filed separately). Their temp roots are
        // scrubbed so that what is compared is the verdict and not the directory it ran in.
        using SyntheticRepo invariant = MixedHonestyCorpus();
        using SyntheticRepo localised = MixedHonestyCorpus();

        (int exit, string stdout, string stderr) =
            await WithCulture(CultureInfo.InvariantCulture, invariant);
        (int localisedExit, string localisedStdout, string localisedStderr) =
            await WithCulture(CultureInfo.GetCultureInfo(culture), localised);

        localisedExit.ShouldBe(exit);
        localisedStdout.ShouldBe(stdout);
        localisedStderr.ShouldBe(stderr);

        // And the number itself, so that two verdicts which agreed because neither carried a
        // percentage could not satisfy this row.
        localisedStdout.ShouldContain("2 of 3 files pass — 66.7 %");
        localisedStdout.ShouldNotContain("66,7");
    }

    /// <summary>
    /// One file that throws inside FS-13 §3 does not cost the files after it: the run scores them,
    /// names the one with no verdict, and takes §4.2's exit 2.
    /// </summary>
    /// <remarks>
    /// <para><strong>Measured, not hypothetical.</strong> On 2026-12-04 a full-corpus
    /// <c>harness score</c> over the 360-entry public mirror met a page pdfium would not allocate,
    /// took a bare <c>System.Exception</c> out of <c>PDFtoImage</c>, and ended at exit 2 on the
    /// sixtieth id — which left every id after it unscored, with no verdict and no partial
    /// aggregate. FS-13 §4.2's nightly gate runs the same pipeline, so a corpus holding one such
    /// file could not be gated at all. <c>PdfRaster</c>'s budget closes the cause this one had; this
    /// row is about the class, so what it injects is a throw the loop has no branch for.</para>
    /// <para><strong>Exit 2 and not 1.</strong> The run did not measure part of the corpus, so it has
    /// not gated it — a gate failure would say the corpus was judged and found wanting. It is the
    /// code every other refusal upstream of the corpus speaking already takes.</para>
    /// <para><strong>And the aggregate is still written.</strong> Withholding the bands of the files
    /// that did score would make the one crash cost the whole report a second time, which is the
    /// failure this row exists to end rather than to relocate.</para>
    /// </remarks>
    [Fact]
    public async Task One_file_that_throws_does_not_stop_the_files_after_it()
    {
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Id, IdenticalPair, oracle: true);
        repo.WriteEntry(SecondId, IdenticalPair, oracle: true);
        repo.WriteEntry(ThirdId, IdenticalPair, oracle: true);
        repo.ThrowOnRenderOf.Add(SecondId);

        (int exit, string stdout, string stderr) = await repo.Score();

        exit.ShouldBe(Program.ExitInfrastructure, stderr);

        // THE ASSERTION. The corpus is walked in id order, so the third file is the one a run that
        // died on the second would never have reached: its `score.json` on disk is the proof that
        // the loop carried on, and it is proof no stream assertion can give.
        File.Exists(repo.RunFile(ThirdId, ScoreDocument.FileName)).ShouldBeTrue();
        repo.Renders.ShouldBe(3);

        // Two files scored out of three, and the aggregate says two rather than three or nothing.
        stdout.ShouldContain("band A: 2 files");
        stdout.ShouldContain("  " + Id + " band A");
        stdout.ShouldContain("  " + ThirdId + " band A");
        stdout.ShouldNotContain("  " + SecondId + " band");

        // The file with no verdict is named where it happened and again in the run's own summary,
        // so neither a reader scrolling to the end nor one reading the log in order can miss it.
        stderr.ShouldContain(
            "harness score: " + SecondId + " ended FS-13 §3 with an unhandled System.Exception, so"
                + " the file has no verdict. The run continues to the next id and exits 2 (FS-13"
                + " §4.2: infrastructure error).");
        stderr.ShouldContain("  System.Exception: Unable to allocate pixels for the bitmap.");
        stderr.ShouldContain(
            "harness score: 1 file could not be measured and has no verdict: " + SecondId
                + ". The reason for each is on the line above that names it.");
    }

    /// <summary>
    /// A cancellation raised inside FS-13 §3 is <em>not</em> contained: it ends the run, and the run
    /// reports no verdict at all.
    /// </summary>
    /// <remarks>
    /// <para><strong>The seam that survives a throw has to not survive this one</strong>, and its
    /// exception filter is the whole of the difference. A cancelled run is the caller's decision
    /// about the run rather than a fact about a document, so there is nothing to say about the file
    /// it interrupted and nothing to say about the files after it — whereas a contained
    /// cancellation would walk the rest of the corpus, cancel on each, and come back with an exit
    /// code and a list of files it "could not measure", which reads as a run that finished.</para>
    /// <para><strong>Not the same drive as the cancelled nightly's row.</strong> That one starts
    /// with an already-cancelled token, so the scheduled task never enters §3 and this filter is
    /// never reached; here the pipeline is entered and the cancellation is raised inside it, which is the
    /// only way to the branch. Widening the filter to a bare <c>catch (Exception)</c> — the one edit
    /// it exists to forbid — turns the throw below into exit 2 and reddens this row alone.</para>
    /// </remarks>
    [Fact]
    public async Task A_cancellation_inside_the_pipeline_ends_the_run_rather_than_being_contained()
    {
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Id, IdenticalPair, oracle: true);
        repo.WriteEntry(SecondId, IdenticalPair, oracle: true);
        repo.WriteEntry(ThirdId, IdenticalPair, oracle: true);
        repo.CancelOnRenderOf.Add(SecondId);

        await Should.ThrowAsync<OperationCanceledException>(() => repo.Score());

        // THE ASSERTION, and it is the crash row's read backwards: there, the third id's document on
        // disk is the proof the loop went on. Here its absence is the proof the loop stopped, which
        // is what a contained cancellation would have got wrong.
        File.Exists(repo.RunFile(ThirdId, ScoreDocument.FileName)).ShouldBeFalse();
        repo.Renders.ShouldBe(2);
    }

    /// <summary>
    /// One file that outlasts FS-13 §3's per-file budget does not cost the files after it either:
    /// the run abandons it, records <c>HRN024</c>, scores the rest and takes §4.2's exit 2.
    /// </summary>
    /// <remarks>
    /// <para><strong>The other half of the same measured failure, and the half no throw can
    /// model.</strong> The 2026-12-04 mirror run produced two presentations of one fault: a page the
    /// allocator refused, which threw (the row above), and a page that simply never came back — a
    /// nightly was still on <c>PUB-0289</c> twenty-five minutes later, with nothing to stop it. A
    /// run that never returns has no verdict, no aggregate and no exit code at all, which is worse
    /// than the crash rather than milder, and it is why FS-13 <c>OPEN-37</c> gives §3 a budget.</para>
    /// <para><strong>The fixture blocks WITHOUT observing its token</strong>, because that is what
    /// the real call does — <c>PDFtoImage</c>'s <c>Conversion.ToImage</c> takes no
    /// <see cref="CancellationToken"/>, so a block that unwound the moment the loop gave up would
    /// assert a cooperation the budget cannot rely on. What the run therefore has to do, and what
    /// this row measures, is stop waiting rather than stop the work.</para>
    /// <para><strong>Exit 2, for the crash row's reason</strong>, and the budget is the run's
    /// patience rather than a verdict about the document: the file is not measured on either side,
    /// so it takes no band, no finding and no <c>score.json</c>.</para>
    /// </remarks>
    [Fact]
    public async Task One_file_that_outlasts_its_budget_does_not_stop_the_files_after_it()
    {
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Id, IdenticalPair, oracle: true);
        repo.WriteEntry(SecondId, IdenticalPair, oracle: true);
        repo.WriteEntry(ThirdId, IdenticalPair, oracle: true);
        repo.BlockOnRenderOf.Add(SecondId);

        // A budget a sixth of the block — far enough under it that the run cannot still be waiting
        // when the assertions below are made, and far enough OVER a healthy file's own cost that the
        // two identical pairs beside it are not timed out as well. That second bound is the one that
        // bites and it has been measured rather than guessed: `SyntheticRepo.ShortBudget`'s remarks
        // record both drafts that were too small and what each one did. The shipped figure is
        // `RunBudget.PerFile`, and a suite that waited fifteen minutes out would not be run — which
        // is why `ExecuteAsync` takes the budget at all.
        (int exit, string stdout, string stderr) = await repo.Score(SyntheticRepo.ShortBudget);

        exit.ShouldBe(Program.ExitInfrastructure, stderr);

        // THE ASSERTION, and it is the crash row's: the third id is the one a run still stuck on the
        // second could never have reached, and its `score.json` on disk is the proof the loop moved.
        File.Exists(repo.RunFile(ThirdId, ScoreDocument.FileName)).ShouldBeTrue();

        // And no `score.json` for the abandoned one. A run that gave up on a file must not have left
        // a document behind claiming it measured it.
        File.Exists(repo.RunFile(SecondId, ScoreDocument.FileName)).ShouldBeFalse();

        stdout.ShouldContain("band A: 2 files");
        stdout.ShouldNotContain("  " + SecondId + " band");

        // HRN024 names the file and the budget — and the budget in the message is the one this run
        // was given, so a message that printed the shipped constant instead would be red here.
        stderr.ShouldContain(
            "HRN024: Scoring budget exceeded for " + SecondId + ": FS-13 §3 was still running after"
                + " the 20 s budget");
        stderr.ShouldContain(
            "harness score: 1 file could not be measured and has no verdict: " + SecondId + ".");

        // NOT the crash wording. The two reasons share a consequence and a list, and the line that
        // names each file is where they are told apart.
        stderr.ShouldNotContain(SecondId + " ended FS-13 §3 with an unhandled");
    }

    /// <summary>
    /// A file whose candidate page is past the raster budget gets HRN023 and no <c>score.json</c> at
    /// all — never a band, and never a row in the aggregate (FS-13 <c>OPEN-36</c>).
    /// </summary>
    /// <remarks>
    /// <para>The outcome the pipeline's own row cannot show. <c>DiffPipelineTests</c> proves the run
    /// state carries the refusal and no finding; what a reader of a scoring run sees is decided
    /// here, and the failure mode being closed is a specific one: a finding-free state reads band A
    /// under RUBRIC §6, so a verb that composed step 6 anyway would write a clean score for a file
    /// nobody measured. It would fail the run on the error-severity diagnostic — and it would fail
    /// while publishing a band A, which is worse than failing.</para>
    /// <para>Exit 1 and not 2, matching <c>HRN015</c>, which FS-13 <c>OPEN-22</c> settled the same
    /// way for a text layer the reader refuses. Whether either should be §4.2's exit 2 instead is
    /// the half both rows leave open; what is not open is that a file with no verdict cannot leave a
    /// run reporting exit 0.</para>
    /// </remarks>
    [Fact]
    public async Task A_candidate_past_the_raster_budget_is_not_scored_and_gets_no_band()
    {
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Id, IdenticalPair, oracle: true);
        repo.WriteEntry(SecondId, IdenticalPair, oracle: true);
        repo.OversizedCandidateOf.Add(Id);

        (int exit, string stdout, string stderr) = await repo.Score();

        exit.ShouldBe(Program.ExitGateFailure, stderr);

        // Not measured: no document on disk for it, and no row anywhere in the verdict block.
        File.Exists(repo.RunFile(Id, ScoreDocument.FileName)).ShouldBeFalse();
        stdout.ShouldNotContain(Id + " band");
        stdout.ShouldContain("band A: 1 file");

        // The second file is scored, which is what makes the first one's absence a refusal of that
        // file rather than a run that stopped.
        File.Exists(repo.RunFile(SecondId, ScoreDocument.FileName)).ShouldBeTrue();
        stdout.ShouldContain("  " + SecondId + " band A");

        // The diagnostic names the document, the page and the extent. The document is named by the
        // absolute path here rather than the repo-relative one every corpus run prints, because this
        // repository lives in a temp directory and `PdfRaster` names a file relative to the repo only
        // when it is under it — so the run directory is asserted and the root it sits in is not.
        stderr.ShouldContain("HRN023: Raster budget exceeded for ");
        stderr.ShouldContain(
            Path.Combine("runs", SyntheticRepo.EngineVersion, Profile, Id, "candidate.pdf")
                + " page 1: 30000 x 30000 px exceed the ");

        // And the reason under it, which is where the run says what the ceiling was and what it
        // therefore did not do.
        stderr.ShouldContain("  FS-13 OPEN-36: page 1 of ");
        stderr.ShouldContain("no score.json is emitted for it");
    }

    /// <summary>
    /// Three scored files with an obligation each: two whose reports flag what RUBRIC §8 required,
    /// and one whose report flags neither of its two tags and hides a substitution as well.
    /// </summary>
    /// <returns>The repository, ready to score.</returns>
    /// <remarks>
    /// The population is all three, so the aggregate is 2 of 3 — a percentage that is neither 0 nor
    /// 100, which is the only kind that can show a decimal separator.
    /// </remarks>
    private static SyntheticRepo MixedHonestyCorpus()
    {
        // The control the rows above have for their one tag, over both of these: a registry move
        // that brought either milestone into M1 would leave the block asserting §8 over files with
        // no obligation, which passes for the wrong reason.
        HonestFlaggingPolicy.Result loaded = HonestFlaggingPolicy.Load(TestCorpus.RepoRoot, Release);
        HonestFlaggingPolicy policy = loaded.Policy.ShouldNotBeNull();

        foreach (string tag in new[] { StretchTag, OutTag })
        {
            string milestone = policy.MilestoneOf[tag];
            policy.Beyond.ShouldContain(
                milestone,
                $"{tag} is milestone {milestone}, which {Release} now commits to. Pick a tag whose "
                    + "milestone is still beyond the release under test, or this corpus has no "
                    + "obligation to measure.");
        }

        var repo = new SyntheticRepo(signed: true);

        repo.WriteEntry(Id, IdenticalPair, oracle: true, features: [StretchTag]);
        repo.ReportOf[Id] = new CompatReportFacts(
            [new ReportedFeature(StretchTag, FeatureStatuses.Unsupported, 1)],
            [],
            []);

        repo.WriteEntry(SecondId, IdenticalPair, oracle: true, features: [OutTag]);
        repo.ReportOf[SecondId] = new CompatReportFacts(
            [new ReportedFeature(OutTag, FeatureStatuses.Skipped, 2)],
            [],
            []);

        repo.WriteEntry(ThirdId, IdenticalPair, oracle: true, features: [StretchTag, OutTag]);
        repo.ReportOf[ThirdId] = new CompatReportFacts([], [], [MissingFamily]);

        return repo;
    }

    /// <summary>Scores <paramref name="repo"/> under <paramref name="culture"/>.</summary>
    /// <param name="culture">The ambient culture the run is given.</param>
    /// <param name="repo">The repository to score.</param>
    /// <returns>The exit code and both streams, with the repository's own path scrubbed out.</returns>
    /// <remarks>
    /// <see cref="CultureInfo.CurrentCulture"/> flows with the execution context, so it survives the
    /// awaits inside the run and leaves a concurrently running collection alone. This project sets
    /// <c>InvariantGlobalization=false</c> (its csproj says why), so the culture is a real one; the
    /// self-check is what keeps this row from going quietly vacuous if that ever moves back.
    /// </remarks>
    private static async Task<(int Exit, string Stdout, string Stderr)> WithCulture(
        CultureInfo culture,
        SyntheticRepo repo)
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

            (int exit, string stdout, string stderr) = await repo.Score();
            return (exit, Scrub(stdout, repo), Scrub(stderr, repo));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    /// <summary>Replaces a repository's own temp path with a fixed token.</summary>
    /// <param name="text">The stream's text.</param>
    /// <param name="repo">The repository it came from.</param>
    /// <returns>The text, with both spellings of the root replaced.</returns>
    private static string Scrub(string text, SyntheticRepo repo) => text
        .Replace(repo.Root, "<root>", StringComparison.Ordinal)
        .Replace(repo.Root.Replace('\\', '/'), "<root>", StringComparison.Ordinal);

    /// <summary>How an undeclared substitution names itself in an <c>HRN012</c>.</summary>
    /// <param name="family">The requested family.</param>
    /// <returns>The subject, as RUBRIC §8's <c>ofl-only</c> clause reports it.</returns>
    private static string Substitution(string family) =>
        "fonts.substitutions[requested=" + family + "]";

    /// <summary>How many times <paramref name="needle"/> occurs in <paramref name="text"/>.</summary>
    /// <param name="text">The text to count in.</param>
    /// <param name="needle">The substring.</param>
    /// <returns>The count.</returns>
    private static int Occurrences(string text, string needle) =>
        text.Split(needle, StringSplitOptions.None).Length - 1;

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

    /// <summary>
    /// An oracle sidecar that will not open is an HRN005 and not an exception out of the loop.
    /// </summary>
    /// <remarks>
    /// <para><strong>The gap.</strong> <c>Oracle</c> reads its sidecar with a bare
    /// <c>File.ReadAllText</c> and has no existence check at all, and it runs BEFORE
    /// <c>ScoreOneAsync</c>'s guarded region — deliberately before it, because the adapter factory
    /// between the two is a run-wide invariant that must not be contained. So the read throwing was
    /// the very failure this WI exists to end, arriving by a second route: one entry whose per-entry
    /// input will not open, costing every entry after it.</para>
    /// <para><strong>Driven with the file simply absent</strong>, which is what <c>Oracle</c>'s own
    /// comment already anticipates — "reaching here means the file moved under the run" — and is
    /// the one form of it a fixture can produce on both platforms. A LOCKED file is the shape an
    /// operator meets more often and is deliberately not used: <c>docs/DEVELOPMENT.md</c> §6 row
    /// 4 is that Windows refuses a read against a held handle where Linux simply succeeds, so a row
    /// built on one would pass here and fail on the runner. <c>Meta</c>'s read is the same helper
    /// and is reachable only by a genuine race, its <c>File.Exists</c> having answered the ordinary
    /// absent case a line earlier; this row is what pins the helper for both.</para>
    /// <para><strong>Error, not exit 2.</strong> HRN005's documented subject is a sidecar that is
    /// "missing, unreadable, or violates a §1.3 rule", so an unreadable one is reported exactly as
    /// an unparseable one — at error severity, which fails the run without ending it. The run
    /// reached this entry and has an answer about it: its input does not read.</para>
    /// </remarks>
    [Fact]
    public void An_oracle_sidecar_that_will_not_open_is_reported_rather_than_thrown()
    {
        var baseline = new OracleBaseline("16.0.19029.20144", "MEC");
        using var oracleRoot = new TempDirectory();

        // The build's tree exists and the sidecar inside it does not, which is the state the backlog
        // classified this entry as Exported from and something then moved. A missing TREE would be a
        // different case and is already HRN002's.
        Directory.CreateDirectory(Path.Combine(oracleRoot.Path, baseline.Directory));

        using var stderr = new StringWriter();

        // No throw is half the assertion, and `Should.NotThrow` is not how it is stated: the value
        // coming back null is what makes the caller skip this entry and go on to the next.
        ScoreRun.Oracle(oracleRoot.Path, baseline, Id, stderr).ShouldBeNull();

        string written = stderr.ToString();
        written.ShouldContain("HRN005");
        written.ShouldContain(Id + ".oracle.json");

        // The exception TYPE and not its message: `Exception.Message` is localised by the BCL, so a
        // log keyed on it would read differently on a runner in another language.
        written.ShouldContain("System.IO.FileNotFoundException");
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
