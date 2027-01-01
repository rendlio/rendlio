using System.Globalization;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §4 — "What gets printed", rule by rule, on sheets small enough that each one states a
/// single fact.
/// </summary>
/// <remarks>
/// <para>
/// The two committed fixtures (<c>LAY/used-range-trim</c>, <c>LAY/print-area-multi</c>) are the
/// end-to-end statements and have their own files. These are the paired A/Bs underneath them: for
/// every carve-out §4.2 states, a sheet that must NOT be significant beside the same sheet with the
/// same styling moved somewhere the rule does count. A one-sided assertion cannot tell a carve-out
/// that works from a predicate that never fires.
/// </para>
/// <para>
/// Nothing here re-states the FS's numbers in a helper: the expected rectangles are written as A1
/// references at the assertion, because that is how a reader checks them against §4.2.
/// </para>
/// </remarks>
public sealed class PrintRegionsTests
{
    /// <summary>The <c>cellXfs</c> index that paints a solid fill, and nothing else.</summary>
    private const int FillXf = 1;

    /// <summary>The index that draws one of §4.2(b)'s four edges, and nothing else.</summary>
    private const int BorderXf = 2;

    /// <summary>The index that draws a diagonal and none of the four.</summary>
    private const int DiagonalXf = 3;

    /// <summary>The index whose only non-default property is its font.</summary>
    private const int FontOnlyXf = 4;

    /// <summary>The index whose only non-default property is its number format.</summary>
    private const int NumberFormatOnlyXf = 5;

    /// <summary>The index whose only non-default property is that it is centred across columns.</summary>
    private const int AcrossXf = 6;

    private static readonly Fill Yellow =
        new Fill.Pattern(PatternType.Solid, Rgba.FromRgb(0xFF, 0xF2, 0xCC), Rgba.White);

    private static readonly BorderRecord BottomEdge = new(
        Left: BorderEdge.None,
        Right: BorderEdge.None,
        Top: BorderEdge.None,
        Bottom: new BorderEdge(BorderStyle.Thin, Rgba.Black),
        Diagonal: BorderEdge.None,
        DiagonalUp: false,
        DiagonalDown: false);

    private static readonly BorderRecord DiagonalOnly = new(
        Left: BorderEdge.None,
        Right: BorderEdge.None,
        Top: BorderEdge.None,
        Bottom: BorderEdge.None,
        Diagonal: new BorderEdge(BorderStyle.Thin, Rgba.Black),
        DiagonalUp: false,
        DiagonalDown: true);

    /// <summary>A face that differs from the default one, so <see cref="FontOnlyXf"/> really is styled.</summary>
    private static readonly FontRecord Bold = FontRecord.Default with { Name = "Calibri", SizePt = 11, Bold = true };

    /// <summary>
    /// The table every test here resolves against: <c>xf</c> 0 paints nothing, 1 a fill, 2 one of
    /// the four edges, 3 a diagonal alone, 4 a font alone, 5 a number format alone, 6 centred across columns.
    /// </summary>
    private static StyleTable Table { get; } = Styles(
        [
            Xf(), Xf(fillId: 1), Xf(borderId: 1), Xf(borderId: 2), Xf(fontId: 1), Xf(numberFormatId: 4),
            Xf() with { Alignment = CellAlignment.Default with { Horizontal = HorizontalAlignment.CenterContinuous } },
        ],
        [Fill.None, Yellow],
        [BorderRecord.None, BottomEdge, DiagonalOnly],
        [FontRecord.Default, Bold]);

    [Fact]
    public void A_cell_with_a_value_is_significant_and_an_empty_text_is_one()
    {
        // §4.2(a). The four kinds a `c` element can arrive as. A text without characters counts too: it is what a
        // formula that answers "" leaves in the file, and Excel prints as far as it (measured).
        Box(Of([PlainRow(2, Number("B2", 0))])).ShouldBe(Range("A1", "B2"));
        Box(Of([PlainRow(2, TestSheets.Text("B2", "x"))])).ShouldBe(Range("A1", "B2"));
        Box(Of([PlainRow(2, TestSheets.Text("B2", "   "))])).ShouldBe(Range("A1", "B2"), "whitespace-only counts");
        Box(Of([PlainRow(2, TestSheets.Text("B2", string.Empty))])).ShouldBe(Range("A1", "B2"), "text with no characters");
        Box(Of([PlainRow(2, Blank("B2", style: null))])).ShouldBeNull("an empty c element");

        Cell formula = new(Ref("B2"), CellValue.Blank.Instance, XfIndex: null, new CellFormula(FormulaKind.Normal, HasCachedValue: false, Text: null));
        Box(Of([PlainRow(2, formula)])).ShouldBe(Range("A1", "B2"), "a formula without a stored result");
    }

    [Fact]
    public void Rich_text_is_non_empty_when_any_run_carries_a_character()
    {
        // §4.2(a) says "non-empty rich text", and rich text is a SEQUENCE of runs (FS-01 §5) — so
        // the predicate is over all of them, not over the first. Every other case on this class
        // spells its text with one run, which is the one length at which "read run 0", "read the
        // last run" and "read them all" are the same function.
        Box(Of([PlainRow(2, RichCell("B2", string.Empty, "x"))]))
            .ShouldBe(Range("A1", "B2"), "the characters are in a later run");
        Box(Of([PlainRow(2, RichCell("B2", "x", string.Empty))]))
            .ShouldBe(Range("A1", "B2"), "the characters are in the first run");
        Box(Of([PlainRow(2, RichCell("B2", string.Empty, " "))]))
            .ShouldBe(Range("A1", "B2"), "whitespace-only counts wherever it sits");
    }

    [Fact]
    public void A_number_of_zero_and_a_false_boolean_are_still_cached_values()
    {
        // The two values a predicate written as "is there anything here" gets wrong: §4.2(a) asks
        // whether a cached value EXISTS, not whether it is truthy.
        Box(Of([PlainRow(2, Number("B2", 0))])).ShouldBe(Range("A1", "B2"));

        Cell falseCell = new(Ref("B2"), new CellValue.Boolean(false), XfIndex: null, Formula: null);
        Box(Of([PlainRow(2, falseCell)])).ShouldBe(Range("A1", "B2"));
    }

    [Fact]
    public void A_fill_or_one_of_the_four_edges_makes_a_styled_blank_significant()
    {
        // §4.2(b), the arm that has to fire. Same cell, same absence of a value, three styles.
        Box(Of([PlainRow(2, Blank("B2", FillXf))])).ShouldBe(Range("A1", "B2"), "a fill");
        Box(Of([PlainRow(2, Blank("B2", BorderXf))])).ShouldBe(Range("A1", "B2"), "a bottom edge");
        Box(Of([PlainRow(2, Blank("B2", 0))])).ShouldBeNull("an xf that paints nothing");
    }

    [Fact]
    public void Font_only_and_number_format_only_styling_does_not_count()
    {
        // §4.2(b)'s parenthetical, against the control: xf 4 differs from xf 0 only in its font and
        // xf 5 only in its number format, and a cell that named xf 1 in their place IS significant.
        Box(Of([PlainRow(2, Blank("B2", FontOnlyXf))])).ShouldBeNull("font-only");
        Box(Of([PlainRow(2, Blank("B2", NumberFormatOnlyXf))])).ShouldBeNull("number-format-only");
        Box(Of([PlainRow(2, Blank("B2", FillXf))])).ShouldBe(Range("A1", "B2"));

        // And the two styles really are styles — an xf equal to the default one would make the
        // assertions above pass for the wrong reason.
        Table.Resolve(FontOnlyXf).ShouldNotBe(CellFormat.Default with { StyleXfId = 0 });
        Table.Resolve(NumberFormatOnlyXf).ShouldNotBe(CellFormat.Default with { StyleXfId = 0 });
    }

    [Fact]
    public void Every_cell_of_a_run_centred_across_columns_is_significant()
    {
        // §4.2, measured: without it 1234.567 centred across three narrow columns, alone on its sheet, printed "12".
        Box(Of([PlainRow(1, Number("A1", 1234.567) with { XfIndex = AcrossXf }, Blank("B1", AcrossXf), Blank("C1", AcrossXf))]))
            .ShouldBe(Range("A1", "C1"));
        Box(Of([PlainRow(2, Blank("B2", AcrossXf))])).ShouldBe(Range("A1", "B2"), "with no value in the run");

        // Like a fill it counts only where the cell itself states it, and not in a row that is hidden.
        Box(Of([PlainRow(1, Number("A1", 1)), StyledRow(2, AcrossXf, Blank("B2", style: null))])).ShouldBe(Range("A1", "A1"));
        Box(Of([PlainRow(1, Number("A1", 1)), PlainRow(2, Blank("B2", AcrossXf)) with { Hidden = true }])).ShouldBe(Range("A1", "A1"));
    }

    [Fact]
    public void A_diagonal_is_a_border_like_the_other_four()
    {
        // §4.2(b), measured: a cell with a diagonal line and nothing else extends the range.
        Box(Of([PlainRow(2, Blank("B2", DiagonalXf))])).ShouldBe(Range("A1", "B2"));
        Box(Of([PlainRow(2, Blank("B2", BorderXf))])).ShouldBe(Range("A1", "B2"));

        // And the fifth side really is drawn — otherwise the assertion above would pass for a
        // record that states nothing at all.
        DiagonalOnly.IsDrawn.ShouldBeTrue();
    }

    [Fact]
    public void A_row_default_style_does_not_reach_a_cell_the_sheet_states()
    {
        // The same painting xf, once as the row's `@s` with `@customFormat="1"` and once as the cell's own: Excel
        // shows no fill in a cell that is stated without a style (measured), so the row paints up to the one before.
        Box(Of([StyledRow(2, FillXf, Blank("B2", style: null))])).ShouldBe(Range("A1", "A2"));
        Box(Of([StyledRow(2, FillXf, Blank("B2", FillXf))])).ShouldBe(Range("A1", "B2"));
    }

    /// <summary>Where Excel ends a sheet with one value and rows below it that are filled as a whole.</summary>
    [Theory]
    [InlineData(1, 6, 15, 15)]
    [InlineData(1, 6, 30, 16)]
    [InlineData(1, 40, 40, 1)]
    [InlineData(16, 17, 90, 16)]
    [InlineData(20, 22, 90, 32)]
    public void A_row_formatted_as_a_whole_counts_in_the_block_of_16_rows_the_range_ends_in(
        int value, int first, int last, int end)
    {
        Row[] filled = [.. Enumerable.Range(first, last - first + 1).Select(static row => StyledRow(row, FillXf))];

        Box(Of([PlainRow(value, TestSheets.Text($"A{value}", "x")), .. filled])).ShouldBe(Range("A1", $"A{end}"));

        // A font is no reason for it, and a row that is hidden is not printed.
        Box(Of([PlainRow(1, TestSheets.Text("A1", "x")), StyledRow(6, FontOnlyXf), StyledRow(7, FillXf) with { Hidden = true }]))
            .ShouldBe(Range("A1", "A1"));
    }

    /// <summary>
    /// §4.2(g): what Excel prints of the values <c>A1:D2</c>, or as many rows as the fourth number says, beside empty
    /// cells with a format that paints nothing and rows and columns that are filled as a whole. Of a row, <c>f</c> says
    /// that it is filled, <c>p</c> that it has a format that paints nothing, <c>h</c> that it is hidden, and nothing that
    /// the sheet states it and no more.
    /// </summary>
    [Theory]
    [InlineData("H7", "", "", 2, "D2")]
    [InlineData("H7", "1f", "", 2, "H2")]
    [InlineData("H7", "1p", "", 2, "D2")]
    [InlineData("H1", "1f", "", 2, "G2")]
    [InlineData("H30", "1f", "", 2, "D2")]
    [InlineData("H7", "1f 7h", "", 2, "H2")]
    [InlineData("H7", "3fh", "", 2, "D2")]
    [InlineData("Z7", "1f", "", 2, "Z2")]
    [InlineData("H7", "12f", "", 2, "H12")]
    [InlineData("M12", "12f", "", 2, "L12")]
    [InlineData("H7", "40f", "", 2, "D2")]
    [InlineData("H40", "40f", "", 2, "G2")]
    [InlineData("Z40", "40f", "", 2, "Y2")]
    [InlineData("A10", "", "B", 2, "D10")]
    [InlineData("B7", "", "B", 2, "D2")]
    [InlineData("B7 C9", "", "B", 2, "D9")]
    [InlineData("A20", "", "B", 2, "D2")]
    [InlineData("A30", "", "B", 20, "D30")]
    [InlineData("", "12", "B", 2, "D12")]
    [InlineData("", "12p", "B", 2, "D2")]
    [InlineData("H7", "12", "G", 2, "G12")]
    [InlineData("H20", "", "G", 2, "G2")]
    [InlineData("H7", "7p", "G", 2, "G2")]
    [InlineData("H7", "7h", "G", 2, "G2")]
    [InlineData("AA40", "", "Z", 2, "Z2")]
    [InlineData("", "", "A:XFD", 2, "D2")]
    [InlineData("H7", "", "A:XFD", 2, "H7")]
    [InlineData("A9 B9", "", "A:XFD", 2, "D9")]
    [InlineData("H7", "", "G", 0, null)]
    [InlineData("A9", "", "A:XFD", 0, null)]
    [InlineData("H7", "1f", "", 0, "H1")]
    [InlineData("H7", "3f", "G", 0, "H3")]
    [InlineData("H20", "20f", "", 0, null)]
    public void Whole_rows_and_columns_count_as_far_as_their_block_of_16_rows_states_cells(
        string empty, string rows, string columns, int values, string? last)
    {
        SortedDictionary<int, Row> stated = [];
        for (int row = 1; row <= values; row++)
        {
            stated[row] = PlainRow(row, [.. "ABCD".Select(column => Number($"{column}{row}", row))]);
        }

        foreach (string word in rows.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            int row = int.Parse(word.TrimEnd('f', 'p', 'h'), CultureInfo.InvariantCulture);
            Row plain = stated.GetValueOrDefault(row) ?? PlainRow(row);
            stated[row] = plain with
            {
                Hidden = word.EndsWith('h'),
                CustomFormat = word.Contains('f', StringComparison.Ordinal) || word.Contains('p', StringComparison.Ordinal),
                StyleXf = word.Contains('f', StringComparison.Ordinal) ? FillXf : FontOnlyXf,
            };
        }

        foreach (string cell in empty.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            Cell blank = Blank(cell, NumberFormatOnlyXf);
            Row row = stated.GetValueOrDefault(blank.Ref.Row1) ?? PlainRow(blank.Ref.Row1);
            Cell[] inRow = [.. row.Cells.Where(other => other.Ref.Col1 != blank.Ref.Col1), blank];
            stated[blank.Ref.Row1] = row with { Cells = inRow };
        }

        CellRange?[] filled = [.. columns.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(static span => (CellRange?)Range(span.Split(':')[0] + "1", span.Split(':')[^1] + "1"))];

        Box(Of([.. stated.Values], columns: [.. filled.Select(static span => StyledColumns(span!.Value.From.Col1, span.Value.To.Col1, FillXf))]))
            .ShouldBe(last is null ? null : Range("A1", last));
    }

    [Fact]
    public void A_column_that_states_no_width_has_none()
    {
        // Measured with five spans, one of them with a style: width 0 in every one.
        ColumnSpan none = StyledColumns(7, 7, FillXf) with { WidthChars = null };

        Box(Of([PlainRow(1, Number("D1", 1)), PlainRow(7, Blank("H7", NumberFormatOnlyXf))], columns: [none])).ShouldBe(Range("A1", "D1"));
        Box(Of([PlainRow(1, Number("D1", 1), Number("G1", 2))], columns: [none])).ShouldBe(Range("A1", "D1"));
    }

    [Fact]
    public void A_merged_range_is_a_cell_to_a_filled_row_below_it_and_no_cell_is_none()
    {
        // Excel: the merged range A38:B40 and a filled row 44 print to row 44, a drawing down to row 40 in its place to row 40.
        Row[] rows = [PlainRow(1, Number("D1", 1)), StyledRow(44, FillXf)];

        Box(Of(rows, merges: [Range("A38", "B40")])).ShouldBe(Range("A1", "D44"));
        Box(Of([PlainRow(1, Number("D1", 1)), StyledRow(12, FillXf)], merges: [Range("A38", "B40")])).ShouldBe(Range("A1", "D40"));
    }

    [Fact]
    public void A_merged_range_up_to_the_last_column_is_no_cell_to_a_filled_row()
    {
        // Excel prints one page, and up to AD where the row states that cell; it printed 1,821.
        CellRange[] whole = [Range("A1", "XFD1")];

        Box(Of([StyledRow(1, FillXf, TestSheets.Text("A1", "A title")), PlainRow(3, Number("A3", 1))], merges: whole))
            .ShouldBe(Range("A1", "A3"));
        Box(Of([StyledRow(1, FillXf, TestSheets.Text("A1", "A title"), Blank("AD1", style: null)), PlainRow(3, Number("A3", 1))], merges: whole))
            .ShouldBe(Range("A1", "AD3"));
        Box(Of([PlainRow(1, TestSheets.Text("A1", "A title")), StyledRow(2, FillXf), PlainRow(3, Number("A3", 1))], merges: whole))
            .ShouldBe(Range("A1", "A3"));
    }

    [Theory]
    [InlineData("A1", "B1048576", 3)]
    [InlineData("A1", "B20000", 20000)]
    [InlineData("A1", "XFD20000", 20000)]
    public void The_row_numbers_keep_no_room_for_a_range_merged_down_to_the_last_row(string from, string to, int row)
    {
        // Excel's band beside the cells is one digit wide for the first, and as wide as five for the others.
        Sheet sheet = Of([PlainRow(1, TestSheets.Text("A1", "A title")), PlainRow(3, Number("A3", 1))], merges: [Range(from, to)]);

        Run(sheet, LayoutReport.Builder()).LastRow.ShouldBe(row);
    }

    [Fact]
    public void A_filled_row_below_the_range_keeps_the_page_of_its_last_column()
    {
        // Row 40 is filled up to Y and the range ends in row 2: Excel prints the four pages across that reach Y.
        Sheet sheet = Of([PlainRow(2, Number("D2", 1)), StyledRow(40, FillXf, Blank("Z40", NumberFormatOnlyXf))]);

        SheetPrintRegions regions = Run(sheet, LayoutReport.Builder());

        regions.Areas.ShouldBe([Range("A1", "Y2")]);
        regions.Ends.ShouldBe([new RegionEnd(2, 4), new RegionEnd(2, 25)]);
    }

    [Fact]
    public void A_text_that_runs_on_takes_the_columns_it_touches_into_the_range()
    {
        // §4.2(f): the last value of a row alone is asked, what stands in a hidden column is not one, and the rows
        // of a whole-row print area are as wide as their texts run.
        var reach = new Reaching(3);
        Sheet sheet = Of([PlainRow(2, TestSheets.Text("A2", "x"), TestSheets.Text("C2", "a text that runs on"))]);

        Reached(sheet).ShouldBe(Range("A1", "F2"));
        reach.Asked.ShouldBe(["C2"]);
        Reached(sheet, new NameArea("Sheet1", NameAreaKind.RowRange, new CellRange(new CellRef(1, 1), new CellRef(4, CellRef.MaxColumn))))
            .ShouldBe(Range("A1", "F4"));
        Reached(sheet, new NameArea("Sheet1", NameAreaKind.ColumnRange, new CellRange(new CellRef(1, 1), new CellRef(CellRef.MaxRow, 3))))
            .ShouldBe(Range("A1", "C2"));
        reach.Asked.Clear();
        Reached(sheet with { Rows = [.. sheet.Rows, PlainRow(9, TestSheets.Text("A9", "below"))] },
            new NameArea("Sheet1", NameAreaKind.RowRange, new CellRange(new CellRef(1, 1), new CellRef(4, CellRef.MaxColumn))))
            .ShouldBe(Range("A1", "F4"));
        reach.Asked.ShouldBe(["C2"], "a text that is not printed is not measured");
        Reached(sheet with { Columns = [new ColumnSpan(3, 3, WidthChars: null, Hidden: true, CustomWidth: false, StyleXf: null, OutlineLevel: 0)] })
            .ShouldBe(Range("A1", "D2"), "A2 is the last one that is shown");

        CellRange Reached(Sheet of, params NameArea[] area) => PrintRegions.For(
            of,
            area.Length == 0 ? [] : [new DefinedName(DefinedName.PrintArea, LocalSheetId: 0, "Sheet1!area", area)],
            Table,
            NoDrawingFacets.Instance,
            LayoutReport.Builder(),
            reach: reach).Areas.ShouldHaveSingleItem();
    }

    [Fact]
    public void An_empty_text_counts_in_every_kind_of_range()
    {
        // What a formula that answers "" leaves. Excel prints five pages for a template filled down to row 200, without a
        // print area and under whole columns alike.
        Sheet sheet = Of([PlainRow(4, Number("D4", 1.0)), PlainRow(60, TestSheets.Text("B60", string.Empty))]);

        Areas(sheet).ShouldBe([Range("A1", "D60")]);
        Areas(sheet, new NameArea("Sheet1", NameAreaKind.ColumnRange, new CellRange(new CellRef(1, 1), new CellRef(CellRef.MaxRow, 5))))
            .ShouldBe([Range("A1", "E60")]);

        static IReadOnlyList<CellRange> Areas(Sheet of, params NameArea[] area) => PrintRegions.For(
            of,
            area.Length == 0 ? [] : [new DefinedName(DefinedName.PrintArea, LocalSheetId: 0, "Sheet1!area", area)],
            Table,
            NoDrawingFacets.Instance,
            LayoutReport.Builder()).Areas;
    }

    /// <summary>A reach of so many columns past the cell, whatever the text.</summary>
    private sealed class Reaching(int columns) : ITextReach
    {
        internal List<string> Asked { get; } = [];

        public int LastColumn(Sheet sheet, Row row, Cell cell, double widestColumnPt = double.PositiveInfinity)
        {
            Asked.Add(cell.Ref.ToA1());
            return cell.Ref.Col1 + columns;
        }
    }

    [Fact]
    public void A_column_default_style_never_makes_its_cells_significant()
    {
        // The other half of the carve-out: `col/@style` over a cell that states no `@s`.
        Box(Of([PlainRow(2, Blank("B2", style: null))], columns: [StyledColumns(2, 2, FillXf)]))
            .ShouldBeNull();
        Box(Of([PlainRow(2, Blank("B2", FillXf))], columns: [StyledColumns(2, 2, FillXf)]))
            .ShouldBe(Range("A1", "B2"));
    }

    [Fact]
    public void A_merge_extends_the_range_whether_or_not_anything_stands_in_it()
    {
        // §4.2(c), measured. Both sheets carry the same merge; only one of them has anything inside it.
        Box(Of([PlainRow(2, TestSheets.Text("B2", "x"))], merges: [Range("B2", "D4")]))
            .ShouldBe(Range("A1", "D4"));
        Box(Of([PlainRow(6, TestSheets.Text("A6", "x"))], merges: [Range("B2", "D4")]))
            .ShouldBe(Range("A1", "D6"));
        Box(Of([], merges: [Range("B2", "D4")])).ShouldBe(Range("A1", "D4"));
    }

    [Fact]
    public void The_used_range_begins_at_A1_and_ends_at_the_last_significant_row_and_column()
    {
        // Measured: a value alone in D4 prints a block of four columns and four rows, with the value in
        // the last of them (FS-03 §4.2). So the empty rows and columns before the first cell are in.
        Sheet sheet = Of(
        [
            PlainRow(4, TestSheets.Text("C4", "x")),
            PlainRow(9, TestSheets.Text("H9", "x")),
        ]);

        Box(sheet).ShouldBe(Range("A1", "H9"));
    }

    [Fact]
    public void A_sheet_with_no_significant_cell_emits_no_pages_and_says_so_once()
    {
        // "No significant cells → the sheet emits zero pages, sheets[].printed=false, W3021."
        ReportBuilder builder = LayoutReport.Builder();
        SheetPrintRegions regions = Run(
            Of([PlainRow(2, Blank("B2", FontOnlyXf), Blank("C2", style: null))], name: "Empty"),
            builder);

        regions.Areas.ShouldBeEmpty();
        regions.Source.ShouldBe(PrintRegionSource.None);
        regions.Printed.ShouldBeFalse();

        CompatibilityReport report = LayoutReport.Seal(builder);
        ReportWarning warning = report.Warnings(LayoutWarnings.SheetHasNoPrintableContent).ShouldHaveSingleItem();
        warning.Severity.ShouldBe(WarningSeverity.Info);
        warning.Message.ShouldBe("Sheet 'Empty' has no printable content; skipped");
        warning.Location.ShouldBe(ReportLocation.ForSheet("Empty"));

        // The occurrence this arm records, and the only case that can pin it: §4.2 ran and its
        // answer was "nothing", which is `rendered` at the sheet rather than at a rectangle there
        // is none of. Every other assertion naming F_LAY_UsedRange sits on a sheet that prints, so
        // without this one the entry could be dropped or doubled with the suite still green.
        FeatureEntry entry = report.Feature(Features.F_LAY_UsedRange, FeatureStatus.Rendered).ShouldNotBeNull();
        entry.Count.ShouldBe(1);
        entry.Locations.ShouldBe([ReportLocation.ForSheet("Empty")]);
    }

    [Fact]
    public void A_rectangle_whose_every_row_is_hidden_emits_no_pages_and_says_so_the_same_way()
    {
        // §4.2's other road to W3021, measured at the FS-13 §2 rig on 2026-12-09 (RE-1455): a sheet
        // whose four cells all sit in hidden rows exported from Excel to a PDF with `/Count 0` and
        // no `/MediaBox`. Before that measurement this engine paginated it to one page carrying
        // nothing but a header and a footer, which is how PUB-0076 came to be published as a
        // C-RENDER-FAIL naming the CANDIDATE engine for a document the candidate did produce.
        //
        // The report is asserted to the same shape as the no-significant-cells arm above, and that
        // is the claim: this is not a new state with a new code, it is §4.2's own W3021 reached by
        // a second road (FS-00 §15 rule 2 — the W3xxx table has no other row and inventing one
        // would be an FS change rather than an implementation choice).
        ReportBuilder builder = LayoutReport.Builder();
        SheetPrintRegions regions = Run(
            Of(
                [
                    HiddenRow(1, Number("A1", 1)),
                    HiddenRow(2, Number("A2", 2)),
                    HiddenRow(3, Number("A3", 3)),
                    HiddenRow(4, Number("A4", 4)),
                ],
                name: "Hidden"),
            builder);

        regions.Areas.ShouldBeEmpty();
        regions.Source.ShouldBe(PrintRegionSource.None);
        regions.Printed.ShouldBeFalse();

        CompatibilityReport report = LayoutReport.Seal(builder);
        ReportWarning warning = report.Warnings(LayoutWarnings.SheetHasNoPrintableContent).ShouldHaveSingleItem();
        warning.Severity.ShouldBe(WarningSeverity.Info);
        warning.Message.ShouldBe("Sheet 'Hidden' has no printable content; skipped");
        warning.Location.ShouldBe(ReportLocation.ForSheet("Hidden"));

        FeatureEntry entry = report.Feature(Features.F_LAY_UsedRange, FeatureStatus.Rendered).ShouldNotBeNull();
        entry.Count.ShouldBe(1);
        entry.Locations.ShouldBe([ReportLocation.ForSheet("Hidden")]);
    }

    [Fact]
    public void A_rectangle_whose_every_column_is_hidden_emits_no_pages_too()
    {
        // The transposed arm, measured in the same batch with cells alone — FS-03 OPEN-52's arm (i)
        // had already read the column axis, but with a picture on the sheet, and one axis is never
        // evidence for the other (CONTRIBUTING.md's clean-room rule) nor one construct for another.
        Sheet sheet = Of(
            [PlainRow(1, Number("A1", 1), Number("B1", 2), Number("C1", 3), Number("D1", 4))],
            columns: [HiddenColumns(1, 4)]);

        Box(sheet).ShouldBeNull();
    }

    [Fact]
    public void A_column_whose_stated_width_is_zero_is_hidden_for_this_rule_as_it_is_for_the_grid()
    {
        // §2.4 step 2 has TWO tests — @hidden, or a width written as zero — and the range reads both
        // through SheetGridBuilder.ColumnIsHidden. Excel was asked about width="0": it prints no page.
        Sheet sheet = Of(
            [PlainRow(1, Number("A1", 1), Number("B1", 2))],
            columns: [ColumnsOfWidth(1, 2, 0.0)]);

        Box(sheet).ShouldBeNull();
    }

    [Fact]
    public void The_last_cols_span_in_document_order_decides_whether_the_rectangle_has_a_column()
    {
        // §2.4 step 1's tie-break is document order, so "some span covering the column hides it" is
        // a different question from the one §2.4 asks, and a later visible span un-hides an earlier
        // hidden one. Both directions, because either alone passes under the wrong reading.
        Box(Of([PlainRow(1, Number("A1", 1), Number("B1", 2))],
                columns: [HiddenColumns(1, 2), ColumnsOfWidth(1, 2, 8.43)]))
            .ShouldBe(Range("A1", "B1"), "the later span states a width and wins");
        Box(Of([PlainRow(1, Number("A1", 1), Number("B1", 2))],
                columns: [ColumnsOfWidth(1, 2, 8.43), HiddenColumns(1, 2)]))
            .ShouldBeNull("the later span hides them and wins");
    }

    [Fact]
    public void Content_in_a_hidden_row_or_column_counts_for_nothing()
    {
        // Measured, one workbook per line. Hidden content before the visible: the range begins at A1 with
        // or without it, and the 5 stands three row-heights below the top of the page.
        Box(Of([HiddenRow(1, Number("A1", 1)), PlainRow(5, Number("C5", 5))])).ShouldBe(Range("A1", "C5"));

        // Hidden content after the visible: 58 visible empty rows, or eleven columns, stay off the page.
        Box(Of([PlainRow(1, Number("A1", 1)), HiddenRow(60, Number("C60", 60))])).ShouldBe(Range("A1", "A1"));
        Box(Of([PlainRow(1, Number("A1", 1)), PlainRow(3, Number("M3", 3))], columns: [HiddenColumns(13, 13)]))
            .ShouldBe(Range("A1", "A1"));

        // Nothing but hidden content: no page, whatever visible rows and columns stand before it or
        // between it, and whether or not the file states them.
        Box(Of([HiddenRow(5, Number("C5", 5))])).ShouldBeNull("rows 1 to 4 are not in the file");
        Box(Of([.. Enumerable.Range(1, 4).Select(static row => RowOfHeight(row, 20.0)), HiddenRow(5, Number("C5", 5))]))
            .ShouldBeNull("rows 1 to 4 state a height");
        Box(Of([HiddenRow(2, Number("C2", 2)), HiddenRow(5, Number("C5", 5))])).ShouldBeNull("rows 3 and 4 between");
        Box(Of([PlainRow(2, Number("E2", 2))], columns: [HiddenColumns(5, 5)])).ShouldBeNull("columns A to D");
    }

    [Theory]
    [InlineData("A1:XFC1", "", "XFC1")]
    [InlineData("A1:XFD1", "", "A1")]
    [InlineData("B1:XFD1", "", "A1")]
    [InlineData("A1:XFD1", "CV1", "CV1")]
    [InlineData("A200:XFD200", "", "A1")]
    [InlineData("A200:XFD200", "A200", "A200")]
    [InlineData("A1:C1048575", "", "C1048575")]
    [InlineData("A1:CV1048576", "", "CV1")]
    [InlineData("C60:CV1048576", "", "A1")]
    [InlineData("C60:CV1048576", "C60", "CV60")]
    [InlineData("C60:CV1048576", "A70", "CV70")]
    [InlineData("C5:XFD1048576", "AD60", "AD60")]
    public void Whole_rows_and_columns_that_are_merged_count_only_where_the_file_states_something(string merge, string stated, string last)
    {
        // Excel prints a title merged over A1:XFD1 on one page, and one over A1:XFC1 on 1,821 (measured, RE-1966). `stated` is a
        // cell without a value and a format, which counts for nothing by itself.
        CellRange merged = Range(merge.Split(':')[0], merge.Split(':')[1]);
        Cell title = TestSheets.Text("A1", "A title");
        Cell? other = stated.Length == 0 ? null : Blank(stated, style: null);
        Row[] rows = other is null ? [PlainRow(1, title)]
            : other.Ref.Row1 == 1 ? [PlainRow(1, title, other)]
            : [PlainRow(1, title), PlainRow(other.Ref.Row1, other)];

        Box(Of(rows, merges: [merged])).ShouldBe(Range("A1", last));
        Box(Of(rows)).ShouldBe(Range("A1", "A1"));

        // In a print area of whole columns the same rows count.
        CellRef end = Range("A1", last).To;
        if (end.Col1 >= 3)
        {
            Run(Of(rows, merges: [merged]), LayoutReport.Builder(), [WholeColumnArea("Sheet1!$A:$C", 1, 3)])
                .Areas.ShouldBe([new CellRange(new CellRef(1, 1), new CellRef(end.Row1, 3))]);
        }
    }

    [Fact]
    public void A_row_the_file_states_without_a_cell_counts_in_merged_whole_columns_and_not_in_merged_whole_rows()
    {
        // Measured: with the bare row 70 the first prints 24 pages, 12 across, and without it one.
        Row[] rows = [PlainRow(1, TestSheets.Text("A1", "A title")), PlainRow(70)];

        Box(Of(rows, merges: [Range("C60", "CV1048576")])).ShouldBe(Range("A1", "CV70"));
        Box(Of(rows, merges: [Range("C60", "XFD1048576")])).ShouldBe(Range("A1", "A1"));
    }

    [Fact]
    public void Of_merged_whole_columns_beside_each_other_every_one_counts_in_every_row_it_covers()
    {
        // B:C from row 1 on, E:F from row 20 on, H:I hidden. The file states the rows 5, 10, 30, 35 and 40, the last one hidden.
        CellRange[] merges = [Range("H1", "I1048576"), Range("E20", "F1048576"), Range("B1", "C1048576")];
        Row[] rows = [PlainRow(5, Number("A5", 1)), PlainRow(10), PlainRow(30), PlainRow(35), HiddenRow(40)];
        Sheet sheet = Of(rows, merges: merges, columns: [HiddenColumns(8, 9)]);

        Box(sheet).ShouldBe(Range("A1", "F35"));
        Area(WholeColumnArea("Sheet1!$B:$B", 2, 2)).ShouldBe(Range("B1", "B35"));
        Area(WholeColumnArea("Sheet1!$E:$H", 5, 8)).ShouldBe(Range("E1", "H35"));
        Area(Rows(5, 12)).ShouldBe(Range("A5", "C12"));
        Area(Rows(12, 29)).ShouldBeNull();
        Area(Rows(12, 30)).ShouldBe(Range("A12", "F30"));

        static DefinedName Rows(int first, int last) =>
            RectangleArea(new CellRange(new CellRef(first, 1), new CellRef(last, CellRef.MaxColumn)), NameAreaKind.RowRange);
        CellRange? Area(DefinedName area) => Run(sheet, LayoutReport.Builder(), [area]).Areas is [CellRange only] ? only : null;
    }

    [Fact]
    public void Thousands_of_merged_whole_columns_are_not_walked_in_every_row()
    {
        CellRange[] merges = [.. Enumerable.Range(1, 4000).Select(static at => new CellRange(new CellRef(1, 4 * at), new CellRef(CellRef.MaxRow, (4 * at) + 1)))];
        Row[] rows = [PlainRow(1, Number("A1", 1)), .. Enumerable.Range(2, 999).Select(static row => PlainRow(row))];

        SheetPrintRegions regions = Run(Of(rows, merges: merges), LayoutReport.Builder(), []);

        regions.Areas.ShouldBe([new CellRange(new CellRef(1, 1), new CellRef(1000, 16001))]);
        regions.Ends.Count.ShouldBeLessThanOrEqualTo(1 + rows.Length + merges.Length);
    }

    [Fact]
    public void A_merged_range_counts_while_a_row_of_it_is_shown()
    {
        // Measured: C5:C9 with its value in the hidden row 5 prints to row 9, and nothing once all five
        // rows are hidden. The range joins the page as a whole, so the value's own row decides nothing.
        Row value = HiddenRow(5, Number("C5", 5));
        CellRange merge = Range("C5", "C9");

        Box(Of([value], merges: [merge])).ShouldBe(Range("A1", "C9"));
        Box(Of([value, .. Enumerable.Range(6, 4).Select(static row => HiddenRow(row))], merges: [merge])).ShouldBeNull();
        Box(Of([value], merges: [merge], columns: [HiddenColumns(3, 3)])).ShouldBeNull();
    }

    [Fact]
    public void An_explicit_print_area_over_hidden_rows_still_paginates()
    {
        // §4.1's "explicit print areas are NOT trimmed", and the measurement agrees: the same four
        // hidden rows under an `_xlnm.Print_Area` of $A$1:$A$4 printed ONE page from Excel — blank,
        // because hidden rows print nothing, but a page. So the zero-extent rule is §4.2's alone,
        // and an implementation that had put it in pagination or in the grid would contradict this
        // cell rather than merely go beyond it.
        DefinedName[] names =
        [
            new DefinedName(
                DefinedName.PrintArea,
                LocalSheetId: 0,
                "Sheet1!$A$1:$A$4",
                [new NameArea("Sheet1", NameAreaKind.Rectangle, Range("A1", "A4"))]),
        ];

        SheetPrintRegions regions = Run(
            Of(
                [
                    HiddenRow(1, Number("A1", 1)),
                    HiddenRow(2, Number("A2", 2)),
                    HiddenRow(3, Number("A3", 3)),
                    HiddenRow(4, Number("A4", 4)),
                ]),
            LayoutReport.Builder(),
            names);

        regions.Source.ShouldBe(PrintRegionSource.PrintArea);
        regions.Areas.ShouldHaveSingleItem().ShouldBe(Range("A1", "A4"));
        regions.Printed.ShouldBeTrue();
    }

    [Fact]
    public void A_row_the_file_does_not_state_is_hidden_exactly_when_zeroHeight_is_set()
    {
        // §3.1's second hidden bullet, and the only rule whose subject is a row that is not in the
        // file at all. A merged range is what can reach such rows: its value is in the hidden row 5 and
        // rows 6 to 9 are unstated, so they alone decide whether any of it is shown.
        Row[] rows = [HiddenRow(5, Number("C5", 5))];
        CellRange[] merges = [Range("C5", "C9")];

        Box(Of(rows, merges: merges)).ShouldBe(Range("A1", "C9"), "without zeroHeight the unstated rows have height");
        Box(Of(rows, merges: merges, format: SheetFormat.Unspecified with { ZeroHeight = true })).ShouldBeNull();
    }

    [Fact]
    public void A_row_stated_to_be_0_pt_high_counts_for_nothing_either()
    {
        // Measured: ht="0" with customHeight and no @hidden prints no page. Without customHeight the
        // stored height is only where §3.2 starts to grow the row, so such a row is not without height.
        Box(Of([RowOfHeight(5, 0.0, Number("C5", 5))])).ShouldBeNull();
        Box(Of([RowOfHeight(5, 0.0, Number("C5", 5)) with { CustomHeight = false }])).ShouldBe(Range("A1", "C5"));
    }

    /// <summary>
    /// §4.2(g) and §6.4: with a value in row 41, rows 42 to 48 that are filled as a whole and a page that ends behind
    /// row 44, Excel prints the second page (measured, build 16.0.20625).
    /// </summary>
    [Fact]
    public void The_filled_rows_below_the_last_value_keep_their_page()
    {
        Sheet sheet = Of([PlainRow(41, TestSheets.Text("C41", "x")), .. Enumerable.Range(42, 8).Select(static row => PlainRow(row) with { StyleXf = 1, CustomFormat = true })]);

        SheetPrintRegions regions = Run(sheet, LayoutReport.Builder());

        // Row 49 is in the next block of 16 rows. The fill goes as far as the block states a cell, to C.
        regions.Areas.ShouldBe([Range("A1", "C48")]);
        regions.Ends.ShouldBe([new RegionEnd(41, 3), .. Enumerable.Range(42, 7).Select(static row => new RegionEnd(row, 3))]);
    }

    [Fact]
    public void An_unresolvable_print_area_warns_once_and_falls_back_to_the_used_range()
    {
        // §4.1's last line. The name is on the model with no areas and its text intact, which is
        // what FS-01 §4.6 does with a reference union that failed the grammar (W1023 there).
        const string AreaText = "Sheet1!#REF!";
        DefinedName[] names =
        [
            new DefinedName(DefinedName.PrintArea, LocalSheetId: 0, AreaText, Areas: []),
        ];

        ReportBuilder builder = LayoutReport.Builder();
        SheetPrintRegions regions = Run(Of([PlainRow(3, TestSheets.Text("C3", "x"))]), builder, names);

        regions.Source.ShouldBe(PrintRegionSource.UsedRange);
        regions.Areas.ShouldBe([Range("A1", "C3")]);

        CompatibilityReport report = LayoutReport.Seal(builder);
        ReportWarning warning = report.Warnings(LayoutWarnings.InvalidPrintArea).ShouldHaveSingleItem();
        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Message.ShouldBe("The print area is no plain range of this sheet and was not used; used range substituted");

        FeatureEntry entry = report.Feature(Features.F_LAY_PrintArea, FeatureStatus.Approximated).ShouldNotBeNull();
        entry.Count.ShouldBe(1);
        entry.Detail.ShouldBe(PrintRegions.PrintAreaFallbackDetail);

        // The fallback is a used range, so it is the used-range feature that rendered.
        report.Feature(Features.F_LAY_UsedRange, FeatureStatus.Rendered).ShouldNotBeNull();
        report.Feature(Features.F_LAY_PrintArea, FeatureStatus.Rendered).ShouldBeNull();
    }

    [Fact]
    public void A_workbook_scoped_print_area_is_not_this_sheets_print_area()
    {
        // FS-01 §4.6: both built-ins are "always sheet-scoped via @localSheetId", so a name with no
        // localSheetId is a name this sheet does not have — neither an area nor a W3006.
        DefinedName[] names =
        [
            new DefinedName(
                DefinedName.PrintArea,
                LocalSheetId: null,
                "Sheet1!$A$1:$F$40",
                [new NameArea("Sheet1", NameAreaKind.Rectangle, Range("A1", "F40"))]),
        ];

        ReportBuilder builder = LayoutReport.Builder();
        SheetPrintRegions regions = Run(Of([PlainRow(3, TestSheets.Text("C3", "x"))]), builder, names);

        regions.Source.ShouldBe(PrintRegionSource.UsedRange);
        regions.Areas.ShouldBe([Range("A1", "C3")]);
        LayoutReport.Seal(builder).Warnings(LayoutWarnings.InvalidPrintArea).ShouldBeEmpty();
    }

    [Fact]
    public void An_explicit_print_area_is_kept_whole_in_the_order_listed()
    {
        // §4.1: paginated "separately, in the order listed", and "not trimmed" — the sheet's only
        // content is one cell, and both rectangles survive at full extent.
        DefinedName[] names =
        [
            new DefinedName(
                DefinedName.PrintArea,
                LocalSheetId: 0,
                "Sheet1!$H$1:$M$40,Sheet1!$A$1:$F$40",
                [
                    new NameArea("Sheet1", NameAreaKind.Rectangle, Range("H1", "M40")),
                    new NameArea("Sheet1", NameAreaKind.Rectangle, Range("A1", "F40")),
                ]),
        ];

        ReportBuilder builder = LayoutReport.Builder();
        SheetPrintRegions regions = Run(Of([PlainRow(1, TestSheets.Text("A1", "x"))]), builder, names);

        regions.Source.ShouldBe(PrintRegionSource.PrintArea);
        regions.Printed.ShouldBeTrue();
        regions.Areas.ShouldBe([Range("H1", "M40"), Range("A1", "F40")]);

        CompatibilityReport report = LayoutReport.Seal(builder);
        FeatureEntry entry = report.Feature(Features.F_LAY_PrintArea, FeatureStatus.Rendered).ShouldNotBeNull();
        entry.Count.ShouldBe(2);
        report.Feature(Features.F_LAY_UsedRange, FeatureStatus.Rendered).ShouldBeNull();
        report.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void A_union_that_repeats_a_rectangle_keeps_both_copies()
    {
        // §4.1 paginates each range in the union separately, so two identical rectangles are two
        // runs of pages and not one. The case above lists two DIFFERENT rectangles, which a
        // collapse to a distinct set survives; this is the one shape that separates them.
        DefinedName[] names =
        [
            new DefinedName(
                DefinedName.PrintArea,
                LocalSheetId: 0,
                "Sheet1!$A$1:$B$2,Sheet1!$A$1:$B$2",
                [
                    new NameArea("Sheet1", NameAreaKind.Rectangle, Range("A1", "B2")),
                    new NameArea("Sheet1", NameAreaKind.Rectangle, Range("A1", "B2")),
                ]),
        ];

        ReportBuilder builder = LayoutReport.Builder();
        SheetPrintRegions regions = Run(Of([PlainRow(1, TestSheets.Text("A1", "x"))]), builder, names);

        regions.Areas.ShouldBe([Range("A1", "B2"), Range("A1", "B2")]);

        // And the report says two as well: FS-09 §6 aggregates by (id, status) with the location
        // appended, so a rectangle counted once would show here even if the areas list did not.
        FeatureEntry entry = LayoutReport.Seal(builder)
            .Feature(Features.F_LAY_PrintArea, FeatureStatus.Rendered).ShouldNotBeNull();
        entry.Count.ShouldBe(2);
        entry.Locations.ShouldBe(
        [
            ReportLocation.ForCell("Sheet1", "A1:B2"),
            ReportLocation.ForCell("Sheet1", "A1:B2"),
        ]);
    }

    [Fact]
    public void A_print_area_past_the_sheet_limits_is_clamped_to_them()
    {
        // "Ranges are clamped to sheet limits (XFD / 1048576)." A NameArea a parse produced is
        // already inside them; this is the clamp §4.1 asks this module for, on ranges built by
        // hand the way a caller other than the parser could. Two of them, because one past all four
        // limits is the whole sheet, and that is no rectangle.
        var before = new CellRange(new CellRef(Row1: 0, Col1: 0), new CellRef(Row1: 4, Col1: 7));
        var beyond = new CellRange(
            new CellRef(Row1: 5, Col1: 5),
            new CellRef(Row1: CellRef.MaxRow + 500, Col1: CellRef.MaxColumn + 7));

        DefinedName[] names =
        [
            new DefinedName(
                DefinedName.PrintArea,
                LocalSheetId: 0,
                "Sheet1!$A$1:$G$4,Sheet1!$E$5:$XFD$1048576",
                [
                    new NameArea("Sheet1", NameAreaKind.Rectangle, before),
                    new NameArea("Sheet1", NameAreaKind.Rectangle, beyond),
                ]),
        ];

        SheetPrintRegions regions = Run(Of([PlainRow(1, TestSheets.Text("A1", "x"))]), LayoutReport.Builder(), names);

        regions.Areas.ShouldBe([Range("A1", "G4"), Range("E5", "XFD1048576")]);
    }

    [Fact]
    public void A_chartsheet_is_given_no_print_rectangle_and_this_section_records_nothing_for_it()
    {
        // §4 is a worksheet's: a chartsheet's one page is §4.3's, decided by Chartsheets, and
        // SheetPaginator never asks this method about one. The sheet carries a cell on purpose: §4.2
        // is not run for a chartsheet, so even a populated one records no F-LAY-used-range. The drive
        // below shows the run still publishes exactly one chartsheet occurrence.
        ReportBuilder builder = LayoutReport.Builder();
        SheetPrintRegions regions = Run(
            Of([PlainRow(1, TestSheets.Text("A1", "x"))], kind: SheetKind.Chartsheet, name: "Chart1"),
            builder);

        regions.Areas.ShouldBeEmpty();
        regions.Source.ShouldBe(PrintRegionSource.None);
        regions.Printed.ShouldBeFalse();

        CompatibilityReport report = LayoutReport.Seal(builder);
        report.Features.ShouldBeEmpty();
        report.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void The_parse_and_layout_stages_publish_one_chartsheet_occurrence_between_them()
    {
        // The collision neither module's own suite can see. Until RE-1941 FS-01 §4.9's site and
        // §4.3 named the same id for a chartsheet; now §4.3 alone does, and this is the drive that
        // says the parse stage really stopped — a run composes one accumulator for every stage
        // (FS-09 §6) and the feature accumulator does not dedupe, so a parse-stage Add that survived
        // would publish a second occurrence naming the sheet again.
        Sheet chart = Of([PlainRow(1, TestSheets.Text("A1", "x"))], kind: SheetKind.Chartsheet, name: "Chart1");

        // Not LayoutReport.Builder(): W1024 is FS-01's row and this accumulator has to spell both
        // modules' codes, which is the pair of terms these two stages contribute to the run's own
        // table (Rendlio.Engine.EngineWarnings).
        var builder = new ReportBuilder(LayoutWarnings.Messages.Combine(ParseWarnings.Messages));

        // Stage order is the pipeline's (FS-00 §4): parsing is stage 1, layout stage 5. The
        // chartsheet is selected, and its drawing holds no chart frame, so §4.3 prints no page for it
        // (OPEN-64) and says so once, `unsupported`.
        UnrenderedSheets.Report([chart], new HashSet<int> { chart.Index }, builder);
        SheetPrintRegions regions = Run(chart, builder);
        Chartsheets.Decide(chart, PageSetupResolver.Resolve(chart, builder), builder).ShouldBeNull();

        regions.Printed.ShouldBeFalse();

        CompatibilityReport report = LayoutReport.Seal(builder);
        FeatureEntry entry = report.Feature(Features.F_LAY_Chartsheet, FeatureStatus.Unsupported).ShouldNotBeNull();
        entry.Count.ShouldBe(1);
        entry.Locations.ShouldBe([ReportLocation.ForSheet("Chart1")]);

        // No warning at all: W1024 is a dialog or macro sheet's now, FS-03's table has no chartsheet
        // row, and W3021's template is §4.2's claim about a worksheet's contents.
        report.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void A_dialog_or_macro_sheet_prints_nothing_and_records_nothing_of_this_modules_own()
    {
        // FS-01 §4.9 has already detected and reported both kinds (W1024) and FS-03 states no rule
        // for them, so this module adds neither a second entry nor W3021 — whose template is a
        // claim about a worksheet's contents.
        foreach (SheetKind kind in (SheetKind[])[SheetKind.DialogSheet, SheetKind.MacroSheet])
        {
            ReportBuilder builder = LayoutReport.Builder();
            SheetPrintRegions regions = Run(Of([PlainRow(1, TestSheets.Text("A1", "x"))], kind: kind), builder);
            regions.Areas.ShouldBeEmpty(kind.ToString());
            regions.Source.ShouldBe(PrintRegionSource.None, kind.ToString());

            CompatibilityReport report = LayoutReport.Seal(builder);
            report.Warnings.ShouldBeEmpty(kind.ToString());
            report.Features.ShouldBeEmpty(kind.ToString());
        }
    }

    [Fact]
    public void The_printed_block_begins_at_A1_however_far_away_the_first_cell_is()
    {
        // Measured on Excel's own export: a value alone in D4 is printed three columns and three rows
        // into the page.
        Box(Of([PlainRow(4, TestSheets.Text("D4", "x"))])).ShouldBe(Range("A1", "D4"));
    }

    [Fact]
    public void A_sparkline_is_printed_with_the_cell_it_stands_in()
    {
        // The sheet states no cell in H9: the sparkline is the only thing there, and Excel prints it.
        Sheet sheet = Of([PlainRow(4, Number("C4", 1))]) with
        {
            SparklineGroups =
            [
                SparklineProbe.Group(SparklineType.Column) with
                {
                    Sparklines = [new Sparkline(Ref("H9"), null, Range("A4", "C4"), "A4:C4")],
                },
            ],
        };

        Box(sheet).ShouldBe(Range("A1", "H9"));
    }

    [Fact]
    public void A_frame_outside_an_explicit_print_area_does_not_extend_it()
    {
        // §4.2's clauses derive a used range and §4.1 reaches them only when no print area is
        // defined, so (e)'s rectangle must not touch a declared one: an explicit area is "not
        // trimmed", and it is not grown either. Nothing else in the tree pairs a frame with a
        // print area — before §14 landed, the seam's answer was empty on every sheet and the
        // question could not be got wrong.
        //
        // Both arms, because the first alone would pass against a seam that was never wired: the
        // control is the same sheet and the same frame with the name removed, where the frame does
        // move the answer.
        var frame = new AnchoredRange(Range("D10", "F20"));
        Sheet sheet = Of([PlainRow(1, TestSheets.Text("A1", "x"))]);
        DefinedName[] names =
        [
            new DefinedName(
                DefinedName.PrintArea,
                LocalSheetId: 0,
                "Sheet1!$A$1:$B$2",
                [new NameArea("Sheet1", NameAreaKind.Rectangle, Range("A1", "B2"))]),
        ];

        SheetPrintRegions declared = Run(sheet, LayoutReport.Builder(), names, frame);
        declared.Source.ShouldBe(PrintRegionSource.PrintArea);
        declared.Areas.ShouldBe([Range("A1", "B2")]);

        SheetPrintRegions derived = Run(sheet, LayoutReport.Builder(), names: null, frame);
        derived.Source.ShouldBe(PrintRegionSource.UsedRange);
        derived.Areas.ShouldBe([Range("A1", "F20")]);
    }

    [Fact]
    public void A_frame_below_the_cells_lengthens_a_whole_column_area_only_when_it_stands_in_its_columns()
    {
        // Measured: a picture over B20:C22 below a value in D4 prints `$A:$E` to row 22, and the same
        // picture at H20 leaves it at row 4. Two frames, so that their common box cannot answer for one.
        Sheet sheet = Of([PlainRow(4, TestSheets.Text("D4", "x"))]);
        DefinedName[] names = [WholeColumnArea("Sheet1!$A:$E", first: 1, last: 5)];

        Run(sheet, LayoutReport.Builder(), names, new AnchoredRange(Range("B20", "C22"), Range("H50", "I60")))
            .Areas.ShouldBe([Range("A1", "E22")]);
        Run(sheet, LayoutReport.Builder(), names, new AnchoredRange(Range("H20", "I22"))).Areas.ShouldBe([Range("A1", "E4")]);
    }

    [Fact]
    public void A_gradient_fill_makes_its_cell_significant_and_a_stopless_one_does_not()
    {
        // FS-03 OPEN-20's implemented reading: §4.2(b) is stated over patternType and a
        // gradientFill states none, so the rule is applied as "the fill paints something at M1".
        // FS-01 §6.5 gives a gradient with no usable stop no M1Solid at all, which is the one
        // gradient that paints nothing.
        var painting = new Fill.Gradient(
            GradientType.Linear,
            Degree: 0,
            Left: 0,
            Right: 0,
            Top: 0,
            Bottom: 0,
            [new GradientStop(0.0, Rgba.Black), new GradientStop(1.0, Rgba.White)]);
        var empty = new Fill.Gradient(
            GradientType.Linear,
            Degree: 0,
            Left: 0,
            Right: 0,
            Top: 0,
            Bottom: 0,
            []);

        StyleTable table = Styles([Xf(), Xf(fillId: 1), Xf(fillId: 2)], [Fill.None, painting, empty]);

        Box(Of([PlainRow(2, Blank("B2", 1))]), table).ShouldBe(Range("A1", "B2"));
        Box(Of([PlainRow(2, Blank("B2", 2))]), table).ShouldBeNull();
    }

    [Fact]
    public void An_index_past_a_style_table_states_no_fill_and_no_border()
    {
        // Schema-invalid markup FS-01 gives no code, resolved the way the model resolves its own
        // out-of-range ids: the record that states nothing. The cell keeps whatever (a) gives it.
        //
        // Two different indices are out of range here — the cell's `@s` past `cellXfs`, which
        // StyleTable.Resolve answers, and an xf's own `@fillId` past `fills`, which this module
        // range-checks itself because StyleTable publishes no TryResolveFill.
        Box(Of([PlainRow(2, Blank("B2", 99))])).ShouldBeNull("an @s past cellXfs");
        Box(Of([PlainRow(2, TestSheets.Text("B2", "x", style: 99))])).ShouldBe(Range("A1", "B2"));

        StyleTable danglingFill = Styles([Xf(fillId: 5)], [Fill.None]);
        Box(Of([PlainRow(2, Blank("B2", 0))]), danglingFill).ShouldBeNull("a @fillId past fills");

        StyleTable danglingBorder = Styles([Xf(borderId: 5)], borders: [BorderRecord.None]);
        Box(Of([PlainRow(2, Blank("B2", 0))]), danglingBorder).ShouldBeNull("a @borderId past borders");
    }

    [Fact]
    public void Two_runs_over_one_model_agree_on_the_rectangles_and_on_the_report()
    {
        // FS-03 §1: a pure function of (model, options). The report is compared through the
        // canonical serializer rather than by record equality, because a report's collection
        // members compare by reference (FS-08 §6 carries the same caveat for DocumentIr).
        Sheet sheet = LayoutFixtures.Worksheet(LayoutFixtures.UsedRangeTrim);
        IReadOnlyList<DefinedName> names = LayoutFixtures.DefinedNames(LayoutFixtures.UsedRangeTrim);

        ReportBuilder first = LayoutReport.Builder();
        ReportBuilder second = LayoutReport.Builder();

        SheetPrintRegions one = PrintRegions.For(
            sheet, names, LayoutFixtures.Styles(), NoDrawingFacets.Instance, first);
        SheetPrintRegions two = PrintRegions.For(
            sheet, names, LayoutFixtures.Styles(), NoDrawingFacets.Instance, second);

        one.Areas.ShouldBe(two.Areas);
        one.Source.ShouldBe(two.Source);
        CompatibilityReportSerializer.ToJson(LayoutReport.Seal(first))
            .ShouldBe(CompatibilityReportSerializer.ToJson(LayoutReport.Seal(second)));
    }

    [Fact]
    public void Every_argument_is_guarded()
    {
        Sheet sheet = Of([]);
        ReportBuilder report = LayoutReport.Builder();

        Should.Throw<ArgumentNullException>(() =>
            PrintRegions.For(null!, [], Table, NoDrawingFacets.Instance, report));
        Should.Throw<ArgumentNullException>(() =>
            PrintRegions.For(sheet, null!, Table, NoDrawingFacets.Instance, report));
        Should.Throw<ArgumentNullException>(() =>
            PrintRegions.For(sheet, [], null!, NoDrawingFacets.Instance, report));
        Should.Throw<ArgumentNullException>(() =>
            PrintRegions.For(sheet, [], Table, null!, report));
        Should.Throw<ArgumentNullException>(() =>
            PrintRegions.For(sheet, [], Table, NoDrawingFacets.Instance, null!));
        Should.Throw<ArgumentNullException>(() => NoDrawingFacets.Instance.AnchoredBlocks(null!));
    }

    [Fact]
    public void The_print_area_read_is_the_one_scoped_to_this_sheet()
    {
        // §4.1 selects the name "with matching @localSheetId". Every other test on this class runs
        // sheet 0, where "this sheet's name" and "the first name on the list" are the same object —
        // so none of them can tell a lookup keyed on the sheet from one keyed on nothing.
        DefinedName[] names =
        [
            new DefinedName(
                DefinedName.PrintArea,
                LocalSheetId: 0,
                "First!$A$1:$B$2",
                [new NameArea("First", NameAreaKind.Rectangle, Range("A1", "B2"))]),
            new DefinedName(
                DefinedName.PrintArea,
                LocalSheetId: 1,
                "Second!$D$4:$F$9",
                [new NameArea("Second", NameAreaKind.Rectangle, Range("D4", "F9"))]),
        ];

        Run(Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: "First"), LayoutReport.Builder(), names)
            .Areas.ShouldBe([Range("A1", "B2")]);
        Run(Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: "Second", index: 1), LayoutReport.Builder(), names)
            .Areas.ShouldBe([Range("D4", "F9")]);

        // A sheet the list says nothing about does not borrow a neighbour's: it falls to §4.2.
        SheetPrintRegions third = Run(
            Of([PlainRow(3, TestSheets.Text("C3", "x"))], name: "Third", index: 2), LayoutReport.Builder(), names);
        third.Source.ShouldBe(PrintRegionSource.UsedRange);
        third.Areas.ShouldBe([Range("A1", "C3")]);
    }

    [Fact]
    public void W3006_quotes_the_declaration_of_the_sheet_it_is_raised_against()
    {
        // The {ref} hole is read back off the name list by a second walk, so it has its own chance
        // to quote the wrong name. Two sheets, each with an area Rendlio could not read — FS-01
        // §4.6 leaves such a name on the model with its text intact and no areas.
        DefinedName[] names =
        [
            new DefinedName(DefinedName.PrintArea, LocalSheetId: 0, "First!#REF!", Areas: []),
            new DefinedName(DefinedName.PrintArea, LocalSheetId: 1, "Second!$B$2:#REF!", Areas: []),
        ];

        ReportBuilder builder = LayoutReport.Builder();
        SheetPrintRegions regions = Run(
            Of([PlainRow(3, TestSheets.Text("C3", "x"))], name: "Second", index: 1), builder, names);

        regions.Source.ShouldBe(PrintRegionSource.UsedRange);

        ReportWarning warning = LayoutReport.Seal(builder)
            .Warnings(LayoutWarnings.InvalidPrintArea).ShouldHaveSingleItem();
        warning.Message.ShouldBe(
            "The print area is no plain range of this sheet and was not used; used range substituted");
        warning.Location.ShouldBe(ReportLocation.ForSheet("Second"));
    }

    [Fact]
    public void Where_a_sheet_carries_two_print_areas_the_flag_and_its_text_name_the_same_one()
    {
        // "the first in document order wins" — PrintNames' rule for a sheet the format admits one
        // name on. Resolution and W3006's {ref} are two separate walks of that list, and this is
        // the shape that can tell them apart: the first name is unreadable and the second is not,
        // so a {ref} that took the last would quote a declaration that resolved perfectly well.
        DefinedName[] names =
        [
            new DefinedName(DefinedName.PrintArea, LocalSheetId: 0, "Sheet1!#REF!", Areas: []),
            new DefinedName(
                DefinedName.PrintArea,
                LocalSheetId: 0,
                "Sheet1!$A$1:$B$2",
                [new NameArea("Sheet1", NameAreaKind.Rectangle, Range("A1", "B2"))]),
        ];

        ReportBuilder builder = LayoutReport.Builder();
        SheetPrintRegions regions = Run(Of([PlainRow(3, TestSheets.Text("C3", "x"))]), builder, names);

        // The first name won, so the sheet fell back rather than printing the second's rectangle.
        regions.Source.ShouldBe(PrintRegionSource.UsedRange);
        regions.Areas.ShouldBe([Range("A1", "C3")]);

        LayoutReport.Seal(builder).Warnings(LayoutWarnings.InvalidPrintArea).ShouldHaveSingleItem()
            .Message.ShouldBe("The print area is no plain range of this sheet and was not used; used range substituted");
    }

    [Fact]
    public void An_explicit_area_over_a_sheet_with_nothing_on_it_still_prints()
    {
        // §4.1: "an explicit area that is mostly empty still produces its full page grid (pages may
        // be blank)", at the limit where "mostly" is "entirely". Every other §4.1 test here puts a
        // cell on the sheet, so none of them shows that §4.2's zero-page arm is never reached.
        DefinedName[] names =
        [
            new DefinedName(
                DefinedName.PrintArea,
                LocalSheetId: 0,
                "Sheet1!$A$1:$F$40",
                [new NameArea("Sheet1", NameAreaKind.Rectangle, Range("A1", "F40"))]),
        ];

        ReportBuilder builder = LayoutReport.Builder();
        SheetPrintRegions regions = Run(Of([]), builder, names);

        regions.Source.ShouldBe(PrintRegionSource.PrintArea);
        regions.Printed.ShouldBeTrue("blank pages are faithful");
        regions.Areas.ShouldBe([Range("A1", "F40")]);

        CompatibilityReport report = LayoutReport.Seal(builder);
        report.Warnings.ShouldBeEmpty("W3021 is §4.2's, and §4.2 was not reached");
        report.Feature(Features.F_LAY_UsedRange, FeatureStatus.Rendered).ShouldBeNull();

        // The control: the same empty sheet with the name taken away is §4.2's zero-page arm.
        ReportBuilder bare = LayoutReport.Builder();
        Run(Of([]), bare).Printed.ShouldBeFalse();
        LayoutReport.Seal(bare).Warnings(LayoutWarnings.SheetHasNoPrintableContent).ShouldHaveSingleItem();
    }

    [Fact]
    public void A_whole_column_area_over_a_sheet_with_nothing_on_it_prints_nothing_and_says_so()
    {
        // §4.1's whole-axis rule over nothing, measured: Excel prints no page for `$A:$A` on an empty
        // sheet, and none for whole columns past the content or before it.
        //
        // It is the exact opposite of the rectangle above, which is the point of putting the two
        // side by side: `$A$1:$F$40` over the same empty sheet prints forty blank rows, because
        // those rows are what the producer wrote. `$A:$H` over it prints nothing, because they are
        // not.
        DefinedName[] names = [WholeColumnArea("Bare!$A:$H", first: 1, last: 8)];

        ReportBuilder builder = LayoutReport.Builder();
        SheetPrintRegions regions = Run(Of([], name: "Bare"), builder, names);

        regions.Source.ShouldBe(PrintRegionSource.PrintArea);
        regions.Areas.ShouldBeEmpty();
        regions.Printed.ShouldBeFalse();

        CompatibilityReport report = LayoutReport.Seal(builder);

        // W3021, once, at the sheet — the state it already describes, reached because the sheet has
        // no cells for the filled-in axis to meet rather than none §4.2 counts as significant.
        ReportWarning warning = report.Warnings(LayoutWarnings.SheetHasNoPrintableContent).ShouldHaveSingleItem();
        warning.Severity.ShouldBe(WarningSeverity.Info);
        warning.Message.ShouldBe("Sheet 'Bare' has no printable content; skipped");
        warning.Location.ShouldBe(ReportLocation.ForSheet("Bare"));

        // The occurrence says where §4.1 was applied: at the SHEET, since there is no rectangle, and
        // `rendered`, since Excel prints nothing there either.
        FeatureEntry entry = report.Feature(Features.F_LAY_PrintArea, FeatureStatus.Rendered).ShouldNotBeNull();
        entry.Count.ShouldBe(1);
        entry.Locations.ShouldBe([ReportLocation.ForSheet("Bare")]);

        // §4.2 was not reached, so its own entry is absent: the sheet printed nothing under §4.1's
        // rule and not because a used-range trim came back empty.
        report.Feature(Features.F_LAY_UsedRange, FeatureStatus.Rendered).ShouldBeNull();
    }

    [Fact]
    public void Every_member_of_a_union_with_nothing_in_it_is_recorded_and_the_sheet_warns_once()
    {
        // The count is per member and the warning is per sheet, which is the pair a single-member
        // case cannot separate: a warning raised inside the loop would be three here, and an
        // occurrence raised outside it would be one.
        DefinedName name = WholeColumnArea("Bare!$A:$A,Bare!$B:$B,Bare!$C:$C", first: 1, last: 1) with
        {
            Areas =
            [
                new NameArea("Bare", NameAreaKind.ColumnRange, Range("A1", "A1048576")),
                new NameArea("Bare", NameAreaKind.ColumnRange, Range("B1", "B1048576")),
                new NameArea("Bare", NameAreaKind.RowRange, Range("A3", "XFD9")),
            ],
        };

        ReportBuilder builder = LayoutReport.Builder();
        Run(Of([], name: "Bare"), builder, [name]).Printed.ShouldBeFalse();

        CompatibilityReport report = LayoutReport.Seal(builder);
        report.Feature(Features.F_LAY_PrintArea, FeatureStatus.Rendered)!.Count.ShouldBe(3);
        report.Warnings(LayoutWarnings.SheetHasNoPrintableContent).ShouldHaveSingleItem();
    }

    [Fact]
    public void A_surviving_member_keeps_the_sheet_printing_and_the_empty_one_still_records()
    {
        // The mixed union, which is the only shape that separates "this member printed nothing" from
        // "this sheet printed nothing". A rectangle is never trimmed, so it survives on a sheet where
        // every whole-column member comes to nothing — and then W3021 must NOT be raised.
        var name = new DefinedName(
            DefinedName.PrintArea,
            LocalSheetId: 0,
            "Bare!$A:$H,Bare!$A$1:$B$2",
            [
                new NameArea("Bare", NameAreaKind.ColumnRange, Range("A1", "H1048576")),
                new NameArea("Bare", NameAreaKind.Rectangle, Range("A1", "B2")),
            ]);

        ReportBuilder builder = LayoutReport.Builder();
        SheetPrintRegions regions = Run(Of([], name: "Bare"), builder, [name]);

        regions.Printed.ShouldBeTrue();
        regions.Areas.ShouldBe([Range("A1", "B2")]);

        CompatibilityReport report = LayoutReport.Seal(builder);
        report.Warnings.ShouldBeEmpty("the sheet prints, so W3021's sentence is false of it");
        report.Feature(Features.F_LAY_PrintArea, FeatureStatus.Rendered)!.Locations
            .ShouldBe([ReportLocation.ForSheet("Bare"), ReportLocation.ForCell("Bare", "A1:B2")], ignoreOrder: true);
    }

    /// <summary>
    /// §4.1: a print area with a rectangle of another sheet in it is no print area, and Excel prints what is on the
    /// sheet (measured with one rectangle of another sheet, with one before and one behind a rectangle of its own, and
    /// with a sheet that the workbook does not have).
    /// </summary>
    [Theory]
    [InlineData("Other")]
    [InlineData("Other", "Sheet1")]
    [InlineData("Sheet1", "Other")]
    public void An_area_of_another_sheet_leaves_the_sheet_without_a_print_area(params string[] sheets)
    {
        Sheet sheet = Of([PlainRow(1, TestSheets.Text("A1", "x")), PlainRow(9, TestSheets.Text("C9", "x"))]);
        DefinedName name = new(DefinedName.PrintArea, LocalSheetId: 0, "the text", [.. sheets.Select(static on => new NameArea(on, NameAreaKind.Rectangle, Range("A1", "B2")))]);
        ReportBuilder builder = LayoutReport.Builder();

        SheetPrintRegions regions = Run(sheet, builder, [name]);

        regions.Source.ShouldBe(PrintRegionSource.UsedRange);
        regions.Areas.ShouldBe([Range("A1", "C9")]);
        CompatibilityReport report = LayoutReport.Seal(builder);
        report.Warnings(LayoutWarnings.InvalidPrintArea).ShouldHaveSingleItem().Message.ShouldBe("The print area is no plain range of this sheet and was not used; used range substituted");
        report.Feature(Features.F_LAY_PrintArea, FeatureStatus.Approximated).ShouldBeNull();
        report.Feature(Features.F_LAY_PrintArea, FeatureStatus.Rendered)!.Locations.ShouldBe([ReportLocation.ForSheet("Sheet1")]);
    }

    /// <summary>The sheet's name is compared as Excel compares names: without regard to large and small letters.</summary>
    [Fact]
    public void An_area_that_writes_the_sheets_name_in_other_letters_is_the_sheets_own() =>
        Run(
            Of([PlainRow(9, TestSheets.Text("C9", "x"))]),
            LayoutReport.Builder(),
            [new(DefinedName.PrintArea, LocalSheetId: 0, "SHEET1!$A$1:$B$2", [new NameArea("SHEET1", NameAreaKind.Rectangle, Range("A1", "B2"))])])
            .Areas.ShouldBe([Range("A1", "B2")]);

    [Theory]
    [InlineData(1, 3, "A1:C40")]
    [InlineData(1, 8, "A1:H43")]
    [InlineData(2, 2, "B1:B5")]
    [InlineData(6, 7, "F1:G12")]
    [InlineData(5, 5, null)]
    [InlineData(20, 26, null)]
    public void A_whole_column_area_begins_at_row_1_and_ends_with_the_content_of_its_own_columns(
        int first, int last, string? expected)
    {
        // Measured, each on its own workbook: the rows run from 1 to the last cell that counts in the
        // area's columns — a value further down beside them adds nothing (`$A:$B` stops at A5 beside a
        // value in D40), a merged range counts where it reaches into them, and hidden or merely styled
        // cells do not count, as in §4.2. The columns are the name's own and stay, empty ones too. An
        // area with nothing in its columns prints nothing.
        Sheet sheet = Of(
            [
                PlainRow(5, TestSheets.Text("B5", "x")),
                PlainRow(10, TestSheets.Text("F10", "x")),
                PlainRow(40, TestSheets.Text("C40", "x")),
                PlainRow(43, TestSheets.Text("H43", "x")),
                PlainRow(50, Blank("A50", FontOnlyXf)),
                HiddenRow(60, TestSheets.Text("A60", "x")),
            ],
            merges: [Range("F10", "G12")]);

        SheetPrintRegions regions = Run(sheet, LayoutReport.Builder(), [WholeColumnArea("Sheet1!$A:$Z", first, last)]);

        regions.Areas.ShouldBe(expected is null ? [] : [Range(expected.Split(':')[0], expected.Split(':')[1])]);
    }

    [Theory]
    [InlineData(2, 6, "A2:D6")]
    [InlineData(9, 12, null)]
    public void A_whole_row_area_begins_at_column_A_and_ends_with_the_content_of_its_own_rows(
        int first, int last, string? expected)
    {
        // The same rule transposed, and measured as well: `$2:$6` over a value in D4 prints A2:D6.
        DefinedName name = new(
            DefinedName.PrintArea,
            LocalSheetId: 0,
            "Sheet1!$2:$6",
            [
                new NameArea(
                    "Sheet1",
                    NameAreaKind.RowRange,
                    new CellRange(new CellRef(first, 1), new CellRef(last, CellRef.MaxColumn))),
            ]);
        Sheet sheet = Of([PlainRow(4, TestSheets.Text("D4", "x")), PlainRow(20, TestSheets.Text("H20", "x"))]);

        SheetPrintRegions regions = Run(sheet, LayoutReport.Builder(), [name]);

        regions.Areas.ShouldBe(expected is null ? [] : [Range(expected.Split(':')[0], expected.Split(':')[1])]);
    }

    [Theory]
    [InlineData("A1", "E1048576", "A1:E32")]
    [InlineData("C1", "D1048576", "C1:D20")]
    [InlineData("F1", "G1048576", null)]
    [InlineData("A1", "XFD20", "A1:E20")]
    [InlineData("A33", "XFD40", null)]
    [InlineData("A1", "E1048575", "A1:E1048575")]
    [InlineData("A2", "E1048576", "A2:E1048576")]
    [InlineData("A1", "XFC20", "A1:XFC20")]
    [InlineData("B1", "XFD20", "B1:XFD20")]
    public void A_rectangle_over_all_rows_is_whole_columns_and_one_row_short_of_them_it_is_not(
        string from, string to, string? expected)
    {
        // Measured, each beside a value in XFD1048576: Excel stores `$A:$E` for `$A$1:$E$1048576` and prints it
        // to the end of its content, and all columns are whole rows in the same way. One row or one column short
        // it is a rectangle like any other and every page of it is printed, 20,165 of them.
        Sheet sheet = Of(
        [
            PlainRow(20, TestSheets.Text("C20", "x"), TestSheets.Text("E20", "x")),
            PlainRow(32, TestSheets.Text("A32", "x")),
            PlainRow(CellRef.MaxRow, TestSheets.Text("XFD1048576", "x")),
        ]);

        SheetPrintRegions regions = Run(sheet, LayoutReport.Builder(), [RectangleArea(Range(from, to))]);

        regions.Source.ShouldBe(PrintRegionSource.PrintArea);
        regions.Areas.ShouldBe(expected is null ? [] : [Range(expected.Split(':')[0], expected.Split(':')[1])]);
    }

    [Theory]
    [InlineData(NameAreaKind.Rectangle)]
    [InlineData(NameAreaKind.ColumnRange)]
    [InlineData(NameAreaKind.RowRange)]
    public void The_whole_sheet_as_a_print_area_is_the_automatic_range(NameAreaKind kind)
    {
        // Measured: `$A$1:$XFD$1048576`, `$A:$XFD` and `$1:$1048576` print what the sheet prints without an area.
        DefinedName whole = RectangleArea(Range("A1", "XFD1048576"), kind);
        Sheet sheet = Of([PlainRow(3, TestSheets.Text("C3", "x")), PlainRow(9, Blank("H9", FontOnlyXf))]);

        SheetPrintRegions regions = Run(sheet, LayoutReport.Builder(), [whole]);
        regions.Source.ShouldBe(PrintRegionSource.UsedRange);
        regions.Areas.ShouldBe([Range("A1", "C3")]);
        regions.Areas.ShouldBe(Run(sheet, LayoutReport.Builder()).Areas);

        // And nothing on an empty sheet, which is said.
        ReportBuilder bare = LayoutReport.Builder();
        Run(Of([], name: "Bare"), bare, [whole]).Printed.ShouldBeFalse();
        LayoutReport.Seal(bare).Warnings(LayoutWarnings.SheetHasNoPrintableContent).ShouldHaveSingleItem();
    }

    /// <summary>A sheet-scoped <c>_xlnm.Print_Area</c> of one member, as FS-01 §4.6 resolves it.</summary>
    private static DefinedName RectangleArea(CellRange range, NameAreaKind kind = NameAreaKind.Rectangle) => new(
        DefinedName.PrintArea,
        LocalSheetId: 0,
        "Sheet1!$A$1:$Z$9",
        [new NameArea("Sheet1", kind, range)]);

    /// <summary>A sheet-scoped <c>_xlnm.Print_Area</c> of one whole-column member, as FS-01 §4.6 resolves it.</summary>
    private static DefinedName WholeColumnArea(string text, int first, int last) => new(
        DefinedName.PrintArea,
        LocalSheetId: 0,
        text,
        [
            new NameArea(
                text[..text.IndexOf('!', StringComparison.Ordinal)],
                NameAreaKind.ColumnRange,
                new CellRange(new CellRef(1, first), new CellRef(CellRef.MaxRow, last))),
        ]);

    [Fact]
    public void A_one_cell_rectangle_is_reported_as_a_single_reference()
    {
        // FS-09 §2's `ref`: `B7` for one cell, `A1:C30` otherwise. Nothing else on this class reads
        // a location back off a one-cell rectangle, and both committed fixtures are wide — so a
        // Describe that always wrote the colon form would satisfy every other assertion we have.
        ReportBuilder one = LayoutReport.Builder();
        Run(Of([PlainRow(1, TestSheets.Text("A1", "x"))]), one);
        LayoutReport.Seal(one).Feature(Features.F_LAY_UsedRange, FeatureStatus.Rendered).ShouldNotBeNull()
            .Locations.ShouldBe([ReportLocation.ForCell("Sheet1", "A1")]);

        // The A/B: one more cell, and the same helper writes the range form.
        ReportBuilder two = LayoutReport.Builder();
        Run(Of([PlainRow(7, TestSheets.Text("B7", "x")), PlainRow(9, TestSheets.Text("C9", "x"))]), two);
        LayoutReport.Seal(two).Feature(Features.F_LAY_UsedRange, FeatureStatus.Rendered).ShouldNotBeNull()
            .Locations.ShouldBe([ReportLocation.ForCell("Sheet1", "A1:C9")]);

        // And a one-cell explicit area, which reaches the same helper down §4.1's arm.
        DefinedName[] names =
        [
            new DefinedName(
                DefinedName.PrintArea,
                LocalSheetId: 0,
                "Sheet1!$K$3",
                [new NameArea("Sheet1", NameAreaKind.Rectangle, Range("K3", "K3"))]),
        ];

        ReportBuilder area = LayoutReport.Builder();
        Run(Of([PlainRow(7, TestSheets.Text("B7", "x"))]), area, names);
        LayoutReport.Seal(area).Feature(Features.F_LAY_PrintArea, FeatureStatus.Rendered).ShouldNotBeNull()
            .Locations.ShouldBe([ReportLocation.ForCell("Sheet1", "K3")]);
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    public void Deciding_under_any_current_culture_changes_nothing(string culture)
    {
        // FS-03 §1's "no locale" (RENDLIO002), against the host rather than the clock — the sibling
        // of the double-run diff above. Both places this module turns something into a string are
        // pinned to the invariant culture at their source (CellRef.ToA1, WarningMessageTable.
        // Format), so this holds them there rather than reporting a defect: de-DE groups digits
        // with a stop, ar-SA can select Arabic-Indic ones, and tr-TR is what a name match that
        // stopped being ordinal would fail under.
        string invariant = Decide();

        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Decide().ShouldBe(invariant);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>
    /// Rows 1–9 over columns A–I, every cell present and none significant but the one named.
    /// </summary>
    /// <param name="significant">The A1 address of the one cell that carries characters.</param>
    /// <returns>The rows.</returns>
    private static List<Row> Grid(string significant)
    {
        List<Row> rows = new(9);
        for (int row1 = 1; row1 <= 9; row1++)
        {
            var cells = new Cell[9];
            for (int column1 = 1; column1 <= 9; column1++)
            {
                string a1 = new CellRef(row1, column1).ToA1();
                cells[column1 - 1] = string.Equals(a1, significant, StringComparison.Ordinal)
                    ? TestSheets.Text(a1, "x")
                    : Blank(a1, 0);
            }

            rows.Add(PlainRow(row1, cells));
        }

        return rows;
    }

    /// <summary>
    /// Every arm of §4 with something to print, as one string: the rectangles decided and the
    /// report written, over both committed fixtures and the W3006 fallback.
    /// </summary>
    /// <remarks>
    /// The last sheet is one cell at <c>XFD1048576</c> — the largest reference the grid has — so
    /// the row number the location carries is wide enough for a thousands separator to show in it.
    /// </remarks>
    /// <returns>The description.</returns>
    private static string Decide()
    {
        ReportBuilder report = LayoutReport.Builder();
        List<string> decided = [];

        foreach (string fixture in LayoutFixtures.All)
        {
            // Every sheet of every fixture, because LAY/print-area-whole-column declares two and its
            // second one is the §4.1 arm the first cannot reach — a row range, whose columns are the
            // ones the used range decides.
            foreach (Sheet sheet in LayoutFixtures.Worksheets(fixture))
            {
                SheetPrintRegions regions = PrintRegions.For(
                    sheet,
                    LayoutFixtures.DefinedNames(fixture),
                    LayoutFixtures.Styles(),
                    NoDrawingFacets.Instance,
                    report);

                decided.Add($"{fixture} {sheet.Name} {regions.Source} " + string.Join(
                    ",",
                    regions.Areas.Select(static area => area.From.ToA1() + ":" + area.To.ToA1())));
            }
        }

        DefinedName[] broken =
        [
            new DefinedName(DefinedName.PrintArea, LocalSheetId: 0, "Sheet1!#REF!", Areas: []),
        ];

        Run(Of([PlainRow(CellRef.MaxRow, TestSheets.Text("XFD1048576", "x"))]), report, broken);

        return string.Join("\n", decided)
            + "\n"
            + CompatibilityReportSerializer.ToJson(LayoutReport.Seal(report));
    }

    /// <summary>The §4.2 rectangle for a sheet, or <see langword="null"/> when it prints nothing.</summary>
    private static CellRange? Box(
        Sheet sheet,
        StyleTable? styles = null)
    {
        SheetPrintRegions regions = PrintRegions.For(
            sheet,
            [],
            styles ?? Table,
            NoDrawingFacets.Instance,
            LayoutReport.Builder());

        return regions.Areas.Count == 0 ? null : regions.Areas.ShouldHaveSingleItem();
    }

    private static SheetPrintRegions Run(
        Sheet sheet,
        ReportBuilder report,
        IReadOnlyList<DefinedName>? names = null,
        IDrawingFacets? drawings = null) =>
        PrintRegions.For(
            sheet,
            names ?? [],
            Table,
            drawings ?? NoDrawingFacets.Instance,
            report);

    /// <summary>A §4.2(e) seam that anchors fixed rectangles.</summary>
    private sealed class AnchoredRange(params CellRange[] anchored) : IDrawingFacets
    {
        public IReadOnlyList<AnchoredBlock> AnchoredBlocks(Sheet sheet)
        {
            ArgumentNullException.ThrowIfNull(sheet);
            return [.. anchored.Select(static cells => new AnchoredBlock(cells))];
        }
    }
}
