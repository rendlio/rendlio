using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Report;
using ModelValue = Rendlio.Model.CellValue;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The two committed FS-03 §8.6 fixtures measured end to end — committed bytes through the real
/// parse and the engine — against the numbers §8.6 states, now that step 5 emits what steps 1–4
/// measure.
/// </summary>
/// <remarks>
/// <para>
/// <b>Targeted assertions beside a golden, not instead of one.</b> Each fixture also commits an
/// <c>expected.ir.json</c>, and <see cref="RotationFixtureRegeneration"/> pins it byte for byte. A
/// golden catches every change and explains none; the assertions here name which of them it was.
/// </para>
/// <para>
/// <b>What is measured, and how it is reached now that an angled cell carries no text op.</b> §8.6
/// step 5 turns each of an angled cell's runs into a <c>fillPath</c>, so the page no longer carries
/// the advance and the baseline these tests used to read <c>wB</c> and <c>hB</c> off. They are read
/// instead from <b>the same cells laid out under this workbook's own unrotated <c>xf</c></b>
/// (<see cref="RotationFixtures.UprightXf"/>) — the same text, the same face, the same box, the
/// angle taken off — which is exactly the block §8.6 step 1 says it divides. Reconstructing the
/// numbers from FS-06's metrics instead would be a second measurement free to disagree with the
/// pass's; taking them off a control cell keeps them the workbook's.
/// </para>
/// <para>
/// <b>And the turned ink is checked as ink.</b> <see cref="CellOps.Bounds(IReadOnlyList{IrFillPathOp})"/>
/// spans a path's own control points, which contains the curve — so what these assertions make of it
/// are containment claims (§8.6 step 4's "no spill, no overhang", §8.10's rect), never reach claims.
/// </para>
/// </remarks>
public sealed class RotationFixtureTests
{
    /// <summary>§8.1's inner width of <c>rotation-wrap</c>'s 20-character columns.</summary>
    private static double WrapInnerWidthPt => ContentGeometry.InnerWidth(RotationFixtures.TwentyCharsPt);

    /// <summary>§8.1's inner width of <c>rotation-45</c>'s default-width columns (§2.3's absence path).</summary>
    private static double AnglesInnerWidthPt =>
        ContentGeometry.InnerWidth(RotationFixtures.DefaultColumnWidthPt);

    [Fact]
    public void Every_angled_cell_is_outlines_and_only_the_unrotated_control_is_still_text()
    {
        // §8.6 step 5, as the shape of the page. The five angled cells of this sheet — B1, C1, D1,
        // E1 and A2 — carry no `text` op at all: each of their runs is an `IrFillPathOp` whose points
        // are that run's glyph outlines through step 3's matrix. A1 states `textRotation="0"` and is
        // untouched, which is what makes this a statement about the rotation rather than about the
        // page.
        LayoutEngineRunResult run = LayoutEngineRun.Layout(RotationFixtures.Rotation45);
        IReadOnlyList<IrOp> ops = run.Result.Ir.Pages[0].Ops;

        IrTextOp upright = ops.OfType<IrTextOp>().ShouldHaveSingleItem();
        upright.Unicode.ShouldBe(RotationFixtures.ShortWord);
        upright.SizePt.ShouldBe(LayoutEngineRun.NormalSizePt);

        // Six paths for five cells: B1, C1, D1 and E1 draw one line each, and A2's hard break makes
        // it two runs (§8.6 step 1 divides at U+000A whatever `wrapText` says). Each run is one
        // `fillPath`, which is what W3017's count below is a count of.
        IReadOnlyList<IrFillPathOp> paths = [.. ops.OfType<IrFillPathOp>()];
        paths.Count.ShouldBe(6);

        // Non-zero winding, every one of them: TrueType contours are wound so that an even-odd fill
        // hollows out every counter that overlaps its outer contour (GlyphOutlineSource's remarks).
        paths.ShouldAllBe(path => path.FillRule == IrFillRule.Nonzero);

        // The text colour, which is what §8.6 step 5's "(fill = text color)" asks for. Every cell
        // here states no colour, so FS-01 §6.7 rule 1's black is what the runs were drawn in — and it
        // is read off the upright control rather than spelled, so the two arms cannot drift.
        paths.ShouldAllBe(path => path.Rgba == upright.Rgba);

        // Nothing degenerate: FS-08 §3.1 has no empty path and IrValidator raises EmptyPath for one,
        // so a run whose every glyph is blank must emit no op rather than an op with no segments.
        paths.ShouldAllBe(path => path.Path.Count > 0);

        // Only the four commands FS-08 §3.1 admits, and no arcs — the producer pre-raises quadratics
        // to cubics by the exact identity, so a 'Q' reaching the IR would be a second decomposer.
        paths.SelectMany(static path => path.Path)
            .Select(static segment => segment.Cmd)
            .Distinct()
            .Order()
            .ShouldBe(['C', 'L', 'M', 'Z']);

        // No clip anywhere: every turned box fits the column it is drawn in — the sheet states no
        // `cols`, so §2.3's default width is what they fit in — and a page whose cells all fit skips
        // §8.10's wrapper entirely. It is a real question again after step 5, because the box §8.10
        // now measures is `w′` by `h′` and not the upright block that produced it.
        CellClips(RotationFixtures.Rotation45, page: 0).ShouldBeEmpty();

        // And the whole sheet is one page, which is what makes "five cells, five angles, one row" a
        // comparison rather than two pages of two and three.
        run.Result.Ir.Pages.Count.ShouldBe(1);
    }

    [Fact]
    public void A_turned_cell_stands_where_its_upright_twin_lay_and_covers_a_different_box()
    {
        // The one thing a golden of coordinates cannot say in a sentence: the rotation happened. Each
        // angled cell's ink spans §8.6 step 2's `w′` by `h′` for its own angle, against the same text
        // drawn upright — read from this workbook's own control cell rather than recomputed.
        double blockWidth = UprightAdvancePt(RotationFixtures.Rotation45, "Angles", "B1");
        double lineHeight = UprightLineHeightPt(RotationFixtures.Rotation45, "Angles", "A2");

        IReadOnlyList<CellContent> cells =
            LayoutCells(RotationFixtures.Rotation45, "Angles", "B1", "C1", "D1", "E1");

        for (int at = 0; at < RotationFixtures.AngledRotations.Count; at++)
        {
            int rotation = RotationFixtures.AngledRotations[at];
            int theta = RotationFixtures.SignedAngles[at];
            var box = RotatedBlock.Of(blockWidth, lineHeight, theta);
            IrRect ink = CellOps.Bounds(CellOps.Paths(cells[at]));

            // A containment claim, which is what a control-point hull supports: the ink of a block
            // §8.6 step 2 says is `w′` by `h′` fits inside a box of that size. It is a real
            // constraint at every angle here — at 90° the word stands up, and a pass that emitted
            // the glyphs unturned would need `wB` of width where this allows `lineHeight`.
            ink.W.ShouldBeLessThanOrEqualTo(box.WidthPt + LayoutConstants.Eps, $"w′ at @textRotation={rotation}");
            ink.H.ShouldBeLessThanOrEqualTo(box.HeightPt + LayoutConstants.Eps, $"h′ at @textRotation={rotation}");
        }

        // The two quarter turns are where the claim bites hardest, and they are the two the FS's own
        // mapping sends to +90 and −90 — one from each half of `@textRotation`'s range. There the
        // word is taller than it is wide, which is the opposite of every upright cell on the page.
        blockWidth.ShouldBeGreaterThan(lineHeight);
        foreach (CellContent standing in new[] { cells[1], cells[3] })
        {
            IrRect ink = CellOps.Bounds(CellOps.Paths(standing));
            ink.H.ShouldBeGreaterThan(ink.W);
            ink.H.ShouldBeGreaterThan(lineHeight);
        }

        // And the control that makes that a statement about the turn: at ±1° — @textRotation 91 — the
        // ink is still a lying-down word, wider than it is tall. A pass that turned every angled cell
        // by the same amount is red here and green above.
        IrRect nearlyUpright = CellOps.Bounds(CellOps.Paths(cells[2]));
        nearlyUpright.W.ShouldBeGreaterThan(nearlyUpright.H);

        // §8.6 step 4's "no spill, no overhang", as ink rather than as a rect: every turned cell's
        // own points sit inside its inner box, on both axes, without §8.10 having had to clip
        // anything. The containment direction is the one a control-point hull can establish.
        foreach (CellContent cell in cells)
        {
            IrRect ink = CellOps.Bounds(CellOps.Paths(cell));
            ink.X.ShouldBeGreaterThanOrEqualTo(LayoutConstants.HorizontalTextInsetPt - LayoutConstants.Eps);
            (ink.X + ink.W).ShouldBeLessThanOrEqualTo(
                LayoutConstants.HorizontalTextInsetPt + AnglesInnerWidthPt + LayoutConstants.Eps);
            ink.Y.ShouldBeGreaterThanOrEqualTo(0.0 - LayoutConstants.Eps);
            (ink.Y + ink.H).ShouldBeLessThanOrEqualTo(
                RotationFixtures.FixedRowHeightPt + LayoutConstants.Eps);
        }
    }

    [Fact]
    public void The_bounding_box_identities_hold_at_every_angle_the_fixture_states()
    {
        // §8.6 step 2 over the block this workbook really produced: `wB` is the advance the same word
        // draws unrotated and `hB` is one line height, both taken off the cells rather than assumed.
        double blockWidth = UprightAdvancePt(RotationFixtures.Rotation45, "Angles", "B1");
        double lineHeight = UprightLineHeightPt(RotationFixtures.Rotation45, "Angles", "A2");

        for (int at = 0; at < RotationFixtures.AngledRotations.Count; at++)
        {
            int rotation = RotationFixtures.AngledRotations[at];
            int theta = RotationFixtures.SignedAngles[at];

            // The mapping first, against the values this file declares rather than against the code.
            (CellAlignment.Default with { TextRotation = rotation }).AngleDegrees
                .ShouldBe(theta, $"@textRotation={rotation}");

            var box = RotatedBlock.Of(blockWidth, lineHeight, theta);

            box.WidthPt.ShouldBe(
                (blockWidth * Math.Abs(DegreeTrig.Cos(theta))) + (lineHeight * Math.Abs(DegreeTrig.Sin(theta))),
                $"w′ at @textRotation={rotation}");
            box.HeightPt.ShouldBe(
                (blockWidth * Math.Abs(DegreeTrig.Sin(theta))) + (lineHeight * Math.Abs(DegreeTrig.Cos(theta))),
                $"h′ at @textRotation={rotation}");
        }

        // The two quarter turns swap the sides exactly, and they are @textRotation 90 and 180 — the
        // two the FS's own mapping sends to +90 and −90, one from each half of its range.
        RotatedBlock.Of(blockWidth, lineHeight, 90).HeightPt.ShouldBe(blockWidth);
        RotatedBlock.Of(blockWidth, lineHeight, -90).HeightPt.ShouldBe(blockWidth);

        // And a wide line standing up needs a taller row than lying down, which is the whole reason
        // §3.2 step 3 asks §8.6 for a height at all.
        blockWidth.ShouldBeGreaterThan(lineHeight);
        RotatedBlock.Of(blockWidth, lineHeight, 45).HeightPt.ShouldBeGreaterThan(lineHeight);
    }

    [Fact]
    public void A_hard_break_divides_a_rotated_cell_and_doubles_the_block_it_rotates()
    {
        // §8.6 step 1: "lay out the text as unrotated lines (hard LF only)". A2 carries one break, so
        // it is two runs — two `fillPath` ops after step 5 — and its `hB` is two line heights, which
        // changes both terms of step 2.
        IReadOnlyList<IrTextOp> control = UprightOps(RotationFixtures.Rotation45, "Angles", "A2");
        control.Select(static op => op.Unicode).ShouldBe(["one", "two"]);

        double lineHeight = control[1].YBaselinePt - control[0].YBaselinePt;
        lineHeight.ShouldBeGreaterThan(0.0);

        double blockWidth = control.Max(Advance);
        var two = RotatedBlock.Of(blockWidth, 2.0 * lineHeight, 45);
        var one = RotatedBlock.Of(blockWidth, lineHeight, 45);

        two.HeightPt.ShouldBeGreaterThan(one.HeightPt);
        two.WidthPt.ShouldBeGreaterThan(one.WidthPt);

        // The division survives the turn: the angled cell is two paths and not one, so a reader of
        // the golden sees two runs where the FS says two lines. It is the same count the control has.
        CellContent angled = LayoutCells(RotationFixtures.Rotation45, "Angles", "A2")[0];
        angled.LineCount.ShouldBe(2);
        CellOps.Paths(angled).Count.ShouldBe(2);
    }

    [Fact]
    public void Every_angled_cell_is_rendered_once_and_the_sheet_owes_exactly_one_W3017()
    {
        // What §8.6 owes now that step 5 draws what steps 1–4 measure, at two different cadences.
        //
        // The feature entry is FS-09 §6's and its cadence is the CELL: one aggregate, `rendered`, one
        // occurrence per angled cell, and the five cells of this workbook that state an angle — B1,
        // C1, D1, E1 and A2 — are exactly its locations. A1 states `textRotation="0"` and is not
        // among them.
        LayoutEngineRunResult run = LayoutEngineRun.Layout(RotationFixtures.Rotation45);

        FeatureEntry rotation = run.Feature(Features.F_LAY_Rotation, FeatureStatus.Rendered);
        rotation.Count.ShouldBe(5);
        rotation.Detail.ShouldBeNull();
        // FS-09 §6 orders an aggregate's locations rather than keeping the order the cells were
        // walked in, so A2 leads even though row 1 was laid out first.
        rotation.Locations.Select(static location => location.Ref).ShouldBe(["A2", "B1", "C1", "D1", "E1"]);

        // One row for the id, not two: nothing here is `unsupported`, because every one of these
        // cells resolved to a face that carries outlines and was flattened.
        Statuses(run, Features.F_LAY_Rotation).ShouldBe([FeatureStatus.Rendered]);

        // W3017's cadence is the SHEET, and its count is the runs. Six, not five: A2's hard break
        // makes it two runs of one cell, and the row is worded over runs.
        ReportWarning outlined = run.Warning(Rendlio.Layout.LayoutWarnings.RotatedRunsOutlined);
        outlined.Severity.ShouldBe(WarningSeverity.Info);
        outlined.Message.ShouldBe("6 rotated text runs emitted as outlines; not text-extractable");

        // The sheet and not a cell: §16 words the row over the sheet, so its location names one.
        outlined.Location.ShouldNotBeNull();
        outlined.Location!.Sheet.ShouldBe("Angles");
        outlined.Location.Ref.ShouldBeNull();

        // The count really is the page's, which is what makes it a reading rather than a tally: every
        // `fillPath` on the page came from a run, because no cell here is decorated.
        run.Result.Ir.Pages[0].Ops.OfType<IrFillPathOp>().Count().ShouldBe(6);

        // And W3017 is the only W3xxx this workbook owes.
        run.LayoutWarnings.Select(static warning => warning.Code)
            .ShouldBe([Rendlio.Layout.LayoutWarnings.RotatedRunsOutlined]);
    }

    [Fact]
    public void Rotation_suppresses_the_soft_fill_and_the_unrotated_control_is_divided_by_it()
    {
        // FS-03 OPEN-11's provisional, pinned from both sides. A1 states rotation 45 AND
        // `wrapText="1"` over a line far wider than its column; §8.6 step 1 says soft wrap is not
        // applied to rotated text, so no soft break was owed it and it earns no `F-LAY-wrap` entry
        // at all. B1 states the same text and the same wrap WITHOUT the rotation, and §8.5 step 2
        // divides it — `rendered`, which is the entry a faithfully wrapped cell earns. The
        // difference between the two cells is the rotation and nothing else.
        //
        // The report arm below told the two cells apart before §8.5 step 2 landed as well — B1's
        // entry was `unsupported` then and is `rendered` now. What step 2 changed is that the
        // difference reached the PAGE: while the fill was absent both cells were drawn whole, so
        // an engine that wrapped nothing at all satisfied the ink arm of this claim too. That arm
        // is `The_rotated_cell_is_drawn_whole_where_its_unrotated_control_is_divided`.
        LayoutEngineRunResult run = LayoutEngineRun.Layout(RotationFixtures.RotationWrap);

        Statuses(run, Features.F_LAY_Wrap).ShouldBe([FeatureStatus.Rendered]);
        FeatureEntry wrap = run.Feature(Features.F_LAY_Wrap, FeatureStatus.Rendered);
        wrap.Count.ShouldBe(1);
        wrap.Locations.Select(static location => location.Ref).ShouldBe(["B1"]);

        // And the rotated cell is `rendered` at its own id now that step 5 draws it.
        FeatureEntry rotation = run.Feature(Features.F_LAY_Rotation, FeatureStatus.Rendered);
        rotation.Count.ShouldBe(1);
        rotation.Locations.Select(static location => location.Ref).ShouldBe(["A1"]);

        // One angled cell of one line, so this sheet's W3017 counts one — the smallest count the row
        // can carry, and the arm that separates "count the runs" from "count the cells" nowhere but
        // on `rotation-45`.
        run.Warning(Rendlio.Layout.LayoutWarnings.RotatedRunsOutlined).Message
            .ShouldBe("1 rotated text runs emitted as outlines; not text-extractable");

        // §8.5 step 2 is a faithful rendering that owes no code, so W3017 is the only one raised.
        run.LayoutWarnings.Select(static warning => warning.Code)
            .ShouldBe([Rendlio.Layout.LayoutWarnings.RotatedRunsOutlined]);
    }

    [Fact]
    public void An_angled_cell_divided_by_a_hard_break_still_earns_the_wrap_entry()
    {
        // The other half of the sentence above, and the half no assertion held until now. §8.6 step
        // 1 takes an angled cell out of §8.5 step 2's SOFT fill and leaves §8.5 step 1's HARD-LF
        // division exactly where it was — so an angled cell carrying a break is still a divided
        // cell, and `ReportContent`'s second arm (`wraps || lineCount > 1`) files it `rendered`.
        // That entry is faithful rather than a leak: the division really did happen, and FS-03's
        // own sentence is careful to say a rotated cell is never a §8.5 step *2* occurrence, which
        // stays true of it. What must not be read into "an angled cell earns no `F-LAY-wrap` entry
        // at all" — true of every SINGLE-LINE angled cell, and of nothing else — is the general
        // rule; this test is what stands between the two readings.
        //
        // Why THIS workbook can attribute the entry and no other assertion in the project can: A2
        // and B1 are written with the same `cellXfs` index — the same angle, the same
        // `vertical="top"`, the same absent `wrapText` — and differ only in that A2's text carries
        // one U+000A. That index is read off the parse below rather than trusted, so the two cells
        // cannot drift apart without this failing.
        LayoutEngineRunResult run = LayoutEngineRun.Layout(RotationFixtures.Rotation45);

        Cell a2 = CellOf(run, "A2");
        Cell b1 = CellOf(run, "B1");
        a2.XfIndex.ShouldNotBeNull();
        a2.XfIndex.ShouldBe(b1.XfIndex);
        PlainText(a2).ShouldBe(RotationFixtures.TwoLines);
        PlainText(b1).ShouldBe(RotationFixtures.ShortWord);

        // The exclusion held, on the very format the entry below is earned under: the cell is
        // angled, and §8.5's fill does not apply to it.
        CellAlignment alignment = run.Parse.Styles.Resolve(a2.XfIndex.Value).Alignment;
        CellContentLayout.AngledRotation(alignment).ShouldBe(45);
        CellContentLayout.WrapApplies(alignment).ShouldBeFalse();

        // And the entry is earned anyway, at the one angled cell of the five that step 1 divided.
        // B1, C1, D1 and E1 state the same four angles over one line each and are not among them.
        Statuses(run, Features.F_LAY_Wrap).ShouldBe([FeatureStatus.Rendered]);
        FeatureEntry wrap = run.Feature(Features.F_LAY_Wrap, FeatureStatus.Rendered);
        wrap.Count.ShouldBe(1);
        wrap.Locations.Select(static location => location.Ref).ShouldBe(["A2"]);

        // `rendered` and not `approximated`: the approximated arm is §17's skip-overflow one, which
        // carries a detail string with it, and this block fits the cell it is drawn in.
        wrap.Detail.ShouldBeNull();
    }

    [Fact]
    public void The_rotated_cell_is_emitted_whole_where_its_unrotated_control_is_divided()
    {
        // OPEN-11's two questions on one page, as ink rather than as report rows.
        //
        // The suppression: A1 draws its line as ONE run — one `fillPath` after step 5 — where B1,
        // same text and same `wrapText` without the angle, is divided by §8.5 step 2 into three that
        // each fit inside the column. That difference is the whole point of the fixture and step 5
        // leaves it alone: what changed is how the undivided line is drawn, not that it is undivided.
        IReadOnlyList<CellContent> cells = LayoutCells(RotationFixtures.RotationWrap, "Wrap", "A1", "B1");
        CellContent rotated = cells[0];
        IReadOnlyList<IrTextOp> control = CellOps.Text(cells[1]);

        rotated.LineCount.ShouldBe(1);
        CellOps.Paths(rotated).ShouldHaveSingleItem();

        control.Count.ShouldBe(3);
        control.ShouldAllBe(op => Advance(op) <= WrapInnerWidthPt);
        string.Concat(control.Select(static op => op.Unicode)).ShouldBe(RotationFixtures.LongLine);

        // The undivided line is still far wider than the column it is drawn in — read from the same
        // cell under this workbook's unrotated xf, which is the block §8.6 step 1 divided.
        double blockWidth = UprightAdvancePt(RotationFixtures.RotationWrap, "Wrap", "A1");
        blockWidth.ShouldBeGreaterThan(WrapInnerWidthPt);

        // OPEN-11's second question, "how does clipping land at cell bounds?", answered as far as
        // §8.6 answers it — and this cell is the extreme of it. Step 3 anchors a box of `w′` by `h′`
        // at the inner box's top-left (§8.2 `general` over text is left, §8.3 states `top`), step 4
        // clips to the cell rect, and here that box overruns the cell on BOTH axes — a 45° turn of a
        // line several columns long is 185 pt square where the cell is 60 pt tall and 105.75 pt
        // wide inside its insets. So the wrapper is owed, and what survives it is NOTHING — the clip
        // rect and the turned run are disjoint, because the run travels along the box's anti-diagonal
        // from a corner some 125 pt below the row and so never enters the cell.
        // `What_survives_this_cells_clip_is_measured_and_it_is_none_of_it` is where that is measured
        // rather than described; this method's own claim is only that the cell was emitted whole.
        //
        // That is the section read as written and not a defect of this pass: `h′` is what §3.2 grows
        // a row by, and this workbook states `customHeight="1"` on every row precisely so that it
        // cannot (RotationFixtures' own remarks). A row free to grow would carry the turned block.
        // `h′` is the pass's own published number, and at θ = 45 it is also `w′` — |sin| and |cos|
        // are equal there, so step 2's two formulas coincide and one reading covers both axes.
        rotated.RotatedHeightPt.ShouldNotBeNull();
        double turned = rotated.RotatedHeightPt.Value;
        turned.ShouldBeGreaterThan(3.0 * RotationFixtures.FixedRowHeightPt);
        turned.ShouldBeGreaterThan(1.5 * WrapInnerWidthPt);
        turned.ShouldBeGreaterThan(blockWidth * DegreeTrig.Sin(45));

        IReadOnlyList<IrRect> clips = CellClips(RotationFixtures.RotationWrap, page: 0);
        clips.Count.ShouldBe(1);
        clips.ShouldAllBe(clip => clip.W == WrapInnerWidthPt);

        // The clip is the cell's own height, so nothing reaches the row above or below it.
        clips.ShouldAllBe(clip => clip.H == RotationFixtures.FixedRowHeightPt);

        // And it is the ROTATED cell's, not the control's: it opens at column A's inner edge and
        // closes before the leftmost of the three lines the fill produced in column B. The control
        // needs no clip at all — step 2's fill made each of its three lines fit.
        IReadOnlyList<IrTextOp> painted = Texts(RotationFixtures.RotationWrap, page: 0);
        painted.Count.ShouldBe(3);
        painted.ShouldAllBe(op => op.Unicode != RotationFixtures.LongLine);

        double controlLeft = painted.Min(static op => op.XPt);
        clips.ShouldAllBe(clip => clip.X + clip.W < controlLeft);
    }

    [Fact]
    public void What_survives_this_cells_clip_is_measured_and_it_is_none_of_it()
    {
        // How much of `A1` the wrapper actually leaves, asserted rather than described. Every other
        // claim about this cell is about the clip's RECT — its width, its height, where it closes —
        // and none of them says what is inside it, so "the extreme of step 4" has never been a
        // number here. It is one now, and the number is zero: the whole of the turned run is outside
        // the rect that clips it, and the nearest it comes is 12.4 pt.
        //
        // Why it lands that way, which is not the picture "leaves the cell almost at once" gives:
        // step 3 anchors a 185 pt box at the inner box's top-left, and a +45° run occupies that
        // box's anti-diagonal from the BOTTOM-left corner to the top-right one. The bottom-left
        // corner is ~125 pt below a 60 pt row, so the run starts well outside the cell and PASSES it
        // rather than travelling away: `x + y` is constant along a +45° run, so it runs parallel
        // to the cell's anti-diagonal frontier — nearest at about 12 pt, reached mid-run,
        // and crossing at no point. `The_turned_run_passes_this_cell_rather_than_receding_from_it`
        // reads that axis. It never enters. A cell whose row could grow (§3.2 step 3) carries the same
        // block whole; this workbook states `customHeight="1"` on every row precisely so it cannot.
        CellContent rotated = LayoutCells(RotationFixtures.RotationWrap, "Wrap", "A1")[0];
        IrRect clip = rotated.Clip.ShouldNotBeNull();
        IReadOnlyList<IrPathSeg> path = CellOps.Paths(rotated).ShouldHaveSingleItem().Path;

        // Preconditions, so a pass cannot mean "there was nothing to clip". The cell really did emit
        // a large path, and the clip really is the cell's own box rather than something degenerate.
        path.Count.ShouldBeGreaterThan(1_000);
        clip.W.ShouldBe(WrapInnerWidthPt, LayoutConstants.Eps);
        clip.H.ShouldBe(RotationFixtures.FixedRowHeightPt, LayoutConstants.Eps);

        // The claim, as a separating line rather than as a scan of the ink.
        //
        // A +45° turn leaves `x + y` CONSTANT along the direction the run travels and growing across
        // it — the opposite way round from "the quantity grows as the run advances", and the reason
        // ONE line `x + y = k` can hold the whole block on its far side. That is asserted here and
        // not assumed: the path's spread in `x + y` is a fraction of its spread in `x − y`, which is
        // where a +45° advance puts the run's length (13.5 pt against 351 pt on this golden). The two
        // are then separated whenever every point of the path is beyond the clip's far corner — exact
        // for a path of cubics where a scan of sampled curve points would not be, because a
        // half-plane is CONVEX and a Bézier lies inside the hull of its control points: the control
        // points satisfying the inequality is the whole curve satisfying it, and the rect, being
        // inside the complementary half-plane, cannot hold any of it.
        double reach = clip.X + clip.W + clip.Y + clip.H;
        IReadOnlyList<double> across = Diagonal(path, 1.0);
        IReadOnlyList<double> along = Diagonal(path, -1.0);

        (across.Max() - across.Min()).ShouldBeLessThan(0.1 * (along.Max() - along.Min()));
        across.Min().ShouldBeGreaterThan(reach + 10.0);
    }

    [Fact]
    public void The_turned_run_passes_this_cell_rather_than_receding_from_it()
    {
        // The other diagonal, which is the axis every assertion about this cell is blind to.
        //
        // `What_survives_this_cells_clip_is_measured_and_it_is_none_of_it` separates the run from its
        // clip along `x + y`, and that separation is exact. It is also **invariant** under sliding
        // the whole block along its own anti-diagonal: a shift by `t·(1, −1)` leaves every `x + y`
        // unchanged. So the block could be moved two hundred points up-and-right, out of any
        // relation to the cell step 3 anchored it in, and every `across` assertion there would still
        // pass — as would the box arithmetic, which never looks at position. What fixes the block's
        // place along that axis is `x − y`, and nothing in the tree reads it. This does.
        //
        // Read on that axis the run does not recede from the cell, it **passes** it. The corner of
        // the clip rect the run comes nearest to is its far one — largest `x + y` — and the foot of
        // the perpendicular from that corner onto the run lands strictly INSIDE the run's own span.
        // So the run closes on the cell over roughly its first two thirds, coming within 12.4 pt
        // of that corner — which itself sits 10.6 pt from the separating line, measured
        // perpendicular — and only then draws away. "Begins outside the cell" is the right half
        // of §8.6 step 4's intuition pump; "and travels away from it" is the wrong half of the
        // same sentence.
        CellContent rotated = LayoutCells(RotationFixtures.RotationWrap, "Wrap", "A1")[0];
        IrRect clip = rotated.Clip.ShouldNotBeNull();
        IReadOnlyList<IrPathSeg> path = CellOps.Paths(rotated).ShouldHaveSingleItem().Path;

        // Preconditions, so no arm below can pass on a degenerate path: the cell emitted a large one
        // and the run really is long on the axis a ±45° turn puts its length on.
        path.Count.ShouldBeGreaterThan(1_000);
        IReadOnlyList<double> along = Diagonal(path, -1.0);
        double lowest = along.Min();
        double highest = along.Max();
        (highest - lowest).ShouldBeGreaterThan(4.0 * RotationFixtures.FixedRowHeightPt);

        // 1. The corner the run comes nearest is one it reaches past on BOTH sides — its `x − y`
        //    lies in the middle half of the run's own span (measured: 63 %). A slide along the
        //    anti-diagonal in either direction eventually reds this, and only this.
        double cornerAlong = clip.X + clip.W - (clip.Y + clip.H);
        double reachedAlong = (cornerAlong - lowest) / (highest - lowest);
        reachedAlong.ShouldBeGreaterThan(0.25);
        reachedAlong.ShouldBeLessThan(0.75);

        // 2. And the distance itself, so "passes" is measured rather than read off one coordinate.
        //    Over the path's own points the nearest approach to the clip rect is a small fraction of
        //    the gap at EITHER end of the run: it closes on the cell and then opens away again. A
        //    run that genuinely receded would attain its minimum at an end, not between them.
        IReadOnlyList<(double Along, double Gap)> walk =
        [
            .. Points(path).Select(point => (point.X - point.Y, GapToRect(point, clip))),
        ];

        double nearest = walk.Min(static step => step.Gap);
        double atLowEnd = walk.MinBy(static step => step.Along).Gap;
        double atHighEnd = walk.MaxBy(static step => step.Along).Gap;

        nearest.ShouldBeGreaterThan(0.0);
        nearest.ShouldBeLessThan(0.25 * Math.Min(atLowEnd, atHighEnd));

        // 3. The half of that sentence which IS right, pinned beside the half that is not: the end
        //    the run opens at sits far below the row it belongs to — more than a row and a half of
        //    clear space under the row's bottom edge, which is where "some 125 pt below a 60 pt row"
        //    comes from.
        double lowestInk = Points(path).Max(static point => point.Y);
        (lowestInk - (clip.Y + clip.H)).ShouldBeGreaterThan(1.5 * RotationFixtures.FixedRowHeightPt);
    }

    [Fact]
    public void Rotated_cells_publish_the_h_prime_the_auto_height_seam_will_read()
    {
        // The cell pass's own number, read where the auto-height sibling's will be read from —
        // through CellContentLayout rather than through the page, because the IR does not carry it.
        // This is what holds the pass's `wB` and `hB` the right way round: swapping them leaves the
        // page's op COUNT unchanged and every report assertion above passing.
        // **Two arms, because no single cell can hold both halves of the claim.** The seam is called
        // as `ContentHeightPt(widestLinePt, blockHeight, θ)`, and each argument fails differently:
        //
        //   C1 (θ = +90, one line) pins the ORDER. The table's cos is exactly 0 there, so `h′` is
        //   exactly `wB` — no tolerance, and a swap turns the answer into the line height, which is
        //   a fifth of it. It cannot pin `hB`'s value, precisely because that value is multiplied
        //   by zero.
        //
        //   A2 (θ = +45, TWO lines) pins `hB`'s VALUE, which is the half C1 is blind to: the block
        //   is two line heights and `cos 45°` is not zero, so a seam handed ONE line height instead
        //   of the block's is short by `lineHeight·cos 45°` — about 9.5 pt here. It is in turn blind
        //   to the order, since sin and cos are equal at 45°.
        //
        // Both cells go through one pass, as PageContent's does.
        IReadOnlyList<CellContent> cells = LayoutCells(RotationFixtures.Rotation45, "Angles", "C1", "A1", "A2");
        CellContent rotated = cells[0];
        CellContent upright = cells[1];
        CellContent twoLine = cells[2];

        upright.RotatedHeightPt.ShouldBeNull();
        rotated.LineCount.ShouldBe(1);

        double blockWidth = UprightAdvancePt(RotationFixtures.Rotation45, "Angles", "C1");
        double lineHeight = UprightLineHeightPt(RotationFixtures.Rotation45, "Angles", "A2");

        rotated.RotatedHeightPt.ShouldNotBeNull();
        rotated.RotatedHeightPt.Value.ShouldBe(blockWidth);
        rotated.RotatedHeightPt.Value.ShouldBe(RotatedBlock.ContentHeightPt(blockWidth, lineHeight, 90));

        // The swap C1 catches, spelled out: a standing line needs its own advance and a lying one
        // needs its line height, and the workbook's word is several times as wide as it is tall
        // (RotationFixtures.ShortWord).
        blockWidth.ShouldBeGreaterThan(lineHeight);
        RotatedBlock.ContentHeightPt(lineHeight, blockWidth, 90).ShouldBe(lineHeight);

        // A2's arm. Its `hB` is read off the ops its own unrotated twin produced — consecutive
        // baselines are one line height apart (§8.3) — so the expectation is built from the cell's
        // own numbers and not from a second reading of the workbook.
        twoLine.LineCount.ShouldBe(2);
        IReadOnlyList<IrTextOp> twoLineOps = UprightOps(RotationFixtures.Rotation45, "Angles", "A2");
        twoLineOps.Count.ShouldBe(2);

        double twoLineWidth = twoLineOps.Max(Advance);
        double twoLineHeight = twoLineOps[1].YBaselinePt - twoLineOps[0].YBaselinePt;
        twoLineHeight.ShouldBeGreaterThan(0.0);

        // §8.6 step 2's h′ over this cell's own block, transcribed rather than delegated.
        twoLine.RotatedHeightPt.ShouldNotBeNull();
        twoLine.RotatedHeightPt.Value.ShouldBe(
            (twoLineWidth * DegreeTrig.Sin(45)) + (2.0 * twoLineHeight * DegreeTrig.Cos(45)),
            1e-9);

        // And the defect that arm exists to kill, named: a seam handed one line height rather than
        // the block's two is short by `lineHeight·cos 45°`, and is green in every other assertion in
        // this file.
        twoLine.RotatedHeightPt.Value.ShouldNotBe(
            RotatedBlock.ContentHeightPt(twoLineWidth, twoLineHeight, 45));
    }

    /// <summary>
    /// Lays named cells of one committed fixture out directly, through the pass the page walk uses,
    /// so a test can read what <see cref="CellContent"/> carries beyond the IR.
    /// </summary>
    /// <remarks>
    /// Every cell goes through one <see cref="CellContentLayout"/> over one report builder, which is
    /// the arrangement <see cref="PageContent"/> has: a pass that carried anything between cells
    /// would show up as a later answer depending on an earlier one.
    /// </remarks>
    /// <param name="fixture">The <c>AREA/name</c> id.</param>
    /// <param name="sheetName">The sheet the cells are on.</param>
    /// <param name="a1Refs">The cells, in the order the answers come back.</param>
    /// <returns>What the pass produced for each, index-aligned with <paramref name="a1Refs"/>.</returns>
    private static IReadOnlyList<CellContent> LayoutCells(
        string fixture,
        string sheetName,
        params string[] a1Refs) => LayoutCells(fixture, sheetName, xfOverride: null, a1Refs);

    /// <summary>
    /// The same cells laid out under the workbook's own <b>unrotated</b> <c>xf</c> — the block §8.6
    /// step 1 divides, drawn as <c>text</c> ops a test can measure.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Why the numbers come from here and not from the page.</b> After step 5 an angled cell
    /// carries no advance and no baseline: it is a path. <c>wB</c> and <c>hB</c> are still needed —
    /// §8.6 step 2 is stated in them — and there are two ways to get them. Recomputing from FS-06's
    /// metrics would be a second measurement, free to agree with the FS and disagree with the pass.
    /// Laying the same cell out with the angle taken off is not: <see cref="RotationFixtures.UprightXf"/>
    /// is a row of this workbook's own <c>cellXfs</c>, stating <c>vertical="top"</c> and no rotation,
    /// and <see cref="RotationFixtureRegeneration"/> pins that it is. Same text, same face, same box,
    /// one attribute different — which is what step 1 says the block is.
    /// </para>
    /// <para>
    /// It also means these tests would notice a change that moved the upright pass and the angled one
    /// together, since the two now share every number but the angle.
    /// </para>
    /// </remarks>
    /// <param name="fixture">The <c>AREA/name</c> id.</param>
    /// <param name="sheetName">The sheet the cell is on.</param>
    /// <param name="a1Ref">The cell.</param>
    /// <returns>The cell's <c>text</c> ops, in paint order.</returns>
    private static IReadOnlyList<IrTextOp> UprightOps(string fixture, string sheetName, string a1Ref)
    {
        LayoutFixtureRunResult parse = LayoutFixtureRun.Read(fixture);
        CellFormat upright = parse.Styles.Resolve(RotationFixtures.UprightXf);
        upright.Alignment.TextRotation.ShouldBe(0, "the control xf states no rotation");

        return CellOps.Text(LayoutCells(fixture, sheetName, upright, a1Ref)[0]);
    }

    /// <summary>The advance one cell's text draws with the angle taken off — §8.6 step 1's <c>wB</c>.</summary>
    /// <param name="fixture">The <c>AREA/name</c> id.</param>
    /// <param name="sheetName">The sheet the cell is on.</param>
    /// <param name="a1Ref">The cell.</param>
    /// <returns>The widest line's advance, in points.</returns>
    private static double UprightAdvancePt(string fixture, string sheetName, string a1Ref) =>
        UprightOps(fixture, sheetName, a1Ref).Max(Advance);

    /// <summary>
    /// The line height of the fixture's one font, measured on a cell §8.6 step 1 divided: the gap
    /// between the two baselines its unrotated twin draws.
    /// </summary>
    /// <param name="fixture">The <c>AREA/name</c> id.</param>
    /// <param name="sheetName">The sheet the cell is on.</param>
    /// <param name="a1Ref">A cell whose text carries exactly one hard break.</param>
    /// <returns>The line height, in points.</returns>
    private static double UprightLineHeightPt(string fixture, string sheetName, string a1Ref)
    {
        IReadOnlyList<IrTextOp> ops = UprightOps(fixture, sheetName, a1Ref);
        ops.Count.ShouldBe(2, $"{a1Ref} carries one hard break, so it draws two lines");
        return ops[1].YBaselinePt - ops[0].YBaselinePt;
    }

    /// <summary>Lays named cells out, optionally under a format other than the one the sheet states.</summary>
    /// <param name="fixture">The <c>AREA/name</c> id.</param>
    /// <param name="sheetName">The sheet the cells are on.</param>
    /// <param name="xfOverride">The format to lay them out under, or <see langword="null"/> for the sheet's own.</param>
    /// <param name="a1Refs">The cells.</param>
    /// <returns>What the pass produced for each.</returns>
    private static IReadOnlyList<CellContent> LayoutCells(
        string fixture,
        string sheetName,
        CellFormat? xfOverride,
        params string[] a1Refs)
    {
        LayoutFixtureRunResult parse = LayoutFixtureRun.Read(fixture);
        Sheet sheet = parse.Workbook.Sheets.Single(candidate =>
            string.Equals(candidate.Name, sheetName, StringComparison.Ordinal));

        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(report);

        SheetGrid grid = SheetGridBuilder.Build(
            sheet,
            Extent(sheet),
            LayoutEngineRun.NormalFace,
            LayoutEngineRun.NormalSizePt,
            report);

        var pass = new CellContentLayout(
            text.Shaper,
            new CellFonts(parse.Styles, text.Fonts, LayoutEngineRun.NormalFace, LayoutEngineRun.NormalSizePt),
            new CellDisplayFormatter(parse.Styles, CultureSpec.EnUs, parse.Workbook.DateSystem, report),
            parse.Styles,
            report);

        return [.. a1Refs.Select(Layout)];

        CellContent Layout(string a1)
        {
            CellRef reference = TestSheets.Ref(a1);
            Row row = sheet.Rows.Single(candidate => candidate.Index1 == reference.Row1);
            Cell cell = row.Cells.Single(candidate => candidate.Ref.Col1 == reference.Col1);

            return pass.Layout(new CellSite(
                sheet,
                row,
                cell,
                xfOverride ?? parse.Styles.Resolve(StyleTable.StyleIndexFor(cell, row, sheet.Columns)),
                CellContentLayout.ColumnWidth(grid, reference.Col1),
                row.HeightPt!.Value,
                grid.Cols[0].Index,
                grid.Cols[^1].Index,
                grid,
                MergeIndex.Empty,
                ErrorDisplay.Displayed))
                .ShouldNotBeNull(a1);
        }
    }

    /// <summary>The rectangle a sheet's own cells address — the range these single-page fixtures fill.</summary>
    private static CellRange Extent(Sheet sheet)
    {
        int lastRow = sheet.Rows[^1].Index1;
        int lastColumn = sheet.Rows.Max(static row => row.Cells.Max(static cell => cell.Ref.Col1));

        return new CellRange(new CellRef(1, 1), new CellRef(lastRow, lastColumn));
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

    /// <summary>
    /// Every point of a path as <c>x + sign·y</c> — one of the two diagonals a ±45° turn is read
    /// along. Control points and on-curve points alike, which is what makes a conclusion drawn from
    /// them exact for the curve: a Bézier lies inside the hull of the points listed for it.
    /// </summary>
    /// <param name="path">The segments, as emitted.</param>
    /// <param name="sign"><c>1</c> for <c>x + y</c>, <c>-1</c> for <c>x − y</c>.</param>
    /// <returns>One value per point, in emission order.</returns>
    private static IReadOnlyList<double> Diagonal(IReadOnlyList<IrPathSeg> path, double sign) =>
    [
        .. path.SelectMany(segment => Enumerable
            .Range(0, segment.Args.Length / 2)
            .Select(at => segment.Args[2 * at] + (sign * segment.Args[(2 * at) + 1]))),
    ];

    /// <summary>
    /// Every point a path lists, as a pair — control points and on-curve points alike, in emission
    /// order. The companion of <see cref="Diagonal"/> for claims that need both coordinates.
    /// </summary>
    /// <param name="path">The segments, as emitted.</param>
    /// <returns>One pair per point, in emission order.</returns>
    private static IReadOnlyList<(double X, double Y)> Points(IReadOnlyList<IrPathSeg> path) =>
    [
        .. path.SelectMany(segment => Enumerable
            .Range(0, segment.Args.Length / 2)
            .Select(at => (segment.Args[2 * at], segment.Args[(2 * at) + 1]))),
    ];

    /// <summary>
    /// How far a point lies from a rectangle: zero inside it, and otherwise the length of the
    /// shortest segment joining the two. Read per axis and combined, which is exact for a rect —
    /// each axis contributes its own overhang, or nothing where the point is between the edges.
    /// </summary>
    /// <param name="point">The point, in the same space as <paramref name="rect"/>.</param>
    /// <param name="rect">The rectangle.</param>
    /// <returns>The distance in points.</returns>
    private static double GapToRect((double X, double Y) point, IrRect rect) => double.Hypot(
        Math.Max(Math.Max(rect.X - point.X, point.X - (rect.X + rect.W)), 0.0),
        Math.Max(Math.Max(rect.Y - point.Y, point.Y - (rect.Y + rect.H)), 0.0));

    /// <summary>An op's advance width — what the cell font made of its text at the size it drew.</summary>
    private static double Advance(IrTextOp op) => op.Glyphs.Sum(static glyph => glyph.AdvPt);

    /// <summary>The statuses one feature id carries in a run's report, in the report's own order.</summary>
    private static IReadOnlyList<FeatureStatus> Statuses(LayoutEngineRunResult run, string id) =>
    [
        .. run.Report.Features
            .Where(feature => string.Equals(feature.Id, id, StringComparison.Ordinal))
            .Select(static feature => feature.Status),
    ];

    /// <summary>One cell of a run's parsed model, by its A1 reference.</summary>
    private static Cell CellOf(LayoutEngineRunResult run, string reference) =>
        run.Parse.Workbook.Sheets
            .SelectMany(static sheet => sheet.Rows)
            .SelectMany(static row => row.Cells)
            .Single(cell => string.Equals(cell.Ref.ToA1(), reference, StringComparison.Ordinal));

    /// <summary>A cell's text — every cell of these two workbooks is written as a single plain run.</summary>
    private static string PlainText(Cell cell) =>
        cell.Value.ShouldBeOfType<ModelValue.Text>().Value.Runs.ShouldHaveSingleItem().Text;
}
