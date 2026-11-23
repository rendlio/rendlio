using System.Globalization;
using System.Security.Cryptography;
using System.Text;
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
    private const string Profile = "ofl-only";
    private const string Id = "PUB-0001";
    private const string Build = "16.0.19029.20144";
    private const string Channel = "MEC";

    // The two committed pairs this suite borrows two PDFs from, spelled here rather than taken from
    // tests/Rendlio.Harness's HarnessPairs: this project compiles three of that assembly's files in
    // and takes no ProjectReference to it (see the csproj), and a fourth file pulled in for two
    // directory names would be a worse trade than two names. HarnessFixtureManifestTests holds the
    // tree against FS-13 §Fixtures, so a renamed row reddens there.
    private const string FixtureArea = "HARNESS";
    private const string IdenticalPair = "harness-identical-pair";
    private const string NumberTypoPair = "harness-number-typo";
    private const string OraclePdf = "oracle.pdf";
    private const string CandidatePdf = "candidate.pdf";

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
        root.GetProperty("oracle").GetProperty("excelBuild").GetString().ShouldBe(Build);
        root.GetProperty("oracle").GetProperty("channel").GetString().ShouldBe(Channel);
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

        // Step 4's third region source has nothing to read — a corpus entry whose workbook this
        // synthetic adapter never opened — and that is an HRN013 rather than an empty region list.
        stderr.ShouldContain("HRN013");
        stderr.ShouldContain(RegionSources.WorkbookProbesName);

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

    /// <summary>
    /// A repository in the FS-13 §1.2 shape, in a temp directory, with everything a scoring run
    /// reads and nothing else.
    /// </summary>
    /// <remarks>
    /// <para>The attestation it writes is true of this directory and of nothing else: the committed
    /// <c>spec/harness-config.yaml</c> still records <c>signedDate: null</c>, and
    /// <c>ConfigTests</c> holds it against RUBRIC §12's blank signature rows. What this buys is the
    /// only view of the verb's scoring path that exists while the rubric is unsigned.</para>
    /// <para>The rubric it writes states the version the committed one states, read at construction,
    /// so the two cannot drift and the version check is exercised against a real value.</para>
    /// </remarks>
    private sealed class SyntheticRepo : IDisposable
    {
        /// <summary>The engine name the fake adapter reports.</summary>
        internal const string EngineName = "Rendlio Sheets";

        /// <summary>The version the fake adapter reports — the run directory's first segment.</summary>
        internal const string EngineVersion = "0.0.0-synthetic";

        private const string FontFile = "Synthetic-Regular.ttf";

        private readonly bool signed;
        private readonly bool pinned;
        private readonly string attestedVersion;

        internal SyntheticRepo(bool signed, string? attestedVersion = null, bool pinned = true)
        {
            this.signed = signed;
            this.pinned = pinned;

            Root = Path.Combine(
                Path.GetTempPath(),
                "rh-score-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));
            RubricVersion = RubricDocument.Version(TestCorpus.RepoRoot).Version!;
            this.attestedVersion = attestedVersion ?? RubricVersion;

            WriteRubric();
            WriteFontProfile();
            WriteRebaselineLog();
            WriteConfig();
        }

        /// <summary>The synthetic repository's root.</summary>
        internal string Root { get; }

        /// <summary>The version its <c>docs/RUBRIC.md</c> states.</summary>
        internal string RubricVersion { get; }

        /// <summary>How many candidate renders the fake adapter was asked for.</summary>
        internal int Renders { get; private set; }

        /// <summary>Writes one corpus entry, its sidecar, and — unless asked not to — its oracle.</summary>
        /// <param name="id">The corpus id.</param>
        /// <param name="fixtureId">
        /// The committed pair whose two PDFs stand in for oracle and candidate.
        /// </param>
        /// <param name="oracle">Whether to write the oracle PDF and its sidecar.</param>
        internal void WriteEntry(string id, string fixtureId, bool oracle = true)
        {
            Pair = fixtureId;

            byte[] workbook = Encoding.UTF8.GetBytes("synthetic workbook for " + id);
            string entry = Path.Combine(Root, "corpus", "public", id);
            Directory.CreateDirectory(entry);
            File.WriteAllBytes(Path.Combine(entry, CorpusScanner.WorkbookFileName), workbook);
            Write(
                Path.Combine(entry, CorpusScanner.SidecarFileName),
                TestCorpus.ValidSidecar(id, TestCorpus.Hash(workbook)));

            if (!oracle)
            {
                return;
            }

            byte[] pdf = File.ReadAllBytes(Fixture(fixtureId, OraclePdf));
            string tree = Path.Combine(Root, "oracle", Build + "-" + Channel);
            Directory.CreateDirectory(tree);
            File.WriteAllBytes(Path.Combine(tree, id + OracleRecord.PdfSuffix), pdf);
            Write(
                Path.Combine(tree, id + OracleRecord.FileSuffix),
                new OracleRecord(
                    id,
                    TestCorpus.Hash(workbook),
                    Build,
                    Channel,
                    new DateTimeOffset(2026, 3, 14, 9, 0, 0, TimeSpan.Zero),
                    "synthetic-rig",
                    TestCorpus.Hash(pdf),
                    TestCorpus.Hash([1]),
                    TestCorpus.Hash([2])).ToJson());
        }

        /// <summary>Runs the verb over this repository.</summary>
        /// <returns>The exit code and both streams, LF-normalised.</returns>
        internal async Task<(int Exit, string Stdout, string Stderr)> Score()
        {
            HarnessConfigReader.Result loaded = HarnessConfigReader.Load(Root);
            loaded.Findings.ShouldBeEmpty();

            using var stdout = new StringWriter();
            using var stderr = new StringWriter();

            int exit = await ScoreRun.ExecuteAsync(
                Root,
                loaded.Config.ShouldNotBeNull(),
                Path.Combine(Root, "corpus"),
                "corpus",
                new ScoreRun.Options(Profile, null),
                stdout,
                stderr,
                Adapter);

            return (exit, Normalise(stdout), Normalise(stderr));
        }

        /// <summary>A file inside one entry's run directory.</summary>
        /// <param name="id">The corpus id.</param>
        /// <param name="fileName">The file's name.</param>
        /// <returns>The absolute path.</returns>
        internal string RunFile(string id, string fileName) =>
            Path.Combine(Root, "runs", EngineVersion, Profile, id, fileName);

        /// <summary>A file inside one entry's stored text extraction.</summary>
        /// <param name="id">The corpus id.</param>
        /// <param name="fileName">The file's name.</param>
        /// <returns>The absolute path.</returns>
        internal string ExtractionFile(string id, string fileName) =>
            Path.Combine(Root, "runs", TextExtractionStore.DirectoryName, id, fileName);

        /// <summary>One run artefact's text, LF-normalised.</summary>
        /// <param name="id">The corpus id.</param>
        /// <param name="fileName">The file's name.</param>
        /// <returns>Its text.</returns>
        internal string Read(string id, string fileName) =>
            File.ReadAllText(RunFile(id, fileName)).Replace("\r\n", "\n", StringComparison.Ordinal);

        public void Dispose()
        {
            try
            {
                Directory.Delete(Root, recursive: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        /// <summary>The committed pair this repository's adapter renders.</summary>
        private string Pair { get; set; } = IdenticalPair;

        private ICandidateAdapter Adapter(CandidateRenderOptions options) =>
            new PairAdapter(this, options);

        private void WriteRubric() => Write(
            Path.Combine(Root, "docs", "RUBRIC.md"),
            "# Rendlio Acceptance Rubric (RUBRIC)\n\n**Version:** " + RubricVersion
                + " · **Status:** synthetic copy for a harness self-test\n");

        private void WriteFontProfile()
        {
            // A profile is a hash-locked directory (FS-13 §2.5) and FontProfileSelector will not hand
            // back one it has not verified. One fabricated file is enough to make the lock true of
            // the directory, which is the property the selector checks.
            byte[] font = Encoding.UTF8.GetBytes("not a font, and the lock does not read one");
            string directory = Path.Combine(Root, "fonts", Profile);
            Directory.CreateDirectory(directory);
            File.WriteAllBytes(Path.Combine(directory, FontFile), font);

            Write(
                Path.Combine(Root, "spec", "font-profiles", Profile, "fonts.lock.json"),
                "{\n"
                    + "  \"schemaVersion\": 1,\n"
                    + "  \"profile\": \"" + Profile + "\",\n"
                    + "  \"state\": \"locked\",\n"
                    + "  \"requiredFamilies\": [\"Synthetic\"],\n"
                    + "  \"fonts\": [\n"
                    + "    {\n"
                    + "      \"family\": \"Synthetic\",\n"
                    + "      \"file\": \"" + FontFile + "\",\n"
                    + "      \"sha256\": \"" + Convert.ToHexStringLower(SHA256.HashData(font)) + "\",\n"
                    + "      \"sizeBytes\": " + font.Length.ToString(CultureInfo.InvariantCulture) + "\n"
                    + "    }\n"
                    + "  ]\n"
                    + "}\n");
        }

        /// <summary>
        /// The FS-13 §2.4 step 5 record the pin cites. Written whenever a build is pinned, because
        /// the configuration refuses a pin that cites no accepted review of its own build — the
        /// guard, not a fixture detail.
        /// </summary>
        private void WriteRebaselineLog()
        {
            if (pinned)
            {
                Write(
                    Path.Combine(Root, RebaselineLog.RelativePath.Replace('/', Path.DirectorySeparatorChar)),
                    TestCorpus.RebaselineLogText(Build + "-" + Channel));
            }
        }

        private void WriteConfig() => Write(
            Path.Combine(Root, "spec", "harness-config.yaml"),
            "version: 1\n"
                + "oracle:\n"
                + "  build: " + (pinned ? Build : "null") + "\n"
                + "  channel: " + (pinned ? Channel : "null") + "\n"
                + "  reviewRef: " + (pinned ? TestCorpus.ReviewEntry : "null") + "\n"
                + "fontProfiles:\n"
                + "  - " + Profile + "\n"
                + "paths:\n"
                + "  corpus: corpus\n"
                + "  oracle: oracle\n"
                + "  runs: runs\n"
                + "  fonts: fonts\n"
                + "referenceDate: 2000-01-01\n"
                + "rubric:\n"
                + "  version: " + attestedVersion + "\n"
                + "  signedDate: " + (signed ? "2026-09-01" : "null") + "\n");

        private static void Write(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(
                path,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
                    .GetBytes(text.Replace("\r\n", "\n", StringComparison.Ordinal)));
        }

        private static string Fixture(string fixtureId, string fileName) => Path.Combine(
            TestCorpus.RepoRoot,
            "spec",
            "fixtures",
            FixtureArea,
            fixtureId,
            fileName);

        private static string Normalise(StringWriter writer) =>
            writer.ToString().Replace("\r\n", "\n", StringComparison.Ordinal);

        /// <summary>
        /// The step-1 seam, standing in for the engine: it copies the committed pair's candidate
        /// half to where the pipeline expects the render.
        /// </summary>
        /// <remarks>
        /// FS-13 §6.2 makes step 1 an interface precisely so it can be replaced — by a competitor
        /// adapter there, by this here. Everything downstream of it is the real pipeline.
        /// </remarks>
        private sealed class PairAdapter(SyntheticRepo repo, CandidateRenderOptions options)
            : ICandidateAdapter
        {
            public string Name => EngineName;

            public string Version => EngineVersion;

            public string CacheIdentity => "synthetic:" + options.FontProfileName + ":" + options.Culture;

            public Task<AdapterResult> ConvertAsync(string xlsxPath, string pdfOutPath, CancellationToken ct)
            {
                repo.Renders++;
                File.Copy(Fixture(repo.Pair, CandidatePdf), pdfOutPath, overwrite: true);

                return Task.FromResult(new AdapterResult(0, EngineName, EngineVersion, null, string.Empty));
            }
        }
    }
}
