using Rendlio.Ir;
using Rendlio.Model;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §12's layer 3 on its own — the shapes <c>LAY/assembly-order</c>'s golden cannot carry.
/// </summary>
/// <remarks>
/// <para>
/// The fixture pins the layer's place in §12's order, its row-major walk and one §8.9 union over a
/// whole page of an Excel-openable workbook. It is <b>one</b> page of <b>one</b> sheet, so four of
/// the layer's decisions are invisible to it and to every other committed LAY golden: the slice clip
/// a merged range crossing a page boundary owes (<c>MergePlacement.PaintLimit</c>, lifted out of the
/// union's local coordinates before the two rectangles meet), a range whose anchor is on the
/// <em>previous</em> page supplying the colour anyway, the OPEN-30 scoping that keeps §6.1's
/// repeated title band out of this layer, and §6.5's scale and origin applied exactly once.
/// </para>
/// <para>
/// Every rig below is built the way <c>LayoutEngine</c> builds one — a real <see cref="MergeLayout"/>
/// over the sheet's own <c>mergeCells</c>, projected through the page's two <see cref="PageAxis"/>
/// instances — so the geometry under test is the geometry that ships, and the coordinate space
/// <c>PaintLimit</c> is stated in is the producer's rather than this file's reading of it.
/// </para>
/// </remarks>
public sealed class CellFillLayerTests
{
    /// <summary>Every column of every rig, in points. Not 1 pt, so a coordinate cannot be an index.</summary>
    private const double ColumnPt = 10.0;

    /// <summary>Every row of every rig, in points, and not the column width for the same reason.</summary>
    private const double RowPt = 20.0;

    /// <summary>The colour <c>fills</c> index 1 paints in every rig below.</summary>
    private static readonly Rgba Green = Rgba.FromRgb(0x00FF00);

    /// <summary>A second colour, so that "the anchor's fill" is falsifiable rather than tautological.</summary>
    private static readonly Rgba Red = Rgba.FromRgb(0xFF0000);

    /// <summary>Index 0 states nothing, 1 paints <see cref="Green"/>, 2 paints <see cref="Red"/>.</summary>
    private static readonly IReadOnlyList<Fill> Painting =
    [
        Fill.None,
        new Fill.Pattern(PatternType.Solid, Green, Rgba.White),
        new Fill.Pattern(PatternType.Solid, Red, Rgba.White),
    ];

    /// <summary><c>cellXfs</c>: 0 unfilled, 1 green, 2 red.</summary>
    private static StyleTable Styled() => Styles([Xf(), Xf(fillId: 1), Xf(fillId: 2)], fills: Painting);

    [Fact]
    public void Every_painting_cell_of_the_slice_is_one_rect_in_row_major_order()
    {
        // The walk is dense over the slice, which is the difference from layer 6: D1 and D2 are
        // filled by a `cols/col/@style` and the sheet states no `c` element for either of them and
        // no `row` element for row 2 at all. A pass over stated cells would emit B1 alone.
        Sheet sheet = Of([PlainRow(1, Blank("A1", 0), Blank("B1", 1))], columns: [StyledColumns(4, 4, 1)]);
        PagePlacement page = Page(1, 2, 1, 4);

        List<IrFillRectOp> ops = Draw(sheet, Styled(), page, Frame(sheet, page));

        ops.Select(static op => op.Rect).ShouldBe(
        [
            Filled(10.0, 0.0, ColumnPt, RowPt),   // B1
            Filled(30.0, 0.0, ColumnPt, RowPt),   // D1
            Filled(30.0, 20.0, ColumnPt, RowPt),  // D2, which the sheet never mentions
        ]);
        ops.ShouldAllBe(op => op.Rgba == Green.Value);
    }

    [Fact]
    public void A_hidden_row_or_column_paints_nothing()
    {
        // §2.4 and §3.1 give a hidden entry zero extent, and a zero-extent rect is ink nowhere —
        // an op FS-08 §7 would carry for nothing. The rig fills the whole slice so that what is
        // left is the hiding and not a cell that was never filled.
        Sheet sheet = Of(columns: [StyledColumns(1, 4, 1)]);
        PagePlacement page = Page(1, 2, 1, 2);

        List<IrFillRectOp> ops = Draw(
            sheet,
            Styled(),
            page,
            Frame(sheet, page, hiddenRows: [2], hiddenColumns: [1]));

        ops.Select(static op => op.Rect).ShouldBe([Filled(0.0, 0.0, ColumnPt, RowPt)]);
    }

    [Fact]
    public void A_merged_range_is_painted_once_over_the_union_and_never_at_its_members()
    {
        // §8.9: "the anchor's effective fill paints the whole union rect". C1 states a fill of its
        // own — red, and a different one from the anchor's — so a walk that emitted members would
        // show up as a second op AND as the wrong colour, and one that took the colour from the
        // wrong cell would show up as red alone.
        Sheet sheet = Of(
            [PlainRow(1, Blank("B1", 1), Blank("C1", 2)), PlainRow(2, Blank("B2", 2), Blank("C2", 2))],
            merges: [Range("B1", "C2")]);
        PagePlacement page = Page(1, 2, 1, 4);

        List<IrFillRectOp> ops = Draw(sheet, Styled(), page, Frame(sheet, page));

        ops.Count.ShouldBe(1);
        ops[0].Rect.ShouldBe(Filled(10.0, 0.0, 2 * ColumnPt, 2 * RowPt));
        ops[0].Rgba.ShouldBe(Green.Value);
    }

    [Fact]
    public void A_merged_range_takes_the_place_of_its_first_drawn_column_in_the_row()
    {
        // §12's row-major order over the slice, stated to the tie: the range is emitted where a cell
        // at its first drawn column would have been, not appended after the row's own cells. Both
        // orders emit three ops of the same three rects, so only the sequence separates them.
        Sheet sheet = Of(
            [PlainRow(1, Blank("A1", 1), Blank("B1", 1), Blank("D1", 1))],
            merges: [Range("B1", "C1")]);
        PagePlacement page = Page(1, 1, 1, 4);

        List<IrFillRectOp> ops = Draw(sheet, Styled(), page, Frame(sheet, page));

        ops.Select(static op => op.Rect).ShouldBe(
        [
            Filled(0.0, 0.0, ColumnPt, RowPt),        // A1, the row's own cell
            Filled(10.0, 0.0, 2 * ColumnPt, RowPt),   // B1:C1, at B1's place
            Filled(30.0, 0.0, ColumnPt, RowPt),       // D1, after it
        ]);
    }

    [Fact]
    public void A_range_crossing_a_page_boundary_is_clipped_to_each_pages_slice()
    {
        // §8.9's "every page draws it clipped to that page's slice". A1:D1 is 40 pt of union across
        // two 20 pt pages, and PaintLimit is stated in coordinates LOCAL to the union's top-left —
        // which on page 2 begins 20 pt before the block's own origin. So the limit is lifted into
        // block space before the meet is taken, and the two failure modes are both visible here:
        // ignoring the limit paints 40 pt (page 1) or starts 20 pt outside the body (page 2), and
        // taking the meet without lifting paints nothing at all on page 2.
        //
        // Page 2 also carries the anchor half of the same sentence: A1 is not a cell page 2's walk
        // ever reaches, and it is still where the colour comes from.
        Sheet sheet = Of([PlainRow(1, Blank("A1", 1))], merges: [Range("A1", "D1")]);

        PagePlacement first = Page(1, 1, 1, 2, originX: 100.0, originY: 200.0);
        PagePlacement second = Page(1, 1, 3, 4, originX: 100.0, originY: 200.0);

        List<IrFillRectOp> left = Draw(sheet, Styled(), first, Frame(sheet, first));
        List<IrFillRectOp> right = Draw(sheet, Styled(), second, Frame(sheet, second));

        left.Select(static op => op.Rect).ShouldBe([Filled(100.0, 200.0, 2 * ColumnPt, RowPt)]);
        right.Select(static op => op.Rect).ShouldBe([Filled(100.0, 200.0, 2 * ColumnPt, RowPt)]);
        right[0].Rgba.ShouldBe(Green.Value);
    }

    [Fact]
    public void The_layer_is_scoped_to_the_slice_and_does_not_repeat_the_title_band()
    {
        // FS-03 OPEN-30, as the row stands: §12's line 3 says "over the page slice", and PageSlice's
        // R1..R2 exclude §6.1's repeated title band by construction — so a title cell's fill does not
        // repeat with the band's text on pages 2+, and neither does a merged range that lives only
        // there. The band is genuinely on this page: the axis lays it out first (A5 sits one row
        // height in) and MergeLayout hands the layer a placement for A1:B1, which InSlice drops.
        Sheet sheet = Of(
            [PlainRow(1, Blank("A1", 1)), PlainRow(5, Blank("A5", 1))],
            merges: [Range("A1", "B1")]);
        PagePlacement page = Page(5, 5, 1, 2, titleRows: true);
        PageFrame frame = Frame(sheet, page, titleRows: new PageBand(1, 1));

        frame.Merges.Count.ShouldBe(1, "the page draws the band, so the range reached the layer");
        frame.Rows.Bands.ShouldBe([new PageBand(1, 1), new PageBand(5, 5)]);

        Draw(sheet, Styled(), page, frame)
            .Select(static op => op.Rect)
            .ShouldBe([Filled(0.0, RowPt, ColumnPt, RowPt)]);
    }

    [Fact]
    public void The_pages_origin_and_its_scale_are_applied_once_on_both_paths()
    {
        // §6.5's placement and §5.3's s/100, applied once at emission — on the cell path and on the
        // merged-union path alike, which are two call sites of one helper and would drift apart if
        // they ever stopped being. A scale of 0.5 with a non-zero origin separates "scaled" from
        // "translated": doubling either one moves exactly one of the four numbers per rect.
        Sheet sheet = Of([PlainRow(1, Blank("A1", 1)), PlainRow(2, Blank("B2", 1))], merges: [Range("A1", "B1")]);
        PagePlacement page = Page(1, 2, 1, 2, scale: 0.5, originX: 100.0, originY: 200.0);

        List<IrFillRectOp> ops = Draw(sheet, Styled(), page, Frame(sheet, page));

        ops.Select(static op => op.Rect).ShouldBe(
        [
            Filled(100.0, 200.0, 10.0, 10.0),  // A1:B1's union, 20 × 20 pt at the block origin
            Filled(105.0, 210.0, 5.0, 10.0),   // B2, at (10, 20) in the block
        ]);
    }

    [Fact]
    public void Arguments_are_guarded()
    {
        Sheet sheet = Of([PlainRow(1, Blank("A1", 1))]);
        StyleTable styles = Styled();
        var layer = new CellFillLayer(sheet, styles, MergeIndex.Empty);
        PagePlacement page = Page(1, 1, 1, 1);

        Should.Throw<ArgumentNullException>(() => new CellFillLayer(null!, styles, MergeIndex.Empty));
        Should.Throw<ArgumentNullException>(() => new CellFillLayer(sheet, null!, MergeIndex.Empty));
        Should.Throw<ArgumentNullException>(() => new CellFillLayer(sheet, styles, null!));
        Should.Throw<ArgumentNullException>(() => layer.Page(null!, Frame(sheet, page)));
        Should.Throw<ArgumentNullException>(() => layer.Page(page, null!));
    }

    /// <summary>One page's layer-3 ops, produced the way <see cref="LayoutEngine"/> produces them.</summary>
    private static List<IrFillRectOp> Draw(Sheet sheet, StyleTable styles, PagePlacement page, PageFrame frame) =>
    [
        .. new CellFillLayer(sheet, styles, new MergeLayout(sheet, []).Index)
            .Page(page, frame)
            .Cast<IrFillRectOp>(),
    ];

    /// <summary>
    /// The page's frame, on a uniform grid of <paramref name="gridRows"/> × <paramref name="gridColumns"/>
    /// entries — <see cref="PageFrame.Of"/>'s two axes and <see cref="MergeLayout.Page"/>'s
    /// placements, without the <see cref="SheetPages"/> that method needs to read them off a
    /// paginated sheet.
    /// </summary>
    private static PageFrame Frame(
        Sheet sheet,
        PagePlacement page,
        PageBand? titleRows = null,
        PageBand? titleColumns = null,
        IReadOnlyCollection<int>? hiddenRows = null,
        IReadOnlyCollection<int>? hiddenColumns = null,
        int gridRows = 8,
        int gridColumns = 8)
    {
        double Column(int index) =>
            index >= 1 && index <= gridColumns && hiddenColumns?.Contains(index) != true ? ColumnPt : 0.0;

        double Row(int index) =>
            index >= 1 && index <= gridRows && hiddenRows?.Contains(index) != true ? RowPt : 0.0;

        PageSlice slice = page.Slice;
        var columns = PageAxis.Of(titleColumns, new PageBand(slice.C1, slice.C2), Column, new PageBand(1, gridColumns));
        var rows = PageAxis.Of(titleRows, new PageBand(slice.R1, slice.R2), Row, new PageBand(1, gridRows));

        return new PageFrame(columns, rows, new MergeLayout(sheet, []).Page(columns, rows), TrimmedColumns: null);
    }

    /// <summary>A page over one rectangle of the grid.</summary>
    private static PagePlacement Page(
        int r1,
        int r2,
        int c1,
        int c2,
        double scale = 1.0,
        double originX = 0.0,
        double originY = 0.0,
        bool titleRows = false) => new(
        new PageSlice(AreaIndex: 0, RowBand: 0, ColStrip: 0, r1, r2, c1, c2, titleRows, TitleCols: false),
        scale,
        BlockWidthPt: 0.0,
        BlockHeightPt: 0.0,
        originX,
        originY);

    /// <summary>The rect a cell of this rectangle is filled with: <see cref="CellFillLayer.OverlapPt"/> further on two sides.</summary>
    private static IrRect Filled(double x, double y, double width, double height) =>
        new(x, y, width + CellFillLayer.OverlapPt, height + CellFillLayer.OverlapPt);
}
