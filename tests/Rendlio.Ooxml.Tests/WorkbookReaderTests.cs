using System.Globalization;
using System.Text;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §4.1, §4.5 rule 4 and §4.6 as read out of <c>xl/workbook.xml</c>: the sheet list, the
/// date system, the calculation flags, the defined names, and the W1003/W2010/W8107 paths.
/// </summary>
public sealed class WorkbookReaderTests
{
    private const string DialogSheetType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.dialogsheet+xml";

    public static TheoryData<string?, SheetVisibility> States => new()
    {
        { null, SheetVisibility.Visible },
        { "visible", SheetVisibility.Visible },
        { "hidden", SheetVisibility.Hidden },
        { "veryHidden", SheetVisibility.VeryHidden },
    };

    public static TheoryData<string?, SheetKind> Kinds => new()
    {
        { SheetPartContentTypes.Worksheet, SheetKind.Worksheet },
        { SheetPartContentTypes.Chartsheet, SheetKind.Chartsheet },
        { SheetPartContentTypes.DialogSheet, SheetKind.DialogSheet },
        { SheetPartContentTypes.MacroSheet, SheetKind.MacroSheet },

        // Uppercased: a media type's type/subtype is case-insensitive (RFC 2045 §5.1).
        { SheetPartContentTypes.Chartsheet.ToUpperInvariant(), SheetKind.Chartsheet },

        // The OPEN-17 fallback: a package that declares only its extension defaults still gives
        // every sheet part `application/xml`, and the sheet is read as a worksheet.
        { "application/xml", SheetKind.Worksheet },
    };

    public static TheoryData<string, bool> Date1904Values => new()
    {
        { "1", true },
        { "true", true },
        { "0", false },
        { "false", false },
    };

    [Fact]
    public void Sheets_come_back_in_workbook_order_with_zero_based_indexes()
    {
        WorkbookRunResult result = Read(
            """<sheets><sheet name="Third" sheetId="9" r:id="rId3"/><sheet name="First" sheetId="1" r:id="rId1"/><sheet name="Second" sheetId="4" r:id="rId2"/></sheets>""",
            3);

        WorkbookModel workbook = result.Workbook.ShouldNotBeNull();

        // Workbook order — not @sheetId order, which the FS never mentions and which this
        // fixture deliberately disagrees with.
        workbook.Sheets.Select(static sheet => sheet.Name).ShouldBe(["Third", "First", "Second"]);
        workbook.Sheets.Select(static sheet => sheet.Index).ShouldBe([0, 1, 2]);
        result.Warnings.ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void A_sheets_kind_comes_from_its_parts_content_type(string? contentType, SheetKind expected)
    {
        // Built by hand rather than through TestPackage.WithWorkbookBody: the subject is the
        // content-type override on the sheet part, which that helper does not take.
        byte[] container = TestPackage.Of(
            ("[Content_Types].xml", TestPackage.ContentTypes(
                ("/xl/workbook.xml", TestPackage.WorkbookType),
                ("/xl/sheet.xml", contentType ?? TestPackage.WorksheetType))),
            ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
            (
                "xl/workbook.xml",
                """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="S" sheetId="1" r:id="rId1"/></sheets></workbook>"""),
            ("xl/_rels/workbook.xml.rels", TestPackage.Rels(Rel.Office("rId1", "worksheet", "sheet.xml"))),
            ("xl/sheet.xml", TestPackage.Worksheet()));

        WorkbookRunResult result = WorkbookRun.Build(container);

        result.Workbook.ShouldNotBeNull().Sheets.ShouldHaveSingleItem().Kind.ShouldBe(expected);
    }

    [Theory]
    [MemberData(nameof(States))]
    public void A_sheets_state_maps_to_its_visibility(string? state, SheetVisibility expected)
    {
        string attribute = state is null ? string.Empty : $""" state="{state}" """;
        WorkbookRunResult result = Read(
            $"""<sheets><sheet name="S" sheetId="1"{attribute} r:id="rId1"/></sheets>""",
            1);

        result.Workbook.ShouldNotBeNull().Sheets.ShouldHaveSingleItem().Visibility.ShouldBe(expected);
        result.Has(ParseWarnings.UnknownEnumValue).ShouldBeFalse();
    }

    [Fact]
    public void A_state_outside_the_enumeration_is_visible_and_W2010()
    {
        WorkbookRunResult result = Read(
            """<sheets><sheet name="S" sheetId="1" state="invisible" r:id="rId1"/></sheets>""",
            1);

        // Reported rather than assumed: reading a hidden sheet as visible would print a sheet the
        // workbook does not show, so the fallback cannot be silent (FS-01 OPEN-19).
        result.Workbook.ShouldNotBeNull().Sheets.ShouldHaveSingleItem()
            .Visibility.ShouldBe(SheetVisibility.Visible);

        ReportWarning warning = result.Warning(ParseWarnings.UnknownEnumValue);
        warning.Message.ShouldBe("Unknown enum value 'invisible' on sheet/@state; default used.");

        // W2010's message carries the schema path and not the sheet, so the location has to.
        warning.Location.ShouldNotBeNull().Sheet.ShouldBe("S");
    }

    [Fact]
    public void Two_sheets_with_a_bad_state_are_told_apart_by_their_locations()
    {
        WorkbookRunResult result = Read(
            """<sheets><sheet name="First" sheetId="1" state="nope" r:id="rId1"/><sheet name="Second" sheetId="2" state="nope" r:id="rId2"/></sheets>""",
            2);

        // Both messages read identically — W2010's template names sheet/@state and nothing else —
        // so without a location the operator could not tell which sheets were defaulted to
        // visible, and §7's warning ordering (by sheet index first) would have nothing to sort on.
        result.Warnings
            .Where(warning =>
                string.Equals(warning.Code, ParseWarnings.UnknownEnumValue, StringComparison.Ordinal))
            .Select(warning => warning.Location?.Sheet)
            .ShouldBe(["First", "Second"], ignoreOrder: true);
    }

    [Fact]
    public void A_nameless_sheet_element_is_dropped_and_reported()
    {
        WorkbookRunResult result = Read(
            """<sheets><sheet sheetId="1" r:id="rId1"/><sheet name="S" sheetId="2" r:id="rId1"/></sheets>""",
            1);

        result.Workbook.ShouldNotBeNull().Sheets.ShouldHaveSingleItem().Name.ShouldBe("S");

        // @name is required by the schema, so the element declares no sheet — but its r:id may
        // address a renderable worksheet part, and a sheet that would have printed and does not is
        // `unsupported` by §7's status policy. FS-01 offers no warning code for schema-invalid
        // markup, so the occurrence is the whole report entry (FS-01 OPEN-20).
        FeatureEntry entry = result.Feature(Features.F_PARSE_Workbook, FeatureStatus.Unsupported);
        entry.Count.ShouldBe(1);
        entry.Detail.ShouldNotBeNullOrWhiteSpace();
        entry.Locations.ShouldHaveSingleItem().ObjectId.ShouldBe("sheets/sheet[1]");
        result.ExitCode.ShouldBe(2);
        result.Status.ShouldBe(ReportStatus.UnsupportedContent);
    }

    [Fact]
    public void A_dropped_sheet_leaves_its_position_standing()
    {
        WorkbookRunResult result = Read(
            """<sheets><sheet sheetId="1" r:id="rId1"/><sheet name="S" sheetId="2" r:id="rId1"/></sheets>""",
            1);

        // Index is the position in workbook.xml's sheets element — what @localSheetId addresses —
        // so the surviving sheet keeps Index 1. Renumbering it to 0 is the silent defect this
        // pins: it would move every later sheet up one (FS-01 OPEN-20).
        result.Workbook.ShouldNotBeNull().Sheets.ShouldHaveSingleItem().Index.ShouldBe(1);
    }

    [Fact]
    public void A_print_name_after_a_dropped_sheet_still_binds_to_the_sheet_it_names()
    {
        WorkbookRunResult result = Read(
            """<sheets><sheet sheetId="1" r:id="rId1"/><sheet name="Kept" sheetId="2" r:id="rId1"/></sheets><definedNames><definedName name="_xlnm.Print_Area" localSheetId="1">Kept!$B$2:$C$3</definedName></definedNames>""",
            1);

        WorkbookModel workbook = result.Workbook.ShouldNotBeNull();
        Sheet kept = workbook.Sheets.ShouldHaveSingleItem();

        // The whole point of preserving the position: the name was written against sheet 1 and
        // still resolves to sheet 1. Had the drop renumbered "Kept" to 0, PrintNames would find
        // nothing for it and the sheet would silently paginate from its used range instead.
        PrintNames.For(workbook.DefinedNames, kept.Index).Area.ShouldHaveSingleItem()
            .Range.ShouldBe(new CellRange(new CellRef(2, 2), new CellRef(3, 3)));
        PrintNames.For(workbook.DefinedNames, 0).Area.ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(Date1904Values))]
    public void The_date_system_follows_workbookPr_date1904(string value, bool expected1904)
    {
        WorkbookRunResult result = Read(
            $"""<workbookPr date1904="{value}"/><sheets><sheet name="S" sheetId="1" r:id="rId1"/></sheets>""",
            1);

        result.Workbook.ShouldNotBeNull().DateSystem
            .ShouldBe(expected1904 ? DateSystem.Date1904 : DateSystem.Date1900);
        result.Has(ParseWarnings.UnknownEnumValue).ShouldBeFalse();
    }

    [Fact]
    public void An_absent_workbookPr_is_the_1900_system()
    {
        WorkbookRunResult result = Read("""<sheets><sheet name="S" sheetId="1" r:id="rId1"/></sheets>""", 1);

        result.Workbook.ShouldNotBeNull().DateSystem.ShouldBe(DateSystem.Date1900);
    }

    [Fact]
    public void A_date1904_outside_the_boolean_lexical_space_is_W2010_and_1900()
    {
        // xsd:boolean is case-sensitive, so "True" is not a truth value. Silence here would shift
        // every date in the workbook by 1 462 days without a word (FS-01 OPEN-19).
        WorkbookRunResult result = Read(
            """<workbookPr date1904="True"/><sheets><sheet name="S" sheetId="1" r:id="rId1"/></sheets>""",
            1);

        result.Workbook.ShouldNotBeNull().DateSystem.ShouldBe(DateSystem.Date1900);
        result.Warning(ParseWarnings.UnknownEnumValue).Message
            .ShouldBe("Unknown enum value 'True' on workbookPr/@date1904; default used.");
    }

    [Fact]
    public void Both_calcPr_flags_land_on_the_workbook_detections()
    {
        WorkbookRunResult result = Read(
            """<sheets><sheet name="S" sheetId="1" r:id="rId1"/></sheets><calcPr calcMode="manual" fullCalcOnLoad="1"/>""",
            1);

        // §4.5 rule 4: neither changes anything at M1 — cached values still render — and both are
        // report-visible. The staleness warning they feed is FS-11's, not this reader's.
        WorkbookDetections detections = result.Workbook.ShouldNotBeNull().Detections;
        detections.ManualCalculation.ShouldBeTrue();
        detections.FullCalcOnLoad.ShouldBeTrue();
        result.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void An_automatic_calcPr_sets_neither_flag()
    {
        WorkbookRunResult result = Read(
            """<sheets><sheet name="S" sheetId="1" r:id="rId1"/></sheets><calcPr calcMode="autoNoTable"/>""",
            1);

        WorkbookDetections detections = result.Workbook.ShouldNotBeNull().Detections;
        detections.ManualCalculation.ShouldBeFalse();
        detections.FullCalcOnLoad.ShouldBeFalse();

        // calcMode is not read as an enumeration: §4.5 rule 4 names one value, so every other
        // value is simply the absence of it and nothing is defaulted.
        result.Has(ParseWarnings.UnknownEnumValue).ShouldBeFalse();
    }

    [Fact]
    public void The_detections_come_from_the_part_graph()
    {
        byte[] container = TestPackage.WithWorkbookBody(
            """<sheets><sheet name="S" sheetId="1" r:id="rId1"/></sheets>""",
            [
                Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml"),
                new Rel(
                    "rId2",
                    RelationshipRegistry.MicrosoftOfficePrefix + "2006/relationships/vbaProject",
                    "vbaProject.bin"),
                Rel.Office("rId3", "externalLink", "externalLinks/externalLink1.xml"),
                Rel.Office("rId4", "connections", "connections.xml"),
                Rel.Office("rId5", "pivotCacheDefinition", "pivotCache/pivotCacheDefinition1.xml"),
                Rel.Office("rId6", "customXml", "../customXml/item1.xml"),
            ],
            ("xl/worksheets/sheet1.xml", TestPackage.Worksheet()),
            ("xl/vbaProject.bin", "MZ"),
            ("xl/externalLinks/externalLink1.xml", "<externalLink/>"),
            ("xl/connections.xml", "<connections/>"),
            ("xl/pivotCache/pivotCacheDefinition1.xml", "<pivotCacheDefinition/>"),
            ("customXml/item1.xml", "<item/>"));

        WorkbookDetections detections = WorkbookRun.Build(container).Workbook.ShouldNotBeNull().Detections;

        detections.VbaProject.ShouldBeTrue();
        detections.ExternalLinks.ShouldBeTrue();
        detections.Connections.ShouldBeTrue();
        detections.PivotCaches.ShouldBeTrue();
        detections.CustomXml.ShouldBeTrue();

        // A model built at all was not strict: §2.3 ends the run before the workbook part is read.
        detections.StrictNamespace.ShouldBeFalse();
    }

    [Fact]
    public void An_ordinary_workbook_records_F_PARSE_workbook_as_rendered()
    {
        WorkbookRunResult result = Read("""<sheets><sheet name="S" sheetId="1" r:id="rId1"/></sheets>""", 1);

        FeatureEntry entry = result.Feature(Features.F_PARSE_Workbook, FeatureStatus.Rendered);
        entry.Count.ShouldBe(1);
        entry.Locations.ShouldHaveSingleItem().ObjectId.ShouldBe("xl/workbook.xml");
    }

    [Fact]
    public void A_package_with_no_core_properties_has_no_doc_props()
    {
        WorkbookRunResult result = Read("""<sheets><sheet name="S" sheetId="1" r:id="rId1"/></sheets>""", 1);

        result.Workbook.ShouldNotBeNull().DocProps.ShouldBeNull();
    }

    [Fact]
    public void A_sheet_whose_r_id_is_not_a_relationship_is_W1003_at_exit_3()
    {
        WorkbookRunResult result = Read(
            """<sheets><sheet name="Orphan" sheetId="1" r:id="rId99"/></sheets>""",
            1);

        result.FaultCode.ShouldBe(ParseWarnings.RequiredPartMissing);
        result.ExitCode.ShouldBe(3);
        result.Status.ShouldBe(ReportStatus.InvalidInput);
        result.Warning(ParseWarnings.RequiredPartMissing).Message.ShouldBe(
            "Required part missing or unreadable: sheet 'Orphan' (r:id 'rId99' is not a "
                + "relationship of the workbook part).");
    }

    [Fact]
    public void A_sheet_with_no_r_id_is_W1003()
    {
        WorkbookRunResult result = Read("""<sheets><sheet name="Bare" sheetId="1"/></sheets>""", 1);

        result.FaultCode.ShouldBe(ParseWarnings.RequiredPartMissing);
        result.Warning(ParseWarnings.RequiredPartMissing).Message
            .ShouldBe("Required part missing or unreadable: sheet 'Bare' (the sheet declares no r:id).");
    }

    [Fact]
    public void A_sheet_relationship_the_package_cannot_satisfy_is_W1003()
    {
        // The graph raises this one first — a `worksheet` relationship with no target is FS-01
        // §1.1's "missing sheet target" wherever it is noticed — so the assertion is on the code
        // and the exit, which are the same either way.
        byte[] container = TestPackage.WithWorkbookBody(
            """<sheets><sheet name="Gone" sheetId="1" r:id="rId1"/></sheets>""",
            [Rel.Office("rId1", "worksheet", "worksheets/absent.xml")]);

        WorkbookRunResult result = WorkbookRun.Build(container);

        result.FaultCode.ShouldBe(ParseWarnings.RequiredPartMissing);
        result.ExitCode.ShouldBe(3);
        result.Workbook.ShouldBeNull();
    }

    [Fact]
    public void A_sheet_reached_by_an_external_relationship_is_W1003()
    {
        // TargetMode="External" makes the target a URI Rendlio never dereferences; a sheet cannot
        // live outside the package, so this is the same missing target.
        byte[] container = TestPackage.WithWorkbookBody(
            """<sheets><sheet name="Remote" sheetId="1" r:id="rId1"/></sheets>""",
            [new Rel("rId1", RelationshipRegistry.OfficeDocumentPrefix + "hyperlink", "http://example.invalid/s", External: true)]);

        WorkbookRunResult result = WorkbookRun.Build(container);

        result.FaultCode.ShouldBe(ParseWarnings.RequiredPartMissing);
        result.ExitCode.ShouldBe(3);
    }

    [Fact]
    public void More_sheets_than_the_limit_is_W8107_at_exit_4()
    {
        WorkbookRunResult result = WorkbookRun.Build(
            SheetsPackage(5),
            ResourceLimits.Defaults with { MaxSheets = 2 });

        result.FaultCode.ShouldBe(SecurityWarnings.SheetsExceeded);
        result.ExitCode.ShouldBe(4);
        result.Status.ShouldBe(ReportStatus.ResourceLimit);
        result.Workbook.ShouldBeNull();

        // The message quotes what the workbook declares, not the cap plus one: the retained list
        // stops at the cap while the count does not, which is what makes that honest on a file
        // declaring millions.
        result.Warning(SecurityWarnings.SheetsExceeded).Message
            .ShouldBe("Workbook has 5 sheets; limit is 2 (RENDLIO_MAX_SHEETS)");
    }

    [Fact]
    public void Exactly_the_limit_is_not_a_breach()
    {
        WorkbookRunResult result = WorkbookRun.Build(
            SheetsPackage(2),
            ResourceLimits.Defaults with { MaxSheets = 2 });

        result.Fault.ShouldBeNull();
        result.Workbook.ShouldNotBeNull().Sheets.Count.ShouldBe(2);
    }

    [Fact]
    public void A_defined_name_that_matches_the_grammar_is_recorded_with_its_areas()
    {
        WorkbookRunResult result = Read(
            """<sheets><sheet name="S" sheetId="1" r:id="rId1"/></sheets><definedNames><definedName name="Block" localSheetId="0">S!$B$2:$C$4</definedName></definedNames>""",
            1);

        DefinedName name = result.Workbook.ShouldNotBeNull().DefinedNames.ShouldHaveSingleItem();
        name.Name.ShouldBe("Block");
        name.LocalSheetId.ShouldBe(0);
        name.Text.ShouldBe("S!$B$2:$C$4");
        name.IsReferenceUnion.ShouldBeTrue();
        name.Areas.ShouldHaveSingleItem().Range
            .ShouldBe(new CellRange(new CellRef(2, 2), new CellRef(4, 3)));
        result.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void An_ordinary_name_that_fails_the_grammar_is_skipped_silently_at_exit_0()
    {
        WorkbookRunResult result = Read(
            """<sheets><sheet name="S" sheetId="1" r:id="rId1"/></sheets><definedNames><definedName name="Rate">0.19</definedName></definedNames>""",
            1);

        DefinedName name = result.Workbook.ShouldNotBeNull().DefinedNames.ShouldHaveSingleItem();
        name.IsReferenceUnion.ShouldBeFalse();
        name.Text.ShouldBe("0.19");

        // §4.6 since RE-1148 (OPEN-18 (c)): W1023 is scoped to the two print built-ins, because
        // "ignored for print" is not merely noisy about `Rate = 0.19` — it is false. Nothing was
        // ignored, the name was never for print, and the sheet paginates exactly as the file asks.
        // The whole `warnings` array, so the claim is silence and not one absent code.
        result.Warnings.ShouldBeEmpty();

        // §7's status policy is unchanged and is the record that remains: a name that was never
        // going to print has no visual impact, so not using it is `skipped`.
        result.Feature(Features.F_PARSE_DefinedNames, FeatureStatus.Skipped).Count.ShouldBe(1);
        result.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void A_print_name_that_fails_the_grammar_is_unsupported_at_exit_2()
    {
        WorkbookRunResult result = Read(
            """<sheets><sheet name="S" sheetId="1" r:id="rId1"/></sheets><definedNames><definedName name="_xlnm.Print_Area" localSheetId="0">OFFSET(S!$A$1,0,0,4,2)</definedName></definedNames>""",
            1);

        // The same W1023, a different status: the sheet will paginate from something other than
        // what the file asked for, which §7 calls `unsupported` and exit 2.
        result.Warning(ParseWarnings.DefinedNameNotReferenceUnion);
        FeatureEntry entry = result.Feature(Features.F_PARSE_DefinedNames, FeatureStatus.Unsupported);
        entry.Detail.ShouldNotBeNullOrWhiteSpace();
        entry.Locations.ShouldHaveSingleItem().Sheet.ShouldBe("S");
        result.ExitCode.ShouldBe(2);
        result.Status.ShouldBe(ReportStatus.UnsupportedContent);
    }

    [Fact]
    public void A_print_titles_name_that_fails_the_grammar_is_unsupported_at_exit_2()
    {
        WorkbookRunResult result = Read(
            """<sheets><sheet name="S" sheetId="1" r:id="rId1"/></sheets><definedNames><definedName name="_xlnm.Print_Titles" localSheetId="0">OFFSET(S!$1:$1,0,0,1,4)</definedName></definedNames>""",
            1);

        // §4.6 names *two* print built-ins, and since RE-1148 one `bool print` decides both
        // halves of the rule for both of them — whether W1023 fires, and `unsupported` versus
        // `skipped`. Only `_xlnm.Print_Area` was ever read until this test: deleting the
        // `PrintTitles` arm of that predicate built with 0 warnings and left `Rendlio.Ooxml`,
        // `Rendlio.Layout` and `Rendlio.Cli` green, so a repeating title row Rendlio cannot
        // read would have gone from W1023 + exit 2 to silence + exit 0 with nothing to say so.
        // The warning names the built-in, which is what distinguishes this from the sibling
        // above rather than the shared code.
        result.Warning(ParseWarnings.DefinedNameNotReferenceUnion)
            .Message.ShouldContain(DefinedName.PrintTitles);

        // The sheet paginates without the titles the file asked to repeat, which §7 calls
        // `unsupported` and exit 2 — the half of the gap that predates the scoping.
        FeatureEntry entry = result.Feature(Features.F_PARSE_DefinedNames, FeatureStatus.Unsupported);
        entry.Detail.ShouldNotBeNullOrWhiteSpace();
        entry.Locations.ShouldHaveSingleItem().Sheet.ShouldBe("S");
        result.ExitCode.ShouldBe(2);
        result.Status.ShouldBe(ReportStatus.UnsupportedContent);
    }

    [Fact]
    public void A_nameless_defined_name_is_dropped_without_an_occurrence()
    {
        WorkbookRunResult result = Read(
            """<sheets><sheet name="S" sheetId="1" r:id="rId1"/></sheets><definedNames><definedName localSheetId="0">S!$A$1</definedName></definedNames>""",
            1);

        // The same schema-invalid shape as a nameless sheet and much lower stakes: §4.6's built-ins
        // are matched by spelling, so nothing addresses a name that has none, nothing indexes
        // defined names, and no rendering changes. Dropped, and recorded in OPEN-20 rather than
        // per file — which is why the run stays clean.
        result.Workbook.ShouldNotBeNull().DefinedNames.ShouldBeEmpty();
        result.Features.ShouldNotContain(entry =>
            string.Equals(entry.Id, Features.F_PARSE_DefinedNames, StringComparison.Ordinal));
        result.Warnings.ShouldBeEmpty();
        result.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void A_localSheetId_outside_the_lexical_space_is_W2010_and_workbook_scoped()
    {
        WorkbookRunResult result = Read(
            """<sheets><sheet name="S" sheetId="1" r:id="rId1"/></sheets><definedNames><definedName name="N" localSheetId="-1">S!$A$1</definedName></definedNames>""",
            1);

        result.Workbook.ShouldNotBeNull().DefinedNames.ShouldHaveSingleItem().LocalSheetId.ShouldBeNull();

        ReportWarning warning = result.Warning(ParseWarnings.UnknownEnumValue);
        warning.Message.ShouldBe("Unknown enum value '-1' on definedName/@localSheetId; default used.");

        // Same reason as sheet/@state: the message names the attribute, the location names what
        // carried it. Sheet is null because the unreadable value is exactly what would have
        // scoped the name to one.
        ReportLocation location = warning.Location.ShouldNotBeNull();
        location.ObjectId.ShouldBe("N");
        location.Sheet.ShouldBeNull();
    }

    [Fact]
    public void A_localSheetId_past_the_sheet_list_is_recorded_as_written()
    {
        WorkbookRunResult result = Read(
            """<sheets><sheet name="S" sheetId="1" r:id="rId1"/></sheets><definedNames><definedName name="_xlnm.Print_Area" localSheetId="7">S!$A$1</definedName></definedNames>""",
            1);

        WorkbookModel workbook = result.Workbook.ShouldNotBeNull();

        // Kept as written rather than normalised: it scopes the name to no sheet, which is what a
        // consumer matching on Sheet.Index concludes on its own.
        workbook.DefinedNames.ShouldHaveSingleItem().LocalSheetId.ShouldBe(7);
        PrintNames.For(workbook.DefinedNames, 0).Area.ShouldBeEmpty();
        result.Has(ParseWarnings.UnknownEnumValue).ShouldBeFalse();
    }

    [Fact]
    public void A_dialogsheet_is_a_dialog_sheet_and_not_selected_here()
    {
        // §4.9's W1024 fires when such a sheet is *selected* for rendering, which is the print
        // selection's decision, not this reader's. All this reader owes is the kind.
        byte[] container = TestPackage.Of(
            ("[Content_Types].xml", TestPackage.ContentTypes(
                ("/xl/workbook.xml", TestPackage.WorkbookType),
                ("/xl/dialog.xml", DialogSheetType))),
            ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
            (
                "xl/workbook.xml",
                """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="D" sheetId="1" r:id="rId1"/></sheets></workbook>"""),
            ("xl/_rels/workbook.xml.rels", TestPackage.Rels(Rel.Office("rId1", "dialogsheet", "dialog.xml"))),
            ("xl/dialog.xml", "<dialogsheet/>"));

        WorkbookRunResult result = WorkbookRun.Build(container);

        result.Workbook.ShouldNotBeNull().Sheets.ShouldHaveSingleItem().Kind.ShouldBe(SheetKind.DialogSheet);
        result.Has(ParseWarnings.SheetNotRendered).ShouldBeFalse();
    }

    [Fact]
    public void The_worksheet_owned_members_are_left_empty()
    {
        // This reader has read workbook.xml and nothing else. Anything a worksheet part carries
        // must therefore be empty rather than defaulted to something plausible.
        Sheet sheet = Read("""<sheets><sheet name="S" sheetId="1" r:id="rId1"/></sheets>""", 1)
            .Workbook.ShouldNotBeNull().Sheets.ShouldHaveSingleItem();

        sheet.Rows.ShouldBeEmpty();
        sheet.Columns.ShouldBeEmpty();
        sheet.Merges.ShouldBeEmpty();
        sheet.Hyperlinks.ShouldBeEmpty();
        sheet.RightToLeft.ShouldBeFalse();
        sheet.Format.ShouldBe(SheetFormat.Unspecified);
        sheet.Detections.ShouldBe(SheetDetections.None);
    }

    /// <summary>
    /// Reads a workbook whose body is <paramref name="body"/>, with <paramref name="sheetParts"/>
    /// worksheet relationships (<c>rId1</c>…) and the parts behind them.
    /// </summary>
    private static WorkbookRunResult Read(string body, int sheetParts)
    {
        var rels = new List<Rel>();
        var parts = new List<(string Name, string Content)>();
        for (int index = 1; index <= sheetParts; index++)
        {
            rels.Add(Rel.Office($"rId{index}", "worksheet", $"worksheets/sheet{index}.xml"));
            parts.Add(($"xl/worksheets/sheet{index}.xml", TestPackage.Worksheet()));
        }

        return WorkbookRun.Build(TestPackage.WithWorkbookBody(body, rels, [.. parts]));
    }

    private static byte[] SheetsPackage(int count)
    {
        var sheets = new StringBuilder("<sheets>");
        var rels = new List<Rel>();
        var parts = new List<(string Name, string Content)>();
        for (int index = 1; index <= count; index++)
        {
            sheets.Append(
                CultureInfo.InvariantCulture,
                $"""<sheet name="S{index}" sheetId="{index}" r:id="rId{index}"/>""");
            rels.Add(Rel.Office($"rId{index}", "worksheet", $"worksheets/sheet{index}.xml"));
            parts.Add(($"xl/worksheets/sheet{index}.xml", TestPackage.Worksheet()));
        }

        sheets.Append("</sheets>");
        return TestPackage.WithWorkbookBody(sheets.ToString(), rels, [.. parts]);
    }
}
