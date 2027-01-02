using Rendlio.Model;
using Rendlio.Report;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §3.2's rule alone — which rows Excel fits, which columns take part and how their lines come
/// together — over fonts and texts whose heights the test states.
/// </summary>
/// <remarks>
/// The measurement itself is <see cref="RowAutoMetricsFixtureTests"/>' and <see cref="PrintedGridFixtureTests"/>',
/// both against heights Excel gave. Here a font is a number of pixels: font 0 is 20 high, font 1 is 34 and
/// font 2 is 26 with a deep descent, so a row's height says which of them it was made for.
/// </remarks>
public sealed class RowAutoHeightTests
{
    private const int SmallXf = 0;
    private const int LargeXf = 1;
    private const int DeepXf = 2;
    private const int LargeAtTheTopXf = 3;
    private const int WrappedXf = 4;
    private const int LargeUprightLinesXf = 5;
    private const int LargeSlantedLinesXf = 6;
    private const int LargeSlantedCheckBoxXf = 7;

    private static readonly ExcelLine[] Lines = [new(20, 4), new(34, 7), new(26, 12)];

    private static readonly StyleTable Table = Styles(
        [
            Xf(),
            Xf(fontId: 1),
            Xf(fontId: 2),
            Xf(fontId: 1) with { Alignment = CellAlignment.Default with { Vertical = VerticalAlignment.Top } },
            Xf() with { Alignment = CellAlignment.Default with { WrapText = true } },
            Xf(fontId: 1) with { Alignment = CellAlignment.Default with { WrapText = true, TextRotation = 90 } },
            Xf(fontId: 1) with { Alignment = CellAlignment.Default with { WrapText = true, TextRotation = 45 } },
            Xf(fontId: 1) with { Alignment = CellAlignment.Default with { WrapText = true, TextRotation = 45 }, CheckBox = true },
        ],
        fonts: [FontRecord.Default, FontRecord.Default, FontRecord.Default]);

    [Fact]
    public void A_row_is_one_line_of_its_highest_font_and_an_empty_cell_counts()
    {
        Height(Row(1, Number("A1", 1))).ShouldBe(20);
        Height(Row(1, Number("A1", 1), Blank("B1", LargeXf))).ShouldBe(34);
    }

    [Fact]
    public void Text_on_the_bottom_shares_a_baseline_and_text_at_the_top_does_not()
    {
        // 34 - 7 above the line and 12 below it: neither cell alone is that high.
        Height(Row(1, Blank("A1", LargeXf), Blank("B1", DeepXf))).ShouldBe(27 + 12);
        Height(Row(1, Blank("A1", LargeAtTheTopXf), Blank("B1", DeepXf))).ShouldBe(34);
    }

    [Fact]
    public void A_column_counts_in_its_own_format_wherever_the_row_states_no_cell()
    {
        ColumnSpan[] large = [StyledColumns(2, 3, LargeXf)];

        Height(Row(1, Number("A1", 1)), large).ShouldBe(34, "column C has no cell and B's is not all of the span");
        Height(Row(1, Number("A1", 1), Blank("B1", SmallXf)), large).ShouldBe(34);
        Height(Row(1, Blank("B1", SmallXf), Blank("C1", SmallXf)), large).ShouldBe(20, "both cells say otherwise");
        Height(null, large).ShouldBe(34, "a row the file does not list has the columns' formats alone");
    }

    [Fact]
    public void A_row_format_takes_the_place_of_the_columns()
    {
        ColumnSpan[] large = [StyledColumns(1, 3, LargeXf)];

        Height(Row(1) with { StyleXf = DeepXf, CustomFormat = true }, large).ShouldBe(26);
        Height(Row(1) with { StyleXf = DeepXf }, large).ShouldBe(34, "without @customFormat the row states nothing");
    }

    [Fact]
    public void Columns_formatted_over_the_whole_sheet_leave_nothing_of_the_default_font()
    {
        ColumnSpan[] all = [StyledColumns(1, CellRef.MaxColumn, SmallXf)];
        StyleTable largeDefault = Styles(
            [Xf(fontId: 1), Xf()], fonts: [FontRecord.Default, FontRecord.Default, FontRecord.Default]);

        Height(Row(1), [StyledColumns(1, CellRef.MaxColumn, 1)], largeDefault).ShouldBe(20);
        Height(Row(1), [StyledColumns(1, CellRef.MaxColumn - 1, 1)], largeDefault).ShouldBe(34);
        Height(Row(1), all).ShouldBe(20);
    }

    [Fact]
    public void Text_asks_for_what_it_was_measured_at_and_a_merged_cell_for_one_line()
    {
        Sheet sheet = Of([Row(1, TestSheets.Text("A1", "x", WrappedXf))]);
        var cells = new Measured(new AutoHeightCell(60, 4, OnBaseline: true));

        Fit(sheet, cells).ShouldBe(60);
        Fit(sheet with { Merges = [Range("A1", "B1")] }, cells).ShouldBe(20);
    }

    /// <summary>
    /// Excel fits the rows that its window shows before it calculates, and not again afterwards: a calculated text counts there
    /// as what the file held for it, and its font counts all the same.
    /// </summary>
    [Fact]
    public void A_calculated_text_counts_as_what_the_file_held_for_it()
    {
        Cell saved = TestSheets.Text("A1", "x", WrappedXf);
        Cell calculated = saved with { SavedValue = CellValue.Blank.Instance };
        var cells = new Measured(new AutoHeightCell(60, 4, OnBaseline: true));

        Fit(Of([Row(1, saved)]), cells).ShouldBe(60);
        Fit(Of([Row(1, calculated)]), cells).ShouldBe(20);
        Fit(Of([Row(1, calculated with { XfIndex = LargeXf })]), cells).ShouldBe(34);

        Cell shorter = Number("A1", 1, WrappedXf) with { SavedValue = saved.Value };
        Fit(Of([Row(1, shorter)]), cells).ShouldBe(60, "a long text of last year");
    }

    /// <summary>The rows below the window are fitted afterwards, to the text there is now. 66 rows of 20 pixels are in it.</summary>
    [Fact]
    public void A_calculated_text_below_the_window_counts_as_itself()
    {
        Cell calculated = TestSheets.Text("A1", "x", WrappedXf) with { SavedValue = CellValue.Blank.Instance };
        var cells = new Measured(new AutoHeightCell(60, 4, OnBaseline: true));
        int[] places = [1, 66, 67, 90];
        Sheet sheet = Of([.. places.Select(place => Row(place, calculated with { Ref = new CellRef(place, 1) }))]);

        Heights(sheet, places).ShouldBe([20, 20, 60, 60]);
        Heights(sheet with { Window = SheetWindow.Unspecified with { TopRow1 = 2 } }, places).ShouldBe([20, 20, 20, 60]);

        // A fixed height takes its own room, 933 pixels, and each calculated text that of what the file held for it.
        int[] rows = [.. Enumerable.Range(2, 40)];
        Row fixedOne = Row(1, calculated) with { HeightPt = 400.0, CustomHeight = true };
        Sheet high = Of([fixedOne, .. rows.Select(place => Row(place, calculated with { Ref = new CellRef(place, 1) }))]);
        Heights(high, [20, 21, 22, 23]).ShouldBe([20, 20, 60, 60]);

        int[] Heights(Sheet of, int[] asked) =>
        [
            .. Pass(of, cells)
                .Grow(Grid([.. asked.Select(static place => new RowMetric(place, 99.0, Hidden: false, AutoGrown: false))]), Range("A1", "C90"))
                .Rows.Select(static row => (int)Math.Round(row.HeightPt / PrintedGrid.PrinterPixelPt)),
        ];
    }

    /// <summary>
    /// What is turned and wraps counts in the window as high as its row is laid out for it, and a row that keeps its stored
    /// height for such a number counts with that. 404 pixels are left under the fixed row.
    /// </summary>
    [Theory]
    [InlineData(false, 6, 11)]
    [InlineData(true, 4, 13)]
    public void A_row_of_turned_lines_counts_in_the_window_as_high_as_it_becomes(bool isNumber, int lastTurned, int lastInWindow)
    {
        Cell calculated = TestSheets.Text("A1", "x", WrappedXf) with { SavedValue = CellValue.Blank.Instance };

        // As the real measurement does it: a turned text stands on no baseline, so the line of its own font adds nothing to it.
        var cells = new Measured(new AutoHeightCell(60, 0, OnBaseline: false)) { NumbersLackRoom = true };
        Row fixedOne = Row(1) with { HeightPt = 400.0, CustomHeight = true };
        Sheet sheet = Of(
        [
            fixedOne,
            .. Enumerable.Range(2, lastTurned - 1).Select(place => isNumber
                ? Row(place, Number("A1", 1, LargeSlantedLinesXf) with { Ref = new CellRef(place, 1) }) with { HeightPt = 30.0 }
                : Row(place, TestSheets.Text("A1", "slanted", LargeSlantedLinesXf) with { Ref = new CellRef(place, 1) })),
            .. Enumerable.Range(lastTurned + 1, 30).Select(place => Row(place, calculated with { Ref = new CellRef(place, 1) })),
        ]);

        int[] asked = [2, lastInWindow, lastInWindow + 1];
        Pass(sheet, cells)
            .Grow(Grid([.. asked.Select(static place => new RowMetric(place, 99.0, Hidden: false, AutoGrown: false))]), Range("A1", "C90"))
            .Rows.Select(static row => Px(row.HeightPt)).ShouldBe([isNumber ? StoredPx : 60, 20, 60]);
    }

    /// <summary>
    /// The window is one of the display, whatever the same row has on paper. Under the fixed row stand eleven rows of 34 pixels,
    /// and of the twelfth there are 30: more than a line of the workbook's font, which has 20 there and 40 on paper.
    /// </summary>
    [Fact]
    public void The_window_counts_the_pixels_of_the_display()
    {
        Cell calculated = TestSheets.Text("A1", "x", WrappedXf) with { SavedValue = CellValue.Blank.Instance };
        Sheet sheet = Of(
            [
                Row(1) with { HeightPt = 400.0, CustomHeight = true },
                .. Enumerable.Range(2, 89).Select(place => Row(place, calculated with { Ref = new CellRef(place, 1) })),
            ],
            columns: [StyledColumns(3, 3, LargeXf)]);
        var twice = new PrintedGrid(DisplayDigitPx: 10, PrintedDigitPx: 20, DisplayLinePx: 20, PrintedLinePx: 40);

        new RowAutoHeight(sheet, Table, new Measured(new AutoHeightCell(60, 4, OnBaseline: true)), ErrorDisplay.Displayed, twice, LayoutReport.Builder())
            .Grow(Grid([.. Enumerable.Range(13, 2).Select(static place => new RowMetric(place, 99.0, Hidden: false, AutoGrown: false))]), Range("A1", "C90"))
            .Rows.Select(static row => Px(row.HeightPt)).ShouldBe([2 * 34, 2 * 63]);
    }

    /// <summary>A column in a larger font makes the rows higher that state no height, so that the window ends sooner.</summary>
    [Fact]
    public void A_column_in_a_larger_font_shortens_the_window()
    {
        Cell calculated = TestSheets.Text("A1", "x", WrappedXf) with { SavedValue = CellValue.Blank.Instance };
        var cells = new Measured(new AutoHeightCell(60, 4, OnBaseline: true));
        Sheet sheet = Of(
            [.. Enumerable.Range(1, 90).Select(place => Row(place, calculated with { Ref = new CellRef(place, 1) }))],
            columns: [StyledColumns(3, 3, LargeXf)]);

        // Of 34 pixels 39 rows are in it, where 66 of 20 would be.
        Pass(sheet, cells)
            .Grow(Grid([.. Enumerable.Range(39, 2).Select(static place => new RowMetric(place, 99.0, Hidden: false, AutoGrown: false))]), Range("A1", "C90"))
            .Rows.Select(static row => (int)Math.Round(row.HeightPt / PrintedGrid.PrinterPixelPt)).ShouldBe([34, 63], "56 pixels above the baseline and 7 of the larger font below");
    }

    /// <summary>
    /// The window shows rows that are not printed as well. They are measured beside the report: a font that only they have is on
    /// no page.
    /// </summary>
    [Fact]
    public void What_only_the_window_shows_is_measured_unreported()
    {
        Cell calculated = TestSheets.Text("A1", "x", WrappedXf) with { SavedValue = TestSheets.Text("A1", "longer").Value };
        var cells = new Measured(new AutoHeightCell(60, 4, OnBaseline: true)) { Apart = new Measured(new AutoHeightCell(60, 4, OnBaseline: true)) };
        Sheet sheet = Of([.. Enumerable.Range(1, 3).Select(place => Row(place, calculated with { Ref = new CellRef(place, 1) }))]);

        Pass(sheet, cells).Grow(Grid([new RowMetric(3, 99.0, Hidden: false, AutoGrown: false)]), Range("A3", "C3"));

        cells.Asked.ShouldBe([Ref("A3")]);
        cells.Apart.Asked.ShouldBe([Ref("A1"), Ref("A2"), Ref("A3")]);
    }

    [Fact]
    public void A_cell_that_asks_for_nothing_leaves_its_row_as_it_is_whatever_its_font()
    {
        Sheet sheet = Of([Row(1, TestSheets.Text("A1", "x", LargeSlantedLinesXf))]);

        Fit(sheet, new Measured(AutoHeightCell.Nothing)).ShouldBe(20);
        Fit(sheet, new Measured(new AutoHeightCell(5, 0, OnBaseline: false))).ShouldBe(34, "the line of its font");
    }

    [Fact]
    public void Text_that_can_be_no_more_than_a_line_of_its_font_is_not_measured()
    {
        // Laying a cell out is what costs time, and most cells of most workbooks are one plain line.
        var cells = new Measured(new AutoHeightCell(60, 4, OnBaseline: true));

        Fit(Of([Row(1, TestSheets.Text("A1", "x"), Number("B1", 1))]), cells).ShouldBe(20);
        cells.Asked.ShouldBeEmpty();
    }

    [Fact]
    public void What_wraps_at_a_slant_asks_not_even_for_a_line_of_its_font()
    {
        Height(Row(1, Number("A1", 1), Number("B1", 2, LargeUprightLinesXf))).ShouldBe(34);
        Fit(Of([Row(1, Number("A1", 1), Number("B1", 2, LargeSlantedLinesXf))]), new Measured(AutoHeightCell.Nothing)).ShouldBe(20);
    }

    /// <summary>FS-03 §8.11: no angle and no wrapping changes a check box. Any other value of that format is turned as ever.</summary>
    [Fact]
    public void A_check_box_asks_for_a_line_of_its_font_also_at_a_slant_where_it_wraps()
    {
        Row row = Row(1, Number("A1", 1), Number("B1", 1, LargeSlantedCheckBoxXf) with { Value = new CellValue.Boolean(true) });

        Height(row).ShouldBe(34);
        Height(row with { HeightPt = 30.0 }).ShouldBe(34, "the stored height counts for what is turned only");
        Height(Row(1, Number("A1", 1), Number("B1", 2, LargeSlantedCheckBoxXf))).ShouldBe(20);
    }

    [Fact]
    public void A_value_at_a_slant_that_has_no_room_leaves_its_row_as_high_as_it_is_stored()
    {
        Row row = Row(1, Number("A1", 1), Number("B1", 2, LargeSlantedLinesXf)) with { HeightPt = 30.0 };

        Height(row).ShouldBe(StoredPx);
        Height(row with { HeightPt = 6.0 }).ShouldBe(20, "but not lower than the rest of the row asks for");
        Height(row with { ThickEdges = 2 }).ShouldBe(StoredPx, "the stored height has the thick lines in it");
        Fit(Of([row]), new Measured(new AutoHeightCell(60, 0, OnBaseline: false))).ShouldBe(60, "one that has room asks for its own height");
        Height(Row(1, Number("A1", 1), Number("B1", 2)) with { HeightPt = 30.0 }).ShouldBe(20, "without such a value the row is fitted");
    }

    /// <summary>No Excel writes more than 409.5 points, and a page is never as high as such a number.</summary>
    [Theory]
    [InlineData(1000.0)]
    [InlineData(1e10)]
    [InlineData(1.7e308)]
    public void A_height_that_no_row_can_have_leaves_the_row_of_such_a_value_as_high_as_a_row_can_be(double storedPt)
    {
        Height(Row(1, Number("A1", 1), Number("B1", 2, LargeSlantedLinesXf)) with { HeightPt = storedPt })
            .ShouldBe(955, "409.5 points on this display, as 30 are 70 pixels");
    }

    [Fact]
    public void Thick_lines_above_and_below_a_row_take_a_pixel_each()
    {
        Height(Row(1, Number("A1", 1)) with { ThickEdges = 2 }).ShouldBe(22);
    }

    [Fact]
    public void A_row_is_never_higher_than_Excels_highest()
    {
        Fit(Of([Row(1, TestSheets.Text("A1", "x", WrappedXf))]), new Measured(new AutoHeightCell(5000, 4, true))).ShouldBe(956);
    }

    [Fact]
    public void A_stored_height_is_kept_only_where_customHeight_says_so()
    {
        // Measured: Excel fits a row anew on open, larger or smaller, whatever `ht` it was stored with.
        Row stored = Row(1, Number("A1", 1)) with { HeightPt = 60.0 };

        Height(stored).ShouldBe(20);
        IsFitted(stored with { CustomHeight = true }).ShouldBeFalse();
        IsFitted(Row(1, Number("A1", 1)) with { CustomHeight = true }).ShouldBeTrue("it states no height to keep");
    }

    [Fact]
    public void A_sheet_that_fixes_its_default_height_fixes_it_for_the_rows_that_state_none()
    {
        SheetFormat custom = SheetFormat.Unspecified with { DefaultRowHeightPt = 30.0, CustomHeight = true };
        Row plain = Row(1, Number("A1", 1));

        IsFitted(null, custom).ShouldBeFalse();
        IsFitted(plain, custom).ShouldBeFalse();

        // One row that states a height, and Excel fits the listed ones again; those the file does not
        // list keep the default.
        Row other = Row(2, Number("A2", 1)) with { HeightPt = 40.0 };
        Grow(Of([plain, other], format: custom), Fonts).Rows.Select(static row => row.AutoGrown).ShouldBe([true, true, false]);
    }

    [Fact]
    public void A_hidden_row_stays_hidden()
    {
        Sheet sheet = Of([Row(1, Number("A1", 1)) with { Hidden = true }]);
        SheetGrid grid = Grid([new RowMetric(1, 0.0, Hidden: true, AutoGrown: false)]);

        Pass(sheet, Fonts).Grow(grid, Range("A1", "C1")).ShouldBeSameAs(grid);
    }

    [Fact]
    public void Two_areas_over_one_row_answer_with_one_height_measured_once()
    {
        // `_xlnm.Print_Area` may name several ranges, each paginated over a grid of its own, and a row has
        // one height: D1 decides it for the area it is not in, too.
        Sheet sheet = Of([Row(1, TestSheets.Text("D1", "x", WrappedXf))]);
        var cells = new Measured(new AutoHeightCell(60, 4, OnBaseline: true));
        RowAutoHeight pass = Pass(sheet, cells);

        double left = pass.Grow(Grid(), Range("A1", "B1")).Rows[0].HeightPt;
        double right = pass.Grow(Grid(), Range("C1", "D1")).Rows[0].HeightPt;

        left.ShouldBe(Printed.FittedRowHeightPt(60));
        right.ShouldBe(left);
        cells.Asked.ShouldBe([Ref("D1")]);
    }

    [Fact]
    public void Each_listed_row_that_changes_is_recorded_once_at_its_own_range()
    {
        ReportBuilder report = LayoutReport.Builder();
        Sheet sheet = Of([Row(1, Number("A1", 1)), Row(2, Blank("A2", LargeXf))]);
        double small = Printed.FittedRowHeightPt(20);

        Pass(sheet, Fonts, report: report).Grow(
            Grid([.. Enumerable.Range(1, 3).Select(row => new RowMetric(row, small, Hidden: false, AutoGrown: false))]),
            Range("A1", "B3"));

        FeatureEntry entry = LayoutReport.Seal(report).Feature(Features.F_LAY_RowAuto, FeatureStatus.Rendered)!;
        entry.Count.ShouldBe(1);
        entry.Locations.ShouldHaveSingleItem().ShouldBe(ReportLocation.ForCell("Sheet1", "A2:B2"));
    }

    [Fact]
    public void A_row_that_is_only_measured_is_as_high_and_is_not_recorded()
    {
        ReportBuilder report = LayoutReport.Builder();
        Sheet sheet = Of([Row(1, Blank("A1", LargeXf))]);
        SheetGrid grid = Grid([new RowMetric(1, Printed.FittedRowHeightPt(20), Hidden: false, AutoGrown: false)]);

        double measured = Pass(sheet, Fonts, report: report).Grow(grid, Range("A1", "A1"), records: false).Rows[0].HeightPt;

        measured.ShouldBe(Pass(sheet, Fonts).Grow(grid, Range("A1", "A1")).Rows[0].HeightPt);
        LayoutReport.Seal(report).Feature(Features.F_LAY_RowAuto, FeatureStatus.Rendered).ShouldBeNull();
    }

    [Fact]
    public void A_caller_that_measures_nothing_changes_nothing()
    {
        SheetGrid grid = Grid();

        Pass(Of([Row(1, TestSheets.Text("A1", "x"))]), NoAutoHeightCells.Instance).Grow(grid, Range("A1", "A1")).ShouldBeSameAs(grid);
        Should.Throw<ArgumentNullException>(() => NoAutoHeightCells.Instance.Of(null!));
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        Sheet sheet = Of();
        ReportBuilder report = LayoutReport.Builder();

        Should.Throw<ArgumentNullException>(() => new RowAutoHeight(null!, Table, Fonts, ErrorDisplay.Displayed, Printed, report));
        Should.Throw<ArgumentNullException>(() => new RowAutoHeight(sheet, null!, Fonts, ErrorDisplay.Displayed, Printed, report));
        Should.Throw<ArgumentNullException>(() => new RowAutoHeight(sheet, Table, null!, ErrorDisplay.Displayed, Printed, report));
        Should.Throw<ArgumentNullException>(() => new RowAutoHeight(sheet, Table, Fonts, ErrorDisplay.Displayed, null!, report));
        Should.Throw<ArgumentNullException>(() => new RowAutoHeight(sheet, Table, Fonts, ErrorDisplay.Displayed, Printed, null!));
        Should.Throw<ArgumentNullException>(() => Pass(sheet, Fonts).Grow(null!, Range("A1", "A1")));
    }

    /// <summary>A display and a printer with one pixel size, so that a height in points says its pixels.</summary>
    private static PrintedGrid Printed { get; } = new(DisplayDigitPx: 10, PrintedDigitPx: 10, DisplayLinePx: 20, PrintedLinePx: 20);

    /// <summary>The three fonts, and no text that needs more than a line.</summary>
    private static Measured Fonts => new(null);

    /// <summary>A stored height of 30 pt on this display.</summary>
    private const int StoredPx = 70;

    private static int Px(double heightPt) => (int)Math.Round(heightPt / PrintedGrid.PrinterPixelPt);

    /// <summary>The height in pixels the pass gives row 1.</summary>
    private static int Height(Row? row, IReadOnlyList<ColumnSpan>? columns = null, StyleTable? styles = null) =>
        Fit(Of(row is null ? [] : [row], columns: columns), Fonts, styles);

    private static int Fit(Sheet sheet, IAutoHeightCells cells, StyleTable? styles = null) =>
        (int)Math.Round(Pass(sheet, cells, styles).Grow(Grid(), Range("A1", "C1")).Rows[0].HeightPt / PrintedGrid.PrinterPixelPt);

    private static bool IsFitted(Row? row, SheetFormat? format = null) =>
        Grow(Of(row is null ? [] : [row], format: format), Fonts).Rows[0].AutoGrown;

    /// <summary>Three rows at a height no font here has, so that every row the pass fits shows it.</summary>
    private static SheetGrid Grow(Sheet sheet, IAutoHeightCells cells) => Pass(sheet, cells).Grow(
        Grid([.. Enumerable.Range(1, 3).Select(static row => new RowMetric(row, 99.0, Hidden: false, AutoGrown: false))]),
        Range("A1", "C3"));

    private static RowAutoHeight Pass(Sheet sheet, IAutoHeightCells cells, StyleTable? styles = null, ReportBuilder? report = null) =>
        new(sheet, styles ?? Table, cells, ErrorDisplay.Displayed, Printed, report ?? LayoutReport.Builder());

    private static SheetGrid Grid(IReadOnlyList<RowMetric>? rows = null) => new(
        [.. Enumerable.Range(1, 3).Select(static column => new ColMetric(column, 48.0, Hidden: false))],
        rows ?? [new RowMetric(1, 99.0, Hidden: false, AutoGrown: false)],
        DefaultColWidthPt: 48.0,
        DefaultRowHeightPt: 99.0,
        MdwPx: 10);

    private static Row Row(int index1, params Cell[] cells) => PlainRow(index1, cells);

    /// <summary>A measurement the test states, and a record of the cells the pass asked about.</summary>
    private sealed class Measured(AutoHeightCell? text) : IAutoHeightCells
    {
        internal List<CellRef> Asked { get; } = [];

        /// <summary>The height each of them was asked in.</summary>
        internal List<double> RoomsPt { get; } = [];

        /// <summary>What is asked where nothing may be reported, or <see langword="null"/> for this one.</summary>
        internal Measured? Apart { get; init; }

        /// <summary>Whether a number finds no room at its slant, so that it asks for nothing.</summary>
        internal bool NumbersLackRoom { get; init; }

        public IAutoHeightCells Unreported => Apart ?? this;

        public ExcelLine? Line(int fontId, ReportLocation? drawnAt) => Lines[fontId];

        public AutoHeightCell? Of(CellSite site)
        {
            ArgumentNullException.ThrowIfNull(site);
            Asked.Add(site.Cell.Ref);
            RoomsPt.Add(site.HeightPt);
            return NumbersLackRoom && site.Cell.Value is CellValue.Number ? null : text;
        }
    }
}
