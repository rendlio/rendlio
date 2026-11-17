using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The two committed FS-03 §8.5 / §8.7 fixtures measured end to end — committed bytes through the
/// real parse and the engine — against the numbers each section states.
/// </summary>
/// <remarks>
/// <para>
/// <b>Targeted assertions beside a golden, not instead of one.</b> Each fixture also commits an
/// <c>expected.ir.json</c>, and <c>WrapShrinkFixtureRegeneration</c> pins it byte for byte. A golden
/// catches every change and explains none: it would move identically for a shrink size that stopped
/// being quantized, a line division that stopped happening and a baseline that drifted by a
/// rounding. The assertions here name which of those it was.
/// </para>
/// <para>
/// <b>The sizes are outcomes, not inputs.</b> Nothing in the generator states 2.5, 1.5 or 1 pt — the
/// workbook states three column widths and one string, and §8.7's search chooses. So these numbers
/// are what this release's Carlito advances and this release's provisional OPEN-4 constants produce
/// together, and the README says so: when OPEN-4's rig reports, they move, and the fixture is
/// regenerated in the same change that moves <see cref="LayoutConstants.ShrinkToFitFloorPt"/>.
/// </para>
/// </remarks>
public sealed class WrapShrinkFixtureTests
{
    /// <summary>§8.1's inner widths of the three OPEN-4 columns — 22.5, 15 and 7.5 pt less 3.</summary>
    private static readonly double[] ShrinkInnerWidths = [19.5, 12.0, 4.5];

    [Fact]
    public void The_shrink_columns_are_the_pixel_widths_OPEN_4s_task_names()
    {
        // OPEN-4's discovery task is stated in pixels — "very long strings in 30/20/10 px cells" —
        // and the generator has to store character units. This is that conversion checked through
        // §2.2's own forward formula rather than through the arithmetic in the generator's comment.
        for (int at = 0; at < WrapShrinkFixtures.ShrinkColumnChars.Count; at++)
        {
            GridMath.PixelsFromCharacters(WrapShrinkFixtures.ShrinkColumnChars[at], mdwPx: 7)
                .ShouldBe(WrapShrinkFixtures.ShrinkColumnPixels[at], $"column {at + 1}");

            GridMath.PointsFromPixels(WrapShrinkFixtures.ShrinkColumnPixels[at])
                .ShouldBe(ShrinkInnerWidths[at] + (2.0 * LayoutConstants.HorizontalTextInsetPt), $"column {at + 1}");
        }
    }

    [Fact]
    public void One_string_in_three_columns_takes_three_sizes_each_on_the_quarter_point()
    {
        // §8.7 steps 2 and 3 over the rig's own geometry. The narrower the box the smaller the size,
        // every size is a multiple of the 0.25 pt quantum, and none is below the floor.
        IReadOnlyList<IrTextOp> ops = Texts(WrapShrinkFixtures.ShrinkToFit, page: 0);

        ops.Count.ShouldBe(3);
        ops.ShouldAllBe(op => op.Unicode == WrapShrinkFixtures.ShrinkProbe);
        ops.Select(static op => op.SizePt).ShouldBe([2.5, 1.5, 1.0]);

        foreach (IrTextOp op in ops)
        {
            (op.SizePt % LayoutConstants.ShrinkToFitQuantumPt).ShouldBe(0.0);
            op.SizePt.ShouldBeGreaterThanOrEqualTo(LayoutConstants.ShrinkToFitFloorPt);
        }

        // Every size is strictly below the 11 pt the workbook states, so all three were searched.
        ops.ShouldAllBe(op => op.SizePt < 11.0);
    }

    [Fact]
    public void The_two_columns_that_could_carry_the_text_do_and_the_third_is_clipped()
    {
        // §8.7 step 4's condition is the floor AND the text still too wide, so the two arms are told
        // apart by the clip: A1 and B1 fit at the size the search found, C1 does not fit even at the
        // floor. §8.10's wrapper is the observable difference.
        IReadOnlyList<IrTextOp> ops = Texts(WrapShrinkFixtures.ShrinkToFit, page: 0);

        for (int at = 0; at < 2; at++)
        {
            Advance(ops[at]).ShouldBeLessThanOrEqualTo(ShrinkInnerWidths[at] + LayoutConstants.Eps, $"column {at + 1}");
        }

        Advance(ops[2]).ShouldBeGreaterThan(ShrinkInnerWidths[2]);

        // One cell clip on the page, and it is the third column's inner box.
        IrRect clip = CellClips(WrapShrinkFixtures.ShrinkToFit, page: 0).ShouldHaveSingleItem();
        clip.W.ShouldBe(ShrinkInnerWidths[2]);
    }

    [Fact]
    public void The_floor_cell_is_the_only_W3011_and_it_names_itself()
    {
        // §8.7 step 4's report, at its stated cardinality: one info warning for the one cell that
        // reached the floor without fitting, naming that cell — not one per shrunk cell.
        LayoutEngineRunResult run = LayoutEngineRun.Layout(WrapShrinkFixtures.ShrinkToFit);

        run.WarningsBeyondMetricSubstitution.ShouldHaveSingleItem();
        ReportWarning warning = run.WarningsBeyondMetricSubstitution[0];
        warning.Code.ShouldBe(LayoutWarnings.ShrinkToFitFloorReached);
        warning.Severity.ShouldBe(WarningSeverity.Info);
        warning.Message.ShouldBe("Shrink-to-fit floor reached in C1; text clipped");

        // And the entry beside it: `approximated`, because the floor is this release's and not
        // Excel's (OPEN-4). FS-09 §6 aggregates by (id, status), so the cells that shrank cleanly
        // are on the `rendered` row and this one is on its own — two rows for one id, and the cell
        // that reached the floor is not counted among the faithful ones.
        Statuses(run, Features.F_LAY_Shrink).ShouldBe([FeatureStatus.Rendered, FeatureStatus.Approximated]);
    }

    [Fact]
    public void Section_8_7_sizes_the_widest_line_and_leaves_a_cell_it_excludes_alone()
    {
        // The Cases sheet, cell by cell: step 1's early exit, the widest-line rule over a hard-LF
        // pair, and the precondition that takes a wrapped cell out of the section entirely.
        IReadOnlyList<IrTextOp> ops = Texts(WrapShrinkFixtures.ShrinkToFit, page: 1);

        // A1 — short enough at 11 pt, so step 1 is satisfied and nothing is searched.
        ops[0].Unicode.ShouldBe(WrapShrinkFixtures.ShrinkFits);
        ops[0].SizePt.ShouldBe(11.0);

        // B1 — two lines, one size, and it is the size the LONGER line needed.
        ops[1].Unicode.ShouldBe("i");
        ops[2].Unicode.ShouldBe("a much longer second line");
        ops[1].SizePt.ShouldBe(ops[2].SizePt);
        ops[1].SizePt.ShouldBeLessThan(11.0);
        Advance(ops[2]).ShouldBeLessThanOrEqualTo(
            ContentGeometry.InnerWidth(WrapShrinkFixtures.TwentyCharsPt) + LayoutConstants.Eps);

        // C1 — shrinkToFit AND wrapText, which §8.7's preconditions exclude: drawn at its own size
        // and clipped like any other overflowing cell.
        ops[3].Unicode.ShouldBe(WrapShrinkFixtures.LongLine);
        ops[3].SizePt.ShouldBe(11.0);
    }

    [Fact]
    public void A_shrink_to_fit_number_is_sized_down_rather_than_hashed()
    {
        // §8.1's "no shrink-that-fits" through a committed workbook: fifteen digits in the 30 px
        // column would be `#` repeats without §8.7, and are a small number with it.
        IrTextOp number = Texts(WrapShrinkFixtures.ShrinkToFit, page: 1)[4];

        number.Unicode.ShouldNotContain("#");
        number.SizePt.ShouldBeLessThan(11.0);
        Advance(number).ShouldBeLessThanOrEqualTo(ShrinkInnerWidths[0] + LayoutConstants.Eps);
    }

    [Fact]
    public void A_hard_break_divides_a_cell_the_same_way_whether_or_not_it_asked_to_wrap()
    {
        // FS-03 OPEN-7's probe, as the engine answers it today: A1 states no wrap and B1 states
        // wrap, both carry "one" + U+000A + "two", and the two cells draw the same two lines at the
        // same two baselines. An Excel print of A1 is what settles the row; this pins what the
        // engine does meanwhile, so the answer is a diff rather than a rediscovery.
        IReadOnlyList<IrTextOp> ops = Texts(WrapShrinkFixtures.WrapHardLf, page: 0);

        ops[0].Unicode.ShouldBe("one");
        ops[1].Unicode.ShouldBe("two");
        ops[2].Unicode.ShouldBe("one");
        ops[3].Unicode.ShouldBe("two");

        // Same baselines, and the second is exactly one line height below the first.
        ops[2].YBaselinePt.ShouldBe(ops[0].YBaselinePt);
        ops[3].YBaselinePt.ShouldBe(ops[1].YBaselinePt);
        (ops[1].YBaselinePt - ops[0].YBaselinePt).ShouldBeGreaterThan(0.0);

        // Neither is clipped: a 60 pt row carries a two-line block at 11 pt with room to spare, so
        // the only cell clip on the page belongs to the long line.
        CellClips(WrapShrinkFixtures.WrapHardLf, page: 0).ShouldHaveSingleItem();
    }

    [Fact]
    public void An_empty_first_line_moves_the_line_that_draws_and_emits_nothing_itself()
    {
        // D1's text opens with the break, so line 1 is empty. It draws no op — an op with no glyphs
        // is one the IR would carry for nothing — and it still occupies its line height, which is
        // why the text that does draw sits on the SECOND baseline and not the first.
        IReadOnlyList<IrTextOp> ops = Texts(WrapShrinkFixtures.WrapHardLf, page: 0);

        ops.Count(static op => op.Unicode == "second line only").ShouldBe(1);
        IrTextOp only = ops.Single(static op => op.Unicode == "second line only");

        only.YBaselinePt.ShouldBe(ops[1].YBaselinePt);
        only.YBaselinePt.ShouldBeGreaterThan(ops[0].YBaselinePt);
    }

    [Fact]
    public void The_line_no_soft_break_can_divide_is_drawn_whole_clipped_and_reported()
    {
        // §8.5 step 2's absence, made visible and made honest at once. C1 asks to wrap, its one line
        // is far wider than the column, and this pass consumes no line-break-opportunity
        // classification to divide it with — so the line is drawn whole, §8.10 clips it, and the
        // compat report says `unsupported` rather than claiming the cell was wrapped.
        LayoutEngineRunResult run = LayoutEngineRun.Layout(WrapShrinkFixtures.WrapHardLf);
        IReadOnlyList<IrTextOp> ops = Texts(WrapShrinkFixtures.WrapHardLf, page: 0);

        IrTextOp wide = ops.Single(op => op.Unicode == WrapShrinkFixtures.LongLine);
        Advance(wide).ShouldBeGreaterThan(ContentGeometry.InnerWidth(WrapShrinkFixtures.TwentyCharsPt));

        IrRect clip = CellClips(WrapShrinkFixtures.WrapHardLf, page: 0).ShouldHaveSingleItem();
        clip.W.ShouldBe(ContentGeometry.InnerWidth(WrapShrinkFixtures.TwentyCharsPt));

        Statuses(run, Features.F_LAY_Wrap).ShouldBe([FeatureStatus.Rendered, FeatureStatus.Unsupported]);
        run.Report.Features
            .Single(static feature =>
                string.Equals(feature.Id, Features.F_LAY_Wrap, StringComparison.Ordinal)
                && feature.Status == FeatureStatus.Unsupported)
            .Detail.ShouldBe(CellContentLayout.WrapUnsupportedDetail);

        // No W3xxx: FS-03's table has no row for an unwrapped line and this release invents none.
        run.WarningsBeyondMetricSubstitution.ShouldBeEmpty();
    }

    /// <summary>One page's text ops, in paint order.</summary>
    private static IReadOnlyList<IrTextOp> Texts(string fixture, int page) =>
        [.. LayoutEngineRun.Layout(fixture).Result.Ir.Pages[page].Ops.OfType<IrTextOp>()];

    /// <summary>
    /// One page's <em>cell</em> clip rects — every <c>clipRect</c> but §12's page-body frame, which
    /// every page carries whatever its cells do.
    /// </summary>
    private static IReadOnlyList<IrRect> CellClips(string fixture, int page) =>
    [
        .. LayoutEngineRun.Layout(fixture).Result.Ir.Pages[page].Ops
            .OfType<IrClipRectOp>()
            .Select(static op => op.Rect)
            .Skip(1),
    ];

    /// <summary>An op's advance width — what the cell font made of its text at the size it drew.</summary>
    private static double Advance(IrTextOp op) => op.Glyphs.Sum(static glyph => glyph.AdvPt);

    /// <summary>The statuses one feature id carries in a run's report, in the report's own order.</summary>
    private static IReadOnlyList<FeatureStatus> Statuses(LayoutEngineRunResult run, string id) =>
    [
        .. run.Report.Features
            .Where(feature => string.Equals(feature.Id, id, StringComparison.Ordinal))
            .Select(static feature => feature.Status),
    ];
}
