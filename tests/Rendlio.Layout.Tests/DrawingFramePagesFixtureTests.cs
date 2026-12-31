using Rendlio.Ir;

namespace Rendlio.Layout.Tests;

/// <summary>
/// An <see cref="IChartFramePainter"/> that draws exactly one <c>fillRect</c> over the clip it is
/// handed, and records every call — so that what FS-03 §14's fourth bullet computed is readable off
/// the IR as a rectangle rather than inferred from a chart.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why a fake and not a chart.</b> RE-1244's chart painter has landed, but this assembly composes
/// none — it does not reference <c>Rendlio.Charts</c>, and <see cref="LayoutEngineRun"/>'s inputs
/// default <c>chartPainter</c> to null — so the seam's own arithmetic — which pages hold a frame,
/// where on each of them, and at what scale — would otherwise have no observable here at all.
/// Filling the frame's own mapped rectangle
/// is the smallest possible plan: the op's rectangle <em>is</em> the answer, and a painter that laid
/// anything else out would put its own geometry between the assertion and the thing being asserted.
/// </para>
/// <para>
/// <b>It also pins the two halves of the seam's cadence.</b> <see cref="Requests"/> grows once per
/// <see cref="Plan"/> and <see cref="Paints"/> once per <see cref="IChartFramePlan.Paint"/>, so
/// "planned once per frame whatever pages hold it, painted once per page that holds part of it" is
/// a count rather than a claim.
/// </para>
/// </remarks>
internal sealed class FillClipChartPainter : IChartFramePainter
{
    /// <summary>The colour the fake fills with; nothing else in a LAY golden uses it.</summary>
    internal const uint Rgba = 0xFF3366FFu;

    private readonly List<ChartFramePlanRequest> _requests = [];
    private readonly List<(ChartFramePlanRequest Request, FrameTransform Transform, IrRect Clip)> _paints = [];

    /// <summary>Every frame the engine asked for a plan, in the order it asked.</summary>
    internal IReadOnlyList<ChartFramePlanRequest> Requests => _requests;

    /// <summary>Every page-level paint, in the order the pages were assembled.</summary>
    internal IReadOnlyList<(ChartFramePlanRequest Request, FrameTransform Transform, IrRect Clip)> Paints => _paints;

    /// <inheritdoc/>
    public IChartFramePlan? Plan(ChartFramePlanRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        _requests.Add(request);
        return new Plot(this, request);
    }

    private sealed class Plot(FillClipChartPainter painter, ChartFramePlanRequest request) : IChartFramePlan
    {
        public IReadOnlyList<IrOp> Paint(FrameTransform transform, IrRect clip)
        {
            painter._paints.Add((request, transform, clip));

            // The frame's own rectangle through the page transform, at FULL SIZE and uncut. That is
            // what FS-19 §10.1 measures a painter doing — "a frame straddling a break is drawn on
            // both pages, each time at full size and each time clipped to that page's own content
            // block" — and what makes this fake an observable of the projection rather than of the
            // clip: the `clipRect` the layer opens around it is the same rectangle for every frame
            // on a page, so a fake that filled it would say nothing about which frame it was.
            return [new IrFillRectOp(transform.Map(request.SheetRect), Rgba)];
        }
    }
}

/// <summary>
/// An <see cref="IChartFramePainter"/> that plans every frame and paints nothing — the "a painter
/// returns no ops" arm of FS-03 §12's layer 7.
/// </summary>
internal sealed class SilentChartPainter : IChartFramePainter
{
    /// <inheritdoc/>
    public IChartFramePlan? Plan(ChartFramePlanRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new Nothing();
    }

    private sealed class Nothing : IChartFramePlan
    {
        public IReadOnlyList<IrOp> Paint(FrameTransform transform, IrRect clip) => [];
    }
}

/// <summary>
/// <c>spec/fixtures/LAY/drawing-frame-pages</c> — FS-03 §14's fourth bullet and §12's layer 7, over
/// a workbook whose page rectangles are hand-computed in its <c>README.md</c>.
/// </summary>
/// <remarks>
/// The observable is <see cref="FillClipChartPainter"/>, because this assembly composes no real chart
/// painter and every frame this workbook anchors is a chart. What
/// each assertion is about is the projection: which pages hold a frame, the rectangle it is clipped
/// to on each of them, §5.3's scale, OPEN-50's hidden frame, and the plan/paint cadence FS-00 §3 R2
/// asks for.
/// </remarks>
public sealed class DrawingFramePagesFixtureTests
{
    private const string Fixture = LayoutFixtures.DrawingFramePages;

    /// <summary>The two sheets paginate to the page counts the fixture's geometry was chosen for.</summary>
    /// <remarks>
    /// Every rectangle below is stated relative to a page, so which page is which has to be pinned
    /// first: <c>Straddle</c> is two pages because its §4.2(e) rectangle is 737.04 pt of rows against a
    /// 683.16 pt page, and <c>Scaled</c> is one because §5.3's fit search took its eighteen columns to
    /// 47 %. Either number moving would silently re-index the assertions.
    /// </remarks>
    [Fact]
    public void The_two_sheets_paginate_to_two_pages_and_one()
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);

        run.Map(LayoutFixtures.StraddleSheetName).PageCount.ShouldBe(2);
        run.Map(LayoutFixtures.ScaledSheetName).PageCount.ShouldBe(1);
        run.Result.Ir.Pages.Count.ShouldBe(3);
    }

    /// <summary>
    /// The straddling frame is painted on both pages it touches, each clipped to that page's own
    /// part — and the two parts meet exactly at the break.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is the assertion the fixture exists for. The frame is eight rows tall in sheet space and the
    /// break falls five rows into it, so page 1 shows five rows ending at the body slice's bottom edge
    /// and page 2 the remaining three from the body's top edge. A layer that clipped only to §5.4's
    /// printable body — which is 684 pt tall against the slice's 677.28 — would show more on page 1
    /// and repeat it at the top of page 2.
    /// </para>
    /// <para>
    /// <b>The painter draws the whole frame on each page and the clip is what cuts it</b>, which is
    /// FS-19 §10.1's measured rule — "drawn on both pages, each time at full size and each time
    /// clipped to that page's own content block" — so this reads the halves off the clip rather than
    /// off the fill. Clipping the <em>painter</em> to the frame's own rectangle instead would lose
    /// every rotated shape's corners (FS-19 §3), which is the same seam from the other side.
    /// </para>
    /// </remarks>
    [Fact]
    public void A_frame_straddling_a_break_is_painted_on_both_pages_clipped_to_each_pages_own_part()
    {
        var painter = new FillClipChartPainter();
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture, LayoutEngineRun.Options, painter);

        // Full size on both pages, at the position each page's own origin puts it.
        Filled(run, page: 0).ShouldContain(LayoutFixtures.FramePageRects.StraddleFirstPageWhole);
        Filled(run, page: 1).ShouldContain(LayoutFixtures.FramePageRects.StraddleSecondPageWhole);

        // And what each page shows of it is that page's block ∩ the frame.
        Visible(run, page: 0, LayoutFixtures.FramePageRects.StraddleFirstPageWhole)
            .ShouldBe(LayoutFixtures.FramePageRects.StraddleFirstPage);
        Visible(run, page: 1, LayoutFixtures.FramePageRects.StraddleSecondPageWhole)
            .ShouldBe(LayoutFixtures.FramePageRects.StraddleSecondPage);

        // The halves are a partition of the frame's height, not two copies of it: the eight rows
        // C30:E38 spans.
        (LayoutFixtures.FramePageRects.StraddleFirstPage.H + LayoutFixtures.FramePageRects.StraddleSecondPage.H)
            .ShouldBe(159.36, tolerance: 1e-9);
    }

    /// <summary>What one page shows of one painted rectangle: the clip the layer opened around it.</summary>
    private static IrRect Visible(LayoutEngineRunResult run, int page, IrRect painted)
    {
        IReadOnlyList<IrOp> ops = run.Result.Ir.Pages[page].Ops;

        for (int at = 2; at < ops.Count; at++)
        {
            if (ops[at] is IrFillRectOp { Rgba: FillClipChartPainter.Rgba } fill && Rounded(fill.Rect) == painted)
            {
                IrRect clip = ops[at - 1].ShouldBeOfType<IrClipRectOp>().Rect;

                return Rounded(new IrRect(
                    Math.Max(clip.X, painted.X),
                    Math.Max(clip.Y, painted.Y),
                    Overlap(painted.X, painted.W, clip.X, clip.W),
                    Overlap(painted.Y, painted.H, clip.Y, clip.H)));
            }
        }

        throw new InvalidOperationException($"page {page} paints no frame at {painted}.");
    }

    /// <summary>The rectangle to a ten-thousandth of a point: offsets are sums of printed rows and columns.</summary>
    private static IrRect Rounded(IrRect rect) =>
        new(Math.Round(rect.X, 4), Math.Round(rect.Y, 4), Math.Round(rect.W, 4), Math.Round(rect.H, 4));

    /// <summary>One axis of a painted rectangle's overlap with the clip around it.</summary>
    /// <remarks>
    /// <b>An extent one of the two already has is not recomputed</b>, which is the rule
    /// <c>DrawingLayer.Overlap</c> states and the reason it states it: neither edge of a frame
    /// is exact in binary, so their difference is not its width to the last digit. The device applying this clip would show the frame's own width, so a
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

    /// <summary>A frame wholly inside one page's slice is painted on that page and on no other.</summary>
    [Fact]
    public void A_frame_one_page_holds_whole_is_painted_on_that_page_alone()
    {
        var painter = new FillClipChartPainter();
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture, LayoutEngineRun.Options, painter);

        // A frame one page holds whole is painted at its own rectangle and cut by nothing, so the
        // fill and what the page shows of it are the same thing.
        Filled(run, page: 0).ShouldContain(LayoutFixtures.FramePageRects.AbsoluteFirstPage);
        Visible(run, page: 0, LayoutFixtures.FramePageRects.AbsoluteFirstPage)
            .ShouldBe(LayoutFixtures.FramePageRects.AbsoluteFirstPage);
        Filled(run, page: 1).ShouldNotContain(LayoutFixtures.FramePageRects.AbsoluteFirstPage);

        // Page 2 draws one frame and it is the straddling one's tail, so the absolute frame is
        // absent by count as well as by rectangle.
        Filled(run, page: 1).Count.ShouldBe(1);
    }

    /// <summary>
    /// FS-03 §5.3's scale reaches layer 7: on the fit-to-page sheet every coordinate and every
    /// extent of the frame is scaled.
    /// </summary>
    [Fact]
    public void The_fit_to_page_sheets_frame_is_painted_at_the_sheets_scale()
    {
        var painter = new FillClipChartPainter();
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture, LayoutEngineRun.Options, painter);

        Filled(run, page: 2).ShouldHaveSingleItem().ShouldBe(LayoutFixtures.FramePageRects.ScaledPage);

        // And the transform says so itself, which is what a real painter multiplies its own font
        // sizes and stroke widths by (FS-03 §5.3's closing paragraph).
        painter.Paints
            .Where(paint => string.Equals(paint.Request.Sheet.Name, LayoutFixtures.ScaledSheetName, StringComparison.Ordinal))
            .ShouldHaveSingleItem()
            .Transform.Scale.ShouldBe(0.47);
    }

    /// <summary>
    /// Every drawn frame is wrapped in its own <c>save</c>/<c>clipRect</c>/<c>restore</c>, and the
    /// clip is the page's own content block cut by §5.4's printable body.
    /// </summary>
    /// <remarks>
    /// <para>
    /// §14's fourth bullet clips a drawing to the page body and FS-19 §10.1 measures which rectangle
    /// that is — the page's <em>content block</em>, not the frame's own rectangle — so a frame cut
    /// by a break is drawn whole and cut by the block it is drawn under. The wrapper is per frame
    /// rather than one around layer 7, which is what let RE-1248's picture arm land beside this one
    /// without sharing a graphics state with it.
    /// </para>
    /// <para>
    /// This page's block is the five columns and the thirty-four rows its slice
    /// carries, which is inside the body on both axes — so the intersection is the block itself and
    /// every frame on the page opens the same rectangle.
    /// </para>
    /// </remarks>
    [Fact]
    public void Each_painted_frame_is_wrapped_in_its_own_save_clip_restore()
    {
        var painter = new FillClipChartPainter();
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture, LayoutEngineRun.Options, painter);

        IReadOnlyList<IrOp> ops = run.Result.Ir.Pages[0].Ops;
        for (int at = 0; at < ops.Count; at++)
        {
            if (ops[at] is not IrFillRectOp { Rgba: FillClipChartPainter.Rgba } fill)
            {
                continue;
            }

            // The wrapper is read by index, so the room for it is asserted first: a regression that
            // moved a frame paint to the head or the tail of the page should fail as this test's
            // own sentence and not as an IndexOutOfRangeException from the line below.
            at.ShouldBeGreaterThanOrEqualTo(2, "a frame paint with no room before it for save/clipRect");
            (at + 1).ShouldBeLessThan(ops.Count, "a frame paint with no room after it for restore");

            ops[at - 2].ShouldBeOfType<IrSaveOp>();
            Rounded(ops[at - 1].ShouldBeOfType<IrClipRectOp>().Rect).ShouldBe(Block);
            ops[at + 1].ShouldBeOfType<IrRestoreOp>();

            // The fill is the frame, and the clip is not: this page holds a frame the break cuts,
            // so a run in which the two were equal would be one that had gone back to clipping a
            // painter to its own rectangle.
            _ = fill;
        }

        run.Result.Ir.Pages[0].Ops.OfType<IrFillRectOp>()
            .Any(static fill => fill.Rgba == FillClipChartPainter.Rgba && fill.Rect != Block)
            .ShouldBeTrue("no frame on this page is painted at anything but the clip");
    }

    /// <summary>
    /// <c>Straddle</c>'s first page's content block: five columns of 60.36 pt and thirty-four rows
    /// of 19.92 pt, from §5.4's body origin. Inside the 511.2 × 684 pt body on both axes.
    /// </summary>
    private static IrRect Block { get; } = new(50.4, 54.0, 301.8, 677.28);

    /// <summary>
    /// Layer 7 is painted after layer 6, and its frames are in the drawing part's document order.
    /// </summary>
    /// <remarks>
    /// FS-03 §12 item 7 and FS-08 §5 item 7: "every frame of a drawing part, in document order",
    /// after cell content and inside the body clip. Read as op indices rather than as a claim about
    /// the layer, because the order is <c>PageAssembly.Page</c>'s and this is the page it assembled.
    /// </remarks>
    [Fact]
    public void Layer_7_follows_cell_content_and_paints_frames_in_document_order()
    {
        var painter = new FillClipChartPainter();
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture, LayoutEngineRun.Options, painter);

        IReadOnlyList<IrOp> ops = run.Result.Ir.Pages[0].Ops;

        // Read against §12's own boundary — the body clip's `restore`, the one that closes the
        // page's first `save` — rather than against the last text op on the page. Layer 8 is
        // header/footer TEXT and is emitted after layer 7, outside that clip: this workbook
        // declares neither, but a fixture that did would invert an assertion keyed on the page's
        // last text and would still be perfectly ordered.
        int bodyRestore = BodyClipRestore(ops);
        int lastBodyText = ops.Select(static (op, at) => (op, at))
            .Last(entry => entry.at < bodyRestore && entry.op is IrTextOp).at;
        int firstFrame = ops.Select(static (op, at) => (op, at)).First(FramePaint).at;

        firstFrame.ShouldBeGreaterThan(lastBodyText);
        firstFrame.ShouldBeLessThan(bodyRestore);

        // The drawing part lists the straddling frame first and the absolute one second, and page 1
        // holds both — so document order is observable on this page as x 171.12 before x 50.4, which
        // no other ordering (by anchor, by rectangle, by name) would produce.
        Filled(run, page: 0).ShouldBe(
            [
                LayoutFixtures.FramePageRects.StraddleFirstPageWhole,
                LayoutFixtures.FramePageRects.AbsoluteFirstPage,
            ]);
    }

    /// <summary>
    /// FS-03 <b>OPEN-50</b>: a frame carrying <c>xdr:cNvPr/@hidden</c> is never planned and never
    /// painted, on a kind the painter does claim.
    /// </summary>
    [Fact]
    public void A_hidden_frame_is_neither_planned_nor_painted()
    {
        var painter = new FillClipChartPainter();
        _ = LayoutEngineRun.Layout(Fixture, LayoutEngineRun.Options, painter);

        painter.Requests.ShouldNotContain(request => request.Frame.Hidden);

        // And it is really there to have been skipped — the negative is about a frame the workbook
        // states, not about a workbook that states three.
        LayoutFixtures.Worksheets(Fixture)
            .SelectMany(static sheet => sheet.Drawings)
            .Count(static frame => frame.Hidden)
            .ShouldBe(1);
    }

    /// <summary>
    /// FS-00 §3 R2: a frame is planned exactly once per sheet — including one no page holds — and
    /// painted once per page that holds part of it.
    /// </summary>
    /// <remarks>
    /// The fourth visible frame, <c>Chart Offpage</c>, is anchored outside <c>Scaled</c>'s stated
    /// print area, and §4.2 does not run for a sheet that states one — so nothing widens the range
    /// to reach it. Its plan is still asked for, which is the whole point: a chart's report entries
    /// are owed by the decision to draw it and not by pagination's answer about where it landed.
    /// </remarks>
    [Fact]
    public void Every_visible_frame_is_planned_once_including_one_no_page_holds()
    {
        var painter = new FillClipChartPainter();
        _ = LayoutEngineRun.Layout(Fixture, LayoutEngineRun.Options, painter);

        painter.Requests.Select(static request => request.Frame.Name).ShouldBe(
            ["Chart Straddle", "Chart Absolute", "Chart Scaled", "Chart Offpage"]);

        painter.Paints.Count(static paint => string.Equals(paint.Request.Frame.Name, "Chart Straddle", StringComparison.Ordinal))
            .ShouldBe(2);
        painter.Paints.Count(static paint => string.Equals(paint.Request.Frame.Name, "Chart Offpage", StringComparison.Ordinal))
            .ShouldBe(0);
    }

    /// <summary>
    /// The rectangle a painter is handed is §14's, in <b>sheet</b> points — and the location beside
    /// it is FS-09 §2's three components.
    /// </summary>
    /// <remarks>
    /// Sheet points rather than page points is what lets a plan be made once and painted twice
    /// (FS-05 §1, corrected by this branch). The absolute-anchored frame is the one that shows it
    /// unambiguously: its <c>xdr:pos</c> is a distance from the sheet origin, so a rectangle in page
    /// coordinates would carry the 50.4/54 body offset and this one does not.
    /// </remarks>
    [Fact]
    public void The_plan_request_carries_the_sheet_rectangle_and_FS09s_location()
    {
        var painter = new FillClipChartPainter();
        _ = LayoutEngineRun.Layout(Fixture, LayoutEngineRun.Options, painter);

        ChartFramePlanRequest absolute = painter.Requests.Single(
            static request => string.Equals(request.Frame.Name, "Chart Absolute", StringComparison.Ordinal));

        absolute.SheetRect.ShouldBe(new IrRect(0.0, 40.0, 56.25, 40.0));

        // An absoluteAnchor states no cell, so FS-03 §14's report-location rule gives it the sheet
        // and the frame name and no `ref` — the same composition Rendlio.Ooxml.DrawingFrames makes.
        absolute.Location.Sheet.ShouldBe(LayoutFixtures.StraddleSheetName);
        absolute.Location.Ref.ShouldBeNull();
        absolute.Location.ObjectId.ShouldBe("Chart Absolute");

        ChartFramePlanRequest straddle = painter.Requests.Single(
            static request => string.Equals(request.Frame.Name, "Chart Straddle", StringComparison.Ordinal));

        Rounded(straddle.SheetRect).ShouldBe(new IrRect(120.72, 577.68, 120.72, 159.36));
        straddle.Location.Ref.ShouldBe("C30");
    }

    /// <summary>
    /// With no chart painter composed — which is every run this assembly makes — layer 7 emits
    /// nothing for this workbook's five chart frames, and so does a painter whose plan paints nothing.
    /// </summary>
    /// <remarks>
    /// <b>Not an empty <c>save</c>/<c>restore</c> pair.</b> The two runs are compared as canonical
    /// bytes, so a frame that was considered and drew nothing leaves a page indistinguishable from
    /// one that never had a frame — which is what keeps the committed golden, and every other LAY
    /// golden, exactly where it was.
    /// </remarks>
    [Fact]
    public void A_painter_that_paints_nothing_leaves_the_page_as_no_painter_does()
    {
        LayoutEngineRunResult bare = LayoutEngineRun.Layout(Fixture);
        LayoutEngineRunResult silent = LayoutEngineRun.Layout(Fixture, LayoutEngineRun.Options, new SilentChartPainter());

        silent.Canonical.ShouldBe(bare.Canonical);
        bare.Result.Ir.Pages.ShouldNotContain(static page => page.Ops.Any(FramePaintOp));
    }

    /// <summary>Every <c>fillRect</c> the fake painted on one page, in emission order.</summary>
    private static IReadOnlyList<IrRect> Filled(LayoutEngineRunResult run, int page) =>
        [.. run.Result.Ir.Pages[page].Ops.OfType<IrFillRectOp>()
            .Where(static op => op.Rgba == FillClipChartPainter.Rgba)
            .Select(static op => Rounded(op.Rect))];

    /// <summary>
    /// Where the page's body clip is closed: the <c>restore</c> that matches the first <c>save</c>.
    /// </summary>
    /// <remarks>
    /// §12 wraps layers 2–7 in one <c>save</c>/<c>clipRect</c>/…/<c>restore</c> around the printable
    /// body, and layers 6 and 7 both nest wrappers of their own inside it — so the boundary is the
    /// depth-0 <c>restore</c> and never the first one encountered.
    /// </remarks>
    private static int BodyClipRestore(IReadOnlyList<IrOp> ops)
    {
        int depth = 0;
        for (int at = 0; at < ops.Count; at++)
        {
            if (ops[at] is IrSaveOp)
            {
                depth++;
            }
            else if (ops[at] is IrRestoreOp && --depth == 0)
            {
                return at;
            }
        }

        throw new ShouldAssertException("the page closes no body clip");
    }

    private static bool FramePaint((IrOp Op, int At) entry) => FramePaintOp(entry.Op);

    private static bool FramePaintOp(IrOp op) => op is IrFillRectOp { Rgba: FillClipChartPainter.Rgba };
}
