using System.IO.Compression;
using System.Text;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §4.14, §6.10 and the filters of §4.11: what a slicer or a timeline shows, how it looks and what it
/// filters. <c>LAY/slicers</c> has the slicers of a table, <c>LAY/timelines</c> one of a pivot table and three
/// timelines; the other cases change a line of one of them.
/// </summary>
public sealed class SlicerReaderTests
{
    private const string OfTable = "LAY/slicers";
    private const string OfPivot = "LAY/timelines";

    private const string Slicers = "xl/slicers/slicer1.xml";
    private const string PivotSlicerCache = "xl/slicerCaches/slicerCache1.xml";
    private const string Table = "xl/tables/table1.xml";
    private const string PivotCache = "xl/pivotCache/pivotCacheDefinition1.xml";
    private const string Timelines = "xl/timelines/timeline1.xml";
    private const string TimelineCache = "xl/timelineCaches/timelineCache1.xml";
    private const string Styles = "xl/styles.xml";

    [Fact]
    public void The_slicers_of_a_table_are_read_with_the_column_each_shows()
    {
        (WorkbookIntake read, CompatibilityReport report) = Read(OfTable);

        IReadOnlyDictionary<string, Slicer> slicers = read.Workbook.Slicers;
        slicers.Keys.ShouldBe(["Place", "Kind", "Size", "Day", "Board"]);
        slicers["place"].ShouldBe(
            new Slicer("Place", "Place", true, 1, 254_906 / 12_700.0, null, Column(1)), "a name is found in any case");
        slicers["Kind"].ShouldBe(
            new Slicer("Kind", "Kind of goods", true, 1, 254_906 / 12_700.0, "SlicerStyleDark2", Column(2)));
        slicers["Size"].ShouldBe(new Slicer("Size", "Size", true, 3, 18.0, "SlicerStyleOther2", Column(3)));
        slicers["Day"].ShouldBe(
            new Slicer("Day", "Day", false, 2, 254_906 / 12_700.0, "SlicerStyleLight6", Column(4)) { FirstItem = 2 });
        slicers["Board"].Source.ShouldBe(Column(1) with { Descending = true });
        read.Workbook.Timelines.ShouldBeEmpty();

        SheetTable table = read.Workbook.Sheets[0].Tables.ShouldHaveSingleItem();
        table.Id.ShouldBe(1);
        table.ColumnIds.ShouldBe([1, 2, 3, 4]);
        TableColumnFilter filter = table.Filters.ShouldHaveSingleItem();
        (filter.Column, filter.Kind, filter.Blanks).ShouldBe((0, TableFilterKind.Listed, false));
        filter.Values.ShouldBe(["North", "South", "co-op"]);

        read.Workbook.Sheets[1].Drawings.Select(static frame => frame.SlicerName)
            .ShouldBe(["Place", "Kind", "Size", "Day", "Board"]);
        report.Warnings.ShouldNotContain(static warning => warning.Code == ParseWarnings.UnknownEnumValue);

        static TableSlicerSource Column(int id) => new(1, id, false, true, SlicerNoData.Last);
    }

    [Fact]
    public void What_a_slicer_does_not_state_has_the_value_of_a_new_one()
    {
        Slicer slicer = Read(OfTable, (Slicers, static text => text
                .Replace(" caption=\"Place\" rowHeight=\"254906\"", string.Empty, StringComparison.Ordinal)))
            .Read.Workbook.Slicers["Place"];

        slicer.Caption.ShouldBeNull("Excel prints no heading then, and not the name");
        (slicer.ShowCaption, slicer.Columns, slicer.RowHeightPt, slicer.Style, slicer.FirstItem)
            .ShouldBe((true, 1, 19.0, null, 0));
    }

    [Theory]
    [InlineData("columnCount=\"0\"", 1)]
    [InlineData("columnCount=\"-3\"", 1)]
    [InlineData("columnCount=\"two\"", 1)]
    [InlineData("columnCount=\"99999999999\"", 1)]
    [InlineData("columnCount=\"20000\"", 20_000)]
    public void A_slicer_has_a_column_at_least(string attribute, int columns) =>
        Read(OfTable, (Slicers, text => text.Replace("columnCount=\"3\"", attribute, StringComparison.Ordinal)))
            .Read.Workbook.Slicers["Size"].Columns.ShouldBe(columns);

    [Fact]
    public void An_escape_in_a_caption_is_the_character_it_stands_for() =>
        Read(OfTable, (Slicers, static text => text.Replace("Kind of goods", "Kind_x000a_of", StringComparison.Ordinal)))
            .Read.Workbook.Slicers["Kind"].Caption.ShouldBe("Kind\nof");

    [Theory]
    [InlineData(" crossFilter=\"showItemsWithDataAtTop\"", "", SlicerNoData.Last)]
    [InlineData(" crossFilter=\"showItemsWithNoData\"", "", SlicerNoData.InPlace)]
    [InlineData(" crossFilter=\"none\"", "", SlicerNoData.NotShown)]
    [InlineData("", Hides, SlicerNoData.Hidden)]
    [InlineData(" crossFilter=\"none\"", Hides, SlicerNoData.Hidden)]
    public void A_cache_says_what_becomes_of_an_item_without_data(string attribute, string extension, SlicerNoData expected)
    {
        Read(OfTable, (PivotSlicerCache, text => text
                .Replace(" column=\"1\"", " column=\"1\"" + attribute, StringComparison.Ordinal)
                .Replace("</extLst>", extension + "</extLst>", StringComparison.Ordinal)))
            .Read.Workbook.Slicers["Place"].Source!.NoData.ShouldBe(expected);

        Read(OfPivot, (PivotSlicerCache, text => text
                .Replace("pivotCacheId=\"7\"", "pivotCacheId=\"7\"" + attribute, StringComparison.Ordinal)
                .Replace(
                    "</slicerCacheDefinition>",
                    extension.Length == 0 ? "</slicerCacheDefinition>" : "<extLst>" + extension + "</extLst></slicerCacheDefinition>",
                    StringComparison.Ordinal)))
            .Read.Workbook.Slicers["Region"].Source!.NoData.ShouldBe(expected);
    }

    [Fact]
    public void A_slicer_of_no_cache_or_of_a_cube_has_no_source()
    {
        Read(OfTable, (Slicers, static text => text.Replace("cache=\"Slicer_Place\"", "cache=\"Gone\"", StringComparison.Ordinal)))
            .Read.Workbook.Slicers["Place"].Source.ShouldBeNull();
        Read(OfPivot, (PivotSlicerCache, static text => text
                .Replace("<tabular", "<olap", StringComparison.Ordinal).Replace("</tabular", "</olap", StringComparison.Ordinal)))
            .Read.Workbook.Slicers["Region"].Source.ShouldBeNull();
    }

    /// <summary>
    /// The items stand in the order of the slicer's own part. Their texts come from the pivot cache, and one that the
    /// pivot table gives another name has that. The slicer calls the field REGION and the cache calls it Region.
    /// </summary>
    [Fact]
    public void The_items_of_a_pivot_table_come_from_its_cache()
    {
        PivotSlicerSource source = Read(OfPivot).Read.Workbook.Slicers["Region"].Source.ShouldBeOfType<PivotSlicerSource>();

        source.Items.Select(static item => (Text(item.Value), item.Caption, item.Selected, item.HasData)).ShouldBe(
        [
            ("East", null, true, true),
            ("South", null, false, true),
            ("North", "Up north", true, true),
            (null, null, true, false),
        ]);
        source.Items[3].Value.ShouldBe(CellValue.Blank.Instance);
    }

    [Fact]
    public void The_items_of_a_field_are_of_every_kind()
    {
        PivotSlicerSource source = Read(OfPivot, (PivotCache, static text => text
                .Replace("name=\"Region\" numFmtId=\"0\"", "name=\"Region\" numFmtId=\"4\"", StringComparison.Ordinal)
                .Replace(
                    """<s v="North"/><s v="South"/><s v="East"/><m/>""",
                    """<n v="2.5"/><d v="2026-03-01T00:00:00"/><b v="1"/><e v="#N/A"/>""",
                    StringComparison.Ordinal)))
            .Read.Workbook.Slicers["Region"].Source.ShouldBeOfType<PivotSlicerSource>();

        source.NumberFormatId.ShouldBe(4);
        source.Items.Select(static item => item.Value).ShouldBe(
        [
            new CellValue.Boolean(true),
            new CellValue.Number(46_082),
            new CellValue.Number(2.5),
            new CellValue.Error(CellError.NA),
        ]);
    }

    /// <summary>A date by its months: the items are the names of the groups and not the days.</summary>
    [Fact]
    public void The_items_of_a_grouped_field_are_its_groups()
    {
        PivotSlicerSource source = Read(OfPivot, (PivotCache, static text => text.Replace(
                """<s v="North"/><s v="South"/><s v="East"/><m/></sharedItems>""",
                """<s v="1"/></sharedItems><fieldGroup base="0"><rangePr groupBy="months"/><groupItems count="4">"""
                + """<s v="&lt;1/1/2026"/><s v="Jan"/><s v="Feb"/><s v="&gt;1/1/2027"/></groupItems></fieldGroup>""",
                StringComparison.Ordinal)))
            .Read.Workbook.Slicers["Region"].Source.ShouldBeOfType<PivotSlicerSource>();

        source.Items.Select(static item => Text(item.Value)).ShouldBe(["Feb", "Jan", "<1/1/2026", ">1/1/2027"]);
    }

    /// <summary>An item that the cache does not hold: the slicer has no source, and none of its buttons is made up.</summary>
    [Theory]
    [InlineData(PivotSlicerCache, "<i x=\"3\"", "<i x=\"4\"")]
    [InlineData(PivotSlicerCache, "<i x=\"3\"", "<i x=\"-1\"")]
    [InlineData(PivotSlicerCache, "<i x=\"3\"", "<i")]
    [InlineData(PivotSlicerCache, "sourceName=\"REGION\"", "sourceName=\"Area\"")]
    [InlineData(PivotSlicerCache, "pivotCacheId=\"7\"", "pivotCacheId=\"8\"")]
    [InlineData(PivotCache, "pivotCacheId=\"7\"", "pivotCacheId=\"8\"")]
    [InlineData(PivotCache, "<pivotCacheDefinition ", "<somethingElse ")]
    public void A_slicer_whose_items_the_cache_does_not_hold_has_no_source(string part, string before, string after)
    {
        WorkbookModel workbook = Read(OfPivot, (part, text => text
                .Replace(before, after, StringComparison.Ordinal)
                .Replace(
                    "</pivotCacheDefinition>",
                    after.Contains("somethingElse", StringComparison.Ordinal) ? "</somethingElse>" : "</pivotCacheDefinition>",
                    StringComparison.Ordinal)))
            .Read.Workbook;

        workbook.Slicers["Region"].Source.ShouldBeNull();
        workbook.Timelines.Count.ShouldBe(3, "the timelines lose nothing by it");
    }

    [Fact]
    public void The_timelines_are_read_with_the_days_they_run_over()
    {
        IReadOnlyDictionary<string, Timeline> timelines = Read(OfPivot).Read.Workbook.Timelines;

        (DateOnly first, DateOnly end) = (new DateOnly(2025, 1, 1), new DateOnly(2028, 1, 1));
        var half = new TimelineSelection(new DateOnly(2026, 1, 1), new DateOnly(2026, 6, 30));
        timelines.Values.ShouldBe(
        [
            new Timeline(
                "Months", "Months", TimelineLevel.Months, TimelineLevel.Months, new DateOnly(2025, 11, 20), null, first, end, half),
            new Timeline(
                "Days",
                "Days",
                TimelineLevel.Days,
                TimelineLevel.Quarters,
                new DateOnly(2026, 6, 24),
                "TimeSlicerStyleDark2",
                first,
                end,
                half)
            {
                ShowHeader = false,
                ShowScrollBar = false,
            },
            new Timeline(
                "Years",
                "A caption that is too long",
                TimelineLevel.Years,
                TimelineLevel.Days,
                null,
                "TimeSlicerStyleLight6",
                first,
                end,
                half),
        ]);
    }

    /// <summary>What Excel leaves in the file when somebody takes the filter off: the old days, and the type "unknown".</summary>
    [Fact]
    public void A_timeline_without_a_filter_has_no_selection() =>
        Read(OfPivot, (TimelineCache, static text => text.Replace("dateBetween", "unknown", StringComparison.Ordinal)))
            .Read.Workbook.Timelines["Months"].Selection.ShouldBeNull();

    [Theory]
    [InlineData("<bounds startDate=\"2025-01-01T00:00:00\" endDate=\"2028-01-01T00:00:00\"/>", "")]
    [InlineData("<bounds startDate=\"2025-01-01T00:00:00\"", "<bounds startDate=\"2028-01-01T00:00:00\"")]
    [InlineData("<bounds startDate=\"2025-01-01T00:00:00\"", "<bounds startDate=\"2025-13-01T00:00:00\"")]
    [InlineData("name=\"Timeline_Day\"", "name=\"Another\"")]
    public void A_timeline_that_runs_over_no_days_is_not_in_the_workbook(string before, string after)
    {
        WorkbookModel workbook = Read(OfPivot, (TimelineCache, text => text.Replace(before, after, StringComparison.Ordinal)))
            .Read.Workbook;

        workbook.Timelines.ShouldBeEmpty();
        workbook.Slicers.Count.ShouldBe(1);
    }

    [Fact]
    public void A_level_that_is_none_is_months()
    {
        Timeline timeline = Read(OfPivot, (Timelines, static text => text
                .Replace("level=\"3\" selectionLevel=\"1\"", "level=\"4\" selectionLevel=\"-1\"", StringComparison.Ordinal)))
            .Read.Workbook.Timelines["Days"];

        (timeline.Level, timeline.SelectionLevel).ShouldBe((TimelineLevel.Months, TimelineLevel.Months));
    }

    /// <summary>A style of the workbook takes its frame and its heading from the table style of its name.</summary>
    [Fact]
    public void A_style_of_the_workbook_is_read_from_both_of_its_places()
    {
        SlicerStyles styles = Read(OfTable).Read.Styles.SlicerStyles;

        SlicerStyle board = styles.Slicers["board"];
        board.Whole!.Border!.Left.ShouldBe(new BorderEdge(BorderStyle.Medium, Rgba.FromRgb(0x7F, 0x60, 0x00)));
        board.Header!.Font!.SizePt.ShouldBe(12);
        board.Header.Border.ShouldBeNull();
        board.Selected!.Fill!.Background.ShouldBe(Rgba.FromRgb(0xFF, 0xD9, 0x66));
        board.SelectedNoData!.Fill!.Background.ShouldBe(Rgba.FromRgb(0xFF, 0xE6, 0x99));
        board.Unselected!.Fill!.Background.ShouldBe(Rgba.FromRgb(0xFF, 0xFF, 0xFF));
        board.UnselectedNoData!.Fill!.Background.ShouldBe(Rgba.FromRgb(0xF2, 0xF2, 0xF2));
    }

    /// <summary>
    /// Excel's own: fourteen for slicers and twelve for timelines, in the colours of the workbook's theme. The second
    /// accent of both workbooks is E97132.
    /// </summary>
    [Fact]
    public void The_styles_that_come_with_Excel_have_the_colours_of_the_theme()
    {
        SlicerStyles styles = Read(OfTable).Read.Styles.SlicerStyles;

        styles.DefaultSlicerStyle.ShouldBe("SlicerStyleLight1");
        styles.DefaultTimelineStyle.ShouldBe("TimeSlicerStyleLight1");
        styles.Slicers.Count.ShouldBe(15, "with the workbook's own");
        styles.Timelines.Count.ShouldBe(12);
        styles.Slicers["SlicerStyleDark2"].Selected!.Fill!.Background.ShouldBe(Rgba.FromRgb(0xE9, 0x71, 0x32));
        styles.Timelines["TimeSlicerStyleDark2"].Whole!.Border!.Top!.Color.ShouldBe(Rgba.FromRgb(0xE9, 0x71, 0x32));
    }

    /// <summary>Excel opens no workbook whose own style has the name of one of these. Such a one is read all the same.</summary>
    [Fact]
    public void A_style_of_the_workbook_goes_before_one_of_Excels()
    {
        SlicerStyles styles = Read(OfTable, (Styles, static text => text
                .Replace("name=\"Board\"", "name=\"SlicerStyleDark2\"", StringComparison.Ordinal)
                .Replace("defaultSlicerStyle=\"SlicerStyleLight1\"", "defaultSlicerStyle=\"SlicerStyleDark2\"", StringComparison.Ordinal)))
            .Read.Styles.SlicerStyles;

        styles.Slicers["SlicerStyleDark2"].Header!.Font!.SizePt.ShouldBe(12);
        styles.DefaultSlicerStyle.ShouldBe("SlicerStyleDark2");
    }

    [Fact]
    public void A_part_of_a_style_that_names_a_format_beyond_the_last_has_none_and_the_report_says_so()
    {
        (WorkbookIntake read, CompatibilityReport report) = Read(OfTable, (Styles, static text => text
            .Replace("type=\"selectedItemWithData\" dxfId=\"0\"", "type=\"selectedItemWithData\" dxfId=\"99\"", StringComparison.Ordinal)));

        read.Styles.SlicerStyles.Slicers["Board"].Selected.ShouldBeNull();
        report.Warnings.Single(static warning => warning.Code == ParseWarnings.DxfIndexOutOfRange).Message.ShouldContain("99");
    }

    /// <summary>A workbook without a slicer reads neither the styles nor the caches: most workbooks.</summary>
    [Fact]
    public void A_workbook_without_a_slicer_has_none_of_all_this()
    {
        WorkbookIntake read = Read("PARSE/tables").Read;

        read.Workbook.Slicers.ShouldBeEmpty();
        read.Workbook.Timelines.ShouldBeEmpty();
        read.Styles.SlicerStyles.Slicers.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("""<filters><filter val="a"/><filter val=" b "/></filters>""", TableFilterKind.Listed, "a| b ", false)]
    [InlineData("""<filters blank="1"/>""", TableFilterKind.Listed, "", true)]
    [InlineData("""<customFilters><customFilter operator="notEqual" val=" "/></customFilters>""", TableFilterKind.NotBlank, "", false)]
    [InlineData("""<customFilters><customFilter operator="notEqual" val="a"/></customFilters>""", TableFilterKind.Other, "", false)]
    [InlineData("""<customFilters><customFilter val=" "/></customFilters>""", TableFilterKind.Other, "", false)]
    [InlineData(
        """<customFilters><customFilter operator="notEqual" val=" "/><customFilter operator="lessThan" val="9"/></customFilters>""",
        TableFilterKind.Other,
        "",
        false)]
    [InlineData("""<top10 val="10"/>""", TableFilterKind.Other, "", false)]
    [InlineData("""<colorFilter dxfId="0"/>""", TableFilterKind.Other, "", false)]
    [InlineData("""<extLst><ext uri="u"/></extLst>""", TableFilterKind.Other, "", false)]
    public void The_filter_of_a_column_is_a_list_or_one_that_is_not_worked_out(
        string content, TableFilterKind kind, string values, bool blanks)
    {
        TableColumnFilter filter = Filters(content).ShouldHaveSingleItem();

        (filter.Column, filter.Kind, string.Join('|', filter.Values), filter.Blanks).ShouldBe((0, kind, values, blanks));
    }

    [Fact]
    public void A_column_whose_filter_button_is_hidden_filters_nothing() => Filters(string.Empty).ShouldBeEmpty();

    [Fact]
    public void A_list_of_dates_names_a_date_as_far_as_it_was_opened()
    {
        Filters(
                """<filters><dateGroupItem year="2025" dateTimeGrouping="year"/><dateGroupItem year="2026" month="3" dateTimeGrouping="month"/>"""
                + """<dateGroupItem year="2026" month="4" day="5" hour="6" minute="7" second="8" dateTimeGrouping="day"/></filters>""")
            .ShouldHaveSingleItem().Dates
            .ShouldBe([new TableDateFilter(2025), new TableDateFilter(2026, 3), new TableDateFilter(2026, 4, 5)]);

        // The years of another calendar are not those of the cells.
        Filters("""<filters calendarType="hijri"><dateGroupItem year="1447" dateTimeGrouping="year"/></filters>""")
            .ShouldHaveSingleItem().Kind.ShouldBe(TableFilterKind.Other);
    }

    private const string Hides =
        """<x:ext uri="{470722E0-AACD-4C17-9CDC-17EF765DBC7E}" xmlns:x="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:x15="http://schemas.microsoft.com/office/spreadsheetml/2010/11/main"><x15:slicerCacheHideItemsWithNoData/></x:ext>""";

    private static string? Text(CellValue value) => value is CellValue.Text text ? string.Concat(text.Value.Runs.Select(static run => run.Text)) : null;

    private static IReadOnlyList<TableColumnFilter> Filters(string content)
    {
        return Read(OfTable, (Table, Filtered)).Read.Workbook.Sheets[0].Tables.ShouldHaveSingleItem().Filters;

        string Filtered(string text)
        {
            int start = text.IndexOf("<filterColumn", StringComparison.Ordinal);
            int end = text.IndexOf("</autoFilter>", StringComparison.Ordinal);
            return text[..start] + "<filterColumn colId=\"0\">" + content + "</filterColumn>" + text[end..];
        }
    }

    /// <summary>Reads a fixture as a conversion does, with some of its parts changed. Each change has to change something.</summary>
    private static (WorkbookIntake Read, CompatibilityReport Report) Read(
        string fixture, params (string Part, Func<string, string> Edit)[] edits)
    {
        byte[] bytes = File.ReadAllBytes(RepoPaths.FixtureInput(fixture));
        using var stream = new MemoryStream();
        stream.Write(bytes);
        using (var package = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            foreach ((string part, Func<string, string> edit) in edits)
            {
                ZipArchiveEntry entry = package.GetEntry(part).ShouldNotBeNull(part);
                string text;
                using (var reader = new StreamReader(entry.Open(), Encoding.UTF8))
                {
                    text = reader.ReadToEnd();
                }

                string edited = edit(text);
                edited.ShouldNotBe(text, part);
                entry.Delete();
                using Stream into = package.CreateEntry(part).Open();
                into.Write(Encoding.UTF8.GetBytes(edited));
            }
        }

        stream.Position = 0;
        var report = new ReportBuilder(GuardedRun.Messages);
        using ResourceGovernor governor = GuardedRun.Governor();
        using var opened = GuardedPackage.Open(stream, governor);
        WorkbookIntake read = WorkbookIntakeReader.Read(opened, OpcPartGraph.Build(opened, governor, report), governor, report);
        return (read, report.Build(GuardedRun.Envelope(bytes, TerminalCondition.None)));
    }
}
