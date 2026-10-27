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
/// that re-derives what can be re-derived: that every code is one of FS-13 §3.1's eighteen, that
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

    [Fact]
    public void The_fs_table_is_the_eleven_rows_this_tree_has()
    {
        List<FsRow> rows = FixturesTable();

        // Self-check first: a renamed heading would make every assertion below pass over nothing.
        rows.Count.ShouldBe(
            11,
            $"{HarnessRepoPaths.Relative(HarnessRepoPaths.Fs13)} §Fixtures should hold eleven rows. "
                + "Found: " + string.Join(", ", rows.Select(row => row.Id)));

        string[] onDisk =
        [
            .. Directory.EnumerateDirectories(HarnessRepoPaths.HarnessFixtures)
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
    public void The_generator_knows_the_same_eleven_rows_in_the_fs_order()
    {
        HarnessPairs.AllIncludingMetaInvalid.ShouldBe(
            [.. FixturesTable().Select(row => row.Id)],
            ignoreOrder: false,
            customMessage: "HarnessPairs must list FS-13 §Fixtures' rows in the FS's order, so a "
                + "reader of one is reading the other.");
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
                if (!File.Exists(HarnessRepoPaths.FixtureFile(fixtureId, fileName)))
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
        // is asserted in tests/Rendlio.Harness.Cli.Tests/FixtureTests.cs. It is here so the eleven
        // rows are pinned from one place, and this states what it is NOT so nobody "completes" it
        // with a pair that would never be scored.
        string directory = HarnessRepoPaths.Fixture(HarnessPairs.MetaInvalid);

        File.Exists(Path.Combine(directory, "README.md")).ShouldBeTrue();
        File.Exists(Path.Combine(directory, "public", "PUB-0001", "meta.yaml")).ShouldBeTrue();

        Directory.EnumerateFiles(directory, "*.pdf", SearchOption.AllDirectories).ShouldBeEmpty();
        File.Exists(Path.Combine(directory, HarnessPairs.FragmentFileName)).ShouldBeFalse();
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
                .EnumerateFiles(HarnessRepoPaths.HarnessFixtures, "*.xls*", SearchOption.AllDirectories)
                .Select(HarnessRepoPaths.Relative),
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

        // Self-check: FS-13 §3.1 declares eighteen. A parse that found none would make this vacuous.
        closedSet.Count.ShouldBe(18, string.Join(", ", closedSet));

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
            File.Exists(HarnessRepoPaths.FixtureFile(fixtureId, regionFile)).ShouldBeTrue(
                $"{fixtureId}/{regionFile}");
        }
        else
        {
            File.Exists(HarnessRepoPaths.FixtureFile(fixtureId, HarnessPairs.RegionsFileName))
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
                HarnessRepoPaths.FixtureFile(HarnessPairs.ColourDelta, HarnessPairs.RegionsFileName)));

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
        PdfDocument.Open(File.ReadAllBytes(HarnessRepoPaths.FixtureFile(fixtureId, fileName)));

    /// <summary>Reads and materialises one fixture's expected fragment.</summary>
    /// <param name="fixtureId">The fixture.</param>
    /// <returns>The fragment.</returns>
    private static Fragment Read(string fixtureId)
    {
        using var json = JsonDocument.Parse(
            File.ReadAllText(HarnessRepoPaths.FixtureFile(fixtureId, HarnessPairs.FragmentFileName)));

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
    /// <returns>The eighteen codes.</returns>
    private static List<string> FindingCodes()
    {
        string line = File.ReadLines(HarnessRepoPaths.Fs13)
            .FirstOrDefault(l => l.StartsWith(ClosedSetPrefix, StringComparison.Ordinal))
            ?? throw new InvalidOperationException(
                $"No line starting '{ClosedSetPrefix}' in {HarnessRepoPaths.Relative(HarnessRepoPaths.Fs13)}.");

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
        foreach (string line in File.ReadLines(HarnessRepoPaths.Fs13))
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
