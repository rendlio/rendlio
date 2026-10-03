namespace Rendlio.Model.Tests;

/// <summary>
/// FS-01 §4.6's two interpretations of the print built-ins, resolved out of a workbook's
/// defined-name list: <c>Print_Area</c> as a list of rectangles and <c>Print_Titles</c> as at most
/// one row range and one column range, in either order.
/// </summary>
public sealed class PrintNamesTests
{
    private const string Sheet = "S";

    [Fact]
    public void A_sheet_with_no_names_has_no_print_names()
    {
        var print = PrintNames.For([], 0);

        print.Area.ShouldBeEmpty();
        print.TitleRows.ShouldBeNull();
        print.TitleColumns.ShouldBeNull();
        print.AreaUnresolved.ShouldBeFalse();
        print.TitlesUnresolved.ShouldBeFalse();
        print.ShouldBe(PrintNames.None);
    }

    [Fact]
    public void A_print_area_union_stays_in_the_order_written()
    {
        var print = PrintNames.For(
            [Name(DefinedName.PrintArea, 0, Rect(1, 1, 40, 6), Rect(1, 8, 40, 13))],
            0);

        // "union = multiple print areas, each paginated separately by the layout module".
        print.Area.Select(static area => area.Range.From.Col1).ShouldBe([1, 8]);
        print.AreaUnresolved.ShouldBeFalse();
    }

    [Fact]
    public void Titles_resolve_with_the_rows_written_first()
    {
        var print = PrintNames.For([Name(DefinedName.PrintTitles, 0, Rows(1, 2), Columns(1, 2))], 0);

        print.TitleRows.ShouldNotBeNull().Kind.ShouldBe(NameAreaKind.RowRange);
        print.TitleColumns.ShouldNotBeNull().Kind.ShouldBe(NameAreaKind.ColumnRange);
        print.TitlesUnresolved.ShouldBeFalse();
    }

    [Fact]
    public void Titles_resolve_with_the_columns_written_first()
    {
        var print = PrintNames.For([Name(DefinedName.PrintTitles, 0, Columns(1, 2), Rows(1, 2))], 0);

        print.TitleRows.ShouldNotBeNull().Range.From.Row1.ShouldBe(1);
        print.TitleColumns.ShouldNotBeNull().Range.To.Col1.ShouldBe(2);
        print.TitlesUnresolved.ShouldBeFalse();
    }

    [Fact]
    public void Titles_may_hold_only_rows()
    {
        var print = PrintNames.For([Name(DefinedName.PrintTitles, 0, Rows(3, 3))], 0);

        print.TitleRows.ShouldNotBeNull();
        print.TitleColumns.ShouldBeNull();
        print.TitlesUnresolved.ShouldBeFalse();
    }

    [Fact]
    public void A_second_row_range_leaves_the_titles_unresolved()
    {
        var print = PrintNames.For([Name(DefinedName.PrintTitles, 0, Rows(1, 2), Rows(5, 6))], 0);

        // "At most one row range and one column range" — a second of either kind is not a shape
        // this rule describes, so nothing is taken from the name rather than a subset guessed at.
        print.TitleRows.ShouldBeNull();
        print.TitleColumns.ShouldBeNull();
        print.TitlesUnresolved.ShouldBeTrue();
    }

    [Fact]
    public void A_rectangle_leaves_the_titles_unresolved()
    {
        var print = PrintNames.For([Name(DefinedName.PrintTitles, 0, Rect(1, 1, 2, 2))], 0);

        print.TitlesUnresolved.ShouldBeTrue();
    }

    [Fact]
    public void Titles_whose_text_failed_the_grammar_are_unresolved()
    {
        var print = PrintNames.For([new DefinedName(DefinedName.PrintTitles, 0, "OFFSET(S!$A$1,0,0,2,2)", [])], 0);

        // As unresolved as a well-formed union of the wrong shape: FS-01 has already reported the
        // name (W1023), and the flag is what lets FS-03 §6.1 take its own W3012 path.
        print.TitlesUnresolved.ShouldBeTrue();
    }

    [Fact]
    public void A_print_area_whose_text_failed_the_grammar_is_flagged_unresolved()
    {
        var print = PrintNames.For([new DefinedName(DefinedName.PrintArea, 0, "#REF!", [])], 0);

        print.Area.ShouldBeEmpty();

        // The distinction FS-03 §4.1 needs: "no print area" trims the used range silently, while
        // "a print area Rendlio could not read" is its W3006.
        print.AreaUnresolved.ShouldBeTrue();
    }

    [Fact]
    public void A_workbook_scoped_print_area_is_not_a_sheets_print_area()
    {
        var print = PrintNames.For([Name(DefinedName.PrintArea, null, Rect(1, 1, 2, 2))], 0);

        // §4.6: both built-ins are "always sheet-scoped via @localSheetId", and FS-03 §4.1 looks
        // for the one "with matching @localSheetId". A workbook-scoped one is on the model and is
        // still not a print area — and, having never been offered, is not unresolved either.
        print.Area.ShouldBeEmpty();
        print.AreaUnresolved.ShouldBeFalse();
    }

    [Fact]
    public void Names_scoped_to_another_sheet_are_not_consulted()
    {
        IReadOnlyList<DefinedName> names =
        [
            Name(DefinedName.PrintArea, 0, Rect(1, 1, 2, 2)),
            Name(DefinedName.PrintArea, 1, Rect(5, 5, 6, 6)),
        ];

        PrintNames.For(names, 1).Area.ShouldHaveSingleItem().Range.From.ShouldBe(new CellRef(5, 5));
    }

    [Fact]
    public void A_duplicate_built_in_loses_to_the_first_in_document_order()
    {
        IReadOnlyList<DefinedName> names =
        [
            Name(DefinedName.PrintArea, 0, Rect(1, 1, 2, 2)),
            Name(DefinedName.PrintArea, 0, Rect(9, 9, 10, 10)),
        ];

        // The format admits one. Preferring the first is the only choice that does not let a later
        // duplicate overwrite what the file opened with.
        PrintNames.For(names, 0).Area.ShouldHaveSingleItem().Range.From.ShouldBe(new CellRef(1, 1));
    }

    [Fact]
    public void The_filter_database_name_contributes_nothing()
    {
        var print = PrintNames.For([Name(DefinedName.FilterDatabase, 0, Rect(2, 2, 10, 4))], 0);

        // §4.6: "recorded and ignored".
        print.ShouldBe(PrintNames.None);
    }

    [Fact]
    public void A_case_variant_of_a_built_in_name_is_not_that_built_in()
    {
        var print = PrintNames.For([Name("_xlnm.print_area", 0, Rect(1, 1, 2, 2))], 0);

        // Ordinal: the built-ins are a fixed spelling the producer either wrote or did not, and
        // guessing at a near-miss would apply a print area the file never declared.
        print.Area.ShouldBeEmpty();
        print.AreaUnresolved.ShouldBeFalse();
    }

    [Fact]
    public void A_null_name_list_is_refused()
    {
        Should.Throw<ArgumentNullException>(() => PrintNames.For(null!, 0));
    }

    private static DefinedName Name(string name, int? localSheetId, params NameArea[] areas) =>
        new(name, localSheetId, "(built by the test)", areas);

    private static NameArea Rect(int fromRow, int fromColumn, int toRow, int toColumn) => new(
        Sheet,
        NameAreaKind.Rectangle,
        new CellRange(new CellRef(fromRow, fromColumn), new CellRef(toRow, toColumn)));

    private static NameArea Rows(int from, int to) => new(
        Sheet,
        NameAreaKind.RowRange,
        new CellRange(new CellRef(from, 1), new CellRef(to, CellRef.MaxColumn)));

    private static NameArea Columns(int from, int to) => new(
        Sheet,
        NameAreaKind.ColumnRange,
        new CellRange(new CellRef(1, from), new CellRef(CellRef.MaxRow, to)));
}
