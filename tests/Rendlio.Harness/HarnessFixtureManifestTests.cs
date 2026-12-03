using System.Globalization;
using System.Text.Json;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace Rendlio.Harness;

/// <summary>
/// Holds <c>spec/fixtures/HARNESS/</c> against the Fixtures table of
/// <c>docs/FS/FS-13-corpus-oracle-harness.md</c>, and each committed pair against its own expected
/// fragment.
/// </summary>
/// <remarks>
/// <para><b>The table IS the set.</b> Nothing else pins it. <c>gen-features validate</c> skips this
/// tree by design — <c>RegistryValidator</c> continues past the HARNESS directory before the REG013
/// area check, and <c>tools/gen-features/README.md</c> §7 states the exemption — so a fixture
/// renamed, moved or quietly dropped would leave every other gate in the repo green. That is what
/// this suite is for.</para>
/// <para><b>And the fragments are checked today, not when the pipeline lands.</b> The expected
/// values are written from FS-13 and <c>docs/RUBRIC.md</c> before the code that will read them
/// exists (DEVELOPMENT §2.2), so the only thing standing between a fragment and a typo is a test
/// that re-derives what can be re-derived: that every code is one of FS-13 §3.1's nineteen, that
/// every band is the one RUBRIC §6 computes from the fragment's own findings, that the page counts
/// are the committed PDFs' page counts, and that every code the FS row names appears somewhere in
/// the fragment.</para>
/// <para>Read as text rather than through a markdown parser, which would be a new package reference
/// under FS-00 §5 for two tables. <c>tests/Rendlio.Harness.Cli.Tests/HrnTableTests</c> hand-parses
/// the same document's Warning-codes table for the same reason.</para>
/// </remarks>
public sealed class HarnessFixtureManifestTests
{
    /// <summary>The heading whose table is the fixture set.</summary>
    private const string FixturesHeading = "## Fixtures";

    /// <summary>The sentence in §3.1 that closes the finding-code set.</summary>
    private const string ClosedSetPrefix = "Finding codes (closed set";

    /// <summary>One row of FS-13's Fixtures table.</summary>
    private sealed record FsRow(string Id, string Exercises, string KeyAssertions);

    /// <summary>RUBRIC §3.2 M4's threshold: a CF probe region above this is a MAJOR.</summary>
    /// <remarks>
    /// Lives here rather than in a fragment because it is the RUBRIC's number, not a fixture's — the
    /// same reason the band derivation below recomputes RUBRIC §6 instead of trusting a stated
    /// letter. A fragment states the value its own pair carries; this decides what that value means.
    /// </remarks>
    private const double CfColourErrorThreshold = 5.0;

    /// <summary>RUBRIC §4's per-page SSIM floor: a page below it is RUBRIC §3.2 M6's MAJOR.</summary>
    /// <remarks>
    /// The RUBRIC's number, not a fixture's — the reason <see cref="CfColourErrorThreshold"/> gives.
    /// A fragment states the bound its own pair carries; this decides which side of the floor that
    /// bound puts it on. Taken from <see cref="RubricThresholds"/>, which is where the pipeline
    /// measures against it, so the fixture side and the measuring side cannot end up holding two
    /// different floors; <c>A_stated_ssim_bound_produces_the_finding_its_own_fragment_expects</c>
    /// checks both against RUBRIC §4's own text.
    /// </remarks>
    private const double SsimFloor = RubricThresholds.SsimFloor;

    /// <summary>RUBRIC §3.2 M1: edge drift strictly above this is a MAJOR.</summary>
    private const double EdgeDriftMajorThresholdPt = 4.0;

    /// <summary>RUBRIC §3.3 N2: drift at or below this is measurement noise and is ignored.</summary>
    private const double EdgeDriftNoiseFloorPt = 0.5;

    /// <summary>The line of a fixture README that quotes its FS row.</summary>
    private const string ExercisesPrefix = "**Exercises:** ";

    /// <summary>
    /// The tree README section whose table is the fragment schema. Matched on the number alone: the
    /// heading itself carries an em dash and backticks, and the section is what matters.
    /// </summary>
    private const string FragmentSchemaHeadingPrefix = "## 3. ";

    /// <summary>One constrained page of a fragment's <c>ssimPerPage</c>.</summary>
    private sealed record SsimBound(int Page, string Kind, double Value);

    /// <summary>The colour error a fragment's probed region carries, and how far it may drift.</summary>
    /// <param name="Expected">The pair's own mean CIEDE2000 over the region.</param>
    /// <param name="Tolerance">How far an implementation may land from it.</param>
    private sealed record ColourError(double Expected, double Tolerance);

    /// <summary>One <c>expected.score.json</c>, materialised.</summary>
    private sealed record Fragment(
        int SchemaVersion,
        string FixtureId,
        string Exercises,
        int OraclePages,
        int CandidatePages,
        int[] StepsSkipped,
        IReadOnlyList<SsimBound>? SsimPerPage,
        string? ProbeRegions,
        ColourError? RegionColourError,
        string[] CriticalCodes,
        string[] MajorCodes,
        string[] MinorCodesAtLeast,
        string[] ForbiddenCodes,
        int? TotalFindings,
        string Band,
        bool Acceptable);

    /// <summary>
    /// How many rows FS-13 §Fixtures declares — ten pairs, one corpus tree, one pair of oracle
    /// trees, four honesty rows, one gate-arithmetic row, one worked example, one per-sheet
    /// page-count row, one prepared battery run.
    /// </summary>
    private const int FsRowCount = 20;

    [Fact]
    public void The_fs_table_is_the_rows_this_tree_has()
    {
        List<FsRow> rows = FixturesTable();

        // Self-check first: a renamed heading would make every assertion below pass over nothing.
        rows.Count.ShouldBe(
            FsRowCount,
            $"{HarnessFixturePaths.Relative(HarnessFixturePaths.Fs13)} §Fixtures should hold "
                + FsRowCount.ToString(CultureInfo.InvariantCulture) + " rows. "
                + "Found: " + string.Join(", ", rows.Select(row => row.Id)));

        string[] onDisk =
        [
            .. Directory.EnumerateDirectories(HarnessFixturePaths.HarnessFixtures)
                .Select(Path.GetFileName)
                .OfType<string>()
                .OrderBy(name => name, StringComparer.Ordinal),
        ];

        onDisk.ShouldBe(
            [.. rows.Select(row => row.Id).OrderBy(id => id, StringComparer.Ordinal)],
            "spec/fixtures/HARNESS/ must be exactly FS-13 §Fixtures' rows. A new fixture is a new "
                + "row in that table in the same change, and a removed one is a removed row — "
                + "nothing else in the repo checks this tree.");
    }

    [Fact]
    public void The_generator_knows_the_same_rows_in_the_fs_order()
    {
        HarnessPairs.AllRows.ShouldBe(
            [.. FixturesTable().Select(row => row.Id)],
            ignoreOrder: false,
            customMessage: "HarnessPairs must list FS-13 §Fixtures' rows in the FS's order, so a "
                + "reader of one is reading the other.");
    }

    [Fact]
    public void The_rows_that_are_not_pairs_hold_no_pair_and_no_score_fragment()
    {
        // The tree holds three directory shapes (README §1) and only one of them is a pair. Without
        // this, a honesty row that acquired an `oracle.pdf` — or a pair row that lost one — would be
        // caught by nothing: `Every_pair_directory_holds_a_pair_a_fragment_and_a_readme` iterates
        // the pair list, so a file appearing beside a non-pair row is invisible to it.
        foreach (string fixtureId in HarnessPairs.Honesty)
        {
            string directory = HarnessFixturePaths.Fixture(fixtureId);

            Directory.EnumerateFiles(directory, "*.pdf", SearchOption.AllDirectories).ShouldBeEmpty(
                $"{fixtureId} is a RUBRIC §8 row: it reads a sidecar and a compat report, never a "
                    + "render.");

            File.Exists(Path.Combine(directory, HarnessPairs.FragmentFileName)).ShouldBeFalse(
                $"{fixtureId} states its expectations in {HarnessPairs.HonestyFragmentFileName}; an "
                    + $"{HarnessPairs.FragmentFileName} beside it would be a second expectation "
                    + "nothing reads.");

            foreach (string fileName in (string[])
                ["meta.yaml", HarnessPairs.ReportFileName, HarnessPairs.HonestyFragmentFileName, "README.md"])
            {
                File.Exists(Path.Combine(directory, fileName)).ShouldBeTrue($"{fixtureId}/{fileName}");
            }
        }
    }

    [Theory]
    [MemberData(nameof(HonestyRows))]
    public void Every_honesty_fragment_identifies_itself_and_quotes_its_fs_rows_exercises_cell(string fixtureId)
    {
        // The pair rows' rule, one fragment shape over: two statements of what a fixture is for
        // drift apart unless one is checked against the other. The rest of a honesty fragment —
        // the obligations it selects and the misses it expects — is asserted against the real
        // sidecar reader, the real registry and the real evaluator in
        // tests/Rendlio.Harness.Cli.Tests/HonestFlaggingFixtureTests.cs, which is the assembly that
        // can reach all three.
        using var json = JsonDocument.Parse(
            File.ReadAllText(
                HarnessFixturePaths.FixtureFile(fixtureId, HarnessPairs.HonestyFragmentFileName)));

        JsonElement root = json.RootElement;
        FsRow row = FixturesTable().Single(r => string.Equals(r.Id, fixtureId, StringComparison.Ordinal));

        root.GetProperty("schemaVersion").GetInt32().ShouldBe(1);
        root.GetProperty("fixtureId").GetString().ShouldBe(fixtureId);
        root.GetProperty("exercises").GetString().ShouldBe(
            row.Exercises,
            $"{fixtureId}: the fragment's `exercises` is FS-13 §Fixtures' Exercises cell, verbatim.");
    }

    /// <summary>The four RUBRIC §8 rows, as theory data.</summary>
    /// <returns>One row per honesty fixture.</returns>
    public static TheoryData<string> HonestyRows()
    {
        TheoryData<string> rows = [];
        foreach (string fixtureId in HarnessPairs.Honesty)
        {
            rows.Add(fixtureId);
        }

        return rows;
    }

    [Fact]
    public void Every_pair_directory_holds_a_pair_a_fragment_and_a_readme()
    {
        List<string> missing = [];
        foreach (string fixtureId in HarnessPairs.All)
        {
            foreach (string fileName in (string[])
                [
                    HarnessPairs.OracleFileName,
                    HarnessPairs.CandidateFileName,
                    HarnessPairs.FragmentFileName,
                    "README.md",
                ])
            {
                if (!File.Exists(HarnessFixturePaths.FixtureFile(fixtureId, fileName)))
                {
                    missing.Add($"{fixtureId}/{fileName}");
                }
            }
        }

        string report = string.Join(", ", missing);
        report.ShouldBeEmpty();
    }

    [Fact]
    public void The_meta_invalid_row_holds_a_corpus_tree_and_no_pair()
    {
        // Row 11 is not a diff-pipeline fixture: it drives `harness validate` over a corpus tree and
        // is asserted in tests/Rendlio.Harness.Cli.Tests/FixtureTests.cs. It is here so the twelve
        // rows are pinned from one place, and this states what it is NOT so nobody "completes" it
        // with a pair that would never be scored.
        string directory = HarnessFixturePaths.Fixture(HarnessPairs.MetaInvalid);

        File.Exists(Path.Combine(directory, "README.md")).ShouldBeTrue();
        File.Exists(Path.Combine(directory, "public", "PUB-0001", "meta.yaml")).ShouldBeTrue();

        Directory.EnumerateFiles(directory, "*.pdf", SearchOption.AllDirectories).ShouldBeEmpty();
        File.Exists(Path.Combine(directory, HarnessPairs.FragmentFileName)).ShouldBeFalse();
    }

    [Fact]
    public void The_baseline_gate_row_holds_three_prepared_documents_and_no_pair()
    {
        // Row 17, and the third shape of non-pair row in this tree: FS-13 §4.2 compares BANDS, which
        // are a letter and a count by the time its arithmetic sees them, so there is nothing here to
        // render and nothing to score. Stated here for rows 11 and 12's reason — so nobody
        // "completes" it with a pair, which would be a second copy of one of the ten under a name
        // that promises a gate.
        string directory = HarnessFixturePaths.Fixture(HarnessPairs.BaselineGate);

        foreach (string fileName in (string[])
            ["README.md", "corpus-baseline.json", "corpus-waivers.yaml", "measured.json", "expected.gate.json"])
        {
            File.Exists(Path.Combine(directory, fileName)).ShouldBeTrue(
                HarnessPairs.BaselineGate + "/" + fileName);
        }

        Directory.EnumerateFiles(directory, "*.pdf", SearchOption.AllDirectories).ShouldBeEmpty();
        File.Exists(Path.Combine(directory, HarnessPairs.FragmentFileName)).ShouldBeFalse(
            HarnessPairs.BaselineGate + " states its expectations in expected.gate.json; an "
                + HarnessPairs.FragmentFileName + " beside it would be a second expectation nothing "
                + "reads.");
    }

    [Fact]
    public void The_battery_row_holds_a_prepared_run_and_no_pair()
    {
        // Row 20, and the fourth shape of non-pair row in this tree: FS-13 §1.8's aggregate measures
        // nothing at all — its inputs are a ledger, a plan, an export document and the scores an
        // earlier step already wrote — so there is nothing here to render and nothing to score.
        // Stated here for rows 11, 12 and 17's reason, so nobody "completes" it with a pair.
        string directory = HarnessFixturePaths.Fixture(HarnessPairs.BatteryAggregate);

        foreach (string fileName in (string[])
            [
                "README.md",
                HarnessPairs.BatteryLedgerFileName,
                HarnessPairs.BatteryPlanFileName,
                HarnessPairs.BatteryExportFileName,
                HarnessPairs.BatteryFragmentFileName,
            ])
        {
            File.Exists(Path.Combine(directory, fileName)).ShouldBeTrue(
                HarnessPairs.BatteryAggregate + "/" + fileName);
        }

        foreach (string handle in HarnessPairs.BatteryScoredHandles)
        {
            foreach (string fileName in (string[])["score.json", "report.json"])
            {
                File.Exists(Path.Combine(directory, HarnessPairs.BatteryProfile, handle, fileName))
                    .ShouldBeTrue(
                        HarnessPairs.BatteryAggregate + "/" + HarnessPairs.BatteryProfile + "/"
                            + handle + "/" + fileName);
            }
        }

        Directory.EnumerateFiles(directory, "*.pdf", SearchOption.AllDirectories).ShouldBeEmpty(
            HarnessPairs.BatteryAggregate + " aggregates documents; it renders and rasterises"
                + " nothing.");
        Directory.EnumerateFiles(directory, "*.xlsx", SearchOption.AllDirectories).ShouldBeEmpty(
            HarnessPairs.BatteryAggregate + " must hold no workbook: FS-13 §1.8's population is"
                + " third-party files with no redistribution licence, and a committed one would be"
                + " the licensing incident the section exists to avoid.");
        File.Exists(Path.Combine(directory, HarnessPairs.FragmentFileName)).ShouldBeFalse(
            HarnessPairs.BatteryAggregate + " states its expectations in "
                + HarnessPairs.BatteryFragmentFileName + "; an " + HarnessPairs.FragmentFileName
                + " beside it would be a second expectation nothing reads.");
    }

    [Fact]
    public void The_battery_run_id_is_the_population_digest_of_its_own_ledger()
    {
        // FS-13 §1.8 rule 5 in the fixture's own bytes, re-derived rather than read: the plan and the
        // aggregate both state a run id, and a fixture whose stated id did not follow from its ledger
        // would let an aggregate suite pass over a run that could not exist. Computed here in this
        // assembly, which holds no battery code — so the fixture is checked against the FS's
        // definition and not against the implementation that consumes it.
        string directory = HarnessFixturePaths.Fixture(HarnessPairs.BatteryAggregate);
        string[] lines = File
            .ReadAllText(Path.Combine(directory, HarnessPairs.BatteryLedgerFileName))
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split('\n');

        lines.Length.ShouldBeGreaterThan(1, "the ledger carries no rows");

        var canonical = new System.Text.StringBuilder();
        foreach (string line in lines.Skip(1).Where(line => line.Length > 0))
        {
            string[] cells = line.Split('\t');
            cells.Length.ShouldBe(6, line);

            // Rule 5's digest is over (relativePath, sha256) and over nothing else — not the handle,
            // which is a position in this run's sample, and not the screen verdict, which is a
            // property of the screen.
            canonical.Append(cells[1]).Append('\t').Append(cells[2]).Append('\n');

            // And each row's own digest is the SHA-256 of its relative path, which is what the
            // README says and the one value here a reader can check without the FS.
            Convert.ToHexStringLower(
                    System.Security.Cryptography.SHA256.HashData(
                        System.Text.Encoding.UTF8.GetBytes(cells[1])))
                .ShouldBe(cells[2], cells[0] + "'s digest is not the SHA-256 of its own path");
        }

        string runId = Convert.ToHexStringLower(
            System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(canonical.ToString())))[..12];

        foreach (string fileName in (string[])
            [HarnessPairs.BatteryPlanFileName, HarnessPairs.BatteryFragmentFileName])
        {
            using var json = JsonDocument.Parse(
                File.ReadAllText(Path.Combine(directory, fileName)));

            json.RootElement.GetProperty("runId").GetString().ShouldBe(
                runId,
                fileName + " states a run id that is not FS-13 §1.8 rule 5's digest of its ledger");
        }
    }

    [Fact]
    public void The_rebaseline_row_holds_two_oracle_trees_and_no_pair()
    {
        // Row 12 is the other non-pair row: FS-13 §2.4 step 3 diffs two exported ORACLE TREES, so its
        // fixture is an oracle root in the §1.2 shape rather than an oracle.pdf and a candidate.pdf.
        // Stated here for row 11's reason — so nobody "completes" it with a pair, which would be a
        // second copy of harness-drift-5pt under a name that promises a tree.
        string directory = HarnessFixturePaths.Fixture(HarnessPairs.RebaselineDrift);

        File.Exists(Path.Combine(directory, "README.md")).ShouldBeTrue();
        File.Exists(Path.Combine(directory, HarnessPairs.RebaselineFragmentFileName)).ShouldBeTrue();
        File.Exists(Path.Combine(directory, HarnessPairs.OracleFileName)).ShouldBeFalse();
        File.Exists(Path.Combine(directory, HarnessPairs.CandidateFileName)).ShouldBeFalse();
        File.Exists(Path.Combine(directory, HarnessPairs.FragmentFileName)).ShouldBeFalse();

        foreach (string build in (string[])[HarnessPairs.RebaselineOldBuild, HarnessPairs.RebaselineNewBuild])
        {
            string tree = Path.Combine(directory, HarnessPairs.RebaselineOracleDirectory, build);

            // Both artefacts per id, which is FS-13 §2.2 rule 3: a PDF whose sidecar is missing
            // cannot be tied to a build, and a tree of those is not a baseline.
            foreach (string id in HarnessPairs.RebaselineIds)
            {
                File.Exists(Path.Combine(tree, id + ".pdf")).ShouldBeTrue($"{build}/{id}.pdf");
                File.Exists(Path.Combine(tree, id + ".oracle.json"))
                    .ShouldBeTrue($"{build}/{id}.oracle.json");
            }

            // And nothing else: a stray PDF in either tree would be compared, or reported unpaired,
            // and either way the fixture would stop measuring what its fragment says it measures.
            Directory.EnumerateFiles(tree).Select(Path.GetFileName).Order(StringComparer.Ordinal)
                .ShouldBe(
                    [
                        .. HarnessPairs.RebaselineIds
                            .SelectMany(id => new[] { id + ".oracle.json", id + ".pdf" })
                            .Order(StringComparer.Ordinal),
                    ],
                    ignoreOrder: false,
                    customMessage: build);
        }
    }

    [Fact]
    public void The_rebaseline_trees_differ_in_exactly_one_file()
    {
        // The whole design of the row: two builds over three ids, and the new build lays one of them
        // out 5.0 pt to the right. A second changed file would make the review list two rows long
        // and the fragment's "exactly the worsened file" false; an identical drifted file would make
        // it empty, and HRN011's count zero, which is also what a pipeline that measured nothing
        // reports.
        foreach (string id in HarnessPairs.RebaselineIds)
        {
            byte[] old = File.ReadAllBytes(RebaselinePdf(HarnessPairs.RebaselineOldBuild, id));
            byte[] fresh = File.ReadAllBytes(RebaselinePdf(HarnessPairs.RebaselineNewBuild, id));

            if (string.Equals(id, HarnessPairs.RebaselineDriftedId, StringComparison.Ordinal))
            {
                fresh.ShouldNotBe(old, id);
                fresh.ShouldBe(
                    File.ReadAllBytes(
                        HarnessFixturePaths.FixtureFile(HarnessPairs.Drift5Pt, HarnessPairs.CandidateFileName)),
                    $"{id} under the new build is row 7's candidate half, so its distance, its band "
                        + "and its code are the ones that row already derives.");
            }
            else
            {
                fresh.ShouldBe(old, id);
            }
        }
    }

    [Fact]
    public void The_rebaseline_fragment_states_what_the_fs_row_and_the_rubric_fix()
    {
        // Row 12's fragment is not a score.json fragment — a re-baseline produces a review report —
        // so it is held here rather than by the ten-pair theories above, and against the same three
        // things: the FS row it quotes, FS-13 §3.1's closed code set, and RUBRIC §6's derivation of
        // a band from a code set.
        using var json = JsonDocument.Parse(
            File.ReadAllText(HarnessFixturePaths.FixtureFile(
                HarnessPairs.RebaselineDrift,
                HarnessPairs.RebaselineFragmentFileName)));

        JsonElement root = json.RootElement;
        FsRow row = FixturesTable().Single(candidate =>
            string.Equals(candidate.Id, HarnessPairs.RebaselineDrift, StringComparison.Ordinal));

        root.GetProperty("schemaVersion").GetInt32().ShouldBe(1);
        root.GetProperty("fixtureId").GetString().ShouldBe(HarnessPairs.RebaselineDrift);
        root.GetProperty("exercises").GetString().ShouldBe(
            row.Exercises,
            "the fragment's `exercises` is FS-13 §Fixtures' Exercises cell, verbatim.");

        // The two builds and the id set are the generator's, so the fragment cannot describe a tree
        // pair that is not the one committed beside it.
        root.GetProperty("oldBuild").GetString().ShouldBe(HarnessPairs.RebaselineOldBuild);
        root.GetProperty("newBuild").GetString().ShouldBe(HarnessPairs.RebaselineNewBuild);
        root.GetProperty("filesCompared").GetInt32().ShouldBe(HarnessPairs.RebaselineIds.Count);
        root.GetProperty("unpaired").GetArrayLength().ShouldBe(
            0,
            "both trees hold every id, so FS-13 §2.4 step 2's full re-export is complete here.");

        JsonElement review = root.GetProperty("review");
        root.GetProperty("reviewRequired").GetInt32().ShouldBe(
            review.GetArrayLength(),
            "HRN011's count is the length of the review list — FS-13 §2.4 step 3 sends every file "
                + "worse than band A to review and no others.");
        root.GetProperty("unchanged").GetInt32().ShouldBe(
            HarnessPairs.RebaselineIds.Count - review.GetArrayLength());

        // `unreviewed` is what makes "exactly the worsened file" falsifiable from the other side:
        // the behavioural suite asserts each of these is absent from the run's review list, and an
        // empty list would make that loop vacuous. Every id is in exactly one of the two.
        string[] reviewed = [.. review.EnumerateArray().Select(row => row.GetProperty("id").GetString()!)];
        string[] quiet = [.. Strings(root, "unreviewed")];

        quiet.ShouldNotBeEmpty();
        reviewed.Intersect(quiet, StringComparer.Ordinal).ShouldBeEmpty();
        reviewed.Concat(quiet).Order(StringComparer.Ordinal).ShouldBe(
            [.. HarnessPairs.RebaselineIds.Order(StringComparer.Ordinal)],
            ignoreOrder: false,
            customMessage: "every id both trees hold is either reviewed or explicitly unremarkable.");

        List<string> closedSet = FindingCodes();
        closedSet.Count.ShouldBe(19, string.Join(", ", closedSet));

        foreach (JsonElement file in review.EnumerateArray())
        {
            string id = file.GetProperty("id").GetString().ShouldNotBeNull();
            HarnessPairs.RebaselineIds.ShouldContain(id);

            string[] criticals = [.. Strings(file, "criticalCodes")];
            string[] majors = [.. Strings(file, "majorCodes")];

            foreach (string code in criticals.Concat(majors).Concat(Strings(file, "forbiddenCodes")))
            {
                closedSet.ShouldContain(code, $"{id}: FS-13 §3.1's finding-code set is closed.");
            }

            // RUBRIC §6 over the row's own two exhaustive sets, the derivation the ten pairs' theory
            // makes: the band is a function of the CRITICAL and MAJOR counts and of nothing else.
            char expected = criticals.Length > 0
                ? 'D'
                : majors.Length switch { 0 => 'A', 1 or 2 => 'B', _ => 'C' };

            file.GetProperty("band").GetString().ShouldBe(
                expected.ToString(CultureInfo.InvariantCulture),
                $"{id}: RUBRIC §6 over {criticals.Length} CRITICAL and {majors.Length} MAJOR.");

            expected.ShouldNotBe(
                'A',
                $"{id}: a band-A file is not worse than band A, so FS-13 §2.4 step 3 does not send "
                    + "it to review and it may not be a row of this list.");
        }
    }

    [Fact]
    public void The_rebaseline_fragment_carries_the_hrn011_line_fs13s_template_produces()
    {
        // The message is the contract (HrnTableTests holds the template against FS-13's own table),
        // so the fixture states the whole rendered line rather than "an HRN011 appears". A count
        // that disagreed with the review list would otherwise be invisible on both sides.
        using var json = JsonDocument.Parse(
            File.ReadAllText(HarnessFixturePaths.FixtureFile(
                HarnessPairs.RebaselineDrift,
                HarnessPairs.RebaselineFragmentFileName)));

        JsonElement root = json.RootElement;
        int required = root.GetProperty("reviewRequired").GetInt32();

        root.GetProperty("hrn011").GetString().ShouldBe(
            Hrn.RebaselineDiff(
                    required,
                    HarnessPairs.RebaselineOldBuild,
                    HarnessPairs.RebaselineNewBuild)
                .Line);
    }

    [Fact]
    public void The_rebaseline_readme_records_the_intent_and_provenance_of_row_twelve()
    {
        // The ten pairs' README theory cannot reach this row — it iterates HarnessPairs.All — and a
        // README nothing reads is a README that ends up describing the fixture it was copied from.
        List<FsRow> rows = FixturesTable();
        int index = rows.FindIndex(row =>
            string.Equals(row.Id, HarnessPairs.RebaselineDrift, StringComparison.Ordinal));
        index.ShouldBeGreaterThanOrEqualTo(0);

        string[] lines = File.ReadAllLines(
            HarnessFixturePaths.FixtureFile(HarnessPairs.RebaselineDrift, "README.md"));

        lines[0].ShouldBe("# HARNESS/" + HarnessPairs.RebaselineDrift);

        string exercises = lines.First(line => line.StartsWith(ExercisesPrefix, StringComparison.Ordinal));
        exercises.ShouldContain(rows[index].Exercises, Case.Sensitive);
        exercises.ShouldEndWith(
            "FS-13 §Fixtures row " + (index + 1).ToString(CultureInfo.InvariantCulture) + ".");

        // "The trees" rather than the pairs' "The pair": this row's input shape is two oracle trees,
        // and a heading promising a pair would be the first thing a reader looked for and missed.
        foreach (string heading in (string[])
            ["## Intent", "## The trees", "## Why the expected values hold", "## Provenance"])
        {
            lines.ShouldContain(heading);
        }

        int provenance = Array.IndexOf(lines, "## Provenance");
        lines.Skip(provenance + 1).Any(line => line.Trim().Length > 0).ShouldBeTrue();
    }

    [Fact]
    public void The_worked_example_row_holds_three_score_documents_and_no_pair()
    {
        // Row 18 is the eighth non-pair row and the first whose prepared inputs are score.json
        // documents: FS-13 §5's export measures nothing, so what stands in for a render is what step
        // 6 already wrote. Stated here for row 11's reason — so nobody "completes" it with a pair
        // that would never be scored, and so a dropped counterfactual reddens rather than quietly
        // removing one third of RUBRIC §10 from the battery.
        string directory = HarnessFixturePaths.Fixture(HarnessPairs.WorkedExample);

        File.Exists(Path.Combine(directory, "README.md")).ShouldBeTrue();
        File.Exists(Path.Combine(directory, "meta.yaml")).ShouldBeTrue();
        File.Exists(Path.Combine(directory, HarnessPairs.BenchmarksFragmentFileName)).ShouldBeTrue();

        foreach (string score in HarnessPairs.WorkedExampleScores)
        {
            File.Exists(Path.Combine(directory, score)).ShouldBeTrue($"{HarnessPairs.WorkedExample}/{score}");
        }

        Directory.EnumerateFiles(directory, "*.pdf", SearchOption.AllDirectories).ShouldBeEmpty(
            $"{HarnessPairs.WorkedExample} aggregates score documents; it never reads a render.");
        File.Exists(Path.Combine(directory, HarnessPairs.FragmentFileName)).ShouldBeFalse();
    }

    [Fact]
    public void The_worked_example_readme_records_the_intent_and_provenance_of_row_eighteen()
    {
        // The pairs' README theory cannot reach this row either — the reason row 12's copy gives.
        List<FsRow> rows = FixturesTable();
        int index = rows.FindIndex(row =>
            string.Equals(row.Id, HarnessPairs.WorkedExample, StringComparison.Ordinal));
        index.ShouldBeGreaterThanOrEqualTo(0);

        string[] lines = File.ReadAllLines(
            HarnessFixturePaths.FixtureFile(HarnessPairs.WorkedExample, "README.md"));

        lines[0].ShouldBe("# HARNESS/" + HarnessPairs.WorkedExample);

        string exercises = lines.First(line => line.StartsWith(ExercisesPrefix, StringComparison.Ordinal));
        exercises.ShouldContain(rows[index].Exercises, Case.Sensitive);
        exercises.ShouldEndWith(
            "FS-13 §Fixtures row " + (index + 1).ToString(CultureInfo.InvariantCulture) + ".");

        // "The files" rather than "The pair" or "The trees": three score documents and a sidecar are
        // neither, and a heading promising a pair is the first thing a reader would look for.
        foreach (string heading in (string[])
            ["## Intent", "## The files", "## Why the expected values hold", "## Provenance"])
        {
            lines.ShouldContain(heading);
        }

        int provenance = Array.IndexOf(lines, "## Provenance");
        lines.Skip(provenance + 1).Any(line => line.Trim().Length > 0).ShouldBeTrue();
    }

    [Fact]
    public void The_worked_example_fragment_identifies_itself_and_quotes_its_fs_rows_exercises_cell()
    {
        // The honesty rows' rule, one fragment shape over: two statements of what a fixture is for
        // drift apart unless one is checked against the other. The rest of this fragment — the three
        // verdicts and RUBRIC §10's G1 cardinals — is asserted against the real export in
        // tests/Rendlio.Harness.Cli.Tests/Rubric10WorkedExampleTests.cs.
        using var json = JsonDocument.Parse(
            File.ReadAllText(
                HarnessFixturePaths.FixtureFile(
                    HarnessPairs.WorkedExample,
                    HarnessPairs.BenchmarksFragmentFileName)));

        JsonElement root = json.RootElement;
        FsRow row = FixturesTable().Single(candidate =>
            string.Equals(candidate.Id, HarnessPairs.WorkedExample, StringComparison.Ordinal));

        root.GetProperty("schemaVersion").GetInt32().ShouldBe(1);
        root.GetProperty("fixtureId").GetString().ShouldBe(HarnessPairs.WorkedExample);
        root.GetProperty("exercises").GetString().ShouldBe(
            row.Exercises,
            $"{HarnessPairs.WorkedExample}: the fragment's `exercises` is FS-13 §Fixtures' Exercises "
                + "cell, verbatim.");
    }

    [Fact]
    public void No_harness_fixture_commits_a_workbook()
    {
        // Every committed workbook under spec/ carries a spec/excel-verdicts.json row declaring what
        // desktop Excel does with it (DEVELOPMENT §2.2, tools/fixture-verdicts). FS-13 §Fixtures
        // says this tree holds prepared PDFs instead, so there is nothing here for that ledger — and
        // this is what keeps that true.
        string[] workbooks =
        [
            .. Directory
                .EnumerateFiles(HarnessFixturePaths.HarnessFixtures, "*.xls*", SearchOption.AllDirectories)
                .Select(HarnessFixturePaths.Relative),
        ];

        workbooks.ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(MinimalPdfTests.Pairs), MemberType = typeof(MinimalPdfTests))]
    public void Every_fragment_identifies_itself_and_quotes_the_fs_rows_exercises_cell(string fixtureId)
    {
        Fragment fragment = Read(fixtureId);
        FsRow row = FixturesTable().Single(r => string.Equals(r.Id, fixtureId, StringComparison.Ordinal));

        fragment.SchemaVersion.ShouldBe(1);
        fragment.FixtureId.ShouldBe(fixtureId, "the fragment must name its own directory");
        fragment.Exercises.ShouldBe(
            row.Exercises,
            $"{fixtureId}: the fragment's `exercises` is FS-13 §Fixtures' Exercises cell, verbatim. "
                + "Two statements of what a fixture is for drift apart unless one is checked against "
                + "the other.");
    }

    [Theory]
    [MemberData(nameof(MinimalPdfTests.Pairs), MemberType = typeof(MinimalPdfTests))]
    public void Every_fragment_names_only_codes_from_the_closed_set(string fixtureId)
    {
        List<string> closedSet = FindingCodes();

        // Self-check: FS-13 §3.1 declares nineteen. A parse that found none would make this vacuous.
        closedSet.Count.ShouldBe(19, string.Join(", ", closedSet));

        Fragment fragment = Read(fixtureId);
        foreach (string code in fragment.CriticalCodes
            .Concat(fragment.MajorCodes)
            .Concat(fragment.MinorCodesAtLeast)
            .Concat(fragment.ForbiddenCodes))
        {
            closedSet.ShouldContain(
                code,
                $"{fixtureId} names '{code}', which is not one of FS-13 §3.1's finding codes. The "
                    + "set is closed: a new code is an edit to that list first.");
        }

        // A severity prefix is part of the code, so a fragment cannot file a MAJOR under CRITICAL.
        foreach (string code in fragment.CriticalCodes)
        {
            code.ShouldStartWith("C-", Case.Sensitive, fixtureId);
        }

        foreach (string code in fragment.MajorCodes)
        {
            code.ShouldStartWith("M-", Case.Sensitive, fixtureId);
        }

        foreach (string code in fragment.MinorCodesAtLeast)
        {
            code.ShouldStartWith("N-", Case.Sensitive, fixtureId);
        }

        // A code cannot be both required and forbidden.
        fragment.ForbiddenCodes.Intersect(
            fragment.CriticalCodes
                .Concat(fragment.MajorCodes)
                .Concat(fragment.MinorCodesAtLeast),
            StringComparer.Ordinal)
            .ShouldBeEmpty(fixtureId);
    }

    [Theory]
    [MemberData(nameof(MinimalPdfTests.Pairs), MemberType = typeof(MinimalPdfTests))]
    public void Every_fragment_states_the_band_its_own_findings_produce(string fixtureId)
    {
        Fragment fragment = Read(fixtureId);

        // RUBRIC §6 computes the letter from the CRITICAL and MAJOR counts and from nothing else, so
        // a fragment whose exhaustive code sets are stated has no freedom left about its band. The
        // derivation reads one finding per distinct code, which is what each fixture's README argues
        // for its single observation; a row that ever needed a code twice would state the count.
        char expected = fragment.CriticalCodes.Length > 0
            ? 'D'
            : fragment.MajorCodes.Length switch
            {
                0 => 'A',
                1 or 2 => 'B',
                _ => 'C',
            };

        fragment.Band.ShouldBe(
            expected.ToString(CultureInfo.InvariantCulture),
            $"{fixtureId}: RUBRIC §6 over {fragment.CriticalCodes.Length} CRITICAL and "
                + $"{fragment.MajorCodes.Length} MAJOR.");

        // RUBRIC §5: zero CRITICAL and at most two MAJOR, which is bands A and B.
        fragment.Acceptable.ShouldBe(
            fragment.Band is "A" or "B",
            $"{fixtureId}: RUBRIC §5 over band {fragment.Band}.");

        if (fragment.TotalFindings == 0)
        {
            fragment.CriticalCodes.ShouldBeEmpty(fixtureId);
            fragment.MajorCodes.ShouldBeEmpty(fixtureId);
            fragment.MinorCodesAtLeast.ShouldBeEmpty(fixtureId);
        }
    }

    [Theory]
    [MemberData(nameof(MinimalPdfTests.Pairs), MemberType = typeof(MinimalPdfTests))]
    public void Every_fragment_names_the_codes_and_band_its_fs_row_names(string fixtureId)
    {
        FsRow row = FixturesTable().Single(r => string.Equals(r.Id, fixtureId, StringComparison.Ordinal));
        Fragment fragment = Read(fixtureId);

        string[] stated =
        [
            .. fragment.CriticalCodes
                .Concat(fragment.MajorCodes)
                .Concat(fragment.MinorCodesAtLeast)
                .Concat(fragment.ForbiddenCodes),
        ];

        // Every code the FS row's Key-assertions cell mentions has to appear somewhere in the
        // fragment — as an expectation, or (row 6's "not C-TEXT-MISSING") as a forbidden one.
        foreach (string code in FindingCodes().Where(code =>
            row.KeyAssertions.Contains('`' + code + '`', StringComparison.Ordinal)))
        {
            stated.ShouldContain(
                code,
                $"{fixtureId}: FS-13 §Fixtures names {code} and the fragment does not mention it.");
        }

        // And where the FS row fixes a band, the fragment must agree with the FS, not merely with
        // its own arithmetic.
        foreach (char letter in "ABCD")
        {
            if (row.KeyAssertions.Contains(
                "band " + letter.ToString(CultureInfo.InvariantCulture),
                StringComparison.Ordinal))
            {
                fragment.Band.ShouldBe(
                    letter.ToString(CultureInfo.InvariantCulture),
                    $"{fixtureId}: FS-13 §Fixtures says band {letter}.");
            }
        }
    }

    [Theory]
    [MemberData(nameof(MinimalPdfTests.Pairs), MemberType = typeof(MinimalPdfTests))]
    public void Every_pair_opens_with_pdfpig_at_the_page_counts_its_fragment_documents(string fixtureId)
    {
        Fragment fragment = Read(fixtureId);

        using PdfDocument oracle = OpenCommitted(fixtureId, HarnessPairs.OracleFileName);
        using PdfDocument candidate = OpenCommitted(fixtureId, HarnessPairs.CandidateFileName);

        oracle.NumberOfPages.ShouldBe(fragment.OraclePages, $"{fixtureId}/{HarnessPairs.OracleFileName}");
        candidate.NumberOfPages.ShouldBe(
            fragment.CandidatePages,
            $"{fixtureId}/{HarnessPairs.CandidateFileName}");

        // FS-13 §3 step 3 is a comparison of these two numbers, so a fixture whose fragment
        // disagrees with its own bytes would be asserting a page-count finding it does not have.
        bool countsAgree = fragment.OraclePages == fragment.CandidatePages;
        fragment.CriticalCodes.Contains("C-PAGE-COUNT", StringComparer.Ordinal).ShouldBe(
            !countsAgree,
            $"{fixtureId}: C-PAGE-COUNT is expected exactly when the two page counts differ.");
    }

    [Theory]
    [MemberData(nameof(MinimalPdfTests.Pairs), MemberType = typeof(MinimalPdfTests))]
    public void Every_page_of_every_committed_pair_carries_an_extractable_text_layer(string fixtureId)
    {
        // FS-13 §3 step 5 extracts both PDFs' text with PdfPig. A page with no text layer is not a
        // neutral fixture: step 5c reads "an empty extraction where the oracle has text in the same
        // region" as C-GARBLED, so a pair that lost its text would quietly become a garble fixture.
        foreach (string fileName in (string[])[HarnessPairs.OracleFileName, HarnessPairs.CandidateFileName])
        {
            using PdfDocument pdf = OpenCommitted(fixtureId, fileName);
            for (int number = 1; number <= pdf.NumberOfPages; number++)
            {
                Page page = pdf.GetPage(number);
                page.GetWords().ShouldNotBeEmpty(
                    $"{fixtureId}/{fileName} page {number.ToString(CultureInfo.InvariantCulture)}");
            }
        }
    }

    [Theory]
    [MemberData(nameof(MinimalPdfTests.Pairs), MemberType = typeof(MinimalPdfTests))]
    public void Every_fragment_constrains_only_pages_and_files_that_exist(string fixtureId)
    {
        Fragment fragment = Read(fixtureId);

        foreach (SsimBound bound in fragment.SsimPerPage ?? [])
        {
            bound.Page.ShouldBeInRange(1, fragment.CandidatePages, fixtureId);
            bound.Kind.ShouldBeOneOf("exactly", "atMost");
            bound.Value.ShouldBeInRange(0.0, 1.0, fixtureId);
        }

        // Step 4 fills ssimPerPage. A fragment that skips step 4 and still constrains a value would
        // be asking for a number the run never computes.
        if (fragment.StepsSkipped.Contains(4))
        {
            fragment.SsimPerPage.ShouldNotBeNull(fixtureId);
            fragment.SsimPerPage.ShouldBeEmpty(
                $"{fixtureId}: step 4 is skipped, so ssimPerPage must be stated empty rather than "
                    + "left unconstrained.");
        }

        foreach (int step in fragment.StepsSkipped)
        {
            step.ShouldBeInRange(1, 6, $"{fixtureId}: FS-13 §3 has six steps.");
        }

        if (fragment.ProbeRegions is { } regionFile)
        {
            File.Exists(HarnessFixturePaths.FixtureFile(fixtureId, regionFile)).ShouldBeTrue(
                $"{fixtureId}/{regionFile}");
        }
        else
        {
            File.Exists(HarnessFixturePaths.FixtureFile(fixtureId, HarnessPairs.RegionsFileName))
                .ShouldBeFalse(
                    $"{fixtureId} commits a region file its fragment does not name, so nothing would "
                        + "feed it to the probe seam.");
        }
    }

    [Theory]
    [MemberData(nameof(MinimalPdfTests.Pairs), MemberType = typeof(MinimalPdfTests))]
    public void A_stated_colour_error_produces_the_finding_its_own_fragment_expects(string fixtureId)
    {
        Fragment fragment = Read(fixtureId);

        // The same discipline as the band derivation: a fragment may not state a number that
        // contradicts its own findings. RUBRIC §3.2 M4 fires on a CF probe region STRICTLY above
        // 5.0, so an interval that reaches down to 5.0 or below is satisfiable in a state where M4
        // does not fire — which would falsify the exhaustive majorCodes sitting beside it.
        bool expectsCfVisual = fragment.MajorCodes.Contains("M-CF-VISUAL", StringComparer.Ordinal);

        if (fragment.RegionColourError is not { } error)
        {
            expectsCfVisual.ShouldBeFalse(
                $"{fixtureId} expects M-CF-VISUAL without stating the colour error that raises it.");
            fragment.ProbeRegions.ShouldBeNull(
                $"{fixtureId} names a probe-region file but constrains no colour over it.");
            return;
        }

        error.Tolerance.ShouldBeGreaterThan(0.0, fixtureId);
        fragment.ProbeRegions.ShouldNotBeNull(
            $"{fixtureId} constrains a region colour error but names no region file to measure over.");

        (error.Expected - error.Tolerance).ShouldBeGreaterThan(
            CfColourErrorThreshold,
            $"{fixtureId}: every value the fragment admits must be strictly above RUBRIC §3.2 M4's "
                + "threshold, or the fragment could be satisfied while M-CF-VISUAL does not fire.");

        expectsCfVisual.ShouldBeTrue(
            $"{fixtureId} states a colour error past M4's threshold but does not expect M-CF-VISUAL.");
    }

    [Theory]
    [MemberData(nameof(MinimalPdfTests.Pairs), MemberType = typeof(MinimalPdfTests))]
    public void A_stated_ssim_bound_produces_the_finding_its_own_fragment_expects(string fixtureId)
    {
        // The theory above, one field over. `ssimPerPage` is the second number a fragment states,
        // and it is stated against a threshold in exactly the same way: `atMost 0.98` beside
        // `majorCodes: ["M-SSIM-FLOOR"]` is satisfiable at 0.975, where RUBRIC §3.2 M6 does not fire
        // and the exhaustive set beside it is false. Nothing else in this suite reads the two
        // together — the bound was only ever range-checked into [0, 1].
        File.ReadAllText(HarnessFixturePaths.Rubric).ShouldContain(
            "0.9700",
            Case.Sensitive,
            $"{HarnessFixturePaths.Relative(HarnessFixturePaths.Rubric)} §4 states the floor this "
                + "measures against; a moved floor is an edit here too.");

        Fragment fragment = Read(fixtureId);
        IReadOnlyList<SsimBound> bounds = fragment.SsimPerPage ?? [];

        if (fragment.MajorCodes.Contains("M-SSIM-FLOOR", StringComparer.Ordinal))
        {
            bounds.ShouldNotBeEmpty(
                $"{fixtureId} expects M-SSIM-FLOOR and constrains no page's SSIM, so nothing the "
                    + "fixture commits says the floor is crossed at all.");
            bounds.Any(bound => bound.Value < SsimFloor).ShouldBeTrue(
                $"{fixtureId}: M-SSIM-FLOOR needs a page whose every admitted value is below "
                    + "RUBRIC §4's floor. Bounds: "
                    + string.Join(", ", bounds.Select(Describe)));
            return;
        }

        // RUBRIC §3.2 M6's carve-out: a page already carrying a CRITICAL raises no SSIM finding
        // whatever its value, so a bound under the floor is not a contradiction on those rows.
        if (fragment.CriticalCodes.Length > 0)
        {
            return;
        }

        foreach (SsimBound bound in bounds)
        {
            bound.Kind.ShouldBe(
                "exactly",
                $"{fixtureId} {Describe(bound)}: an atMost bound admits values under the floor, "
                    + "which would raise the M-SSIM-FLOOR this fragment's exhaustive majorCodes "
                    + "excludes. A page that must stay above the floor states its value.");
            bound.Value.ShouldBeGreaterThanOrEqualTo(
                SsimFloor,
                $"{fixtureId} {Describe(bound)}: below RUBRIC §4's floor, on a page carrying no "
                    + "CRITICAL, so M6 fires and majorCodes is not exhaustive.");
        }
    }

    [Theory]
    [InlineData(HarnessPairs.Drift5Pt)]
    [InlineData(HarnessPairs.Drift3Pt)]
    public void A_drift_pair_moves_by_the_distance_its_fs_row_states(string fixtureId)
    {
        // These two rows are the only ones whose finding turns on a MAGNITUDE, and the magnitude
        // lived in a generator constant and a doc comment. Every assertion that read it took it as
        // its own expectation, so a MinorDriftPt of 5.0 — or a MajorDriftPt of 3.0 — moved both
        // fixtures to the wrong side of RUBRIC §3.2 M1 with the whole suite still green. Measured
        // from the committed bytes, against the number the FS row itself states.
        FsRow row = FixturesTable().Single(r => string.Equals(r.Id, fixtureId, StringComparison.Ordinal));
        double statedPt = StatedDriftPt(row);
        (double measuredPt, int movedWords) = MeasureColumnShift(fixtureId);

        measuredPt.ShouldBe(
            statedPt,
            0.001,
            $"{fixtureId}: FS-13 §Fixtures states dx = "
                + statedPt.ToString("0.###", CultureInfo.InvariantCulture)
                + " pt and the committed pair moves by "
                + measuredPt.ToString("0.###", CultureInfo.InvariantCulture)
                + " pt.");

        // FS-13 §3 step 5e forms a column edge line from three or more word left-edges; a shift
        // measured over fewer would not be an edge drift at all.
        movedWords.ShouldBeGreaterThanOrEqualTo(3, $"{fixtureId}: words sharing the moved edge.");

        string rubric = File.ReadAllText(HarnessFixturePaths.Rubric);
        rubric.ShouldContain("> 4.0 pt", Case.Sensitive, "RUBRIC §3.2 M1's threshold.");
        rubric.ShouldContain("(0.5, 4.0]", Case.Sensitive, "RUBRIC §3.3 N2's interval.");

        Fragment fragment = Read(fixtureId);

        fragment.MajorCodes.Contains("M-EDGE-DRIFT", StringComparer.Ordinal).ShouldBe(
            measuredPt > EdgeDriftMajorThresholdPt,
            $"{fixtureId}: RUBRIC §3.2 M1 fires strictly above "
                + EdgeDriftMajorThresholdPt.ToString("0.#", CultureInfo.InvariantCulture)
                + " pt, and the pair moves by "
                + measuredPt.ToString("0.###", CultureInfo.InvariantCulture)
                + " pt.");

        fragment.MinorCodesAtLeast.Contains("N-DRIFT", StringComparer.Ordinal).ShouldBe(
            measuredPt > EdgeDriftNoiseFloorPt && measuredPt <= EdgeDriftMajorThresholdPt,
            $"{fixtureId}: RUBRIC §3.3 N2 covers (0.5, 4.0] pt, and the pair moves by "
                + measuredPt.ToString("0.###", CultureInfo.InvariantCulture)
                + " pt.");
    }

    [Theory]
    [MemberData(nameof(MinimalPdfTests.Pairs), MemberType = typeof(MinimalPdfTests))]
    public void Every_fragment_carries_exactly_the_keys_the_tree_readme_documents(string fixtureId)
    {
        // The tree README §3 says "Every fragment carries every key. `null` means unconstrained; it
        // never means empty." Read() would throw on a key that went missing, but a key spelled
        // wrongly ALONGSIDE the right one, or an extra one nothing reads, is silent — and on a set
        // of files whose whole job is to be read by code that does not exist yet, an unread key is
        // an expectation that will never be checked.
        string[] documented = DocumentedFragmentKeys();

        // Self-check: a moved section or a reformatted table would document nothing and pass.
        documented.Length.ShouldBe(14, string.Join(", ", documented));

        using var json = JsonDocument.Parse(
            File.ReadAllText(HarnessFixturePaths.FixtureFile(fixtureId, HarnessPairs.FragmentFileName)));

        string[] present =
        [
            .. json.RootElement.EnumerateObject()
                .Select(property => property.Name)
                .OrderBy(name => name, StringComparer.Ordinal),
        ];

        present.ShouldBe(
            [.. documented.OrderBy(name => name, StringComparer.Ordinal)],
            $"{fixtureId}/{HarnessPairs.FragmentFileName} must carry exactly the keys "
                + $"{HarnessFixturePaths.Relative(HarnessFixturePaths.HarnessFixturesReadme)} §3 "
                + "documents — no key missing, none added that nothing reads.");
    }

    [Theory]
    [MemberData(nameof(MinimalPdfTests.Pairs), MemberType = typeof(MinimalPdfTests))]
    public void Every_pair_readme_records_the_intent_and_provenance_of_its_own_fs_row(string fixtureId)
    {
        // FS-00 §11 requires a README per fixture and FS-13 §Fixtures does not lift that; the tree
        // README calls it "intent and provenance: how the pair was made, why the numbers hold".
        // Existence was checked and content was not, so an emptied README — or one still describing
        // the row it was copied from — passed.
        List<FsRow> rows = FixturesTable();
        int index = rows.FindIndex(r => string.Equals(r.Id, fixtureId, StringComparison.Ordinal));
        index.ShouldBeGreaterThanOrEqualTo(0, fixtureId);

        string[] lines = File.ReadAllLines(HarnessFixturePaths.FixtureFile(fixtureId, "README.md"));

        lines.Length.ShouldBeGreaterThan(0, $"{fixtureId}/README.md is empty.");
        lines[0].ShouldBe($"# HARNESS/{fixtureId}", $"{fixtureId}/README.md must title its own row.");

        string exercises = lines.FirstOrDefault(line =>
            line.StartsWith(ExercisesPrefix, StringComparison.Ordinal))
            ?? throw new InvalidOperationException(
                $"{fixtureId}/README.md states no '{ExercisesPrefix}' line.");

        exercises.ShouldContain(
            rows[index].Exercises,
            Case.Sensitive,
            $"{fixtureId}/README.md must quote FS-13 §Fixtures' Exercises cell.");

        // The row NUMBER, so a README cannot point at a neighbour's row: the table's order is
        // pinned by The_generator_knows_the_same_eleven_rows_in_the_fs_order, which makes the
        // 1-based index a stable name for a row.
        exercises.ShouldEndWith(
            "FS-13 §Fixtures row " + (index + 1).ToString(CultureInfo.InvariantCulture) + ".",
            customMessage: $"{fixtureId}/README.md must name its own row of the table.");

        foreach (string heading in (string[])
            ["## Intent", "## The pair", "## Why the expected values hold", "## Provenance"])
        {
            lines.ShouldContain(heading, $"{fixtureId}/README.md");
        }

        // And provenance is a section with something in it — the WI's "exactly how the pair was
        // produced" is the half of a fixture README that cannot be re-derived from the bytes.
        int provenance = Array.IndexOf(lines, "## Provenance");
        lines.Skip(provenance + 1).Any(line => line.Trim().Length > 0).ShouldBeTrue(
            $"{fixtureId}/README.md's Provenance section is empty.");
    }

    [Fact]
    public void The_only_region_file_in_the_tree_is_the_shape_its_readme_documents()
    {
        Fragment fragment = Read(HarnessPairs.ColourDelta);
        fragment.ProbeRegions.ShouldBe(HarnessPairs.RegionsFileName);

        // The pair's OWN colour difference, not RUBRIC M4's threshold — FS-13 §Fixtures row 10 says
        // CIEDE2000 ≈ 8 and this is where that 8 is committed. The tolerance is sized in the
        // fixture's README: nine times the spread across the three legitimate D65 white points, and
        // small enough that an implementation which reached for D50 instead (5.86) is rejected.
        fragment.RegionColourError.ShouldNotBeNull();
        fragment.RegionColourError.Expected.ShouldBe(8.0);
        fragment.RegionColourError.Tolerance.ShouldBe(0.05);

        using var regions = JsonDocument.Parse(
            File.ReadAllText(
                HarnessFixturePaths.FixtureFile(HarnessPairs.ColourDelta, HarnessPairs.RegionsFileName)));

        JsonElement root = regions.RootElement;
        root.GetProperty("schemaVersion").GetInt32().ShouldBe(1);
        root.GetProperty("units").GetString().ShouldBe(
            "points, top-left origin, relative to the page media box");

        JsonElement[] declared = [.. root.GetProperty("regions").EnumerateArray()];
        declared.Length.ShouldBe(1);

        JsonElement region = declared[0];
        region.GetProperty("page").GetInt32().ShouldBe(1);
        region.GetProperty("kind").GetString().ShouldBeOneOf("cf", "chart");

        // The region is exactly the rectangle both halves fill, which is what makes the eroded mask
        // hold only interior pixels of the two flat fills — and so what makes the region's mean
        // colour error the pair's own colour difference rather than that number diluted by white.
        region.GetProperty("leftPt").GetDouble().ShouldBe(HarnessPairs.FieldLeftPt);
        region.GetProperty("topPt").GetDouble().ShouldBe(HarnessPairs.FieldTopPt);
        region.GetProperty("widthPt").GetDouble().ShouldBe(HarnessPairs.CfProbeWidthPt);
        region.GetProperty("heightPt").GetDouble().ShouldBe(HarnessPairs.CfProbeHeightPt);

        // Top-left origin, inside the media box (FS-00 §6).
        (region.GetProperty("leftPt").GetDouble() + region.GetProperty("widthPt").GetDouble())
            .ShouldBeLessThanOrEqualTo(HarnessPairs.PageWidthPt);
        (region.GetProperty("topPt").GetDouble() + region.GetProperty("heightPt").GetDouble())
            .ShouldBeLessThanOrEqualTo(HarnessPairs.PageHeightPt);
    }

    /// <summary>Opens a committed half of a pair from disk.</summary>
    /// <param name="fixtureId">The fixture.</param>
    /// <param name="fileName">The half.</param>
    /// <returns>The opened document.</returns>
    private static PdfDocument OpenCommitted(string fixtureId, string fileName) =>
        PdfDocument.Open(File.ReadAllBytes(HarnessFixturePaths.FixtureFile(fixtureId, fileName)));

    /// <summary>One SSIM bound, as a fragment states it.</summary>
    /// <param name="bound">The bound.</param>
    /// <returns>A phrase for an assertion message.</returns>
    private static string Describe(SsimBound bound) => string.Create(
        CultureInfo.InvariantCulture,
        $"page {bound.Page} {bound.Kind} {bound.Value:0.####}");

    /// <summary>The drift an FS row states, in points.</summary>
    /// <param name="row">The row, whose Key-assertions cell reads "… dx = N pt → …".</param>
    /// <returns>The stated drift.</returns>
    /// <remarks>
    /// Hand-parsed rather than matched, for the reason the class remark gives about the tables: a
    /// pattern engine would be a package reference under FS-00 §5 for two cells.
    /// </remarks>
    private static double StatedDriftPt(FsRow row)
    {
        const string Marker = "dx = ";
        const string Unit = " pt";

        int at = row.KeyAssertions.IndexOf(Marker, StringComparison.Ordinal);
        at.ShouldBeGreaterThanOrEqualTo(
            0,
            $"{row.Id}: FS-13 §Fixtures' Key assertions cell states no drift — '{row.KeyAssertions}'.");

        int from = at + Marker.Length;
        int to = row.KeyAssertions.IndexOf(Unit, from, StringComparison.Ordinal);
        to.ShouldBeGreaterThan(from, row.Id);

        return double.Parse(
            row.KeyAssertions[from..to],
            NumberStyles.Float,
            CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// How far a drift pair's candidate moved the words it moved, measured from the committed
    /// bytes: the words that did not move must not have, and the ones that did must agree.
    /// </summary>
    /// <param name="fixtureId">The fixture.</param>
    /// <returns>The shift in points, and how many words share it.</returns>
    private static (double ShiftPt, int MovedWords) MeasureColumnShift(string fixtureId)
    {
        using PdfDocument oracle = OpenCommitted(fixtureId, HarnessPairs.OracleFileName);
        using PdfDocument candidate = OpenCommitted(fixtureId, HarnessPairs.CandidateFileName);

        oracle.NumberOfPages.ShouldBe(1, fixtureId);
        candidate.NumberOfPages.ShouldBe(1, fixtureId);

        Word[] before = [.. oracle.GetPage(1).GetWords()];
        Word[] after = [.. candidate.GetPage(1).GetWords()];

        after.Length.ShouldBe(before.Length, $"{fixtureId}: a drift pair moves words, it loses none.");

        List<double> shifts = [];
        for (int index = 0; index < before.Length; index++)
        {
            after[index].Text.ShouldBe(
                before[index].Text,
                $"{fixtureId}: word {index.ToString(CultureInfo.InvariantCulture)}.");

            double dx = Math.Round(
                after[index].Letters[0].StartBaseLine.X - before[index].Letters[0].StartBaseLine.X,
                3);

            if (dx != 0.0)
            {
                shifts.Add(dx);
            }
        }

        // One magnitude, or the drift the fixture claims is not a single edge line's.
        double[] distinct = [.. shifts.Distinct()];
        distinct.Length.ShouldBe(
            1,
            $"{fixtureId}: the moved words must share one shift. Found: "
                + string.Join(", ", distinct.Select(shift => shift.ToString("0.###", CultureInfo.InvariantCulture))));

        return (distinct[0], shifts.Count);
    }

    /// <summary>The fragment keys the tree README's §3 table documents, in the README's order.</summary>
    /// <returns>The keys.</returns>
    private static string[] DocumentedFragmentKeys()
    {
        List<string> keys = [];
        bool inSection = false;
        foreach (string line in File.ReadLines(HarnessFixturePaths.HarnessFixturesReadme))
        {
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                inSection = line.StartsWith(FragmentSchemaHeadingPrefix, StringComparison.Ordinal);
                continue;
            }

            if (!inSection || !line.StartsWith("| `", StringComparison.Ordinal))
            {
                continue;
            }

            // The first cell is the key, backticked; later cells hold backticks of their own.
            keys.Add(line.Split('|')[1].Trim().Trim('`'));
        }

        return [.. keys];
    }

    /// <summary>Reads and materialises one fixture's expected fragment.</summary>
    /// <param name="fixtureId">The fixture.</param>
    /// <returns>The fragment.</returns>
    private static Fragment Read(string fixtureId)
    {
        using var json = JsonDocument.Parse(
            File.ReadAllText(HarnessFixturePaths.FixtureFile(fixtureId, HarnessPairs.FragmentFileName)));

        JsonElement root = json.RootElement;
        JsonElement ssim = root.GetProperty("ssimPerPage");
        JsonElement verdict = root.GetProperty("verdict");

        return new Fragment(
            root.GetProperty("schemaVersion").GetInt32(),
            root.GetProperty("fixtureId").GetString() ?? string.Empty,
            root.GetProperty("exercises").GetString() ?? string.Empty,
            root.GetProperty("pages").GetProperty("oracle").GetInt32(),
            root.GetProperty("pages").GetProperty("candidate").GetInt32(),
            [.. root.GetProperty("stepsSkipped").EnumerateArray().Select(step => step.GetInt32())],
            ssim.ValueKind == JsonValueKind.Null ? null : [.. ssim.EnumerateArray().Select(Bound)],
            root.GetProperty("probeRegions").GetString(),
            ReadColourError(root.GetProperty("regionColourError")),
            Codes(root, "criticalCodes"),
            Codes(root, "majorCodes"),
            Codes(root, "minorCodesAtLeast"),
            Codes(root, "forbiddenCodes"),
            root.GetProperty("totalFindings") is { ValueKind: JsonValueKind.Null }
                ? null
                : root.GetProperty("totalFindings").GetInt32(),
            verdict.GetProperty("band").GetString() ?? string.Empty,
            verdict.GetProperty("acceptable").GetBoolean());
    }

    /// <summary>One exported PDF of FS-13 §Fixtures row 12's two trees.</summary>
    /// <param name="build">The <c>&lt;build&gt;-&lt;channelCode&gt;</c>.</param>
    /// <param name="id">The corpus id.</param>
    /// <returns>The absolute path.</returns>
    private static string RebaselinePdf(string build, string id) => Path.Combine(
        HarnessFixturePaths.Fixture(HarnessPairs.RebaselineDrift),
        HarnessPairs.RebaselineOracleDirectory,
        build,
        id + ".pdf");

    /// <summary>The strings of one array property of a review row.</summary>
    /// <param name="row">The row.</param>
    /// <param name="property">The property name.</param>
    /// <returns>Its values, in document order.</returns>
    private static IEnumerable<string> Strings(JsonElement row, string property) =>
        row.GetProperty(property).EnumerateArray().Select(code => code.GetString() ?? string.Empty);

    /// <summary>Reads the <c>regionColourError</c> object, or null where a row constrains none.</summary>
    /// <param name="element">The property's value.</param>
    /// <returns>The stated colour error, or null.</returns>
    private static ColourError? ReadColourError(JsonElement element) =>
        element.ValueKind == JsonValueKind.Null
            ? null
            : new ColourError(
                element.GetProperty("expected").GetDouble(),
                element.GetProperty("tolerance").GetDouble());

    /// <summary>Reads one <c>ssimPerPage</c> entry, whose single bound names its own kind.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The bound.</returns>
    private static SsimBound Bound(JsonElement entry)
    {
        int page = entry.GetProperty("page").GetInt32();
        foreach (string kind in (string[])["exactly", "atMost"])
        {
            if (entry.TryGetProperty(kind, out JsonElement value))
            {
                return new SsimBound(page, kind, value.GetDouble());
            }
        }

        throw new InvalidOperationException(
            $"ssimPerPage entry for page {page.ToString(CultureInfo.InvariantCulture)} states no bound.");
    }

    /// <summary>Reads a code array.</summary>
    /// <param name="root">The fragment root.</param>
    /// <param name="property">The property name.</param>
    /// <returns>The codes, in the order stated.</returns>
    private static string[] Codes(JsonElement root, string property) =>
    [
        .. root.GetProperty(property)
            .EnumerateArray()
            .Select(code => code.GetString() ?? string.Empty),
    ];

    /// <summary>FS-13 §3.1's closed set of finding codes, in the FS's order.</summary>
    /// <returns>The nineteen codes.</returns>
    private static List<string> FindingCodes()
    {
        string line = File.ReadLines(HarnessFixturePaths.Fs13)
            .FirstOrDefault(l => l.StartsWith(ClosedSetPrefix, StringComparison.Ordinal))
            ?? throw new InvalidOperationException(
                $"No line starting '{ClosedSetPrefix}' in {HarnessFixturePaths.Relative(HarnessFixturePaths.Fs13)}.");

        List<string> codes = [];
        foreach (string chunk in line.Split('`').Where((_, index) => index % 2 == 1))
        {
            codes.Add(chunk);
        }

        return codes;
    }

    /// <summary>FS-13's Fixtures table, in the FS's order.</summary>
    /// <returns>The eleven rows.</returns>
    private static List<FsRow> FixturesTable()
    {
        List<FsRow> rows = [];
        bool inSection = false;
        foreach (string line in File.ReadLines(HarnessFixturePaths.Fs13))
        {
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                inSection = string.Equals(line.Trim(), FixturesHeading, StringComparison.Ordinal);
                continue;
            }

            if (!inSection || !line.StartsWith("| harness-", StringComparison.Ordinal))
            {
                continue;
            }

            string[] cells = [.. line.Split('|').Select(cell => cell.Trim())];

            // A leading and a trailing empty cell come from the row's outer pipes.
            cells.Length.ShouldBe(5, line);
            rows.Add(new FsRow(cells[1], cells[2], cells[3]));
        }

        return rows;
    }
}
