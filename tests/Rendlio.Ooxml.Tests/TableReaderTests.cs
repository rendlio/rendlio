using System.Globalization;
using System.Text.Json;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §4.11: the tables and pivot tables of a sheet are where Excel says they are and ask for the style
/// Excel says they have. The rows without a fixture are the questions of
/// <c>tools/oracle-probe/fs01_table_styles.py</c>, and what they expect is Excel's answer.
/// </summary>
public sealed class TableReaderTests
{
    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Info =
        """<tableStyleInfo name="TableStyleMedium9" showFirstColumn="0" showLastColumn="0" showRowStripes="1" showColumnStripes="0"/>""";

    private static readonly TableStyleInfo Medium9 = new("TableStyleMedium9", false, false, true, false);

    [Fact]
    public void The_fixture_reads_as_Excel_reads_it()
    {
        WorksheetRunResult run = WorksheetRun.BuildFile(RepoPaths.FixtureInput("PARSE/tables"));

        run.Fault.ShouldBeNull();
        using var excel = JsonDocument.Parse(
            File.ReadAllText(Path.Combine(RepoPaths.Fixture("PARSE/tables"), "expected-tables.json")));

        List<string> expected = [];
        foreach (JsonElement sheet in excel.RootElement.EnumerateArray())
        {
            string name = sheet.GetProperty("sheet").GetString()!;
            expected.AddRange(sheet.GetProperty("tables").EnumerateArray().Select(table => string.Join(
                " | ",
                name,
                Text(table, "name"),
                Text(table, "range"),
                "header " + Text(table, "header"),
                "total " + Text(table, "total"),
                Text(table, "style"),
                Flags(table, "firstColumn", "lastColumn", "rowStripes", "columnStripes"))));
            expected.AddRange(sheet.GetProperty("pivots").EnumerateArray().Select(pivot => string.Join(
                " | ",
                name,
                Text(pivot, "name"),
                Text(pivot, "range"),
                Text(pivot, "style"),
                Flags(pivot, "rowHeaders", "columnHeaders", "rowStripes", "columnStripes"))));
        }

        List<string> read = [];
        foreach (Sheet sheet in run.Workbook!.Sheets)
        {
            read.AddRange(sheet.Tables.Select(table => string.Join(
                " | ",
                sheet.Name,
                table.Name,
                A1(table.Range),
                "header " + (table.HeaderRow ? A1(RowOf(table.Range, table.Range.From.Row1)) : string.Empty),
                "total " + (table.TotalRow ? A1(RowOf(table.Range, table.Range.To.Row1)) : string.Empty),
                table.Style!.Name,
                string.Join(' ', table.Style.FirstColumn, table.Style.LastColumn, table.Style.RowStripes, table.Style.ColumnStripes))));
            read.AddRange(sheet.PivotTables.Select(pivot => string.Join(
                " | ",
                sheet.Name,
                pivot.Name,
                A1(pivot.Range),
                pivot.Style!.Name,
                string.Join(' ', pivot.Style.RowHeaders, pivot.Style.ColumnHeaders, pivot.Style.RowStripes, pivot.Style.ColumnStripes))));
        }

        // Excel lists a sheet's pivot tables in an order of its own.
        expected.Count.ShouldBe(7);
        read.ShouldBe(expected, ignoreOrder: true);
    }

    [Fact]
    public void Each_table_prints_with_its_style_and_so_does_the_pivot_table_that_names_one()
    {
        WorksheetRunResult run = WorksheetRun.BuildFile(RepoPaths.FixtureInput("PARSE/tables"));

        run.Features.Single(static entry => entry.Id == Features.F_PARSE_Tables)
            .ShouldSatisfyAllConditions(
                static entry => entry.Status.ShouldBe(FeatureStatus.Rendered),
                static entry => entry.Count.ShouldBe(6),
                static entry => entry.Locations.Select(static place => place.ObjectId).ShouldContain("xl/pivotTables/pivotTable2.xml"));
        run.ExitCode.ShouldBe(0);
    }

    [Theory]
    [InlineData("", Info, true, false)]
    [InlineData("""headerRowCount="0" """, Info, false, false)]
    [InlineData("""headerRowCount="1" """, Info, true, false)]
    [InlineData("""totalsRowCount="1" """, Info, true, true)]
    [InlineData("""totalsRowShown="1" """, Info, true, false)]
    [InlineData("""insertRow="1" """, Info, true, false)]
    public void The_header_row_is_there_unless_the_part_says_no_and_the_total_row_only_when_it_says_so(
        string attributes,
        string info,
        bool header,
        bool total)
    {
        SheetTable table = Only(Read(Part(attributes, info)));

        Frame(table).ShouldBe(new SheetTable("T", new CellRange(new CellRef(1, 1), new CellRef(4, 2)), header, total, Medium9));
    }

    [Theory]
    [InlineData("""<autoFilter ref="A1:B4"/>""", false)]
    [InlineData("""<autoFilter ref="A1:B4"><filterColumn colId="0"><filters><filter val="4"/></filters></filterColumn></autoFilter>""", true)]
    [InlineData("""<autoFilter ref="A1:B4"><filterColumn colId="0"><filters/></filterColumn></autoFilter>""", false)]
    public void A_table_has_the_range_of_its_filter_while_that_is_on(string filter, bool on)
    {
        SheetTable table = Only(Read(Part(string.Empty, filter + Info)));

        table.Filter.ShouldBe(on ? table.Range : null);
        table.Style.ShouldBe(Medium9);
    }

    /// <summary>What a formula that names a column asks for (FS-11 §3.2).</summary>
    [Fact]
    public void The_columns_have_names_and_an_escape_is_the_character_it_stands_for()
    {
        string part = Part(string.Empty, Info).Replace("name=\"b\"", "name=\"b_x000a_c\"", StringComparison.Ordinal);

        Read(part).Only.Sheet.Tables.ShouldHaveSingleItem().Columns.ShouldBe(["a", "b\nc"]);
    }

    /// <summary>Whether a subtotal passes over hidden rows (FS-11 §3.4): only a filter that says what stays.</summary>
    [Theory]
    [InlineData("", false)]
    [InlineData("""<autoFilter ref="A1:B4"/>""", false)]
    [InlineData("""<autoFilter ref="A1:B4"><filterColumn colId="0"><filters><filter val="1"/></filters></filterColumn></autoFilter>""", true)]
    public void A_sheet_is_filtered_where_a_filter_has_a_criterion(string filter, bool isFiltered)
    {
        string part = Part(string.Empty, Info).Replace("<tableColumns", filter + "<tableColumns", StringComparison.Ordinal);
        Read(part).Only.Sheet.IsFiltered.ShouldBe(isFiltered, "on a table");

        Run("<sheetData/>" + filter, []).Only.Sheet.IsFiltered.ShouldBe(isFiltered, "on the sheet");
    }

    [Fact]
    public void A_table_may_name_no_style()
    {
        Only(Read(Part(string.Empty, string.Empty))).Style.ShouldBeNull();
        Only(Read(Part(string.Empty, """<tableStyleInfo showRowStripes="1"/>"""))).Style
            .ShouldBe(new TableStyleInfo(null, false, false, true, false));
        Only(Read(Part(string.Empty, """<tableStyleInfo name="" showRowStripes="1"/>"""))).Style!.Name.ShouldBeNull();
    }

    [Fact]
    public void A_flag_that_is_not_written_is_off()
    {
        Only(Read(Part(string.Empty, """<tableStyleInfo name="TableStyleMedium9"/>"""))).Style
            .ShouldBe(new TableStyleInfo("TableStyleMedium9", false, false, false, false));
    }

    [Fact]
    public void An_escape_in_a_name_is_the_character_it_stands_for()
    {
        // Excel writes the line end in a style's name as _x000a_ here and as itself in styles.xml.
        Only(Read(Part(string.Empty, """<tableStyleInfo name="Mi_x000a_ne"/>"""))).Style!.Name.ShouldBe("Mi\nne");
    }

    [Theory]
    [InlineData("")]
    [InlineData("A1:B2:C3")]
    [InlineData("A:C")]
    [InlineData("A1:XFE4")]
    [InlineData("A0:B4")]
    public void A_table_without_a_rectangle_is_dropped_and_the_report_says_so(string reference)
    {
        WorksheetRunResult run = Read(Part(string.Empty, Info).Replace("A1:B4", reference, StringComparison.Ordinal));

        run.Only.Sheet.Tables.ShouldBeEmpty();
        NotApplied(run, "xl/tables/table1.xml");
    }

    [Fact]
    public void A_count_or_a_flag_that_is_none_takes_its_default_and_says_so()
    {
        WorksheetRunResult run = Read(
            Part("""headerRowCount="yes" totalsRowCount="-1" """, """<tableStyleInfo name="S" showRowStripes="True"/>"""));

        Frame(Only(run)).ShouldBe(new SheetTable(
            "T",
            new CellRange(new CellRef(1, 1), new CellRef(4, 2)),
            HeaderRow: true,
            TotalRow: false,
            new TableStyleInfo("S", false, false, false, false)));
        run.Count(ParseWarnings.UnknownEnumValue).ShouldBe(3);
    }

    [Fact]
    public void Only_a_table_that_the_sheet_names_is_on_the_sheet()
    {
        // A part with a relationship and no tablePart: Excel opens the workbook and shows no table.
        WorksheetRunResult run = Run(
            "<sheetData/>",
            [Rel.Office("rId1", "table", "../tables/table1.xml")],
            ("xl/tables/table1.xml", Part(string.Empty, Info)));

        run.Only.Sheet.Tables.ShouldBeEmpty();
    }

    [Fact]
    public void Tables_come_in_the_order_of_the_sheet_and_each_part_once()
    {
        WorksheetRunResult run = Run(
            """<sheetData/><tableParts count="4"><tablePart r:id="rId2"/><tablePart r:id="rId1"/><tablePart r:id="rId2"/><tablePart r:id="rId7"/></tableParts>""",
            [Rel.Office("rId1", "table", "../tables/table1.xml"), Rel.Office("rId2", "table", "../tables/table2.xml")],
            ("xl/tables/table1.xml", Part(string.Empty, Info, "One")),
            ("xl/tables/table2.xml", Part(string.Empty, Info, "Two")));

        run.Only.Sheet.Tables.Select(static table => table.Name).ShouldBe(["Two", "One"]);
    }

    [Fact]
    public void A_broken_part_costs_its_own_table_and_nothing_else()
    {
        WorksheetRunResult run = Run(
            """<sheetData/><tableParts count="2"><tablePart r:id="rId1"/><tablePart r:id="rId2"/></tableParts>""",
            [Rel.Office("rId1", "table", "../tables/table1.xml"), Rel.Office("rId2", "table", "../tables/table2.xml")],
            ("xl/tables/table1.xml", Part(string.Empty, Info, "One").Replace("</table>", string.Empty, StringComparison.Ordinal)),
            ("xl/tables/table2.xml", Part(string.Empty, Info, "Two")));

        run.Fault.ShouldBeNull();
        run.Only.Sheet.Tables.Select(static table => table.Name).ShouldBe(["Two"]);
        run.Warning(ParseWarnings.MalformedOptionalPart).Message.ShouldContain("xl/tables/table1.xml");
        NotApplied(run, "xl/tables/table1.xml");
        run.Feature(Features.F_PARSE_Tables, FeatureStatus.Rendered)
            .Locations.ShouldHaveSingleItem().ObjectId.ShouldBe("xl/tables/table2.xml");
    }

    [Fact]
    public void A_table_whose_part_is_not_in_the_file_is_reported()
    {
        WorksheetRunResult run = Run(
            """<sheetData/><tableParts count="1"><tablePart r:id="rId1"/></tableParts>""",
            [Rel.Office("rId1", "table", "../tables/table1.xml")]);

        run.Only.Sheet.Tables.ShouldBeEmpty();
        NotApplied(run, "xl/tables/table1.xml");
        run.HasFeature(Features.F_PARSE_Tables, FeatureStatus.Rendered).ShouldBeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_table_whose_link_is_empty_is_reported_by_the_link_and_the_cells_are_read(bool external)
    {
        WorksheetRunResult run = Run(
            """<sheetData><row r="1"><c r="A1"><v>7</v></c></row></sheetData><tableParts count="1"><tablePart r:id="rId1"/></tableParts>""",
            [Rel.Office("rId1", "table", string.Empty) with { External = external }],
            ("xl/tables/table1.xml", Part(string.Empty, Info)));

        run.Fault.ShouldBeNull();
        run.ExitCode.ShouldBe(2);
        run.Only.Sheet.Rows.ShouldHaveSingleItem().Cells.ShouldHaveSingleItem();
        run.Only.Sheet.Tables.ShouldBeEmpty();
        NotApplied(run, "xl/worksheets/sheet1.xml#rId1");
    }

    [Fact]
    public void Two_empty_links_are_two_tables_that_cannot_be_read()
    {
        WorksheetRunResult run = Run(
            """<sheetData/><tableParts count="3"><tablePart r:id="rId1"/><tablePart r:id="rId2"/><tablePart r:id="rId1"/></tableParts>""",
            [Rel.Office("rId1", "table", string.Empty), Rel.Office("rId2", "table", string.Empty)]);

        string[] links = ["xl/worksheets/sheet1.xml#rId1", "xl/worksheets/sheet1.xml#rId2"];
        run.Fault.ShouldBeNull();
        run.Feature(Features.F_PARSE_Tables, FeatureStatus.Unsupported).Locations
            .Select(static where => where.ObjectId).ShouldBe(links);
        run.Warnings.Select(static warning => warning.Message)
            .ShouldBe(links.Select(static link => $"Table formatting on '{link}' not applied."));
    }

    [Fact]
    public void The_format_of_a_tables_border_is_read_and_one_that_is_no_index_is_none()
    {
        Only(Read(Part("""tableBorderDxfId="3" """, Info))).BorderDxfId.ShouldBe(3);
        Only(Read(Part(string.Empty, Info))).BorderDxfId.ShouldBeNull();
        Only(Read(Part("""tableBorderDxfId="-1" """, Info))).BorderDxfId.ShouldBeNull();
    }

    [Fact]
    public void A_style_inside_somebody_elses_element_is_not_the_tables()
    {
        const string foreign =
            """<x:own xmlns:x="urn:rendlio-tests:not-understood"><tableStyleInfo name="Wrong"/></x:own>""";

        Only(Read(Part(string.Empty, foreign + Info))).Style.ShouldBe(Medium9);
    }

    [Fact]
    public void A_pivot_table_is_on_the_sheet_that_has_the_relationship()
    {
        WorksheetRunResult run = Pivot(
            """<location ref="B4:F14" firstHeaderRow="1" firstDataRow="2" firstDataCol="1" rowPageCount="1" colPageCount="1"/>"""
            + """<pivotTableStyleInfo name="PivotStyleLight16" showRowHeaders="1" showColHeaders="1" showRowStripes="0" showColStripes="1" showLastColumn="1"/>""");

        run.Only.Sheet.PivotTables.ShouldBe(
        [
            new SheetPivotTable(
                "P",
                new CellRange(new CellRef(4, 2), new CellRef(14, 6)),
                FirstHeaderRow: 1,
                FirstDataRow: 2,
                FirstDataColumn: 1,
                new PivotTableStyleInfo("PivotStyleLight16", true, true, false, true, true))
            {
                PartName = "xl/pivotTables/pivotTable1.xml",
                PageFields = new PivotPageFields(0, 1, 1, OverThenDown: false),
            },
        ]);
        run.Warnings.ShouldBeEmpty();
        FeatureEntry entry = run.Feature(Features.F_PARSE_Tables, FeatureStatus.Rendered);
        entry.Locations.ShouldHaveSingleItem().ObjectId.ShouldBe("xl/pivotTables/pivotTable1.xml");
        entry.Detail.ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public void A_pivot_table_says_what_its_rows_and_its_columns_are()
    {
        SheetPivotTable pivot = Pivot(
            """<location ref="A3:E9" firstHeaderRow="1" firstDataRow="3" firstDataCol="2" rowPageCount="2" colPageCount="1"/>"""
            + """<pivotFields count="3"><pivotField axis="axisRow" insertPageBreak="1"/><pivotField axis="axisCol" compact="0" outline="0"/><pivotField/></pivotFields>"""
            + """<rowFields count="2"><field x="0"/><field x="2"/></rowFields>"""
            + """<rowItems count="4"><i><x/><x v="3"/></i><i r="1"><x v="1"/></i><i t="blank"><x/></i><i t="default"><x/></i><i t="grand"><x/></i></rowItems>"""
            + """<colFields count="2"><field x="1"/><field x="-2"/></colFields>"""
            + """<colItems count="3"><i><x/><x/></i><i r="1" i="1"><x v="1"/></i><i t="sum" r="0"><x/></i></colItems>"""
            + """<pageFields count="2"><pageField fld="2" hier="-1"/><pageField fld="1" hier="-1"/></pageFields>"""
            + """<dataFields count="2"><dataField fld="2"/><dataField fld="1"/></dataFields>""").Only.Sheet.PivotTables.ShouldHaveSingleItem();

        pivot.Rows.Fields.ShouldBe(
        [
            new PivotAxisField(IsValues: false, Outline: true, Compact: true, BreaksPages: true),
            new PivotAxisField(IsValues: false, Outline: true, Compact: true, BreaksPages: false),
        ]);
        pivot.Rows.Lines.ShouldBe(
        [
            new PivotLine(PivotLineKind.Item, 0, 2),
            new PivotLine(PivotLineKind.Item, 1, 1),
            new PivotLine(PivotLineKind.Blank, 0, 1),
            new PivotLine(PivotLineKind.Subtotal, 0, 1),
            new PivotLine(PivotLineKind.GrandTotal, 0, 1),
        ]);
        pivot.Columns.Fields.ShouldBe(
        [
            new PivotAxisField(IsValues: false, Outline: false, Compact: false, BreaksPages: false),
            new PivotAxisField(IsValues: true, Outline: false, Compact: true, BreaksPages: false),
        ]);
        pivot.Columns.Lines.ShouldBe(
        [
            new PivotLine(PivotLineKind.Item, 0, 2),
            new PivotLine(PivotLineKind.Item, 1, 1, Value: 1),
            new PivotLine(PivotLineKind.Subtotal, 0, 1),
        ]);
        pivot.HasValues.ShouldBeTrue();
        pivot.PageFields.ShouldBe(new PivotPageFields(2, 2, 1, OverThenDown: false));
        pivot.FirstValue.ShouldBe((6, 3));
        pivot.FirstColumnLabels.ShouldBe(4);
        pivot.FoldButtons.ShouldBeTrue();
        pivot.Indent.ShouldBe(1);
    }

    /// <summary>What the root says of the whole pivot table, and what is so where it says nothing.</summary>
    [Fact]
    public void A_pivot_table_says_how_its_labels_and_its_grand_totals_print()
    {
        const string location = """<location ref="A3:E9" firstHeaderRow="1" firstDataRow="3" firstDataCol="2"/>""";
        SheetPivotTable plain = Pivot(location).Only.Sheet.PivotTables.ShouldHaveSingleItem();
        SheetPivotTable other = Pivot(
            location,
            attributes: """showDrill="0" printDrill="1" indent="3" itemPrintTitles="1" colGrandTotals="0" rowGrandTotals="1" """)
            .Only.Sheet.PivotTables.ShouldHaveSingleItem();

        (plain.FoldButtons, plain.PrintsFoldButtons, plain.Indent, plain.RepeatsLabels, plain.GrandTotals)
            .ShouldBe((true, false, 1, false, true));
        (other.FoldButtons, other.PrintsFoldButtons, other.Indent, other.RepeatsLabels, other.GrandTotals)
            .ShouldBe((false, true, 3, true, false));
    }

    /// <summary>The label of an item is missing where a function of the values stands in a line of its own, before the first label and behind it.</summary>
    [Fact]
    public void A_line_without_an_item_of_a_field_begins_at_the_next_one()
    {
        SheetPivotTable pivot = Pivot(
            """<location ref="A3:C7" firstHeaderRow="1" firstDataRow="1" firstDataCol="2"/><rowFields><field x="0"/><field x="1"/></rowFields>"""
            + """<rowItems><i><x/><x/></i><i t="sum"><x v="1048832"/><x/></i><i t="avg" r="1"><x/></i><i><x v="1"/><x v="1048832"/></i>"""
            + """<i r="2147483647"><x v="1048832"/><x v="1048832"/></i></rowItems>""").Only.Sheet.PivotTables.ShouldHaveSingleItem();

        pivot.Rows.Lines.ShouldBe(
        [
            new PivotLine(PivotLineKind.Item, 0, 2),
            new PivotLine(PivotLineKind.Subtotal, 1, 1),
            new PivotLine(PivotLineKind.Subtotal, 1, 1),
            new PivotLine(PivotLineKind.Item, 0, 1),
            new PivotLine(PivotLineKind.Item, int.MaxValue, 0),
        ]);
    }

    /// <summary>The sheet's own rule does not say that it is one for each group.</summary>
    [Fact]
    public void A_pivot_table_says_which_rules_are_worked_out_by_groups()
    {
        SheetPivotTable pivot = Pivot(
            """<location ref="A3:C7" firstHeaderRow="1" firstDataRow="1" firstDataCol="2"/><conditionalFormats count="7">"""
            + """<conditionalFormat type="row" priority="3"><pivotAreas count="1"><pivotArea type="all"/></pivotAreas></conditionalFormat>"""
            + """<conditionalFormat type="column" priority="1"/><conditionalFormat type="all" priority="2"/><conditionalFormat priority="4"/>"""
            + """<conditionalFormat type="row"/><conditionalFormat type="row" priority="x"/><other type="row" priority="5"/></conditionalFormats>""")
            .Only.Sheet.PivotTables.ShouldHaveSingleItem();

        pivot.GroupedRules.ShouldBe([new PivotGroupedRule(3, ByColumns: false), new PivotGroupedRule(1, ByColumns: true)]);
    }

    /// <summary>The lines and the rules of all pivot tables together take no more room than the cells of a workbook may.</summary>
    [Theory]
    [InlineData(6, false)]
    [InlineData(5, true)]
    public void Each_line_of_a_pivot_table_counts_as_a_cell(long cap, bool refused)
    {
        WorksheetRunResult run = Pivot(
            """<location ref="A3:B6" firstHeaderRow="1" firstDataRow="1" firstDataCol="1"/><rowItems><i/><i/><i t="grand"/></rowItems><colItems><i/><i/></colItems><conditionalFormats><conditionalFormat type="row" priority="1"/></conditionalFormats>""",
            limits: ResourceLimits.Defaults with { MaxUsedRangeCells = cap });

        run.ExitCode.ShouldBe(refused ? 4 : 0);
        run.FaultCode.ShouldBe(refused ? SecurityWarnings.UsedRangeCellsExceeded : null);
    }

    /// <summary>A part may name any field, state any number and have more fields than Excel has room for.</summary>
    [Fact]
    public void What_a_pivot_table_says_of_its_fields_is_taken_as_far_as_it_goes()
    {
        SheetPivotTable pivot = Pivot(
            """<location ref="A3:B4" firstHeaderRow="4294967295" firstDataRow="9" firstDataCol="9"/>"""
            + "<rowFields>" + string.Concat(Enumerable.Repeat("""<field x="7"/>""", 100)) + "</rowFields>"
            + """<rowItems><i r="4294967295"><x/></i><i r="-1" i="x"/><other/></rowItems>""").Only.Sheet.PivotTables.ShouldHaveSingleItem();

        pivot.Rows.Fields.Count.ShouldBe(PivotTableReader.MaxAxisFields);
        pivot.Rows.Fields[0].ShouldBe(new PivotAxisField(IsValues: false, Outline: true, Compact: true, BreaksPages: false));
        pivot.Rows.Lines.Count.ShouldBe(2);
        pivot.FirstValue.ShouldBe((5, 3));
        pivot.FirstColumnLabels.ShouldBe(5);
        pivot.HasValues.ShouldBeFalse();
    }

    [Fact]
    public void A_pivot_table_may_name_no_style_and_must_say_where_it_is()
    {
        const string location = """<location ref="A1:F7" firstHeaderRow="0" firstDataRow="4" firstDataCol="1"/>""";

        WorksheetRunResult silent = Pivot(location);
        silent.Only.Sheet.PivotTables.ShouldHaveSingleItem().Style.ShouldBeNull();
        silent.Warnings.ShouldBeEmpty();
        WorksheetRunResult nameless = Pivot(location + """<pivotTableStyleInfo showRowHeaders="1"/>""");
        nameless.Only.Sheet.PivotTables.ShouldHaveSingleItem().Style!.Name.ShouldBeNull();
        nameless.Warnings.ShouldBeEmpty();
        Pivot("""<pivotTableStyleInfo name="PivotStyleLight16"/>""").Only.Sheet.PivotTables.ShouldBeEmpty();
        Pivot(location.Replace("A1:F7", "A:F", StringComparison.Ordinal)).Only.Sheet.PivotTables.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("table", "xl/tables/table1.xml")]
    [InlineData("pivotTable", "xl/pivotTables/pivotTable1.xml")]
    public void A_part_with_another_root_is_no_table(string type, string part)
    {
        WorksheetRunResult run = Run(
            """<sheetData/><tableParts count="1"><tablePart r:id="rId1"/></tableParts>""",
            [Rel.Office("rId1", type, "../" + part["xl/".Length..])],
            (part, $"""<other xmlns="{Main}" ref="A1:B2"/>"""));

        run.Fault.ShouldBeNull();
        run.Only.Sheet.Tables.ShouldBeEmpty();
        run.Only.Sheet.PivotTables.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("showFirstColumn", true, false, false, false)]
    [InlineData("showLastColumn", false, true, false, false)]
    [InlineData("showRowStripes", false, false, true, false)]
    [InlineData("showColumnStripes", false, false, false, true)]
    public void Each_switch_of_a_table_moves_its_own_part_and_no_other(
        string attribute,
        bool firstColumn,
        bool lastColumn,
        bool rowStripes,
        bool columnStripes)
    {
        Only(Read(Part(string.Empty, $"""<tableStyleInfo name="S" {attribute}="1"/>"""))).Style
            .ShouldBe(new TableStyleInfo("S", firstColumn, lastColumn, rowStripes, columnStripes));
    }

    [Theory]
    [InlineData("showRowHeaders", true, false, false, false, false)]
    [InlineData("showColHeaders", false, true, false, false, false)]
    [InlineData("showRowStripes", false, false, true, false, false)]
    [InlineData("showColStripes", false, false, false, true, false)]
    [InlineData("showLastColumn", false, false, false, false, true)]
    public void Each_switch_of_a_pivot_table_moves_its_own_part_and_no_other(
        string attribute,
        bool rowHeaders,
        bool columnHeaders,
        bool rowStripes,
        bool columnStripes,
        bool lastColumn)
    {
        Pivot($"""<location ref="A1:F7"/><pivotTableStyleInfo name="S" {attribute}="1"/>""")
            .Only.Sheet.PivotTables.ShouldHaveSingleItem().Style
            .ShouldBe(new PivotTableStyleInfo("S", rowHeaders, columnHeaders, rowStripes, columnStripes, lastColumn));
    }

    [Fact]
    public void The_three_numbers_of_a_pivot_table_are_told_apart_and_none_is_zero()
    {
        SheetPivotTable stated = Pivot("""<location ref="A1:F9" firstHeaderRow="1" firstDataRow="2" firstDataCol="3"/>""")
            .Only.Sheet.PivotTables.ShouldHaveSingleItem();
        (stated.FirstHeaderRow, stated.FirstDataRow, stated.FirstDataColumn).ShouldBe((1, 2, 3));

        SheetPivotTable silent = Pivot("""<location ref="A1:F9"/>""").Only.Sheet.PivotTables.ShouldHaveSingleItem();
        (silent.FirstHeaderRow, silent.FirstDataRow, silent.FirstDataColumn).ShouldBe((0, 0, 0));
    }

    [Fact]
    public void The_name_is_the_one_that_formulas_use_with_its_escapes_undone()
    {
        // Read from Excel on 2026-12-30: a pivot table named a_x0062_c is abc, and of a table's two names the
        // one it shows is @displayName.
        string part = Part(string.Empty, Info);

        Only(Read(part.Replace("displayName=\"T\"", "displayName=\"Shown\"", StringComparison.Ordinal))).Name
            .ShouldBe("Shown");
        Only(Read(part.Replace("displayName=\"T\"", "displayName=\"a_x0062_c\"", StringComparison.Ordinal))).Name
            .ShouldBe("abc");
        Pivot("""<location ref="A1:F7"/>""", name: "a_x0062_c").Only.Sheet.PivotTables.ShouldHaveSingleItem().Name
            .ShouldBe("abc");
    }

    [Theory]
    [InlineData("table", "xl/tables/table1.xml")]
    [InlineData("pivotTable", "xl/pivotTables/pivotTable1.xml")]
    public void A_DOCTYPE_in_the_part_refuses_the_workbook_as_in_every_part_that_is_read(string type, string part)
    {
        // Until these parts were read nobody saw one there. FS-01 §1.4: this is FS-12's refusal, not a part to skip.
        WorksheetRunResult run = Run(
            """<sheetData/><tableParts count="1"><tablePart r:id="rId1"/></tableParts>""",
            [Rel.Office("rId1", type, "../" + part["xl/".Length..])],
            (part, $"""<!DOCTYPE x [<!ENTITY e "e">]><x xmlns="{Main}">&e;</x>"""));

        run.FaultCode.ShouldBe(SecurityWarnings.DtdProhibited);
        run.ExitCode.ShouldBe(3);
    }

    [Theory]
    [InlineData("table")]
    [InlineData("pivotTable")]
    public void A_relationship_that_leads_out_of_the_file_gives_no_table(string type)
    {
        WorksheetRunResult run = Run(
            """<sheetData/><tableParts count="1"><tablePart r:id="rId1"/></tableParts>""",
            [Rel.Office("rId1", type, "https://example.com/table1.xml") with { External = true }]);

        run.Fault.ShouldBeNull();
        run.Only.Sheet.Tables.ShouldBeEmpty();
        run.Only.Sheet.PivotTables.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    [InlineData("fa-IR")]
    public void The_language_of_the_computer_changes_nothing(string culture)
    {
        const string location = """<location ref="I1:BI12" firstHeaderRow="1" firstDataRow="2" firstDataCol="3"/>""";
        string part = Part("""headerRowCount="0" totalsRowCount="1" """, Info)
            .Replace("A1:B4", "I1:BI12", StringComparison.Ordinal);
        SheetTable table = Only(Read(part));
        SheetPivotTable pivot = Pivot(location).Only.Sheet.PivotTables.ShouldHaveSingleItem();

        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Frame(Only(Read(part))).ShouldBe(Frame(table));
            Pivot(location).Only.Sheet.PivotTables.ShouldHaveSingleItem().ShouldBe(pivot);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    private static WorksheetRunResult Read(string part) => Run(
        """<sheetData/><tableParts count="1"><tablePart r:id="rId1"/></tableParts>""",
        [Rel.Office("rId1", "table", "../tables/table1.xml")],
        ("xl/tables/table1.xml", part));

    private static WorksheetRunResult Pivot(string children, string name = "P", string attributes = "", ResourceLimits? limits = null) => WorksheetRun.Build(
        TestPackage.WithWorksheetBody(
            "<sheetData/>",
            [Rel.Office("rId1", "pivotTable", "../pivotTables/pivotTable1.xml")],
            (
                "xl/pivotTables/pivotTable1.xml",
                $"""<pivotTableDefinition xmlns="{Main}" name="{name}" cacheId="1" {attributes}>{children}</pivotTableDefinition>""")),
        limits);

    private static WorksheetRunResult Run(
        string body,
        IEnumerable<Rel> relationships,
        params (string Name, string Content)[] parts) =>
        WorksheetRun.Build(TestPackage.WithWorksheetBody(body, relationships, parts));

    private static string Part(string attributes, string info, string name = "T") =>
        $"""<table xmlns="{Main}" id="1" name="{name}" displayName="{name}" ref="A1:B4" {attributes}><tableColumns count="2"><tableColumn id="1" name="a"/><tableColumn id="2" name="b"/></tableColumns>{info}</table>""";

    private static void NotApplied(WorksheetRunResult run, string part)
    {
        run.Warning(ParseWarnings.TableFormattingNotApplied).Message.ShouldContain(part);
        FeatureEntry entry = run.Feature(Features.F_PARSE_Tables, FeatureStatus.Unsupported);
        entry.Locations.ShouldHaveSingleItem().ObjectId.ShouldBe(part);
        entry.Detail.ShouldNotBeNullOrEmpty();
    }

    /// <summary>The only table, without the names of its columns, which one test asks for by themselves.</summary>
    private static SheetTable Only(WorksheetRunResult run) =>
        run.Only.Sheet.Tables.ShouldHaveSingleItem() with { Columns = [] };

    /// <summary>The table without its columns, which only a slicer asks for (<see cref="SlicerReaderTests"/>).</summary>
    private static SheetTable Frame(SheetTable table) => table with { Id = null, ColumnIds = [], Filters = [] };

    private static CellRange RowOf(CellRange range, int row) =>
        new(new CellRef(row, range.From.Col1), new CellRef(row, range.To.Col1));

    private static string A1(CellRange range) => range.From.ToA1() + ":" + range.To.ToA1();

    private static string Text(JsonElement element, string name) => element.GetProperty(name).GetString() ?? string.Empty;

    private static string Flags(JsonElement element, params string[] names) =>
        string.Join(' ', names.Select(name => element.GetProperty(name).GetBoolean()));
}
