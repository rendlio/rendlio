using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/halign-general</c> — FS-03 §8.2's table and §8.3's, over one committed
/// workbook: <c>general</c> resolved by FS-02 class, the three M1 edge rows, and the two M4
/// fallbacks on each axis.
/// </summary>
/// <remarks>
/// Every expectation is §8.1's inner box and §8.2's or §8.3's own words over it. The string widths
/// are read off the emitted runs (<see cref="PageText.AdvancePt"/>) rather than transcribed, so an
/// assertion says "its right edge is the box's right edge" the way the FS says it and cannot go
/// stale against a font update.
/// </remarks>
public sealed class HalignGeneralFixtureTests
{
    private const string Fixture = AlignmentFixtures.HalignGeneral;

    private const double Width = AlignmentFixtures.TwentyCharsPt;

    private const double Eps = LayoutConstants.Eps;

    /// <summary>The five columns are 543.75 pt against 494.48 pt of body, so each sheet is two strips.</summary>
    private const int StripsPerSheet = 2;

    [Fact]
    public void General_aligns_text_left_numbers_and_dates_right_and_booleans_and_errors_centred()
    {
        // §8.2's `general` row, verbatim: "text → left; numbers/dates/times → right; booleans and
        // errors → center". The five cells of the General sheet are one per class, so this is the
        // whole row and not a sample of it.
        var run = AlignmentRun.Of(Fixture);

        PageText text = run.Drawing("text");
        text.XPt.ShouldBe(AlignmentRun.InnerLeft(0, Width), tolerance: Eps);

        PageText number = run.Drawing("1234.5");
        number.RightPt.ShouldBe(AlignmentRun.InnerLeft(1, Width) + AlignmentRun.InnerWidth(1, Width), tolerance: Eps);

        // The date is a serial under numFmtId 14, so FS-02 classes it `Date` and §8.2 aligns it with
        // the numbers. Which characters it renders is FS-02's; that it is right-aligned is §8.2's.
        // Found by position — column C of the first strip — because the characters it renders are a
        // date whose separators the #DIV/0! literal two columns along also contains.
        PageText date = run.OnPage(0)[2];
        date.Text.ShouldContain("/");
        date.RightPt.ShouldBe(AlignmentRun.InnerLeft(2, Width) + AlignmentRun.InnerWidth(1, Width), tolerance: Eps);

        Centred(run.Drawing("TRUE"), AlignmentRun.InnerLeft(3, Width), AlignmentRun.InnerWidth(1, Width));

        // The error is column E, which is the second strip's only column — so its inner box starts
        // at the body's left edge, not four columns into it.
        PageText error = run.Drawing(AlignmentFixtures.DivideByZeroLiteral);
        error.Page.ShouldBe(1);
        Centred(error, AlignmentRun.InnerLeft(0, Width), AlignmentRun.InnerWidth(1, Width));
    }

    [Fact]
    public void The_three_M1_edge_rows_measure_from_the_inner_box_and_justify_and_distributed_render_left()
    {
        // §8.2: `left` → "left edge of inner box + indent", `center` → "centered in inner box",
        // `right` → "right edge of inner box − indent" (no indent is stated here), and justify and
        // distributed → "render as left" until M4.
        var run = AlignmentRun.Of(Fixture);
        IReadOnlyList<PageText> strip = run.OnPage(StripsPerSheet);

        strip.Count.ShouldBe(4);
        strip[0].XPt.ShouldBe(AlignmentRun.InnerLeft(0, Width), tolerance: Eps);
        Centred(strip[1], AlignmentRun.InnerLeft(1, Width), AlignmentRun.InnerWidth(1, Width));
        strip[2].RightPt.ShouldBe(AlignmentRun.InnerLeft(2, Width) + AlignmentRun.InnerWidth(1, Width), tolerance: Eps);

        // justify, on column D of the same strip: the left inner edge, exactly as `left` is.
        strip[3].XPt.ShouldBe(AlignmentRun.InnerLeft(3, Width), tolerance: Eps);

        // distributed, on column E — the second strip's only column.
        PageText distributed = run.OnPage(StripsPerSheet + 1).ShouldHaveSingleItem();
        distributed.XPt.ShouldBe(AlignmentRun.InnerLeft(0, Width), tolerance: Eps);
    }

    [Fact]
    public void Vertical_alignment_places_the_block_top_centre_and_bottom_and_falls_back_to_top()
    {
        // §8.3 over a 60 pt row: the block is one line, so `top` puts its top at the inner-box top,
        // `bottom` puts its bottom at the inner-box bottom, and `center` is halfway between the two.
        // The baseline is "block top + ascent", and the ascent is the same for all five cells, so the
        // three placements are three baselines whose differences are the FS's arithmetic exactly.
        var run = AlignmentRun.Of(Fixture);
        IReadOnlyList<PageText> tall = run.OnPage(2 * StripsPerSheet);

        double innerHeight = AlignmentFixtures.TallRowHeightPt - (2.0 * LayoutConstants.VerticalTextInsetPt);
        double top = tall[0].BaselinePt;
        double centre = tall[1].BaselinePt;
        double bottom = tall[2].BaselinePt;

        // `top`'s baseline sits one ascent below the inner-box top.
        top.ShouldBeGreaterThan(AlignmentRun.BodyTopPt + LayoutConstants.VerticalTextInsetPt);

        // bottom − top is the slack the block has in the box: innerHeight − lineHeight. `center` is
        // exactly half of it, which is what makes the three one rule rather than three numbers.
        double slack = bottom - top;
        slack.ShouldBeGreaterThan(0.0);
        (centre - top).ShouldBe(slack / 2.0, tolerance: Eps);

        // The line height the slack implies is the cell font's, and it has to be a plausible one for
        // an 11 pt face — a block height read from the wrong font would still satisfy the halving.
        double lineHeight = innerHeight - slack;
        lineHeight.ShouldBeInRange(11.0, 2.0 * 11.0);

        // §8.3's two M4 rows render as `top`: D on this strip, E on the next.
        tall[3].BaselinePt.ShouldBe(top, tolerance: Eps);
        run.OnPage((2 * StripsPerSheet) + 1).ShouldHaveSingleItem().BaselinePt.ShouldBe(top, tolerance: Eps);
    }

    [Fact]
    public void The_default_vertical_alignment_is_bottom()
    {
        // §8.3 names `bottom` the default, and the General and Explicit sheets state no `vertical`
        // at all — so their baselines have to be the Vertical sheet's `bottom`, adjusted for the
        // row height. On a default row the block's bottom is the inner box's bottom, which is
        // `rowTop + rowHeight − inset`; on the tall row it is lower by the difference.
        var run = AlignmentRun.Of(Fixture);

        double unstated = run.Drawing("text").BaselinePt;
        IReadOnlyList<PageText> tall = run.OnPage(2 * StripsPerSheet);
        double stated = tall[2].BaselinePt;

        (stated - unstated).ShouldBe(
            OnPaper.Row(AlignmentFixtures.TallRowHeightPt) - OnPaper.LinePt,
            tolerance: Eps);
    }

    [Fact]
    public void Justify_and_distributed_are_flagged_approximated_with_W3010_on_each_axis()
    {
        // §8.2 and §8.3's shared fallback: "feature `approximated`, `W3010`". Four cells take it —
        // two horizontally on the Explicit sheet, two vertically on the Vertical sheet — and the
        // feature id covers "justify/distributed (horizontal & vertical)", so it is one occurrence
        // per cell however many axes that cell fell back on.
        var run = AlignmentRun.Of(Fixture);

        FeatureEntry flagged = run.Run.Feature(Features.F_LAY_HalignJustify, FeatureStatus.Approximated);
        flagged.Count.ShouldBe(4);
        flagged.Locations.ShouldBe(
        [
            ReportLocation.ForCell("Explicit", "D1"),
            ReportLocation.ForCell("Explicit", "E1"),
            ReportLocation.ForCell("Vertical", "D1"),
            ReportLocation.ForCell("Vertical", "E1"),
        ]);
        flagged.Detail.ShouldBe(CellContentLayout.JustifyApproximatedDetail);

        IReadOnlyList<ReportWarning> warnings = run.Run.WarningsOf(LayoutWarnings.AlignmentApproximated);
        warnings.Count.ShouldBe(4);
        warnings.Select(static warning => warning.Message).ShouldBe(
        [
            "Alignment 'justify' approximated as 'left' until M4",
            "Alignment 'distributed' approximated as 'left' until M4",
            "Alignment 'justify' approximated as 'top' until M4",
            "Alignment 'distributed' approximated as 'top' until M4",
        ]);
        warnings.Select(static warning => warning.Severity).Distinct().ShouldBe([WarningSeverity.Warn]);
    }

    [Fact]
    public void The_M1_rows_are_recorded_rendered_and_the_fallback_cells_are_not_counted_among_them()
    {
        // A cell that took a fallback is `approximated` and not `rendered`: counting it as both
        // would make F-LAY-halign's count a count of cells §8.2 laid out faithfully plus four it
        // did not. The vertical id is on its own axis, so the two horizontal fallbacks still count
        // as a placed block vertically.
        var run = AlignmentRun.Of(Fixture);

        // Every cell whose horizontal rule was not a fallback: General's five (all `general`),
        // Explicit's three, and the Vertical sheet's five — which state a `vertical` and leave
        // `horizontal` at `general`, so §8.2 laid them out faithfully too.
        run.Run.Feature(Features.F_LAY_Halign, FeatureStatus.Rendered).Count.ShouldBe(13);

        // The mirror on the other axis: General's five, Explicit's five — a horizontal fallback is
        // not a vertical one — and the Vertical sheet's three.
        run.Run.Feature(Features.F_LAY_Valign, FeatureStatus.Rendered).Count.ShouldBe(13);

        // Neither the fill nor the centerContinuous id is touched by this workbook.
        run.Run.Mentions(Features.F_LAY_HalignFill).ShouldBeFalse();
        run.Run.Mentions(Features.F_LAY_HalignCc).ShouldBeFalse();
        run.Run.Mentions(Features.F_LAY_Indent).ShouldBeFalse();

        // §5.5's default is `displayed`, so the error cell is not a print-errors occurrence.
        run.Run.Mentions(Features.F_LAY_PrintErrors).ShouldBeFalse();
    }

    [Fact]
    public void The_run_raises_no_warning_of_its_own_beyond_the_four_fallbacks()
    {
        var run = AlignmentRun.Of(Fixture);

        run.Run.Parse.ParseReport.Warnings.ShouldBeEmpty();
        run.Run.WarningsBeyondMetricSubstitution.Select(static warning => warning.Code)
            .Distinct(StringComparer.Ordinal)
            .ShouldBe([LayoutWarnings.AlignmentApproximated]);
        run.Run.MetricSubstitution.Severity.ShouldBe(WarningSeverity.Info);
    }

    /// <summary>§8.2's <c>center</c>: the block's centre is the inner box's centre.</summary>
    private static void Centred(PageText text, double innerLeft, double innerWidth) =>
        (text.XPt + (text.AdvancePt / 2.0)).ShouldBe(innerLeft + (innerWidth / 2.0), tolerance: Eps);
}
