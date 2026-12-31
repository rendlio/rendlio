using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 ~~OPEN-51~~'s two readings, held apart on one sheet — and the arithmetic
/// <see cref="FrameTransform"/> publishes to a painter.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why here and not in the fixture.</b> Separating the two readings needs a row §3.2 grows, and
/// §3.2 step 4's padding is provisional under FS-03 <b>OPEN-3</b> — so a committed golden over such
/// a sheet would be re-baselined on the day that row closes, for a reason with nothing to do with
/// §14. <c>LAY/drawing-frame-pages</c> therefore grows no row and says so, and the separation lives
/// here, where the assertion is an inequality and a cell range rather than bytes.
/// </para>
/// </remarks>
public sealed class DrawingLayerMetricsTests
{
    /// <summary>The sheet's stated default row height, in points — so §3.1's base is arithmetic.</summary>
    private const double BaseRowHeightPt = 20.0;

    /// <summary>The one column's stated width in character units; FS-03 §2.2 takes it to 60.36 pt.</summary>
    private const double ColumnWidthChars = 10.7109375;

    /// <summary>What that width resolves to, in points.</summary>
    private const double ColumnWidthPt = OnPaper.TenCharsPt;

    /// <summary>
    /// The page mapping takes the frame at §3.2's <b>grown</b> row height; §4.2(e) takes the same
    /// anchor at §3.1's <b>base</b> one.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The sheet's row 1 states no <c>@ht</c> and holds one 30 pt cell, so §3.2 grows it above the
    /// 14.52 pt of an empty row. A <c>oneCellAnchor</c> at <c>A2</c> therefore
    /// begins at sheet y = 14.52 under the base reading and at the grown height under the paginated
    /// one, and the two are 20 pt apart at least — which makes this an inequality rather than a
    /// number that moves when OPEN-3 does.
    /// </para>
    /// <para>
    /// Both halves are asserted on <b>one</b> sheet, because the claim is that the two readings
    /// coexist. A test that measured each on a sheet of its own would pass just as well if one of
    /// them had quietly become the other.
    /// </para>
    /// </remarks>
    [Fact]
    public void The_page_mapping_takes_the_grown_height_and_section_4_2_e_takes_the_base()
    {
        Sheet sheet = GrownRowSheet();
        var painter = new FillClipChartPainter();
        CompatibilityReport report = Lay(sheet, painter).Report;

        // §3.2 really grew the row the frame hangs below — read off the occurrence rather than off
        // a height, because that is the branch that decides it (RowAutoHeight.Grow).
        report.Features.ShouldContain(static entry => string.Equals(entry.Id, Features.F_LAY_RowAuto, StringComparison.Ordinal));

        double baseTopPt = BaseMetrics(sheet).RowOffsetPt(2);
        baseTopPt.ShouldBe(OnPaper.LinePt);

        double paintedTopPt = painter.Requests.ShouldHaveSingleItem().SheetRect.Y;
        paintedTopPt.ShouldBeGreaterThan(baseTopPt);

        // §4.2(e)'s own answer is untouched, and it is a concrete range rather than a re-derivation:
        // at the base heights the frame spans sheet y ∈ [14.52, 34.52), which is rows 2 and 3, and it ends
        // where column B begins, which counts as well.
        new DrawingAnchorBounds(LayoutEngineRun.NormalFace, LayoutEngineRun.NormalSizePt)
            .AnchoredBlocks(sheet)
            .Select(static block => block.Cells)
            .ShouldBe([new CellRange(new CellRef(2, 1), new CellRef(3, 2))]);
    }

    /// <summary>
    /// A sheet §3.2 grows nothing on is measured identically by both readings — which is what makes
    /// the test above about §3.2 rather than about two code paths that always differ.
    /// </summary>
    [Fact]
    public void A_sheet_with_no_grown_row_reads_the_same_both_ways()
    {
        Sheet sheet = PlainRowSheet();
        var painter = new FillClipChartPainter();
        CompatibilityReport report = Lay(sheet, painter).Report;

        report.Features.ShouldNotContain(static entry => string.Equals(entry.Id, Features.F_LAY_RowAuto, StringComparison.Ordinal));

        painter.Requests.ShouldHaveSingleItem().SheetRect.Y.ShouldBe(BaseMetrics(sheet).RowOffsetPt(2));
    }

    /// <summary>
    /// <see cref="FrameTransform"/> is the formula its documentation states, and a length never
    /// takes an origin.
    /// </summary>
    /// <remarks>
    /// The record is public surface — a painter in another assembly calls these four members — so
    /// the contract is pinned here rather than left to the one caller inside this module. The
    /// length case is the one worth a row of its own: a stroke width or a font size that picked up
    /// <c>OriginXPt</c> would be off by the whole page margin and would still look like a scale bug.
    /// </remarks>
    [Fact]
    public void The_frame_transform_maps_positions_with_the_origin_and_lengths_without_it()
    {
        var transform = new FrameTransform(50.4, 54.0, 0.5);

        transform.MapX(56.25).ShouldBe(50.4 + (56.25 * 0.5));
        transform.MapY(20.0).ShouldBe(54.0 + (20.0 * 0.5));
        transform.Scaled(168.75).ShouldBe(84.375);
        transform.Map(new IrRect(56.25, 20.0, 168.75, 80.0))
            .ShouldBe(new IrRect(50.4 + 28.125, 64.0, 84.375, 40.0));
    }

    /// <summary>
    /// The layer is absent — and costs nothing per page — for a sheet with no frame, and for a run
    /// that composed no painter.
    /// </summary>
    [Fact]
    public void No_layer_is_planned_without_a_frame_or_without_a_painter()
    {
        var painter = new FillClipChartPainter();

        _ = Lay(TestSheets.Of([TestSheets.PlainRow(1, TestSheets.Text("A1", "x"))]), painter);
        painter.Requests.ShouldBeEmpty();

        // And with a frame but no painter — the run every LAY golden is written under — the
        // guard returns before the sheet is measured at all. That skip is a cost and leaves no
        // trace to read; what it must not do is change the page, so what is asserted is the
        // difference the painter makes to one, which is exactly this sheet's one frame and its
        // wrapper. Layer 6's own §8.10 wrappers, whatever this sheet needs of them, are in both.
        int clipsPainted = ClipRects(Lay(GrownRowSheet(), new FillClipChartPainter()));
        int clipsBare = ClipRects(Lay(GrownRowSheet(), chartPainter: null));

        (clipsPainted - clipsBare).ShouldBe(1);
    }

    /// <summary>
    /// A column wider than the page ends where the page ends, and beside printed row numbers earlier by their width.
    /// A frame over its right edge ends there too, and not in the margin (measured: at the last gridline).
    /// </summary>
    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 1)]
    [InlineData(true, 1005)]
    public void A_frame_over_a_column_wider_than_the_page_ends_where_the_grid_ends(bool headings, int lastRow)
    {
        Sheet sheet = SheetWith(
            Chart(new DrawingAnchor(
                DrawingAnchorKind.TwoCell,
                new DrawingAnchorCell(Col1: 2, ColOffsetEmu: 2_540_000, Row1: 2, RowOffsetEmu: 0),
                new DrawingAnchorCell(Col1: 3, ColOffsetEmu: 0, Row1: 5, RowOffsetEmu: 0),
                Position: null,
                Extent: null)),
            rows: lastRow == 1
                ? [TestSheets.PlainRow(1, TestSheets.Text("B1", "Wide"))]
                : [TestSheets.PlainRow(1, TestSheets.Text("B1", "Wide")), TestSheets.PlainRow(lastRow)]) with
        {
            Columns =
            [
                new ColumnSpan(1, 1, ColumnWidthChars, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0),
                new ColumnSpan(2, 2, 150.0, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0),
            ],
            Print = PageSetupRun.Print() with { PrintOptions = PageSetupRun.EmptyPrintOptions with { Gridlines = true, Headings = headings } },
        };
        var painter = new FillClipChartPainter();

        LayoutRun run = Lay(sheet, painter);

        // The page of column B. The next one begins on the very edge of the frame, and nothing of it shows there.
        (ChartFramePlanRequest request, FrameTransform transform, _) = painter.Paints[0];
        IrPage page = run.Result.Ir.Pages[1];
        double grid = page.Ops.OfType<IrLineOp>().Where(static line => line.WidthPt == LayoutConstants.GridlineWidthPt && line.X1 == line.X2).Max(static line => line.X1);
        transform.MapX(request.SheetRect.X + request.SheetRect.W).ShouldBe(grid - LayoutConstants.BlockInsetPt, 1e-6);
    }

    /// <summary>
    /// A frame whose anchor states no rectangle, and one with no area, are planned for by nobody.
    /// </summary>
    /// <remarks>
    /// §14 defines no rectangle for a <c>oneCellAnchor</c> with no <c>xdr:ext</c> — substituting a
    /// zero would put the frame at the sheet origin, a position the file never gave it — and a
    /// rectangle with no area on an axis overlaps no page by any area. Neither
    /// reaches the painter, so a painter never has to decide what such a frame means.
    /// </remarks>
    [Fact]
    public void A_frame_with_no_rectangle_and_one_with_no_area_never_reach_the_painter()
    {
        var painter = new FillClipChartPainter();

        _ = Lay(
            SheetWith(
                Chart(new DrawingAnchor(
                    DrawingAnchorKind.OneCell,
                    new DrawingAnchorCell(Col1: 1, ColOffsetEmu: 0, Row1: 2, RowOffsetEmu: 0),
                    To: null,
                    Position: null,
                    Extent: null)),
                Chart(new DrawingAnchor(
                    DrawingAnchorKind.OneCell,
                    new DrawingAnchorCell(Col1: 1, ColOffsetEmu: 0, Row1: 2, RowOffsetEmu: 0),
                    To: null,
                    Position: null,
                    new EmuVector(0, 254_000)))),
            painter);

        painter.Requests.ShouldBeEmpty();
    }

    /// <summary>How many <c>clipRect</c> ops the sheet's one page carries.</summary>
    private static int ClipRects(LayoutRun run) =>
        run.Result.Ir.Pages.ShouldHaveSingleItem().Ops.Count(static op => op is IrClipRectOp);

    /// <summary>§14's metrics over a sheet at §3.1's base heights — §4.2(e)'s reading.</summary>
    private static SheetAxisMetrics BaseMetrics(Sheet sheet) =>
        SheetAxisMetrics.For(sheet, LayoutEngineRun.NormalFace, LayoutEngineRun.NormalSizePt);

    /// <summary>A sheet whose row 1 §3.2 grows, with one chart frame anchored at <c>A2</c>.</summary>
    private static Sheet GrownRowSheet() => SheetWith(
        A2Frame(),
        rows: [new Row(1, HeightPt: null, Hidden: false, CustomHeight: false, StyleXf: 0, CustomFormat: false, OutlineLevel: 0,
            [TestSheets.Text("A1", "Tall", style: 1)])]);

    /// <summary>The same sheet with the cell at the Normal size, so §3.2 grows nothing.</summary>
    private static Sheet PlainRowSheet() => SheetWith(
        A2Frame(),
        rows: [TestSheets.PlainRow(1, TestSheets.Text("A1", "Short"))]);

    /// <summary>
    /// A <c>oneCellAnchor</c> at <c>A2</c>, one column wide and one base row tall — so the rows it
    /// covers are decided by row 1's height and by nothing else.
    /// </summary>
    private static DrawingFrame A2Frame() => Chart(new DrawingAnchor(
        DrawingAnchorKind.OneCell,
        new DrawingAnchorCell(Col1: 1, ColOffsetEmu: 0, Row1: 2, RowOffsetEmu: 0),
        To: null,
        Position: null,
        new EmuVector(
            (long)(ColumnWidthPt * AnchorGeometry.EmuPerPoint),
            (long)(BaseRowHeightPt * AnchorGeometry.EmuPerPoint))));

    private static DrawingFrame Chart(DrawingAnchor anchor) => new(
        DrawingFrameKind.GraphicFrame,
        GraphicFrameContent.Chart,
        anchor,
        Name: "Chart 1",
        Hidden: false,
        ChartPartName: "xl/charts/chart1.xml",
        ImagePartName: null,
        PictureSource.None,
        Content: null,
        PrintsWithSheet: true);

    /// <summary>A one-column sheet with a stated grid and the frames a test gives it.</summary>
    private static Sheet SheetWith(params DrawingFrame[] frames) => SheetWith(frames, rows: []);

    private static Sheet SheetWith(DrawingFrame frame, IReadOnlyList<Row> rows) => SheetWith([frame], rows);

    private static Sheet SheetWith(IReadOnlyList<DrawingFrame> frames, IReadOnlyList<Row> rows) =>
        TestSheets.Of(rows) with
        {
            Format = new SheetFormat(
                BaseRowHeightPt,
                CustomHeight: false,
                BaseColumnWidth: null,
                DefaultColumnWidthChars: null,
                ZeroHeight: false),
            Columns = [new ColumnSpan(1, 8, ColumnWidthChars, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0)],
            Drawings = frames,
        };

    /// <summary>Lays one sheet out through the real engine, under the standing deterministic options.</summary>
    /// <remarks>
    /// Two <c>cellXfs</c>: slot 0 at the Normal font, slot 1 at 30 pt — the size that makes §3.2's
    /// fourth trigger fire with nothing in the markup that looks like a height. The FS-06 stage
    /// keeps a builder of its own so that the substitution §3 makes for Calibri does not land in the
    /// report these assertions read.
    /// </remarks>
    private static LayoutRun Lay(Sheet sheet, IChartFramePainter? chartPainter)
    {
        var builder = new ReportBuilder(LayoutEngineRun.Messages);
        var model = new WorkbookModel(DateSystem.Date1900, [sheet], [], DocProps: null, WorkbookDetections.None);

        using var text = TextStage.Create();
        LayoutResult result = new LayoutEngine(new LayoutInputs(
            TestSheets.Styles(
                [TestSheets.Xf(), TestSheets.Xf(fontId: 1)],
                fonts: [FontRecord.Default, Tall()]),
            LayoutEngineRun.NormalFace,
            LayoutEngineRun.NormalSizePt,
            text.Fonts,
            text.Shaper,
            ResourceLimits.Defaults,
            CfReferenceDate.DeterministicReferenceDate,
            LayoutEngineRun.EngineVersion,
            new string('0', 64),
            Regional: null,
            chartPainter)).Layout(model, LayoutEngineRun.Options, builder);

        return new LayoutRun(result, LayoutReport.Seal(builder));
    }

    /// <summary>One run's two observables: the pages it laid out, and the report it sealed.</summary>
    /// <remarks>
    /// The pages outlive the <see cref="TextStage"/> they were shaped through — <see cref="IrOp"/>
    /// is data — which is the same arrangement <see cref="LayoutEngineRun.Layout(string)"/> takes.
    /// </remarks>
    private readonly record struct LayoutRun(LayoutResult Result, CompatibilityReport Report);

    private static FontRecord Tall() => new(
        Name: "Calibri",
        SizePt: 30,
        Bold: false,
        Italic: false,
        UnderlineKind.None,
        Strike: false,
        VertAlignKind.Baseline,
        Color: null,
        Family: 2,
        Charset: null,
        Scheme: null);
}
