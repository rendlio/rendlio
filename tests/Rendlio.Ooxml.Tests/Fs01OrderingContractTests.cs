using System.Reflection;
using System.Text.Json;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The one order FS-01 §7 and FS-09 §6 now agree on, and the two documents' agreement itself.
/// </summary>
/// <remarks>
/// <para>
/// These two sentences used to state different orders for the same output — §7 sorted by
/// (sheet index, part name, row, column, code) with workbook-level warnings first, FS-09 §6 by
/// (severity descending, code, location). <see cref="ReportBuilder.Build"/> implemented FS-09's,
/// which is why the divergence was a document conflict and never a defect. FS-01 OPEN-36 settled
/// it in FS-09's favour and turned §7's sentence into a pointer; FS-09 OPEN-3 was re-scoped to its
/// retention half in the same change.
/// </para>
/// <para>
/// Every assertion below is therefore an <em>agreement</em> assertion: it holds only while both
/// documents and the accumulator say the same thing. The first three are what the order actually
/// does to real output — including the two cases the withdrawn key would have got wrong — and the
/// two more are the fence: the published location model that makes the withdrawn key unbuildable,
/// and a gate that refuses ordering-key vocabulary anywhere in FS-01 §7.
/// </para>
/// <para>
/// That last one is deliberately one-sided, and the asymmetry is the point. No assertion here
/// compares §7's text to FS-09 §6's, because §7 holds no key to compare: the fix for a document
/// that drifted was to stop it restating the rule at all, not to bolt a text-equality check onto
/// two sentences that would then have to be edited in lockstep forever. FS-09 §6 owns the key and
/// stays free to change it; with nothing in FS-01 for it to contradict, an edit there cannot
/// silently reopen OPEN-36. A summary in §7 — even a faithful one — would put that back.
/// </para>
/// </remarks>
/// <para>
/// Every assertion described above reads a single fixture. The group after the fence sweeps FS-09
/// §6's key across every fixture the FS-01 front landed, and covers the section's other two
/// ordering rules — feature entries by id then status, and a feature entry's <c>locations</c>
/// ordinal-ordered — neither of which a single fixture reaches.
/// </para>
public sealed class Fs01OrderingContractTests
{
    private const string Fs01 = "docs/FS/FS-01-parsing-model-styles.md";
    private const string Fs09 = "docs/FS/FS-09-compat-report.md";

    /// <summary>The key §7 stated before OPEN-36, quoted so the OPEN-36 row can be checked for it.</summary>
    private const string WithdrawnKey = "(sheet index, part name, row, column, code)";

    /// <summary>
    /// Words §7 may not use. They are the ones any natural restatement of an ordering key
    /// reaches for — not a proof that none can be worded around them: a deliberate paraphrase
    /// naming none of the eight passes, and a deliberate paraphrase is not the silent drift this
    /// gate exists to stop.
    /// The first three are the withdrawn key's own; the rest are FS-09 §6's, so a <em>faithful</em>
    /// summary in §7 is refused as firmly as a stale one — which is the whole point.
    /// </summary>
    private static readonly string[] OrderingVocabulary =
    [
        "sheet index",
        "part name",
        "row, column",
        "sorted by",
        "severity",
        "descending",
        "ordinal",
        "(sheet, ref, objectId)",
    ];

    /// <summary>The multi-sheet input: four sheets of three different kinds (§4.1, §4.9).</summary>
    private const string MultiSheet = ParseFixtures.WorkbookSheets;

    /// <summary>Every fixture this front landed, shared with the determinism sweep.</summary>
    public static TheoryData<string> FrontInputs => Fs01DeterminismTests.FrontInputs;

    [Fact]
    public void The_detect_only_fixture_comes_out_in_the_order_both_modules_now_state()
    {
        // Ten warnings across eight codes and two severities, from the one fixture that raises a
        // whole §2.2 part table at once. The `warn` codes come first in code order, then the
        // `info` ones — which is FS-09 §6 read straight off.
        IReadOnlyList<ReportWarning> warnings = Read().Warnings;

        warnings.Select(static warning => warning.Code).ShouldBe(
            [
                ParseWarnings.VbaProjectPresent,        // W1010 warn
                ParseWarnings.ExternalLinksPresent,     // W1011 warn
                ParseWarnings.IgnoredPart,              // W1012 warn ×3 — connections, customXml, pivotCache
                ParseWarnings.IgnoredPart,
                ParseWarnings.IgnoredPart,
                ParseWarnings.DataValidationSkipped,    // W1015 warn
                ParseWarnings.CellOutsideSheetLimits,   // W1016 warn
                ParseWarnings.CommentsPresent,          // W1013 info
                ParseWarnings.PhoneticGuidePresent,     // W1025 info
                ParseWarnings.ProtectionPresent,        // W1027 info
            ]);

        // The same list re-derived from the FS-09 §6 key rather than transcribed, so the assertion
        // above states the rule and not just this fixture's bytes. Ties on (severity, code) — the
        // three W1012s — are FS-09's "break stably in recording order", which a re-sort of the
        // *output* cannot re-derive: re-sorting reproduces whatever order it was handed. Nor does
        // reading the fixture twice reach it, since an unstable sort can be perfectly
        // reproducible. Stability is pinned where a tie is spelled out end to end instead — by
        // FillFixtureTests.The_pattern_fixture_raises_exactly_seventeen_W2003, seventeen W2003s
        // tying on severity, code and location, asserted in the order the part wrote the fills,
        // and by FillReaderTests' de-DE/tr-TR decimal-comma case, two W2010s in the order the
        // reader met the attributes. Both go red if the sort stops being stable.
        warnings.ShouldBe(
            [
                .. warnings
                    .OrderByDescending(static warning => warning.Severity)
                    .ThenBy(static warning => warning.Code, StringComparer.Ordinal)
                    .ThenBy(static warning => warning.Location, ReportLocationComparer.Instance),
            ]);
    }

    [Fact]
    public void A_workbook_level_info_follows_a_sheet_located_warn_because_severity_leads()
    {
        // The half of the withdrawn key the fixture disproves on its own: §7 said "workbook-level
        // warnings first", and W1013 is both workbook-level and `info`, so it comes out *after*
        // the sheet-located W1015 and W1016. Severity leads; position does not.
        List<ReportWarning> warnings = [.. Read().Warnings];

        ReportWarning comments = warnings.Single(static warning =>
            string.Equals(warning.Code, ParseWarnings.CommentsPresent, StringComparison.Ordinal));

        comments.Severity.ShouldBe(WarningSeverity.Info);
        comments.Location.ShouldBeNull();

        int commentsAt = warnings.IndexOf(comments);
        string[] located = [ParseWarnings.DataValidationSkipped, ParseWarnings.CellOutsideSheetLimits];
        foreach (string code in located)
        {
            ReportWarning warning = warnings.Single(w =>
                string.Equals(w.Code, code, StringComparison.Ordinal));

            warning.Severity.ShouldBe(WarningSeverity.Warn, code);
            warning.Location.ShouldNotBeNull(code).Sheet.ShouldBe(ParseFixtures.DetectOnlySheet, code);
            warnings.IndexOf(warning).ShouldBeLessThan(commentsAt, code);
        }
    }

    [Fact]
    public void Warnings_across_three_sheets_come_out_by_severity_and_code_not_by_sheet()
    {
        // No committed fixture of the FS-01 front makes this case — each puts its located warnings
        // on a single sheet, which is how the divergence survived to OPEN-36. Two infos on the
        // first sheet, one warn each on the second and third; recorded in an order that is neither
        // the sheet order nor the answer, so nothing but the key can produce the result.
        var builder = new ReportBuilder(GuardedRun.Messages);
        builder.Warn(ParseWarnings.CommentsPresent, WarningSeverity.Info, [], ReportLocation.ForSheet("Alpha"));
        builder.Warn(ParseWarnings.ProtectionPresent, WarningSeverity.Info, [], ReportLocation.ForSheet("Alpha"));
        builder.Warn(
            ParseWarnings.CellOutsideSheetLimits,
            WarningSeverity.Warn,
            ["XFE9"],
            ReportLocation.ForCell("Gamma", "XFE9"));
        builder.Warn(
            ParseWarnings.OverlappingMergedRange,
            WarningSeverity.Warn,
            ["A1:B2"],
            ReportLocation.ForCell("Beta", "A1:B2"));

        IReadOnlyList<ReportWarning> warnings =
            builder.Build(GuardedRun.Envelope([], TerminalCondition.None)).Warnings;

        warnings.Select(static warning => (warning.Location?.Sheet, warning.Code)).ShouldBe(
            [
                ("Gamma", ParseWarnings.CellOutsideSheetLimits),
                ("Beta", ParseWarnings.OverlappingMergedRange),
                ("Alpha", ParseWarnings.CommentsPresent),
                ("Alpha", ParseWarnings.ProtectionPresent),
            ]);

        // The rejected answer, computed rather than transcribed. §7's key led with the sheet, and
        // the closest it can get with components that exist is (sheet, ref) — so this is what §7
        // would have published for these four warnings. Deriving it beats restating the ShouldBe
        // above negated, which could not fail: the sequence is already fixed by then, so it would
        // have been documentation posing as coverage.
        IReadOnlyList<string?> byPosition =
        [
            .. warnings
                .OrderBy(static warning => warning.Location?.Sheet, StringComparer.Ordinal)
                .ThenBy(static warning => warning.Location?.Ref, StringComparer.Ordinal)
                .Select(static warning => warning.Location?.Sheet),
        ];

        byPosition.ShouldBe(["Alpha", "Alpha", "Beta", "Gamma"]);
        warnings.Select(static warning => warning.Location?.Sheet).ShouldNotBe(byPosition);
    }

    [Fact]
    public void The_published_location_model_has_three_components_so_the_withdrawn_key_cannot_be_built()
    {
        // Two of the withdrawn key's five components — a sheet *index* and a part name — are not
        // in FS-09 §2's location at all. Reinstating §7's key was therefore never a wording fix:
        // it needs a schema change with a migration story, which is reason (2) of OPEN-36.
        //
        // The *published* schema is what that reason rests on — a consumer is promised the JSON,
        // not the CLR record — so it is asserted first, and `additionalProperties: false` is the
        // half that does the work: the schema does not merely omit a part name, it refuses one.
        using var schema = JsonDocument.Parse(
            File.ReadAllBytes(Path.Combine(RepoPaths.Root, "schemas", "compat-report.v1.schema.json")));

        JsonElement location = schema.RootElement.GetProperty("$defs").GetProperty("location");

        location.GetProperty("properties")
            .EnumerateObject()
            .Select(static property => property.Name)
            .ShouldBe(["sheet", "ref", "objectId"], ignoreOrder: true);
        location.GetProperty("additionalProperties").GetBoolean().ShouldBeFalse();

        // And the record the engine builds it from, which must not grow a fourth component ahead
        // of the schema. Instance properties only: a future public *static* member is not a
        // location component and should not redden this test.
        typeof(ReportLocation)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(static property => property.Name)
            .ShouldBe(
                [nameof(ReportLocation.Sheet), nameof(ReportLocation.Ref), nameof(ReportLocation.ObjectId)],
                ignoreOrder: true);

        var built = ReportLocation.ForCell(ParseFixtures.DetectOnlySheet, "A1");

        built.Sheet.ShouldBe(ParseFixtures.DetectOnlySheet);   // a name, not an index
        built.Ref.ShouldBe("A1");                              // one token, not a row and a column
    }

    [Fact]
    public void FS_01_7_states_no_ordering_key_of_its_own()
    {
        // Both sentences are Markdown, so nothing in the build stops them from drifting apart
        // again — which is exactly how they drifted the first time. Refusing only the *withdrawn*
        // key would not have stopped it: §7 could hold a faithful summary today and a stale one
        // after the next edit to FS-09 §6, with every assertion still green. So the gate refuses
        // the vocabulary instead. Any comparison key has to name a severity, a sort, a direction
        // or a component tuple; §7 may name none of them, and what it may do is point.
        string ordering = Section(Doc(Fs01), "## 7. Determinism and error mapping");

        ordering.ShouldContain("FS-09 §6");
        foreach (string token in OrderingVocabulary)
        {
            // Scoped to §7 as a whole rather than to its one ordering bullet: a key smuggled into
            // a neighbouring bullet is the same defect. If a future §7 sentence needs one of these
            // words for an unrelated reason, that is a deliberate edit and this is the review
            // prompt for it — the outcome wanted, not a false alarm to suppress.
            ordering.ShouldNotContain(
                token,
                Case.Insensitive,
                $"FS-01 §7 must state no ordering key of its own, and '{token}' is ordering vocabulary. "
                    + "FS-09 §6 owns the key; §7 points at it.");
        }

        // The other side of the pointer has to exist for it to point at. Nothing here compares the
        // two texts — see the class remarks for why there is deliberately no such assertion.
        string builderContract = Section(Doc(Fs09), "## 6. ReportBuilder (engine-internal contract)");

        builderContract.ShouldContain("severity descending");
        builderContract.ShouldContain("(sheet, ref, objectId)");
        builderContract.ShouldContain("FS-01 OPEN-36");
    }

    [Fact]
    public void The_two_open_rows_record_the_decision_and_the_half_that_is_still_open()
    {
        // Struck through and resolved, quoting the key it withdrew so the history survives the
        // sentence it replaced.
        string open36 = Row(Doc(Fs01), "| OPEN-36 |");

        open36.ShouldContain("~~");
        open36.ShouldContain("**Resolved**");
        open36.ShouldContain(WithdrawnKey);
        open36.ShouldContain("FS-09 §6's key wins");

        // FS-09 OPEN-3 owned the locations half from FS-09's side. It keeps only the retention
        // question, and says so rather than being closed wholesale.
        string open3 = Row(Doc(Fs09), "| OPEN-3 |");

        open3.ShouldContain("FS-01 OPEN-36");
        open3.ShouldContain("Re-scoped");
        open3.ShouldContain("Still open");
    }

    [Theory]
    [MemberData(nameof(FrontInputs))]
    public void Every_warning_sequence_the_front_emits_is_sorted_by_the_FS_09_key(string input)
    {
        // Over every fixture rather than only the detect-only one: the ordering is applied by
        // Build to whatever the run accumulated, so a stage that emits in an order the sort then
        // has to fix is only caught by looking at the output of all of them.
        IReadOnlyList<ReportWarning> warnings =
            WorksheetRun.BuildFile(FrontFixtureInventory.Absolute(input)).Report.Warnings;

        for (int i = 1; i < warnings.Count; i++)
        {
            Fs09Compare(warnings[i - 1], warnings[i]).ShouldBeLessThanOrEqualTo(
                0,
                $"{input}: warning {i} ({warnings[i].Code}) sorts before warning {i - 1} "
                + $"({warnings[i - 1].Code}) under FS-09 §6's key");
        }
    }

    [Fact]
    public void The_multi_sheet_input_emits_its_warnings_in_this_exact_order()
    {
        // Three W1009 (FS-01's fixture table: "exactly three W1009 (OPEN-17)") and FS-11 §2.3's
        // W6002 for the workbook's @fullCalcOnLoad, in code order within the warn band. The W1024
        // occurrences this fixture's sheet kinds also earn are UnrenderedSheets' and are pinned by
        // UnrenderedSheetsTests — no stage of this run calls that reporter (see
        // Fs01HonestFlaggingTests, which asserts the same thing on purpose).
        Codes(MultiSheet).ShouldBe(["W1009", "W1009", "W1009", "W6002"]);
    }

    [Theory]
    [MemberData(nameof(FrontInputs))]
    public void Feature_entries_come_out_by_id_then_status(string input)
    {
        // FS-09 §6's other two ordering rules, over the same 38 workbooks: features by id, then by
        // status in §3's declaration order when one id carries several.
        IReadOnlyList<FeatureEntry> features =
            WorksheetRun.BuildFile(FrontFixtureInventory.Absolute(input)).Report.Features;

        features.Select(static entry => (entry.Id, entry.Status)).ShouldBe(
            features.Select(static entry => (entry.Id, entry.Status))
                .OrderBy(static key => key.Id, StringComparer.Ordinal)
                .ThenBy(static key => key.Status),
            input);
    }

    [Theory]
    [MemberData(nameof(FrontInputs))]
    public void Locations_inside_a_feature_entry_come_out_ordinal_ordered(string input)
    {
        foreach (FeatureEntry entry in WorksheetRun.BuildFile(FrontFixtureInventory.Absolute(input))
            .Report.Features)
        {
            entry.Locations.ToList().ShouldBe(
                [.. entry.Locations.Order(ReportLocationComparer.Instance)],
                $"{input}:{entry.Id}:{entry.Status}");
        }
    }

    [Fact]
    public void Locations_are_ordinal_ordered_rather_than_by_row_and_column()
    {
        // The withdrawn key read "truncated to 20 in this order" on (row, column); Build emits them
        // ordinal by ref, and "A10" sorts before "A2". Same divergence as the warning order, and
        // OPEN-36 settled it the same way — FS-09 §6's ordinal key wins. Pinned on the fixture
        // built for the cap so the decision keeps a piece of real evidence.
        FeatureEntry entry = WorksheetRun
            .BuildFile(RepoPaths.FixtureInput("PARSE/report-locations-truncate"))
            .Report.Features
            .Single(static feature => string.Equals(
                feature.Id,
                Features.F_REC_MissingCache,
                StringComparison.Ordinal));

        entry.Locations[1].Ref.ShouldBe("A10");
        entry.Locations.Select(static location => location.Ref).ShouldNotBe(
            [.. Enumerable.Range(1, ReportBuilder.MaxLocations).Select(static row => $"A{row}")],
            "row-and-column order would give A1..A20");
    }

    /// <summary>One <c>## </c> section of a document, header included, up to the next one.</summary>
    private static string Section(string document, string header)
    {
        int start = document.IndexOf(header, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, header);

        int next = document.IndexOf("\n## ", start + header.Length, StringComparison.Ordinal);
        return next < 0 ? document[start..] : document[start..next];
    }

    /// <summary>One table row, identified by the cell it starts with.</summary>
    private static string Row(string document, string opening)
    {
        int start = document.IndexOf(opening, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, opening);

        int end = document.IndexOf('\n', start);
        return end < 0 ? document[start..] : document[start..end];
    }

    private static string Doc(string relative) =>
        File.ReadAllText(Path.Combine(RepoPaths.Root, relative.Replace('/', Path.DirectorySeparatorChar)));

    private static WorksheetRunResult Read() =>
        WorksheetRun.BuildFile(RepoPaths.FixtureInput(ParseFixtures.DetectOnlyParts));

    private static IReadOnlyList<ReportWarning> Warnings(string fixture) =>
        WorksheetRun.BuildFile(RepoPaths.FixtureInput(fixture)).Report.Warnings;

    private static IReadOnlyList<string> Codes(string fixture) =>
        [.. Warnings(fixture).Select(static warning => warning.Code)];

    // FS-09 §6's key, as Build applies it: severity descending, then code, then first location.
    // Spelled out rather than expressed as a ValueTuple comparison, because ValueTuple compares its
    // string members with Comparer<string>.Default — which is culture-sensitive, while Build uses
    // StringComparer.Ordinal, and this project deliberately runs under real cultures
    // (InvariantGlobalization=false, see the csproj).
    private static int Fs09Compare(ReportWarning left, ReportWarning right)
    {
        int bySeverity = right.Severity.CompareTo(left.Severity);
        if (bySeverity != 0)
        {
            return bySeverity;
        }

        int byCode = string.CompareOrdinal(left.Code, right.Code);
        return byCode != 0
            ? byCode
            : ReportLocationComparer.Instance.Compare(left.Location, right.Location);
    }
}
