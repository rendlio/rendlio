using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The two arms of FS-03 §14's fourth bullet that <c>LAY/drawing-frame-pages</c> cannot reach: a
/// frame cut by a <b>column</b> break, and a frame the <b>printable body</b> cuts rather than the
/// slice — plus the arguments <see cref="DrawingLayer"/> refuses.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the column break is a case of its own.</b> The committed fixture straddles a horizontal
/// break, so <c>Overlap</c>'s genuine-cut arm is exercised on <em>y</em> and on y alone; on x every
/// frame there is wholly inside its page. The projection is symmetric by construction and nothing
/// says so, which is exactly the shape of defect a symmetric implementation invites — one axis
/// written twice and the second one wrong. The sheet here is synthetic rather than a second workbook
/// because the claim is arithmetic over a grid, not anything a file format decides.
/// </para>
/// <para>
/// <b>Why the body clip is a case of its own.</b> §14's fourth bullet names two clips — the page's
/// own part of the frame and "the page body rect" — and on an ordinary sheet the second can never
/// bind, because a page's slice is always inside its body. Only §6.3 step 4's oversize strip puts a
/// slice <em>wider</em> than the body, and that is the only state in which dropping the body
/// intersection changes an op. Without this test that half of the bullet is unobserved.
/// </para>
/// </remarks>
public sealed class DrawingLayerPageMappingTests
{
    /// <summary>The sheet's stated default row height, in points.</summary>
    private const double BaseRowHeightPt = 20.0;

    /// <summary>The column width every ordinary sheet here states, in character units.</summary>
    private const double ColumnWidthChars = 10.7109375;

    /// <summary>What that width resolves to under FS-03 §2.2, in points.</summary>
    private const double ColumnWidthPt = 56.25;

    /// <summary>§5.4's printable body on the default page setup: <c>612 − 50.4 − 50.4</c>.</summary>
    private const double PrintableWidthPt = 511.2;

    /// <summary>The page x of the body's left edge — the default left margin, 0.7 in.</summary>
    private const double BodyLeftPt = 50.4;

    /// <summary>The page y of the body's top edge — the default top margin, 0.75 in.</summary>
    private const double BodyTopPt = 54.0;

    /// <summary>The tolerance for a coordinate the layer derives as a difference of two page x's.</summary>
    /// <remarks>
    /// <c>DrawingLayer.Overlap</c> takes an extent from the rectangle it belongs to wherever one
    /// rectangle contains the other, and only a genuine cut falls back to <c>end − start</c> — which
    /// carries the error of both coordinates. So a cut edge is compared within a tolerance and an
    /// extent the layer <em>preserved</em> is compared exactly, which is what keeps this file able
    /// to see that branch disappear.
    /// </remarks>
    private const double CutTolerancePt = 1e-9;

    /// <summary>
    /// A frame cut by a <b>column</b> break is painted on both pages, each clipped to that page's
    /// own part, and the two parts partition its width.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Ten columns of 56.25 pt are 562.5 pt against a 511.2 pt body, so §6.3 cuts after column 9 at
    /// sheet x = 506.25. The frame spans columns 9 and 10 — sheet x ∈ [450, 562.5) — so page 1
    /// carries 56.25 pt ending at its slice's right edge and page 2 carries the remaining 56.25 pt
    /// from its own body origin.
    /// </para>
    /// <para>
    /// <b>Both extents are the cut's, and page 2's is the interesting one.</b> The slice is
    /// mathematically inside the frame there, which is the case <c>DrawingLayer.Overlap</c> keeps an
    /// exact-extent branch for — but the frame's mapped edges carry the rounding of an origin folded
    /// through <see cref="FrameTransform"/>, so <c>sliceEnd &lt;= frameEnd</c> misses by one ULP and
    /// the extent is derived. Measured on this sheet: 56.249999999999986 rather than 56.25. That is
    /// determinism-safe (IEEE, and identical on both target platforms) and is why the widths here
    /// are compared within <see cref="CutTolerancePt"/> while the positions, which take no
    /// subtraction, are compared exactly.
    /// </para>
    /// </remarks>
    [Fact]
    public void A_frame_straddling_a_column_break_is_painted_on_both_pages_clipped_to_each_pages_own_part()
    {
        var painter = new FillClipChartPainter();
        LayoutResult result = Lay(ColumnStraddleSheet(), painter);

        result.Ir.Pages.Count.ShouldBe(2);
        painter.Requests.ShouldHaveSingleItem();
        painter.Paints.Count.ShouldBe(2);

        // FS-19 §10.1: the painter draws the whole frame on each page — 112.5 pt of it, twice — and
        // the clip is what each page shows of it.
        IrRect firstPaint = Filled(result, page: 0).ShouldHaveSingleItem();
        IrRect secondPaint = Filled(result, page: 1).ShouldHaveSingleItem();

        firstPaint.W.ShouldBe(2.0 * ColumnWidthPt);
        secondPaint.W.ShouldBe(2.0 * ColumnWidthPt);

        IrRect first = Visible(result, page: 0, firstPaint);
        IrRect second = Visible(result, page: 1, secondPaint);

        // Page 1: the frame's left edge is where the sheet puts it, and the cut is the slice's own
        // right edge — nine columns of body, not the 511.2 pt the body would have allowed.
        first.X.ShouldBe(BodyLeftPt + 450.0);
        (first.X + first.W).ShouldBe(BodyLeftPt + (9.0 * ColumnWidthPt), CutTolerancePt);

        // Page 2: the frame starts at this page's own body origin — the sheet's 450 pt maps to a
        // negative page x and is clipped away — and runs for the column the page carries.
        second.X.ShouldBe(BodyLeftPt);
        second.W.ShouldBe(ColumnWidthPt, CutTolerancePt);

        // The row axis takes no cut on either page, so it stays exact on both.
        second.Y.ShouldBe(BodyTopPt);
        second.H.ShouldBe(2.0 * BaseRowHeightPt);
        first.Y.ShouldBe(BodyTopPt);
        first.H.ShouldBe(2.0 * BaseRowHeightPt);

        // A partition of the frame's width, not two copies of it.
        (first.W + second.W).ShouldBe(2.0 * ColumnWidthPt, CutTolerancePt);
    }

    /// <summary>What one page shows of one painted rectangle: it, cut by the clip around it.</summary>
    /// <remarks>
    /// FS-19 §10.1's measured clip is the page's own content block, so the visible part of a frame
    /// is no longer an op and has to be composed — which is the shape of the rule rather than a
    /// weakening of the assertion: the block is what the device cuts with, and a renderer applying
    /// it arrives at exactly this rectangle.
    /// </remarks>
    private static IrRect Visible(LayoutResult result, int page, IrRect painted)
    {
        IReadOnlyList<IrOp> ops = result.Ir.Pages[page].Ops;

        for (int at = 1; at < ops.Count; at++)
        {
            if (ops[at] is not IrFillRectOp { Rgba: FillClipChartPainter.Rgba } fill || fill.Rect != painted)
            {
                continue;
            }

            IrRect clip = ops[at - 1].ShouldBeOfType<IrClipRectOp>().Rect;

            return new IrRect(
                Math.Max(clip.X, painted.X),
                Math.Max(clip.Y, painted.Y),
                Overlap(painted.X, painted.W, clip.X, clip.W),
                Overlap(painted.Y, painted.H, clip.Y, clip.H));
        }

        throw new InvalidOperationException($"page {page} paints no frame at {painted}.");
    }

    /// <summary>One axis of a painted rectangle's overlap with the clip around it.</summary>
    /// <remarks>
    /// <b>An extent one of the two already has is not recomputed</b>, which is the rule
    /// <c>DrawingLayer.Overlap</c> states and the reason it states it: a 112.5 pt frame at page
    /// x 162.9 has far edge 275.4, and neither number is exact in binary, so <c>275.4 − 162.9</c> is
    /// 112.49999999999997. The device applying this clip would show the frame's own width, so a
    /// helper that derived it would be measuring its own subtraction rather than the layer.
    /// </remarks>
    private static double Overlap(double paintedStart, double paintedExtent, double clipStart, double clipExtent)
    {
        double paintedEnd = paintedStart + paintedExtent;
        double clipEnd = clipStart + clipExtent;

        return paintedStart >= clipStart && paintedEnd <= clipEnd
            ? paintedExtent
            : clipStart >= paintedStart && clipEnd <= paintedEnd
                ? clipExtent
                : Math.Min(paintedEnd, clipEnd) - Math.Max(paintedStart, clipStart);
    }
    /// <summary>
    /// §14's "clipped to the page body rect": a frame wider than §5.4's printable body is cut by it,
    /// even where the page's slice is wider still.
    /// </summary>
    /// <remarks>
    /// One column of ~1 054 pt is §6.3 step 4's oversize strip — its own page, clipped at the page
    /// edge (§6.6, W3003) — so the slice is far wider than the 511.2 pt body and a 600 pt frame
    /// inside it is cut by the body alone. The body is wholly inside the frame on x, so the width is
    /// the body's own and is not derived as a difference.
    /// </remarks>
    [Fact]
    public void A_frame_wider_than_the_printable_body_is_clipped_to_the_body_and_not_to_the_slice()
    {
        var painter = new FillClipChartPainter();
        LayoutResult result = Lay(OversizeColumnSheet(), painter);

        IrRect painted = Filled(result, page: 0).ShouldHaveSingleItem();
        painted.W.ShouldBe(600.0);

        IrRect clip = Visible(result, page: 0, painted);

        clip.X.ShouldBe(BodyLeftPt);
        clip.W.ShouldBe(PrintableWidthPt, CutTolerancePt);

        // And the body really did the cutting: the frame is 600 pt wide and the slice wider than
        // that, so a layer clipping only to its slice would have shown the whole 600.
        clip.W.ShouldBeLessThan(600.0);
        painter.Paints.ShouldHaveSingleItem().Clip.X.ShouldBe(clip.X);
        painter.Paints[0].Clip.W.ShouldBe(clip.W, CutTolerancePt);
    }

    /// <summary>The arguments the layer refuses rather than maps a frame from.</summary>
    /// <remarks>
    /// The two title extents are checked the way <see cref="BorderLayer"/> checks its own, which is
    /// what the doc comment on <c>DrawingLayer.Page</c> claims — today's one caller hands both layers
    /// the same expression, so the claim is only checkable from here. A non-finite extent that did
    /// not throw would reach <see cref="FrameTransform"/> and put a page of <c>NaN</c> rectangles in
    /// the IR.
    /// </remarks>
    [Fact]
    public void The_layer_refuses_the_arguments_it_cannot_map_from()
    {
        LayoutFixtureRunResult parse = LayoutFixtureRun.Read(LayoutFixtures.DrawingFramePages);
        SheetPages sheet = LayoutEngineRun.Paginate(parse, LayoutFixtures.StraddleSheetName);

        var report = new ReportBuilder(LayoutEngineRun.Messages);
        var images = new ImageTable(parse.Workbook.Media);
        using var text = ShapeTextStage.Create(report, parse.Styles);

        DrawingLayer layer = DrawingLayer.Plan(
            sheet,
            LayoutEngineRun.NormalFace,
            LayoutEngineRun.NormalSizePt,
            new FillClipChartPainter(),
            images,
            text.Layout,
            theme: null,
            governor: null,
            report).ShouldNotBeNull();

        AreaPages area = sheet.Areas[0];
        PagePlacement placement = area.Pages[0];
        ResolvedPageSetup setup = sheet.Setup.ShouldNotBeNull();

        // The control: with those very arguments the page draws something, so every refusal below
        // is about the argument it names and not about a layer that had nothing to paint.
        layer.Page(placement, area, 0.0, 0.0, setup).ShouldNotBeEmpty();

        Should.Throw<ArgumentNullException>(() => DrawingLayer.Plan(
            null!, LayoutEngineRun.NormalFace, LayoutEngineRun.NormalSizePt, new FillClipChartPainter(), images, text.Layout, null, null, report));
        Should.Throw<ArgumentNullException>(() => DrawingLayer.Plan(
            sheet, null!, LayoutEngineRun.NormalSizePt, new FillClipChartPainter(), images, text.Layout, null, null, report));
        Should.Throw<ArgumentNullException>(() => DrawingLayer.Plan(
            sheet, LayoutEngineRun.NormalFace, LayoutEngineRun.NormalSizePt, new FillClipChartPainter(), null!, text.Layout, null, null, report));
        Should.Throw<ArgumentNullException>(() => DrawingLayer.Plan(
            sheet, LayoutEngineRun.NormalFace, LayoutEngineRun.NormalSizePt, new FillClipChartPainter(), images, null!, null, null, report));
        Should.Throw<ArgumentNullException>(() => DrawingLayer.Plan(
            sheet, LayoutEngineRun.NormalFace, LayoutEngineRun.NormalSizePt, new FillClipChartPainter(), images, text.Layout, null, null, null!));
        Should.Throw<ArgumentNullException>(() => layer.Page(null!, area, 0.0, 0.0, setup));
        Should.Throw<ArgumentNullException>(() => layer.Page(placement, null!, 0.0, 0.0, setup));
        Should.Throw<ArgumentNullException>(() => layer.Page(placement, area, 0.0, 0.0, null!));

        Should.Throw<ArgumentOutOfRangeException>(() => layer.Page(placement, area, -1.0, 0.0, setup));
        Should.Throw<ArgumentOutOfRangeException>(() => layer.Page(placement, area, 0.0, -1.0, setup));
        Should.Throw<ArgumentOutOfRangeException>(() => layer.Page(placement, area, double.NaN, 0.0, setup));
        Should.Throw<ArgumentOutOfRangeException>(() => layer.Page(placement, area, 0.0, double.NaN, setup));
        Should.Throw<ArgumentOutOfRangeException>(() => layer.Page(placement, area, double.PositiveInfinity, 0.0, setup));
    }

    /// <summary>Every rectangle the fake painter filled on one page, in emission order.</summary>
    private static IReadOnlyList<IrRect> Filled(LayoutResult result, int page) =>
        [.. result.Ir.Pages[page].Ops.OfType<IrFillRectOp>()
            .Where(static op => op.Rgba == FillClipChartPainter.Rgba)
            .Select(static op => op.Rect)];

    /// <summary>
    /// Ten columns of 56.25 pt, and a chart frame spanning columns 9 and 10 — so §6.3's column cut
    /// falls inside the frame.
    /// </summary>
    private static Sheet ColumnStraddleSheet() => SheetWith(
        Frame(column1: 9, widthPt: 2.0 * ColumnWidthPt),
        ColumnWidthChars,
        lastColumn: 16);

    /// <summary>
    /// One column far wider than §5.4's body — §6.3 step 4's oversize strip — with a 600 pt frame
    /// inside it.
    /// </summary>
    private static Sheet OversizeColumnSheet() => SheetWith(
        Frame(column1: 1, widthPt: 600.0),
        columnWidthChars: 200.0,
        lastColumn: 1);

    /// <summary>
    /// A <c>oneCellAnchor</c> chart frame at row 1 of one column, two base rows tall — so the rows it
    /// spans are fixed and only its column arithmetic is in question.
    /// </summary>
    private static DrawingFrame Frame(int column1, double widthPt) => new(
        DrawingFrameKind.GraphicFrame,
        GraphicFrameContent.Chart,
        new DrawingAnchor(
            DrawingAnchorKind.OneCell,
            new DrawingAnchorCell(Col1: column1, ColOffsetEmu: 0, Row1: 1, RowOffsetEmu: 0),
            To: null,
            Position: null,
            new EmuVector(
                (long)(widthPt * AnchorGeometry.EmuPerPoint),
                (long)(2.0 * BaseRowHeightPt * AnchorGeometry.EmuPerPoint))),
        Name: "Chart 1",
        Hidden: false,
        ChartPartName: "xl/charts/chart1.xml",
        ImagePartName: null,
        PictureSource.None,
        Content: null,
        PrintsWithSheet: true);

    /// <summary>One sheet at a stated grid, carrying one frame and one cell to anchor §4.2 on.</summary>
    private static Sheet SheetWith(DrawingFrame frame, double columnWidthChars, int lastColumn) =>
        TestSheets.Of([TestSheets.PlainRow(1, TestSheets.Text("A1", "x"))]) with
        {
            Format = new SheetFormat(
                BaseRowHeightPt,
                CustomHeight: false,
                BaseColumnWidth: null,
                DefaultColumnWidthChars: null,
                ZeroHeight: false),
            Columns = [new ColumnSpan(1, lastColumn, columnWidthChars, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0)],
            Drawings = [frame],
        };

    /// <summary>Lays one synthetic sheet out through the real engine under the standing options.</summary>
    private static LayoutResult Lay(Sheet sheet, IChartFramePainter painter)
    {
        var builder = new ReportBuilder(LayoutEngineRun.Messages);
        var model = new WorkbookModel(DateSystem.Date1900, [sheet], [], DocProps: null, WorkbookDetections.None);

        using var text = TextStage.Create(builder);
        return new LayoutEngine(new LayoutInputs(
            TestSheets.Styles([TestSheets.Xf()]),
            LayoutEngineRun.NormalFace,
            LayoutEngineRun.NormalSizePt,
            text.Fonts,
            text.Shaper,
            ResourceLimits.Defaults,
            CfReferenceDate.DeterministicReferenceDate,
            LayoutEngineRun.EngineVersion,
            new string('0', 64),
            Regional: null,
            painter)).Layout(model, LayoutEngineRun.Options, builder);
    }
}
