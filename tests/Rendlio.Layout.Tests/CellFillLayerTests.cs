using Rendlio.Ir;
using Rendlio.Model;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §12's layer 3 on its own — the shapes <c>LAY/assembly-order</c>'s golden cannot carry.
/// </summary>
/// <remarks>
/// <para>
/// The fixture is <b>one</b> page of <b>one</b> sheet, so it does not show how neighbours of one colour become one
/// area, the part a page paints of a range that goes on on the next one, a range whose anchor is on the
/// <em>previous</em> page, the title band that §6.1 repeats, and §6.5's scale and origin applied exactly once.
/// </para>
/// <para>
/// Every rig below is built the way <c>LayoutEngine</c> builds one — a real <see cref="MergeLayout"/>
/// over the sheet's own <c>mergeCells</c>, projected through the page's two <see cref="PageAxis"/>
/// instances — so the geometry under test is the geometry that ships.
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
    public void A_cell_the_sheet_does_not_state_shows_the_fill_of_its_column()
    {
        // D1 and D2 are filled by a `cols/col/@style` and the sheet states no `c` element for either of them and
        // no `row` element for row 2 at all. A pass over stated cells would emit B1 alone.
        Sheet sheet = Of([PlainRow(1, Blank("A1", 0), Blank("B1", 1))], columns: [StyledColumns(4, 4, 1)]);
        PagePlacement page = Page(1, 2, 1, 4);

        List<IrFillRectOp> ops = Draw(sheet, Styled(), page, Frame(sheet, page));

        ops.Select(static op => op.Rect).ShouldBe(
        [
            Filled(10.0, 0.0, ColumnPt, RowPt),       // B1
            Filled(30.0, 0.0, ColumnPt, 2 * RowPt),   // D1:D2, which the sheet never mentions
        ]);
        ops.ShouldAllBe(op => op.Rgba == Green.Value);
    }

    [Fact]
    public void Neighbours_of_one_colour_are_one_area_and_other_colours_and_holes_divide_it()
    {
        // Two rows of three, then a row that is one shorter, then a red cell beside a green one, then a hole.
        Sheet sheet = Of(
        [
            PlainRow(1, Blank("A1", 1), Blank("B1", 1), Blank("C1", 1)),
            PlainRow(2, Blank("A2", 1), Blank("B2", 1), Blank("C2", 1)),
            PlainRow(3, Blank("A3", 1), Blank("B3", 1)),
            PlainRow(4, Blank("A4", 1), Blank("B4", 2), Blank("C4", 2)),
            PlainRow(5, Blank("A5", 1), Blank("C5", 2)),
        ]);
        PagePlacement page = Page(1, 5, 1, 3);

        List<IrFillRectOp> ops = Draw(sheet, Styled(), page, Frame(sheet, page));

        ops.Select(static op => (op.Rect, op.Rgba)).ShouldBe(
        [
            (Filled(0.0, 0.0, 3 * ColumnPt, 2 * RowPt), Green.Value),
            (Filled(0.0, 2 * RowPt, 2 * ColumnPt, RowPt), Green.Value),
            (Filled(0.0, 3 * RowPt, ColumnPt, 2 * RowPt), Green.Value),
            (Filled(ColumnPt, 3 * RowPt, 2 * ColumnPt, RowPt), Red.Value),
            (Filled(2 * ColumnPt, 4 * RowPt, ColumnPt, RowPt), Red.Value),
        ]);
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
    public void A_merged_range_is_part_of_the_area_of_its_colour()
    {
        Sheet sheet = Of(
            [PlainRow(1, Blank("A1", 1), Blank("B1", 1), Blank("D1", 1))],
            merges: [Range("B1", "C1")]);
        PagePlacement page = Page(1, 1, 1, 4);

        Draw(sheet, Styled(), page, Frame(sheet, page))
            .Select(static op => op.Rect)
            .ShouldBe([Filled(0.0, 0.0, 4 * ColumnPt, RowPt)]);
    }

    [Fact]
    public void A_range_crossing_a_page_boundary_is_clipped_to_each_pages_slice()
    {
        // §8.9: every page draws its part of the range. A1 is not on page 2, and it is still where the colour comes from.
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
    public void The_repeated_title_rows_and_columns_keep_their_fill_and_join_the_pages_own_cells()
    {
        // Row 1 and column A are repeated, the page itself is C5:D6. A1:B1 is one merged heading, D1 has none.
        Sheet sheet = Of(
            [
                PlainRow(1, Blank("A1", 1), Blank("C1", 1)),
                PlainRow(5, Blank("A5", 2), Blank("C5", 2)),
                PlainRow(6, Blank("A6", 2)),
            ],
            merges: [Range("A1", "B1")]);
        PagePlacement page = Page(5, 6, 3, 4, titleRows: true);
        PageFrame frame = Frame(sheet, page, titleRows: new PageBand(1, 1), titleColumns: new PageBand(1, 1));

        Draw(sheet, Styled(), page, frame)
            .Select(static op => (op.Rect, op.Rgba))
            .ShouldBe(
            [
                (Filled(0.0, 0.0, 2 * ColumnPt, RowPt), Green.Value),   // A1 and C1, side by side on the page
                (Filled(0.0, RowPt, 2 * ColumnPt, RowPt), Red.Value),   // A5 and C5
                (Filled(0.0, 2 * RowPt, ColumnPt, RowPt), Red.Value),   // A6
            ]);
    }

    [Fact]
    public void The_pages_origin_and_its_scale_are_applied_once()
    {
        // §6.5's placement and §5.3's s/100, applied once at emission. A scale of 0.5 with a non-zero origin
        // separates "scaled" from "translated": doubling either one moves exactly one of the four numbers per rect.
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
