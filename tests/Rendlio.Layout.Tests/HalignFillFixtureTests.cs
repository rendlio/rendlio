using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/halign-fill</c> — FS-03 §8.2's <c>fill</c> row: as many whole copies as there is room for, one
/// after the other from the left, and at least one, which ends with its cell.
/// </summary>
/// <remarks>
/// No copy count is written down. What the FS states is a formula, and the formula over the measured advance is what is
/// asserted. Every column is authored strictly between k and k+1 copies, which is asserted too: in a whole multiple a
/// clipped partial copy would not look different.
/// </remarks>
public sealed class HalignFillFixtureTests
{
    private const string Fixture = AlignmentFixtures.HalignFill;

    private const double Eps = LayoutConstants.Eps;

    /// <summary>The four stated column widths on paper, in column order (§2.2).</summary>
    private static readonly double[] ColumnWidthsPt =
        [.. new[] { 20.7109375, 10.7109375, 5.7109375, 1.7109375 }.Select(OnPaper.Column)];

    [Fact]
    public void Each_column_draws_the_whole_copies_the_floor_formula_admits_and_no_partial_one()
    {
        var run = AlignmentRun.Of(Fixture);
        IReadOnlyList<PageText> copies = run.AllDrawing(AlignmentFixtures.FillText);

        // One advance for the whole fixture: every copy is the same string in the same font at the
        // same size, so a run that measured differently would be a defect of its own.
        copies.Select(static copy => Math.Round(copy.AdvancePt, 6)).Distinct().ShouldHaveSingleItem();
        double advance = copies[0].AdvancePt;

        double left = AlignmentRun.BodyLeftPt;
        int drawn = 0;
        for (int column = 0; column < ColumnWidthsPt.Length; column++)
        {
            double innerLeft = left + OnPaper.TextInsetPt;
            double innerWidth = ColumnWidthsPt[column] - (2.0 * OnPaper.TextInsetPt);
            int expected = Math.Max(1, (int)Math.Floor((innerWidth + Eps) / advance));

            IReadOnlyList<PageText> inColumn =
                [.. copies.Where(copy => copy.XPt >= innerLeft - Eps && copy.XPt < innerLeft + innerWidth + Eps)];
            inColumn.Count.ShouldBe(expected, $"column {column}");

            // From the left inner edge, one advance apart, and the last one's right edge is inside the box unless it is
            // the only one.
            for (int copy = 0; copy < inColumn.Count; copy++)
            {
                inColumn[copy].XPt.ShouldBe(innerLeft + (copy * advance), tolerance: Eps, $"column {column} copy {copy}");
            }

            if (inColumn.Count > 1)
            {
                inColumn[^1].RightPt.ShouldBeLessThanOrEqualTo(innerLeft + innerWidth + Eps, $"column {column}");
            }

            drawn += expected;
            left += ColumnWidthsPt[column];
        }

        copies.Count.ShouldBe(drawn);
    }

    [Fact]
    public void Every_column_is_authored_strictly_between_k_and_k_plus_one_copies()
    {
        // The condition that tells the two rules apart, asserted so it cannot lapse. `Floor` of a whole multiple
        // equals that multiple, so "strictly between" is the fractional part being non-zero by more
        // than the epsilon the rule itself is tolerant to.
        var run = AlignmentRun.Of(Fixture);
        double advance = run.AllDrawing(AlignmentFixtures.FillText)[0].AdvancePt;

        foreach (double widthPt in ColumnWidthsPt)
        {
            double innerWidth = widthPt - (2.0 * OnPaper.TextInsetPt);
            double exact = innerWidth / advance;
            (exact - Math.Floor(exact)).ShouldBeGreaterThan(2.0 * Eps / advance, $"column of {widthPt} pt");
        }
    }

    [Fact]
    public void A_column_narrower_than_one_copy_draws_one_and_cuts_it()
    {
        var run = AlignmentRun.Of(Fixture);
        double advance = run.AllDrawing(AlignmentFixtures.FillText)[0].AdvancePt;

        double lastInnerWidth = ColumnWidthsPt[^1] - (2.0 * OnPaper.TextInsetPt);
        lastInnerWidth.ShouldBeLessThan(advance);

        // The copy runs past the end of its cell, and the clip it is drawn under ends there.
        double lastLeft = AlignmentRun.BodyLeftPt + ColumnWidthsPt[..^1].Sum();
        double lastRight = lastLeft + ColumnWidthsPt[^1];
        run.Texts.Where(text => text.XPt > lastLeft).ShouldHaveSingleItem().RightPt.ShouldBeGreaterThan(lastRight);
        IrRect clip = run.Run.Result.Ir.Pages[0].Ops.OfType<IrClipRectOp>().Last().Rect;
        clip.X.ShouldBeGreaterThanOrEqualTo(lastLeft - Eps);
        (clip.X + clip.W).ShouldBeLessThanOrEqualTo(lastRight + Eps);
    }

    [Fact]
    public void The_fill_row_is_recorded_once_per_cell()
    {
        var run = AlignmentRun.Of(Fixture);

        FeatureEntry fill = run.Run.Feature(Features.F_LAY_HalignFill, FeatureStatus.Rendered);
        fill.Count.ShouldBe(4);
        fill.Locations.ShouldBe(
        [
            ReportLocation.ForCell("Fill", "A1"),
            ReportLocation.ForCell("Fill", "B1"),
            ReportLocation.ForCell("Fill", "C1"),
            ReportLocation.ForCell("Fill", "D1"),
        ]);

        // `fill` is its own row of §8.2's table, so the four cells are not also F-LAY-halign.
        run.Run.Mentions(Features.F_LAY_Halign).ShouldBeFalse();
        run.Run.WarningsBeyondMetricSubstitution.ShouldBeEmpty();
        run.Run.Parse.ParseReport.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void The_whole_workbook_is_one_page()
    {
        // 210 pt of columns against 494.48 pt of body: one strip, one band, one page — so the copy
        // positions above are all measured from the same page origin.
        var run = AlignmentRun.Of(Fixture);

        run.Run.Result.PageMaps.ShouldHaveSingleItem().ShouldBe(new SheetPageMap(0, "Fill", Printed: true, PageCount: 1));
        run.Run.Result.Ir.Pages.ShouldHaveSingleItem();
    }
}
