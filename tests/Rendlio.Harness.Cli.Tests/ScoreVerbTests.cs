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
