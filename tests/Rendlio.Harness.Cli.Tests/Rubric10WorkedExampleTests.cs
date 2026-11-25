using System.Globalization;
using System.Text.Json;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// RUBRIC §10's worked example, reproduced end to end through FS-13 §5's export.
/// </summary>
/// <remarks>
/// <para><strong>Four assertions, because §10 makes four claims.</strong> It grades one file on the
/// measurements it lists, twice more on counterfactuals, and once over a corpus of 120 files — and
/// all four are prose until something has to reproduce them. The three verdicts come out of
/// <c>spec/fixtures/HARNESS/harness-worked-example/</c>'s committed <c>score.json</c> documents,
/// aggregated by the real verb; the corpus arithmetic comes out of a synthetic 120-file run built
/// to §10's own shape.</para>
/// <para><strong>Nothing here re-implements the rubric.</strong> The committed documents state
/// measurements and a verdict, and <see cref="ScoreSchema"/> — which the export applies to every
/// document it reads — is what decides whether that verdict is RUBRIC §6's answer to those
/// measurements. A fixture whose band did not follow from its own findings is refused by the verb
/// rather than believed by it, so these rows cannot pass by agreeing with a wrong fixture.</para>
/// <para><strong>And §10's numbers are read back out of §10.</strong>
/// <see cref="The_fragments_cardinals_are_the_ones_the_rubric_states"/> parses the rubric's own
/// sentences, so a rubric edit and a fixture edit have to land in one change and neither side can
/// be "corrected" alone — the discipline this repo applies to every machine-parsed doc cardinal.</para>
/// <para><strong>Nothing here scores a corpus file.</strong> The synthetic repository attests a
/// signature that is true of its own temp directory and of nothing else; the committed
/// <c>spec/harness-config.yaml</c> still records <c>signedDate: null</c>, which <c>ConfigTests</c>
/// holds against RUBRIC §12's blank rows.</para>
/// </remarks>
public sealed class Rubric10WorkedExampleTests
{
    /// <summary>FS-13 §Fixtures row 18. Spelled here rather than reached across a project
    /// reference: this suite deliberately does not reference tests/Rendlio.Harness (its csproj says
    /// why), so it names the tree the way HonestFlaggingFixtureTests names its four rows — and
    /// HarnessFixtureManifestTests is what holds the directory to FS-13 §Fixtures' table.</summary>
    private const string Fixture = "harness-worked-example";

    /// <summary>The fixture's expectation fragment.</summary>
    private const string FragmentFile = "expected.benchmarks.json";

    /// <summary>Its three prepared score documents, in RUBRIC §10's order.</summary>
    private static readonly string[] Scores =
        ["base.score.json", "counterfactual-1.score.json", "counterfactual-2.score.json"];

    /// <summary>RUBRIC §10's profile — its `ofl-only` clause plays no part in the example.</summary>
    private const string Profile = "ms-fonts";

    /// <summary>RUBRIC §10's own file.</summary>
    private const string CorpusId = "PUB-0113";

    /// <summary>The instant every export below is told it ran at.</summary>
    private static readonly DateTimeOffset Now = new(2026, 9, 9, 2, 45, 0, TimeSpan.Zero);

    /// <summary>The tag every synthetic M1-only file carries. Milestone M1 in the registry.</summary>
    private const string M1Tag = "F-NUM-locale";

    /// <summary>The tag that takes a file out of RUBRIC §7.1's denominator. Milestone M4.</summary>
    private const string BeyondTag = "F-STY-fills-gradient";

    /// <summary>One world of the worked example: a committed score document and its verdict.</summary>
    /// <returns>One case per <c>worlds[]</c> entry of the fixture's fragment.</returns>
    public static TheoryData<string, string, string, bool, int, int, int> Worlds()
    {
        var data = new TheoryData<string, string, string, bool, int, int, int>();

        foreach (JsonElement world in Fragment().GetProperty("worlds").EnumerateArray())
        {
            data.Add(
                world.GetProperty("score").GetString()!,
                world.GetProperty("rubric").GetString()!,
                world.GetProperty("band").GetString()!,
                world.GetProperty("acceptable").GetBoolean(),
                world.GetProperty("criticals").GetInt32(),
                world.GetProperty("majors").GetInt32(),
                world.GetProperty("minors").GetInt32());
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Worlds))]
    public void A_world_of_the_worked_example_aggregates_to_the_band_the_rubric_gives_it(
        string score,
        string rubric,
        string band,
        bool acceptable,
        int criticals,
        int majors,
        int minors)
    {
        using var repo = new SyntheticRepo(signed: true, profile: Profile);
        repo.WriteEntry(
            CorpusId,
            SyntheticRepo.IdenticalPair,
            oracle: false,
            features: [M1Tag, "F-LAY-titles", "F-CF-data-bar"]);
        repo.WriteScore(CorpusId, Committed(score));

        (int exit, string stdout, string stderr) = repo.Export(Now);

        exit.ShouldBe(Program.ExitPass, rubric + " — " + stderr);
        stdout.ShouldContain("1 file aggregated");

        JsonElement profile = Profiles(repo).GetProperty(Profile);

        // The band count first: §10's claim is about one file, so exactly one band is non-zero and
        // the other three are, which a row asserting the letter alone would not see.
        foreach (string letter in (string[])["A", "B", "C", "D"])
        {
            profile.GetProperty("bands").GetProperty(letter).GetInt32().ShouldBe(
                string.Equals(letter, band, StringComparison.Ordinal) ? 1 : 0,
                rubric + ": bands." + letter);
        }

        profile.GetProperty("acceptablePct").GetDouble().ShouldBe(acceptable ? 100.0 : 0.0, rubric);

        JsonElement row = profile.GetProperty("perFile").EnumerateArray().Single();
        row.GetProperty("id").GetString().ShouldBe(CorpusId);
        row.GetProperty("band").GetString().ShouldBe(band, rubric);
        row.GetProperty("acceptable").GetBoolean().ShouldBe(acceptable, rubric);
        row.GetProperty("criticals").GetInt32().ShouldBe(criticals, rubric);
        row.GetProperty("majors").GetInt32().ShouldBe(majors, rubric);
        row.GetProperty("minors").GetInt32().ShouldBe(minors, rubric);

        // §10's file carries three M1 tags, so RUBRIC §7.1 puts it in the denominator whatever its
        // band — which is the half of §7 the three worlds are a fixed point of: the denominator is
        // about the tags and the numerator about the verdict.
        row.GetProperty("g1").GetBoolean().ShouldBeTrue(rubric);
        JsonElement g1 = profile.GetProperty("g1");
        g1.GetProperty("denominator").GetInt32().ShouldBe(1, rubric);
        g1.GetProperty("acceptable").GetInt32().ShouldBe(acceptable ? 1 : 0, rubric);
        g1.GetProperty("pct").GetDouble().ShouldBe(acceptable ? 100.0 : 0.0, rubric);
    }

    [Fact]
    public void The_three_worlds_are_the_three_score_documents_the_fixture_commits()
    {
        // A self-check for the theory above: a fragment that lost a world would assert two thirds of
        // §10 and pass, and a document nothing named would sit in the tree unread.
        string[] named =
        [
            .. Fragment().GetProperty("worlds").EnumerateArray()
                .Select(world => world.GetProperty("score").GetString()!),
        ];

        named.ShouldBe(Scores, ignoreOrder: false);
    }

    [Fact]
    public void The_g1_arithmetic_of_the_rubric_is_the_one_a_120_file_corpus_produces()
    {
        JsonElement expected = Fragment().GetProperty("g1");

        using SyntheticRepo repo = Corpus(
            expected.GetProperty("corpusFiles").GetInt32(),
            expected.GetProperty("denominator").GetInt32(),
            expected.GetProperty("acceptable").GetInt32());

        (int exit, _, string stderr) = repo.Export(Now);
        exit.ShouldBe(Program.ExitPass, stderr);

        JsonElement g1 = Profiles(repo).GetProperty(Profile).GetProperty("g1");

        g1.GetProperty("denominator").GetInt32().ShouldBe(expected.GetProperty("denominator").GetInt32());
        g1.GetProperty("acceptable").GetInt32().ShouldBe(expected.GetProperty("acceptable").GetInt32());

        // 89/97 is 91.7525…, and RUBRIC §10 publishes 91.8. The rounding is the document's, done
        // once, so the evidence pack copies this field rather than rounding it a second time.
        g1.GetProperty("pct").GetDouble().ShouldBe(expected.GetProperty("pct").GetDouble());
    }

    [Fact]
    public void The_other_files_are_the_honest_flagging_population_and_all_pass()
    {
        JsonElement expected = Fragment().GetProperty("g1");
        int total = expected.GetProperty("corpusFiles").GetInt32();
        int denominator = expected.GetProperty("denominator").GetInt32();
        int others = expected.GetProperty("otherFiles").GetInt32();

        // §10's own arithmetic, restated so the fragment cannot carry three numbers that do not add
        // up: "the other 23 files" is what is left when the denominator is taken out of the corpus.
        others.ShouldBe(total - denominator);

        using SyntheticRepo repo = Corpus(total, denominator, expected.GetProperty("acceptable").GetInt32());

        (int exit, _, string stderr) = repo.Export(Now);
        exit.ShouldBe(Program.ExitPass, stderr);

        JsonElement honesty = Profiles(repo).GetProperty(Profile).GetProperty("honestFlagging");

        // RUBRIC §8's population is the files with a non-empty O(f) — which is exactly the ones §7.3
        // excludes from the denominator, and not the whole corpus.
        honesty.GetProperty("files").GetInt32().ShouldBe(others);
        honesty.GetProperty("pass").GetInt32().ShouldBe(others);
        honesty.GetProperty("pct").GetDouble().ShouldBe(100.0);
    }

    [Fact]
    public void One_honest_flagging_miss_among_the_others_takes_the_percentage_off_100()
    {
        // "one miss blocks the gate" — §10's last clause. The aggregate cannot block anything, so
        // what it owes is a number that stops reading as 100: a row that only asserted the clean
        // case would pass over an export that counted nobody.
        JsonElement expected = Fragment().GetProperty("g1");
        int total = expected.GetProperty("corpusFiles").GetInt32();
        int denominator = expected.GetProperty("denominator").GetInt32();
        int others = total - denominator;

        using SyntheticRepo repo = Corpus(
            total,
            denominator,
            expected.GetProperty("acceptable").GetInt32(),
            missId: Id(total));

        (int exit, _, string stderr) = repo.Export(Now);
        exit.ShouldBe(Program.ExitPass, stderr);

        JsonElement honesty = Profiles(repo).GetProperty(Profile).GetProperty("honestFlagging");

        honesty.GetProperty("files").GetInt32().ShouldBe(others);
        honesty.GetProperty("pass").GetInt32().ShouldBe(others - 1);
        honesty.GetProperty("pct").GetDouble().ShouldNotBe(100.0);

        JsonElement row = Profiles(repo).GetProperty(Profile).GetProperty("perFile").EnumerateArray()
            .Single(file => string.Equals(file.GetProperty("id").GetString(), Id(total), StringComparison.Ordinal));

        row.GetProperty("honestFlagging").GetString().ShouldBe(BenchmarkAggregation.HonestyFail);
    }

    [Fact]
    public void The_fragments_cardinals_are_the_ones_the_rubric_states()
    {
        string rubric = File
            .ReadAllText(Path.Combine(TestCorpus.RepoRoot, "docs", "RUBRIC.md"))
            .Replace("\r\n", "\n", StringComparison.Ordinal);

        string g1 = Sentence(rubric, "G1 arithmetic example:");
        JsonElement expected = Fragment().GetProperty("g1");

        foreach (string key in (string[])["corpusFiles", "denominator", "acceptable", "otherFiles"])
        {
            g1.ShouldContain(
                expected.GetProperty(key).GetInt32().ToString(CultureInfo.InvariantCulture),
                Case.Sensitive,
                "RUBRIC §10's G1 sentence no longer states the fragment's `" + key + "`.");
        }

        g1.ShouldContain(
            expected.GetProperty("pct").GetDouble().ToString("0.0", CultureInfo.InvariantCulture),
            Case.Sensitive,
            "RUBRIC §10 publishes the percentage it computes; the fragment must publish the same one.");

        // And the three verdicts, against the three sentences §10 states them in.
        JsonElement[] worlds = [.. Fragment().GetProperty("worlds").EnumerateArray()];

        Sentence(rubric, "Verdict:").ShouldContain("band " + worlds[0].GetProperty("band").GetString());
        Sentence(rubric, "Counterfactual 1:").ShouldContain(
            "band " + worlds[1].GetProperty("band").GetString());
        Sentence(rubric, "Counterfactual 2:").ShouldContain(
            "band " + worlds[2].GetProperty("band").GetString());

        Sentence(rubric, "Verdict:").ShouldContain(
            Counts(worlds[0]),
            Case.Sensitive,
            "RUBRIC §10's verdict line states the three counts the base world's fragment carries.");
        Sentence(rubric, "Counterfactual 2:").ShouldContain(
            worlds[2].GetProperty("majors").GetInt32().ToString(CultureInfo.InvariantCulture) + " MAJOR");
    }

    [Fact]
    public void The_committed_documents_name_the_rubric_version_the_document_states()
    {
        // The one field of a score.json that is a run's own rather than a measurement (FS-13 §3.1),
        // and the export refuses a tree whose scores name a version docs/RUBRIC.md does not state.
        // A rubric bump re-signs the rubric (RUBRIC §12) and these three documents are re-scored
        // under it in the same change; this is where that becomes a red rather than a surprise.
        string version = RubricDocument.Version(TestCorpus.RepoRoot).Version.ShouldNotBeNull();

        foreach (string score in Scores)
        {
            using var document = JsonDocument.Parse(Committed(score));

            document.RootElement.GetProperty("rubricVersion").GetString().ShouldBe(
                version,
                score + " names a rubric version docs/RUBRIC.md does not state.");
            document.RootElement.GetProperty("corpusId").GetString().ShouldBe(CorpusId, score);
            document.RootElement.GetProperty("fontProfile").GetString().ShouldBe(Profile, score);
        }
    }

    [Fact]
    public void The_sidecars_tags_are_all_m1_and_are_the_areas_the_fragment_names()
    {
        // The fragment says PUB-0113 is in §7.1's denominator and lands in three perArea buckets.
        // Both are properties of the committed registry, so both are re-derived from it rather than
        // asserted: a milestone move in spec/features.yaml has to redden here.
        CorpusMeta meta = CorpusMetaReader
            .Read(File.ReadAllText(Path.Combine(Directory, "meta.yaml")))
            .Meta
            .ShouldNotBeNull();

        HonestFlaggingPolicy policy = HonestFlaggingPolicy
            .Load(TestCorpus.RepoRoot, SyntheticRepo.Release)
            .Policy
            .ShouldNotBeNull();

        JsonElement fragment = Fragment();

        meta.Id.ShouldBe(fragment.GetProperty("corpusId").GetString());
        BenchmarkAggregation.InG1Denominator(meta.Features, policy.MilestoneOf).ShouldBe(
            fragment.GetProperty("inG1Denominator").GetBoolean());

        string[] areas =
        [
            .. meta.Features
                .Select(BenchmarkAggregation.AreaOf)
                .OfType<string>()
                .Distinct(StringComparer.Ordinal),
        ];

        areas.ShouldBe(
            [.. fragment.GetProperty("areas").EnumerateArray().Select(area => area.GetString()!)],
            ignoreOrder: true);
    }

    /// <summary>
    /// A synthetic corpus in RUBRIC §10's shape: <paramref name="total"/> files, of which
    /// <paramref name="denominator"/> carry only M1 tags and <paramref name="acceptable"/> of those
    /// render acceptably.
    /// </summary>
    /// <param name="total">The corpus size.</param>
    /// <param name="denominator">How many files are tagged M1 only.</param>
    /// <param name="acceptable">How many of those render acceptably.</param>
    /// <param name="missId">
    /// One of the files outside the denominator whose compat report says <c>rendered</c> rather than
    /// one of RUBRIC §8's three, or null for a corpus that passes §8 everywhere.
    /// </param>
    /// <returns>The repository, which the caller disposes.</returns>
    private static SyntheticRepo Corpus(int total, int denominator, int acceptable, string? missId = null)
    {
        var repo = new SyntheticRepo(signed: true, profile: Profile);
        string version = repo.RubricVersion;

        for (int index = 1; index <= total; index++)
        {
            string id = Id(index);
            bool inDenominator = index <= denominator;

            repo.WriteEntry(
                id,
                SyntheticRepo.IdenticalPair,
                oracle: false,
                features: inDenominator ? [M1Tag] : [M1Tag, BeyondTag]);

            repo.WriteScore(
                id,
                inDenominator && index > acceptable
                    ? SyntheticScores.BandD(id, Profile, version)
                    : SyntheticScores.BandA(id, Profile, version));

            if (!inDenominator)
            {
                // RUBRIC §8: every tag beyond the release under test must be in the report as
                // approximated / unsupported / skipped with count >= 1. `rendered` is the status §8
                // names as excluded, which is how one file misses.
                repo.WriteReport(
                    id,
                    SyntheticScores.Report(
                        BeyondTag,
                        string.Equals(id, missId, StringComparison.Ordinal) ? "rendered" : "unsupported"));
            }
        }

        return repo;
    }

    /// <summary>The corpus id of the nth synthetic file.</summary>
    private static string Id(int index) =>
        "PUB-" + index.ToString("0000", CultureInfo.InvariantCulture);

    /// <summary>The counts RUBRIC §10's verdict line states, in its own words.</summary>
    private static string Counts(JsonElement world) => string.Create(
        CultureInfo.InvariantCulture,
        $"{world.GetProperty("criticals").GetInt32()} CRITICAL, "
            + $"{world.GetProperty("majors").GetInt32()} MAJOR, "
            + $"{world.GetProperty("minors").GetInt32()} MINOR");

    /// <summary>The paragraph of a document that opens with a marker, self-checking on the marker.</summary>
    private static string Sentence(string document, string marker)
    {
        int at = document.IndexOf(marker, StringComparison.Ordinal);
        at.ShouldBeGreaterThan(-1, "docs/RUBRIC.md §10 no longer carries a '" + marker + "' line.");

        int end = document.IndexOf('\n', at);
        return end < 0 ? document[at..] : document[at..end];
    }

    /// <summary>The two profiles of one written aggregate.</summary>
    private static JsonElement Profiles(SyntheticRepo repo)
    {
        using var document = JsonDocument.Parse(
            repo.ReadBenchmark(ExportBenchmarksRun.LatestFileName));

        return document.RootElement.GetProperty("profiles").Clone();
    }

    /// <summary>One committed document of FS-13 §Fixtures row 18.</summary>
    private static string Committed(string fileName) =>
        File.ReadAllText(Path.Combine(Directory, fileName));

    /// <summary>The fixture directory.</summary>
    private static string Directory =>
        Path.Combine(TestCorpus.RepoRoot, "spec", "fixtures", "HARNESS", Fixture);

    /// <summary>The committed expectation fragment.</summary>
    private static JsonElement Fragment()
    {
        using var document = JsonDocument.Parse(
            File.ReadAllText(Path.Combine(Directory, FragmentFile)));

        return document.RootElement.Clone();
    }
}
