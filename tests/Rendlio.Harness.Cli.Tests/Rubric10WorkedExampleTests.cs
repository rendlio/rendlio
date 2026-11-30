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
/// signature that is true of its own temp directory and of nothing else. The committed config has
/// been signed since RE-1144 and the oracle build pinned since RE-1143, but the <c>ms-fonts</c> font
/// profile is unregistered, so a corpus run is still refused two gates later — and these rows would
/// read the same either way, because none of them names a corpus file.</para>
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

    [Fact]
    public void The_base_world_carries_the_codes_and_the_measurements_section_10_tabulates()
    {
        // §10 grades PUB-0113 on a table of measurements, and every row above asserts only how many
        // findings of each severity came out of it. That leaves the table itself unasserted: a base
        // document carrying two `M-EDGE-DRIFT`s, or an SSIM series of [0.9, 0.9, 0.9], is still
        // 0 CRITICAL / 2 MAJOR / 1 MINOR and still band B, and every row above stays green. So the
        // codes and the numbers are read out of §10's own cells and matched against the committed
        // document — the discipline The_fragments_cardinals_are_the_ones_the_rubric_states applies
        // to the cardinals, applied to the measurements they were computed from.
        MeasuredStep[] steps = Steps();
        MeasuredStep[] graded = [.. steps.Where(step => step.Code is not null)];
        JsonElement world = Fragment().GetProperty("worlds")[0];

        // The table cannot quietly lose a row: §10 grades this file on exactly as many steps as the
        // fragment's own three counts add up to.
        graded.Length.ShouldBe(
            world.GetProperty("criticals").GetInt32()
                + world.GetProperty("majors").GetInt32()
                + world.GetProperty("minors").GetInt32(),
            "RUBRIC §10's table no longer grades the base world's findings.");

        JsonElement document = Document(world.GetProperty("score").GetString()!);
        JsonElement[] findings = [.. document.GetProperty("findings").EnumerateArray()];

        findings.Select(finding => finding.GetProperty("code").GetString()!).ShouldBe(
            [.. graded.Select(step => step.Code!)],
            ignoreOrder: true,
            "base.score.json no longer carries RUBRIC §10's finding codes.");

        foreach (MeasuredStep step in graded)
        {
            // §10's own severity word, its own code, and FindingCodes' code-to-severity table are
            // three statements of one fact; the document is the fourth. Anything but agreement is a
            // fixture that was graded under a rule the rubric does not have.
            string severity = FindingCodes.SeverityOf(step.Code!).ToString();

            step.Severity.ShouldNotBeNull(
                    "RUBRIC §10 grades " + step.Step + " with a severity word.")
                .ShouldBe(severity, StringCompareShould.IgnoreCase);

            Finding(findings, step.Code!).GetProperty("severity").GetString().ShouldBe(severity);
        }

        // §10's header says three pages both sides, and its page-count row measures 3 = 3.
        string[] counted = Numbers(Step(steps, "Page count").Measurement);

        counted.Length.ShouldBe(2, "RUBRIC §10's page-count row no longer states two counts.");
        document.GetProperty("pages").GetProperty("oracle").GetInt32().ShouldBe(Whole(counted[0]));
        document.GetProperty("pages").GetProperty("candidate").GetInt32().ShouldBe(Whole(counted[1]));

        // "Text diff | All tokens match": the row grades nothing, so the document diffs nothing.
        Step(steps, "Text diff").Code.ShouldBeNull();
        document.GetProperty("textDiffs").GetArrayLength().ShouldBe(0);

        // The SSIM series is §10's, value for value and in page order.
        string[] series = Numbers(Step(steps, "SSIM").Measurement);
        double[] tabulated = [.. series.Select(Value)];

        document.GetProperty("ssimPerPage").EnumerateArray().Select(value => value.GetDouble())
            .ShouldBe(tabulated, ignoreOrder: false);

        // And the floor finding names the page §10 puts under §4's floor — derived from the series
        // and from §4's own number rather than transcribed, so a rubric that moved either has to
        // redden here.
        double floor = Value(Numbers(Sentence(Rubric(), "The per-page SSIM floor is"))[0]);
        int[] under =
        [
            .. tabulated.Index().Where(page => page.Item < floor).Select(page => page.Index + 1),
        ];

        under.ShouldHaveSingleItem().ShouldBe(
            Finding(findings, FindingCodes.SsimFloor).GetProperty("page").GetInt32(),
            "RUBRIC §10's SSIM series puts exactly one page under §4's floor.");

        // Each graded row's own measurements, in the detail of the finding that row produced.
        Measured(findings, FindingCodes.SsimFloor, series[under[0] - 1]);
        Measured(findings, FindingCodes.EdgeDrift, Numbers(Step(steps, "Edge drift").Measurement));
        Measured(
            findings,
            FindingCodes.MinorColour,
            Numbers(Step(steps, "CF region (data bars, col G)").Measurement));
    }

    [Fact]
    public void Counterfactual_1_adds_section_10s_own_numeric_token_and_nothing_else()
    {
        // "the same file also renders `12 345,00` as `12345.00`" — the two spellings are the whole
        // content of the counterfactual, and its rule id is what makes the finding CRITICAL. Both
        // are read out of §10's sentence, and the code out of §3.1's table beside it, so neither the
        // rubric nor the fixture can be edited alone.
        string sentence = Sentence(Rubric(), "Counterfactual 1:");
        string[] tokens = MarkdownTables.Quoted(sentence);

        tokens.Length.ShouldBe(2, "RUBRIC §10's counterfactual 1 no longer states two spellings.");

        string code = CodeOfRule(Rule(sentence));
        JsonElement document = Document(
            Fragment().GetProperty("worlds")[1].GetProperty("score").GetString()!);
        JsonElement diff = document.GetProperty("textDiffs").EnumerateArray().ShouldHaveSingleItem();

        diff.GetProperty("kind").GetString().ShouldBe(nameof(TextDiffKind.NumericMismatch));
        diff.GetProperty("oracleText").GetString().ShouldBe(tokens[0]);
        diff.GetProperty("candidateText").GetString().ShouldBe(tokens[1]);

        // "the same file also": the base world's findings survive and this one is added, which is
        // what makes §10's point that one CRITICAL decides the band regardless of the rest.
        string[] codes = [.. document.GetProperty("findings").EnumerateArray()
            .Select(finding => finding.GetProperty("code").GetString()!)];

        codes.ShouldBe(
            [.. Steps().Where(step => step.Code is not null).Select(step => step.Code!), code],
            ignoreOrder: true);

        FindingCodes.SeverityOf(code).ShouldBe(FindingSeverity.Critical);
        Finding([.. document.GetProperty("findings").EnumerateArray()], code)
            .GetProperty("detail").GetString().ShouldNotBeNull()
            .ShouldContain(tokens[0], Case.Sensitive);

        document.GetProperty("verdict").GetProperty("band").GetString().ShouldBe(Band(sentence));
    }

    [Fact]
    public void Counterfactual_2_replaces_the_minor_with_section_10s_own_colour_error()
    {
        // "no text errors, but the data bars are absent (CF region colour error 9.8) → rule M4 adds
        // a third MAJOR". Three claims, and the counts row above sees only the third: a document
        // that kept its N-COLOUR and grew an unrelated MAJOR is also 0 CRITICAL / 3 MAJOR / 0 MINOR.
        string sentence = Sentence(Rubric(), "Counterfactual 2:");
        string code = CodeOfRule(Rule(sentence));
        string[] measured = Numbers(Parenthetical(sentence));

        measured.Length.ShouldBe(1, "RUBRIC §10's counterfactual 2 no longer states one measurement.");

        JsonElement document = Document(
            Fragment().GetProperty("worlds")[2].GetProperty("score").GetString()!);
        JsonElement[] findings = [.. document.GetProperty("findings").EnumerateArray()];

        document.GetProperty("textDiffs").GetArrayLength().ShouldBe(0);
        document.GetProperty("verdict").GetProperty("band").GetString().ShouldBe(Band(sentence));

        // The MINOR is gone rather than joined: §11.1 records one finding per observation at the
        // highest severity that matches, so the CF region cannot be both N3 and M4.
        findings.Select(finding => finding.GetProperty("code").GetString()!).ShouldNotContain(
            FindingCodes.MinorColour,
            "the CF region is graded M4 here, so it cannot also carry §3.3's N3.");

        JsonElement absent = Finding(findings, code);

        FindingCodes.SeverityOf(code).ShouldBe(FindingSeverity.Major);
        absent.GetProperty("severity").GetString().ShouldBe(nameof(FindingSeverity.Major));
        absent.GetProperty("detail").GetString().ShouldNotBeNull()
            .ShouldContain(measured[0], Case.Sensitive, "RUBRIC §10's counterfactual 2 measures it.");

        // And the region is still the data bars', which is what the counterfactual is about.
        absent.GetProperty("region").ValueKind.ShouldBe(JsonValueKind.Object);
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

    /// <summary>One committed score document of FS-13 §Fixtures row 18, parsed.</summary>
    private static JsonElement Document(string fileName)
    {
        using var document = JsonDocument.Parse(Committed(fileName));

        return document.RootElement.Clone();
    }

    /// <summary><c>docs/RUBRIC.md</c>, LF-normalised.</summary>
    private static string Rubric() => File
        .ReadAllText(Path.Combine(TestCorpus.RepoRoot, "docs", "RUBRIC.md"))
        .ReplaceLineEndings(NewLine);

    /// <summary>The ending the readers below split on.</summary>
    private const string NewLine = "\n";

    /// <summary>One row of RUBRIC §10's measurement table.</summary>
    /// <param name="Step">The step, as the row's first cell names it.</param>
    /// <param name="Measurement">What §10 says was measured — the numbers live here.</param>
    /// <param name="Severity">
    /// The severity word its Finding cell states, or null for a row that produced no finding.
    /// </param>
    /// <param name="Code">The finding code that cell names, or null for the same rows.</param>
    private sealed record MeasuredStep(
        string Step,
        string Measurement,
        string? Severity,
        string? Code);

    /// <summary>RUBRIC §10's measurement table, row by row and in its order.</summary>
    private static MeasuredStep[] Steps()
    {
        List<MeasuredStep> steps = [];

        foreach (string line in Section(Rubric(), "## 10.").Split(NewLine))
        {
            if (!line.StartsWith("| ", StringComparison.Ordinal))
            {
                continue;
            }

            string[] cells = MarkdownTables.Cells(line);
            if (cells.Length != 4
                || string.Equals(cells[0], "Step", StringComparison.Ordinal)
                || MarkdownTables.IsRule(cells))
            {
                continue;
            }

            string[] codes = MarkdownTables.Quoted(cells[3]);
            steps.Add(new MeasuredStep(
                cells[0],
                cells[1],
                codes.Length == 1 ? Shouted(cells[3]) : null,
                codes.Length == 1 ? codes[0] : null));
        }

        steps.ShouldNotBeEmpty("docs/RUBRIC.md §10 no longer tabulates its measurements.");
        return [.. steps];
    }

    /// <summary>One row of that table, by the step it names.</summary>
    private static MeasuredStep Step(MeasuredStep[] steps, string name) =>
        steps.SingleOrDefault(step => string.Equals(step.Step, name, StringComparison.Ordinal))
            ?? throw new InvalidOperationException(
                "docs/RUBRIC.md §10 no longer has one '" + name + "' row.");

    /// <summary>One finding of a committed document, by its code.</summary>
    private static JsonElement Finding(JsonElement[] findings, string code) =>
        findings.Single(finding =>
            string.Equals(finding.GetProperty("code").GetString(), code, StringComparison.Ordinal));

    /// <summary>
    /// Asserts the finding <paramref name="code"/> names carries every number RUBRIC §10 measured
    /// it from. FS-13 §3.1 leaves <c>detail</c> free text and RUBRIC §1.3 requires a cited finding
    /// to be reproducible from the stored rasters, so the numbers are what the field is for.
    /// </summary>
    private static void Measured(JsonElement[] findings, string code, params string[] numbers)
    {
        numbers.ShouldNotBeEmpty("RUBRIC §10 states a measurement for " + code + ".");

        string detail = Finding(findings, code).GetProperty("detail").GetString().ShouldNotBeNull();

        foreach (string number in numbers)
        {
            detail.ShouldContain(
                number,
                Case.Sensitive,
                code + "'s detail no longer carries RUBRIC §10's " + number + ".");
        }
    }

    /// <summary>The section of a document that opens with a heading, self-checking on it.</summary>
    private static string Section(string document, string heading)
    {
        int at = document.IndexOf(heading, StringComparison.Ordinal);
        at.ShouldBeGreaterThan(-1, "docs/RUBRIC.md no longer has a '" + heading + "' section.");

        int end = document.IndexOf(NewLine + "## ", at, StringComparison.Ordinal);
        return end < 0 ? document[at..] : document[at..end];
    }

    /// <summary>The one all-capitals word of a cell — RUBRIC §3's severity, as §10 writes it.</summary>
    private static string? Shouted(string cell) => cell
        .Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .FirstOrDefault(word => word.Length > 1 && word.All(char.IsAsciiLetterUpper));

    /// <summary>Every decimal number in a fragment of prose, in its order.</summary>
    private static string[] Numbers(string text)
    {
        List<string> numbers = [];

        for (int at = 0; at < text.Length; at++)
        {
            if (!char.IsAsciiDigit(text[at]))
            {
                continue;
            }

            int start = at;
            while (at < text.Length && (char.IsAsciiDigit(text[at]) || text[at] == '.'))
            {
                at++;
            }

            numbers.Add(text[start..at].TrimEnd('.'));
        }

        return [.. numbers];
    }

    /// <summary>One of those numbers, as a value.</summary>
    private static double Value(string number) =>
        double.Parse(number, CultureInfo.InvariantCulture);

    /// <summary>One of them that RUBRIC §10 states as a count.</summary>
    private static int Whole(string number) =>
        int.Parse(number, CultureInfo.InvariantCulture);

    /// <summary>What one of §10's counterfactual sentences puts in brackets.</summary>
    private static string Parenthetical(string sentence)
    {
        int at = sentence.IndexOf('(', 0);
        at.ShouldBeGreaterThan(-1, "RUBRIC §10's counterfactual no longer brackets its measurement.");

        int end = sentence.IndexOf(')', at + 1);
        end.ShouldBeGreaterThan(at, "RUBRIC §10's counterfactual has an unclosed bracket.");

        return sentence[(at + 1)..end];
    }

    /// <summary>The RUBRIC §3 rule id one of those sentences names — <c>C2</c>, <c>M4</c>.</summary>
    private static string Rule(string sentence) => Word(sentence, "rule ");

    /// <summary>The RUBRIC §6 band letter one of them states.</summary>
    private static string Band(string sentence) => Word(sentence, "band ")[..1];

    /// <summary>The word a sentence puts after a marker, self-checking on the marker.</summary>
    private static string Word(string sentence, string marker)
    {
        int at = sentence.IndexOf(marker, StringComparison.Ordinal);
        at.ShouldBeGreaterThan(-1, "RUBRIC §10 no longer says '" + marker + "': " + sentence);

        int start = at + marker.Length;
        int end = sentence.IndexOf(' ', start);
        return end < 0 ? sentence[start..] : sentence[start..end];
    }

    /// <summary>The finding code RUBRIC §3's tables give a rule id.</summary>
    private static string CodeOfRule(string id)
    {
        string[] codes =
        [
            .. Rubric().Split(NewLine)
                .Where(line => line.StartsWith("| " + id + " |", StringComparison.Ordinal))
                .Select(line => MarkdownTables.Cells(line)[^1])
                .SelectMany(MarkdownTables.Quoted),
        ];

        return codes.Length == 1
            ? codes[0]
            : throw new InvalidOperationException(
                "docs/RUBRIC.md §3 no longer gives rule " + id + " exactly one finding code.");
    }
}
