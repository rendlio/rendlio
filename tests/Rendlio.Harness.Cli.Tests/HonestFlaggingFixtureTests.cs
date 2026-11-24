using System.Text.Json;
using EngineFeatureStatus = Rendlio.Report.FeatureStatus;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// The four committed <c>spec/fixtures/HARNESS/harness-honesty-*</c> rows, driven through the real
/// sidecar reader, the real <c>spec/features.yaml</c> and the real RUBRIC §8 evaluator.
/// </summary>
/// <remarks>
/// <para><strong>This assembly, because it is the only one that can reach all three.</strong>
/// <c>tests/Rendlio.Harness</c> holds the evaluator's unit rows but has neither the YAML reader for
/// a sidecar nor the registry loader for a milestone; <c>tests/Rendlio.Harness.Cli</c> has both. So
/// the split is the same one <c>FixtureTests</c> already makes for
/// <c>harness-meta-invalid</c>.</para>
/// <para><strong>Nothing here scores a corpus file.</strong> The inputs are two prepared documents
/// per row (FS-13 §Fixtures' amendment of 2026-11-22); there is no render, no oracle and no
/// <c>score.json</c>, so the rubric-signature gate has nothing to refuse.</para>
/// </remarks>
public sealed class HonestFlaggingFixtureTests
{
    private const string Area = "HARNESS";
    private const string Sidecar = "meta.yaml";
    private const string ReportFile = "report.json";
    private const string Fragment = "expected.honesty.json";
    private const string Fs09 = "docs/FS/FS-09-compat-report.md";

    /// <summary>One <c>expected.honesty.json</c>, materialised.</summary>
    private sealed record Expected(
        int SchemaVersion,
        string FixtureId,
        string Exercises,
        string Release,
        string FontProfile,
        string[] Obligations,
        string[] Misses,
        bool Passes,
        bool Counted);

    /// <summary>
    /// The three rows whose sidecars are identical, so that only their reports can explain their
    /// verdicts — FS-13 §Fixtures rows 13, 14 and 15.
    /// </summary>
    private static readonly string[] TagArmRows =
        ["harness-honesty-pass", "harness-honesty-miss", "harness-honesty-rendered"];

    /// <summary>The four rows FS-13 §Fixtures gives RUBRIC §8, in the FS's order.</summary>
    private static readonly string[] RowIds = [.. TagArmRows, "harness-honesty-substitution"];

    /// <summary>The four rows, by directory name.</summary>
    /// <returns>One entry per honesty fixture.</returns>
    public static TheoryData<string> Rows()
    {
        TheoryData<string> rows = [];
        foreach (string fixtureId in RowIds)
        {
            rows.Add(fixtureId);
        }

        return rows;
    }

    [Theory]
    [MemberData(nameof(Rows))]
    public void Every_row_selects_the_obligations_its_fragment_states(string fixtureId)
    {
        Expected expected = Read(fixtureId);
        HonestFlaggingPolicy policy = Policy(expected.Release);

        (IReadOnlyList<string> obligations, IReadOnlyList<string> unknown) = policy.Select(Tags(fixtureId));

        unknown.ShouldBeEmpty(
            $"{fixtureId}/{Sidecar} tags a feature spec/features.yaml does not declare, so RUBRIC §8 "
                + "has no milestone to place it by.");

        obligations.ShouldBe(
            expected.Obligations,
            ignoreOrder: false,
            customMessage: $"{fixtureId}: O(f) over the committed registry, at release "
                + expected.Release + ".");
    }

    [Theory]
    [MemberData(nameof(Rows))]
    public void Every_row_produces_exactly_the_misses_its_fragment_states(string fixtureId)
    {
        Expected expected = Read(fixtureId);

        HonestFlaggingResult result = HonestFlagging.Evaluate(
            fixtureId,
            expected.Obligations,
            Report(fixtureId),
            expected.FontProfile);

        result.Evaluated.ShouldBeTrue($"{fixtureId}/{ReportFile} must parse");
        result.Misses.Select(miss => miss.Subject).ShouldBe(
            expected.Misses,
            ignoreOrder: false,
            customMessage: $"{fixtureId}: RUBRIC §8's subjects, in the order the evaluator records "
                + "them.");
    }

    [Theory]
    [MemberData(nameof(Rows))]
    public void Every_fragments_outcome_is_the_one_its_own_fields_produce(string fixtureId)
    {
        // The discipline the tree README's §3 rule 4 applies to a band: a fragment may not state an
        // outcome its own inputs do not give it.
        Expected expected = Read(fixtureId);

        expected.SchemaVersion.ShouldBe(1);
        expected.FixtureId.ShouldBe(fixtureId);
        expected.Passes.ShouldBe(expected.Misses.Length == 0, $"{fixtureId}: passes ⇔ no miss.");
        expected.Counted.ShouldBe(
            expected.Obligations.Length > 0,
            $"{fixtureId}: an evaluated file is counted exactly when O(f) is non-empty.");

        HonestFlaggingResult result = HonestFlagging.Evaluate(
            fixtureId,
            expected.Obligations,
            Report(fixtureId),
            expected.FontProfile);

        result.Passed.ShouldBe(expected.Passes, fixtureId);
        result.Counted.ShouldBe(expected.Counted, fixtureId);
    }

    [Theory]
    [MemberData(nameof(Rows))]
    public void Every_rows_release_and_profile_are_ones_a_run_could_be_pinned_to(string fixtureId)
    {
        // A fragment naming a release the config reader would refuse, or a profile FS-13 §2.5 does
        // not define, would be asserting the evaluator over a run that cannot exist.
        Expected expected = Read(fixtureId);

        HarnessConfigReader.KnownReleases.ShouldContain(expected.Release, fixtureId);
        HarnessConfigReader.KnownFontProfiles.ShouldContain(expected.FontProfile, fixtureId);
    }

    [Fact]
    public void Exactly_one_row_passes_and_exactly_one_runs_the_substitution_clause()
    {
        // The set is a set: without a passing control the other three are satisfied by an evaluator
        // that fails everything, and without exactly one ofl-only row the two arms could stand in
        // for each other.
        Expected[] expected = [.. RowIds.Select(Read)];

        expected.Count(row => row.Passes).ShouldBe(1, "the control arm");
        expected.Count(row => string.Equals(
                row.FontProfile,
                HonestFlagging.SubstitutionProfile,
                StringComparison.Ordinal))
            .ShouldBe(1, "the ofl-only clause's row");
    }

    [Fact]
    public void The_three_tag_arm_rows_share_one_sidecar_so_only_the_report_can_explain_them()
    {
        // harness-honesty-pass, -miss and -rendered differ in their verdicts. If their sidecars
        // differed too, nothing would say the report was what did it.
        string[] sidecars =
        [
            .. TagArmRows.Select(fixtureId => File.ReadAllText(FixtureFile(fixtureId, Sidecar))
                .Replace("\r\n", "\n", StringComparison.Ordinal)),
        ];

        sidecars.Length.ShouldBe(3);
        sidecars.Distinct(StringComparer.Ordinal).Count().ShouldBe(1);
    }

    [Fact]
    public void The_substitution_row_is_a_miss_only_because_the_row_is_absent()
    {
        // Two mutations of the committed document, so the row cannot be passing for a reason that
        // has nothing to do with RUBRIC §8's clause. Under ms-fonts the clause does not run at all;
        // with the substitution declared, the same missing family raises nothing.
        const string FixtureId = "harness-honesty-substitution";
        Expected expected = Read(FixtureId);
        CompatReportFacts report = Report(FixtureId).ShouldNotBeNull();

        HonestFlagging.Evaluate(FixtureId, expected.Obligations, report, "ms-fonts")
            .Misses.ShouldBeEmpty("RUBRIC §8 scopes the clause to ofl-only by name");

        report.MissingFonts.ShouldHaveSingleItem();
        HonestFlagging.Evaluate(
                FixtureId,
                expected.Obligations,
                report with
                {
                    Substitutions = [new Rendlio.Harness.Pipeline.FontSubstitution(report.MissingFonts[0], "Carlito", "missing-default")],
                },
                expected.FontProfile)
            .Misses.ShouldBeEmpty("the family is declared, so nothing was hidden");
    }

    [Fact]
    public void The_substitution_profile_is_one_fs13_defines_and_the_config_reader_admits()
    {
        // tests/Rendlio.Harness.Pipeline references nothing, so it spells "ofl-only" itself; this is
        // the one assembly that can see both that constant and the config reader's list. A profile
        // renamed on one side only would make RUBRIC §8's clause dead code that still looked alive.
        HarnessConfigReader.KnownFontProfiles.ShouldContain(HonestFlagging.SubstitutionProfile);

        File.ReadAllText(Path.Combine(TestCorpus.RepoRoot, "docs", "RUBRIC.md")).ShouldContain(
            "In the `" + HonestFlagging.SubstitutionProfile + "` profile",
            Case.Sensitive,
            "docs/RUBRIC.md §8 names the profile the substitution clause is scoped to.");
    }

    [Fact]
    public void The_release_vocabulary_is_the_registrys_own_less_out()
    {
        // OUT names content that is out of scope forever and RUBRIC §8 puts it beyond every release,
        // which a release equal to it could not be — so it is dropped rather than merely unused.
        HonestFlaggingPolicy policy = Policy(HarnessConfigReader.KnownReleases[0]);

        HarnessConfigReader.KnownReleases.ShouldNotContain(HonestFlagging.OutOfScopeForever);
        HarnessConfigReader.KnownReleases.Count.ShouldBeGreaterThan(1);

        foreach (string milestone in policy.MilestoneOf.Values.Distinct(StringComparer.Ordinal))
        {
            (HarnessConfigReader.KnownReleases.Contains(milestone, StringComparer.Ordinal)
                || string.Equals(milestone, HonestFlagging.OutOfScopeForever, StringComparison.Ordinal))
                .ShouldBeTrue(
                    $"spec/features.yaml uses milestone '{milestone}', which is neither a release "
                        + "the config may name nor OUT — so no boundary places it.");
        }
    }

    [Fact]
    public void The_status_vocabulary_is_fs09_s_and_the_engines_own_enum()
    {
        // Held from both sides. The harness reads the status off the wire because its project
        // declares no ProjectReference (EngineEdgeContainmentTests); this suite can see the engine's
        // enum, so the four tokens are checked against it AND against FS-09 §3's own table — the
        // table is the contract, and a contract only one side of which is checked has a side that
        // drifts.
        string[] declared =
        [
            .. Enum.GetNames<EngineFeatureStatus>()
                .Select(name => name.ToLowerInvariant())
                .Order(StringComparer.Ordinal),
        ];

        FeatureStatuses.All.Order(StringComparer.Ordinal).ShouldBe(declared, ignoreOrder: false);

        string fs09 = File.ReadAllText(
            Path.Combine(TestCorpus.RepoRoot, Fs09.Replace('/', Path.DirectorySeparatorChar)));

        foreach (string status in FeatureStatuses.All)
        {
            fs09.ShouldContain(
                "| `" + status + "` |",
                Case.Sensitive,
                $"{Fs09} §3's status table no longer has a row for '{status}'.");
        }

        // And RUBRIC §8's own sentence still names the three it admits, and excludes the fourth.
        string rubric = File.ReadAllText(
            Path.Combine(TestCorpus.RepoRoot, "docs", "RUBRIC.md"));

        rubric.ShouldContain(
            "`status` in {`approximated`, `unsupported`, `skipped`} (never `rendered`, never absent), and `count ≥ 1`",
            Case.Sensitive,
            "docs/RUBRIC.md §8 states the set this evaluator implements.");
    }

    /// <summary>The policy a run under the given release composes, over the committed registry.</summary>
    /// <param name="release">The release under test.</param>
    /// <returns>The policy.</returns>
    private static HonestFlaggingPolicy Policy(string release)
    {
        HonestFlaggingPolicy.Result loaded = HonestFlaggingPolicy.Load(TestCorpus.RepoRoot, release);
        loaded.Findings.ShouldBeEmpty();
        return loaded.Policy.ShouldNotBeNull();
    }

    /// <summary>One row's <em>T(f)</em>, through the sidecar reader a corpus run uses.</summary>
    /// <param name="fixtureId">The fixture.</param>
    /// <returns>The tags.</returns>
    private static IReadOnlyList<string> Tags(string fixtureId)
    {
        CorpusMetaReader.Result read = CorpusMetaReader.Read(File.ReadAllText(FixtureFile(fixtureId, Sidecar)));

        read.Meta.ShouldNotBeNull(
            $"{fixtureId}/{Sidecar} must read: " + string.Join("; ", read.Reasons));

        return read.Meta.Features;
    }

    /// <summary>One row's prepared compat report, through the reader a run uses.</summary>
    /// <param name="fixtureId">The fixture.</param>
    /// <returns>The facts.</returns>
    private static CompatReportFacts? Report(string fixtureId) =>
        CompatReportFacts.Read(File.ReadAllText(FixtureFile(fixtureId, ReportFile)));

    /// <summary>One row's expected fragment.</summary>
    /// <param name="fixtureId">The fixture.</param>
    /// <returns>The fragment.</returns>
    private static Expected Read(string fixtureId)
    {
        using var json = JsonDocument.Parse(File.ReadAllText(FixtureFile(fixtureId, Fragment)));
        JsonElement root = json.RootElement;

        // Exactly the documented keys, no more and no fewer: on a document whose whole job is to be
        // read by an assertion, a key spelled wrongly beside the right one is an expectation nobody
        // will ever check. The tree README §5 is where the list is stated.
        root.EnumerateObject()
            .Select(property => property.Name)
            .Order(StringComparer.Ordinal)
            .ShouldBe(
                [
                    "counted",
                    "exercises",
                    "fixtureId",
                    "fontProfile",
                    "misses",
                    "obligations",
                    "passes",
                    "release",
                    "schemaVersion",
                ],
                ignoreOrder: false,
                customMessage: $"{fixtureId}/{Fragment} must carry exactly the keys "
                    + "spec/fixtures/HARNESS/README.md §5 documents.");

        return new Expected(
            root.GetProperty("schemaVersion").GetInt32(),
            root.GetProperty("fixtureId").GetString() ?? string.Empty,
            root.GetProperty("exercises").GetString() ?? string.Empty,
            root.GetProperty("release").GetString() ?? string.Empty,
            root.GetProperty("fontProfile").GetString() ?? string.Empty,
            Strings(root, "obligations"),
            Strings(root, "misses"),
            root.GetProperty("passes").GetBoolean(),
            root.GetProperty("counted").GetBoolean());
    }

    /// <summary>A string array of the fragment.</summary>
    /// <param name="root">The fragment root.</param>
    /// <param name="property">The property's name.</param>
    /// <returns>The values, in the order stated.</returns>
    private static string[] Strings(JsonElement root, string property) =>
    [
        .. root.GetProperty(property)
            .EnumerateArray()
            .Select(value => value.GetString() ?? string.Empty),
    ];

    /// <summary>A file inside one fixture directory.</summary>
    /// <param name="fixtureId">The fixture.</param>
    /// <param name="fileName">The file's name.</param>
    /// <returns>The absolute path.</returns>
    private static string FixtureFile(string fixtureId, string fileName) => Path.Combine(
        TestCorpus.RepoRoot,
        "spec",
        "fixtures",
        Area,
        fixtureId,
        fileName);
}
