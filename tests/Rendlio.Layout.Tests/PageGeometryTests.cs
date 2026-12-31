using Rendlio.Ir;

namespace Rendlio.Layout.Tests;

/// <summary>FS-03 §5.4's printable body and §6.5's centering, as arithmetic over a resolved page setup.</summary>
public sealed class PageGeometryTests
{

    /// <summary>A4 portrait at 100 % with the Normal margins: the body is 494.48 × 733.89 pt at (50.4, 54).</summary>
    private static readonly ResolvedPageSetup A4 = Setup(hCenter: false, vCenter: false);

    private static readonly PageSlice Slice = new(0, 0, 0, 1, 10, 1, 3, false, false);

    [Fact]
    public void The_printable_body_is_the_page_less_its_four_margins()
    {
        PageGeometry.PrintableWidthPt(A4).ShouldBe(595.2755905511811 - 100.8, tolerance: 1e-9);
        PageGeometry.PrintableHeightPt(A4).ShouldBe(841.8897637795276 - 108.0, tolerance: 1e-9);

        // Component-wise within EPS rather than by record equality: the body is the page less two
        // margins subtracted one after the other, and 595.28 − 50.4 − 50.4 is not the same double as
        // 595.28 − 100.8. FS-08 §6's 1e-4 rounding is what makes the golden blind to that.
        IrRect body = PageGeometry.BodyRect(A4);
        body.X.ShouldBe(50.4);
        body.Y.ShouldBe(54.0);
        body.W.ShouldBe(595.2755905511811 - 100.8, tolerance: LayoutConstants.Eps);
        body.H.ShouldBe(841.8897637795276 - 108.0, tolerance: LayoutConstants.Eps);
    }

    [Fact]
    public void An_anchored_page_puts_the_block_at_left_top_whatever_its_size()
    {
        PagePlacement placement = PageGeometry.Place(Slice, A4, 326.25, 150.0);

        placement.ScaleFactor.ShouldBe(1.0);
        placement.BlockWidthPt.ShouldBe(326.25);
        placement.BlockHeightPt.ShouldBe(150.0);
        placement.OriginXPt.ShouldBe(50.4 + OnPaper.InsetPt);
        placement.OriginYPt.ShouldBe(54.0 + OnPaper.InsetPt);
        placement.Slice.ShouldBeSameAs(Slice);
    }

    [Fact]
    public void Horizontal_centering_moves_the_block_by_half_of_what_the_body_has_to_spare()
    {
        // §6.5 and the fixture table's row: x-offset = (printableW − blockW)/2, less 0.42 pt (measured).
        PagePlacement placement = PageGeometry.Place(Slice, Setup(hCenter: true, vCenter: false), 326.25, 150.0);

        placement.OriginXPt.ShouldBe(50.4 + ((595.2755905511811 - 100.8 - 326.25) / 2.0) + OnPaper.CentredShiftPt, tolerance: 1e-9);
        placement.OriginYPt.ShouldBe(54.0 + OnPaper.InsetPt);
    }

    [Fact]
    public void Vertical_centering_likewise_and_both_together_move_both()
    {
        PagePlacement vertical = PageGeometry.Place(Slice, Setup(hCenter: false, vCenter: true), 326.25, 150.0);
        PagePlacement both = PageGeometry.Place(Slice, Setup(hCenter: true, vCenter: true), 326.25, 150.0);

        vertical.OriginXPt.ShouldBe(50.4 + OnPaper.InsetPt);
        vertical.OriginYPt.ShouldBe(54.0 + ((841.8897637795276 - 108.0 - 150.0) / 2.0) + OnPaper.CentredShiftPt, tolerance: 1e-9);
        both.OriginXPt.ShouldBe(50.4 + ((595.2755905511811 - 100.8 - 326.25) / 2.0) + OnPaper.CentredShiftPt, tolerance: 1e-9);
        both.OriginYPt.ShouldBe(54.0 + ((841.8897637795276 - 108.0 - 150.0) / 2.0) + OnPaper.CentredShiftPt, tolerance: 1e-9);
    }

    [Fact]
    public void The_block_is_measured_at_final_scale_and_so_is_its_centering()
    {
        // §6.5: "content block = titles + body slice at final scale". At 50 % a 600 pt sheet-space
        // block is 300 pt on the page, and it is the 300 that is centered.
        PagePlacement placement = PageGeometry.Place(Slice, Setup(hCenter: true, vCenter: false, scale: 50), 600.0, 150.0);

        placement.ScaleFactor.ShouldBe(0.5);
        placement.BlockWidthPt.ShouldBe(300.0);
        placement.BlockHeightPt.ShouldBe(75.0);
        placement.OriginXPt.ShouldBe(50.4 + ((595.2755905511811 - 100.8 - 300.0) / 2.0) + OnPaper.CentredShiftPt, tolerance: 1e-9);
    }

    [Fact]
    public void A_block_larger_than_the_page_is_centred_too_and_is_cut_at_the_edges_of_the_paper()
    {
        // Measured: a column of 3,900 printer pixels behind a title of 434 begins 221 before the margin.
        ResolvedPageSetup centred = Setup(hCenter: true, vCenter: true);
        PagePlacement placement = PageGeometry.Place(Slice, centred, 550.0, 900.0);

        placement.OriginXPt.ShouldBe(50.4 + ((595.2755905511811 - 100.8 - 550.0) / 2.0) + OnPaper.CentredShiftPt, tolerance: 1e-9);
        placement.OriginYPt.ShouldBe(54.0 + ((841.8897637795276 - 108.0 - 900.0) / 2.0) + OnPaper.CentredShiftPt, tolerance: 1e-9);

        IrRect clip = PageGeometry.BodyRect(centred, placement);
        clip.X.ShouldBe(placement.OriginXPt - OnPaper.InsetPt, tolerance: 1e-9);
        (clip.X + clip.W).ShouldBe(595.2755905511811, tolerance: 1e-9);
        clip.Y.ShouldBe(0.0);
        clip.H.ShouldBe(841.8897637795276, tolerance: 1e-9);
    }

    [Fact]
    public void Where_the_block_is_larger_than_the_page_the_clip_goes_to_the_edge_of_the_paper()
    {
        PagePlacement wide = PageGeometry.Place(Slice, A4, 550.0, 100.0);
        PageGeometry.BodyRect(A4, wide).ShouldBe(PageGeometry.BodyRect(A4) with { W = 595.2755905511811 - 50.4 });

        PagePlacement high = PageGeometry.Place(Slice, A4, 100.0, 800.0);
        PageGeometry.BodyRect(A4, high).ShouldBe(PageGeometry.BodyRect(A4) with { H = 841.8897637795276 - 54.0 });

        PageGeometry.BodyRect(A4, PageGeometry.Place(Slice, A4, 400.0, 700.0)).ShouldBe(PageGeometry.BodyRect(A4));
    }

    [Fact]
    public void Margins_wider_than_the_page_floor_the_body_at_zero_which_is_OPEN_28()
    {
        ResolvedPageSetup squeezed = A4 with { Margins = new MarginsPt(400.0, 400.0, 500.0, 500.0, 21.6, 21.6) };

        PageGeometry.PrintableWidthPt(squeezed).ShouldBe(0.0);
        PageGeometry.PrintableHeightPt(squeezed).ShouldBe(0.0);
        PageGeometry.BodyRect(squeezed).ShouldBe(new IrRect(400.0, 500.0, 0.0, 0.0));
    }

    [Fact]
    public void Bad_arguments_are_refused()
    {
        Should.Throw<ArgumentNullException>(() => PageGeometry.PrintableWidthPt(null!));
        Should.Throw<ArgumentNullException>(() => PageGeometry.BodyRect(null!));
        Should.Throw<ArgumentNullException>(() => PageGeometry.Place(null!, A4, 1.0, 1.0));
        Should.Throw<ArgumentNullException>(() => PageGeometry.Place(Slice, null!, 1.0, 1.0));
        Should.Throw<ArgumentOutOfRangeException>(() => PageGeometry.Place(Slice, A4, -1.0, 1.0));
        Should.Throw<ArgumentOutOfRangeException>(() => PageGeometry.Place(Slice, A4, 1.0, double.NaN));
    }

    private static ResolvedPageSetup Setup(bool hCenter, bool vCenter, int scale = 100) => new(
        PaperWPt: 595.2755905511811,
        PaperHPt: 841.8897637795276,
        Landscape: false,
        ScalePercent: scale,
        FitToWidth: null,
        FitToHeight: null,
        Margins: new MarginsPt(50.4, 50.4, 54.0, 54.0, 21.6, 21.6),
        HCenter: hCenter,
        VCenter: vCenter,
        Order: PageOrder.DownThenOver,
        PrintGridlines: false,
        PrintHeadings: false,
        Errors: ErrorDisplay.Displayed,
        FirstPageNumber: 1,
        UseFirstPageNumber: false,
        Hf: HeaderFooterSpec.Defaults);
}
