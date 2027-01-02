using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/center-continuous</c> — FS-03 §8.2's <c>centerContinuous</c> row and the
/// membership rules FS-03 <b>OPEN-15</b> asked about: the run, the union it centres across, how far its
/// text runs out of that union, and each of the three conditions that stop it.
/// </summary>
/// <remarks>
/// §8.2 verbatim: "run = this cell plus consecutive cells to the right whose style is also
/// <c>centerContinuous</c> <b>and</b> which have no value; center the anchor's text across the union
/// of the run's inner boxes; a text wider than the union runs out of it as §8.8 lets it; never crosses a merge or a
/// cell with a value."
/// Each clause below is one row of a sheet, and each lands the anchor on a
/// different centre — so no two clauses can be satisfied by the same wrong answer.
/// </remarks>
public sealed class CenterContinuousFixtureTests
{
    private const string Fixture = AlignmentFixtures.CenterContinuous;

    private const double Width = AlignmentFixtures.TwentyCharsPt;

    private const double Eps = LayoutConstants.Eps;

    /// <summary>The <c>Run</c> sheet's first strip — columns A–D.</summary>
    private const int RunStrip = 0;

    /// <summary>The <c>Stops</c> sheet's first strip.</summary>
    private const int StopsStrip = 2;

    [Fact]
    public void The_anchor_centres_across_the_union_of_the_runs_inner_boxes()
    {
        // Row 1 of `Run`: A is the anchor, B and C state the style and hold no value, D holds one.
        // So the run is A:C and the union is three columns — its inner box is 3 × 108.75 − 3 pt, and
        // the anchor's text is centred in that, not in A's own 105.75 pt.
        var run = AlignmentRun.Of(Fixture);
        PageText anchor = run.OnPage(RunStrip)[0];

        anchor.Text.ShouldBe(AlignmentFixtures.RunText);
        Centred(anchor, AlignmentRun.InnerLeft(0, Width), AlignmentRun.InnerWidth(3, Width));

        // The union is doing real work rather than agreeing with A's own box by coincidence: the
        // text is wider than A's inner width, so centring it in A alone would put the pen *left* of
        // A's inner edge — which is what the `Stops` sheet's one-cell runs do. Across the union it
        // is well to the right of that edge instead.
        anchor.AdvancePt.ShouldBeGreaterThan(AlignmentRun.InnerWidth(1, Width));
        double inOwnBox = AlignmentRun.InnerLeft(0, Width) + ((AlignmentRun.InnerWidth(1, Width) - anchor.AdvancePt) / 2.0);
        inOwnBox.ShouldBeLessThan(AlignmentRun.InnerLeft(0, Width));
        anchor.XPt.ShouldBeGreaterThan(AlignmentRun.InnerLeft(0, Width));
    }

    [Fact]
    public void A_cell_with_a_value_stops_the_run_and_is_itself_an_anchor()
    {
        // Two clauses at once, which is what row 1 of `Run` is for: D stops A's run by holding a
        // value, and D's own run is D alone — E is on the next strip — so D centres in its own box.
        var run = AlignmentRun.Of(Fixture);
        PageText stopper = run.Drawing("stops the run");

        Centred(stopper, AlignmentRun.InnerLeft(3, Width), AlignmentRun.InnerWidth(1, Width));
    }

    [Fact]
    public void The_run_goes_on_past_the_edge_of_the_page()
    {
        // Row 3 of `Run` states the style with no value in B through F, so the run takes every column to F.
        // Six columns are more than the body holds, so the sheet is two strips and the first is A–D. Excel
        // centres the text across all six all the same.
        var run = AlignmentRun.Of(Fixture);
        PageText anchor = run.OnPage(RunStrip)[2];

        anchor.Text.ShouldBe(AlignmentFixtures.RunText);
        Centred(anchor, AlignmentRun.InnerLeft(0, Width), AlignmentRun.InnerWidth(6, Width));

        // The second page draws nothing for the run, and neither does Excel's.
        run.Run.Result.PageMaps[0].PageCount.ShouldBe(2);
        run.OnPage(RunStrip + 1).ShouldHaveSingleItem().Text.ShouldBe("widens the used range to F");
    }

    [Fact]
    public void A_cell_that_does_not_state_the_style_stops_the_run_even_when_it_is_empty()
    {
        // Row 3 of `Stops`: B holds no value and is in no merge, and the strip reaches D — the only
        // thing that stops the run is that B's own xf states `center` rather than `centerContinuous`.
        // The anchor therefore centres in A's own inner box.
        var run = AlignmentRun.Of(Fixture);
        PageText anchor = run.OnPage(StopsStrip)[2];

        anchor.Text.ShouldBe(AlignmentFixtures.RunText);
        Centred(anchor, AlignmentRun.InnerLeft(0, Width), AlignmentRun.InnerWidth(1, Width));
    }

    [Fact]
    public void A_cell_with_a_value_stops_it_on_the_same_terms()
    {
        // Row 1 of `Stops`: B states the style and holds a value. Same answer as the row above, by
        // the other clause — and B, holding a value, is an anchor of its own.
        var run = AlignmentRun.Of(Fixture);
        IReadOnlyList<PageText> strip = run.OnPage(StopsStrip);

        Centred(strip[0], AlignmentRun.InnerLeft(0, Width), AlignmentRun.InnerWidth(1, Width));
        strip[1].Text.ShouldBe("has a value");
        Centred(strip[1], AlignmentRun.InnerLeft(1, Width), AlignmentRun.InnerWidth(1, Width));
    }

    [Fact]
    public void The_run_never_crosses_a_merge()
    {
        // Row 5 of `Stops`: B joins — no value, states the style, in no merge — and C is a member of
        // the C5:D5 merge, so the run is A:B. The merge is deliberately not at the strip edge, which
        // reaches D: a run stopped at B is the merge and nothing else. The merge holds no value of
        // its own, so it is not the "non-empty cell" clause either.
        var run = AlignmentRun.Of(Fixture);
        PageText anchor = run.OnPage(StopsStrip)[3];

        anchor.Text.ShouldBe(AlignmentFixtures.RunText);
        Centred(anchor, AlignmentRun.InnerLeft(0, Width), AlignmentRun.InnerWidth(2, Width));

        // Two columns, and not the one the other two stop conditions give: the fixture puts the same
        // string on runs of one, two, three and four columns, so each clause lands it on a centre no
        // other clause produces and none can pass by another's answer. Rows 1 and 3 of this sheet do
        // share a centre, and deliberately — two different clauses that both stop at A have to.
        IReadOnlyList<PageText> anchors = run.AllDrawing(AlignmentFixtures.RunText);
        anchors.Count.ShouldBe(5);
        anchors.Select(static text => Math.Round(text.XPt, 4)).Distinct().Count().ShouldBe(4);
    }

    [Fact]
    public void A_text_wider_than_its_run_goes_on_where_nothing_stands_and_is_cut_at_a_value()
    {
        // §8.8, and §8.10: the wrapper only where the content does not provably fit. The anchor string is wider than one column and narrower than two, so the two halves of
        // that are visible in one fixture.
        var run = AlignmentRun.Of(Fixture);
        PageText wide = run.OnPage(RunStrip)[0];
        wide.AdvancePt.ShouldBeGreaterThan(AlignmentRun.InnerWidth(1, Width));
        wide.AdvancePt.ShouldBeLessThan(AlignmentRun.InnerWidth(2, Width));

        // The `Run` page's anchors span three and four columns, so where one is cut it is at the union's edges.
        IrRect[] onRun = [.. run.Run.Result.Ir.Pages[RunStrip].Ops.OfType<IrClipRectOp>().Select(static op => op.Rect)];
        onRun[0].X.ShouldBe(AlignmentRun.BodyLeftPt - OnPaper.InsetPt, tolerance: Eps);
        onRun[1].W.ShouldBe((3.0 * Width) - (2.0 * MergeSpillRun.ClipInsetPt), tolerance: Eps);

        // On the `Stops` page two runs are the anchor alone, so the text overhangs its union on both sides. To the left
        // there is no column in either row; to the right B1 holds a value and stops it, and in row 3 nothing stands up to the
        // edge of the page. The text of row 5 has the columns of its run and ends before the merge. Excel's own print of this
        // workbook shows the same letters.
        IrRect[] onStops =
        [
            .. run.Run.Result.Ir.Pages[StopsStrip].Ops.OfType<IrClipRectOp>()
                .Select(static op => op.Rect)
                .Where(static rect => Math.Abs(rect.X - AlignmentRun.BodyLeftPt - MergeSpillRun.ClipInsetPt) < Eps),
        ];

        onStops.Select(static clip => Math.Round(clip.W + (2.0 * MergeSpillRun.ClipInsetPt), 6)).ShouldBe([Width, 4.0 * Width, 2.0 * Width]);

        // And the clipped anchors do overhang: centred, so half of the excess on each side.
        PageText narrow = run.OnPage(StopsStrip)[0];
        narrow.XPt.ShouldBeLessThan(AlignmentRun.InnerLeft(0, Width));
        narrow.RightPt.ShouldBeGreaterThan(AlignmentRun.InnerLeft(0, Width) + AlignmentRun.InnerWidth(1, Width));

        run.Run.Feature(Features.F_LAY_Spill, FeatureStatus.Rendered).Locations
            .Where(static at => at.Ref?.StartsWith('A') == true).ShouldBe([ReportLocation.ForCell("Stops", "A3")]);
    }

    [Fact]
    public void Every_anchor_is_recorded_under_the_center_continuous_id()
    {
        // §8.2's `centerContinuous` is its own row and its own feature id: the anchors are recorded
        // there and not under F-LAY-halign. A run's member cells hold no value and are laid out by
        // nothing, so they are not occurrences — the id counts anchors.
        var run = AlignmentRun.Of(Fixture);

        FeatureEntry centred = run.Run.Feature(Features.F_LAY_HalignCc, FeatureStatus.Rendered);
        centred.Locations.ShouldBe(
        [
            ReportLocation.ForCell("Run", "A1"),
            ReportLocation.ForCell("Run", "A3"),
            ReportLocation.ForCell("Run", "D1"),
            ReportLocation.ForCell("Stops", "A1"),
            ReportLocation.ForCell("Stops", "A3"),
            ReportLocation.ForCell("Stops", "A5"),
            ReportLocation.ForCell("Stops", "B1"),
        ]);

        // The two range-widening cells are `general` text, so they are the only F-LAY-halign rows.
        run.Run.Feature(Features.F_LAY_Halign, FeatureStatus.Rendered).Count.ShouldBe(2);
        run.Run.WarningsBeyondMetricSubstitution.ShouldBeEmpty();
        run.Run.Parse.ParseReport.Warnings.ShouldBeEmpty();
    }

    /// <summary>§8.2's <c>center</c>: the block's centre is four printer pixels right of the box's.</summary>
    private static void Centred(PageText text, double innerLeft, double innerWidth) =>
        (text.XPt + (text.AdvancePt / 2.0)).ShouldBe(innerLeft + (innerWidth / 2.0) + OnPaper.CentredTextShiftPt, tolerance: Eps);
}
