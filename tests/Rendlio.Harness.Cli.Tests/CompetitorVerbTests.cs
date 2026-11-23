using System.Text.Json;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// FS-13 §7's <c>harness competitors [--name &lt;n&gt;]</c>: the pin refusals in front of it, the
/// HRN009 drift check at start-up, and FS-13 §6 rule 1's steps 2–6 behind it.
/// </summary>
/// <remarks>
/// <para><strong>No competitor product is anywhere near this suite.</strong> Every adapter here is a
/// fake that "converts" by copying the candidate half of a committed <c>spec/fixtures/HARNESS/</c>
/// pair, which is the whole of what step 1 owes the pipeline. Installing a competitor build,
/// accepting its licence or reading its documentation is forbidden (<c>docs/DEVELOPMENT.md</c>
/// §5) and gated on FS-13 OPEN-6 besides — and it would buy nothing here, because what is under
/// test is the seam, not anybody's rendering.</para>
/// <para><strong>The fake is also the argument that scoring is engine-agnostic.</strong> RUBRIC §1.2
/// says the same rubric, unmodified, applies to Rendlio and to every competitor; the pass-through
/// row below scores an engine that is not Rendlio, through the same
/// <see cref="ScoreRun.ExecuteAsync"/>, over the same tree <c>ScoreVerbTests</c> uses, and gets the
/// band the pair's own contents give it.</para>
/// <para>The committed rows run against the committed <c>tools/competitors.lock.json</c>, whose
/// <c>competitors</c> list is empty and will stay empty until FS-13 OPEN-6 is decided.</para>
/// </remarks>
public sealed class CompetitorVerbTests
{
    private const string Id = "PUB-0001";
    private const string Fake = "fake-converter";
    private const string PinnedVersion = "7.2.1";

    [Fact]
    public void The_committed_manifest_pins_no_competitor_and_the_verb_says_so()
    {
        // FS-13 §6.4's fence, mechanically: nothing is pinned, so nothing can be run, so no
        // competitor figure can exist to be published before the legal review of OPEN-6.
        ToolRun run = TestCorpus.Run("competitors", "--repo-root", TestCorpus.RepoRoot);

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stdout.ShouldBeEmpty("a run that benchmarked nothing must not write a verdict");
        run.Stderr.ShouldContain("pins no competitor");
        run.Stderr.ShouldContain("OPEN-6");
        run.Stderr.ShouldContain("legal/benchmark-clearance.md");
    }

    [Fact]
    public void A_name_the_manifest_does_not_pin_is_refused_before_anything_runs()
    {
        // The unpinned-adapter refusal. FS-13 §6.3 pins the version and the artefact a figure is
        // measured from; a run without one measures a build nobody can name afterwards.
        ToolRun run = TestCorpus.Run(
            "competitors", "--name", "libreoffice", "--repo-root", TestCorpus.RepoRoot);

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stdout.ShouldBeEmpty();
        run.Stderr.ShouldContain("pins no competitor called 'libreoffice'");
        run.Stderr.ShouldContain(CompetitorLockReader.RelativePath);
    }

    [Fact]
    public void The_worked_example_row_is_documentation_and_never_a_pin()
    {
        // tools/competitors.lock.json carries an `example` row so the schema has a worked instance
        // that the reader itself validates. A lookup that found it would let a manifest which pins
        // nothing run something.
        ToolRun run = TestCorpus.Run(
            "competitors", "--name", "example-suite", "--repo-root", TestCorpus.RepoRoot);

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stderr.ShouldContain("pins no competitor called 'example-suite'");
    }

    [Fact]
    public async Task A_pinned_competitor_with_no_adapter_refuses_and_names_the_operator_step()
    {
        // The state this build is in for every real competitor: the pin could exist, the adapter
        // cannot, because writing one means obtaining a competitor build.
        using SyntheticRepo repo = Repo();
        repo.WriteCompetitorLock(Manifest(Pin(Fake, PinnedVersion)));

        (int exit, string stdout, string stderr) = await Run(repo, Fake, adapters: null);

        exit.ShouldBe(Program.ExitInfrastructure);
        stdout.ShouldBeEmpty();
        stderr.ShouldContain("'" + Fake + "' is pinned but this build has no adapter for it");
        stderr.ShouldContain("docs/DEVELOPMENT.md §5");
        repo.Renders.ShouldBe(0);
    }

    [Fact]
    public void This_build_carries_no_competitor_adapter_at_all()
    {
        // The structural half of the row above, and the one a future change trips over: an
        // implementation of ICompetitorAdapter in this repository is an operator decision under
        // FS-13 OPEN-6, never a commit that quietly adds a dictionary entry.
        CompetitorRun.Adapters.ShouldBeEmpty(
            "An adapter drives a competitor product. Adding one is gated on FS-13 OPEN-6's legal "
                + "review and on an operator obtaining the build — see "
                + "tests/Rendlio.Harness.Cli/README.md §10.");
    }

    [Fact]
    public async Task A_pinned_fake_runs_steps_2_to_6_unchanged_and_writes_the_document()
    {
        // FS-13 §6 rule 1: same corpus, same oracle, same pipeline; only step 1 changes. The tree,
        // the oracle record and the pair are ScoreVerbTests', and the band is the pair's own.
        using SyntheticRepo repo = Repo();
        repo.WriteEntry(Id, SyntheticRepo.IdenticalPair);
        repo.WriteCompetitorLock(Manifest(Pin(Fake, PinnedVersion)));

        (int exit, string stdout, string stderr) = await Run(
            repo, Fake, (pin, render) => new FakeCompetitor(repo, pin, render, PinnedVersion));

        exit.ShouldBe(Program.ExitPass, stderr);
        repo.Renders.ShouldBe(1);

        // The competitor is named on stdout before its own verdict lines, which is what makes two
        // legs of one sweep attributable — FS-13 §1.2 keys runs/ on the version alone (OPEN-28).
        stdout.ShouldContain(Fake + " " + PinnedVersion + " (docker sha256:");
        stdout.ShouldContain(Id + " band A");

        string document = repo.Read(PinnedVersion, Id, ScoreDocument.FileName);

        using var parsed = JsonDocument.Parse(document);
        JsonElement engine = parsed.RootElement.GetProperty("engine");

        engine.GetProperty("name").GetString().ShouldBe(Fake);
        engine.GetProperty("version").GetString().ShouldBe(PinnedVersion);
        parsed.RootElement.GetProperty("fontProfile").GetString().ShouldBe(CompetitorRun.Profile);
        parsed.RootElement.GetProperty("verdict").GetProperty("band").GetString().ShouldBe("A");

        // Scoring is engine-agnostic (RUBRIC §1.2): the document a competitor produces is the
        // document HRN010 checks, held to the same FS-13 §3.1 schema.
        ScoreSchema.Validate(document, Id).ShouldBeNull();
        File.Exists(repo.RunFile(PinnedVersion, Id, "candidate.pdf")).ShouldBeTrue();
    }

    [Fact]
    public async Task A_pinned_fake_over_a_differing_pair_scores_the_band_its_findings_give_it()
    {
        // The other end of the range, so the row above cannot be satisfied by a verb that emits
        // band A whatever the pipeline measured.
        using SyntheticRepo repo = Repo();
        repo.WriteEntry(Id, SyntheticRepo.NumberTypoPair);
        repo.WriteCompetitorLock(Manifest(Pin(Fake, PinnedVersion)));

        (int exit, string stdout, string stderr) = await Run(
            repo, Fake, (pin, render) => new FakeCompetitor(repo, pin, render, PinnedVersion));

        exit.ShouldBe(Program.ExitPass, stderr);
        stdout.ShouldContain(Id + " band D");

        using var parsed = JsonDocument.Parse(repo.Read(PinnedVersion, Id, ScoreDocument.FileName));
        parsed.RootElement.GetProperty("findings").EnumerateArray()
            .Select(finding => finding.GetProperty("code").GetString())
            .ShouldContain(FindingCodes.TextNum);
    }

    [Fact]
    public async Task The_adapter_is_built_per_file_and_is_handed_that_files_render_decisions()
    {
        // FS-13 §3 step 1's four decisions reach an adapter through its construction and through
        // nothing else — §6.2's ConvertAsync carries a workbook and a path. A competitor built from
        // its pin alone would render every file under whatever its container defaulted to while the
        // engine's leg rendered each under its sidecar's, and the two scoreboard columns would differ
        // by the harness rather than by the engines.
        using SyntheticRepo repo = Repo();
        repo.WriteEntry(Id, SyntheticRepo.IdenticalPair);
        repo.WriteCompetitorLock(Manifest(Pin(Fake, PinnedVersion)));

        var built = new List<CandidateRenderOptions?>();
        (int exit, _, string stderr) = await Run(
            repo,
            Fake,
            (pin, render) =>
            {
                built.Add(render);
                return new FakeCompetitor(repo, pin, render, PinnedVersion);
            });

        exit.ShouldBe(Program.ExitPass, stderr);

        // Twice: the start-up probe, which precedes any corpus file and so has no options to be
        // given, and then the one corpus file this tree holds.
        built.Count.ShouldBe(2);
        built[0].ShouldBeNull("the start-up probe runs before any corpus file is in hand");

        CandidateRenderOptions render = built[1].ShouldNotBeNull();

        // The sidecar's locale, not the runner's; the config's pin, not today; and the profile
        // FS-13 §6 rule 5 fixes competitor runs to, materialised.
        render.Culture.ShouldBe("fr-FR");
        render.ReferenceDate.ShouldBe(new DateOnly(2000, 1, 1));
        render.FontProfileName.ShouldBe(CompetitorRun.Profile);
        Path.GetFileName(render.FontsDirectory).ShouldBe(CompetitorRun.Profile);
        Path.IsPathRooted(render.FontsDirectory).ShouldBeTrue();
    }

    [Fact]
    public async Task A_factory_that_answers_the_probe_and_then_builds_another_build_is_not_let_through()
    {
        // The identity check ResolveAsync makes on the probe has to hold for every instance it later
        // builds, or one file's figure lands in another version's run directory under a name nobody
        // pinned. There is no channel to refuse through by then — ScoreRun asks for an adapter, not
        // for a verdict — so it throws, and Program's catch-all makes that the exit 2 it would
        // otherwise have been.
        using SyntheticRepo repo = Repo();
        repo.WriteEntry(Id, SyntheticRepo.IdenticalPair);
        repo.WriteCompetitorLock(Manifest(Pin(Fake, PinnedVersion)));

        InvalidOperationException thrown = await Should.ThrowAsync<InvalidOperationException>(
            () => Run(
                repo,
                Fake,
                (pin, render) => render is null
                    ? new FakeCompetitor(repo, pin, render, PinnedVersion)
                    : new FakeCompetitor(repo, pin, render, PinnedVersion, version: "9.9.9")));

        thrown.Message.ShouldContain("'" + Fake + " " + PinnedVersion + "'");
        thrown.Message.ShouldContain("built '" + Fake + " 9.9.9'");
        repo.Renders.ShouldBe(0);
    }

    [Fact]
    public async Task A_build_reporting_a_version_other_than_its_pin_is_hrn009_and_still_runs()
    {
        // FS-13 §6 rule 3. Warn severity: the build is measurable, it is just not the build the
        // manifest asked for — so the run goes on and the document records the PIN, with what
        // answered named beside it in the log.
        using SyntheticRepo repo = Repo();
        repo.WriteEntry(Id, SyntheticRepo.IdenticalPair);
        repo.WriteCompetitorLock(Manifest(Pin(Fake, PinnedVersion)));

        (int exit, string stdout, string stderr) = await Run(
            repo, Fake, (pin, render) => new FakeCompetitor(repo, pin, render, reportedVersion: "7.2.4"));

        exit.ShouldBe(Program.ExitPass, stderr);
        stderr.ShouldContain(
            "HRN009: Competitor " + Fake + " version drift: pinned " + PinnedVersion + ", found 7.2.4");
        stdout.ShouldContain(Id + " band A");

        // The document carries the pin, not what drifted — which is the half of §6 rule 3 that makes
        // a scoreboard figure attributable to a build somebody chose.
        using var parsed = JsonDocument.Parse(repo.Read(PinnedVersion, Id, ScoreDocument.FileName));
        parsed.RootElement.GetProperty("engine").GetProperty("version").GetString().ShouldBe(PinnedVersion);
    }

    [Fact]
    public async Task A_build_reporting_its_pin_records_no_drift()
    {
        // The control for the row above: without it, an HRN009 emitted unconditionally would pass.
        using SyntheticRepo repo = Repo();
        repo.WriteEntry(Id, SyntheticRepo.IdenticalPair);
        repo.WriteCompetitorLock(Manifest(Pin(Fake, PinnedVersion)));

        (int exit, _, string stderr) = await Run(
            repo, Fake, (pin, render) => new FakeCompetitor(repo, pin, render, PinnedVersion));

        exit.ShouldBe(Program.ExitPass, stderr);
        stderr.ShouldNotContain("HRN009");
    }

    [Fact]
    public async Task The_drift_check_happens_before_the_competitor_renders_anything()
    {
        // "At adapter start-up" is FS-13 §6 rule 3's wording and it is load-bearing: a check made
        // from what a conversion reported would have measured an unverified build already.
        using SyntheticRepo repo = Repo();
        repo.WriteEntry(Id, SyntheticRepo.IdenticalPair);
        repo.WriteCompetitorLock(Manifest(Pin(Fake, PinnedVersion)));

        var order = new List<string>();
        (int exit, _, string stderr) = await Run(
            repo,
            Fake,
            (pin, render) => new FakeCompetitor(repo, pin, render, reportedVersion: "7.2.4", observed: order));

        exit.ShouldBe(Program.ExitPass, stderr);
        order.ShouldBe(["version", "convert"], ignoreOrder: false);
    }

    [Fact]
    public async Task An_adapter_whose_name_is_not_its_pins_is_refused()
    {
        // A factory that answered with somebody else's adapter would file one product's figures
        // under another's pin, and a scoreboard has no way to notice.
        using SyntheticRepo repo = Repo();
        repo.WriteEntry(Id, SyntheticRepo.IdenticalPair);
        repo.WriteCompetitorLock(Manifest(Pin(Fake, PinnedVersion)));

        (int exit, string stdout, string stderr) = await Run(
            repo,
            Fake,
            (pin, render) => new FakeCompetitor(repo, pin, render, PinnedVersion, name: "something-else"));

        exit.ShouldBe(Program.ExitInfrastructure);
        stdout.ShouldBeEmpty();
        stderr.ShouldContain("identifies itself as 'something-else " + PinnedVersion + "'");
        repo.Renders.ShouldBe(0);
    }

    [Fact]
    public async Task An_adapter_whose_version_is_not_its_pins_is_refused()
    {
        // The other half of the same identity, and the one that matters to the document: FS-13 §6
        // rule 3 makes `Version` what score.json records, so an adapter answering with anything but
        // its pin would write a benchmark figure under a build the manifest never named — and,
        // unlike a drift, silently, because HRN009 compares the pin against what the build REPORTED
        // and would see no disagreement at all.
        using SyntheticRepo repo = Repo();
        repo.WriteEntry(Id, SyntheticRepo.IdenticalPair);
        repo.WriteCompetitorLock(Manifest(Pin(Fake, PinnedVersion)));

        (int exit, string stdout, string stderr) = await Run(
            repo,
            Fake,
            (pin, render) => new FakeCompetitor(repo, pin, render, PinnedVersion, version: "9.9.9"));

        exit.ShouldBe(Program.ExitInfrastructure);
        stdout.ShouldBeEmpty();
        stderr.ShouldContain("identifies itself as '" + Fake + " 9.9.9'");
        stderr.ShouldNotContain("HRN009");
        repo.Renders.ShouldBe(0);
    }

    [Fact]
    public async Task An_unsigned_rubric_refuses_a_competitor_run_exactly_as_it_refuses_an_engine_one()
    {
        // A competitor result over a corpus file is a fidelity result. The gate is inside ScoreRun
        // and ahead of everything, so it needs no second implementation here — this row is what
        // says the competitor path really goes through it.
        using SyntheticRepo repo = Repo(signed: false);
        repo.WriteEntry(Id, SyntheticRepo.IdenticalPair);
        repo.WriteCompetitorLock(Manifest(Pin(Fake, PinnedVersion)));

        (int exit, string stdout, string stderr) = await Run(
            repo, Fake, (pin, render) => new FakeCompetitor(repo, pin, render, PinnedVersion));

        exit.ShouldBe(Program.ExitInfrastructure);
        stdout.ShouldContain(Fake + " " + PinnedVersion);
        stderr.ShouldContain("RUBRIC §12");
        repo.Renders.ShouldBe(0, "nothing may be rendered for a corpus file the gate refused");
        Directory.Exists(Path.Combine(repo.Root, "runs")).ShouldBeFalse();
    }

    [Fact]
    public async Task A_manifest_that_will_not_read_is_an_infrastructure_error()
    {
        using SyntheticRepo repo = Repo();
        repo.WriteCompetitorLock("{ \"schemaVersion\": 1, \"notes\": [], \"competitors\": \"nope\" }\n");

        (int exit, string stdout, string stderr) = await Run(repo, Fake, adapters: null);

        exit.ShouldBe(Program.ExitInfrastructure);
        stdout.ShouldBeEmpty();
        stderr.ShouldContain("'competitors' is missing or not an array");
    }

    [Fact]
    public async Task Every_pin_is_resolved_before_any_of_them_scores_anything()
    {
        // A sweep that rendered the first competitor's corpus and then found it could not build the
        // second one's adapter would leave half a benchmark in runs/, and half a benchmark is what
        // a scoreboard would read.
        using SyntheticRepo repo = Repo();
        repo.WriteEntry(Id, SyntheticRepo.IdenticalPair);
        repo.WriteCompetitorLock(Manifest(Pin(Fake, PinnedVersion), Pin("second-fake", "1.0.0")));

        (int exit, string stdout, string stderr) = await Run(
            repo,
            name: null,
            (pin, render) => string.Equals(pin.Name, Fake, StringComparison.Ordinal)
                ? new FakeCompetitor(repo, pin, render, PinnedVersion)
                : null);

        exit.ShouldBe(Program.ExitInfrastructure);
        stdout.ShouldBeEmpty("the first leg must not have run");
        stderr.ShouldContain("'second-fake' is pinned but this build has no adapter for it");
        repo.Renders.ShouldBe(0);
        Directory.Exists(Path.Combine(repo.Root, "runs")).ShouldBeFalse();
    }

    [Fact]
    public async Task Every_pinned_competitor_runs_when_no_name_narrows_the_sweep()
    {
        // Two legs, two run directories, two verdicts. Also the OPEN-28 mitigation in use: FS-13
        // §1.2 keys runs/ on the version alone, so what tells the two apart in the log is the line
        // naming each competitor and its pin before its own verdict lines.
        using SyntheticRepo repo = Repo();
        repo.WriteEntry(Id, SyntheticRepo.IdenticalPair);
        repo.WriteCompetitorLock(Manifest(Pin(Fake, PinnedVersion), Pin("second-fake", "1.0.0")));

        (int exit, string stdout, string stderr) = await Run(
            repo, name: null, (pin, render) => new FakeCompetitor(repo, pin, render, pin.Version));

        exit.ShouldBe(Program.ExitPass, stderr);
        repo.Renders.ShouldBe(2);

        stdout.ShouldContain(Fake + " " + PinnedVersion);
        stdout.ShouldContain("second-fake 1.0.0");

        foreach (string version in new[] { PinnedVersion, "1.0.0" })
        {
            ScoreSchema.Validate(repo.Read(version, Id, ScoreDocument.FileName), Id).ShouldBeNull();
        }
    }

    [Fact]
    public async Task A_leg_that_fails_its_gate_is_not_swallowed_by_a_leg_that_passed()
    {
        // The second competitor writes something that is not a PDF, so step 2 cannot rasterise it:
        // HRN004, error severity, exit 1 for that leg. A sweep that reported the first leg's pass
        // would be publishing a clean benchmark over a run that failed.
        using SyntheticRepo repo = Repo();
        repo.WriteEntry(Id, SyntheticRepo.IdenticalPair);
        repo.WriteCompetitorLock(Manifest(Pin(Fake, PinnedVersion), Pin("broken-fake", "1.0.0")));

        (int exit, string stdout, string stderr) = await Run(
            repo,
            name: null,
            (pin, render) => new FakeCompetitor(
                repo,
                pin,
                render,
                pin.Version,
                broken: !string.Equals(pin.Name, Fake, StringComparison.Ordinal)));

        exit.ShouldBe(Program.ExitGateFailure);
        stderr.ShouldContain("HRN004");

        // And the first leg still ran and still reported: the sweep is not abandoned at the first
        // leg that fails, because each competitor's figure is a separate result.
        stdout.ShouldContain(Fake + " " + PinnedVersion);
        stdout.ShouldContain("broken-fake 1.0.0");
        repo.Renders.ShouldBe(2);
    }

    /// <summary>A synthetic repository under the profile FS-13 §6 rule 5 fixes competitor runs to.</summary>
    private static SyntheticRepo Repo(bool signed = true) =>
        new(signed, profile: CompetitorRun.Profile);

    /// <summary>Runs the verb over one synthetic repository.</summary>
    /// <remarks>
    /// <paramref name="adapters"/> is <c>CompetitorRun.Adapters</c>' own shape: the pin, and the
    /// render options of the corpus file about to be scored — null for the start-up probe, which
    /// runs before any file is in hand.
    /// </remarks>
    private static async Task<(int Exit, string Stdout, string Stderr)> Run(
        SyntheticRepo repo,
        string? name,
        Func<CompetitorPin, CandidateRenderOptions?, ICompetitorAdapter?>? adapters)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        int exit = await CompetitorRun.ExecuteAsync(
            repo.Root,
            repo.Config(),
            () => (repo.CorpusRoot, "corpus"),
            new CompetitorRun.Options(name),
            stdout,
            stderr,
            adapters);

        return (exit, SyntheticRepo.Normalise(stdout), SyntheticRepo.Normalise(stderr));
    }

    /// <summary>A manifest pinning the given rows, in the committed file's shape.</summary>
    private static string Manifest(params string[] pins) =>
        "{\n"
            + "  \"schemaVersion\": 1,\n"
            + "  \"notes\": [\"synthetic manifest for a harness self-test\"],\n"
            + "  \"competitors\": [\n" + string.Join(",\n", pins) + "\n  ]\n"
            + "}\n";

    /// <summary>One <c>docker</c> pin row.</summary>
    private static string Pin(string name, string version) =>
        "    {\n"
            + "      \"name\": \"" + name + "\",\n"
            + "      \"version\": \"" + version + "\",\n"
            + "      \"distribution\": \"docker\",\n"
            + "      \"imageDigest\": \"sha256:" + new string('a', 64) + "\",\n"
            + "      \"licenceRef\": \"legal/benchmark-clearance.md#" + name + "\"\n"
            + "    }";

    /// <summary>
    /// A competitor adapter that renders nothing: it copies the committed pair's candidate half,
    /// which is the whole of what FS-13 §3 step 1 owes the rest of the pipeline.
    /// </summary>
    /// <remarks>
    /// <para>The version it reports is a constructor argument and its pinned version comes from the
    /// pin, so the two can be made to disagree — which is the only way FS-13 §6 rule 3's drift check
    /// can be exercised without a competitor build, and the reason no competitor build is needed.</para>
    /// <para><paramref name="render"/> is null for the start-up probe and this file's options for a
    /// render, exactly as <c>CompetitorRun.Adapters</c> describes; it folds into
    /// <see cref="CacheIdentity"/> because a real adapter's would have to.</para>
    /// </remarks>
    private sealed class FakeCompetitor(
        SyntheticRepo repo,
        CompetitorPin pin,
        CandidateRenderOptions? render,
        string reportedVersion,
        string? name = null,
        string? version = null,
        List<string>? observed = null,
        bool broken = false)
        : ICompetitorAdapter
    {
        public string Name => name ?? pin.Name;

        public string Version => version ?? pin.Version;

        public string CacheIdentity =>
            "fake:" + pin.Name + ":" + pin.Version + ":"
                + (render is null ? "probe" : render.Culture + ":" + render.FontProfileName);

        public Task<string> ReportedVersionAsync(CancellationToken ct)
        {
            observed?.Add("version");
            return Task.FromResult(reportedVersion);
        }

        public Task<AdapterResult> ConvertAsync(string xlsxPath, string pdfOutPath, CancellationToken ct)
        {
            observed?.Add("convert");
            repo.CountRender();

            // `broken` writes a document step 2 cannot rasterise, which is the cheapest way to make
            // one leg of a sweep fail its gate while another passes. The exit code stays 0: a
            // competitor that reported success and produced an unreadable file is exactly the shape
            // HRN004 exists for, and an exit code would have stopped the run at step 1 instead.
            if (broken)
            {
                File.WriteAllText(pdfOutPath, "not a PDF, and pdfium will say so");
            }
            else
            {
                File.Copy(SyntheticRepo.Fixture(repo.Pair, SyntheticRepo.CandidatePdf), pdfOutPath, overwrite: true);
            }

            // The reported version, deliberately: a document that carries the pin has to get it from
            // FS-13 §6 rule 3's rule rather than from what step 1 happened to hand back.
            return Task.FromResult(new AdapterResult(0, Name, reportedVersion, null, string.Empty));
        }
    }
}
