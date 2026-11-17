using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/titles-repeat</c> — FS-03 §6.1 over one committed workbook: title rows that
/// repeat on the pages after the one that naturally holds them and reduce those pages' body budget,
/// and title columns doing the same for strips.
/// </summary>
/// <remarks>
/// The model is the one FS-01 built from the committed bytes (<see cref="LayoutFixtureRun"/>), and the
/// expected boundaries are §6.1's and §6.3's arithmetic written out in <see cref="PaginationFixtures"/>.
/// </remarks>
public sealed class TitlesRepeatFixtureTests
{
    private const string Fixture = PaginationFixtures.TitlesRepeat;

    [Fact]
    public void Title_rows_repeat_on_pages_two_and_three_and_not_on_the_page_that_holds_them()
    {
        // The fixture table's row: "rows 1–2 repeat on pages 2+; page-1 no duplication".
        SheetPages pages = LayoutEngineRun.Paginate(LayoutFixtureRun.Read(Fixture), "Rows");

        AreaPages area = pages.Areas.ShouldHaveSingleItem();
        area.Rows.LastTitleIndex.ShouldBe(2);
        area.Rows.TitleExtent.ShouldBe(60.0);
        area.ColStrips.ShouldBe([new PageBand(1, 4)]);
        area.RowBands.ShouldBe([new PageBand(1, 46), new PageBand(47, 90), new PageBand(91, 120)]);
        area.Pages.Select(static page => page.Slice.TitleRows).ShouldBe([false, true, true]);
        area.Pages.Select(static page => page.Slice.R1).ShouldBe([1, 47, 91]);
        pages.Titles.Rows.ShouldBe(new PageBand(1, 2));
        pages.Titles.Columns.ShouldBeNull();
    }

    [Fact]
    public void Titles_reduce_the_body_budget_of_the_pages_they_repeat_on()
    {
        // "titles reduce body budget". Band 2 holds rows 47–90 (660 pt): row 91 would make 675,
        // which fits the 733.89 pt body but not the 673.89 left after the 60 pt of titles. So the
        // deduction, and nothing else, is what closed the band at row 90.
        AreaPages area = LayoutEngineRun.Paginate(LayoutFixtureRun.Read(Fixture), "Rows").Areas[0];

        double body = PaginationFixtures.PrintableHeightPt;
        area.Rows.Extent(new PageBand(47, 90)).ShouldBe(660.0, tolerance: 1e-9);
        area.Rows.Extent(new PageBand(47, 91)).ShouldBe(675.0, tolerance: 1e-9);
        (675.0 <= body).ShouldBeTrue();
        (675.0 > body - area.Rows.TitleExtent).ShouldBeTrue();

        // Page 1 pays nothing — its titles are body — and holds 60 + 44 × 15 = 720; page 2's block
        // is the same 720 as titles plus body; page 3 is titles plus the last 30 rows.
        area.Pages.Select(static page => page.BlockHeightPt).ShouldBe([720.0, 720.0, 510.0], tolerance: 1e-9);
        area.Pages.ShouldAllBe(static page => page.OriginXPt == 50.4 && page.OriginYPt == 54.0);
    }

    [Fact]
    public void Title_columns_repeat_on_strips_two_and_three_and_reduce_their_budget_symmetrically()
    {
        // §6.1: "Title columns symmetrically for column strips". Strip 2 holds E–G (326.25): H would
        // make 435, inside the 494.48 pt body and outside the 385.73 left after column A's 108.75.
        SheetPages pages = LayoutEngineRun.Paginate(LayoutFixtureRun.Read(Fixture), "Cols");

        AreaPages area = pages.Areas.ShouldHaveSingleItem();
        area.Columns.LastTitleIndex.ShouldBe(1);
        area.Columns.TitleExtent.ShouldBe(PaginationFixtures.TwentyCharsPt);
        area.ColStrips.ShouldBe([new PageBand(1, 4), new PageBand(5, 7), new PageBand(8, 10)]);
        area.RowBands.ShouldBe([new PageBand(1, 3)]);
        area.Pages.Select(static page => page.Slice.TitleCols).ShouldBe([false, true, true]);
        area.Pages.Select(static page => page.BlockWidthPt).ShouldBe([435.0, 435.0, 435.0], tolerance: 1e-9);

        area.Columns.Extent(new PageBand(5, 8)).ShouldBe(435.0, tolerance: 1e-9);
        (435.0 <= PaginationFixtures.PrintableWidthPt).ShouldBeTrue();
        (435.0 > PaginationFixtures.PrintableWidthPt - area.Columns.TitleExtent).ShouldBeTrue();
    }

    [Fact]
    public void The_engine_emits_six_A4_pages_and_records_the_two_title_ranges_as_rendered()
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);

        run.Parse.ParseReport.Warnings.ShouldBeEmpty();
        run.Result.PageMaps.ShouldBe(
        [
            new SheetPageMap(0, "Rows", Printed: true, PageCount: 3),
            new SheetPageMap(1, "Cols", Printed: true, PageCount: 3),
        ]);
        run.Result.Ir.Pages.Count.ShouldBe(6);
        run.Result.Ir.Pages.ShouldAllBe(static page => Math.Round(page.WidthPt, 2) == 595.28 && Math.Round(page.HeightPt, 2) == 841.89);

        FeatureEntry titles = run.Feature(Features.F_LAY_Titles, FeatureStatus.Rendered);
        titles.Count.ShouldBe(2);
        titles.Locations.ShouldBe(
        [
            ReportLocation.ForCell("Cols", "A1:A1048576"),
            ReportLocation.ForCell("Rows", "A1:XFD2"),
        ]);
        run.WarningsBeyondMetricSubstitution.ShouldBeEmpty();
        run.Features.ShouldNotContain(static entry => entry.Id == Features.F_LAY_Titles && entry.Status == FeatureStatus.Approximated);
    }

    [Fact]
    public void The_declared_titles_are_what_the_parse_reads_back()
    {
        // Both spellings of the name — the text the workbook writes and the areas FS-01 §4.6 parses
        // out of it — agree, so the model above is the file's rather than a hand-written twin.
        LayoutFixtureRunResult run = LayoutFixtureRun.Read(Fixture);

        run.Workbook.DefinedNames.Where(static name => name.Name == Model.DefinedName.PrintTitles)
            .Select(static name => (name.LocalSheetId, name.Text))
            .ShouldBe([(0, "Rows!$1:$2"), (1, "Cols!$A:$A")]);

        var rows = Model.PrintNames.For(run.Workbook.DefinedNames, 0);
        rows.TitleRows.ShouldNotBeNull().Range.ShouldBe(TestSheets.Range("A1", "XFD2"));
        rows.TitleColumns.ShouldBeNull();
        rows.TitlesUnresolved.ShouldBeFalse();

        var cols = Model.PrintNames.For(run.Workbook.DefinedNames, 1);
        cols.TitleColumns.ShouldNotBeNull().Range.ShouldBe(TestSheets.Range("A1", "A1048576"));
        cols.TitleRows.ShouldBeNull();
    }
}
