using Rendlio.Model;
using Rendlio.Report;
using Rendlio.Text;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="HeaderFooterVariants"/> against FS-03 §11.3: the logical counter across a print job,
/// its restart at a sheet's <c>firstPageNumber</c>, and the per-page choice between the three pairs.
/// </summary>
public sealed class HeaderFooterVariantsTests
{
    private const string Fs03 = "docs/FS/FS-03-layout-print.md";

    private static ResolvedFont Face => MdwCalibrationTests.Font(requested: "Calibri", used: "Carlito");

    [Fact]
    public void Logical_numbers_run_1_to_N_across_every_printed_sheet_in_order()
    {
        // §11.3: "Logical page numbers run 1..N across the whole print job (all printed sheets, in
        // output order)". Three pages, then two, then one: 1..6.
        IReadOnlyList<IReadOnlyList<int>> numbers = HeaderFooterVariants.LogicalNumbers(
            [Paginate(Sheet("A", rows: 120)), Paginate(Sheet("B", rows: 60)), Paginate(Sheet("C", rows: 1))]);

        numbers.Select(static sheet => sheet.ToArray()).ShouldBe([[1, 2, 3], [4, 5], [6]]);
    }

    [Fact]
    public void A_sheet_with_useFirstPageNumber_restarts_the_counter_and_later_sheets_continue_from_it()
    {
        // §11.3: "A sheet with useFirstPageNumber=1 restarts the counter at its firstPageNumber for
        // its first page; subsequent sheets continue from wherever the counter is."
        IReadOnlyList<IReadOnlyList<int>> numbers = HeaderFooterVariants.LogicalNumbers(
        [
            Paginate(Sheet("A", rows: 120)),
            Paginate(Sheet("B", rows: 60, firstPageNumber: 10)),
            Paginate(Sheet("C", rows: 60)),
        ]);

        numbers.Select(static sheet => sheet.ToArray()).ShouldBe([[1, 2, 3], [10, 11], [12, 13]]);
    }

    [Fact]
    public void A_stated_firstPageNumber_is_inert_while_useFirstPageNumber_is_clear()
    {
        IReadOnlyList<IReadOnlyList<int>> numbers = HeaderFooterVariants.LogicalNumbers(
            [Paginate(Sheet("A", rows: 1)), Paginate(Sheet("B", rows: 1, firstPageNumber: 10, useFirstPageNumber: false))]);

        numbers.Select(static sheet => sheet.ToArray()).ShouldBe([[1], [2]]);
    }

    [Fact]
    public void A_sheet_that_prints_nothing_neither_takes_nor_moves_the_counter()
    {
        // A sheet with no pages has no first page to restart at, so even its useFirstPageNumber
        // moves nothing: the next sheet continues from where the last printed one left off.
        SheetPages empty = Paginate(Of([PlainRow(3, Blank("C3", 0))], name: "Empty", index: 1) with
        {
            Print = PageSetupRun.Print(PageSetupRun.EmptyPageSetup with { FirstPageNumber = 50, UseFirstPageNumber = true }),
        });
        empty.PageCount.ShouldBe(0);

        IReadOnlyList<IReadOnlyList<int>> numbers = HeaderFooterVariants.LogicalNumbers(
            [Paginate(Sheet("A", rows: 60)), empty, Paginate(Sheet("C", rows: 1))]);

        numbers.Select(static sheet => sheet.ToArray()).ShouldBe([[1, 2], [], [3]]);
    }

    [Fact]
    public void A_counter_near_the_int_range_clamps_rather_than_wrapping()
    {
        IReadOnlyList<IReadOnlyList<int>> numbers = HeaderFooterVariants.LogicalNumbers(
            [Paginate(Sheet("A", rows: 120, firstPageNumber: int.MaxValue - 1))]);

        numbers[0].ShouldBe([int.MaxValue - 1, int.MaxValue, int.MaxValue]);
    }

    [Theory]
    [InlineData(false, false, 1, 1, "Odd")]
    [InlineData(false, false, 2, 2, "Odd")]
    [InlineData(false, false, 1, 10, "Odd")]
    [InlineData(true, false, 1, 1, "First")]
    [InlineData(true, false, 2, 2, "Odd")]
    [InlineData(true, false, 1, 10, "First")]
    [InlineData(false, true, 1, 1, "Odd")]
    [InlineData(false, true, 1, 10, "Even")]
    [InlineData(false, true, 2, 2, "Even")]
    [InlineData(false, true, 3, 3, "Odd")]
    [InlineData(true, true, 1, 10, "First")]
    [InlineData(true, true, 2, 11, "Odd")]
    [InlineData(true, true, 3, 12, "Even")]
    [InlineData(false, true, 1, 0, "Even")]
    [InlineData(false, true, 1, -3, "Odd")]
    public void The_variant_is_first_for_the_sheets_page_1_else_by_the_logical_numbers_parity(
        bool differentFirst,
        bool differentOddEven,
        int pageInSheet,
        int logical,
        string expected)
    {
        // §11.3's second bullet, row by row. The (false, true, 1, 10) row is the one that separates
        // "logical" from "sheet-relative": the sheet's first page is even.
        HeaderFooterSpec spec = HeaderFooterSpec.Defaults with
        {
            DifferentFirst = differentFirst,
            DifferentOddEven = differentOddEven,
        };

        HeaderFooterVariants.Select(spec, pageInSheet, logical).ShouldBe(Enum.Parse<HeaderFooterVariant>(expected));
    }

    [Fact]
    public void Each_variant_names_its_own_pair_of_strings()
    {
        HeaderFooterSpec spec = new("oh", "of", "eh", "ef", "fh", "ff", true, true, true, true);

        HeaderFooterVariants.Header(spec, HeaderFooterVariant.Odd).ShouldBe("oh");
        HeaderFooterVariants.Footer(spec, HeaderFooterVariant.Odd).ShouldBe("of");
        HeaderFooterVariants.Header(spec, HeaderFooterVariant.Even).ShouldBe("eh");
        HeaderFooterVariants.Footer(spec, HeaderFooterVariant.Even).ShouldBe("ef");
        HeaderFooterVariants.Header(spec, HeaderFooterVariant.First).ShouldBe("fh");
        HeaderFooterVariants.Footer(spec, HeaderFooterVariant.First).ShouldBe("ff");
    }

    [Fact]
    public void Invalid_arguments_are_refused()
    {
        Should.Throw<ArgumentNullException>(() => HeaderFooterVariants.LogicalNumbers(null!));
        Should.Throw<ArgumentNullException>(() => HeaderFooterVariants.Select(null!, 1, 1));
        Should.Throw<ArgumentOutOfRangeException>(() => HeaderFooterVariants.Select(HeaderFooterSpec.Defaults, 0, 1));
        Should.Throw<ArgumentNullException>(() => HeaderFooterVariants.Header(null!, HeaderFooterVariant.Odd));
        Should.Throw<ArgumentNullException>(() => HeaderFooterVariants.Footer(null!, HeaderFooterVariant.Odd));
        Should.Throw<ArgumentOutOfRangeException>(() => HeaderFooterVariants.Header(HeaderFooterSpec.Defaults, (HeaderFooterVariant)9));
        Should.Throw<ArgumentOutOfRangeException>(() => HeaderFooterVariants.Footer(HeaderFooterSpec.Defaults, (HeaderFooterVariant)9));
    }

    [Fact]
    public void Section_11_3_still_states_the_two_rules_this_class_pins()
    {
        string text = RepoPaths.Text(Fs03);

        text.ShouldContain("restarts the counter at its `firstPageNumber` for its first page");
        text.ShouldContain("selects odd/even by the **logical** page number's parity");
        text.ShouldContain("`&N` = the **physical** total page count of the document");
    }

    /// <summary>A Letter-portrait worksheet of <paramref name="rows"/> default rows: 45 rows to a page, 15 pt each.</summary>
    private static Sheet Sheet(string name, int rows, int? firstPageNumber = null, bool useFirstPageNumber = true) =>
        Of([PlainRow(1, TestSheets.Text("A1", "x")), PlainRow(rows, TestSheets.Text("A" + rows, "x"))], name: name) with
        {
            Format = new SheetFormat(DefaultRowHeightPt: 15.0, CustomHeight: false, BaseColumnWidth: null, DefaultColumnWidthChars: null, ZeroHeight: false),
            Print = firstPageNumber is int first
                ? PageSetupRun.Print(PageSetupRun.EmptyPageSetup with { FirstPageNumber = first, UseFirstPageNumber = useFirstPageNumber })
                : null,
        };

    private static SheetPages Paginate(Sheet sheet) => SheetPaginator.Paginate(
        sheet,
        [],
        Styles([Xf()]),
        NoConditionalFormatFacets.Instance,
        Face,
        11.0,
        new ReportBuilder(LayoutEngineRun.Messages),
        LayoutReport.Budget(),
        LayoutReport.Grids(),
        NoAutoHeightCells.Instance);
}
