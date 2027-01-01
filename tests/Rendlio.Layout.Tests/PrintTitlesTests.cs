using Rendlio.Model;
using Rendlio.Report;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>FS-03 §6.1's resolution of <c>_xlnm.Print_Titles</c> into the bands pagination repeats.</summary>
public sealed class PrintTitlesTests
{
    [Fact]
    public void A_sheet_with_no_titles_repeats_nothing_and_records_nothing()
    {
        ReportBuilder builder = LayoutReport.Builder();

        var titles = PrintTitles.Resolve(Of(), [], builder);

        titles.ShouldBeSameAs(PrintTitles.None);
        titles.Rows.ShouldBeNull();
        titles.Columns.ShouldBeNull();
        LayoutReport.Seal(builder).Features.ShouldBeEmpty();
    }

    [Fact]
    public void A_row_range_becomes_the_title_rows_and_is_recorded_at_its_rectangle()
    {
        ReportBuilder builder = LayoutReport.Builder();

        var titles = PrintTitles.Resolve(Of(), [Titles(rows: (1, 2))], builder);

        titles.Rows.ShouldBe(new PageBand(1, 2));
        titles.Columns.ShouldBeNull();

        FeatureEntry entry = LayoutReport.Seal(builder).Feature(Features.F_LAY_Titles, FeatureStatus.Rendered).ShouldNotBeNull();
        entry.Count.ShouldBe(1);
        entry.Locations.ShouldBe([ReportLocation.ForCell("Sheet1", "A1:XFD2")]);
        LayoutReport.Seal(builder).Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void A_column_range_becomes_the_title_columns_and_both_together_are_two_occurrences()
    {
        ReportBuilder builder = LayoutReport.Builder();

        var titles = PrintTitles.Resolve(Of(), [Titles(rows: (1, 1), columns: (1, 2))], builder);

        titles.Rows.ShouldBe(new PageBand(1, 1));
        titles.Columns.ShouldBe(new PageBand(1, 2));
        LayoutReport.Seal(builder).Feature(Features.F_LAY_Titles, FeatureStatus.Rendered)!.Count.ShouldBe(2);
    }

    [Fact]
    public void An_invalid_name_raises_W3012_with_the_declared_text_and_ignores_the_titles()
    {
        // §6.1: "Invalid → W3012, titles ignored". A rectangle is not a row range or a column range
        // (FS-01 §4.6), so PrintNames marks the name unresolved and this is where it is reported.
        ReportBuilder builder = LayoutReport.Builder();
        var name = new DefinedName(
            DefinedName.PrintTitles,
            LocalSheetId: 0,
            "Sheet1!$A$1:$B$2",
            [new NameArea("Sheet1", NameAreaKind.Rectangle, Range("A1", "B2"))]);

        var titles = PrintTitles.Resolve(Of(), [name], builder);
        CompatibilityReport report = LayoutReport.Seal(builder);

        titles.ShouldBeSameAs(PrintTitles.None);
        ReportWarning warning = report.Warnings.ShouldHaveSingleItem();
        warning.Code.ShouldBe(LayoutWarnings.InvalidPrintTitles);
        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Message.ShouldBe("The print titles are no range of whole rows and columns of this sheet; ignored");
        warning.Location.ShouldBe(ReportLocation.ForSheet("Sheet1"));

        FeatureEntry entry = report.Feature(Features.F_LAY_Titles, FeatureStatus.Approximated).ShouldNotBeNull();
        entry.Count.ShouldBe(1);
        entry.Detail.ShouldBe(PrintTitles.InvalidTitlesDetail);
        report.Feature(Features.F_LAY_Titles, FeatureStatus.Rendered).ShouldBeNull();
    }

    [Fact]
    public void A_name_whose_text_failed_the_grammar_is_invalid_too()
    {
        ReportBuilder builder = LayoutReport.Builder();
        var name = new DefinedName(DefinedName.PrintTitles, LocalSheetId: 0, "Sheet1!#REF!", Areas: []);

        PrintTitles.Resolve(Of(), [name], builder).ShouldBeSameAs(PrintTitles.None);
        LayoutReport.Seal(builder).Warnings.ShouldHaveSingleItem().Message
            .ShouldBe("The print titles are no range of whole rows and columns of this sheet; ignored");
    }

    [Fact]
    public void Only_the_name_scoped_to_this_sheet_is_read()
    {
        // FS-01 §4.6 makes both built-ins sheet-scoped; a workbook-scoped one, or one scoped to
        // another sheet, is not this sheet's titles.
        ReportBuilder builder = LayoutReport.Builder();
        DefinedName workbookScoped = Titles(rows: (1, 2)) with { LocalSheetId = null };
        DefinedName otherSheet = Titles(rows: (1, 2)) with { LocalSheetId = 3 };

        PrintTitles.Resolve(Of(), [workbookScoped, otherSheet], builder).ShouldBeSameAs(PrintTitles.None);
        LayoutReport.Seal(builder).Features.ShouldBeEmpty();
    }

    /// <summary>Excel's PDF of a sheet that repeats every row or every column has no page: here it prints without them, and the report says so.</summary>
    [Fact]
    public void Titles_that_are_the_whole_sheet_are_not_repeated_and_told()
    {
        ReportBuilder builder = LayoutReport.Builder();

        PrintTitles.Resolve(Of(), [Titles(rows: (1, CellRef.MaxRow))], builder).ShouldBe(PrintTitles.None);
        PrintTitles.Resolve(Of(), [Titles(rows: (1, 2), columns: (1, CellRef.MaxColumn))], builder)
            .ShouldBe(new PrintTitles(new PageBand(1, 2), Columns: null));
        PrintTitles.Resolve(Of(), [Titles(rows: (2, CellRef.MaxRow))], LayoutReport.Builder()).Rows.ShouldBe(new PageBand(2, CellRef.MaxRow));

        FeatureEntry entry = LayoutReport.Seal(builder).Feature(Features.F_LAY_Titles, FeatureStatus.Approximated).ShouldNotBeNull();
        entry.Count.ShouldBe(2);
        entry.Detail.ShouldBe(PrintTitles.EverythingRepeatedDetail);
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        Should.Throw<ArgumentNullException>(() => PrintTitles.Resolve(null!, [], LayoutReport.Builder()));
        Should.Throw<ArgumentNullException>(() => PrintTitles.Resolve(Of(), null!, LayoutReport.Builder()));
        Should.Throw<ArgumentNullException>(() => PrintTitles.Resolve(Of(), [], null!));
    }

    /// <summary>A sheet-scoped <c>_xlnm.Print_Titles</c> for sheet 0, as FS-01 §4.6 would parse it.</summary>
    private static DefinedName Titles((int First, int Last)? rows = null, (int First, int Last)? columns = null)
    {
        List<string> texts = [];
        List<NameArea> areas = [];
        if (rows is { } r)
        {
            texts.Add($"Sheet1!${r.First}:${r.Last}");
            areas.Add(new NameArea("Sheet1", NameAreaKind.RowRange, new CellRange(new CellRef(r.First, 1), new CellRef(r.Last, CellRef.MaxColumn))));
        }

        if (columns is { } c)
        {
            texts.Add($"Sheet1!${new CellRef(1, c.First).ToA1()[..^1]}:${new CellRef(1, c.Last).ToA1()[..^1]}");
            areas.Add(new NameArea("Sheet1", NameAreaKind.ColumnRange, new CellRange(new CellRef(1, c.First), new CellRef(CellRef.MaxRow, c.Last))));
        }

        return new DefinedName(DefinedName.PrintTitles, LocalSheetId: 0, string.Join(',', texts), areas);
    }
}
