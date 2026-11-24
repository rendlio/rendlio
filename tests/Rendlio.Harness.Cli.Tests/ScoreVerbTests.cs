using System.Text.Json;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// FS-13 §7's <c>harness score</c>: the rubric-signature gate in front of it, and steps 1–6 behind
/// it.
/// </summary>
/// <remarks>
/// <para><strong>Nothing here scores a corpus file.</strong> The refusal rows run against the
/// committed configuration, whose <c>rubric.signedDate</c> is null, and prove that the refusal
/// happens before the engine is asked for anything. The pass-through rows run against a
/// <em>synthetic repository</em> built in a temp directory: a two-PDF pair copied out of
/// <c>spec/fixtures/HARNESS/</c>, an attestation that is true of nothing outside that directory,
/// and a font profile of one fabricated file. No corpus workbook, no Excel oracle, no artefact that
/// outlives the test. What is under test is the wiring — that the verb really runs steps 1–6 and
/// really writes a <c>score.json</c> — and there is no other way to see it while the rubric is
/// unsigned.</para>
/// <para><strong>The verb is driven through <see cref="ScoreRun.ExecuteAsync"/> where the assertion
/// is about ordering</strong>, because a counting adapter is the only way to say "the engine was
/// never started" rather than "no output appeared".</para>
/// </remarks>
public sealed class ScoreVerbTests
{
    private const string Profile = SyntheticRepo.DefaultProfile;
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

    // The two committed pairs this suite borrows two PDFs from are named on SyntheticRepo, which
    // copies them: this project compiles three of tests/Rendlio.Harness's files in and takes no
    // ProjectReference to it (see the csproj), so HarnessPairs is not reachable and the names are
    // spelled once here instead. HarnessFixtureManifestTests holds the tree against FS-13
    // §Fixtures, so a renamed row reddens there.
    private const string IdenticalPair = SyntheticRepo.IdenticalPair;
    private const string NumberTypoPair = SyntheticRepo.NumberTypoPair;

    [Fact]
    public void The_committed_config_refuses_a_corpus_run_and_names_the_gate()
    {
        using var corpus = new TestCorpus();
        corpus.WriteValidPublicEntry(Id);

        ToolRun run = TestCorpus.Run(
            "score", "--profile", Profile, "--corpus", corpus.Root, "--repo-root", TestCorpus.RepoRoot);

        // 2, not 1: FS-13 §4.2's gate failure means the corpus said no, and it was never asked.
        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stdout.ShouldBeEmpty("a run that judged nothing must not write a verdict");
        run.Stderr.ShouldContain("RUBRIC §12");
        run.Stderr.ShouldContain("rubric.signedDate");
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

        int exit = await ScoreRun.ExecuteAsync(
            TestCorpus.RepoRoot,
            Committed,
            corpus.Root,
            "temp-corpus",
            new ScoreRun.Options(Profile, null),
            stdout,
            stderr,
            _ => adapter);

        exit.ShouldBe(Program.ExitInfrastructure);
        adapter.Renders.ShouldBe(0, "the engine must not run for a corpus file the gate refused");
        stdout.ToString().ShouldBeEmpty();
        stderr.ToString().ShouldContain("rubric.signedDate");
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
        repo.WriteEntry(Id, IdenticalPair, oracle: true, StretchTag);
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
        repo.WriteEntry(Id, IdenticalPair, oracle: true, StretchTag);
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
        repo.WriteEntry(Id, IdenticalPair, oracle: true, StretchTag);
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
        repo.WriteEntry(Id, IdenticalPair, oracle: true, StretchTag);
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
        repo.WriteEntry(Id, IdenticalPair, oracle: true, BogusTag);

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
        repo.WriteEntry(Id, IdenticalPair, oracle: true, StretchTag);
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

    /// <summary>The committed configuration, which today attests no signature.</summary>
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
