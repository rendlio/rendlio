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
/// last two are the fence: the location model that makes the withdrawn key unbuildable, and a gate
/// on both documents so neither can quietly grow an order of its own again.
/// </para>
/// </remarks>
public sealed class Fs01OrderingContractTests
{
    private const string Fs01 = "docs/FS/FS-01-parsing-model-styles.md";
    private const string Fs09 = "docs/FS/FS-09-compat-report.md";

    /// <summary>The key §7 stated before OPEN-36, quoted so the gate below can refuse its return.</summary>
    private const string WithdrawnKey = "(sheet index, part name, row, column, code)";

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
        // *output* cannot re-derive; that half is pinned by
        // DetectOnlyFixtureTests.Reading_the_fixture_twice_yields_identical_reports_and_detections.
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

        // The withdrawn key led with the sheet, so it would have grouped all of Alpha's first.
        // Naming the rejected answer is the point of the case: this is the assertion that goes red
        // if §7's sentence is ever restored.
        warnings.Select(static warning => warning.Location?.Sheet)
            .ShouldNotBe(["Alpha", "Alpha", "Beta", "Gamma"]);
    }

    [Fact]
    public void The_published_location_model_has_three_components_so_the_withdrawn_key_cannot_be_built()
    {
        // Two of the withdrawn key's five components — a sheet *index* and a part name — are not
        // in FS-09 §2's location at all, and that location is published in
        // schemas/compat-report.v1.schema.json. Reinstating §7's key was therefore never a wording
        // fix: it needs a schema change with a migration story, which is reason (2) of OPEN-36.
        typeof(ReportLocation)
            .GetProperties()
            .Select(static property => property.Name)
            .ShouldBe(
                [nameof(ReportLocation.Sheet), nameof(ReportLocation.Ref), nameof(ReportLocation.ObjectId)],
                ignoreOrder: true);

        var location = ReportLocation.ForCell(ParseFixtures.DetectOnlySheet, "A1");

        location.Sheet.ShouldBe(ParseFixtures.DetectOnlySheet);   // a name, not an index
        location.Ref.ShouldBe("A1");                              // one token, not a row and a column
    }

    [Fact]
    public void Neither_module_states_an_order_of_its_own_any_more()
    {
        // Both sentences are Markdown, so nothing in the build stops them from drifting apart
        // again — which is exactly how they drifted the first time. This is the gate: §7 may point
        // at FS-09 §6 and may not restate a key, and FS-09 §6 must hold the whole key and say it
        // binds every module.
        string ordering = Section(Doc(Fs01), "## 7. Determinism and error mapping");

        ordering.ShouldContain("FS-09 §6");
        ordering.ShouldNotContain(WithdrawnKey);
        ordering.ShouldNotContain("sheet index");
        ordering.ShouldNotContain("part name");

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
}
