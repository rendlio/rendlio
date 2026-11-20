using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Report;
using ModelValue = Rendlio.Model.CellValue;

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

        // And the rotated cell says what IS wrong with it, at its own id.
        FeatureEntry rotation = run.Feature(Features.F_LAY_Rotation, FeatureStatus.Unsupported);
        rotation.Count.ShouldBe(1);
        rotation.Locations.Select(static location => location.Ref).ShouldBe(["A1"]);

        // Neither raises a W3xxx: FS-03's table has no row for an un-rotated cell, §8.5 step 2 is a
        // faithful rendering that owes none, and this release invents neither.
        run.WarningsBeyondMetricSubstitution.ShouldBeEmpty();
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
    public void The_rotated_cell_is_drawn_whole_where_its_unrotated_control_is_divided()
    {
        // OPEN-11's two questions on one page, as ink rather than as report rows.
        //
        // The suppression: A1 draws its line in ONE op wider than the column the fill would have
        // filled to, and B1 — same text, same `wrapText`, no angle — is divided by §8.5 step 2 into
        // three that each fit inside it. That difference is the whole point of the fixture and the
        // one thing step 5 must leave alone when it turns A1's op into `fillPath`s.
        //
        // And OPEN-11's second question, "how does clipping land at cell bounds?": §8.10 wraps a
        // cell in its own inner box when something overflows it. The angled cell's undivided line
        // does, so §8.6 step 4's "no spill, no overhang" holds for it through §8.10's rect rather
        // than through anything §8.6 adds — it is clipped as an upright cell would be, because it
        // IS drawn upright. The control, divided into lines that fit, needs no clip at all.
        IReadOnlyList<CellContent> cells = LayoutCells(RotationFixtures.RotationWrap, "Wrap", "A1", "B1");
        IReadOnlyList<IrTextOp> rotated = CellOps.Text(cells[0]);
        IReadOnlyList<IrTextOp> control = CellOps.Text(cells[1]);

        IrTextOp whole = rotated.ShouldHaveSingleItem();
        whole.Unicode.ShouldBe(RotationFixtures.LongLine);
        Advance(whole).ShouldBeGreaterThan(WrapInnerWidthPt);

        control.Count.ShouldBe(3);
        control.ShouldAllBe(op => Advance(op) <= WrapInnerWidthPt);
        string.Concat(control.Select(static op => op.Unicode)).ShouldBe(RotationFixtures.LongLine);

        // §8.10 wraps a cell only when something overflows it. The rotated cell's undivided line
        // does, so it keeps the wrapper. **The control no longer carries one at all** — step 2's
        // fill made each of its three lines fit — which is OPEN-11's second question answered from
        // the other side: the clip the angled cell needs is exactly the one the fill would have
        // spared it.
        IReadOnlyList<IrRect> clips = CellClips(RotationFixtures.RotationWrap, page: 0);
        clips.Count.ShouldBe(1);
        clips.ShouldAllBe(clip => clip.W == WrapInnerWidthPt);

        // The clip is the cell's own height, so nothing reaches the row above or below it.
        clips.ShouldAllBe(clip => clip.H == RotationFixtures.FixedRowHeightPt);

        // And it is the ROTATED cell's, not the control's. Read in the PAGE's frame, which is the
        // one §8.10's wrapper is placed in — `LayoutCells` above answers per cell, and its ops are
        // not positioned on the sheet. The clip opens on the undivided line's own origin, at EPS
        // because the two are the same inner edge reached by two different sums, and closes before
        // the leftmost of the three the fill produced.
        IReadOnlyList<IrTextOp> painted = Texts(RotationFixtures.RotationWrap, page: 0);
        painted.Count.ShouldBe(4);

        IrTextOp paintedWhole = painted.Single(static op => op.Unicode == RotationFixtures.LongLine);
        double controlLeft = painted
            .Where(static op => op.Unicode != RotationFixtures.LongLine)
            .Min(static op => op.XPt);

        clips.ShouldAllBe(clip => clip.X <= paintedWhole.XPt + LayoutConstants.Eps);
        clips.ShouldAllBe(clip => clip.X + clip.W < controlLeft);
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

        double blockWidth = Advance(CellOps.Text(rotated).ShouldHaveSingleItem());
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
        IReadOnlyList<IrTextOp> twoLineOps = CellOps.Text(twoLine);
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
