using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §4.9's detect-only content rules and §4.8's hyperlink model, one bullet at a time,
/// against a worksheet body that holds nothing else.
/// </summary>
public sealed class DetectOnlyContentTests
{
    private const string Sheet = "Sheet1";

    [Fact]
    public void Data_validation_rules_are_counted_warned_and_skipped()
    {
        WorksheetRunResult run = Read(
            """<dataValidations count="2"><dataValidation type="list" sqref="A1:A4"><formula1>"a,b"</formula1></dataValidation><dataValidation type="whole" sqref="C7"/></dataValidations>""");

        ReportWarning warning = run.Warning(ParseWarnings.DataValidationSkipped);
        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Message.ShouldBe("2 data-validation rules skipped.");

        // One occurrence per rule, located at the range the rule guards — a reference, never a
        // value, so the FS-09 §5 privacy rule is kept while the report still says where.
        FeatureEntry entry = run.Feature(Features.F_PARSE_DataValidation, FeatureStatus.Skipped);
        entry.Count.ShouldBe(2);
        entry.Locations.Select(static location => location.Ref).ShouldBe(["A1:A4", "C7"], ignoreOrder: true);

        run.Only.Sheet.Detections.DataValidations.ShouldBe(2);
        run.ExitCode.ShouldBe(1);
    }

    [Fact]
    public void A_data_validation_rule_without_a_sqref_falls_back_to_the_sheet()
    {
        // @sqref is required by the schema; a rule without one names nothing, and the sheet is
        // the most this can honestly say about where it was.
        WorksheetRunResult run = Read("""<dataValidations count="1"><dataValidation type="list"/></dataValidations>""");

        ReportLocation location = run
            .Feature(Features.F_PARSE_DataValidation, FeatureStatus.Skipped)
            .Locations
            .ShouldHaveSingleItem();

        location.Sheet.ShouldBe(Sheet);
        location.Ref.ShouldBeNull();
    }

    [Fact]
    public void A_validation_formula_is_never_read()
    {
        // FS-09 §5: a diagnose report must not carry cell contents, and a validation list is the
        // most content-shaped thing in this element. Nothing reads the text, so nothing can leak
        // it — asserted against the whole report rather than one field.
        const string sentinel = "SENTINEL-VALUE";
        WorksheetRunResult run = Read(
            $"""<dataValidations count="1"><dataValidation type="list" sqref="A1"><formula1>"{sentinel}"</formula1></dataValidation></dataValidations>""");

        run.Warnings
            .Where(warning => warning.Message.Contains(sentinel, StringComparison.Ordinal))
            .ShouldBeEmpty();
        run.Features
            .Where(entry => entry.Detail?.Contains(sentinel, StringComparison.Ordinal) == true)
            .ShouldBeEmpty();
    }

    [Fact]
    public void Sheet_protection_is_an_info_warning_and_no_occurrence()
    {
        // §4.9: "W1027 (info), no rendering effect". FS-01 registers no protection feature id,
        // and §7's list of detections that take `skipped` is a status policy rather than a list
        // of things owed an occurrence — calcChain is in that same list and §2.2 makes it silent
        // outright. So the warning is the whole record (FS-01 OPEN-24).
        WorksheetRunResult run = Read("""<sheetProtection sheet="1" objects="1"/>""");

        run.Warning(ParseWarnings.ProtectionPresent).Severity.ShouldBe(WarningSeverity.Info);

        // Nothing but the faithful-parse entries, which are `rendered` and only visible because
        // the harness runs in diagnose mode.
        run.Features.ShouldAllBe(entry => entry.Status == FeatureStatus.Rendered);
        run.ExitCode.ShouldBe(1);
    }

    [Fact]
    public void Workbook_protection_is_an_info_warning_with_no_location()
    {
        // The other half of §4.9's "Workbook/sheet protection" bullet. workbookProtection is a
        // child of `workbook`, so no sheet reader ever sees it and it is workbook-wide.
        WorkbookRunResult run = WorkbookRun.Build(
            TestPackage.WithWorkbookBody(
                """<workbookProtection lockStructure="1"/><sheets><sheet name="Sheet1" sheetId="1" r:id="rId1"/></sheets>""",
                [Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml")],
                ("xl/worksheets/sheet1.xml", TestPackage.Worksheet())));

        ReportWarning warning = run.Warning(ParseWarnings.ProtectionPresent);
        warning.Severity.ShouldBe(WarningSeverity.Info);
        warning.Location.ShouldBeNull();
    }

    [Fact]
    public void An_auto_filter_is_consumed_in_silence()
    {
        // §4.9's first sanctioned silence. The filterColumn subtree is what makes it testable:
        // a pass that walked in rather than consuming the element would have children to misread.
        WorksheetRunResult run = Read(
            """<autoFilter ref="A1:C1"><filterColumn colId="0"><filters><filter val="x"/></filters></filterColumn></autoFilter><sheetData><row r="1"><c r="A1"><v>1</v></c></row></sheetData>""");

        run.Warnings.ShouldBeEmpty();
        run.Features.ShouldAllBe(entry => entry.Status == FeatureStatus.Rendered);
        run.ExitCode.ShouldBe(0);
        run.Only.Sheet.Rows.ShouldHaveSingleItem().Cells.ShouldHaveSingleItem();
    }

    [Fact]
    public void Table_parts_set_the_sheet_flag_without_a_second_W1026()
    {
        // §2.2 attributes W1026 to the table *part*, and this sheet declares tableParts without
        // the package holding one — so the flag lands and no warning does. A reader that warned
        // from both places would double every table in an ordinary file.
        WorksheetRunResult run = Read("""<tableParts count="1"><tablePart r:id="rId9"/></tableParts>""");

        run.Only.Sheet.Detections.Tables.ShouldBeTrue();
        run.Has(ParseWarnings.TableFormattingNotApplied).ShouldBeFalse();
    }

    [Fact]
    public void Phonetic_markup_on_a_column_stays_at_info_and_skipped()
    {
        // §4.9 escalates on "a flag set on a rendered cell". col/@phonetic is a column default,
        // not a cell, so it is presence only.
        WorksheetRunResult run = Read("""<cols><col min="1" max="1" width="9" phonetic="1"/></cols>""");

        ReportWarning warning = run.Warning(ParseWarnings.PhoneticGuidePresent);
        warning.Severity.ShouldBe(WarningSeverity.Info);
        warning.Message.ShouldBe("Phonetic guide text present.");

        run.Feature(Features.F_PARSE_Phonetic, FeatureStatus.Skipped).Count.ShouldBe(1);
        run.Only.Sheet.Detections.Phonetic.ShouldBeTrue();
        run.ExitCode.ShouldBe(1);
    }

    [Fact]
    public void Phonetic_display_on_a_rendered_cell_escalates_to_unsupported()
    {
        WorksheetRunResult run = Read(
            """<sheetData><row r="1"><c r="A1" ph="1"><v>1</v></c></row></sheetData>""");

        ReportWarning warning = run.Warning(ParseWarnings.PhoneticGuidePresent);
        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Message.ShouldBe("Phonetic guide text present, displayed but not rendered.");

        run.Feature(Features.F_PARSE_Phonetic, FeatureStatus.Unsupported).Count.ShouldBe(1);
        run.ExitCode.ShouldBe(2);
        run.Status.ShouldBe(ReportStatus.UnsupportedContent);
    }

    [Fact]
    public void One_displayed_cell_escalates_the_whole_sheet_once()
    {
        // W1025 is a per-sheet answer — the template has one optional clause and the status is
        // one status — so a sheet with three phonetic cells says it once, at the higher of the
        // two readings.
        WorksheetRunResult run = Read(
            """<cols><col min="1" max="1" width="9" phonetic="1"/></cols><sheetData><row r="1"><c r="A1"><v>1</v></c><c r="B1" ph="1"><v>2</v></c><c r="C1" ph="1"><v>3</v></c></row></sheetData>""");

        run.Count(ParseWarnings.PhoneticGuidePresent).ShouldBe(1);
        run.Warning(ParseWarnings.PhoneticGuidePresent).Severity.ShouldBe(WarningSeverity.Warn);
        run.Feature(Features.F_PARSE_Phonetic, FeatureStatus.Unsupported).Count.ShouldBe(1);
        run.HasFeature(Features.F_PARSE_Phonetic, FeatureStatus.Skipped).ShouldBeFalse();
    }

    [Fact]
    public void A_sheet_with_no_phonetic_markup_says_nothing()
    {
        WorksheetRunResult run = Read("""<sheetData><row r="1"><c r="A1"><v>1</v></c></row></sheetData>""");

        run.Has(ParseWarnings.PhoneticGuidePresent).ShouldBeFalse();
        run.HasFeature(Features.F_PARSE_Phonetic, FeatureStatus.Skipped).ShouldBeFalse();
    }

    [Fact]
    public void A_phonetic_flag_on_a_cell_the_grid_cannot_hold_does_not_escalate()
    {
        // "Flag set on a rendered cell" — and a cell outside §4.2's grid is not rendered. The
        // cell is skipped with its own W1016; escalating the sheet to unsupported off a cell that
        // was never going to print would be a false positive on the exit code.
        WorksheetRunResult run = Read(
            """<sheetData><row r="1"><c r="ZZZZ1" ph="1"><v>1</v></c><c r="A1"><v>2</v></c></row></sheetData>""");

        run.Has(ParseWarnings.PhoneticGuidePresent).ShouldBeFalse();
        run.Has(ParseWarnings.CellOutsideSheetLimits).ShouldBeTrue();
    }

    [Fact]
    public void Hyperlinks_carry_range_target_location_and_tooltip()
    {
        WorksheetRunResult run = Read(
            """<hyperlinks><hyperlink ref="B2:D4" r:id="rId7" tooltip="Docs"/><hyperlink ref="A1" location="Sheet1!Z9"/></hyperlinks>""",
            [new Rel("rId7", RelationshipRegistry.OfficeDocumentPrefix + "hyperlink", Target, External: true)]);

        IReadOnlyList<Hyperlink> hyperlinks = run.Only.Sheet.Hyperlinks;
        hyperlinks.Count.ShouldBe(2);

        hyperlinks[0].ShouldBe(new Hyperlink(
            new CellRange(new CellRef(2, 2), new CellRef(4, 4)),
            Target,
            Location: null,
            Tooltip: "Docs"));

        hyperlinks[1].ShouldBe(new Hyperlink(
            new CellRange(new CellRef(1, 1), new CellRef(1, 1)),
            ExternalUri: null,
            Location: "Sheet1!Z9",
            Tooltip: null));
    }

    [Fact]
    public void Hyperlinks_are_reported_skipped_per_occurrence_and_render_nothing()
    {
        // §4.8: "at M1 hyperlinks have no visual effect … and are reported as F-PARSE-hyperlinks
        // status skipped". Skipped and not unsupported is what keeps a linked workbook at exit 1.
        WorksheetRunResult run = Read(
            """<hyperlinks><hyperlink ref="A1" location="Sheet1!A9"/><hyperlink ref="B1" location="Sheet1!B9"/></hyperlinks>""");

        FeatureEntry entry = run.Feature(Features.F_PARSE_Hyperlinks, FeatureStatus.Skipped);
        entry.Count.ShouldBe(2);
        entry.Locations.Select(static location => location.Ref).ShouldBe(["A1", "B1"], ignoreOrder: true);
        run.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void A_hyperlink_r_id_that_is_not_external_yields_no_uri()
    {
        // §4.8 resolves @r:id through the sheet's rels "TargetMode=External". A relationship
        // pointing inside the package is not a target this model can carry, and inventing one
        // would put a link in the model the file never wrote (FS-01 OPEN-26 (c)).
        WorksheetRunResult run = Read(
            """<hyperlinks><hyperlink ref="A1" r:id="rId7"/></hyperlinks>""",
            [Rel.Office("rId7", "hyperlink", "../drawings/drawing1.xml")]);

        run.Only.Sheet.Hyperlinks.ShouldHaveSingleItem().ExternalUri.ShouldBeNull();
    }

    [Fact]
    public void A_hyperlink_r_id_the_sheet_never_declared_yields_no_uri()
    {
        // A dangling relationship reference. FS-01 OPEN-26 (c): the hyperlink still stands and
        // still covers its range, and the occurrence above is what says the milestone rendered
        // nothing for it — there is no FS-01 code for a broken r:id to raise.
        WorksheetRunResult run = Read("""<hyperlinks><hyperlink ref="A1" r:id="rIdMissing"/></hyperlinks>""");

        run.Only.Sheet.Hyperlinks.ShouldHaveSingleItem().ExternalUri.ShouldBeNull();
    }

    [Fact]
    public void A_hyperlink_naming_no_destination_at_all_still_covers_its_range()
    {
        // Neither @r:id nor @location — schema-valid (both are optional) and useless. The
        // reading is the same as the two above: the range stands, both destination members are
        // null, and the model cannot be told from an internal link whose @location is absent.
        // FS-01 OPEN-26 (c).
        WorksheetRunResult run = Read("""<hyperlinks><hyperlink ref="C3" tooltip="Nowhere"/></hyperlinks>""");

        Hyperlink hyperlink = run.Only.Sheet.Hyperlinks.ShouldHaveSingleItem();
        hyperlink.Range.ShouldBe(new CellRange(new CellRef(3, 3), new CellRef(3, 3)));
        hyperlink.ExternalUri.ShouldBeNull();
        hyperlink.Location.ShouldBeNull();
        hyperlink.Tooltip.ShouldBe("Nowhere");

        run.Feature(Features.F_PARSE_Hyperlinks, FeatureStatus.Skipped).Count.ShouldBe(1);
    }

    [Fact]
    public void One_sheet_s_relationships_never_answer_another_sheet_s_r_id()
    {
        // Relationship ids are unique per source part, not per package. The lookup table built
        // for this sheet is filtered by Source before the id becomes a key, so an rId1 declared
        // by the *workbook* part — which every one of these packages has, pointing at the
        // worksheet — cannot answer the sheet's own rId1.
        WorksheetRunResult run = Read("""<hyperlinks><hyperlink ref="A1" r:id="rId1"/></hyperlinks>""");

        run.Only.Sheet.Hyperlinks.ShouldHaveSingleItem().ExternalUri.ShouldBeNull();
    }

    [Theory]
    [InlineData("1:3")]
    [InlineData("A:C")]
    [InlineData("XFE1")]
    [InlineData("not-a-ref")]
    public void A_hyperlink_ref_that_names_no_rectangle_is_dropped_and_warned(string reference)
    {
        // §4.8 states no rule for these. W1016 is the module's only code for a reference it
        // cannot place; dropping beats clamping, which would link cells the file never named
        // (FS-01 OPEN-26 (a)). The occurrence still stands: the hyperlink is in the file.
        WorksheetRunResult run = Read(
            $"""<hyperlinks><hyperlink ref="{reference}" location="Sheet1!A1"/></hyperlinks>""");

        run.Only.Sheet.Hyperlinks.ShouldBeEmpty();
        run.Feature(Features.F_PARSE_Hyperlinks, FeatureStatus.Skipped).Count.ShouldBe(1);

        // Quoted and located exactly as WorksheetReader.ReadCell raises the same code, so a
        // consumer cannot tell which reader refused a reference from how the entry reads.
        ReportWarning warning = run.Warning(ParseWarnings.CellOutsideSheetLimits);
        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Message.ShouldBe($"Cell reference {reference} outside sheet limits; cell skipped.");
        warning.Location.ShouldNotBeNull().Ref.ShouldBe(reference);
        warning.Location.Sheet.ShouldBe(Sheet);
    }

    [Theory]
    [InlineData("""<hyperlink ref="" location="Sheet1!A1"/>""")]
    [InlineData("""<hyperlink location="Sheet1!A1"/>""")]
    public void A_hyperlink_with_no_ref_at_all_is_the_occurrence_and_nothing_else(string element)
    {
        // @ref is required by the schema, so this element declares no range — a different fact
        // from a range that cannot be placed, and one W1016 cannot state: its template quotes a
        // reference and there is none. Emitting it anyway produced
        // "Cell reference  outside sheet limits" — an empty hole in a sentence FS-09 §6 takes
        // from the table verbatim. So the occurrence is the whole report entry, the same reading
        // OPEN-20 takes for a `sheet` element with no @name. FS-01 OPEN-26 (a).
        WorksheetRunResult run = Read($"<hyperlinks>{element}</hyperlinks>");

        run.Has(ParseWarnings.CellOutsideSheetLimits).ShouldBeFalse();

        FeatureEntry entry = run.Feature(Features.F_PARSE_Hyperlinks, FeatureStatus.Skipped);
        entry.Count.ShouldBe(1);

        // Located on the sheet, because the element named nowhere else.
        ReportLocation location = entry.Locations.ShouldHaveSingleItem();
        location.Sheet.ShouldBe(Sheet);
        location.Ref.ShouldBeNull();

        run.Only.Sheet.Hyperlinks.ShouldBeEmpty();
        run.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void A_hyperlink_element_outside_the_hyperlinks_container_is_not_claimed()
    {
        // The same placement rule the streamed pass keeps for its own children: §3 lists the
        // worksheet's children, and `hyperlink` is not one of them.
        WorksheetRunResult run = Read("""<hyperlink ref="A1" location="Sheet1!A9"/>""");

        run.Only.Sheet.Hyperlinks.ShouldBeEmpty();
        run.HasFeature(Features.F_PARSE_Hyperlinks, FeatureStatus.Skipped).ShouldBeFalse();
    }

    [Fact]
    public void A_foreign_child_of_hyperlinks_is_not_read_as_a_hyperlink()
    {
        // mc:Ignorable content and a producer's own extensions both arrive as children in a
        // namespace this module does not read (§2.3). Matching on local name alone would adopt
        // one.
        WorksheetRunResult run = Read(
            """<hyperlinks><foo:hyperlink ref="A1" xmlns:foo="urn:rendlio-tests:not-understood"/><hyperlink ref="B2" location="Sheet1!B9"/></hyperlinks>""");

        run.Only.Sheet.Hyperlinks.ShouldHaveSingleItem()
            .Range
            .ShouldBe(new CellRange(new CellRef(2, 2), new CellRef(2, 2)));
    }

    private const string Target = "https://example.invalid/docs";

    private static WorksheetRunResult Read(string worksheetBody, IEnumerable<Rel>? sheetRels = null) =>
        WorksheetRun.Build(TestPackage.WithWorksheetBody(worksheetBody, sheetRels));
}
