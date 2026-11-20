using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The two committed FS-03 §8.6 fixtures measured end to end — committed bytes through the real
/// parse and the engine — against the numbers §8.6 states, and the one deviation it owes today.
/// </summary>
/// <remarks>
/// <para>
/// <b>Targeted assertions beside a golden, not instead of one.</b> Each fixture also commits an
/// <c>expected.ir.json</c>, and <see cref="RotationFixtureRegeneration"/> pins it byte for byte. A
/// golden catches every change and explains none; the assertions here name which of them it was.
/// </para>
/// <para>
/// <b>What is measured, and what has to be reconstructed.</b> §8.6 step 2's <c>w′</c> and <c>h′</c>
/// are not on the page — a rotated cell is drawn upright until step 5 flattens it, so the page
/// carries the block and not the box. What IS on the page is the block: an op's advance is the
/// line's, and the gap between two lines' baselines is the line height. So these tests take
/// <c>wB</c> and <c>hB</c> off the IR and put them through <see cref="RotatedBlock"/>, which is the
/// same expression <see cref="CellContentLayout"/> put them through — and
/// <see cref="Rotated_cells_publish_the_h_prime_the_auto_height_seam_will_read"/> closes the loop by
/// laying a cell out directly and reading the number the pass actually published.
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
    public void Five_angles_draw_one_word_five_times_and_nothing_about_the_page_moved()
    {
        // §8.6 step 5 has not landed: an angled run is drawn upright, so the five cells of row 1
        // differ in `@textRotation` and in nothing the IR carries. That is the state this fixture
        // pins, and the sentence the change that emits `fillPath` ops will delete.
        IReadOnlyList<IrTextOp> ops = Texts(RotationFixtures.Rotation45, page: 0);

        IReadOnlyList<IrTextOp> row1 = [.. ops.Where(static op => op.Unicode == RotationFixtures.ShortWord)];
        row1.Count.ShouldBe(5);
        row1.ShouldAllBe(op => op.SizePt == LayoutEngineRun.NormalSizePt);

        // Same baseline across the row — five cells of one row, one vertical alignment, one size.
        row1.Select(static op => op.YBaselinePt).Distinct().ShouldHaveSingleItem();

        // Same advance, so `wB` is one number for all five and the only variable is the angle.
        row1.Select(Advance).Distinct().ShouldHaveSingleItem();

        // No `fillPath` anywhere on the page, and no clip: every line fits its column — the sheet
        // states no `cols`, so §2.3's default width is what they fit in — and a page whose cells all
        // fit skips §8.10's wrapper entirely.
        ops.ShouldAllBe(op => Advance(op) <= AnglesInnerWidthPt);
        LayoutEngineRun.Layout(RotationFixtures.Rotation45).Result.Ir.Pages[0].Ops
            .OfType<IrFillPathOp>()
            .ShouldBeEmpty();
        CellClips(RotationFixtures.Rotation45, page: 0).ShouldBeEmpty();

        // And the whole sheet is one page, which is what makes "five cells, five angles, one row" a
        // comparison rather than two pages of two and three.
        LayoutEngineRun.Layout(RotationFixtures.Rotation45).Result.Ir.Pages.Count.ShouldBe(1);
    }

    [Fact]
    public void The_bounding_box_identities_hold_at_every_angle_the_fixture_states()
    {
        // §8.6 step 2 over the block this workbook really produced: `wB` is the drawn advance of the
        // one word and `hB` is one line height, both read off the IR rather than assumed.
        IReadOnlyList<IrTextOp> ops = Texts(RotationFixtures.Rotation45, page: 0);
        double blockWidth = Advance(ops.First(static op => op.Unicode == RotationFixtures.ShortWord));
        double lineHeight = LineHeightPt(ops);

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
        // it draws two ops one line height apart — the same division §8.5 step 1 makes — and its
        // `hB` is two line heights, which changes both terms of step 2.
        IReadOnlyList<IrTextOp> ops = Texts(RotationFixtures.Rotation45, page: 0);

        IrTextOp first = ops.Single(static op => op.Unicode == "one");
        IrTextOp second = ops.Single(static op => op.Unicode == "two");
        double lineHeight = second.YBaselinePt - first.YBaselinePt;
        lineHeight.ShouldBeGreaterThan(0.0);

        double blockWidth = Math.Max(Advance(first), Advance(second));
        var two = RotatedBlock.Of(blockWidth, 2.0 * lineHeight, 45);
        var one = RotatedBlock.Of(blockWidth, lineHeight, 45);

        two.HeightPt.ShouldBeGreaterThan(one.HeightPt);
        two.WidthPt.ShouldBeGreaterThan(one.WidthPt);
    }

    [Fact]
    public void Every_angled_cell_is_reported_unsupported_once_and_no_W3xxx_is_raised()
    {
        // The deviation §8.6 owes while this pass consumes no glyph outlines, at FS-09 §6's cadence:
        // one aggregate, one occurrence per angled cell, and the five cells of this workbook that
        // state an angle — B1, C1, D1, E1 and A2 — are exactly its locations. A1 states
        // `textRotation="0"` and is not among them.
        LayoutEngineRunResult run = LayoutEngineRun.Layout(RotationFixtures.Rotation45);

        FeatureEntry rotation = run.Feature(Features.F_LAY_Rotation, FeatureStatus.Unsupported);
        rotation.Count.ShouldBe(5);
        rotation.Detail.ShouldBe(CellContentLayout.RotationUnsupportedDetail);
        // FS-09 §6 orders an aggregate's locations rather than keeping the order the cells were
        // walked in, so A2 leads even though row 1 was laid out first.
        rotation.Locations.Select(static location => location.Ref).ShouldBe(["A2", "B1", "C1", "D1", "E1"]);

        // One row for the id, not two: nothing here is `rendered`, because nothing here is rotated.
        Statuses(run, Features.F_LAY_Rotation).ShouldBe([FeatureStatus.Unsupported]);

        // No W3xxx at all — and W3017 in particular. Its own trigger is an angled run that WAS
        // emitted as outlines, so raising it here would say the opposite of the truth.
        run.WarningsBeyondMetricSubstitution.ShouldBeEmpty();
        run.WarningsOf(LayoutWarnings.RotatedRunsOutlined).ShouldBeEmpty();
    }

    [Fact]
    public void Rotation_suppresses_the_soft_fill_and_the_unrotated_control_still_owes_it()
    {
        // FS-03 OPEN-11's provisional, pinned from both sides. A1 states rotation 45 AND
        // `wrapText="1"` over a line far wider than its column; §8.6 step 1 says soft wrap is not
        // applied to rotated text, so no soft break was owed it and it earns no `F-LAY-wrap`
        // `unsupported`. B1 states the same text and the same wrap WITHOUT the rotation and does.
        // The difference between the two cells is the rotation and nothing else.
        LayoutEngineRunResult run = LayoutEngineRun.Layout(RotationFixtures.RotationWrap);

        Statuses(run, Features.F_LAY_Wrap).ShouldBe([FeatureStatus.Unsupported]);
        FeatureEntry wrap = run.Feature(Features.F_LAY_Wrap, FeatureStatus.Unsupported);
        wrap.Count.ShouldBe(1);
        wrap.Locations.Select(static location => location.Ref).ShouldBe(["B1"]);

        // And the rotated cell says what IS wrong with it, at its own id.
        FeatureEntry rotation = run.Feature(Features.F_LAY_Rotation, FeatureStatus.Unsupported);
        rotation.Count.ShouldBe(1);
        rotation.Locations.Select(static location => location.Ref).ShouldBe(["A1"]);

        // Neither raises a W3xxx: FS-03's table has a row for neither an unwrapped line nor an
        // un-rotated one, and this release invents none.
        run.WarningsBeyondMetricSubstitution.ShouldBeEmpty();
    }

    [Fact]
    public void Both_wrapped_cells_are_drawn_whole_and_clipped_to_their_own_inner_box()
    {
        // OPEN-11's second question — "how does clipping land at cell bounds?" — as this release
        // answers it: the line is one op, wider than the column, and §8.10 wraps both cells in the
        // inner box. §8.6 step 4's "no spill, no overhang" is that box, whichever way the cell is
        // turned; the rotated cell is clipped like the upright one because it IS drawn upright.
        IReadOnlyList<IrTextOp> ops = Texts(RotationFixtures.RotationWrap, page: 0);

        ops.Count.ShouldBe(2);
        ops.ShouldAllBe(op => op.Unicode == RotationFixtures.LongLine);
        ops.ShouldAllBe(op => Advance(op) > WrapInnerWidthPt);

        IReadOnlyList<IrRect> clips = CellClips(RotationFixtures.RotationWrap, page: 0);
        clips.Count.ShouldBe(2);
        clips.ShouldAllBe(clip => clip.W == WrapInnerWidthPt);

        // Every clip is the cell's own height, so nothing reaches the row above or below it.
        clips.ShouldAllBe(clip => clip.H == RotationFixtures.FixedRowHeightPt);
    }

    [Fact]
    public void Rotated_cells_publish_the_h_prime_the_auto_height_seam_will_read()
    {
        // The cell pass's own number, read where the auto-height sibling's will be read from —
        // through CellContentLayout rather than through the page, because the IR does not carry it.
        // This is what holds the pass's `wB` and `hB` the right way round: swapping them leaves the
        // page unchanged and every assertion above passing.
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

        double blockWidth = Advance(rotated.Ops.ShouldHaveSingleItem());
        double lineHeight = LineHeightPt(Texts(RotationFixtures.Rotation45, page: 0));

        rotated.RotatedHeightPt.ShouldNotBeNull();
        rotated.RotatedHeightPt.Value.ShouldBe(blockWidth);
        rotated.RotatedHeightPt.Value.ShouldBe(RotatedBlock.ContentHeightPt(blockWidth, lineHeight, 90));

        // The swap C1 catches, spelled out: a standing line needs its own advance and a lying one
        // needs its line height, and the workbook's word is several times as wide as it is tall
        // (RotationFixtures.ShortWord).
        blockWidth.ShouldBeGreaterThan(lineHeight);
        RotatedBlock.ContentHeightPt(lineHeight, blockWidth, 90).ShouldBe(lineHeight);

        // A2's arm. Its `hB` is read off the ops this same pass produced — consecutive baselines are
        // one line height apart (§8.3) — so the expectation is built from the cell's own numbers and
        // not from a second reading of the workbook.
        twoLine.LineCount.ShouldBe(2);
        twoLine.Ops.Count.ShouldBe(2);

        double twoLineWidth = twoLine.Ops.Max(Advance);
        double twoLineHeight = twoLine.Ops[1].YBaselinePt - twoLine.Ops[0].YBaselinePt;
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
                parse.Styles.Resolve(StyleTable.StyleIndexFor(cell, row, sheet.Columns)),
                CellContentLayout.ColumnWidth(grid, reference.Col1),
                row.HeightPt!.Value,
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

    /// <summary>
    /// The line height of the fixture's one font, read off the page: the gap between the two
    /// baselines of the cell §8.6 step 1 divided at its hard break.
    /// </summary>
    /// <remarks>
    /// Measured rather than recomputed from FS-06's metrics, so <c>hB</c> in these assertions is the
    /// number the engine really laid the block out with.
    /// </remarks>
    private static double LineHeightPt(IReadOnlyList<IrTextOp> ops) =>
        ops.Single(static op => op.Unicode == "two").YBaselinePt
        - ops.Single(static op => op.Unicode == "one").YBaselinePt;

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
