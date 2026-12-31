using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Ooxml;
using ModelValue = Rendlio.Model.CellValue;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §14.2: which buttons a slicer has, in which order, and which of them are selected and have data. What each
/// test expects is what Excel 16.0.20625 did with the same table on 31 December 2026.
/// </summary>
public sealed class SlicerItemsTests
{
    /// <summary>The lists that Excel sorted: each stands here in its order and is given in another one.</summary>
    [Theory]
    [InlineData("a~a b~a!b~a\"b~a#b~a$b~a%b~a&b~a(b~a*b~a,b~a.b~a/b~a:b~a;b~a?b~a@b~a[b~a\\b~a^b~a_b~a`b~a{b~a|b~a+b~a<b~a=b~a>b~a1~a10~a2~aa~ab~a'b~a-b~b")]
    [InlineData("!a~\"a~#a~$a~%a~&a~(a~*a~,a~.a~/a~:a~;a~?a~@a~[a~\\a~^a~_a~`a~{a~|a~+a~<a~=a~>a~0~10~1a~2~9~a~-a~A1~z")]
    [InlineData("ad~ae~aeon~æon~af~Aland~Åland~ca~ça~cote~coté~côte~côté~cz~da~đa~dz~ia~ıa~iz~lodz~łódź~lz~na~nandu~ñandu~nz~od~oeuvre~œuvre~of~Ore~öre~Oslo~Ost~Österreich~ostrich~resume~resumé~résume~résumé~rose~sra~ssa~ßa~sta~ta~þa~tz~zebra~Zurich~Zürich")]
    [InlineData("co op~coop~CO-OP~co-op x~COOPS~co-ops~its~it's~Its a~it's a~rock n roll~rocknroll~rock-n-roll~x y~xy~x-y~XY z~xyz~x-yz")]
    [InlineData("Alpha~é~omega~z~α~Β~γ~Ω~ангел~Ёж~ежик~Привет~яма")]
    [InlineData("Sunday~Monday~Tuesday~Friday~Abc~zz")]
    [InlineData("Sun~Mon~Tue~Fri~Sat")]
    [InlineData("January~April~may~July~September~November~December")]
    [InlineData("JAN~feb~MAR~APR~NOV~dec")]
    [InlineData("Apr 2025~Dec 2024~Feb 2025~Jan 2025~Mar 2025")]
    [InlineData("Q1~Q10~Q2~Q3~Q4")]
    public void Texts_stand_in_Excels_order(string expected)
    {
        string[] texts = expected.Split('~');

        // Any other order will do that is the same in each run: every second one, from the last to the first.
        string[] given = [.. texts.Where(static (_, at) => at % 2 == 1).Reverse(), .. texts.Where(static (_, at) => at % 2 == 0)];
        SlicerButtons read = Of([.. given.Select(static text => (ModelValue)Text(text))]);

        read.Buttons.Select(static button => button.Text).ShouldBe(texts);
        read.Doubts.ShouldBe(SlicerDoubts.None);
    }

    /// <summary>
    /// Names of the days beside names of the months, where Excel's order follows no rule that was found, two accents on
    /// one letter, and scripts that nobody asked about.
    /// </summary>
    [Theory]
    [InlineData("Nov", "Mon", "Jan")]
    [InlineData("January", "May", "Jan")]
    [InlineData("ore", "òre", "óre")]
    [InlineData("中文", "一", "Alpha")]
    [InlineData("יום", "אבא", "Alpha")]
    public void An_order_that_Excel_was_not_asked_about_is_doubted(params string[] texts) =>
        Of([.. texts.Select(static text => (ModelValue)Text(text))]).Doubts.ShouldBe(SlicerDoubts.Order);

    [Fact]
    public void Numbers_come_first_and_the_empty_cells_last()
    {
        ModelValue[] values =
        [
            ModelValue.Blank.Instance, new ModelValue.Error(CellError.NA), new ModelValue.Boolean(true), Text("x"), Number(10),
            new ModelValue.Boolean(false), Number(-2), Text(" "), Number(3), Text("10"),
        ];

        // The number 10 and the text 10 look the same and are one button.
        Of(values).Buttons.Select(static button => button.Text)
            .ShouldBe(["-2", "3", "10", "x", "FALSE", "TRUE", "#N/A", "(blank)"]);
        Of(values, source: Source with { Descending = true }).Buttons.Select(static button => button.Text)
            .ShouldBe(["#N/A", "TRUE", "FALSE", "x", "10", "3", "-2", "(blank)"], "all turned round but the empty cells");
    }

    [Fact]
    public void The_days_of_the_week_are_words_when_the_slicer_uses_no_lists() =>
        Of([Text("Sun"), Text("Mon"), Text("Fri")], source: Source with { CustomLists = false })
            .Buttons.Select(static button => button.Text).ShouldBe(["Fri", "Mon", "Sun"]);

    [Fact]
    public void Cells_that_show_the_same_are_one_button()
    {
        Of([Text("north"), Text(" North "), Text("NORTH"), Text("South")])
            .Buttons.Select(static button => button.Text).ShouldBe(["north", "South"], "in the spelling of the first");
        Of([Number(1.234), Number(1.2341), Number(1.24)], format: 2)
            .Buttons.Select(static button => button.Text).ShouldBe(["1.23", "1.24"]);
    }

    [Fact]
    public void Without_a_filter_every_button_is_selected_and_has_data_if_a_row_of_it_shows()
    {
        SlicerButtons read = Of([Text("a"), Text("b"), Text("b"), Text("c")], hidden: [1, 3]);

        Told(read).ShouldBe(["b selected", "c selected", "a selected without data"]);
    }

    /// <summary>
    /// The rows that the slicer's own column hides are not gone: their buttons are there to be selected. One that
    /// another column hides as well has no data.
    /// </summary>
    [Fact]
    public void With_a_filter_of_its_own_a_button_has_data_where_the_other_columns_leave_a_row()
    {
        ModelValue[] values = [Text("a"), Text("b"), Text("c"), ModelValue.Blank.Instance];
        ModelValue[] beside = [Text("x"), Text("x"), Text("y"), Text("x")];
        TableColumnFilter own = Listed(0, "A");

        Told(Of(values, beside, [own], hidden: [2, 3, 4])).ShouldBe(["a selected", "b", "c", "(blank)"]);
        Told(Of(values, beside, [own, Listed(1, "x")], hidden: [2, 3, 4]))
            .ShouldBe(["a selected", "b", "(blank)", "c without data"]);
        Told(Of(values, beside, [own with { Blanks = true }, Listed(1, "x")], hidden: [2, 3]))
            .ShouldBe(["a selected", "b", "(blank) selected", "c without data"]);
    }

    [Theory]
    [InlineData(SlicerNoData.Last, "b selected", "a selected without data")]
    [InlineData(SlicerNoData.InPlace, "a selected without data", "b selected")]
    [InlineData(SlicerNoData.NotShown, "a selected", "b selected")]
    [InlineData(SlicerNoData.Hidden, "b selected")]
    public void The_slicer_says_what_becomes_of_a_button_without_data(SlicerNoData noData, params string[] expected) =>
        Told(Of([Text("a"), Text("b")], hidden: [1], source: Source with { NoData = noData })).ShouldBe(expected);

    /// <summary>A filter that is no list selects nothing on its slicer. That of another column leaves a doubt.</summary>
    [Fact]
    public void A_filter_that_is_not_worked_out_is_not_guessed()
    {
        ModelValue[] values = [Text("a"), Text("b")];
        ModelValue[] beside = [Number(1), Number(2)];
        TableColumnFilter other = new(1, TableFilterKind.Other, [], [], Blanks: false);

        Told(Of(values, beside, [other with { Column = 0 }], hidden: [2])).ShouldBe(["a", "b"]);
        Told(Of(values, beside, [new TableColumnFilter(0, TableFilterKind.NotBlank, [], [], Blanks: false)]))
            .ShouldBe(["a selected", "b selected"]);

        SlicerButtons doubted = Of(values, beside, [Listed(0, "a"), other], hidden: [2]);
        Told(doubted).ShouldBe(["a selected", "b without data"]);
        doubted.Doubts.ShouldBe(SlicerDoubts.Data);
    }

    [Fact]
    public void A_list_of_dates_selects_the_days_of_its_months()
    {
        // 31 January 2026, 1 February, and a moment before the end of February, which its text calls 1 March.
        ModelValue[] values = [Number(46_053), Number(46_054), Number(46_081.999_999_99), Number(46_054.25)];
        var february = new TableColumnFilter(0, TableFilterKind.Listed, [], [new TableDateFilter(2026, 2)], Blanks: false);

        Told(Of(values, format: 22, filters: [february]))
            .ShouldBe(["1/31/2026 0:00", "2/1/2026 0:00 selected", "2/1/2026 6:00 selected", "3/1/2026 0:00"]);
    }

    [Fact]
    public void A_table_or_a_column_that_is_not_there_gives_no_buttons()
    {
        Of([Text("a")], source: Source with { TableId = 2 }).Doubts.ShouldBe(SlicerDoubts.Missing);
        Of([Text("a")], source: Source with { ColumnId = 9 }).Doubts.ShouldBe(SlicerDoubts.Missing);
        Items([Text("a")]).Of(null).Doubts.ShouldBe(SlicerDoubts.Missing);
    }

    /// <summary>
    /// The items of a pivot table stand in the file in their order, selected and with data as they are, whatever it says
    /// of the ones without data. Where those have no button, Excel prints as many from the top as have some.
    /// </summary>
    [Fact]
    public void The_buttons_of_a_pivot_table_are_the_ones_of_its_file()
    {
        var source = new PivotSlicerSource(
            [
                new PivotSlicerItem(Text("z"), "Called otherwise", Selected: false, HasData: false),
                new PivotSlicerItem(Number(0.5), null, Selected: true, HasData: true),
                new PivotSlicerItem(ModelValue.Blank.Instance, null, Selected: true, HasData: true),
                new PivotSlicerItem(Text("a"), null, Selected: false, HasData: true),
            ],
            NumberFormatId: 9,
            SlicerNoData.InPlace);

        foreach (SlicerNoData noData in (ReadOnlySpan<SlicerNoData>)[SlicerNoData.InPlace, SlicerNoData.Last, SlicerNoData.NotShown])
        {
            Told(Items([]).Of(source with { NoData = noData }))
                .ShouldBe(["Called otherwise without data", "50% selected", "(blank) selected", "a"], noData.ToString());
        }

        Told(Items([]).Of(source with { NoData = SlicerNoData.Hidden }))
            .ShouldBe(["Called otherwise without data", "50% selected", "(blank) selected"]);
    }

    /// <summary>
    /// A date of a pivot cache is a date in a field without a number format too, where a number is a number. In any other
    /// format it is the number that it is.
    /// </summary>
    [Theory]
    [InlineData(0.0, 0, "12:00:00 AM")]
    [InlineData(0.25, 0, "6:00:00 AM")]
    [InlineData(1.0, 0, "1/1/1900")]
    [InlineData(1.25, 0, "1/1/1900 6:00")]
    [InlineData(45_662.0, 0, "1/5/2025")]
    [InlineData(45_662.4309, 0, "1/5/2025 10:20")]
    [InlineData(45_662.0, 172, "1/5/2025")]
    [InlineData(45_662.0, 2, "45662.00")]
    [InlineData(45_662.0, 0, "45662", false)]
    public void A_date_shows_as_a_date_where_the_field_has_no_format(double serial, int format, string expected, bool date = true) =>
        Items([]).Of(new PivotSlicerSource(
                [new PivotSlicerItem(Number(serial), null, Selected: true, HasData: true) { IsDate = date }], format, SlicerNoData.Last))
            .Buttons.ShouldHaveSingleItem().Text.ShouldBe(expected);

    [Fact]
    public void A_number_that_its_format_shows_nothing_of_has_a_button_without_a_text() =>
        Items([]).Of(new PivotSlicerSource(
                [new PivotSlicerItem(Number(-1.0), null, Selected: true, HasData: true)], NumberFormatId: 14, SlicerNoData.Last))
            .Buttons.ShouldHaveSingleItem().Text.ShouldBeEmpty();

    /// <summary>A small file can name its longest table in a great many slicers, each with a filter for every column.</summary>
    [Fact]
    public void The_slicers_of_a_workbook_look_at_so_many_rows_and_have_so_many_items_and_no_more()
    {
        TableColumnFilter[] filters = [.. Enumerable.Range(1, 20).Select(static column => Listed(column, "x"))];

        Items([Text("a")], filters: filters, rows: 1_048_575).Of(Source).Doubts.ShouldBe(SlicerDoubts.TooManyRows);

        SlicerItems few = Items([Text("a"), Text("b"), Text("c")], maxItems: 3);
        few.Of(Source).Buttons.Count.ShouldBe(3);
        few.Of(Source).Buttons.Count.ShouldBe(3, "the same column again costs nothing");
        SlicerButtons second = few.Of(Source with { ColumnId = 11 });
        (second.Buttons.Count, second.Doubts).ShouldBe((0, SlicerDoubts.TooManyRows));

        // Two long texts cost what six short ones do.
        ModelValue[] texts = [Text(new string('a', 64)), Text(new string('b', 64))];
        Items(texts, maxItems: 6).Of(Source).Buttons.Count.ShouldBe(2);
        Items(texts, maxItems: 5).Of(Source).Doubts.ShouldBe(SlicerDoubts.TooManyRows);
    }

    /// <summary>
    /// A run that was called off, or whose time is up, stops in the middle of a table or of a long list: every thousandth
    /// row asks. A column that several slicers show is gone through once.
    /// </summary>
    [Fact]
    public void A_run_that_was_called_off_stops_among_the_rows()
    {
        using var cancelled = new CancellationTokenSource();
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, cancelled.Token);
        cancelled.Cancel();

        SlicerItems almost = Items([Text("a")], rows: 999, governor: governor);
        almost.Of(Source).Buttons.Count.ShouldBe(2, "a, and the empty cells");
        almost.Of(Source with { }).Buttons.Count.ShouldBe(2);
        Should.Throw<OperationCanceledException>(() => almost.Of(Source with { ColumnId = 11 }));

        Should.Throw<OperationCanceledException>(() => Items([Text("a")], rows: 1_000, governor: governor).Of(Source));
        Items([], governor: governor).Of(Pivot(999)).Buttons.Count.ShouldBe(999);
        Should.Throw<OperationCanceledException>(() => Items([], governor: governor).Of(Pivot(1_000)));

        static PivotSlicerSource Pivot(int items) => new(
            [.. Enumerable.Range(0, items).Select(static at => new PivotSlicerItem(Number(at), null, Selected: true, HasData: true))],
            NumberFormatId: 0,
            SlicerNoData.Last);
    }

    /// <summary>A cell holds up to 32,767 characters, and no slicer shows more than the first few.</summary>
    [Fact]
    public void The_place_of_a_text_is_decided_by_its_beginning()
    {
        string beginning = new('a', 1_023);

        Of([Text(beginning + "B"), Text(beginning + "a")]).Buttons.Select(static button => button.Text[^1]).ShouldBe(['a', 'B'], "a word");
        Of([Text(beginning + "aB"), Text(beginning + "aa")]).Buttons.Select(static button => button.Text[^1]).ShouldBe(['B', 'a'], "a number");
    }

    private static readonly TableSlicerSource Source = new(1, 10, Descending: false, CustomLists: true, SlicerNoData.Last);

    private static ModelValue.Text Text(string text) => new(RichText.Plain(text));

    private static ModelValue.Number Number(double value) => new(value);

    private static TableColumnFilter Listed(int column, params string[] values) =>
        new(column, TableFilterKind.Listed, values, [], Blanks: false);

    private static List<string> Told(SlicerButtons buttons) => [.. buttons.Buttons.Select(static button =>
        button.Text + (button.Selected ? " selected" : string.Empty) + (button.HasData ? string.Empty : " without data"))];

    private static SlicerButtons Of(
        ModelValue[] values,
        ModelValue[]? beside = null,
        TableColumnFilter[]? filters = null,
        int[]? hidden = null,
        TableSlicerSource? source = null,
        int format = 0) =>
        Items(values, beside, filters, hidden, format: format).Of(source ?? Source);

    /// <summary>A table of two columns with a heading, whose rows hold the values; its columns have the ids 10 and 11.</summary>
    private static SlicerItems Items(
        ModelValue[] values,
        ModelValue[]? beside = null,
        TableColumnFilter[]? filters = null,
        int[]? hidden = null,
        int? rows = null,
        int format = 0,
        int maxItems = SlicerItems.MaxItems,
        ResourceGovernor? governor = null)
    {
        StyleTable styles = new(
            [CellFormat.Default, CellFormat.Default with { NumberFormatId = format }],
            namedFormats: [CellFormat.Default],
            namedStyles: [new NamedCellStyle("Normal", StyleXfId: 0, BuiltInId: StyleTable.NormalBuiltInId)],
            numberFormats: new Dictionary<int, string> { [172] = "General" },
            [FontRecord.Default],
            [Fill.None],
            [BorderRecord.None],
            differentialFormats: [],
            tableStyleCount: 0,
            IndexedPalette.Default);

        // The heading stands in the third row and the table begins in the second column.
        List<Row> sheetRows = [Of(3, false, Text("Heading"), Text("Beside"))];
        for (int at = 0; at < values.Length; at++)
        {
            sheetRows.Add(Of(4 + at, hidden?.Contains(at + 1) == true, values[at], beside?[at]));
        }

        Sheet sheet = TestSheets.Of(sheetRows) with
        {
            Tables =
            [
                new SheetTable(
                    "T",
                    new CellRange(new CellRef(3, 2), new CellRef(3 + (rows ?? Math.Max(1, values.Length)), 3)),
                    HeaderRow: true,
                    TotalRow: false,
                    Style: null)
                {
                    Id = 1,
                    ColumnIds = [10, 11],
                    Filters = filters ?? [],
                },
            ],
        };
        var workbook = new WorkbookModel(DateSystem.Date1900, [sheet], [], DocProps: null, WorkbookDetections.None);
        return new SlicerItems(workbook, styles, CultureSpec.EnUs, regional: null, governor, maxItems);

        static Row Of(int row, bool hide, ModelValue value, ModelValue? second) => TestSheets.PlainRow(
            row,
            new Cell(new CellRef(row, 2), value, XfIndex: 1, Formula: null),
            new Cell(new CellRef(row, 3), second ?? ModelValue.Blank.Instance, XfIndex: 0, Formula: null)) with
        {
            Hidden = hide,
        };
    }
}
