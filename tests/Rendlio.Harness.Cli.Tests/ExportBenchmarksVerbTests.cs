using System.Globalization;
using System.Text.Json;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// FS-13 §7's <c>harness export-benchmarks</c>: the rubric-signature gate in front of it, §5.2's
/// document behind it, and the §1.6 rule about whose ids may appear in one.
/// </summary>
/// <remarks>
/// <para><strong>Nothing here produces an aggregate over a corpus file.</strong> The refusal rows run
/// against a synthetic repository with the attestation removed, which is the only place the
/// signature refusal is still reachable: RUBRIC §12 was signed on 2026-11-27 (RE-1144), so the
/// committed configuration clears that gate. Every row that DRIVES the verb runs against a
/// synthetic repository whose attestation is true of its own temp directory and of nothing else —
/// the arrangement <c>ScoreVerbTests</c> uses, and for the same reason: it is the only view of the
/// export that exists on a repository with no scored corpus.</para>
/// <para><strong>Four rows read the committed tree instead, and read only.</strong> A synthetic
/// repository proves the verb; it says nothing about the bytes in <c>data/benchmarks/</c>, which
/// reached the tree by <c>git add</c> and are what FS-13 §5.1 points a scoreboard reader at. Since
/// 2026-12-04 there is a published aggregate to hold — so the README's own claim about the tree,
/// the pointer against the dated file it copies, FS-13 §1.6 over the ids that circulate, and the
/// population against <c>spec/corpus-baseline.json</c> are asserted where they can actually
/// fail.</para>
/// <para>RUBRIC §10's own worked example is <see cref="Rubric10WorkedExampleTests"/>. This suite is
/// the verb's mechanics: what it writes, what it refuses, and what it may not name.</para>
/// </remarks>
public sealed class ExportBenchmarksVerbTests
{
    private const string Profile = SyntheticRepo.DefaultProfile;
    private const string Tag = "F-NUM-locale";

    /// <summary>
    /// The engine a competitor row is built from.
    /// </summary>
    /// <remarks>
    /// <c>tools/competitors.lock.json</c>'s own worked row, which that file says is never a pin:
    /// FS-13 <c>OPEN-6</c>'s legal review has cleared no product, and a real name here would be a
    /// benchmark of it by another route.
    /// </remarks>
    private const string Competitor = "example-suite";

    /// <summary>Its version — FS-13 §6 rule 3's pin, as a competitor's score records it.</summary>
    private const string CompetitorVersion = "0.0.0";

    /// <summary>The instant most rows are told the export ran at.</summary>
    private static readonly DateTimeOffset Now = new(2026, 9, 9, 2, 45, 0, TimeSpan.Zero);

    /// <summary><see cref="Now"/>'s date, which names the dated artefact.</summary>
    private const string Today = "2026-09-09";

    [Fact]
    public void The_verb_refuses_a_run_tree_while_the_rubric_is_unsigned()
    {
        // The refusal is checked before the corpus root, before the registry and before a document
        // is opened, which is why a machine with no corpus checkout would still see it. Driven on a
        // synthetic repository because the committed config has been signed since RE-1144; what a
        // real invocation gets today is the empty-tree refusal two rows down.
        // The one thing ahead of it is the tree walk, whose own question is which documents the run
        // would read; the gate needs that list, and an empty tree has a better answer of its own.
        using SyntheticRepo repo = Repo(signed: false);
        Score(repo, "PUB-0001");

        (int exit, string stdout, string stderr) = repo.Export(Now);

        exit.ShouldBe(Program.ExitInfrastructure);
        stdout.ShouldBeEmpty();
        stderr.ShouldContain("rubric.signedDate in spec/harness-config.yaml");
        stderr.ShouldContain("RUBRIC §12");
        File.Exists(repo.BenchmarkFile(ExportBenchmarksRun.LatestFileName)).ShouldBeFalse();
    }

    [Fact]
    public void An_empty_run_tree_is_an_infrastructure_error_and_never_a_clean_scoreboard()
    {
        using SyntheticRepo repo = Repo();

        (int exit, string stdout, string stderr) = repo.Export(Now);

        exit.ShouldBe(Program.ExitInfrastructure);
        stdout.ShouldBeEmpty();
        stderr.ShouldContain("there is nothing to aggregate");
    }

    [Fact]
    public void An_empty_run_tree_answers_before_the_gate_does_and_the_docs_say_so()
    {
        // The ordering both refusals' prose turns on, asserted rather than described. The tree walk
        // precedes the gate and has to — the gate is handed the list of documents the run would read,
        // and the walk is what produces it — so a repository with no runs/ tree answers with the
        // empty-tree refusal even while RUBRIC §12 is unsigned. That is the answer a developer gets
        // typing the verb in a checkout, because §1.2 git-ignores runs/; the row above is the same
        // fact on a signed repository, and neither alone shows which refusal wins when both apply.
        using SyntheticRepo repo = Repo(signed: false);

        (int exit, string stdout, string stderr) = repo.Export(Now);

        exit.ShouldBe(Program.ExitInfrastructure);
        stdout.ShouldBeEmpty();
        stderr.ShouldContain("there is nothing to aggregate");
        stderr.ShouldNotContain("rubric.signedDate", Case.Sensitive);
    }

    [Fact]
    public void Both_artefacts_are_written_and_hold_the_same_bytes()
    {
        using SyntheticRepo repo = Repo();
        Score(repo, "PUB-0001");

        (int exit, string stdout, string stderr) = repo.Export(Now);

        exit.ShouldBe(Program.ExitPass, stderr);
        stdout.ShouldContain(Today + ".json");

        // latest.json is a copy and not a summary: two documents that could say different things
        // about one run are two runs as far as any reader is concerned.
        repo.ReadBenchmark(ExportBenchmarksRun.LatestFileName)
            .ShouldBe(repo.ReadBenchmark(Today + ExportBenchmarksRun.Extension));
    }

    [Fact]
    public void A_later_run_names_the_prior_one_and_leaves_its_file_alone()
    {
        using SyntheticRepo repo = Repo();
        Score(repo, "PUB-0001");

        repo.Export(Now).Exit.ShouldBe(Program.ExitPass);
        string first = repo.ReadBenchmark(Today + ExportBenchmarksRun.Extension);

        var tomorrow = new DateTimeOffset(2026, 9, 10, 2, 45, 0, TimeSpan.Zero);
        repo.Export(tomorrow).Exit.ShouldBe(Program.ExitPass);

        // The evidence pack's two consecutive runs are walkable from the files: the newer names the
        // older, and the older is byte-for-byte what it was.
        Run(repo, "2026-09-10").GetProperty("previous").GetString().ShouldBe(Today);
        repo.ReadBenchmark(Today + ExportBenchmarksRun.Extension).ShouldBe(first);
        repo.ReadBenchmark(ExportBenchmarksRun.LatestFileName)
            .ShouldBe(repo.ReadBenchmark("2026-09-10" + ExportBenchmarksRun.Extension));
    }

    [Fact]
    public void The_first_run_in_a_tree_names_no_prior_one()
    {
        using SyntheticRepo repo = Repo();
        Score(repo, "PUB-0001");

        repo.Export(Now).Exit.ShouldBe(Program.ExitPass);

        JsonElement run = Run(repo, Today);
        run.GetProperty("date").GetString().ShouldBe(Today);

        // Null rather than its own date: a run that named itself as its predecessor would make a
        // chain of one look like a chain of two.
        run.GetProperty("previous").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public void A_re_run_of_one_date_does_not_become_its_own_predecessor()
    {
        using SyntheticRepo repo = Repo();
        Score(repo, "PUB-0001");

        repo.Export(Now).Exit.ShouldBe(Program.ExitPass);
        repo.Export(Now).Exit.ShouldBe(Program.ExitPass);

        Run(repo, Today).GetProperty("previous").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public void The_document_carries_section_5_2s_fields_in_section_5_2s_order()
    {
        using SyntheticRepo repo = Repo();
        Score(repo, "PUB-0001");
        repo.Export(Now).Exit.ShouldBe(Program.ExitPass);

        using var document = JsonDocument.Parse(
            repo.ReadBenchmark(ExportBenchmarksRun.LatestFileName));

        document.RootElement.EnumerateObject().Select(property => property.Name).ShouldBe(
            [
                "schemaVersion",
                "generatedAtUtc",
                "engine",
                "oracle",
                "rubricVersion",
                "run",
                "profiles",
                "competitors",
            ],
            ignoreOrder: false);

        document.RootElement.GetProperty("schemaVersion").GetInt32()
            .ShouldBe(BenchmarkAggregation.SchemaVersion);
        document.RootElement.GetProperty("generatedAtUtc").GetString().ShouldBe("2026-09-09T02:45:00Z");
        document.RootElement.GetProperty("engine").GetProperty("version").GetString()
            .ShouldBe(SyntheticRepo.EngineVersion);
        document.RootElement.GetProperty("oracle").GetProperty("excelBuild").GetString()
            .ShouldBe(SyntheticRepo.Build);
        document.RootElement.GetProperty("oracle").GetProperty("channel").GetString()
            .ShouldBe(SyntheticRepo.Channel);
        document.RootElement.GetProperty("rubricVersion").GetString().ShouldBe(repo.RubricVersion);

        // FS-13 §6's block is present and empty, which is a consequence rather than a placeholder:
        // tools/competitors.lock.json pins nothing (OPEN-6) and no adapter exists.
        document.RootElement.GetProperty("competitors").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public void Both_font_profiles_are_present_even_when_only_one_ran()
    {
        // URS ENG-22: the scoreboard shows both side by side. A profile that scored nothing says so
        // with zero files rather than by being absent, which is what stops a reader from mistaking
        // "not run" for "not published".
        using SyntheticRepo repo = Repo();
        Score(repo, "PUB-0001");
        repo.Export(Now).Exit.ShouldBe(Program.ExitPass);

        JsonElement profiles = Profiles(repo);

        profiles.EnumerateObject().Select(property => property.Name).ShouldBe(
            HarnessConfigReader.KnownFontProfiles,
            ignoreOrder: false);

        JsonElement absent = profiles.GetProperty(
            HarnessConfigReader.KnownFontProfiles.Single(name =>
                !string.Equals(name, Profile, StringComparison.Ordinal)));

        absent.GetProperty("files").GetInt32().ShouldBe(0);
        absent.GetProperty("acceptablePct").ValueKind.ShouldBe(JsonValueKind.Null);
        absent.GetProperty("g1").GetProperty("pct").ValueKind.ShouldBe(JsonValueKind.Null);
        absent.GetProperty("honestFlagging").GetProperty("pct").ValueKind.ShouldBe(JsonValueKind.Null);
        absent.GetProperty("perFile").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public void Per_area_carries_the_thirteen_registry_areas_in_the_fs00_order()
    {
        using SyntheticRepo repo = Repo();
        Score(repo, "PUB-0001");
        repo.Export(Now).Exit.ShouldBe(Program.ExitPass);

        JsonElement perArea = Profiles(repo).GetProperty(Profile).GetProperty("perArea");

        // A fixed key set, in FS-00 §7's order, held against the registry's own declaration of that
        // vocabulary rather than against a list restated here: an area is added to this document by
        // the FS-00 change that adds it there, and by nothing else.
        perArea.EnumerateObject().Select(property => property.Name).ShouldBe(
            DeclaredAreas(),
            ignoreOrder: false);

        // The one area the file is tagged in, and one it is not: an area with no tagged file has no
        // percentage rather than 0 %, the rule honestFlagging.pct already states one level down.
        perArea.GetProperty("NUM").GetProperty("files").GetInt32().ShouldBe(1);
        perArea.GetProperty("NUM").GetProperty("acceptablePct").GetDouble().ShouldBe(100.0);
        perArea.GetProperty("CHT").GetProperty("files").GetInt32().ShouldBe(0);
        perArea.GetProperty("CHT").GetProperty("acceptablePct").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public void A_confidential_file_is_counted_and_never_named()
    {
        // FS-13 §1.6 and §5.3: aggregates may include confidential files "only as counts inside
        // aggregate percentages, never per-file rows".
        using SyntheticRepo repo = Repo();
        Score(repo, "PUB-0001");
        Score(repo, "CNF-0001", CorpusScanner.ConfidentialTierDirectory);

        (int exit, string stdout, string stderr) = repo.Export(Now);

        exit.ShouldBe(Program.ExitPass, stderr);

        JsonElement profile = Profiles(repo).GetProperty(Profile);
        profile.GetProperty("files").GetInt32().ShouldBe(2);
        profile.GetProperty("bands").GetProperty("A").GetInt32().ShouldBe(2);
        profile.GetProperty("g1").GetProperty("denominator").GetInt32().ShouldBe(2);

        profile.GetProperty("perFile").EnumerateArray()
            .Select(row => row.GetProperty("id").GetString())
            .ShouldBe(["PUB-0001"], ignoreOrder: false);

        // And the guard's own reading of the same rule, over the bytes and over the verdict.
        repo.ReadBenchmark(ExportBenchmarksRun.LatestFileName)
            .ShouldNotContain(ConfidentialIsolation.IdPrefix, Case.Sensitive);
        stdout.ShouldNotContain(ConfidentialIsolation.IdPrefix, Case.Sensitive);
    }

    [Fact]
    public void A_confidential_id_that_reached_a_per_file_row_aborts_the_run()
    {
        // The synthetic breach: a CNF- id in the PUBLIC tier, which is the one arrangement that
        // gets a confidential id past the tier filter and into a per-file row. FS-13 §1.6 makes that
        // an isolation breach whatever produced it, and the guard is on the way out — over the bytes
        // about to be written — precisely so that it does not depend on the composer being right.
        using SyntheticRepo repo = Repo();
        Score(repo, "CNF-0001", CorpusScanner.PublicTierDirectory);

        ConfidentialIsolationException breach =
            Should.Throw<ConfidentialIsolationException>(() => repo.Export(Now));

        breach.Reference.ShouldBe("CNF-0001");
        breach.Destination.ShouldContain(ExportBenchmarksRun.DirectoryRelativePath);

        // And nothing reached the disk: the guard runs before the write, not after it.
        Directory.Exists(Path.GetDirectoryName(repo.BenchmarkFile(ExportBenchmarksRun.LatestFileName))!)
            .ShouldBeFalse();
    }

    [Fact]
    public void A_run_tree_holding_two_engine_versions_is_refused()
    {
        // FS-13 OPEN-32's documented fallback. §5.2 gives the aggregate one engine.version, and the
        // fail-closed direction is the one that cannot publish a figure nobody can reproduce.
        //
        // This row is the half the guard could always see: the two runs differ in the FIELD as well
        // as in the directory. The half it could not is the row below, and it is the one that
        // happened — so read the two together, because this one passed while the defect was live.
        using SyntheticRepo repo = Repo();
        Score(repo, "PUB-0001");

        repo.WriteEntry("PUB-0002", SyntheticRepo.IdenticalPair, oracle: false, features: [Tag]);
        repo.WriteScore(
            "PUB-0002",
            SyntheticScores.Render(
                "PUB-0002",
                Profile,
                repo.RubricVersion,
                new EngineInfo(SyntheticRepo.EngineName, "0.0.1-other")),
            version: "0.0.1-other");

        (int exit, string stdout, string stderr) = repo.Export(Now);

        exit.ShouldBe(Program.ExitInfrastructure);
        stdout.ShouldBeEmpty();
        stderr.ShouldContain("OPEN-32");
        stderr.ShouldContain(SyntheticRepo.EngineVersion);
        stderr.ShouldContain("0.0.1-other");
    }

    [Fact]
    public void A_run_tree_holding_two_builds_of_one_engine_version_is_refused()
    {
        // The case OPEN-32's refusal was written for and could not see, measured on the rig on
        // 2026-12-04 and recorded in the unpublished fidelity note first-score §9. FS-13 §1.2
        // keys runs/ on <engineVersion> and the harness files a run under what the binary reported —
        // build metadata and all, `1.0.0+<sha>` — while the document's engine.version is the
        // informational product version, `1.0.0`, which every build of one release shares. So two
        // builds are two DIRECTORIES and one STRING, and a guard reading the string published a
        // population drawn from three commits under a single version.
        //
        // Nothing here differs in the field: both documents say SyntheticRepo.EngineVersion, exactly
        // as two builds of 1.0.0 both say 1.0.0. The only difference is the segment.
        const string OtherBuild = SyntheticRepo.EngineVersion + "+2f0b7c1e9a";

        using SyntheticRepo repo = Repo();
        Score(repo, "PUB-0001");

        repo.WriteEntry("PUB-0002", SyntheticRepo.IdenticalPair, oracle: false, features: [Tag]);
        repo.WriteScore(
            "PUB-0002",
            SyntheticScores.BandA("PUB-0002", Profile, repo.RubricVersion),
            version: OtherBuild);

        (int exit, string stdout, string stderr) = repo.Export(Now);

        exit.ShouldBe(Program.ExitInfrastructure);
        stdout.ShouldBeEmpty();
        stderr.ShouldContain("OPEN-32");

        // Both DIRECTORY segments, which is what the fallback's "naming both" has to mean here: the
        // field is one value and naming it twice would tell an operator nothing about what to move.
        stderr.ShouldContain("runs/" + SyntheticRepo.EngineVersion + "/");
        stderr.ShouldContain("runs/" + OtherBuild + "/");

        // And each beside the field its own documents carry, segment first: the token
        // tests/Rendlio.Harness.Cli/README.md §12 promises when it says the refusal "names each
        // directory beside the field its documents carry". These two lines hold the message and not
        // the comparison. A build key cut to the segment alone still refuses this tree and still
        // names both directories, so the two lines above pass it, and only these see the field go.
        stderr.ShouldContain(
            "runs/" + SyntheticRepo.EngineVersion + "/ (engine.version " + SyntheticRepo.EngineVersion + ")");
        stderr.ShouldContain("runs/" + OtherBuild + "/ (engine.version " + SyntheticRepo.EngineVersion + ")");

        File.Exists(repo.BenchmarkFile(ExportBenchmarksRun.LatestFileName)).ShouldBeFalse();
    }

    [Fact]
    public void A_file_scored_under_both_font_profiles_is_one_score_in_each_and_never_a_duplicate()
    {
        // The arrangement of every tree FS-13 §4.2's nightly writes: rule 1 scores both §2.5
        // profiles, so one build files each corpus id twice, once under each profile segment. That
        // is one score in each of two populations, which URS ENG-22 publishes side by side, and not
        // two scores of one, so OPEN-32's duplicate refusal keys on the profile as well as on the
        // engine and the id. A key cut down to (engine, id) would refuse every aggregate of such a
        // tree, and no other row here holds one id under both profiles: this row is the profile half
        // of that key, as A_competitors_scores_make_a_competitor_row_and_never_a_profile_one is its
        // engine half.
        //
        // A different band on each side, so a profile that counted the other's document would show.
        string other = HarnessConfigReader.KnownFontProfiles.Single(name =>
            !string.Equals(name, Profile, StringComparison.Ordinal));

        using var repo = new SyntheticRepo(signed: true, profile: Profile, secondProfile: other);
        Score(repo, "PUB-0001");
        repo.WriteScore(
            "PUB-0001",
            SyntheticScores.BandD("PUB-0001", other, repo.RubricVersion),
            profile: other);

        (int exit, _, string stderr) = repo.Export(Now);

        exit.ShouldBe(Program.ExitPass, stderr);

        JsonElement profiles = Profiles(repo);
        JsonElement own = profiles.GetProperty(Profile);
        JsonElement second = profiles.GetProperty(other);

        own.GetProperty("files").GetInt32().ShouldBe(1);
        own.GetProperty("bands").GetProperty("A").GetInt32().ShouldBe(1);
        own.GetProperty("bands").GetProperty("D").GetInt32().ShouldBe(0);
        PerFile(own).ShouldBe(["PUB-0001 A"], ignoreOrder: false);

        second.GetProperty("files").GetInt32().ShouldBe(1);
        second.GetProperty("bands").GetProperty("A").GetInt32().ShouldBe(0);
        second.GetProperty("bands").GetProperty("D").GetInt32().ShouldBe(1);
        PerFile(second).ShouldBe(["PUB-0001 D"], ignoreOrder: false);

        static string[] PerFile(JsonElement results) =>
        [
            .. results.GetProperty("perFile").EnumerateArray().Select(row =>
                row.GetProperty("id").GetString() + " " + row.GetProperty("band").GetString()),
        ];
    }

    [Fact]
    public void A_run_filed_under_its_build_metadata_aggregates_and_publishes_the_documents_version()
    {
        // The shape of every tree a real `score` run writes, and of no other row in this class: the
        // run is filed under the version the binary reported, `1.0.0+<sha>`, and every document in
        // it says `1.0.0`. So segment and field DIFFER on every real tree, where every one-run tree
        // above files its documents under the very string they carry. OPEN-32's build guard compares
        // the pair, and this row holds it to the reading that keeps it a guard and not a wall: one
        // segment and one field are one run however unlike the two strings are, so the tree
        // aggregates. And §5.2's engine.version is the documents' field — the guard reads the
        // segment to tell builds apart and never publishes it, so the build metadata reaches no byte
        // of the aggregate.
        const string Filed = SyntheticRepo.EngineVersion + "+2f0b7c1e9a";

        using SyntheticRepo repo = Repo();
        foreach (string id in (string[])["PUB-0001", "PUB-0002"])
        {
            repo.WriteEntry(id, SyntheticRepo.IdenticalPair, oracle: false, features: [Tag]);
            repo.WriteScore(id, SyntheticScores.BandA(id, Profile, repo.RubricVersion), version: Filed);
        }

        (int exit, _, string stderr) = repo.Export(Now);

        exit.ShouldBe(Program.ExitPass, stderr);

        string aggregate = repo.ReadBenchmark(ExportBenchmarksRun.LatestFileName);
        using var document = JsonDocument.Parse(aggregate);

        document.RootElement.GetProperty("engine").GetProperty("version").GetString()
            .ShouldBe(SyntheticRepo.EngineVersion);
        document.RootElement.GetProperty("profiles").GetProperty(Profile).GetProperty("files")
            .GetInt32().ShouldBe(2);
        aggregate.ShouldNotContain("2f0b7c1e9a", Case.Sensitive);
    }

    [Fact]
    public void A_competitor_scored_twice_over_one_file_is_refused_and_never_counted_twice()
    {
        // OPEN-32's de-duplication is one rule over every engine, keyed on the engine rather than
        // scoped to the engine under test, and that is what holds a competitor's population to one
        // score per file and profile as §5's amendment states it. The shape is a competitor whose
        // FS-13 §6 rule 3 pin moved between two benchmarks: §1.2 keys runs/ on the version, so the
        // second benchmark is a second segment beside the first, and the build guard — scoped to the
        // engine under test, because a competitor's version is its pin — has nothing to say about
        // it. This refusal is then all that stands between that tree and a competitor row that
        // counts the file twice.
        const string Repinned = "0.0.1";

        using SyntheticRepo repo = Repo();
        Score(repo, "PUB-0001");

        foreach (string version in (string[])[CompetitorVersion, Repinned])
        {
            repo.WriteScore(
                "PUB-0001",
                SyntheticScores.Render(
                    "PUB-0001",
                    Profile,
                    repo.RubricVersion,
                    new EngineInfo(Competitor, version)),
                version: version);
        }

        (int exit, string stdout, string stderr) = repo.Export(Now);

        exit.ShouldBe(Program.ExitInfrastructure);
        stdout.ShouldBeEmpty();
        stderr.ShouldContain("OPEN-32");
        stderr.ShouldContain("more than one score for the same file and profile");

        // The competitor's two documents and not the engine under test's one: the key carries the
        // engine, so the product's score of the same file is one score of a population of its own.
        string tail = "/" + Profile + "/PUB-0001/" + ScoreDocument.FileName;
        stderr.ShouldContain("runs/" + CompetitorVersion + tail);
        stderr.ShouldContain("runs/" + Repinned + tail);
        stderr.ShouldNotContain("runs/" + SyntheticRepo.EngineVersion + "/", Case.Sensitive);

        File.Exists(repo.BenchmarkFile(ExportBenchmarksRun.LatestFileName)).ShouldBeFalse();
    }

    [Fact]
    public void A_score_that_fails_its_own_schema_check_writes_no_aggregate()
    {
        // HRN010 over the bytes. A percentage over a population one file short of the run is a
        // number nobody can attribute, so the whole export is withheld rather than the file dropped.
        using SyntheticRepo repo = Repo();
        Score(repo, "PUB-0001");
        repo.WriteEntry("PUB-0002", SyntheticRepo.IdenticalPair, oracle: false, features: [Tag]);
        repo.WriteScore(
            "PUB-0002",
            SyntheticScores.BandA("PUB-0002", Profile, repo.RubricVersion)
                .Replace("\"band\": \"A\"", "\"band\": \"C\"", StringComparison.Ordinal));

        (int exit, string stdout, string stderr) = repo.Export(Now);

        exit.ShouldBe(Program.ExitGateFailure);
        stdout.ShouldBeEmpty();
        stderr.ShouldContain("HRN010");
        stderr.ShouldContain("no aggregate was written");
        File.Exists(repo.BenchmarkFile(ExportBenchmarksRun.LatestFileName)).ShouldBeFalse();
    }

    [Fact]
    public void A_scored_id_the_corpus_does_not_hold_writes_no_aggregate()
    {
        using SyntheticRepo repo = Repo();
        Score(repo, "PUB-0001");
        repo.WriteScore("PUB-0002", SyntheticScores.BandA("PUB-0002", Profile, repo.RubricVersion));

        (int exit, _, string stderr) = repo.Export(Now);

        exit.ShouldBe(Program.ExitGateFailure);
        stderr.ShouldContain("HRN005");
        stderr.ShouldContain("PUB-0002");
        File.Exists(repo.BenchmarkFile(ExportBenchmarksRun.LatestFileName)).ShouldBeFalse();
    }

    [Fact]
    public void A_tag_no_registry_entry_declares_writes_no_aggregate()
    {
        // FS-13 §1.3 rule 3's own code. Its milestone is unknown, so the file is neither inside
        // RUBRIC §7.1's denominator nor outside it, and one typo would otherwise move it.
        //
        // The tag carries an area token FS-00 §7 does not declare, which is ConfidentialIsolationTests'
        // spelling for the same case: gen-features' REG001 scans this tree for id-shaped references,
        // and a well-formed-but-absent id in a test would fail that gate rather than this one.
        using SyntheticRepo repo = Repo();
        repo.WriteEntry(
            "PUB-0001",
            SyntheticRepo.IdenticalPair,
            oracle: false,
            features: ["F-BOGUS-nope"]);
        repo.WriteScore("PUB-0001", SyntheticScores.BandA("PUB-0001", Profile, repo.RubricVersion));

        (int exit, _, string stderr) = repo.Export(Now);

        exit.ShouldBe(Program.ExitGateFailure);
        stderr.ShouldContain("HRN006");
        File.Exists(repo.BenchmarkFile(ExportBenchmarksRun.LatestFileName)).ShouldBeFalse();
    }

    [Fact]
    public void A_score_measured_against_another_build_writes_no_aggregate()
    {
        // FS-13 §2.4 step 5 has the scoreboard record which build a published score used; HRN003 is
        // the code for a build that is not the pinned one.
        using SyntheticRepo repo = Repo();
        repo.WriteEntry("PUB-0001", SyntheticRepo.IdenticalPair, oracle: false, features: [Tag]);
        repo.WriteScore(
            "PUB-0001",
            SyntheticScores.Render(
                "PUB-0001",
                Profile,
                repo.RubricVersion,
                engine: null,
                oracle: new OracleInfo("16.0.20228.20190", "CC")));

        (int exit, _, string stderr) = repo.Export(Now);

        exit.ShouldBe(Program.ExitGateFailure);
        stderr.ShouldContain("HRN003");
        stderr.ShouldContain("16.0.20228.20190-CC");
    }

    [Fact]
    public void A_score_computed_under_another_rubric_version_is_refused()
    {
        using SyntheticRepo repo = Repo();
        repo.WriteEntry("PUB-0001", SyntheticRepo.IdenticalPair, oracle: false, features: [Tag]);
        repo.WriteScore("PUB-0001", SyntheticScores.BandA("PUB-0001", Profile, "9.9.9"));

        (int exit, _, string stderr) = repo.Export(Now);

        exit.ShouldBe(Program.ExitInfrastructure);
        stderr.ShouldContain("9.9.9");
        stderr.ShouldContain(RubricDocument.RelativePath);
    }

    [Fact]
    public void The_walk_reads_only_the_score_documents_of_a_profile_directory()
    {
        // FS-13 §1.2 puts two other things under runs/: the re-baseline review of §2.4 step 3 and
        // the text-extraction store. Neither has a §2.5 profile where a profile goes, and a walk
        // that took every third-level directory would aggregate a review report as a score.
        using SyntheticRepo repo = Repo();
        Score(repo, "PUB-0001");

        repo.WriteScore("PUB-0001", "not a score document", profile: "rebaseline-pair", version: "rebaseline");
        repo.WriteScore(
            "PUB-0001",
            "not a score document either",
            profile: "PUB-0001",
            version: TextExtractionStore.DirectoryName);

        (int exit, _, string stderr) = repo.Export(Now);

        exit.ShouldBe(Program.ExitPass, stderr);
        Profiles(repo).GetProperty(Profile).GetProperty("files").GetInt32().ShouldBe(1);
    }

    [Fact]
    public void The_per_file_row_carries_the_honest_flagging_reading_the_scoring_verb_prints()
    {
        using SyntheticRepo repo = Repo();

        // Three files: one with no obligation, one that meets its obligation, one that does not.
        Score(repo, "PUB-0001");
        Obliged(repo, "PUB-0002", "unsupported");
        Obliged(repo, "PUB-0003", "rendered");

        (int exit, _, string stderr) = repo.Export(Now);
        exit.ShouldBe(Program.ExitPass, stderr);

        JsonElement profile = Profiles(repo).GetProperty(Profile);
        var rows = profile.GetProperty("perFile").EnumerateArray()
            .ToDictionary(row => row.GetProperty("id").GetString()!, row => row, StringComparer.Ordinal);

        rows["PUB-0001"].GetProperty("honestFlagging").ValueKind.ShouldBe(JsonValueKind.Null);
        rows["PUB-0002"].GetProperty("honestFlagging").GetString()
            .ShouldBe(BenchmarkAggregation.HonestyPass);
        rows["PUB-0003"].GetProperty("honestFlagging").GetString()
            .ShouldBe(BenchmarkAggregation.HonestyFail);

        // The aggregate counts RUBRIC §8's own population — files with a non-empty O(f) — and not
        // the corpus: PUB-0001 has no obligation and is outside it.
        JsonElement honesty = profile.GetProperty("honestFlagging");
        honesty.GetProperty("files").GetInt32().ShouldBe(2);
        honesty.GetProperty("pass").GetInt32().ShouldBe(1);
        honesty.GetProperty("pct").GetDouble().ShouldBe(50.0);

        // And the file outside the denominator is out of G1, which is §7.3 as §7.1's consequence.
        rows["PUB-0001"].GetProperty("g1").GetBoolean().ShouldBeTrue();
        rows["PUB-0002"].GetProperty("g1").GetBoolean().ShouldBeFalse();
        profile.GetProperty("g1").GetProperty("denominator").GetInt32().ShouldBe(1);
    }

    [Fact]
    public void A_file_with_obligations_and_no_report_is_recorded_and_not_judged()
    {
        // RUBRIC §8's subject is "the compat report produced for f"; there is none, so there is
        // nothing to test and nothing to count — the rule FS-13 §3.1's amendment states for the
        // scoring verb, one level up.
        using SyntheticRepo repo = Repo();
        repo.WriteEntry(
            "PUB-0001",
            SyntheticRepo.IdenticalPair,
            oracle: false,
            features: [Tag, "F-STY-fills-gradient"]);
        repo.WriteScore("PUB-0001", SyntheticScores.BandA("PUB-0001", Profile, repo.RubricVersion));

        (int exit, _, string stderr) = repo.Export(Now);
        exit.ShouldBe(Program.ExitPass, stderr);

        JsonElement profile = Profiles(repo).GetProperty(Profile);

        profile.GetProperty("perFile").EnumerateArray().Single()
            .GetProperty("honestFlagging").GetString()
            .ShouldBe(BenchmarkAggregation.HonestyNotTested);

        // A population that was measured and one that was never read give the same percentage and
        // mean opposite things, so the unread file is out of the denominator and the percentage is
        // absent rather than 0.
        profile.GetProperty("honestFlagging").GetProperty("files").GetInt32().ShouldBe(0);
        profile.GetProperty("honestFlagging").GetProperty("pct").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public void Two_exports_of_one_run_tree_write_identical_bytes()
    {
        using SyntheticRepo repo = Repo();
        Score(repo, "PUB-0001");
        Score(repo, "PUB-0002");

        repo.Export(Now).Exit.ShouldBe(Program.ExitPass);
        string first = repo.ReadBenchmark(ExportBenchmarksRun.LatestFileName);

        repo.Export(Now).Exit.ShouldBe(Program.ExitPass);

        first.ShouldBe(repo.ReadBenchmark(ExportBenchmarksRun.LatestFileName));
    }

    [Fact]
    public void A_later_export_of_the_day_writes_when_a_number_moved_and_only_then()
    {
        // FS-13 §5's canonical form: everything but generatedAtUtc is a pure function of the run tree. So a second
        // export of a day over the same tree has nothing to say, and the file that is committed stays as it is.
        using SyntheticRepo repo = Repo();
        Score(repo, "PUB-0001");

        repo.Export(Now).Exit.ShouldBe(Program.ExitPass);
        string morning = repo.ReadBenchmark(ExportBenchmarksRun.LatestFileName);

        var evening = new DateTimeOffset(2026, 9, 9, 21, 15, 0, TimeSpan.Zero);
        repo.Export(evening).Exit.ShouldBe(Program.ExitPass);

        repo.ReadBenchmark(ExportBenchmarksRun.LatestFileName).ShouldBe(morning);
        repo.ReadBenchmark(Today + ExportBenchmarksRun.Extension).ShouldBe(morning);

        Score(repo, "PUB-0002");
        repo.Export(evening).Exit.ShouldBe(Program.ExitPass);
        repo.ReadBenchmark(ExportBenchmarksRun.LatestFileName).ShouldContain("\"generatedAtUtc\": \"2026-09-09T21:15:00Z\"");
        repo.ReadBenchmark(Today + ExportBenchmarksRun.Extension)
            .ShouldBe(repo.ReadBenchmark(ExportBenchmarksRun.LatestFileName));
    }

    [Fact]
    public async Task The_scoreboard_carries_the_state_the_scores_were_taken_on_and_none_of_a_branch_is_written()
    {
        using SyntheticRepo repo = Repo();
        repo.WriteEntry("PUB-0001", SyntheticRepo.IdenticalPair, features: [Tag]);
        var branch = new MainState(null, "not here", null);
        var onMain = new MainState("a1cc8675", null, null);

        await repo.Score(main: branch);
        (int exit, _, string stderr) = repo.Export(Now, branch);
        exit.ShouldBe(Program.ExitInfrastructure);
        stderr.ShouldContain("harness export-benchmarks: not here\n");
        (exit, _, stderr) = repo.Export(Now, onMain);
        exit.ShouldBe(Program.ExitInfrastructure, "main is checked out now, and the scores are still the branch's");
        stderr.ShouldContain("were not taken on main");
        Directory.Exists(Path.Combine(repo.Root, "data", "benchmarks")).ShouldBeFalse();

        await repo.Score(main: onMain);
        repo.Export(Now, branch).Exit.ShouldBe(Program.ExitPass, "main has moved since, and the scores are main's");
        Run(repo, Today).GetProperty("state").GetString().ShouldBe("a1cc8675");
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void An_export_is_the_same_under_any_culture(string culture)
    {
        // de-DE swaps the decimal separator, which is what an unrounded or non-invariantly formatted
        // percentage would show; tr-TR maps `i` to `İ`, which is what a non-ordinal comparison of a
        // profile name or a feature id would show.
        string invariant = Exported(CultureInfo.InvariantCulture);
        string localised = Exported(CultureInfo.GetCultureInfo(culture));

        localised.ShouldBe(invariant);

        static string Exported(CultureInfo culture)
        {
            CultureInfo previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = culture;

                using SyntheticRepo repo = Repo();
                Score(repo, "PUB-0001");
                Score(repo, "PUB-0002");
                repo.WriteScore("PUB-0002", SyntheticScores.BandD("PUB-0002", Profile, repo.RubricVersion));

                (int exit, string stdout, _) = repo.Export(Now);
                exit.ShouldBe(Program.ExitPass);

                return stdout + repo.ReadBenchmark(ExportBenchmarksRun.LatestFileName);
            }
            finally
            {
                CultureInfo.CurrentCulture = previous;
            }
        }
    }

    [Fact]
    public void A_percentage_is_rounded_once_to_one_decimal()
    {
        // RUBRIC §10 publishes 89/97 as 91.8 %, and the evidence pack copies this field. Two files of
        // three is 66.666…, which is the shortest run that shows the rounding at all.
        using SyntheticRepo repo = Repo();
        Score(repo, "PUB-0001");
        Score(repo, "PUB-0002");
        Score(repo, "PUB-0003");
        repo.WriteScore("PUB-0003", SyntheticScores.BandD("PUB-0003", Profile, repo.RubricVersion));

        repo.Export(Now).Exit.ShouldBe(Program.ExitPass);

        Profiles(repo).GetProperty(Profile).GetProperty("acceptablePct").GetDouble().ShouldBe(66.7);
        repo.ReadBenchmark(ExportBenchmarksRun.LatestFileName).ShouldContain("66.7");
    }

    [Fact]
    public void Every_nested_block_carries_its_keys_in_the_declared_order()
    {
        // The root's eight keys are pinned above; §5.2 sketches the blocks under them too, and a
        // rename one level down breaks a scoreboard reading `profiles.<p>.g1.pct` exactly as hard —
        // that field and `honestFlagging.pct` are the two the M1 evidence pack copies. Ordered and
        // not a set: the canonical form data/benchmarks/schema.md documents is the declaration
        // order, so a reorder is a byte change in a document whose determinism is the point.
        using SyntheticRepo repo = Repo();
        Score(repo, "PUB-0001");
        repo.Export(Now).Exit.ShouldBe(Program.ExitPass);

        using var document = JsonDocument.Parse(
            repo.ReadBenchmark(ExportBenchmarksRun.LatestFileName));

        JsonElement root = document.RootElement;

        Keys(root.GetProperty("engine")).ShouldBe(["version"], ignoreOrder: false);
        Keys(root.GetProperty("oracle")).ShouldBe(["excelBuild", "channel"], ignoreOrder: false);
        Keys(root.GetProperty("run")).ShouldBe(["date", "previous", "state"], ignoreOrder: false);

        JsonElement profile = root.GetProperty("profiles").GetProperty(Profile);

        Keys(profile).ShouldBe(
            ["files", "bands", "acceptablePct", "g1", "honestFlagging", "perArea", "perFile"],
            ignoreOrder: false);
        Keys(profile.GetProperty("bands")).ShouldBe(["A", "B", "C", "D"], ignoreOrder: false);
        Keys(profile.GetProperty("g1")).ShouldBe(
            ["denominator", "acceptable", "pct"],
            ignoreOrder: false);
        Keys(profile.GetProperty("honestFlagging")).ShouldBe(
            ["files", "pass", "pct"],
            ignoreOrder: false);
        Keys(profile.GetProperty("perArea").GetProperty("NUM")).ShouldBe(
            ["files", "acceptablePct"],
            ignoreOrder: false);
        Keys(profile.GetProperty("perFile").EnumerateArray().Single()).ShouldBe(
            ["id", "band", "acceptable", "criticals", "majors", "minors", "g1", "honestFlagging"],
            ignoreOrder: false);
    }

    [Fact]
    public void A_competitors_scores_make_a_competitor_row_and_never_a_profile_one()
    {
        // FS-13 §5.2's `competitors: [CompetitorAgg]`, which every other row here sees empty. The
        // split is the engine name each score.json records (§3.1): the engine under test makes
        // `profiles`, every other name makes a row carrying {name, version} over the same shape.
        // Asserted in both directions and with a different band on each side, because a filter that
        // leaked either way would move another product's verdicts into the one number FS-13 §5
        // exists to publish — and a row asserting only that a competitor block exists would not see
        // it.
        //
        // It is also what keeps OPEN-32's two refusals scoped, and both would redden here if they
        // were not: this tree holds two <engineVersion> segments and two scores for one (profile,
        // id), and neither is a second run of the engine under test. A build guard over every
        // segment, or a de-duplication keyed on (profile, id) alone, would refuse §6's own
        // arrangement — which OPEN-32 exempts by construction, because §6 rule 3 makes a
        // competitor's version its pin.
        using SyntheticRepo repo = Repo();
        Score(repo, "PUB-0001");

        // The same corpus file, benchmarked by another engine. FS-13 §6 rule 1 runs a competitor
        // over the same tree and §1.2 keys runs/ on the engine version, so the second document is
        // filed under its own segment; the pin still comes off the product's scores alone.
        repo.WriteScore(
            "PUB-0001",
            SyntheticScores.Render(
                "PUB-0001",
                Profile,
                repo.RubricVersion,
                new EngineInfo(Competitor, CompetitorVersion),
                oracle: null,
                new PipelineFinding(FindingCodes.TextNum, 1, "synthetic competitor finding")),
            version: CompetitorVersion);

        (int exit, string stdout, string stderr) = repo.Export(Now);

        exit.ShouldBe(Program.ExitPass, stderr);

        using var document = JsonDocument.Parse(
            repo.ReadBenchmark(ExportBenchmarksRun.LatestFileName));

        JsonElement root = document.RootElement;

        // §5.2's one engine{version} is the engine under test's, not whichever segment sorted first.
        root.GetProperty("engine").GetProperty("version").GetString()
            .ShouldBe(SyntheticRepo.EngineVersion);

        JsonElement profile = root.GetProperty("profiles").GetProperty(Profile);
        profile.GetProperty("files").GetInt32().ShouldBe(1);
        profile.GetProperty("bands").GetProperty("A").GetInt32().ShouldBe(1);
        profile.GetProperty("bands").GetProperty("D").GetInt32().ShouldBe(0);
        profile.GetProperty("acceptablePct").GetDouble().ShouldBe(100.0);
        profile.GetProperty("perFile").GetArrayLength().ShouldBe(1);

        JsonElement competitor = root.GetProperty("competitors").EnumerateArray().Single();

        Keys(competitor).ShouldBe(["name", "version", "results"], ignoreOrder: false);
        competitor.GetProperty("name").GetString().ShouldBe(Competitor);
        competitor.GetProperty("version").GetString().ShouldBe(CompetitorVersion);

        // The nested block is a ProfileAgg and not a second flattened copy — FS-13 §5's amendment
        // of 2026-11-22 — so a scoreboard reads one shape for a set of measurements.
        JsonElement results = competitor.GetProperty("results");

        Keys(results).ShouldBe(
            ["files", "bands", "acceptablePct", "g1", "honestFlagging", "perArea", "perFile"],
            ignoreOrder: false);
        results.GetProperty("files").GetInt32().ShouldBe(1);
        results.GetProperty("bands").GetProperty("D").GetInt32().ShouldBe(1);
        results.GetProperty("acceptablePct").GetDouble().ShouldBe(0.0);
        results.GetProperty("g1").GetProperty("denominator").GetInt32().ShouldBe(1);
        results.GetProperty("g1").GetProperty("acceptable").GetInt32().ShouldBe(0);
        results.GetProperty("perFile").EnumerateArray().Single()
            .GetProperty("id").GetString().ShouldBe("PUB-0001");
    }

    [Fact]
    public void A_run_tree_holding_only_a_competitors_scores_is_refused()
    {
        // FS-13 §5.2 gives the aggregate one engine{version} and a tree with no Rendlio Sheets score
        // has nothing to put in it. Refused rather than published: two empty profiles printed beside
        // a competitor's numbers read as a fidelity result of zero, which is the opposite of "the
        // engine under test did not run".
        using SyntheticRepo repo = Repo();
        repo.WriteEntry("PUB-0001", SyntheticRepo.IdenticalPair, oracle: false, features: [Tag]);
        repo.WriteScore(
            "PUB-0001",
            SyntheticScores.Render(
                "PUB-0001",
                Profile,
                repo.RubricVersion,
                new EngineInfo(Competitor, CompetitorVersion)),
            version: CompetitorVersion);

        (int exit, string stdout, string stderr) = repo.Export(Now);

        exit.ShouldBe(Program.ExitInfrastructure);
        stdout.ShouldBeEmpty();
        stderr.ShouldContain("engine.version has nothing to name");
        File.Exists(repo.BenchmarkFile(ExportBenchmarksRun.LatestFileName)).ShouldBeFalse();
    }

    [Fact]
    public void A_run_tree_measured_against_two_oracle_builds_is_refused()
    {
        // FS-13 §2.4 step 5 has the scoreboard record which build a published score used, and §5.2
        // gives it one field. HRN003 catches this first when spec/harness-config.yaml pins a
        // baseline. This refusal is the one that holds when it does not: the repo below pins
        // nothing, so HRN003 cannot fire and this is all that stands between two Excel builds and
        // one published number. The committed configuration pinned nothing until 2026-11-27, when
        // RE-1143 registered the rig (ConfigTests) — an unpinned repo is still a shape the verb
        // has to handle, and it is the shape below.
        using var repo = new SyntheticRepo(signed: true, pinned: false, profile: Profile);
        repo.WriteEntry("PUB-0001", SyntheticRepo.IdenticalPair, oracle: false, features: [Tag]);
        repo.WriteScore("PUB-0001", SyntheticScores.BandA("PUB-0001", Profile, repo.RubricVersion));

        repo.WriteEntry("PUB-0002", SyntheticRepo.IdenticalPair, oracle: false, features: [Tag]);
        repo.WriteScore(
            "PUB-0002",
            SyntheticScores.Render(
                "PUB-0002",
                Profile,
                repo.RubricVersion,
                engine: null,
                oracle: new OracleInfo("16.0.20228.20190", "CC")));

        (int exit, string stdout, string stderr) = repo.Export(Now);

        exit.ShouldBe(Program.ExitInfrastructure);
        stdout.ShouldBeEmpty();
        stderr.ShouldContain(SyntheticRepo.Build + "-" + SyntheticRepo.Channel);
        stderr.ShouldContain("16.0.20228.20190-CC");
        stderr.ShouldContain("one field cannot record two");
        File.Exists(repo.BenchmarkFile(ExportBenchmarksRun.LatestFileName)).ShouldBeFalse();
    }

    [Fact]
    public void The_predecessor_is_the_newest_dated_stem_and_never_another_document()
    {
        // latest.json sits in this directory beside the dated files and is not a run; nor is
        // anything else a later change puts here. The lineage §5's amendment records is a chain of
        // nightlies, so a pointer or a note picked up as `previous` would make a chain of one read
        // as a chain of two — the failure the self-predecessor rule closes from the other side, and
        // one the two-export rows cannot see: "latest" sorts above every date, so those rows drop it
        // by the date filter and never reach the stem check.
        using var directory = new TempDirectory();

        foreach (string name in (string[])
            [
                ExportBenchmarksRun.LatestFileName,
                "2026-08-31.json",
                "2026-09-01.json",
                "2025-99-99.json",
                "2026-09-01-rerun.json",
                "0000-notes.json",
            ])
        {
            File.WriteAllText(Path.Combine(directory.Path, name), "{}\n");
        }

        ExportBenchmarksRun.Previous(directory.Path, "2026-09-09").ShouldBe("2026-09-01");

        // And a directory the first run has not created yet is a first run, not a failure.
        ExportBenchmarksRun.Previous(Path.Combine(directory.Path, "absent"), "2026-09-09")
            .ShouldBeNull();
    }

    [Fact]
    public void The_committed_scoreboard_tree_and_its_readme_say_the_same_thing()
    {
        // CIRCULATION, which is the half no gate can reach: a file written by hand, or committed out
        // of a developer's local run tree, is circulated exactly as a published one and meets no
        // verb. Until RE-1144 the rule was "none while RUBRIC §12 is unsigned", and the signature
        // discharged it — leaving this row true of every possible tree and therefore worth nothing.
        //
        // So it is re-aimed at the claim that is now live and can still fail: data/benchmarks/
        // README.md tells a reader the tree is empty, and a tree that stopped being empty while the
        // README still said so would be a published document that is false about itself. Stated as
        // an implication in that direction only, because committing the first dated aggregate is an
        // operator act this row must not block — it must only insist the README moves with it.
        string directory = Path.Combine(TestCorpus.RepoRoot, "data", "benchmarks");

        Directory.Exists(directory).ShouldBeTrue(
            "FS-13 §1.2 commits " + ExportBenchmarksRun.DirectoryRelativePath + "/.");
        File.Exists(Path.Combine(directory, "README.md")).ShouldBeTrue();
        File.Exists(Path.Combine(directory, "schema.md")).ShouldBeTrue();

        // The README's own sentence — what a reader of the scoreboard tree is told about it.
        bool claimsEmpty = File.ReadAllText(Path.Combine(directory, "README.md"))
            .Contains("Nothing is in here yet", StringComparison.Ordinal);

        string[] committed =
        [
            .. Directory.EnumerateFiles(directory, "*" + ExportBenchmarksRun.Extension)
                .Select(Path.GetFileName)
                .OfType<string>()
                .Order(StringComparer.Ordinal),
        ];

        // Non-vacuous today because `claimsEmpty` is true of the committed README: the antecedent
        // holds, so the emptiness really is being asserted. Whoever commits the first aggregate
        // rewrites that heading in the same change and this row lifts by itself.
        (claimsEmpty && committed.Length > 0).ShouldBeFalse(
            ExportBenchmarksRun.DirectoryRelativePath + "/README.md still says nothing is in here "
                + "yet, but the tree holds " + string.Join(", ", committed)
                + ". Publishing an aggregate means rewriting that section in the same change "
                + "(FS-13 §5.1).");
    }

    [Fact]
    public void The_committed_pointer_holds_the_newest_dated_aggregates_own_bytes()
    {
        // The committed half of `Both_artefacts_are_written_and_hold_the_same_bytes`. That row
        // proves the VERB writes one document twice; these bytes reached the tree by `git add`, and
        // the document FS-13 §5.1 points a scoreboard reader at is this one rather than one a
        // synthetic repository produced. A dated file amended without its pointer — or a pointer
        // refreshed from a run whose dated file was never committed — publishes two answers to one
        // question, and nothing runs the verb again before the next reader arrives.
        //
        // Vacuous until 2026-12-04 and not since: the tree carried no dated aggregate at all until
        // RE-1155 published one, so the empty arm below was the whole of this row's reach and is
        // now the branch that never runs.
        string directory = Path.Combine(TestCorpus.RepoRoot, "data", "benchmarks");
        string pointer = Path.Combine(directory, ExportBenchmarksRun.LatestFileName);

        // The verb's own newest-dated-stem walk, so whatever this row calls newest is what the next
        // export chains its `previous` from. The bound is a date no stem can reach, because
        // `Previous` excludes the one it is given so that a re-run is never its own predecessor.
        string? newest = ExportBenchmarksRun.Previous(directory, "9999-12-31");

        if (newest is null)
        {
            File.Exists(pointer).ShouldBeFalse(
                ExportBenchmarksRun.DirectoryRelativePath + "/" + ExportBenchmarksRun.LatestFileName
                    + " is a copy of a dated aggregate (FS-13 §5.1), so one with no dated file beside "
                    + "it points at a run this repository does not carry.");
            return;
        }

        string dated = newest + ExportBenchmarksRun.Extension;
        byte[] published = File.ReadAllBytes(pointer);
        byte[] chained = File.ReadAllBytes(Path.Combine(directory, dated));

        string drift = ExportBenchmarksRun.DirectoryRelativePath + "/"
            + ExportBenchmarksRun.LatestFileName + " is not " + dated + " byte for byte. It is a "
            + "copy and not a summary (FS-13 §5.1): two documents that could say different things "
            + "about one run are two runs as far as any reader is concerned. Re-run "
            + "`harness export-benchmarks`, which writes both, rather than editing either.";

        published.Length.ShouldBe(chained.Length, drift);
        published.SequenceEqual(chained).ShouldBeTrue(drift);
    }

    [Fact]
    public void The_committed_aggregate_names_no_confidential_file()
    {
        // FS-13 §1.6 at the one document that is both committed and published. The rows above hold
        // the verb to it over a synthetic store, which proves what the verb writes; this holds the
        // bytes that circulate. A `CNF-` id in `perFile` is exactly the leak that rule exists to
        // stop, and it would reach a reader with no store and no way to learn what the id names.
        //
        // Counts are a different question and deliberately not asked here: §1.6 admits a
        // confidential file into the percentages, so `profiles.<p>.files` may legitimately exceed
        // the rows below. What it never admits is the id.
        string[] named =
        [
            .. PublishedPerFile()
                .SelectMany(profile => profile.Ids)
                .Where(id => !id.StartsWith("PUB-", StringComparison.Ordinal))
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];

        named.ShouldBeEmpty(
            "FS-13 §1.6 keeps a confidential file out of a published artefact by id. "
                + ExportBenchmarksRun.DirectoryRelativePath + "/"
                + ExportBenchmarksRun.LatestFileName + " names one.");
    }

    [Fact]
    public void Every_file_the_committed_aggregate_scores_is_one_the_nightly_gate_watches()
    {
        // The claim the first score rests on, and the one nothing else reads: the number published
        // in data/benchmarks/ and the rows FS-13 §4.2 rule 2 compares the next run against have to
        // be about the same files. A published row with no baseline row is a figure in the
        // scoreboard that no regression check covers — the next change can make that file worse and
        // the gate has nothing to compare it to, while the percentage it moves stays published.
        //
        // ONE DIRECTION ONLY, and the other is legitimate. §4.2 rule 4 ratchets the baseline on
        // every nightly, and the scoreboard is published on its own cadence, so a baseline holding
        // rows this aggregate predates is the gate covering more than the last publication — which
        // is the system working. Band and criticals are left alone for the same reason: the ratchet
        // moves them, and a row asserting equality would red on the first nightly that improved a
        // file. What cannot drift is membership.
        BandBaseline.Result loaded = BandBaseline.Load(TestCorpus.RepoRoot);

        loaded.Findings.ShouldBeEmpty();
        HashSet<(string Id, string Profile)> watched =
        [
            .. loaded.Document.ShouldNotBeNull().Entries.Select(entry => (entry.FileId, entry.Profile)),
        ];

        foreach ((string profile, string[] ids) in PublishedPerFile())
        {
            string[] ungated =
            [
                .. ids.Where(id => !watched.Contains((id, profile))).Order(StringComparer.Ordinal),
            ];

            ungated.ShouldBeEmpty(
                ExportBenchmarksRun.DirectoryRelativePath + "/"
                    + ExportBenchmarksRun.LatestFileName + " publishes a score for these '" + profile
                    + "' files and " + BandBaseline.RelativePath + " holds no row for them, so FS-13 "
                    + "§4.2 rule 2 has nothing to compare the next run's band against while the "
                    + "percentage they move stays published. The baseline is written from the same "
                    + "score.json documents the aggregate is composed over — re-take both, or say in "
                    + "the change why a published file is not gated.");
        }
    }

    /// <summary>
    /// The ids the committed aggregate publishes a per-file row for, by profile.
    /// </summary>
    /// <remarks>
    /// Read from <c>latest.json</c> rather than from the dated file, because that is the document
    /// FS-13 §5.1 points a reader at;
    /// <see cref="The_committed_pointer_holds_the_newest_dated_aggregates_own_bytes"/> is what makes
    /// the two the same bytes, so a drift is reported there once instead of here three times.
    /// </remarks>
    private static (string Profile, string[] Ids)[] PublishedPerFile()
    {
        string path = Path.Combine(
            TestCorpus.RepoRoot, "data", "benchmarks", ExportBenchmarksRun.LatestFileName);

        File.Exists(path).ShouldBeTrue(
            ExportBenchmarksRun.DirectoryRelativePath + "/" + ExportBenchmarksRun.LatestFileName
                + " is the published scoreboard (FS-13 §5.1) and has been committed since "
                + "2026-12-04. An aggregate is never unpublished — a later run supersedes it.");

        using var document = JsonDocument.Parse(File.ReadAllBytes(path));

        return
        [
            .. document.RootElement
                .GetProperty("profiles")
                .EnumerateObject()
                .Select(profile => (
                    profile.Name,
                    Ids: profile.Value
                        .GetProperty("perFile")
                        .EnumerateArray()
                        .Select(row => row.GetProperty("id").GetString() ?? string.Empty)
                        .ToArray())),
        ];
    }

    [Fact]
    public void The_schema_note_lists_every_field_this_document_writes_in_its_order()
    {
        // The rows above pin the document's keys against lists restated in this file, which leaves
        // the one list a CONSUMER reads unpinned: data/benchmarks/schema.md is the field list, and
        // FS-13 §5's scoreboard is rendered from another repository that has nothing else to read.
        // A field renamed in BenchmarkAggregate.cs and in the two rows above is a green suite and a
        // published note that is false — so the note is read back against the bytes, block by block
        // and in order, since the note states the order and the determinism is the point.
        using SyntheticRepo repo = Repo();
        Score(repo, "PUB-0001");

        // With a competitor, so `CompetitorAgg`'s three fields are read off a row rather than
        // skipped over an empty array — the block the note documents and no other row here fills.
        repo.WriteScore(
            "PUB-0001",
            SyntheticScores.Render(
                "PUB-0001",
                Profile,
                repo.RubricVersion,
                new EngineInfo(Competitor, CompetitorVersion),
                oracle: null),
            version: CompetitorVersion);

        repo.Export(Now).Exit.ShouldBe(Program.ExitPass);

        using var document = JsonDocument.Parse(
            repo.ReadBenchmark(ExportBenchmarksRun.LatestFileName));

        JsonElement root = document.RootElement;
        JsonElement profile = root.GetProperty("profiles").GetProperty(Profile);
        Dictionary<string, string[]> note = SchemaNote();

        Keys(root).ShouldBe(Fields(note, "Top level"), ignoreOrder: false);
        Keys(root.GetProperty("run")).ShouldBe(Fields(note, "run"), ignoreOrder: false);
        Keys(profile).ShouldBe(Fields(note, "ProfileAgg"), ignoreOrder: false);
        Keys(profile.GetProperty("g1")).ShouldBe(Fields(note, "g1"), ignoreOrder: false);
        Keys(profile.GetProperty("honestFlagging")).ShouldBe(
            Fields(note, "honestFlagging"),
            ignoreOrder: false);
        Keys(profile.GetProperty("perFile").EnumerateArray().Single()).ShouldBe(
            Fields(note, "FileRow"),
            ignoreOrder: false);
        Keys(root.GetProperty("competitors").EnumerateArray().Single()).ShouldBe(
            Fields(note, "CompetitorAgg"),
            ignoreOrder: false);

        // `bands` and `perArea` have no block of their own — the note gives them inside a cell, and
        // the row above holds their keys — so their absence here is the note's shape, not a gap.
        note.Keys.ShouldNotContain("bands");
    }

    [Fact]
    public void The_schema_note_names_the_two_profiles_and_the_thirteen_areas_the_document_carries()
    {
        // Two of the note's cells enumerate rather than describe, and an enumeration in prose is the
        // thing that rots: `profiles` names its two keys and `perArea` names all thirteen areas in
        // FS-00 §7's order. Both lists belong to code this suite can reach, so both are read back
        // rather than proof-read — the discipline Per_area_carries_the_thirteen_registry_areas…
        // applies to the document, applied to the note that publishes it.
        string schema = File.ReadAllText(Path.Combine(
            TestCorpus.RepoRoot,
            ExportBenchmarksRun.DirectoryRelativePath.Replace('/', Path.DirectorySeparatorChar),
            "schema.md"));

        foreach (string name in HarnessConfigReader.KnownFontProfiles)
        {
            schema.ShouldContain(
                "\"" + name + "\": ProfileAgg",
                Case.Sensitive,
                "schema.md's `profiles` row no longer names the profile " + name + ".");
        }

        string[] declared = DeclaredAreas();

        schema.ShouldContain(
            string.Join(", ", declared),
            Case.Sensitive,
            "schema.md's `perArea` row no longer lists FS-00 §7's areas in order.");
    }

    /// <summary>
    /// The FS-00 §7 feature areas, in that section's order, as <c>spec/features.yaml</c>'s own header
    /// declares them.
    /// </summary>
    /// <returns>The thirteen area tokens.</returns>
    /// <remarks>
    /// Read from the registry rather than reached for across a project reference: the area list is
    /// <c>tools/gen-features</c>'s <c>RegistryAreas.All</c>, which only the <c>harness</c> assembly
    /// may see, and a list restated here would be a third copy of a vocabulary FS-00 §7 fixes. The
    /// registry's header line is where that vocabulary is written down in the file the harness reads.
    /// </remarks>
    private static string[] DeclaredAreas()
    {
        const string Marker = "AREA ∈ ";

        string header = File
            .ReadAllLines(Path.Combine(TestCorpus.RepoRoot, RepoLocator.RegistryRelativePath))
            .FirstOrDefault(line => line.Contains(Marker, StringComparison.Ordinal))
            ?? throw new InvalidOperationException(
                RepoLocator.RegistryRelativePath + " no longer declares its area vocabulary.");

        string[] areas =
        [
            .. header[(header.IndexOf(Marker, StringComparison.Ordinal) + Marker.Length)..]
                .Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries),
        ];

        // Self-check: a reworded header would otherwise leave the assertion above comparing the
        // document's keys with something shorter and passing over the difference.
        areas.Length.ShouldBe(13, "FS-00 §7 fixes thirteen feature areas: " + header);
        return areas;
    }

    /// <summary>The keys of one JSON object, in the order it carries them.</summary>
    private static string[] Keys(JsonElement element) =>
        [.. element.EnumerateObject().Select(property => property.Name)];

    /// <summary>
    /// <c>data/benchmarks/schema.md</c>'s field tables, by the block each documents.
    /// </summary>
    /// <remarks>
    /// Keyed on the heading with its markers, backticks and trailing " — RUBRIC §n" gloss removed,
    /// so a copy-edit to a heading's prose passes and a renamed block does not.
    /// </remarks>
    private static Dictionary<string, string[]> SchemaNote()
    {
        var blocks = new Dictionary<string, List<string[]>>(StringComparer.Ordinal);
        string heading = string.Empty;

        foreach (string line in File.ReadAllLines(Path.Combine(
            TestCorpus.RepoRoot,
            ExportBenchmarksRun.DirectoryRelativePath.Replace('/', Path.DirectorySeparatorChar),
            "schema.md")))
        {
            if (line.StartsWith('#'))
            {
                heading = line.TrimStart('#').Replace("`", string.Empty, StringComparison.Ordinal)
                    .Split('—', StringSplitOptions.TrimEntries)[0];
                continue;
            }

            if (!line.StartsWith("| ", StringComparison.Ordinal))
            {
                continue;
            }

            string[] cells = MarkdownTables.Cells(line);
            if (!MarkdownTables.IsRule(cells))
            {
                blocks.TryAdd(heading, []);
                blocks[heading].Add(cells);
            }
        }

        // The `field | type | meaning` header of each table is dropped here rather than in the
        // caller: it is the only row whose first cell is not a backticked field name.
        return blocks.ToDictionary(
            block => block.Key,
            block => (string[])
            [
                .. block.Value
                    .Select(cells => MarkdownTables.Quoted(cells[0]))
                    .Where(quoted => quoted.Length == 1)
                    .Select(quoted => quoted[0]),
            ],
            StringComparer.Ordinal);
    }

    /// <summary>One block of that note, self-checking on the heading.</summary>
    private static string[] Fields(Dictionary<string, string[]> note, string block)
    {
        note.TryGetValue(block, out string[]? fields).ShouldBeTrue(
            ExportBenchmarksRun.DirectoryRelativePath + "/schema.md no longer documents `" + block
                + "`. Blocks: " + string.Join(", ", note.Keys) + ".");

        return fields!;
    }

    /// <summary>A synthetic repository with the export's pins and nothing scored yet.</summary>
    private static SyntheticRepo Repo(bool signed = true) =>
        new(signed, profile: Profile);

    /// <summary>Writes one corpus entry and a band-A score for it.</summary>
    private static void Score(SyntheticRepo repo, string id, string tier = CorpusScanner.PublicTierDirectory)
    {
        repo.WriteEntryIn(tier, id, SyntheticRepo.IdenticalPair, oracle: false, features: [Tag]);
        repo.WriteScore(id, SyntheticScores.BandA(id, Profile, repo.RubricVersion));
    }

    /// <summary>Writes an entry carrying a tag beyond the release, with a report that answers it.</summary>
    private static void Obliged(SyntheticRepo repo, string id, string status)
    {
        repo.WriteEntry(
            id,
            SyntheticRepo.IdenticalPair,
            oracle: false,
            features: [Tag, "F-STY-fills-gradient"]);
        repo.WriteScore(id, SyntheticScores.BandA(id, Profile, repo.RubricVersion));
        repo.WriteReport(id, SyntheticScores.Report("F-STY-fills-gradient", status));
    }

    /// <summary>The two profiles of one written aggregate.</summary>
    private static JsonElement Profiles(SyntheticRepo repo)
    {
        using var document = JsonDocument.Parse(
            repo.ReadBenchmark(ExportBenchmarksRun.LatestFileName));

        return document.RootElement.GetProperty("profiles").Clone();
    }

    /// <summary>The lineage block of one dated aggregate.</summary>
    private static JsonElement Run(SyntheticRepo repo, string date)
    {
        using var document = JsonDocument.Parse(
            repo.ReadBenchmark(date + ExportBenchmarksRun.Extension));

        return document.RootElement.GetProperty("run").Clone();
    }
}
