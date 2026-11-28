using System.Text.Json;

namespace Rendlio.Harness;

/// <summary>
/// FS-13 §3 step 3's per-sheet half: the pairing rule, the finding it produces, and the committed
/// instance of the case the document-level rule cannot see (§Fixtures row 19).
/// </summary>
/// <remarks>
/// <para>The fixture is read rather than restated. Its two documents are a v2 <c>oracle.json</c> and
/// an FS-09 compat report, and the point of committing them is that the comparison is exercised
/// through the same readers a real run uses — <c>OracleRecord.TryRead</c> is the harness binary's
/// and is reached from <c>tests/Rendlio.Harness.Cli.Tests</c>, so what this suite reads is the
/// <c>sheetPages</c> array directly and the report through
/// <see cref="CompatReportFacts.Read"/>.</para>
/// <para>The unit rows below are not the fixture's: each names a rule the fixture exercises only
/// incidentally — pairing by name across a differing ordinal, a duplicate name, a report row with no
/// <c>pages</c> — and a fixture carrying all of them would be a fixture about nothing in
/// particular.</para>
/// </remarks>
public sealed class SheetPageCountTests
{
    [Fact]
    public void The_fixtures_two_documents_diverge_on_two_sheets_while_their_totals_agree()
    {
        (IReadOnlyList<OracleSheetPages> oracle, CompatReportFacts report) = Fixture();

        IReadOnlyList<SheetPagePair> pairs = Pair(oracle, report.Sheets);

        // The claim the whole amendment rests on: a run whose document totals agree, so the
        // document-level rule is silent, and whose sheets do not.
        pairs.Sum(pair => pair.Oracle).ShouldBe(6);
        pairs.Sum(pair => pair.Candidate).ShouldBe(6);

        pairs.Select(pair => pair.Name).ShouldBe(["Summary", "Detail"], ignoreOrder: false);

        IReadOnlyList<PipelineFinding> findings = SheetPageCounts.Findings(pairs);
        findings.Select(finding => finding.Code)
            .ShouldBe([FindingCodes.SheetPageCount, FindingCodes.SheetPageCount]);
        findings.ShouldAllBe(finding => finding.Severity == FindingSeverity.Critical);

        // Verbatim, because FS-13 §3 step 3 requires the finding to name the sheet and both counts
        // and RUBRIC §1.3 requires it to be reproducible from them. A message that stopped carrying
        // one of the three reddens here and nowhere else.
        findings.Select(finding => finding.Detail).ShouldBe(Expected("details"));
    }

    [Fact]
    public void A_hidden_oracle_sheet_is_excluded_rather_than_compared_as_zero()
    {
        (IReadOnlyList<OracleSheetPages> oracle, CompatReportFacts report) = Fixture();

        // Scratch is `visible: false` with a page count of 9 on the oracle side and 0 on the
        // candidate's. Comparing it would be a third CRITICAL about a sheet neither side printed:
        // Excel did not export that sheet, so whatever `PageSetup.Pages.Count` answers for it is not
        // a measurement of this export. WHAT it answers there is unmeasured — no rig is commissioned
        // and no export exists — and this rule does not rest on it. The exclusion keys on the
        // `visible` flag the same reading carries; FS-13 OPEN-33 holds the discovery task. The 9 is
        // an arbitrary value placed far from 0 so a rule that compared the row could not pass by
        // coincidence.
        oracle.Single(sheet => !sheet.Visible).Pages.ShouldBe(9);
        report.Sheets.Single(sheet => string.Equals(sheet.Name, "Scratch", StringComparison.Ordinal))
            .Pages.ShouldBe(0);

        Pair(oracle, report.Sheets)
            .ShouldNotContain(pair => string.Equals(pair.Name, "Scratch", StringComparison.Ordinal));
    }

    [Fact]
    public void The_fragment_states_what_the_two_documents_hold()
    {
        // The fragment and the documents are two statements of one fact and drift apart unless one
        // is checked against the other — the honesty rows' rule, one fixture shape over.
        (IReadOnlyList<OracleSheetPages> oracle, CompatReportFacts report) = Fixture();

        using var fragment = JsonDocument.Parse(File.ReadAllText(FragmentPath));
        JsonElement root = fragment.RootElement;

        root.GetProperty("fixtureId").GetString().ShouldBe(HarnessPairs.SheetPageCount);
        root.GetProperty("exercises").GetString()
            .ShouldBe(ExercisesCell(), "the fragment quotes FS-13 §Fixtures' own Exercises cell");

        IReadOnlyList<SheetPagePair> pairs = Pair(oracle, report.Sheets);
        Strings(root, "comparedSheets").ShouldBe([.. pairs.Select(pair => pair.Name)]);
        Strings(root, "excludedSheets")
            .ShouldBe([.. oracle.Where(sheet => !sheet.Visible).Select(sheet => sheet.Name)]);

        root.GetProperty("oracleTotal").GetInt32().ShouldBe(pairs.Sum(pair => pair.Oracle));
        root.GetProperty("candidateTotal").GetInt32().ShouldBe(pairs.Sum(pair => pair.Candidate));
        root.GetProperty("documentCountsAgree").GetBoolean().ShouldBeTrue();
        root.GetProperty("totalFindings").GetInt32().ShouldBe(SheetPageCounts.Findings(pairs).Count);

        // The forbidden code is the wrong answer that looks plausible: a pipeline deriving the
        // document-level finding from a per-sheet divergence would report a page-count mismatch on a
        // file whose page counts match.
        Strings(root, "forbiddenCodes").ShouldBe([FindingCodes.PageCount]);
        Strings(root, "criticalCodes")
            .ShouldBe([FindingCodes.SheetPageCount, FindingCodes.SheetPageCount]);
    }

    [Fact]
    public void Sheets_are_paired_by_name_across_a_differing_ordinal()
    {
        // Excel's Worksheets collection skips chart sheets and FS-09 §2's `index` does not, so the
        // two sides disagree about position whenever a workbook has one. Pairing by index would
        // compare Alpha against Beta here and report two findings about sheets that agree.
        IReadOnlyList<SheetPagePair> pairs = Pair(
            [new OracleSheetPages("Alpha", true, 3), new OracleSheetPages("Beta", true, 5)],
            [new ReportedSheet("Beta", 0, true, 5), new ReportedSheet("Alpha", 7, true, 3)]);

        // Oracle order, so two runs over one workbook report in one order.
        pairs.Select(pair => pair.Name).ShouldBe(["Alpha", "Beta"], ignoreOrder: false);
        SheetPageCounts.Findings(pairs).ShouldBeEmpty();
    }

    [Fact]
    public void A_report_row_with_no_pages_is_not_compared()
    {
        // FS-09 §2 makes `pages` optional and a diagnose run writes none. Read as zero it would
        // report every sheet of every such run as diverging.
        Pair(
                [new OracleSheetPages("Alpha", true, 3)],
                [new ReportedSheet("Alpha", 0, true, null)])
            .ShouldBeEmpty();
    }

    [Fact]
    public void A_duplicate_sheet_name_is_dropped_rather_than_resolved_to_one_of_the_two()
    {
        // FS-01 forbids duplicate sheet names, so a report carrying them is a document this
        // comparison cannot read. Taking the first would attribute one sheet's pages to another and
        // produce a CRITICAL nobody could reproduce.
        Pair(
                [new OracleSheetPages("Alpha", true, 3)],
                [new ReportedSheet("Alpha", 0, true, 3), new ReportedSheet("Alpha", 1, true, 9)])
            .ShouldBeEmpty();
    }

    [Fact]
    public void The_unpaired_names_are_the_pairings_own_leavings_and_not_a_second_reading()
    {
        // `harness pagecount` prints all four members of this record, and before they were derived
        // here it re-filtered the same two lists beside the table — so a change inside the pairing
        // reached the pairs without reaching the names printed under them. The duplicate is the case
        // that showed it: dropped from the lookup here, it was listed TWICE under "candidate only"
        // there. One traversal, so the two cannot disagree.
        SheetPageComparison compared = SheetPageCounts.Compare(
            [
                new OracleSheetPages("Alpha", true, 3),
                new OracleSheetPages("Scratch", false, 9),
                new OracleSheetPages("Gamma", true, 4),
            ],
            [
                new ReportedSheet("Alpha", 0, true, 3),
                new ReportedSheet("Alpha", 1, true, 9),
                new ReportedSheet("Delta", 2, true, 1),
                new ReportedSheet("Epsilon", 3, true, null),
            ]);

        compared.Pairs.ShouldBeEmpty("the one name both sides carry is the duplicated one");
        compared.Findings.ShouldBeEmpty();

        // Hidden oracle sheets are excluded from the comparison, so they are not unpaired either —
        // listing Scratch here would ask a reader to account for a sheet nobody compared.
        compared.OracleOnly.ShouldBe(["Alpha", "Gamma"], ignoreOrder: false);

        // Alpha once, though the report declares it twice: the count of declarations is a parsing
        // fact and this table is about pagination. Epsilon is absent because it carries no `pages`,
        // which is the same filter the pairing applies.
        compared.CandidateOnly.ShouldBe(["Alpha", "Delta"], ignoreOrder: false);
    }

    /// <summary>What <see cref="SheetPageCounts.Compare"/> paired, for the rows that assert on that half alone.</summary>
    /// <param name="oracle">The sidecar's <c>sheetPages</c>.</param>
    /// <param name="candidate">The compat report's <c>sheets[]</c>.</param>
    /// <returns>The pairs.</returns>
    /// <remarks>
    /// Here rather than on <see cref="SheetPageCounts"/>: the comparison has two callers outside the
    /// suites and both take the whole <see cref="SheetPageComparison"/>, so a pairs-only overload
    /// beside it would be a member of the rule that nothing but this file calls — a member no
    /// caller of the rule exercises is one that can drift away from the rule without reddening
    /// anything (RE-1145).
    /// </remarks>
    private static IReadOnlyList<SheetPagePair> Pair(
        IReadOnlyList<OracleSheetPages> oracle,
        IReadOnlyList<ReportedSheet> candidate) => SheetPageCounts.Compare(oracle, candidate).Pairs;

    /// <summary>The fixture's two documents, through the readers a run uses.</summary>
    /// <returns>The sidecar's <c>sheetPages</c> and the report's facts.</returns>
    private static (IReadOnlyList<OracleSheetPages> Oracle, CompatReportFacts Report) Fixture()
    {
        using var sidecar = JsonDocument.Parse(
            File.ReadAllText(
                HarnessFixturePaths.FixtureFile(
                    HarnessPairs.SheetPageCount,
                    HarnessPairs.OracleSidecarFileName)));

        IReadOnlyList<OracleSheetPages> oracle =
        [
            .. sidecar.RootElement.GetProperty(OracleSheetPagesProperty).EnumerateArray()
                .Select(static entry => new OracleSheetPages(
                    entry.GetProperty("name").GetString()!,
                    entry.GetProperty("visible").GetBoolean(),
                    entry.GetProperty("pages").GetInt32())),
        ];

        CompatReportFacts report = CompatReportFacts.Read(
            File.ReadAllText(
                HarnessFixturePaths.FixtureFile(
                    HarnessPairs.SheetPageCount,
                    HarnessPairs.ReportFileName)))
            .ShouldNotBeNull();

        return (oracle, report);
    }

    /// <summary>The <c>sheetPages</c> member of a v2 sidecar (FS-13 §2.2 rule 3).</summary>
    private const string OracleSheetPagesProperty = "sheetPages";

    private static string FragmentPath =>
        HarnessFixturePaths.FixtureFile(
            HarnessPairs.SheetPageCount,
            HarnessPairs.SheetPagesFragmentFileName);

    /// <summary>FS-13 §Fixtures' Exercises cell for this row, read from the FS.</summary>
    /// <returns>The cell's text.</returns>
    private static string ExercisesCell()
    {
        string[] cells = File.ReadAllLines(HarnessFixturePaths.Fs13)
            .Single(line => line.StartsWith("| " + HarnessPairs.SheetPageCount + " |", StringComparison.Ordinal))
            .Split('|');

        return cells[2].Trim();
    }

    private static IReadOnlyList<string> Strings(JsonElement root, string property) =>
        [.. root.GetProperty(property).EnumerateArray().Select(static value => value.GetString()!)];

    private static IReadOnlyList<string> Expected(string property)
    {
        using var fragment = JsonDocument.Parse(File.ReadAllText(FragmentPath));
        return Strings(fragment.RootElement, property);
    }
}
