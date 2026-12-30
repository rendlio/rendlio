using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/halign-fill</c> — FS-03 §8.2's <c>fill</c> row and the provisional rule
/// FS-03 <b>OPEN-8</b> is open on: <c>k = Floor((wIn + EPS)/textW)</c> whole copies, left-packed from
/// the left inner edge, <c>k = 0</c> draws nothing, and a fill never spills.
/// </summary>
/// <remarks>
/// <para>
/// <b>Every column is authored strictly between k and k+1 copies</b>, which is OPEN-8's own
/// discovery task ("widths between k and k+1 copies") — that is the case a clipped partial final
/// copy would look different in, so a fixture whose widths were whole multiples could not tell the
/// two candidate rules apart. The strictness is asserted below rather than assumed, from the shaped
/// advance the run itself carries: a font update that made one column a whole multiple would fail
/// here, naming the fixture, instead of quietly making the OPEN-8 probe vacuous.
/// </para>
/// <para>
/// No copy count is written down. What the FS states is a formula, and the formula over the measured
/// advance is what is asserted; a transcribed "9 copies" would be a Carlito metric in a §8 test.
/// </para>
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
            double innerLeft = left + LayoutConstants.HorizontalTextInsetPt;
            double innerWidth = ColumnWidthsPt[column] - (2.0 * LayoutConstants.HorizontalTextInsetPt);
            int expected = (int)Math.Floor((innerWidth + Eps) / advance);

            IReadOnlyList<PageText> inColumn =
                [.. copies.Where(copy => copy.XPt >= innerLeft - Eps && copy.XPt < innerLeft + innerWidth + Eps)];
            inColumn.Count.ShouldBe(expected, $"column {column}");

            // Left-packed from the left inner edge, one advance apart, and the last one's right edge
            // is inside the box — which is the whole of "whole copies … never spills".
            for (int copy = 0; copy < inColumn.Count; copy++)
            {
                inColumn[copy].XPt.ShouldBe(innerLeft + (copy * advance), tolerance: Eps, $"column {column} copy {copy}");
            }

            if (inColumn.Count > 0)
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
        // OPEN-8's discovery condition, asserted so it cannot lapse. `Floor` of a whole multiple
        // equals that multiple, so "strictly between" is the fractional part being non-zero by more
        // than the epsilon the rule itself is tolerant to.
        var run = AlignmentRun.Of(Fixture);
        double advance = run.AllDrawing(AlignmentFixtures.FillText)[0].AdvancePt;

        foreach (double widthPt in ColumnWidthsPt)
        {
            double innerWidth = widthPt - (2.0 * LayoutConstants.HorizontalTextInsetPt);
            double exact = innerWidth / advance;
            (exact - Math.Floor(exact)).ShouldBeGreaterThan(2.0 * Eps / advance, $"column of {widthPt} pt");
        }
    }

    [Fact]
    public void A_column_narrower_than_one_copy_draws_nothing()
    {
        // §8.2: "k = 0 → draw nothing". The last column's inner width is under one copy, so it puts
        // no glyph on the page at all — not a clipped one, and not one overhanging the box.
        var run = AlignmentRun.Of(Fixture);
        double advance = run.AllDrawing(AlignmentFixtures.FillText)[0].AdvancePt;

        double lastInnerWidth = ColumnWidthsPt[^1] - (2.0 * LayoutConstants.HorizontalTextInsetPt);
        lastInnerWidth.ShouldBeLessThan(advance);

        double lastInnerLeft = AlignmentRun.BodyLeftPt + ColumnWidthsPt[..^1].Sum() + LayoutConstants.HorizontalTextInsetPt;
        run.Texts.Any(text => text.XPt >= lastInnerLeft - Eps).ShouldBeFalse();
    }

    [Fact]
    public void The_fill_row_is_recorded_once_per_cell_including_the_one_that_drew_nothing()
    {
        // The cell that drew nothing still took §8.2's `fill` row, and the report is a record of
        // what the rules decided rather than of what reached the page — a cell whose k came out 0 is
        // rendered faithfully, not skipped.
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
