using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/merged-layout</c> — FS-03 §8.9's union rect, its anchor-only rule, the two
/// halves of its border sentence, the auto-height exclusion it inherits from §3.2, and a range
/// crossing a strip boundary with the <b>W3013</b> that names it once.
/// </summary>
/// <remarks>
/// §8.9 verbatim: "Layout rect = union of the member cell rects (including hidden members' zero
/// sizes). Content, alignment, wrap, rotation come from the <b>top-left anchor</b> cell only; values
/// stored in non-anchor members are ignored. … Borders: the range perimeter takes the border
/// resolved per FS-01's merged-range rule; interior edges have no borders and no gridlines. Wrapping
/// width = union inner width; auto row height is <b>not</b> triggered by merged cells (§3.2). A
/// merge crossing a strip/band boundary is laid out once in sheet space; every page draws it clipped
/// to that page's slice (<c>W3013</c> info, once per merge)."
/// </remarks>
public sealed class MergedLayoutFixtureTests
{
    private const string Fixture = MergeSpillFixtures.MergedLayout;

    private const double Eps = LayoutConstants.Eps;

    /// <summary>The <c>Union</c> sheet's one page.</summary>
    private const int Union = 0;

    /// <summary>The <c>Break</c> sheet's first strip — columns A–H.</summary>
    private const int BreakFirstStrip = 1;

    /// <summary>The <c>Break</c> sheet's second strip — column I alone.</summary>
    private const int BreakSecondStrip = 2;

    /// <summary>The <c>Hidden</c> sheet's one page.</summary>
    private const int Hidden = 3;

    /// <summary>W3013's <c>{ref}</c> for the one range that crosses a boundary.</summary>
    private const string CrossingRange = "G1:I1";

    [Fact]
    public void The_anchor_is_laid_out_over_the_union_of_the_member_rects()
    {
        // Rows 2–3 of `Union`: B2:C3 is two columns by two rows and the anchor states centre both
        // ways. So the text is centred in a 120.72 × 29.04 pt rect and not in B2's own 60.36 × 14.52 — two
        // answers that differ by half a column horizontally and half a row vertically.
        var run = MergeSpillRun.Of(Fixture);
        PageText anchor = run.AllDrawing(MergeSpillFixtures.AnchorText).Single(text => text.Page == Union);

        double centre = anchor.XPt + (anchor.AdvancePt / 2.0);
        centre.ShouldBe(((MergeSpillRun.ColumnLeft(1) + MergeSpillRun.ColumnLeft(3)) / 2.0) + OnPaper.CentredTextShiftPt, Eps);

        // Centred in its own cell it would sit half a column to the left, which is what makes the
        // union do real work here rather than agree with the anchor's box by coincidence.
        Math.Abs(centre - (MergeSpillRun.InnerLeft(1) + (MergeSpillRun.InnerWidth(1) / 2.0)))
            .ShouldBeGreaterThan(MergeSpillFixtures.TenCharsPt / 4.0);

        // §8.3 over the union's height: one line centred in 29.04 pt of rect, so the baseline is below
        // the middle of row 2 and above the middle of row 3.
        anchor.BaselinePt.ShouldBeGreaterThan(MergeSpillRun.RowTop(1) + (OnPaper.LinePt / 2.0));
        anchor.BaselinePt.ShouldBeLessThan(MergeSpillRun.RowTop(2) + (OnPaper.LinePt / 2.0));

        // It fits the union, so §8.10 owes it no wrapper.
        run.ClipsOn(Union).ShouldNotContain(clip => clip.YPt < anchor.BaselinePt && clip.YPt + clip.HeightPt > anchor.BaselinePt);
    }

    [Fact]
    public void Values_stored_in_non_anchor_members_are_ignored()
    {
        // C2 holds text and C3 holds a number, both inside B2:C3. §8.9 ignores both, so neither
        // reaches the page — and the page still draws the anchor, so this is not the whole range
        // going missing.
        var run = MergeSpillRun.Of(Fixture);

        run.AllDrawing(MergeSpillFixtures.IgnoredText).ShouldBeEmpty();
        run.Texts.ShouldAllBe(text => !text.Text.Contains("42", StringComparison.Ordinal));
        run.AllDrawing(MergeSpillFixtures.AnchorText).ShouldNotBeEmpty();
    }

    [Fact]
    public void The_wrapping_width_is_the_unions_inner_width_and_the_row_never_grows_for_it()
    {
        // Row 5 of `Union`: B5:D5 is three columns wide and one row high, and the anchor wraps. §8.5
        // fills to the union's inner width — 177.72 pt, not B5's 57 — which is what divides this
        // string into two lines rather than six. The row is as high as one of them, and one is what the page
        // shows (§8.3), centred across the union.
        var run = MergeSpillRun.Of(Fixture);
        PageClip clip = run.ClipsOn(Union).Single(static clip => Math.Abs(clip.YPt - MergeSpillRun.RowTop(4) - MergeSpillRun.ClipInsetPt) <= Eps);

        clip.XPt.ShouldBe(MergeSpillRun.ClipLeft(1), Eps);
        clip.RightPt.ShouldBe(MergeSpillRun.ClipRight(4), Eps);

        IReadOnlyList<PageText> lines =
        [
            .. run.OnPage(Union).Where(text =>
                text.BaselinePt > MergeSpillRun.RowTop(4) - OnPaper.LinePt
                && text.BaselinePt <= MergeSpillRun.RowTop(5)),
        ];

        PageText only = lines.ShouldHaveSingleItem();
        MergeSpillFixtures.WrappedAnchorText.ShouldStartWith(only.Text);
        only.Text.Length.ShouldBeLessThan(MergeSpillFixtures.WrappedAnchorText.Length);
        lines.ShouldAllBe(line => line.AdvancePt - TrailingSpacePt(line) <= MergeSpillRun.InnerWidth(3) + Eps);

        // It is wider than the anchor's own inner box, so the union is what it was filled to.
        lines.ShouldAllBe(line => line.AdvancePt > MergeSpillRun.InnerWidth(1));
        foreach (PageText line in lines)
        {
            (line.XPt + ((line.AdvancePt - TrailingSpacePt(line)) / 2.0)).ShouldBe(
                ((MergeSpillRun.ColumnLeft(1) + MergeSpillRun.ColumnLeft(4)) / 2.0) + (OnPaper.CentredTextShiftPt / 2.0),
                Eps);
        }

        // §3.2's own rule — "merged cells never trigger auto-height" — read off the grid: the row is
        // one line high although the text has two, and the wrapper above is one
        // line high because of it.
        SheetGrid grid = LayoutEngineRun.Paginate(LayoutFixtureRun.Read(Fixture), "Union").Areas[0].Grid;
        RowMetric row = grid.Rows.Single(metric => metric.Index == 5);

        row.HeightPt.ShouldBe(OnPaper.LinePt, Eps);
        row.AutoGrown.ShouldBeFalse();
        clip.HeightPt.ShouldBe(OnPaper.LinePt - (2.0 * MergeSpillRun.ClipInsetPt), Eps);
    }

    [Fact]
    public void A_box_whose_corners_state_their_own_sides_is_whole_and_its_interior_edges_draw_nothing()
    {
        // §8.9's border sentence, both halves, over B2:C3 as Excel writes a box: no cell states all four
        // sides. The perimeter is four strokes bounding the union, each half a stroke longer than its
        // side at both ends so that the corners are closed; the interior vertical at C's left edge and
        // the interior horizontal at row 3's top are drawn by nothing at all.
        var run = MergeSpillRun.Of(Fixture);
        IReadOnlyList<IrLineOp> lines = run.LinesOn(Union);

        double left = MergeSpillRun.ColumnLeft(1);
        double right = MergeSpillRun.ColumnLeft(3);
        double top = MergeSpillRun.RowTop(1);
        double bottom = MergeSpillRun.RowTop(3);
        double interiorX = MergeSpillRun.ColumnLeft(2);
        double interiorY = MergeSpillRun.RowTop(2);

        IReadOnlyList<IrLineOp> perimeter =
            [.. lines.Where(line => line.Rgba != LayoutConstants.GridlineRgba.Value)];

        const double half = 0.96 / 2.0;
        perimeter.Count.ShouldBe(4);
        perimeter.ShouldAllBe(static line => Math.Abs(line.WidthPt - 0.96) <= Eps);
        perimeter.ShouldContain(line => Horizontal(line, left - half, right + half, top));
        perimeter.ShouldContain(line => Horizontal(line, left - half, right + half, bottom));
        perimeter.ShouldContain(line => Vertical(line, top - half, bottom + half, left));
        perimeter.ShouldContain(line => Vertical(line, top - half, bottom + half, right));

        // The interior edges: no border and no gridline either, although this sheet states
        // `printOptions/@gridLines`.
        lines.ShouldAllBe(line => !Crosses(line, interiorX, top, bottom));
        lines.ShouldAllBe(line => !Along(line, interiorY, left, right));
    }

    [Fact]
    public void A_range_with_no_border_still_loses_its_interior_gridlines_and_keeps_its_perimeter_ones()
    {
        // B5:D5 states no border, so nothing but §8.9's own sentence can take its interior
        // edges away — which separates the "no gridlines" half from §7's rule (a), where a border is
        // what suppresses the gridline. Its perimeter edges keep theirs, because §8.9 takes the
        // interior only.
        var run = MergeSpillRun.Of(Fixture);
        IReadOnlyList<IrLineOp> lines = run.LinesOn(Union);

        double top = MergeSpillRun.RowTop(4);
        double bottom = MergeSpillRun.RowTop(5);

        lines.ShouldAllBe(line => !Crosses(line, MergeSpillRun.ColumnLeft(2), top, bottom));
        lines.ShouldAllBe(line => !Crosses(line, MergeSpillRun.ColumnLeft(3), top, bottom));

        lines.ShouldContain(line => Vertical(line, top, bottom, MergeSpillRun.ColumnLeft(1)));
        lines.ShouldContain(line => Vertical(line, top, bottom, MergeSpillRun.ColumnLeft(4)));
        lines.ShouldContain(line => Horizontal(line, MergeSpillRun.ColumnLeft(1), MergeSpillRun.ColumnLeft(2), top));
        lines.ShouldContain(line => Horizontal(line, MergeSpillRun.ColumnLeft(1), MergeSpillRun.ColumnLeft(2), bottom));
    }

    [Fact]
    public void A_range_crossing_a_strip_boundary_is_laid_out_once_and_drawn_clipped_on_both_pages()
    {
        // G1:I1 spans the H|I boundary. §8.9: "laid out once in sheet space; every page draws it
        // clipped to that page's slice." So one block, at one place in sheet space, drawn twice —
        // and the two pens differ by exactly the first strip's block width, which is what "once in
        // sheet space" means once the page origin is subtracted.
        var run = MergeSpillRun.Of(Fixture);
        IReadOnlyList<PageText> drawn = run.AllDrawing(MergeSpillFixtures.WideText);

        drawn.Count.ShouldBe(2);
        drawn[0].Page.ShouldBe(BreakFirstStrip);
        drawn[1].Page.ShouldBe(BreakSecondStrip);
        (drawn[0].XPt - drawn[1].XPt).ShouldBe(MergeSpillFixtures.ColumnsPerStrip * MergeSpillFixtures.TenCharsPt, Eps);
        drawn[0].AdvancePt.ShouldBe(drawn[1].AdvancePt, Eps);

        // The first strip draws G and H of the union; the second draws I. Each page's wrapper is the
        // union's allowed rect cut to what that page holds, and the two are disjoint and adjacent in
        // sheet space, which is why nothing of the text is drawn twice or lost between them.
        PageClip first = run.ClipsOn(BreakFirstStrip).Where(clip => clip.YPt < drawn[0].BaselinePt).MaxBy(static clip => clip.XPt)!;
        first.XPt.ShouldBe(MergeSpillRun.ClipLeft(6), Eps);
        first.RightPt.ShouldBe(MergeSpillRun.ColumnLeft(8), Eps);

        PageClip second = run.ClipsOn(BreakSecondStrip).First(clip => clip.YPt < drawn[1].BaselinePt);
        second.XPt.ShouldBe(MergeSpillRun.ColumnLeft(0), Eps);
        second.RightPt.ShouldBe(MergeSpillRun.ClipRight(1), Eps);
    }

    [Fact]
    public void W3013_names_the_crossing_range_once_and_the_range_that_does_not_cross_raises_none()
    {
        // "W3013 info, once per merge" — per merge and not per page, so the two pages that draw
        // G1:I1 share one warning. A3:B3 is inside the first strip whole and is the control: five
        // ranges are laid out across this workbook and exactly one of them crosses a boundary.
        var run = MergeSpillRun.Of(Fixture);
        ReportWarning warning = run.Run.Warning(LayoutWarnings.MergeCrossesPageBreak);

        warning.Message.ShouldContain(CrossingRange);
        warning.Location!.Ref.ShouldBe(CrossingRange);
        warning.Severity.ShouldBe(WarningSeverity.Info);
        run.Run.LayoutWarnings.ShouldHaveSingleItem();
    }

    [Fact]
    public void A_hidden_member_contributes_its_zero_size_to_the_union()
    {
        // `Hidden`: B1:D1 with C hidden. §8.9's union is "the member cell rects (including hidden
        // members' zero sizes)", so it is two columns wide and not three — and the anchor centres on
        // the boundary between B and D, which is a different place from either answer.
        var run = MergeSpillRun.Of(Fixture);
        PageText anchor = run.AllDrawing(MergeSpillFixtures.AnchorText).Single(text => text.Page == Hidden);

        double centre = anchor.XPt + (anchor.AdvancePt / 2.0);
        centre.ShouldBe(MergeSpillRun.ColumnLeft(1) + MergeSpillFixtures.TenCharsPt + OnPaper.CentredTextShiftPt, Eps);
        Math.Abs(centre - (MergeSpillRun.ColumnLeft(1) + (1.5 * MergeSpillFixtures.TenCharsPt)))
            .ShouldBeGreaterThan(MergeSpillFixtures.TenCharsPt / 4.0);
    }

    [Fact]
    public void Every_range_the_workbook_draws_is_recorded_once()
    {
        // Five ranges — two on `Union`, two on `Break`, one on `Hidden` — and one occurrence each,
        // however many pages drew them. G1:I1 is drawn on two and is counted once, which is the same
        // cardinality W3013 takes and is decided in the same place.
        var run = MergeSpillRun.Of(Fixture);
        FeatureEntry merges = run.Run.Feature(Features.F_LAY_Merge, FeatureStatus.Rendered);

        merges.Count.ShouldBe(5);
        merges.Locations.Select(static location => location.Ref).ShouldContain(CrossingRange);

        // Nothing on this workbook spills: every text cell is either a merged anchor, whose §8.8
        // precondition "not merged" excludes it, or the short label on row 7.
        run.Run.Mentions(Features.F_LAY_Spill).ShouldBeFalse();
    }

    /// <summary>The space a wrapped line is broken at: it hangs over the edge and does not count (§8.5).</summary>
    private static double TrailingSpacePt(PageText line) => line.Text.EndsWith(' ') ? 21 * PrintedGrid.PrinterPixelPt : 0.0;

    private static bool Horizontal(IrLineOp line, double x1, double x2, double y) =>
        Math.Abs(line.Y1 - y) <= Eps
        && Math.Abs(line.Y2 - y) <= Eps
        && Math.Abs(line.X1 - x1) <= Eps
        && Math.Abs(line.X2 - x2) <= Eps;

    private static bool Vertical(IrLineOp line, double y1, double y2, double x) =>
        Math.Abs(line.X1 - x) <= Eps
        && Math.Abs(line.X2 - x) <= Eps
        && Math.Abs(line.Y1 - y1) <= Eps
        && Math.Abs(line.Y2 - y2) <= Eps;

    /// <summary>Whether a stroke puts any ink on the vertical edge at <paramref name="x"/> between two rows.</summary>
    private static bool Crosses(IrLineOp line, double x, double top, double bottom) =>
        Math.Abs(line.X1 - x) <= Eps
        && Math.Abs(line.X2 - x) <= Eps
        && Math.Min(line.Y1, line.Y2) < bottom - Eps
        && Math.Max(line.Y1, line.Y2) > top + Eps;

    /// <summary>Whether a stroke puts any ink on the horizontal edge at <paramref name="y"/> between two columns.</summary>
    private static bool Along(IrLineOp line, double y, double left, double right) =>
        Math.Abs(line.Y1 - y) <= Eps
        && Math.Abs(line.Y2 - y) <= Eps
        && Math.Min(line.X1, line.X2) < right - Eps
        && Math.Max(line.X1, line.X2) > left + Eps;
}
