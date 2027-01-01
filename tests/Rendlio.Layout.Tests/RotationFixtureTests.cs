using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The two committed FS-03 §8.6 fixtures end to end: committed bytes through the real parse and the engine.
/// </summary>
/// <remarks>
/// Each fixture also commits an <c>expected.ir.json</c>, which <see cref="RotationFixtureRegeneration"/> pins byte for byte. A
/// golden catches every change and explains none; the assertions here name which of them it was. Where Excel sets the lines
/// of turned text is held over its own print, by <see cref="TurnedTextFixtureTests"/>.
/// </remarks>
public sealed class RotationFixtureTests
{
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

        // No clip anywhere: every turned word fits its row, and a page whose cells all fit skips §8.10's wrapper.
        CellClips(RotationFixtures.Rotation45, page: 0).ShouldBeEmpty();

        // And the whole sheet is one page, which is what makes "five cells, five angles, one row" a
        // comparison rather than two pages of two and three.
        run.Result.Ir.Pages.Count.ShouldBe(1);
    }

    [Fact]
    public void A_turned_word_covers_a_box_of_its_angle()
    {
        IReadOnlyList<CellContent> cells = LayoutCells(RotationFixtures.Rotation45, "Angles", "B1", "C1", "D1", "E1");
        IrRect[] ink = [.. cells.Select(static cell => CellOps.Bounds(CellOps.Paths(cell)))];

        // The two quarter turns, @textRotation 90 and 180, one from each half of its range: a standing word is taller
        // than it is wide, which is the opposite of every upright cell on the page.
        ink[1].H.ShouldBeGreaterThan(2.0 * ink[1].W);
        ink[3].H.ShouldBeGreaterThan(2.0 * ink[3].W);

        // At 45 degrees it covers as much one way as the other, and at one degree, @textRotation 91, it still lies.
        (ink[0].W / ink[0].H).ShouldBe(1.0, 0.1);
        ink[2].W.ShouldBeGreaterThan(2.0 * ink[2].H);

        // None leaves its row.
        ink.ShouldAllBe(static box => box.Y >= 0.0 && box.Y + box.H <= RotationFixtures.FixedRowHeightPt);
    }

    [Fact]
    public void A_hard_break_divides_a_rotated_cell_that_wraps_and_no_other()
    {
        // Measured: Excel prints A2 on one line, and the same text under `wrapText` on two.
        CellContent whole = LayoutCells(RotationFixtures.Rotation45, "Angles", "A2")[0];
        whole.LineCount.ShouldBe(1);
        CellOps.Paths(whole).Count.ShouldBe(2, "a word on each side of the break");

        CellFormat turned = TestSheets.Xf() with { Alignment = CellAlignment.Default with { TextRotation = 45, WrapText = true } };
        CellContent divided = LayoutCells(RotationFixtures.Rotation45, "Angles", turned, "A2")[0];

        divided.LineCount.ShouldBe(2);
        IrRect[] lines = [.. CellOps.Paths(divided).Select(static path => CellOps.Bounds([path]))];
        lines.Length.ShouldBe(2);

        // Side by side, and at the same height: their feet are on one level.
        lines[1].X.ShouldBeGreaterThan(lines[0].X + LineHeightPt());
        (lines[1].Y + lines[1].H).ShouldBe(lines[0].Y + lines[0].H, 1.0);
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
    public void Text_that_wraps_is_divided_upright_and_turned()
    {
        // A1 states rotation 45 and `wrapText`, B1 the same text and the same wrap upright. Both are divided, and nothing
        // is owed for either.
        LayoutEngineRunResult run = LayoutEngineRun.Layout(RotationFixtures.RotationWrap);
        FeatureEntry wrap = run.Feature(Features.F_LAY_Wrap, FeatureStatus.Rendered);
        wrap.Locations.Select(static location => location.Ref).ShouldBe(["A1", "B1"]);
        Statuses(run, Features.F_LAY_Wrap).ShouldBe([FeatureStatus.Rendered]);
        Statuses(run, Features.F_LAY_Rotation).ShouldBe([FeatureStatus.Rendered]);

        IReadOnlyList<CellContent> cells = LayoutCells(RotationFixtures.RotationWrap, "Wrap", "A1", "B1");
        IrRect[] turned = [.. CellOps.Paths(cells[0]).Select(static path => CellOps.Bounds([path]))];
        CellOps.Text(cells[1]).Count.ShouldBe(3);

        // The height of the row divides the turned one, not the width of its column: no line is higher than the row, and
        // each stands to the right of the one before it by a line of the font over the sine of the angle.
        turned.Length.ShouldBe(cells[0].LineCount);
        turned.Length.ShouldBeGreaterThan(3);
        turned.ShouldAllBe(static line => line.H <= RotationFixtures.FixedRowHeightPt);
        double[] steps = [.. turned.Zip(turned.Skip(1), static (line, next) => next.X - line.X)];
        steps.ShouldAllBe(step => Math.Abs(step - (OnPaper.LinePt / DegreeTrig.Sin(45))) < 2.0);

        // W3017 counts one run for each line, and it is the only warning of this workbook.
        run.LayoutWarnings.ShouldHaveSingleItem().Message
            .ShouldBe($"Rotated text emitted as outlines; not text-extractable; runs: {turned.Length}");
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

    /// <summary>The statuses one feature id carries in a run's report, in the report's own order.</summary>
    private static IReadOnlyList<FeatureStatus> Statuses(LayoutEngineRunResult run, string id) =>
    [
        .. run.Report.Features
            .Where(feature => string.Equals(feature.Id, id, StringComparison.Ordinal))
            .Select(static feature => feature.Status),
    ];
}
