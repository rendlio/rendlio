using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Text;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §8.1–§8.4 and §8.10 as arithmetic: the inner box, the indent, the three horizontal edges,
/// the whole-copy count, the three vertical placements, the baseline, and "provably fits".
/// </summary>
/// <remarks>
/// The fixtures assert these rules end to end over committed workbooks; these assert them over the
/// numbers directly, which is the only place the edges of each — a zero-width copy, an indent past
/// the clamp, a box narrower than its own insets — can be reached at all.
/// </remarks>
public sealed class ContentGeometryTests
{
    private const string Fs03 = "docs/FS/FS-03-layout-print.md";

    private const double Eps = LayoutConstants.Eps;

    [Fact]
    public void The_inner_box_is_the_cell_less_three_points_across_and_one_and_a_half_down()
    {
        // §8.1: "Horizontal text insets: 1.5 pt (2 px) on each side → wIn = w − 3" and "Vertical
        // insets: 0.75 pt (1 px) top and bottom → hIn = h − 1.5". Read off the FS as well as
        // computed, so the two cannot drift.
        string section = Section(RepoPaths.Text(Fs03), "### 8.1 ", "### 8.2 ");
        section.ShouldContain("wIn = w − 3");
        section.ShouldContain("hIn = h − 1.5");

        ContentGeometry.InnerWidth(108.75).ShouldBe(105.75, tolerance: Eps);
        ContentGeometry.InnerHeight(15.0).ShouldBe(13.5, tolerance: Eps);
    }

    [Fact]
    public void A_cell_narrower_than_its_own_insets_has_a_negative_inner_box()
    {
        // Admitted rather than clamped, and the callers answer it: a zero-width column is FS-03
        // §2.4's hidden column, which the page walk skips before any of this is asked, and a
        // clamp here would turn a cell too small for its insets into one that is merely empty —
        // which the fill count and the fit test would then read as room for a copy.
        ContentGeometry.InnerWidth(2.0).ShouldBe(-1.0, tolerance: Eps);
        ContentGeometry.InnerHeight(1.0).ShouldBe(-0.5, tolerance: Eps);
        ContentGeometry.FillCopies(ContentGeometry.InnerWidth(2.0), 5.0).ShouldBe(0);
    }

    [Fact]
    public void One_indent_unit_is_the_measured_multiple_of_the_space_advance()
    {
        // §8.4, measured under OPEN-2 on 2026-11-28: "1 indent unit = 3 × the advance of U+0020 in
        // the workbook's Normal font at the Normal font's size". This function is HANDED an advance,
        // so what it owns is the arithmetic — linear in the count, and zero for a count of zero.
        // Which advance it is handed is CellContentLayout's choice, and IndentUnitsFixtureTests is
        // what holds that to the Normal face.
        ContentGeometry.IndentPt(0, 2.5).ShouldBe(0.0);
        ContentGeometry.IndentPt(1, 2.5).ShouldBe(LayoutConstants.IndentSpaceAdvances * 2.5, tolerance: Eps);
        ContentGeometry.IndentPt(4, 2.5).ShouldBe(4.0 * LayoutConstants.IndentSpaceAdvances * 2.5, tolerance: Eps);
    }

    [Fact]
    public void The_indent_count_is_clamped_before_it_is_multiplied_and_not_after()
    {
        // §8.4 opens with the range and the clamp is on the count: 250 units of an 18 pt font is not
        // the same width as 250 units of an 8 pt one, so a clamp applied to the product would make
        // the cap a width and cap the two fonts alike.
        double wide = ContentGeometry.IndentPt(LayoutConstants.MaxIndentUnits + 100, 4.0);
        double capped = ContentGeometry.IndentPt(LayoutConstants.MaxIndentUnits, 4.0);
        wide.ShouldBe(capped, tolerance: Eps);

        double narrow = ContentGeometry.IndentPt(LayoutConstants.MaxIndentUnits + 100, 2.0);
        narrow.ShouldBe(capped / 2.0, tolerance: Eps);

        // A negative count cannot reach here through FS-01, and the low end of the clamp answers it.
        ContentGeometry.IndentPt(-3, 4.0).ShouldBe(0.0);
    }

    [Fact]
    public void The_three_edge_rules_measure_where_section_8_2_says()
    {
        // §8.2: left → "left edge of inner box + indent"; center → "centered in inner box; indent
        // ignored"; right → "right edge of inner box − indent". A 105.75 pt box holding a 25.5 pt
        // block, with and without a 6 pt indent — so the centre rows prove the indent is ignored
        // rather than merely small. A table rather than a [Theory] because ContentEdge is internal
        // and an xUnit theory's parameters are on a public method.
        foreach ((ContentEdge edge, double indentPt, double expected) in
            (ValueTuple<ContentEdge, double, double>[])
            [
                (ContentEdge.Left, 0.0, 1.5),
                (ContentEdge.Left, 6.0, 7.5),
                (ContentEdge.Center, 0.0, 41.625),
                (ContentEdge.Center, 6.0, 41.625),
                (ContentEdge.Right, 0.0, 81.75),
                (ContentEdge.Right, 6.0, 75.75),
            ])
        {
            ContentGeometry.HorizontalStart(edge, innerLeft: 1.5, innerWidth: 105.75, textWidthPt: 25.5, indentPt)
                .ShouldBe(expected, tolerance: Eps, $"{edge} indent {indentPt}");
        }
    }

    [Fact]
    public void The_fill_count_is_the_floor_of_the_box_over_one_copy_and_never_a_partial_one()
    {
        // §8.2's fill row: "k = Floor((wIn + EPS)/textW) whole copies … k = 0 → draw nothing". The
        // EPS is inside the floor, so a box that is a whole multiple to within a representation step
        // still admits the last copy rather than losing it.
        ContentGeometry.FillCopies(100.0, 10.0).ShouldBe(10);
        ContentGeometry.FillCopies(99.999, 10.0).ShouldBe(10);
        ContentGeometry.FillCopies(105.75, 11.0483).ShouldBe(9);
        ContentGeometry.FillCopies(8.25, 11.0483).ShouldBe(0);
        ContentGeometry.FillCopies(-1.0, 11.0483).ShouldBe(0);
    }

    [Fact]
    public void A_copy_of_no_width_draws_nothing_rather_than_dividing_by_zero()
    {
        // Not §8.2's arm — the row divides by textW and states nothing for a string every glyph of
        // which has no advance — but the alternatives are a division by zero and an unbounded count,
        // and nothing visible is approximated by drawing none of an invisible string.
        ContentGeometry.FillCopies(105.75, 0.0).ShouldBe(0);
        ContentGeometry.FillCopies(105.75, -1.0).ShouldBe(0);
    }

    [Fact]
    public void A_copy_count_past_an_int_is_refused_rather_than_wrapped()
    {
        // The same disposition FS-02's SegmentFillResolver.Count takes: a count that does not fit an
        // int is not a page of text, and a wrapped one would be a negative loop bound.
        Should.Throw<ArgumentOutOfRangeException>(() => ContentGeometry.FillCopies(double.MaxValue, 1e-300));
    }

    [Theory]
    [InlineData(VerticalAlignment.Top, 0.75)]
    [InlineData(VerticalAlignment.Center, 23.286)]
    [InlineData(VerticalAlignment.Bottom, 45.822)]
    public void The_three_vertical_placements_put_the_block_where_section_8_3_says(
        VerticalAlignment vertical,
        double expected)
    {
        // §8.3 over a 60 pt row: "top: block top at inner-box top; center: centered; bottom: block
        // bottom at inner-box bottom", with a one-line block of 13.428 pt.
        ContentGeometry.BlockTop(vertical, innerTop: 0.75, innerHeight: 58.5, blockHeightPt: 13.428)
            .ShouldBe(expected, tolerance: Eps);
    }

    [Theory]
    [InlineData(VerticalAlignment.Justify)]
    [InlineData(VerticalAlignment.Distributed)]
    public void The_two_M4_vertical_values_are_refused_here_because_the_caller_maps_them_first(VerticalAlignment vertical)
    {
        // §8.3's M4 fallback is "rendered as top", and the mapping belongs where the report entry
        // is written — so reaching this function with one of them is a caller that recorded no
        // deviation, which FS-00 §3 R2 forbids. Loud rather than silently placed at the top.
        Should.Throw<ArgumentOutOfRangeException>(
            () => ContentGeometry.BlockTop(vertical, innerTop: 0.75, innerHeight: 58.5, blockHeightPt: 13.428));
    }

    [Fact]
    public void The_first_baseline_is_the_block_top_plus_the_ascent_at_the_cells_size()
    {
        // §8.3: "First line's baseline = block top + ascent". FS-06 §5's metrics are em ratios, so
        // the ascent scales with the size and the same block at 22 pt sits twice as far down.
        var metrics = new FontMetrics(
            Ascent: 0.952,
            Descent: 0.269,
            LineGap: 0.0,
            CapHeight: 0.7,
            XHeight: 0.5,
            UnderlinePos: -0.1,
            UnderlineThickness: 0.05,
            StrikePos: 0.25,
            StrikeThickness: 0.05);

        ContentGeometry.Baseline(10.0, metrics, 11.0).ShouldBe(10.0 + (0.952 * 11.0), tolerance: Eps);
        ContentGeometry.Baseline(10.0, metrics, 22.0).ShouldBe(10.0 + (0.952 * 22.0), tolerance: Eps);
    }

    [Fact]
    public void Content_fits_when_its_advance_box_is_inside_the_allowed_rect_to_within_the_epsilon()
    {
        // §8.10: "Cells whose content provably fits skip the clip". The tolerance is on every side,
        // so a block whose right edge lands one representation step past the box is not clipped for
        // it — and one that lands a visible fraction past it is.
        var allowed = new IrRect(1.5, 0.0, 105.75, 15.0);

        ContentGeometry.Fits(1.5, 107.25, 0.0, 15.0, allowed).ShouldBeTrue();
        ContentGeometry.Fits(1.5, 107.25 + (Eps / 2.0), 0.0, 15.0, allowed).ShouldBeTrue();
        ContentGeometry.Fits(1.5, 107.25 + 0.05, 0.0, 15.0, allowed).ShouldBeFalse();
        ContentGeometry.Fits(1.4, 107.25, 0.0, 15.0, allowed).ShouldBeFalse();
        ContentGeometry.Fits(1.5, 107.25, 0.0, 15.1, allowed).ShouldBeFalse();
    }

    [Fact]
    public void A_segments_glyphs_and_its_rules_are_moved_by_one_addition()
    {
        // FS-06 hands a segment back in its own coordinates and §11.4 and §8's cell path both place
        // it by adding the pen and the baseline. The two op kinds carry that position in different
        // members — a `text` op in `XPt`/`YBaselinePt`, a `fillRect` in its rect's corner — so the
        // one thing to assert is that the shift is the same for both and that nothing else moves:
        // a rule scaled or offset by a second arithmetic is how it parts from the glyphs it crosses.
        var text = new IrTextOp(
            FontId: 0,
            SizePt: 11.0,
            Rgba: 0x000000FFu,
            XPt: 2.0,
            YBaselinePt: 9.0,
            Dir: IrTextDirection.Ltr,
            Unicode: "ab",
            Glyphs: [new IrGlyph(33, 6.5, 0.25, -0.5)]);

        IrTextOp moved = ContentGeometry.Translate(text, 10.0, 100.0).ShouldBeOfType<IrTextOp>();
        moved.XPt.ShouldBe(12.0, tolerance: Eps);
        moved.YBaselinePt.ShouldBe(109.0, tolerance: Eps);

        // The glyphs are pen-relative (FS-08 §3.1), so the translation must not reach them.
        moved.Glyphs.ShouldBe(text.Glyphs);
        moved.SizePt.ShouldBe(text.SizePt);
        moved.Rgba.ShouldBe(text.Rgba);

        var rule = new IrFillRectOp(new IrRect(2.0, 10.1, 6.5, 0.55), 0x000000FFu);
        IrFillRectOp ruleMoved = ContentGeometry.Translate(rule, 10.0, 100.0).ShouldBeOfType<IrFillRectOp>();

        // The same dx and dy as the glyphs took, and a rectangle's width and height are not a
        // position: a rule stretched by the translation would cross the wrong characters.
        ruleMoved.Rect.X.ShouldBe(12.0, tolerance: Eps);
        ruleMoved.Rect.Y.ShouldBe(110.1, tolerance: Eps);
        ruleMoved.Rect.W.ShouldBe(rule.Rect.W, tolerance: Eps);
        ruleMoved.Rect.H.ShouldBe(rule.Rect.H, tolerance: Eps);
        ruleMoved.Rgba.ShouldBe(rule.Rgba);

        // (0, 0) is the identity, which is what a caller that shaped at the placement itself passes.
        ContentGeometry.Translate(rule, 0.0, 0.0).ShouldBe(rule);
    }

    [Fact]
    public void Only_the_two_op_kinds_a_segment_is_made_of_can_be_placed()
    {
        // FS-06 §6 produces `text` and §8 produces `fillRect`, and the placement is written over
        // `IrOp` because §8's rules travel with the glyphs. Anything else arriving there is a
        // programming error rather than bad input — §8.10's clip wrappers are the page walk's and
        // are added after this stage — so it is raised and not silently passed through unmoved,
        // which is what a `_ => op` arm would do and what would put a wrapper at the sheet origin.
        var clip = new IrClipRectOp(new IrRect(0.0, 0.0, 10.0, 10.0));

        InvalidOperationException refused =
            Should.Throw<InvalidOperationException>(() => ContentGeometry.Translate(clip, 1.0, 1.0));
        refused.Message.ShouldContain(clip.Op);

        Should.Throw<InvalidOperationException>(() => ContentGeometry.Translate(new IrSaveOp(), 1.0, 1.0));
        Should.Throw<ArgumentNullException>(() => ContentGeometry.Translate(null!, 1.0, 1.0));
    }

    [Fact]
    public void Null_and_undefined_arguments_are_refused()
    {
        var metrics = new FontMetrics(
            Ascent: 0.952,
            Descent: 0.269,
            LineGap: 0.0,
            CapHeight: 0.7,
            XHeight: 0.5,
            UnderlinePos: -0.1,
            UnderlineThickness: 0.05,
            StrikePos: 0.25,
            StrikeThickness: 0.05);

        Should.Throw<ArgumentNullException>(() => ContentGeometry.Baseline(0.0, null!, 11.0));
        Should.Throw<ArgumentOutOfRangeException>(
            () => ContentGeometry.HorizontalStart((ContentEdge)7, 1.5, 105.75, 25.5, 0.0));
        Should.Throw<ArgumentOutOfRangeException>(
            () => ContentGeometry.BlockTop((VerticalAlignment)9, 0.75, 58.5, 13.428));
        metrics.Ascent.ShouldBePositive();
    }

    private static string Section(string text, string from, string to)
    {
        int start = text.IndexOf(from, StringComparison.Ordinal);
        start.ShouldBeGreaterThan(-1, from);
        int end = text.IndexOf(to, start, StringComparison.Ordinal);
        end.ShouldBeGreaterThan(-1, to);
        return text[start..end];
    }
}
