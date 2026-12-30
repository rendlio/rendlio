using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/row-auto-metrics</c>: the heights FS-03 §3.2 gives this workbook's rows are the ones
/// Excel gives them when it opens the file, in pixels of its display.
/// </summary>
public sealed class RowAutoMetricsFixtureTests
{
    private const string Fixture = RowAutoFixtures.RowAutoMetrics;

    /// <summary>One line of the grid font, Calibri 11.</summary>
    private const int LinePx = 34;

    private static readonly PrintedGrid Printed =
        PrintedGrid.For(LayoutEngineRun.NormalFace, LayoutEngineRun.NormalSizePt);

    [Fact]
    public void Line_feeds_without_wrap_make_no_row_higher()
    {
        // Four fonts with one to four lines each, and no cell wraps: every row is one line of the highest font
        // in it. Calibri 8 and Arial 10 are lower than the grid font of the columns beside them, Times New
        // Roman 12 is higher.
        Heights(RowAutoFixtures.ProbeSheet).ShouldBe([.. Enumerable.Repeat(LinePx, 12), .. Enumerable.Repeat(36, 4)]);
    }

    [Theory]
    [InlineData(1, 102, "wrapped prose fills three lines")]
    [InlineData(2, 34, "a merged cell asks for one line, however many feeds it holds")]
    [InlineData(3, 34, "the same text unmerged: a feed is nothing without wrap")]
    [InlineData(4, 54, "shrink-to-fit: the row is made for the cell's own 18 pt")]
    [InlineData(5, 34, "text that spills is one line")]
    [InlineData(8, 138, "four stacked characters")]
    [InlineData(9, 34, "one short line")]
    public void A_row_is_as_high_as_Excel_makes_it(int row, int expectedPx, string because)
    {
        Heights(RowAutoFixtures.CasesSheet)[row - 1].ShouldBe(expectedPx, because);
    }

    [Fact]
    public void A_row_of_turned_text_is_within_a_pixel_of_Excels()
    {
        // 160 in Excel, at 45 degrees. No simple formula meets every angle (FS-03 §3.2 step 3).
        Heights(RowAutoFixtures.CasesSheet)[6].ShouldBeInRange(159, 161);
    }

    [Fact]
    public void A_custom_height_is_kept_whatever_the_row_holds()
    {
        // Row 6 holds row 1's wrapped prose and states 20 pt: 166 printer pixels.
        RowMetric row = Grid(RowAutoFixtures.CasesSheet).Rows[5];

        row.HeightPt.ShouldBe(Printed.RowHeightPt(RowAutoFixtures.CustomHeightPt));
        row.HeightPt.ShouldBe(19.92, LayoutConstants.Eps);
        row.AutoGrown.ShouldBeFalse();
    }

    [Fact]
    public void Pages_break_where_Excel_breaks_them()
    {
        // Twenty rows of three lines: Excel's second page begins at row 17.
        SheetPages pages = LayoutEngineRun.Paginate(Parse(), RowAutoFixtures.PagesSheet);

        pages.Pages.Select(static page => (page.Slice.R1, page.Slice.R2)).ShouldBe([(1, 16), (17, 20)]);
    }

    [Fact]
    public void The_section_raises_no_warning_of_its_own()
    {
        // The one W3xxx of this workbook is §8.6 step 5's, for its one turned cell.
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);

        run.LayoutWarnings.Select(static warning => warning.Code).ShouldBe([LayoutWarnings.RotatedRunsOutlined]);
        run.Feature(Features.F_LAY_RowAuto, FeatureStatus.Rendered).Count.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void Two_runs_over_the_workbook_serialize_alike()
    {
        LayoutEngineRun.Layout(Fixture).Canonical.ShouldBe(LayoutEngineRun.Layout(Fixture).Canonical);
    }

    /// <summary>The heights of a sheet's rows in display pixels: how many a fitted row of that height has.</summary>
    private static int[] Heights(string sheet) =>
    [
        .. Grid(sheet).Rows.Select(static row =>
            Enumerable.Range(1, 956).First(px => Math.Abs(Printed.FittedRowHeightPt(px) - row.HeightPt) <= LayoutConstants.Eps
                || Printed.FittedRowHeightPt(px) > row.HeightPt)),
    ];

    private static SheetGrid Grid(string sheet) => LayoutEngineRun.Paginate(Parse(), sheet).Areas.Single().Grid;

    private static LayoutFixtureRunResult Parse() => LayoutFixtureRun.Read(Fixture);
}
