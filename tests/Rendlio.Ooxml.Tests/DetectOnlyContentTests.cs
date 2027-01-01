using System.Globalization;
using System.Security;
using System.Text;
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
    public void Data_validation_rules_are_counted_and_skipped_with_no_warning()
    {
        WorksheetRunResult run = Read(
            """<dataValidations count="2"><dataValidation type="list" sqref="A1:A4"><formula1>"a,b"</formula1></dataValidation><dataValidation type="whole" sqref="C7"/></dataValidations>""");

        // One occurrence per rule, located at the range the rule guards — a reference, never a
        // value, so the FS-09 §5 privacy rule is kept while the report still says where.
        FeatureEntry entry = run.Feature(Features.F_PARSE_DataValidation, FeatureStatus.Skipped);
        entry.Count.ShouldBe(2);
        entry.Locations.Select(static location => location.Ref).ShouldBe(["A1:A4", "C7"], ignoreOrder: true);

        run.Only.Sheet.Detections.DataValidations.ShouldBe(2);

        // §4.9, changed by RE-1148: the occurrences are the whole record and W1015 is not
        // emitted. Asserted as an empty array rather than as one absent code, because the claim
        // is that a sheet whose only detection is validation says nothing at all in `warnings` —
        // which an assertion about W1015 alone would not establish.
        run.Warnings.ShouldBeEmpty();

        // And therefore exit 0. A validated cell prints exactly as an unvalidated one, so there
        // is no deviation here for a verdict to report; this is the smallest end-to-end statement
        // of what RE-1148 was for, and it fails the moment W1015 comes back.
        run.ExitCode.ShouldBe(0);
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
        // outright. So the warning is the whole record (FS-01 OPEN-25).
        WorksheetRunResult run = Read("""<sheetProtection sheet="1" objects="1"/>""");

        run.Warning(ParseWarnings.ProtectionPresent).Severity.ShouldBe(WarningSeverity.Info);

        // Nothing but the faithful-parse entries, which are `rendered` and only visible because
        // the harness runs in diagnose mode.
        run.Features.ShouldAllBe(entry => entry.Status == FeatureStatus.Rendered);

        // Exit 0, not 1, since RE-1148: FS-09 §4's floor lets an `info` warning through, and
        // §4.9's own words for this one are "no rendering effect". The warning is still the whole
        // record — it is in the array, and this row is the reason the floor cannot be implemented
        // as a display filter that drops it.
        run.Warnings.ShouldHaveSingleItem();
        run.ExitCode.ShouldBe(0);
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

    /// <summary>
    /// FS-03 §7 prints the numbers of a filter's rows in blue while the filter is on. Excel was asked for each of these
    /// but the last two, whose reference names no rectangle.
    /// </summary>
    [Theory]
    [InlineData("""<autoFilter ref="A2:C6"/>""", null)]
    [InlineData("""<autoFilter ref="A2:C6"><filterColumn colId="0" hiddenButton="1"/></autoFilter>""", null)]
    [InlineData("""<autoFilter ref="A2:C6"><sortState ref="A3:C6"><sortCondition ref="A3:A6"/></sortState></autoFilter>""", null)]
    [InlineData("""<autoFilter ref="A2:C6"><filterColumn colId="0"><filters/></filterColumn></autoFilter>""", null)]
    [InlineData("""<autoFilter ref="A2:C6"><filterColumn colId="0"><colorFilter/></filterColumn></autoFilter>""", null)]
    [InlineData("""<autoFilter ref="A2:C6"><filterColumn colId="0"><extLst/></filterColumn></autoFilter>""", null)]
    [InlineData("""<autoFilter ref="A2:C6"><filterColumn colId="0"><filters/></filterColumn><filterColumn colId="1"><top10 val="2"/></filterColumn></autoFilter>""", "A2:C6")]
    [InlineData("""<autoFilter ref="A2:C6"><filterColumn colId="0"><customFilters><customFilter operator="greaterThan" val="3"/></customFilters></filterColumn></autoFilter>""", "A2:C6")]
    [InlineData("""<autoFilter ref="A2:C6"><filterColumn colId="0"/><filterColumn colId="1"><filters blank="1"/></filterColumn></autoFilter>""", "A2:C6")]
    [InlineData("""<autoFilter><filterColumn colId="0"><filters blank="1"/></filterColumn></autoFilter>""", null)]
    [InlineData("""<autoFilter ref="A2:C"><filterColumn colId="0"><filters blank="1"/></filterColumn></autoFilter>""", null)]
    public void A_filter_is_on_when_a_column_of_it_has_a_criterion(string filter, string? range)
    {
        // Behind a second one, so that what follows a filter is read whether or not one was found before it.
        CellRange? read = Read(filter + """<autoFilter ref="A9:C9"/><tableParts count="1"><tablePart r:id="rId9"/></tableParts>""")
            .Only.Sheet.Filter;

        (read is { } on ? $"{on.From.ToA1()}:{on.To.ToA1()}" : null).ShouldBe(range);
    }

    [Fact]
    public void The_first_filter_of_a_sheet_counts_and_a_second_one_is_read_past()
    {
        const string On = """<filterColumn colId="0"><filters blank="1"/></filterColumn>""";

        Sheet sheet = Read($"""<autoFilter ref="A2:C6">{On}</autoFilter><autoFilter ref="A9:C12">{On}</autoFilter><tableParts count="1"><tablePart r:id="rId9"/></tableParts>""")
            .Only.Sheet;

        sheet.Filter.ShouldBe(new CellRange(new CellRef(2, 1), new CellRef(6, 3)));
        sheet.Detections.Tables.ShouldBeTrue();
    }

    [Fact]
    public void Table_parts_set_the_sheet_flag_without_a_W1026_of_their_own()
    {
        // §4.11 attributes W1026 to the table *part*, and this sheet declares tableParts without
        // the package holding one — so the flag lands and no warning does.
        WorksheetRunResult run = Read("""<tableParts count="1"><tablePart r:id="rId9"/></tableParts>""");

        run.Only.Sheet.Detections.Tables.ShouldBeTrue();
        run.Has(ParseWarnings.TableFormattingNotApplied).ShouldBeFalse();
    }

    [Fact]
    public void A_picture_element_sets_the_background_flag_and_reports_nothing_here()
    {
        // §3's `picture` row and §4.9's sheet-background bullet. The split is tableParts': the
        // flag is this module's and the report entry is FS-03 §10's, so a parse that raised its
        // own warning would put a W3xxx in the wrong front and double the entry once §10 fires.
        WorksheetRunResult run = Read(
            """<picture r:id="rId1"/>""",
            [Rel.Office("rId1", "image", "../media/image1.png")]);

        run.Only.Sheet.Detections.Background.ShouldBeTrue();
        run.Warnings.ShouldBeEmpty();
        run.Features.ShouldAllBe(entry => entry.Status == FeatureStatus.Rendered);
        run.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void A_sheet_with_no_picture_leaves_the_background_flag_clear()
    {
        // The control arm, and the reason the flag is worth having: §10's rule has two halves and
        // a reader that set the flag unconditionally would satisfy every assertion above.
        Read("""<sheetData><row r="1"><c r="A1"><v>1</v></c></row></sheetData>""")
            .Only.Sheet.Detections.Background.ShouldBeFalse();

        SheetDetections.None.Background.ShouldBeFalse();
    }

    [Fact]
    public void A_picture_whose_relationship_is_missing_is_still_the_same_single_fact()
    {
        // §4.9 records presence and never resolves the @r:id, so a picture naming a relationship
        // the sheet does not declare — and one naming none at all — reach exactly the same state
        // as the resolvable one above. A reader that followed the id would have to decide what a
        // dangling one means, and W1009 is a *relationship* code that no missing arrow can raise.
        foreach (string markup in (string[])["""<picture r:id="rId9"/>""", "<picture/>"])
        {
            WorksheetRunResult run = Read(markup);

            run.Only.Sheet.Detections.Background.ShouldBeTrue(markup);
            run.Warnings.ShouldBeEmpty(markup);
            run.ExitCode.ShouldBe(0, markup);
        }
    }

    [Fact]
    public void The_background_flag_travels_with_the_sheet_that_states_it()
    {
        // FS-03 §10 emits per sheet, so the flag has to be per sheet. Two sheets, one picture:
        // a reader accumulating into workbook-level state would light both. No @r:id, because
        // WithWorksheetBodies declares no `r` prefix — and the test above already shows the
        // attribute makes no difference to what is recorded.
        WorksheetRunResult run = WorksheetRun.Build(
            TestPackage.WithWorksheetBodies("<sheetData/><picture/>", "<sheetData/>"));

        run.Workbook.ShouldNotBeNull().Sheets
            .Select(static sheet => sheet.Detections.Background)
            .ShouldBe([true, false]);
    }

    [Theory]
    [InlineData("""<picture r:id="rId1"/>""")]
    [InlineData("""<picture r:id="rId1"></picture>""")]
    [InlineData("""<picture r:id="rId1"><!-- written by a serialiser that does not self-close --></picture>""")]
    public void A_picture_is_consumed_whole_however_it_is_serialised(string picture)
    {
        // The forward-reader contract §2.3 states, over the two paths the skip actually has: an
        // empty element returns at once, a paired one walks to its end tag. Excel writes the
        // self-closing form and so does the fixture, so the second path is reachable in ordinary
        // input — a comment or whitespace inside is valid XML for an element the schema declares
        // childless — and is covered by nothing else. `tableParts` is the next sibling §3's order
        // gives `picture`, and it is the assertion that matters: a skip that stopped on the wrong
        // node would read it as the picture's child and the sheet would silently lose its tables.
        WorksheetRunResult run = Read(
            picture + """<tableParts count="1"><tablePart r:id="rId9"/></tableParts>""");

        run.Only.Sheet.Detections.Background.ShouldBeTrue(picture);
        run.Only.Sheet.Detections.Tables.ShouldBeTrue(picture);
        run.Warnings.ShouldBeEmpty(picture);
        run.ExitCode.ShouldBe(0, picture);
    }

    [Fact]
    public void A_sheet_stating_picture_twice_records_the_same_single_fact()
    {
        // The cadence FS-03 §10 depends on. §10 owes exactly one W3015 per sheet, and the reason
        // it can be sure of that is that this module hands it a flag rather than a count — so a
        // second element, which CT_Worksheet does not admit and no Excel writes, still leaves one
        // fact behind rather than arming a second entry downstream. Asserted here because it is
        // stated as a claim in ReportBackground's own remarks and pinned by nothing else.
        WorksheetRunResult run = Read(
            """<picture r:id="rId1"/><picture r:id="rId1"/><tableParts count="1"><tablePart r:id="rId9"/></tableParts>""");

        run.Only.Sheet.Detections.ShouldBe(
            SheetDetections.None with { Background = true, Tables = true });
        run.Warnings.ShouldBeEmpty();
        run.ExitCode.ShouldBe(0);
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

        // Exit 0 since RE-1148, and the pair with the escalated case below is what makes the
        // distinction visible end to end: present-but-not-displayed is an `info` the floor lets
        // through, displayed is `warn` + `unsupported` and exit 2.
        run.ExitCode.ShouldBe(0);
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
    public void Hyperlinks_that_land_in_the_model_are_the_layout_s_to_report()
    {
        // What becomes of a link turns on its address and on which pages there are (FS-03 §15), and an
        // entry made here would say it twice.
        WorksheetRunResult run = Read(
            """<hyperlinks><hyperlink ref="A1" location="Sheet1!A9"/><hyperlink ref="B1" location="Sheet1!B9"/></hyperlinks>""");

        run.Only.Sheet.Hyperlinks.Count.ShouldBe(2);
        run.HasFeature(Features.F_PARSE_Hyperlinks, FeatureStatus.Skipped).ShouldBeFalse();
        run.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void A_formula_that_calls_HYPERLINK_is_kept_and_no_other()
    {
        WorksheetRunResult run = Read(
            """
            <sheetData>
              <row r="1"><c r="A1" t="str"><f>HYPERLINK("https://shop.example/"&amp;B1,"open")</f><v>open</v></c><c r="B1"><f>1+1</f><v>2</v></c></row>
              <row r="2"><c r="A2" t="str"><f t="shared" ref="A2:A4" si="0">Hyperlink(B2)</f><v>x</v></c><c r="B2"><f t="shared" ref="B2:B3" si="1">B1+1</f><v>3</v></c></row>
              <row r="3"><c r="A3" t="str"><f t="shared" si="0"/><v>y</v></c><c r="B3"><f t="shared" si="1"/><v>4</v></c></row>
              <row r="4"><c r="A4" t="str"><f t="shared" si="0"/><v>z</v></c></row>
            </sheetData>
            """);

        run.Only.Sheet.LinkFormulas.ShouldBe(
        [
            new LinkFormula(new CellRef(1, 1), "HYPERLINK(\"https://shop.example/\"&B1,\"open\")", new CellRef(1, 1)),
            new LinkFormula(new CellRef(2, 1), "Hyperlink(B2)", new CellRef(2, 1)),

            // Filled down: the file has the text once, for A2.
            new LinkFormula(new CellRef(3, 1), "Hyperlink(B2)", new CellRef(2, 1)),
            new LinkFormula(new CellRef(4, 1), "Hyperlink(B2)", new CellRef(2, 1)),
        ]);

        // The values and the kinds are read as ever, and no text stays on the cell.
        run.Only.Sheet.Rows[2].Cells[1].ShouldBe(new Cell(
            new CellRef(3, 2),
            new CellValue.Number(4),
            XfIndex: 0,
            new CellFormula(FormulaKind.Shared, HasCachedValue: true, Text: null)));
    }

    [Theory]
    [InlineData("HYPERLINK(B1)", true)]
    [InlineData("1+hyperlink(B1)", true)]
    [InlineData("IF(LEN(\"a \"\"b\")=4,HYPERLINK(B1),'It''s 2026'!B1)", true)]
    [InlineData("IF(Table1[a']b'[c]=1,HYPERLINK(B1),1)", true)]

    // A sheet, a defined name, a column and other functions that have the word in their name.
    [InlineData("VLOOKUP(A2,Hyperlinks!$A$1:$B$3,2,FALSE)", false)]
    [InlineData("Hyperlinks!B2", false)]
    [InlineData("Hyperlink!B2", false)]
    [InlineData("'Hyperlinks 2026'!B2", false)]
    [InlineData("'HYPERLINK('!B2", false)]
    [InlineData("COUNTA(Hyperlinks!A1:A3)", false)]
    [InlineData("MyHyperlinks", false)]
    [InlineData("Hyperlink+(1)", false)]
    [InlineData("Table1[Hyperlink]", false)]
    [InlineData("Table1[[#This Row],[HYPERLINK(1)]]", false)]
    [InlineData("HyperlinkText(B1)", false)]
    [InlineData("MYHYPERLINK(B1)", false)]
    [InlineData("\u00DCHYPERLINK(B1)", false)]
    [InlineData("MY_HYPERLINK(B1)", false)]
    [InlineData("MY.HYPERLINK(B1)", false)]
    [InlineData("\\HYPERLINK(B1)", false)]
    [InlineData("A1HYPERLINK(B1)", false)]
    [InlineData("m²HYPERLINK(B1)", false)]

    // The word in a text.
    [InlineData("SUBSTITUTE(B1,\"hyperlink\",\"x\")", false)]
    [InlineData("LEN(\"HYPERLINK(\")", false)]
    [InlineData("\"say \"\"HYPERLINK(\"\" now\"", false)]
    public void Only_a_call_of_HYPERLINK_makes_a_link_formula(string formula, bool call)
    {
        FormulaText.CallsHyperlink(formula).ShouldBe(call);

        Read($"""<sheetData><row r="1"><c r="A1" t="str"><f>{SecurityElement.Escape(formula)}</f><v>x</v></c></row></sheetData>""")
            .Only.Sheet.LinkFormulas.Select(static kept => kept.Text)
            .ShouldBe(call ? [formula] : []);
    }

    [Fact]
    public void A_formula_longer_than_Excel_saves_one_is_not_kept()
    {
        string longest = "HYPERLINK(\"https://shop.example/".PadRight(8_190, 'a') + "\")";

        Read($"""<sheetData><row r="1"><c r="A1"><f>{longest}</f></c></row></sheetData>""")
            .Only.Sheet.LinkFormulas.Count.ShouldBe(1);
        Read($"""<sheetData><row r="1"><c r="A1"><f>{longest} </f></c></row></sheetData>""")
            .Only.Sheet.LinkFormulas.ShouldBeEmpty();
    }

    [Fact]
    public void A_hyperlink_r_id_that_is_not_external_yields_no_uri()
    {
        // §4.8 resolves @r:id through the sheet's rels "TargetMode=External". A relationship
        // pointing inside the package is not a target this model can carry, and inventing one
        // would put a link in the model the file never wrote (FS-01 OPEN-27 (c)).
        WorksheetRunResult run = Read(
            """<hyperlinks><hyperlink ref="A1" r:id="rId7"/></hyperlinks>""",
            [Rel.Office("rId7", "hyperlink", "../drawings/drawing1.xml")]);

        run.Only.Sheet.Hyperlinks.ShouldHaveSingleItem().ExternalUri.ShouldBeNull();
    }

    [Fact]
    public void A_hyperlink_r_id_the_sheet_never_declared_yields_no_uri()
    {
        // A dangling relationship reference. FS-01 OPEN-27 (c): the hyperlink still stands and
        // still covers its range, and the layout says that it leads nowhere — there is no FS-01 code
        // for a broken r:id to raise.
        WorksheetRunResult run = Read("""<hyperlinks><hyperlink ref="A1" r:id="rIdMissing"/></hyperlinks>""");

        run.Only.Sheet.Hyperlinks.ShouldHaveSingleItem().ExternalUri.ShouldBeNull();
    }

    [Fact]
    public void A_hyperlink_naming_no_destination_at_all_still_covers_its_range()
    {
        // Neither @r:id nor @location — schema-valid (both are optional) and useless. The
        // reading is the same as the two above: the range stands, both destination members are
        // null, and the model cannot be told from an internal link whose @location is absent.
        // FS-01 OPEN-27 (c).
        WorksheetRunResult run = Read("""<hyperlinks><hyperlink ref="C3" tooltip="Nowhere"/></hyperlinks>""");

        Hyperlink hyperlink = run.Only.Sheet.Hyperlinks.ShouldHaveSingleItem();
        hyperlink.Range.ShouldBe(new CellRange(new CellRef(3, 3), new CellRef(3, 3)));
        hyperlink.ExternalUri.ShouldBeNull();
        hyperlink.Location.ShouldBeNull();
        hyperlink.Tooltip.ShouldBe("Nowhere");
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
        // (FS-01 OPEN-27 (a)). The occurrence still stands: the hyperlink is in the file.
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
        // OPEN-20 takes for a `sheet` element with no @name. FS-01 OPEN-27 (a).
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

    [Fact]
    public void A_hyperlink_ref_with_reversed_corners_and_dollar_markers_is_ordered()
    {
        // Two claims §4.8's ST_Ref production makes that no other reader reaches: §4.2's rule
        // for a reference naming a fixed area — a hyperlink target does not move, so its `$`
        // markers are discarded — and that "$D$4:$B$2" names the rectangle "B2:D4"
        // names. Ordering the corners once, here, is what keeps every consumer from having to
        // cope with a From below its To — and §4.7's mergeCell/@ref, the only other two-corner
        // production, has no front yet to pin it from.
        WorksheetRunResult run = Read(
            """<hyperlinks><hyperlink ref="$D$4:$B$2" location="Sheet1!A1"/></hyperlinks>""");

        run.Only.Sheet.Hyperlinks.ShouldHaveSingleItem()
            .Range
            .ShouldBe(new CellRange(new CellRef(2, 2), new CellRef(4, 4)));

        run.Has(ParseWarnings.CellOutsideSheetLimits).ShouldBeFalse();
    }

    [Fact]
    public void The_validation_count_is_the_rules_read_not_the_count_attribute()
    {
        // §4.9 says "counted", and @count is the producer's own claim about its markup rather
        // than a fact about it. The occurrence's `count` is now the whole content of that number
        // — so a reader quoting the attribute would state a count the file does not contain and
        // nothing downstream could correct it.
        WorksheetRunResult run = Read(
            """<dataValidations count="99"><dataValidation type="list" sqref="A1"/><dataValidation type="whole" sqref="B1"/></dataValidations>""");

        // The count moved from W1015's message to the occurrence when RE-1148 retired the
        // warning; it is the same number, read from the same place, and @count still does not
        // reach it.
        run.Feature(Features.F_PARSE_DataValidation, FeatureStatus.Skipped).Count.ShouldBe(2);
        run.Only.Sheet.Detections.DataValidations.ShouldBe(2);
        run.Has(ParseWarnings.DataValidationSkipped).ShouldBeFalse();
    }

    [Fact]
    public void A_phonetic_flag_in_a_row_the_grid_cannot_hold_does_not_escalate()
    {
        // The row half of the rule the cell case above states. OPEN-23 (b) skips a row outside
        // §4.2's range whole, so no cell in it is ever read — and §4.9's escalation is "a flag
        // set on a rendered cell". Exactly one W1016, for the row: a second would mean the skip
        // walked into the row rather than consuming it, and the c/@ph inside would then have
        // pushed the run to exit 2 off a cell that was never going to print.
        WorksheetRunResult run = Read(
            """<sheetData><row r="1"><c r="A1"><v>1</v></c></row><row r="1048577"><c r="A1048577" ph="1"><v>2</v></c></row></sheetData>""");

        run.Has(ParseWarnings.PhoneticGuidePresent).ShouldBeFalse();
        run.Only.Sheet.Detections.Phonetic.ShouldBeFalse();
        run.Count(ParseWarnings.CellOutsideSheetLimits).ShouldBe(1);
        run.ExitCode.ShouldBe(1);
    }

    [Fact]
    public void Workbook_and_sheet_protection_are_two_facts_and_two_warnings()
    {
        // §4.9's bullet reads "Workbook/sheet protection", and the two halves are found by two
        // readers. W1027's template has no hole, so the location is the only thing telling the
        // two entries apart — which is why neither is deduped away. §7 puts the workbook-level
        // one first, where a null location sorts.
        WorksheetRunResult run = WorksheetRun.Build(Package(
            """<workbookProtection lockStructure="1"/>""",
            new SheetSpec("Sheet1", """<sheetProtection sheet="1" objects="1"/>""", [])));

        IReadOnlyList<ReportWarning> protection =
        [
            .. run.Warnings.Where(static warning =>
                string.Equals(warning.Code, ParseWarnings.ProtectionPresent, StringComparison.Ordinal)),
        ];

        protection.Count.ShouldBe(2);
        protection.ShouldAllBe(warning => warning.Severity == WarningSeverity.Info);
        protection.Select(static warning => warning.Location?.Sheet).ShouldBe([null, "Sheet1"]);
    }

    [Fact]
    public void Each_sheet_reports_its_own_detections_and_no_other_sheet_s()
    {
        // Every other case here has one sheet, which cannot tell a per-sheet rule from a per-run
        // one. Three of §4.8/§4.9's answers are per-sheet — W1015's count, the hyperlink list and
        // §4.1's Comments flag — and the part-to-sheet binding is the relationship's Source, so a
        // comments part hanging off the first sheet must leave the second alone.
        WorksheetRunResult run = WorksheetRun.Build(Package(
            string.Empty,
            new SheetSpec(
                "First",
                """<sheetData><row r="1"><c r="A1"><v>1</v></c></row></sheetData><dataValidations count="2"><dataValidation type="list" sqref="A1"/><dataValidation type="whole" sqref="B1"/></dataValidations><hyperlinks><hyperlink ref="A1" location="First!A2"/></hyperlinks>""",
                [Rel.Office("rId1", "comments", "../comments1.xml")]),
            new SheetSpec(
                "Second",
                """<sheetData><row r="1"><c r="A1"><v>2</v></c></row></sheetData><dataValidations count="1"><dataValidation type="list" sqref="C3"/></dataValidations>""",
                [])));

        run.Contents.Count.ShouldBe(2);
        Sheet first = run.Contents[0].Sheet;
        Sheet second = run.Contents[1].Sheet;

        // The validation occurrences, once per rule and each located on the sheet that holds
        // it. This is where W1015's per-sheet count went when RE-1148 retired it: three rules
        // across two sheets, and the sheet names are what say the binding is per-sheet.
        run.Feature(Features.F_PARSE_DataValidation, FeatureStatus.Skipped)
            .Locations
            .Select(static location => (location.Sheet, location.Ref))
            .ShouldBe(
                [
                    ("First", "A1"),
                    ("First", "B1"),
                    ("Second", "C3"),
                ],
                ignoreOrder: true);

        first.Detections.DataValidations.ShouldBe(2);
        second.Detections.DataValidations.ShouldBe(1);

        // The comments part hangs off the first sheet's rels and off nothing else.
        first.Detections.Comments.ShouldBeTrue();
        second.Detections.Comments.ShouldBeFalse();
        run.Count(ParseWarnings.CommentsPresent).ShouldBe(1);

        first.Hyperlinks.ShouldHaveSingleItem().Location.ShouldBe("First!A2");
        second.Hyperlinks.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    public void The_detect_only_content_path_never_reads_the_ambient_culture(string culture)
    {
        // §7: "no locale reads (invariant culture everywhere)". Unlike the fixture-level fence,
        // this body is built to distinguish the three cultures from the invariant one, so the
        // assertion has something to fail on:
        //   • col/@width="14.5" — de-DE reads '.' as a group separator, so an ambient-culture
        //     parse turns 14.5 points into 145;
        //   • a hyperlink @ref on column I and its lowercase twin — under tr-TR a
        //     culture-sensitive case fold maps 'i' to 'İ', which is not one of §4.2's A–Z
        //     letters, so the two refs would stop agreeing about which one names a cell;
        //   • a dataValidation @sqref and the rule count behind it, which is the one number
        //     this reader derives rather than copies.
        const string body =
            """<cols><col min="1" max="9" width="14.5" phonetic="1"/></cols><sheetData><row r="1"><c r="A1"><v>1</v></c></row></sheetData><dataValidations count="2"><dataValidation type="list" sqref="I1:I9"/><dataValidation type="whole" sqref="B1"/></dataValidations><hyperlinks><hyperlink ref="I9" location="Sheet1!I1"/><hyperlink ref="i9" location="Sheet1!A1"/></hyperlinks>""";

        string invariant = Describe(Read(body));
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Describe(Read(body)).ShouldBe(invariant);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    private const string Target = "https://example.invalid/docs";

    private static WorksheetRunResult Read(string worksheetBody, IEnumerable<Rel>? sheetRels = null) =>
        WorksheetRun.Build(TestPackage.WithWorksheetBody(worksheetBody, sheetRels));

    /// <summary>
    /// One parse flattened to text — the report plus the model members the report does not carry.
    /// </summary>
    /// <remarks>
    /// Every number is written through <see cref="CultureInfo.InvariantCulture"/> by hand rather
    /// than through a record's <c>ToString()</c>, which formats its <c>double</c> members through
    /// the <em>ambient</em> culture; leaving that in would make the culture assertion test this
    /// method instead of the reader.
    /// </remarks>
    private static string Describe(WorksheetRunResult run)
    {
        var text = new StringBuilder();
        Sheet sheet = run.Only.Sheet;

        foreach (ColumnSpan span in sheet.Columns)
        {
            text.Append(
                CultureInfo.InvariantCulture,
                $"col {span.Min}..{span.Max} w={span.WidthChars?.ToString("R", CultureInfo.InvariantCulture)}\n");
        }

        foreach (Hyperlink link in sheet.Hyperlinks)
        {
            text.Append(
                CultureInfo.InvariantCulture,
                $"link {link.Range.From.Row1},{link.Range.From.Col1}..{link.Range.To.Row1},{link.Range.To.Col1} ");
            text.Append(CultureInfo.InvariantCulture, $"uri={link.ExternalUri} loc={link.Location}\n");
        }

        text.Append(
            CultureInfo.InvariantCulture,
            $"detections v={sheet.Detections.DataValidations} ph={sheet.Detections.Phonetic}\n");
        text.Append(CompatibilityReportSerializer.ToJson(run.Report));
        return text.ToString();
    }

    /// <summary>
    /// A package declaring one worksheet per <paramref name="sheets"/> entry, each with its own
    /// body and its own <c>.rels</c> — the shape <see cref="TestPackage.WithWorksheetBody"/>
    /// cannot build, and the only one in which a per-sheet rule can be shown to be per-sheet.
    /// </summary>
    /// <param name="workbookPrefix">Children of <c>workbook</c> written before <c>sheets</c>.</param>
    /// <param name="sheets">The sheets, in workbook order.</param>
    /// <returns>The container bytes.</returns>
    private static byte[] Package(string workbookPrefix, params SheetSpec[] sheets)
    {
        List<(string Name, string Content)> parts = [];
        List<(string PartName, string Type)> overrides = [("/xl/workbook.xml", TestPackage.WorkbookType)];
        List<Rel> workbookRels = [];
        var elements = new StringBuilder();

        for (int index = 0; index < sheets.Length; index++)
        {
            SheetSpec spec = sheets[index];
            string number = (index + 1).ToString(CultureInfo.InvariantCulture);
            string part = "xl/worksheets/sheet" + number + ".xml";

            overrides.Add(("/" + part, TestPackage.WorksheetType));
            workbookRels.Add(Rel.Office("rId" + number, "worksheet", "worksheets/sheet" + number + ".xml"));
            elements.Append(
                CultureInfo.InvariantCulture,
                $"""<sheet name="{spec.Name}" sheetId="{number}" r:id="rId{number}"/>""");
            parts.Add((part, Element("worksheet", spec.Body)));

            if (spec.Rels.Count > 0)
            {
                parts.Add(("xl/worksheets/_rels/sheet" + number + ".xml.rels", TestPackage.Rels([.. spec.Rels])));
            }
        }

        return TestPackage.Of(
        [
            ("[Content_Types].xml", TestPackage.ContentTypes([.. overrides])),
            ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
            ("xl/workbook.xml", Element("workbook", workbookPrefix + "<sheets>" + elements + "</sheets>")),
            ("xl/_rels/workbook.xml.rels", TestPackage.Rels([.. workbookRels])),
            .. parts,
        ]);
    }

    private static string Element(string root, string body) =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><{root} xmlns="{OoxmlNamespaces.SpreadsheetMl}" xmlns:r="{OoxmlNamespaces.OfficeDocumentRelationships}">{body}</{root}>""";

    /// <summary>One sheet of a <see cref="Package"/>: its name, its body, and its own rels.</summary>
    private sealed record SheetSpec(string Name, string Body, IReadOnlyList<Rel> Rels);
}
