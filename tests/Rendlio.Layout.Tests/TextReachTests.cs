using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
using static Rendlio.Layout.Tests.TestSheets;
using CellValue = Rendlio.Model.CellValue;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §4.2 (f): the last column a text touches, and so the last one that is printed. Every answer is Excel's, read off
/// its own pages: thirty digits of Calibri 11 in columns of the default width, a little more than three of them.
/// </summary>
public sealed class TextReachTests
{
    private const string Long = "012345678901234567890123456789";
    private const string Maintenance = "Annual maintenance schedule of the stations and of the lines between them";

    [Theory]
    [InlineData("A1", HorizontalAlignment.General, 0, 4)]
    [InlineData("A1", HorizontalAlignment.Left, 0, 4)]
    [InlineData("C1", HorizontalAlignment.Right, 0, 3)]
    [InlineData("E1", HorizontalAlignment.Right, 0, 5)]
    [InlineData("C1", HorizontalAlignment.Center, 0, 5)]
    [InlineData("A1", HorizontalAlignment.Center, 0, 3)]
    [InlineData("A1", HorizontalAlignment.Fill, 0, 1)]
    [InlineData("A1", HorizontalAlignment.Justify, 0, 1)]
    [InlineData("A1", HorizontalAlignment.Distributed, 0, 1)]

    // Turned upwards it runs as far as the box round it, turned downwards it ends at its cell.
    [InlineData("A1", HorizontalAlignment.General, 45, 3)]
    [InlineData("A1", HorizontalAlignment.Center, 60, 2)]
    [InlineData("A1", HorizontalAlignment.General, 90, 1)]
    [InlineData("A1", HorizontalAlignment.General, 180, 1)]
    [InlineData("A1", HorizontalAlignment.General, 120, 1)]
    [InlineData("C1", HorizontalAlignment.General, 135, 3)]
    [InlineData("A1", HorizontalAlignment.General, CellAlignment.StackedRotation, 1)]
    public void A_text_reaches_as_far_as_Excel_prints_columns_for_it(string cell, HorizontalAlignment horizontal, int rotation, int column) =>
        LastColumn(Of([PlainRow(1, TestSheets.Text(cell, Long))]), CellAlignment.Default with { Horizontal = horizontal, TextRotation = rotation })
            .ShouldBe(column);

    [Theory]

    // In a row that is fixed lower than the text is high, the text ends where the row does (Excel 16.0.20625).
    [InlineData(30, 15.0, false)]
    [InlineData(30, 30.0, true)]
    [InlineData(45, 15.0, false)]
    [InlineData(45, 30.0, false)]
    [InlineData(45, 60.0, true)]
    [InlineData(60, 30.0, false)]
    [InlineData(60, 60.0, false)]
    [InlineData(60, 90.0, true)]
    public void A_turned_text_reaches_no_further_than_its_row_is_high(int rotation, double rowHeightPt, bool leavesItsColumn) =>
        (LastColumn(
            Of([RowOfHeight(1, rowHeightPt, TestSheets.Text("A1", Long))]),
            CellAlignment.Default with { TextRotation = rotation }) > 1).ShouldBe(leavesItsColumn);

    [Theory]

    // The heights just below and above the ones where Excel (16.0.20625) prints one column more, for 90 digits.
    [InlineData("A1", HorizontalAlignment.General, 45, 42, 1)]
    [InlineData("A1", HorizontalAlignment.General, 45, 43.5, 2)]
    [InlineData("A1", HorizontalAlignment.General, 45, 93, 2)]
    [InlineData("A1", HorizontalAlignment.General, 45, 96, 3)]
    [InlineData("A1", HorizontalAlignment.General, 60, 69, 1)]
    [InlineData("A1", HorizontalAlignment.General, 60, 72, 2)]
    [InlineData("A1", HorizontalAlignment.Left, 135, 36, 1)]
    [InlineData("A1", HorizontalAlignment.Left, 135, 48, 2)]
    [InlineData("A1", HorizontalAlignment.Left, 135, 96, 3)]
    [InlineData("C1", HorizontalAlignment.Center, 45, 42, 3)]
    [InlineData("C1", HorizontalAlignment.Center, 45, 48, 4)]
    [InlineData("C1", HorizontalAlignment.Center, 45, 96, 4)]
    public void A_turned_text_reaches_as_far_as_its_row_lets_it(
        string cell, HorizontalAlignment horizontal, int rotation, double rowHeightPt, int column) =>
        LastColumn(
            Of([RowOfHeight(1, rowHeightPt, TestSheets.Text(cell, Long + Long + Long))]),
            CellAlignment.Default with { Horizontal = horizontal, TextRotation = rotation }).ShouldBe(column);

    [Theory]

    // A column of half a character, narrower than one line of the text is high.
    [InlineData(90, 1)]
    [InlineData(135, 1)]
    [InlineData(179, 1)]
    [InlineData(180, 1)]
    public void A_text_that_states_no_alignment_ends_at_its_cell_turned_straight_up_or_downwards(int rotation, int column) =>
        LastColumn(
            Of([RowOfHeight(1, 120, TestSheets.Text("A1", "Heading"))], columns: [ColumnsOfWidth(1, 12, 0.5)]),
            CellAlignment.Default with { TextRotation = rotation }).ShouldBe(column);

    [Fact]
    public void A_text_on_one_line_is_counted_up_to_1024_characters_and_a_turned_one_whole()
    {
        string long1 = string.Concat(Enumerable.Repeat("0123456789", 300));

        LastColumn(Of([PlainRow(1, TestSheets.Text("A1", long1))]), CellAlignment.Default)
            .ShouldBe(LastColumn(Of([PlainRow(1, TestSheets.Text("A1", long1[..1024]))]), CellAlignment.Default));

        // Turned by one degree: a fitted row holds all of it, 3,000 digits of 5.64 pt over columns of 52.08 pt.
        LastColumn(Of([PlainRow(1, TestSheets.Text("A1", long1))]), CellAlignment.Default with { TextRotation = 1 }).ShouldBe(325);
    }

    [Fact]
    public void A_row_that_keeps_the_default_height_of_the_sheet_ends_a_turned_text_too()
    {
        Sheet sheet = Of([PlainRow(1, TestSheets.Text("A1", Long))]);

        LastColumn(sheet with { Format = SheetFormat.Unspecified with { CustomHeight = true, DefaultRowHeightPt = 20 } }, CellAlignment.Default with { TextRotation = 45 })
            .ShouldBe(1);
        LastColumn(sheet with { Format = SheetFormat.Unspecified with { DefaultRowHeightPt = 20 } }, CellAlignment.Default with { TextRotation = 45 })
            .ShouldBe(3, "without customHeight Excel fits the row");
    }

    [Theory]

    // A column is 434 printer pixels and a digit 47. A left-aligned text begins a quarter of a digit, 12 pixels, in.
    [InlineData("123456789", HorizontalAlignment.Left, 0, 2)]
    [InlineData("12345678", HorizontalAlignment.Left, 0, 1)]
    [InlineData("12345678", HorizontalAlignment.Left, 1, 2)]
    [InlineData("12345678", HorizontalAlignment.General, 0, 1)]
    [InlineData("12345678", HorizontalAlignment.General, 1, 2)]

    // Centred, the same 9 digits stay in: (434 + 423 + 11) / 2 is the edge itself.
    [InlineData("123456789", HorizontalAlignment.Center, 0, 1)]
    [InlineData("1234567890", HorizontalAlignment.Center, 0, 2)]
    public void The_edge_is_counted_in_printer_pixels(string text, HorizontalAlignment horizontal, int indent, int column) =>
        LastColumn(Of([PlainRow(1, TestSheets.Text("A1", text))]), CellAlignment.Default with { Horizontal = horizontal, Indent = indent }).ShouldBe(column);

    [Theory]

    // Arial 10 in columns two characters wide, as Excel (16.0.20625) prints them at the scale the sheet states: the
    // letters, the columns and the quarter of a digit are whole pixels of the smaller size.
    [InlineData("A1", 'm', 33, HorizontalAlignment.Left, 0, 0, 100, 26)]
    [InlineData("A1", 'm', 33, HorizontalAlignment.Left, 0, 0, 60, 24)]
    [InlineData("A1", 'm', 33, HorizontalAlignment.Left, 0, 0, 45, 27)]
    [InlineData("A1", 'm', 33, HorizontalAlignment.Left, 0, 0, 25, 23)]
    [InlineData("A1", 'y', 50, HorizontalAlignment.Left, 0, 0, 100, 21)]
    [InlineData("A1", 'y', 50, HorizontalAlignment.Left, 0, 0, 25, 24)]
    [InlineData("AD1", 'm', 60, HorizontalAlignment.Center, 0, 0, 60, 51)]
    [InlineData("AD1", 'm', 60, HorizontalAlignment.Center, 0, 0, 45, 54)]
    [InlineData("AD1", 'm', 60, HorizontalAlignment.Center, 0, 0, 25, 50)]
    [InlineData("A1", 'y', 90, HorizontalAlignment.General, 0, 30, 60, 36)]
    [InlineData("A1", 'm', 60, HorizontalAlignment.General, 0, 30, 25, 36)]
    [InlineData("A1", 'm', 60, HorizontalAlignment.General, 0, 60, 60, 22)]

    // An indent stays as wide as at 100 %.
    [InlineData("A1", 'y', 50, HorizontalAlignment.Left, 3, 0, 100, 23)]
    [InlineData("A1", 'y', 50, HorizontalAlignment.Left, 3, 0, 25, 31)]
    [InlineData("A1", 'm', 33, HorizontalAlignment.Left, 12, 0, 45, 45)]
    [InlineData("A1", 'm', 33, HorizontalAlignment.Left, 12, 0, 25, 54)]
    [InlineData("A1", 'm', 33, HorizontalAlignment.Left, 5, 0, 200, 27)]
    [InlineData("A1", 'y', 60, HorizontalAlignment.Left, 12, 30, 45, 43)]
    public void On_a_scaled_page_the_edge_is_counted_at_the_printed_size(
        string cell, char letter, int count, HorizontalAlignment horizontal, int indent, int rotation, int scale, int column) =>
        LastColumn(
            Narrow(RowOfHeight(1, 409.0, TestSheets.Text(cell, new string(letter, count))), PageSetupRun.EmptyPageSetup with { Scale = scale }),
            CellAlignment.Default with { Horizontal = horizontal, Indent = indent, TextRotation = rotation },
            Arial).ShouldBe(column);

    [Fact]
    public void On_a_sheet_fitted_to_pages_the_edge_is_counted_at_full_size()
    {
        // OPEN-67: the scale is searched for after the columns are counted, and what the file states beside it is not read.
        Sheet sheet = Narrow(PlainRow(1, TestSheets.Text("A1", new string('m', 33))), PageSetupRun.EmptyPageSetup with { Scale = 25 });

        LastColumn(sheet with { Print = sheet.Print! with { FitToPage = true } }, CellAlignment.Default, Arial).ShouldBe(26);
    }

    [Fact]
    public void A_wrapped_a_shrunk_and_a_merged_text_and_a_number_stay_in_their_cell()
    {
        Sheet sheet = Of([PlainRow(1, TestSheets.Text("A1", Long))]);

        LastColumn(sheet, CellAlignment.Default with { WrapText = true }).ShouldBe(1);
        LastColumn(sheet, CellAlignment.Default with { ShrinkToFit = true }).ShouldBe(1);
        LastColumn(sheet with { Merges = [Range("A1", "B1")] }, CellAlignment.Default).ShouldBe(1);
        LastColumn(Of([PlainRow(1, Number("A1", 123456789012.0))]), CellAlignment.Default).ShouldBe(1);
    }

    [Fact]
    public void A_repeated_text_reaches_as_far_as_its_copies_and_no_smaller_letters_and_no_lines_change_that()
    {
        // Two copies fill the five columns; a smaller text would go in more often and end elsewhere.
        CellAlignment repeated = CellAlignment.Default with { Horizontal = HorizontalAlignment.Fill };
        const string Fifteen = "012345678901234";

        int column = LastColumn(Run(Fifteen), repeated);

        column.ShouldBe(5);
        LastColumn(Run(Fifteen), repeated with { ShrinkToFit = true }).ShouldBe(column);
        LastColumn(Run(Fifteen), repeated with { WrapText = true }).ShouldBe(column);

        // A line feed takes the room of a letter and does not move the next copy. So the same copies end in the same place
        // with one, and where they only just fit, one copy less is there.
        string[] texts = ["0123456789012", "0123456\n789012", "0123456789012345678901", "01234567890\n12345678901"];
        texts.Select(text => LastColumn(Run(text), repeated)).ShouldBe([5, 5, 5, 3]);

        // The copies of so short a text end far before the run does, because the line feed is more than half of what counts.
        LastColumn(Run("i\ni"), repeated).ShouldBe(3);

        static Sheet Run(string text) => Of([PlainRow(1, TestSheets.Text("A1", text), Blank("B1", 0), Blank("C1", 0), Blank("D1", 0), Blank("E1", 0))]);
    }

    /// <summary>Numbers are repeated too, and Excel prints the columns they are repeated over.</summary>
    /// <param name="value">What stands in A1.</param>
    /// <param name="code">Its format.</param>
    /// <param name="last">The last column of the run that Excel prints.</param>
    [Theory]
    [InlineData(12.5, null, 5)]
    [InlineData(-123456789012.0, null, 5)] // Shortened to its column first.
    [InlineData(123456789012.0, "0.00", 1)] // Hashes, and these stand there once.
    public void A_repeated_number_reaches_as_far_as_its_copies(double value, string? code, int last)
    {
        Sheet sheet = Of([PlainRow(1, Number("A1", value), Blank("B1", 0), Blank("C1", 0), Blank("D1", 0), Blank("E1", 0))]);

        LastColumn(sheet, CellAlignment.Default with { Horizontal = HorizontalAlignment.Fill }, code: code).ShouldBe(last);
    }

    [Theory]

    // Calibri 11 that wraps, in B2 of columns one and a half characters wide: the last column Excel (16.0.20625) prints.
    [InlineData(30, HorizontalAlignment.General, 60.0, 0, 100, 26)]
    [InlineData(45, HorizontalAlignment.General, 60.0, 0, 100, 21)]
    [InlineData(60, HorizontalAlignment.General, 60.0, 0, 100, 19)]
    [InlineData(135, HorizontalAlignment.General, 60.0, 0, 100, 2)]
    [InlineData(45, HorizontalAlignment.General, 100.0, 0, 100, 18)]
    [InlineData(45, HorizontalAlignment.General, 60.0, 0, 60, 21)]
    [InlineData(45, HorizontalAlignment.Left, 60.0, 3, 100, 24)]
    [InlineData(45, HorizontalAlignment.Justify, 60.0, 0, 100, 21)]
    [InlineData(45, HorizontalAlignment.Center, 60.0, 0, 100, 12)]
    [InlineData(45, HorizontalAlignment.Right, 60.0, 0, 100, 2)]
    [InlineData(135, HorizontalAlignment.Left, 60.0, 0, 100, 21)]
    [InlineData(150, HorizontalAlignment.Left, 60.0, 0, 100, 19)]
    public void The_lines_of_a_slanted_text_count_side_by_side(
        int rotation, HorizontalAlignment horizontal, double heightPt, int indent, int scale, int column) =>
        LastColumn(
            Thin(Maintenance, heightPt, scale),
            CellAlignment.Default with { TextRotation = rotation, WrapText = true, Horizontal = horizontal, Indent = indent }).ShouldBe(column);

    [Theory]
    [InlineData(Maintenance, true, 22)]
    [InlineData("alpha beta gamma", true, 10)]
    [InlineData("alpha beta gamma", false, 11)]
    public void A_text_that_leans_with_its_borders_reaches_further(string text, bool wraps, int column)
    {
        LastColumn(Thin(text, 60.0, scale: 100), CellAlignment.Default with { TextRotation = 45, WrapText = wraps }, border: Box).ShouldBe(column);
    }

    /// <summary>
    /// The last heading of a list, in C1, beside one at 45 degrees that makes its row higher: the last column that Excel
    /// prints goes by that height, whatever the file stores for the row.
    /// </summary>
    /// <remarks>Measured 2027-01-01, build 16.0.20625, in columns of two characters.</remarks>
    /// <param name="rotation">The angle.</param>
    /// <param name="vertical">Where it stands in its row.</param>
    /// <param name="wraps">Whether it wraps.</param>
    /// <param name="boxed">Whether it has borders, and so leans with them.</param>
    /// <param name="column">The last column that is printed.</param>
    [Theory]
    [InlineData(30, VerticalAlignment.Bottom, true, false, 14)]
    [InlineData(30, VerticalAlignment.Center, false, true, 16)]
    [InlineData(30, VerticalAlignment.Top, false, true, 16)]
    [InlineData(30, VerticalAlignment.Top, true, true, 16)]
    [InlineData(45, VerticalAlignment.Bottom, true, false, 7)]
    [InlineData(45, VerticalAlignment.Bottom, false, true, 12)]
    [InlineData(45, VerticalAlignment.Top, false, true, 13)]
    [InlineData(45, VerticalAlignment.Bottom, true, true, 8)]
    [InlineData(45, VerticalAlignment.Center, true, true, 9)]
    [InlineData(45, VerticalAlignment.Top, true, true, 10)]
    [InlineData(70, VerticalAlignment.Top, true, false, 4)]
    [InlineData(70, VerticalAlignment.Center, false, true, 6)]
    [InlineData(70, VerticalAlignment.Top, false, true, 6)]
    [InlineData(70, VerticalAlignment.Top, true, true, 5)]
    public void A_last_heading_at_a_slant_counts_by_the_height_its_row_is_fitted_to(
        int rotation, VerticalAlignment vertical, bool wraps, bool boxed, int column)
    {
        CellAlignment slanted = CellAlignment.Default with { TextRotation = rotation, Vertical = vertical, WrapText = wraps };
        foreach (double? storedPt in new double?[] { null, 20.0, 110.0 })
        {
            Row row = PlainRow(
                1,
                TestSheets.Text("B1", "Name of the person in charge", BesideXf),
                TestSheets.Text("C1", "Remarks of the foreman about the work")) with
            {
                HeightPt = storedPt,
            };
            Sheet sheet = Of([row], columns: [Columns(1, 3, 9.0), Columns(4, 120, 2.0)]);

            LastColumn(sheet, slanted, border: boxed ? Box : null).ShouldBe(column, $"stored: {storedPt}");
        }
    }

    /// <summary>An italic line leaves room for its last letter: in a row at the limit there is one line more, a column further.</summary>
    [Fact]
    public void Of_an_italic_text_there_are_more_lines()
    {
        LastItalic(36.0).ShouldBe(5);
        LastItalic(37.0).ShouldBe(5);
        LastItalic(38.0).ShouldBe(4);

        static int LastItalic(double heightPt) => LastColumn(
            Of([RowOfHeight(1, heightPt, TestSheets.Text("A1", new string('x', 60)))]),
            CellAlignment.Default with { TextRotation = 45, WrapText = true },
            FontRecord.Default with { Italic = true });
    }

    [Fact]
    public void Of_a_slanted_text_that_wraps_no_more_than_255_lines_count()
    {
        // Each letter has a line to itself.
        CellAlignment slanted = CellAlignment.Default with { TextRotation = 45, WrapText = true };
        int column = LastColumn(Of([RowOfHeight(1, 15.0, TestSheets.Text("A1", new string('x', 255)))]), slanted);

        LastColumn(Of([RowOfHeight(1, 15.0, TestSheets.Text("A1", new string('x', 1_200)))]), slanted).ShouldBe(column);
        LastColumn(Of([RowOfHeight(1, 15.0, TestSheets.Text("A1", new string('x', 250)))]), slanted).ShouldBeLessThan(column);
    }

    [Fact]
    public void A_slanted_text_that_wraps_counts_by_the_height_its_row_has_without_it()
    {
        // Such a text makes no row higher: alone in one that nobody set, it has the default height, or the one the file stores.
        CellAlignment slanted = CellAlignment.Default with { TextRotation = 45, WrapText = true };
        Row row = PlainRow(1, TestSheets.Text("A1", Maintenance));

        LastColumn(Of([row]), slanted).ShouldBe(LastColumn(Of([RowOfHeight(1, 15.0, [.. row.Cells])]), slanted));
        LastColumn(Of([row with { HeightPt = 60.0 }]), slanted).ShouldBe(LastColumn(Of([RowOfHeight(1, 60.0, [.. row.Cells])]), slanted));
    }

    [Theory]
    [InlineData("@", true)]
    [InlineData("_-* #,##0.00_-;\\-* #,##0.00_-;_-* \"-\"??_-;_-@_-", false)]
    public void A_text_that_prints_as_hashes_ends_in_its_column(string code, bool leavesItsColumn)
    {
        // Excel 16.0.20625: 300 characters under the accounting format fill their column with # and print no page more.
        Sheet sheet = Of([PlainRow(1, TestSheets.Text("A1", string.Concat(Enumerable.Repeat(Long, 10))))]);

        (LastColumn(sheet, CellAlignment.Default, code) > 1).ShouldBe(leavesItsColumn);
    }

    [Theory]
    [InlineData("@", 0, true)]
    [InlineData("*.@", 0, true)]
    [InlineData("@*.", 1, true)]
    [InlineData("@*.", 0, false)]
    public void A_text_with_a_fill_behind_it_ends_in_its_column_unless_it_is_indented(string code, int indent, bool leavesItsColumn)
    {
        // It is hashed there when it is too long (FS-02 §17 rule 1).
        Sheet sheet = Of([PlainRow(1, TestSheets.Text("A1", Long))]);

        (LastColumn(sheet, CellAlignment.Default with { Horizontal = HorizontalAlignment.Left, Indent = indent }, code) > 1).ShouldBe(leavesItsColumn);
    }

    [Fact]
    public void A_text_runs_over_hidden_columns_and_stops_before_a_merged_range()
    {
        Sheet sheet = Of([PlainRow(1, TestSheets.Text("A1", Long))]);

        LastColumn(sheet with { Columns = [HiddenColumns(2, 2)] }, CellAlignment.Default).ShouldBe(5);
        LastColumn(sheet with { Merges = [Range("C1", "D1")] }, CellAlignment.Default).ShouldBe(2);
        LastColumn(sheet with { Columns = [HiddenColumns(3, CellRef.MaxColumn)] }, CellAlignment.Default)
            .ShouldBe(2, "behind B nothing is shown any more");
    }

    [Fact]
    public void A_text_centred_over_two_columns_reaches_from_their_middle()
    {
        CellAlignment over = CellAlignment.Default with { Horizontal = HorizontalAlignment.CenterContinuous };

        LastColumn(Of([PlainRow(1, TestSheets.Text("A1", Long), Blank("B1", 0))]), over).ShouldBe(3);
    }

    [Fact]
    public void A_text_centred_over_columns_passes_over_a_hidden_one()
    {
        // The hidden column need not have the alignment. Excel prints as many columns as without it (measured 2027-01-02).
        CellAlignment over = CellAlignment.Default with { Horizontal = HorizontalAlignment.CenterContinuous };

        LastColumn(Of([PlainRow(1, TestSheets.Text("A1", Long), Blank("B1", 0), Blank("C1", 0))]), over).ShouldBe(4);
        LastColumn(
            Of([PlainRow(1, TestSheets.Text("A1", Long), Blank("B1", BesideXf), Blank("C1", 0), Blank("D1", 0))]) with { Columns = [HiddenColumns(2, 2)] },
            over).ShouldBe(5);
    }

    [Fact]
    public void Two_hundred_texts_cost_no_more_beside_columns_that_are_hidden_up_to_the_last()
    {
        Sheet sheet = Of([PlainRow(1, TestSheets.Text("A1", Long))]);
        Sheet hidden = sheet with { Columns = [HiddenColumns(2, CellRef.MaxColumn - 1)] };

        // One look at a column takes 32 bytes, and 200 times all of them a hundred million.
        long before = GC.GetAllocatedBytesForCurrentThread();
        LastColumn(sheet, CellAlignment.Default, texts: 200).ShouldBe(4);
        long beside = GC.GetAllocatedBytesForCurrentThread();
        LastColumn(hidden, CellAlignment.Default, texts: 200).ShouldBe(CellRef.MaxColumn);
        long over = GC.GetAllocatedBytesForCurrentThread();

        (over - beside - (beside - before)).ShouldBeLessThan(20_000_000L);
    }

    /// <summary>The format of a cell at 45 degrees on one line, beside the text that is asked for.</summary>
    private const int BesideXf = 1;

    private static BorderRecord Box
    {
        get
        {
            BorderEdge line = new(BorderStyle.Thin, null);
            return BorderRecord.None with { Left = line, Right = line, Top = line, Bottom = line };
        }
    }

    private static ColumnSpan Columns(int from, int to, double width) => new(from, to, width, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0);

    private static FontRecord Arial => FontRecord.Default with { Name = "Arial", SizePt = 10.0 };

    private static Sheet Narrow(Row row, PageSetup setup) =>
        Of([row], columns: [new ColumnSpan(1, 120, 2.0, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0)]) with
        {
            Print = PageSetupRun.Print(setup),
        };

    private static Sheet Thin(string text, double heightPt, int scale) =>
        Of(
            [RowOfHeight(2, heightPt, TestSheets.Text("B2", text))],
            columns: [new ColumnSpan(1, 120, 1.5, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0)]) with
        {
            Print = PageSetupRun.Print(PageSetupRun.EmptyPageSetup with { Scale = scale }),
        };

    private static int LastColumn(Sheet sheet, CellAlignment alignment, FontRecord font) => LastColumn(sheet, alignment, null, 1, font);

    private static int LastColumn(Sheet sheet, CellAlignment alignment, string? code = null, int texts = 1, FontRecord? font = null, BorderRecord? border = null)
    {
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var stage = TextStage.Create(report);
        var inputs = new LayoutInputs(
            Styles(
                [
                    Xf(borderId: border is null ? 0 : 1) with { Alignment = alignment, NumberFormatId = code is null ? 0 : 200 },
                    Xf() with { Alignment = CellAlignment.Default with { TextRotation = 45 } },
                ],
                fonts: [font ?? FontRecord.Default],
                borders: [BorderRecord.None, border ?? BorderRecord.None],
                numberFormats: code is null ? null : new Dictionary<int, string> { [200] = code }),
            LayoutEngineRun.NormalFace,
            LayoutEngineRun.NormalSizePt,
            stage.Fonts,
            stage.Shaper,
            ResourceLimits.Defaults,
            CfReferenceDate.DeterministicReferenceDate,
            LayoutEngineRun.EngineVersion,
            new string('0', 64));
        Row row = sheet.Rows.ShouldHaveSingleItem();

        // The rows are fitted as the engine fits them.
        using var cells = new AutoHeightCells(inputs, LayoutEngineRun.Options.Culture, DateSystem.Date1900, report);
        var heights = new RowAutoHeight(
            sheet, inputs.Styles, cells, ErrorDisplay.Displayed, PrintedGrid.For(LayoutEngineRun.NormalFace, LayoutEngineRun.NormalSizePt), report);
        SheetGrid grid = SheetGridBuilder.Build(sheet, Range("A1", "A1"), LayoutEngineRun.NormalFace, LayoutEngineRun.NormalSizePt, report);

        var reach = new TextReach(inputs, LayoutEngineRun.Options.Culture, DateSystem.Date1900, report);
        Cell last = row.Cells.Last(static cell => cell.Value is not CellValue.Blank);
        return Enumerable.Range(0, texts).Select(_ => reach.LastColumn(sheet, row, last, listed => heights.HeightPt(listed, grid))).Distinct().ShouldHaveSingleItem();
    }
}
