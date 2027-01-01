using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Report;
using Rendlio.Text;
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

        // Six paths for five cells: A2's hard break divides nothing, because the cell does not wrap
        // (§8.5 step 1; Excel prints it on one line), and the words on its two sides are a run each. Each run is one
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
        double lineHeight = LineHeightPt();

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
        double lineHeight = LineHeightPt();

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
    public void A_hard_break_divides_a_rotated_cell_that_wraps_and_no_other()
    {
        // Measured: Excel prints A2 on one line, and the same text under `wrapText` on two.
        CellContent whole = LayoutCells(RotationFixtures.Rotation45, "Angles", "A2")[0];
        whole.LineCount.ShouldBe(1);
        CellOps.Paths(whole).Count.ShouldBe(2, "a word on each side of the break");

        CellFormat turned = TestSheets.Xf() with { Alignment = CellAlignment.Default with { TextRotation = 45, WrapText = true } };
        CellFormat upright = TestSheets.Xf() with { Alignment = CellAlignment.Default with { WrapText = true } };
        CellContent divided = LayoutCells(RotationFixtures.Rotation45, "Angles", turned, "A2")[0];
        double widest = CellOps.Text(LayoutCells(RotationFixtures.Rotation45, "Angles", upright, "A2")[0]).Max(Advance);

        divided.LineCount.ShouldBe(2);
        CellOps.Paths(divided).Count.ShouldBe(2);
        divided.RotatedHeightPt.ShouldNotBeNull().ShouldBe(
            RotatedBlock.ContentHeightPt(widest, 2.0 * LineHeightPt(), 45), LayoutConstants.Eps);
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

        // W3017's cadence is the SHEET, and its count is the runs: one a cell here, and two in A2.
        ReportWarning outlined = run.Warning(Rendlio.Layout.LayoutWarnings.RotatedRunsOutlined);
        outlined.Severity.ShouldBe(WarningSeverity.Info);
        outlined.Message.ShouldBe("Rotated text emitted as outlines; not text-extractable; runs: 6");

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
        // applied to rotated text. Excel applies it, so its `F-LAY-wrap` entry says that it was not. B1 states the same text and the same wrap WITHOUT the rotation, and §8.5 step 2
        // divides it — `rendered`, which is the entry a faithfully wrapped cell earns. The
        // difference between the two cells is the rotation and nothing else.
        //
        // The report arm below told the two cells apart before §8.5 step 2 landed as well — B1's
        // entry was `unsupported` then and is `rendered` now. What step 2 changed is that the
        // difference reached the PAGE: while the fill was absent both cells were drawn whole, so
        // an engine that wrapped nothing at all satisfied the ink arm of this claim too. That arm
        // is `The_rotated_cell_is_drawn_whole_where_its_unrotated_control_is_divided`.
        LayoutEngineRunResult run = LayoutEngineRun.Layout(RotationFixtures.RotationWrap);

        Statuses(run, Features.F_LAY_Wrap).ShouldBe([FeatureStatus.Rendered, FeatureStatus.Approximated], ignoreOrder: true);
        FeatureEntry wrap = run.Feature(Features.F_LAY_Wrap, FeatureStatus.Rendered);
        wrap.Count.ShouldBe(1);
        wrap.Locations.Select(static location => location.Ref).ShouldBe(["B1"]);
        FeatureEntry undivided = run.Feature(Features.F_LAY_Wrap, FeatureStatus.Approximated);
        undivided.Detail.ShouldBe(CellContentLayout.TurnedWrapDetail);
        undivided.Locations.Select(static location => location.Ref).ShouldBe(["A1"]);

        // One entry says it: of a text that Excel divides nothing is said about the cells beside it.
        Statuses(run, Features.F_LAY_Rotation).ShouldBe([FeatureStatus.Rendered]);
        FeatureEntry rotation = run.Feature(Features.F_LAY_Rotation, FeatureStatus.Rendered);
        rotation.Count.ShouldBe(1);
        rotation.Locations.Select(static location => location.Ref).ShouldBe(["A1"]);

        // One angled cell of one line, so this sheet's W3017 counts one — the smallest count the row
        // can carry, and the arm that separates "count the runs" from "count the cells" nowhere but
        // on `rotation-45`.
        run.Warning(Rendlio.Layout.LayoutWarnings.RotatedRunsOutlined).Message
            .ShouldBe("Rotated text emitted as outlines; not text-extractable; runs: 1");

        // §8.5 step 2 is a faithful rendering that owes no code, so W3017 is the only one raised.
        run.LayoutWarnings.Select(static warning => warning.Code)
            .ShouldBe([Rendlio.Layout.LayoutWarnings.RotatedRunsOutlined]);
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
        // wide inside its insets. So the wrapper is owed, and what survives it is the beginning of the
        // text: `What_this_cells_clip_leaves_is_the_beginning_of_its_text`. This method's own claim is
        // only that the cell was emitted whole.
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
        clips.ShouldAllBe(clip => clip.H == OnPaper.Row(RotationFixtures.FixedRowHeightPt));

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
    public void What_this_cells_clip_leaves_is_the_beginning_of_its_text()
    {
        // The text is three times as long as its row is high, and Excel shows its beginning in such a row, not the part
        // that a box of its full length would bring there: the first letter stands at the foot of the row, and the text
        // leaves the cell at its top.
        CellContent rotated = LayoutCells(RotationFixtures.RotationWrap, "Wrap", "A1")[0];
        IrRect clip = rotated.Clip.ShouldNotBeNull();
        IReadOnlyList<(double X, double Y)> points = Points(CellOps.Paths(rotated).ShouldHaveSingleItem().Path);

        (double X, double Y) first = points.MinBy(static point => point.X - point.Y);
        first.X.ShouldBeInRange(clip.X, clip.X + 12.0);
        first.Y.ShouldBeInRange(clip.Y + clip.H - 12.0, clip.Y + clip.H + 12.0);

        (double X, double Y) last = points.MaxBy(static point => point.X - point.Y);
        last.Y.ShouldBeLessThan(clip.Y - RotationFixtures.FixedRowHeightPt);
    }

    [Fact]
    public void Rotated_cells_publish_the_h_prime_the_auto_height_seam_will_read()
    {
        // The cell pass's own number, read where the auto-height sibling's will be read from —
        // through CellContentLayout rather than through the page, because the IR does not carry it.
        // This is what holds the pass's `wB` and `hB` the right way round: swapping them leaves the
        // page's op COUNT unchanged and every report assertion above passing.
        // C1 (θ = +90, one line) pins the order of the seam's two arguments: the table's cos is exactly 0
        // there, so `h′` is exactly `wB`, and a swap turns the answer into the line height.
        // `A_hard_break_divides_a_rotated_cell_that_wraps_and_no_other` pins `hB`'s value.
        IReadOnlyList<CellContent> cells = LayoutCells(RotationFixtures.Rotation45, "Angles", "C1", "A1");
        CellContent rotated = cells[0];
        CellContent upright = cells[1];

        upright.RotatedHeightPt.ShouldBeNull();
        rotated.LineCount.ShouldBe(1);

        double blockWidth = UprightAdvancePt(RotationFixtures.Rotation45, "Angles", "C1");
        double lineHeight = LineHeightPt();

        rotated.RotatedHeightPt.ShouldNotBeNull();
        rotated.RotatedHeightPt.Value.ShouldBe(blockWidth);
        rotated.RotatedHeightPt.Value.ShouldBe(RotatedBlock.ContentHeightPt(blockWidth, lineHeight, 90));

        // The swap C1 catches, spelled out: a standing line needs its own advance and a lying one
        // needs its line height, and the workbook's word is several times as wide as it is tall
        // (RotationFixtures.ShortWord).
        blockWidth.ShouldBeGreaterThan(lineHeight);
        RotatedBlock.ContentHeightPt(lineHeight, blockWidth, 90).ShouldBe(lineHeight);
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

    /// <summary>The height of a line of the fixture's one font.</summary>
    private static double LineHeightPt() =>
        FontMeasurement.ReadMetrics(LayoutEngineRun.NormalFace).LineHeightPt(LayoutEngineRun.NormalSizePt);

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
    /// Every point a path lists, as a pair — control points and on-curve points alike, in emission
    /// order.
    /// </summary>
    /// <param name="path">The segments, as emitted.</param>
    /// <returns>One pair per point, in emission order.</returns>
    private static IReadOnlyList<(double X, double Y)> Points(IReadOnlyList<IrPathSeg> path) =>
    [
        .. path.SelectMany(segment => Enumerable
            .Range(0, segment.Args.Length / 2)
            .Select(at => (segment.Args[2 * at], segment.Args[(2 * at) + 1]))),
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
