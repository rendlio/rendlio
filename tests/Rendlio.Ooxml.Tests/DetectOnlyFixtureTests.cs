using System.Globalization;
using System.Text;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <c>spec/fixtures/PARSE/detect-only-parts</c> — FS-01 §2.2's part table, §4.8's hyperlinks and
/// §4.9's content rules, read end to end.
/// </summary>
/// <remarks>
/// The fixture's single claim is the one FS-01's own fixture table makes for it: every construct
/// in it is <c>skipped</c>, every warning family fires, and the FS-09 §4 ladder lands on exit 1.
/// The rows of the same tables that report <c>unsupported</c> — tables, embedded objects,
/// displayed phonetics, a selected chartsheet — are pinned by
/// <see cref="DetectOnlyPartsTests"/> and <see cref="UnrenderedSheetsTests"/>, which can hold one
/// construct each without changing this file's exit code.
/// </remarks>
public sealed class DetectOnlyFixtureTests
{
    /// <summary>Every §2.2 warning the fixture is built to raise, with its severity and count.</summary>
    public static TheoryData<string, WarningSeverity, int> PartWarnings => new()
    {
        // vbaProject.bin. One warning: W1010's template has no hole, so a second would be the
        // same sentence twice.
        { ParseWarnings.VbaProjectPresent, WarningSeverity.Warn, 1 },

        // externalLinks/externalLink1.xml.
        { ParseWarnings.ExternalLinksPresent, WarningSeverity.Warn, 1 },

        // comments1.xml + threadedComments/threadedComment1.xml + drawings/vmlDrawing1.vml.
        { ParseWarnings.CommentsPresent, WarningSeverity.Info, 1 },
    };

    /// <summary>Every feature occurrence the fixture is built to record, with its count.</summary>
    public static TheoryData<string, int> SkippedFeatures => new()
    {
        { Features.F_PARSE_Macros, 1 },
        { Features.F_PARSE_ExternalLinksDetect, 1 },

        // FS-01 §7 names "external-link refresh" among the no-visual-impact detections, so the
        // OUT id is owned by the detect-only reader and not left for an audit to discover.
        { Features.F_PARSE_ExternalLinksRefresh, 1 },

        // One per part: connections, pivot cache, customXml.
        { Features.F_PARSE_PivotRefresh, 3 },

        // One per part: comments, threadedComments, vmlDrawing.
        { Features.F_LAY_CommentsPrint, 3 },

        { Features.F_PARSE_DataValidation, ParseFixtures.DetectOnlyValidationCount },

        // Three hyperlink elements — including the one whose @ref names no rectangle, which is
        // still present in the file and still renders nothing.
        { Features.F_PARSE_Hyperlinks, 3 },

        { Features.F_PARSE_Phonetic, 1 },
    };

    [Theory]
    [MemberData(nameof(PartWarnings))]
    public void The_fixture_raises_each_detect_only_warning(string code, WarningSeverity severity, int count)
    {
        WorksheetRunResult run = Read();

        run.Count(code).ShouldBe(count, code);
        run.Warnings
            .Where(warning => string.Equals(warning.Code, code, StringComparison.Ordinal))
            .ShouldAllBe(warning => warning.Severity == severity, code);
    }

    [Theory]
    [MemberData(nameof(SkippedFeatures))]
    public void The_fixture_records_each_construct_as_skipped(string id, int count)
    {
        // G1 criterion 2 in one assertion: present, skipped, and counted — never `rendered` and
        // never absent.
        FeatureEntry entry = Read().Feature(id, FeatureStatus.Skipped);

        entry.Count.ShouldBe(count, id);
        entry.Detail.ShouldNotBeNullOrWhiteSpace(id);
        entry.Locations.ShouldNotBeEmpty(id);
    }

    [Fact]
    public void The_fixture_exits_with_warnings_and_nothing_unsupported()
    {
        WorksheetRunResult run = Read();

        run.Features.ShouldAllBe(entry => entry.Status != FeatureStatus.Unsupported);
        run.Features.ShouldAllBe(entry => entry.Status != FeatureStatus.Approximated);
        run.Status.ShouldBe(ReportStatus.Warnings);
        run.ExitCode.ShouldBe(1);
    }

    [Fact]
    public void The_three_ignored_parts_name_themselves_in_one_occurrence_and_say_nothing()
    {
        // W1012 fired three times here until RE-1148, once per {kind}. §2.2 now makes the three
        // parts an occurrence and nothing else, and this is the row that says the record did not
        // shrink with the warning: the three part names are still in the report, on the
        // occurrence's locations, which is where FS-09 §2 puts a part that belongs to no cell.
        WorksheetRunResult run = Read();

        run.Count(ParseWarnings.IgnoredPart).ShouldBe(0);

        FeatureEntry entry = run.Feature(Features.F_PARSE_PivotRefresh, FeatureStatus.Skipped);
        entry.Count.ShouldBe(3);
        entry.Locations.Select(static location => location.ObjectId).ShouldBe(
            [
                "xl/connections.xml",
                "xl/pivotCache/pivotCacheDefinition1.xml",
                "customXml/item1.xml",
            ],
            ignoreOrder: true);
    }

    [Fact]
    public void The_calc_chain_part_is_silent()
    {
        WorksheetRunResult run = Read();

        // §2.2's last row: "none / ignored silently (no fidelity impact)". The part is in the
        // graph — so the assertion is about silence and not about the walk having missed it.
        run.Warnings
            .Where(warning => warning.Message.Contains("calcChain", StringComparison.Ordinal))
            .ShouldBeEmpty();

        run.Features
            .SelectMany(static entry => entry.Locations)
            .Where(location => location.ObjectId?.Contains("calcChain", StringComparison.Ordinal) == true)
            .ShouldBeEmpty();
    }

    [Fact]
    public void The_auto_filter_is_ignored_silently()
    {
        // §4.9's other sanctioned silence. The fixture's autoFilter carries a filterColumn
        // subtree, so a pass that walked into it instead of consuming it would have something to
        // find; the assertion is that the sheet came back with only the two cells sheetData
        // declares and no warning names the element.
        WorksheetRunResult run = Read();

        run.Only.Sheet.Rows.ShouldHaveSingleItem().Cells.Count.ShouldBe(2);
        run.Warnings.ShouldAllBe(warning => !warning.Message.Contains("autoFilter", StringComparison.Ordinal));
    }

    [Fact]
    public void The_workbook_detections_record_every_part_family()
    {
        WorkbookDetections detections = Read().Workbook.ShouldNotBeNull().Detections;

        detections.VbaProject.ShouldBeTrue();
        detections.ExternalLinks.ShouldBeTrue();
        detections.Connections.ShouldBeTrue();
        detections.PivotCaches.ShouldBeTrue();
        detections.CustomXml.ShouldBeTrue();
        detections.StrictNamespace.ShouldBeFalse();
    }

    [Fact]
    public void The_sheet_detections_record_what_the_sheet_carries()
    {
        SheetDetections detections = Read().Only.Sheet.Detections;

        // Comments is true from the *parts* hanging off this worksheet — §4.1 puts the fact on
        // the sheet and the relationship is the only thing that says which sheet owns them.
        detections.Comments.ShouldBeTrue();
        detections.DataValidations.ShouldBe(ParseFixtures.DetectOnlyValidationCount);
        detections.Phonetic.ShouldBeTrue();

        // Neither is in this fixture, and both would push it to exit 2.
        detections.Tables.ShouldBeFalse();
        detections.EmbeddedObjects.ShouldBeFalse();
    }

    [Fact]
    public void The_validation_occurrence_carries_the_rule_count_and_no_warning()
    {
        // W1015 quoted this count until RE-1148 and the occurrence carries it now — same number,
        // same sheet, one entry per rule rather than one sentence per sheet.
        WorksheetRunResult run = Read();

        run.Count(ParseWarnings.DataValidationSkipped).ShouldBe(0);

        FeatureEntry entry = run.Feature(Features.F_PARSE_DataValidation, FeatureStatus.Skipped);
        entry.Count.ShouldBe(ParseFixtures.DetectOnlyValidationCount);
        entry.Locations.ShouldAllBe(location => location.Sheet == ParseFixtures.DetectOnlySheet);
    }

    [Fact]
    public void The_phonetic_warning_stays_at_info_when_no_cell_displays_it()
    {
        // §4.9's escalation is "flag set on a rendered cell", and the fixture's only phonetic
        // markup is col/@phonetic. Info + skipped is what keeps the file off exit 2 — a c/@ph
        // would make it warn + unsupported. The exit 1 is W1010/W1011/W1016's, not this one's:
        // since RE-1148 an `info` alone does not reach the verdict (FS-09 §4).
        ReportWarning warning = Read().Warning(ParseWarnings.PhoneticGuidePresent);

        warning.Severity.ShouldBe(WarningSeverity.Info);
        warning.Message.ShouldBe("Phonetic guide text present.");
    }

    [Fact]
    public void The_protection_warning_is_info_and_located_on_the_sheet()
    {
        // FS-01 registers no protection feature id and protection changes nothing about what
        // prints, so the info warning is the whole of "we saw it" (FS-01 OPEN-25). That it
        // records *no* occurrence is asserted where it can be isolated —
        // <see cref="DetectOnlyContentTests"/>.
        ReportWarning warning = Read().Warning(ParseWarnings.ProtectionPresent);

        warning.Severity.ShouldBe(WarningSeverity.Info);
        warning.Location.ShouldNotBeNull().Sheet.ShouldBe(ParseFixtures.DetectOnlySheet);
    }

    [Fact]
    public void The_hyperlinks_round_trip_external_internal_and_tooltip()
    {
        IReadOnlyList<Hyperlink> hyperlinks = Read().Only.Sheet.Hyperlinks;

        // Two of the three elements land in the model; the third names no rectangle.
        hyperlinks.Count.ShouldBe(2);

        Hyperlink external = hyperlinks[0];
        external.Range.ShouldBe(new CellRange(new CellRef(1, 1), new CellRef(1, 1)));
        external.ExternalUri.ShouldBe(ParseFixtures.DetectOnlyHyperlinkTarget);
        external.Location.ShouldBeNull();
        external.Tooltip.ShouldBe("Handbook");

        Hyperlink internalLink = hyperlinks[1];
        internalLink.Range.ShouldBe(new CellRange(new CellRef(1, 2), new CellRef(3, 2)));
        internalLink.ExternalUri.ShouldBeNull();
        internalLink.Location.ShouldBe(ParseFixtures.DetectOnlySheet + "!A1");
        internalLink.Tooltip.ShouldBe("Back to the top");
    }

    [Fact]
    public void A_hyperlink_naming_no_rectangle_is_dropped_and_says_so()
    {
        // §4.8 states no rule for a @ref that is not an ST_Ref. W1016 is the module's only code
        // for a reference it cannot place, and dropping beats clamping: a clamped row range
        // would link every cell of rows 1–3 across all 16 384 columns (FS-01 OPEN-27 (a)).
        ReportWarning warning = Read().Warning(ParseWarnings.CellOutsideSheetLimits);

        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Message.ShouldBe("Cell reference 1:3 outside sheet limits; cell skipped.");

        // The same (sheet, ref) location WorksheetReader.ReadCell gives the code, so one W1016 in
        // a report reads the same wherever it came from.
        warning.Location.ShouldNotBeNull().Sheet.ShouldBe(ParseFixtures.DetectOnlySheet);
        warning.Location.Ref.ShouldBe("1:3");
    }

    [Fact]
    public void Reading_the_fixture_twice_yields_identical_reports_and_detections()
    {
        // FS-01 §7: "parsing is a pure function of input bytes + options". The claim bites harder
        // here than anywhere else in the module, because most of what this fixture produces is
        // *derived* — warning cardinality off two hash sets in DetectOnlyParts, feature counts
        // aggregated across nine parts, and a location order §7 fixes. A set iteration that
        // reordered under a different hash seed would show up as a diff in the canonical JSON and
        // nowhere else.
        WorksheetRunResult first = Read();
        WorksheetRunResult second = Read();

        CompatibilityReportSerializer.ToJson(second.Report)
            .ShouldBe(CompatibilityReportSerializer.ToJson(first.Report));
        Describe(second).ShouldBe(Describe(first));
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    public void Reading_the_fixture_under_any_current_culture_changes_nothing(string culture)
    {
        // §7: "no locale reads (invariant culture everywhere)", over the whole detect-only path
        // rather than over one reader. Stated as a fence and not as a discriminator: nothing in
        // the committed bytes distinguishes these three cultures from the invariant one today —
        // the counts are small integers and the part names are single-cased — so this goes red
        // only when someone later reaches for the ambient culture on this path.
        // <see cref="DetectOnlyContentTests.The_detect_only_content_path_never_reads_the_ambient_culture"/>
        // drives the markup that does distinguish them.
        string invariant = Describe(Read()) + CompatibilityReportSerializer.ToJson(Read().Report);
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            (Describe(Read()) + CompatibilityReportSerializer.ToJson(Read().Report)).ShouldBe(invariant);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>
    /// Everything about the fixture the report does not already carry, flattened to text — the
    /// hyperlink list and the two detection records, whose generated <c>Equals</c> compares an
    /// <c>IReadOnlyList</c> member by reference.
    /// </summary>
    /// <remarks>
    /// Every number goes through <see cref="CultureInfo.InvariantCulture"/> by hand rather than
    /// through a record's <c>ToString()</c>, which formats through the <em>ambient</em> culture.
    /// Leaving that in would make the culture assertion above test this method instead of the
    /// reader.
    /// </remarks>
    private static string Describe(WorksheetRunResult run)
    {
        var text = new StringBuilder();
        Sheet sheet = run.Only.Sheet;

        text.Append(CultureInfo.InvariantCulture, $"sheet {sheet.Index} '{sheet.Name}' kind={sheet.Kind}\n");

        foreach (Hyperlink link in sheet.Hyperlinks)
        {
            text.Append(
                CultureInfo.InvariantCulture,
                $"link {link.Range.From.Row1},{link.Range.From.Col1}..{link.Range.To.Row1},{link.Range.To.Col1} ");
            text.Append(CultureInfo.InvariantCulture, $"uri={link.ExternalUri} loc={link.Location} tip={link.Tooltip}\n");
        }

        SheetDetections detections = sheet.Detections;
        text.Append(CultureInfo.InvariantCulture, $"detections comments={detections.Comments} ");
        text.Append(CultureInfo.InvariantCulture, $"validations={detections.DataValidations} ");
        text.Append(CultureInfo.InvariantCulture, $"tables={detections.Tables} ");
        text.Append(CultureInfo.InvariantCulture, $"embedded={detections.EmbeddedObjects} ");
        text.Append(CultureInfo.InvariantCulture, $"phonetic={detections.Phonetic}\n");

        WorkbookDetections workbook = run.Workbook.ShouldNotBeNull().Detections;
        text.Append(CultureInfo.InvariantCulture, $"workbook vba={workbook.VbaProject} ");
        text.Append(CultureInfo.InvariantCulture, $"external={workbook.ExternalLinks} ");
        text.Append(CultureInfo.InvariantCulture, $"connections={workbook.Connections} ");
        text.Append(CultureInfo.InvariantCulture, $"pivots={workbook.PivotCaches} ");
        text.Append(CultureInfo.InvariantCulture, $"customXml={workbook.CustomXml} ");
        text.Append(CultureInfo.InvariantCulture, $"strict={workbook.StrictNamespace}\n");

        return text.ToString();
    }

    private static WorksheetRunResult Read() =>
        WorksheetRun.BuildFile(RepoPaths.FixtureInput(ParseFixtures.DetectOnlyParts));
}
