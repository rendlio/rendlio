using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §9.3's painting algorithm, clause by clause, over sheets small enough that every op can be
/// named — the half <c>LAY/border-conflict</c>'s golden cannot explain.
/// </summary>
/// <remarks>
/// The fixture pins the §9.1 conflict over all 196 pairs and the coalescing over a whole page; these
/// pin the rules that need a shape the fixture does not have: a horizontal edge, a merged range —
/// including one lying wholly off the page that gathers it — a hidden row, a zero-extent edge, two
/// <c>cols</c> spans over one column, a repeated title band, a scaled page, a CF border claim, the
/// two-page repeat of a band boundary, and a report truncated across two pages.
/// </remarks>
public sealed class BorderLayerTests
{
    /// <summary>Every column of every rig, in points. Not 1 pt, so a coordinate cannot be an index.</summary>
    private const double ColumnPt = 10.0;

    /// <summary>Every row of every rig, in points.</summary>
    private const double RowPt = 20.0;

    [Fact]
    public void The_two_edge_grids_have_the_dimensions_section_9_3_step_1_states()
    {
        // "horizontal edges (r2−r1+2) × (c2−c1+1), vertical edges (r2−r1+1) × (c2−c1+2)". Every
        // position of both grids is made to draw a stroke nothing else shares, so the op count IS
        // the grid size: a grid built one short would lose the last edge-row or the last boundary,
        // and one built one long would draw an edge outside the page.
        Sheet sheet = Grid(3, 2, distinct: true);
        StyleTable styles = DistinctStyles(3, 2);

        List<IrLineOp> ops = Paint(sheet, styles, Slice(1, 3, 1, 2));

        int horizontal = ops.Count(static op => op.Y1 == op.Y2);
        int vertical = ops.Count(static op => op.X1 == op.X2);

        horizontal.ShouldBe((3 - 1 + 2) * (2 - 1 + 1));
        vertical.ShouldBe((3 - 1 + 1) * (2 - 1 + 2));
        ops.Count.ShouldBe(horizontal + vertical);
    }

    [Fact]
    public void A_horizontal_edge_goes_to_the_upper_cell_when_the_ranks_tie()
    {
        // §9.1: "for a horizontal edge the upper cell wins". The two cells declare the same style in
        // different colours, so the winner is identifiable and nothing else can decide it.
        Sheet sheet = Of([PlainRow(1, Blank("A1", 1)), PlainRow(2, Blank("A2", 2))]);
        StyleTable styles = Styles(
            [Xf(), Xf(borderId: 1), Xf(borderId: 2)],
            borders:
            [
                BorderRecord.None,
                BorderRecord.None with { Bottom = Edge(BorderStyle.Thin, 0xAA0000) },
                BorderRecord.None with { Top = Edge(BorderStyle.Thin, 0x0000AA) },
            ]);

        List<IrLineOp> ops = Paint(sheet, styles, Slice(1, 2, 1, 1));

        // One shared edge, at the boundary between the two rows, in the upper cell's colour.
        ops.ShouldHaveSingleItem();
        ops[0].Rgba.ShouldBe(Rgba.FromRgb(0xAA0000u).Value);
        ops[0].Y1.ShouldBe(RowPt);
        ops[0].Y2.ShouldBe(RowPt);
        ops[0].X1.ShouldBe(0.0);
        ops[0].X2.ShouldBe(ColumnPt);
    }

    [Fact]
    public void A_vertical_edge_goes_to_the_left_cell_when_the_ranks_tie()
    {
        // §9.1: "for a vertical edge the left cell wins" — the transpose of the test above, because
        // one argument order serves both and a painter that passed the cells the same way round for
        // both axes would satisfy one of them and invert the other.
        Sheet sheet = Of([PlainRow(1, Blank("A1", 1), Blank("B1", 2))]);
        StyleTable styles = Styles(
            [Xf(), Xf(borderId: 1), Xf(borderId: 2)],
            borders:
            [
                BorderRecord.None,
                BorderRecord.None with { Right = Edge(BorderStyle.Thin, 0xAA0000) },
                BorderRecord.None with { Left = Edge(BorderStyle.Thin, 0x0000AA) },
            ]);

        List<IrLineOp> ops = Paint(sheet, styles, Slice(1, 1, 1, 2));

        ops.ShouldHaveSingleItem();
        ops[0].Rgba.ShouldBe(Rgba.FromRgb(0xAA0000u).Value);
        ops[0].X1.ShouldBe(ColumnPt);
        ops[0].X2.ShouldBe(ColumnPt);
        ops[0].Y1.ShouldBe(0.0);
        ops[0].Y2.ShouldBe(RowPt);
    }

    [Fact]
    public void Collinear_edges_sharing_a_stroke_become_one_op_and_a_change_of_colour_splits_them()
    {
        // §9.3 step 3: "coalesce collinear consecutive edges with identical style+color into single
        // line ops". Both halves: three cells of one stroke are one op spanning all three, and one
        // cell of a different colour in the middle of three makes three ops.
        Sheet joined = Of([PlainRow(1, Blank("A1", 1), Blank("B1", 1), Blank("C1", 1))]);
        StyleTable styles = Styles(
            [Xf(), Xf(borderId: 1), Xf(borderId: 2)],
            borders:
            [
                BorderRecord.None,
                BorderRecord.None with { Top = Edge(BorderStyle.Thin, 0xAA0000) },
                BorderRecord.None with { Top = Edge(BorderStyle.Thin, 0x0000AA) },
            ]);

        List<IrLineOp> one = Paint(joined, styles, Slice(1, 1, 1, 3));
        one.ShouldHaveSingleItem();
        one[0].X1.ShouldBe(0.0);
        one[0].X2.ShouldBe(3 * ColumnPt);

        Sheet split = Of([PlainRow(1, Blank("A1", 1), Blank("B1", 2), Blank("C1", 1))]);
        List<IrLineOp> three = Paint(split, styles, Slice(1, 1, 1, 3));
        three.Select(static op => (op.X1, op.X2, op.Rgba)).ShouldBe(
        [
            (0.0, ColumnPt, Rgba.FromRgb(0xAA0000u).Value),
            (ColumnPt, 2 * ColumnPt, Rgba.FromRgb(0x0000AAu).Value),
            (2 * ColumnPt, 3 * ColumnPt, Rgba.FromRgb(0xAA0000u).Value),
        ]);
    }

    [Fact]
    public void A_double_border_is_two_one_pixel_lines_either_side_of_the_edge()
    {
        // §9.2: "double = two 0.75 pt lines with a 0.75 pt gap, centered on the edge (offsets ±0.75
        // pt)". Both axes, because the offset is perpendicular to the edge and a painter that
        // applied it along the edge would lengthen the line instead of splitting it.
        StyleTable styles = Styles(
            [Xf(), Xf(borderId: 1)],
            borders: [BorderRecord.None, BorderRecord.None with
            {
                Top = Edge(BorderStyle.Double, 0x123456),
                Left = Edge(BorderStyle.Double, 0x123456),
            }]);

        List<IrLineOp> ops = Paint(Of([PlainRow(1, Blank("A1", 1))]), styles, Slice(1, 1, 1, 1));

        ops.Where(static op => op.Y1 == op.Y2).Select(static op => (op.X1, op.Y1, op.X2, op.Y2)).ShouldBe(
        [
            (0.0, -BorderStroke.DoubleOffsetPt, ColumnPt, -BorderStroke.DoubleOffsetPt),
            (0.0, BorderStroke.DoubleOffsetPt, ColumnPt, BorderStroke.DoubleOffsetPt),
        ]);
        ops.Where(static op => op.X1 == op.X2).Select(static op => (op.X1, op.Y1, op.X2, op.Y2)).ShouldBe(
        [
            (-BorderStroke.DoubleOffsetPt, 0.0, -BorderStroke.DoubleOffsetPt, RowPt),
            (BorderStroke.DoubleOffsetPt, 0.0, BorderStroke.DoubleOffsetPt, RowPt),
        ]);
        ops.ShouldAllBe(op => op.WidthPt == BorderStroke.OnePixelPt && op.Dash == null);
    }

    [Fact]
    public void The_ops_come_out_horizontals_then_verticals_then_diagonals()
    {
        // §9.3's own listing: step 1 names the horizontal grid before the vertical one, step 4 puts
        // the diagonals "after edges". A golden encodes this order, so it is asserted rather than
        // inferred from the shape of the loops.
        StyleTable styles = Styles(
            [Xf(), Xf(borderId: 1)],
            borders: [BorderRecord.None, new BorderRecord(
                Edge(BorderStyle.Thin, 0x111111),
                Edge(BorderStyle.Thin, 0x222222),
                Edge(BorderStyle.Thin, 0x333333),
                Edge(BorderStyle.Thin, 0x444444),
                Edge(BorderStyle.Thin, 0x555555),
                DiagonalUp: true,
                DiagonalDown: true)]);

        List<IrLineOp> ops = Paint(Of([PlainRow(1, Blank("A1", 1))]), styles, Slice(1, 1, 1, 1));

        // Two horizontal edges, two vertical, then two diagonals.
        ops.Select(Kind).ShouldBe(["h", "h", "v", "v", "d", "d"]);
    }

    [Fact]
    public void Diagonals_cross_the_cell_rect_corners_with_up_before_down()
    {
        // §9.3 step 4: "as line ops across the cell rect corners", diagonalUp being bottom-left to
        // top-right and diagonalDown top-left to bottom-right (FS-01 §6.6's member docs).
        StyleTable styles = Styles(
            [Xf(), Xf(borderId: 1), Xf(borderId: 2), Xf(borderId: 3)],
            borders:
            [
                BorderRecord.None,
                Diagonal(up: true, down: false),
                Diagonal(up: false, down: true),
                Diagonal(up: true, down: true),
            ]);

        Paint(Of([PlainRow(1, Blank("A1", 1))]), styles, Slice(1, 1, 1, 1))
            .Select(static op => (op.X1, op.Y1, op.X2, op.Y2))
            .ShouldBe([(0.0, RowPt, ColumnPt, 0.0)]);

        Paint(Of([PlainRow(1, Blank("A1", 2))]), styles, Slice(1, 1, 1, 1))
            .Select(static op => (op.X1, op.Y1, op.X2, op.Y2))
            .ShouldBe([(0.0, 0.0, ColumnPt, RowPt)]);

        Paint(Of([PlainRow(1, Blank("A1", 3))]), styles, Slice(1, 1, 1, 1))
            .Select(static op => (op.X1, op.Y1, op.X2, op.Y2))
            .ShouldBe([(0.0, RowPt, ColumnPt, 0.0), (0.0, 0.0, ColumnPt, RowPt)]);
    }

    [Fact]
    public void A_double_diagonal_draws_its_pair_of_lines_offset_in_y()
    {
        // FS-03 OPEN-31's implemented reading. §9.2 gives `double` the offsets ±0.75 pt and states
        // no axis for a segment that is along neither — §9.3 step 4's diagonal. Implemented on y,
        // so the pair stays parallel to the diagonal and straddles it. Pinned here because it is an
        // inference on ground the section leaves open: the rig's answer moves this assertion and the
        // FS row together, and until then nothing may move it quietly.
        StyleTable styles = Styles(
            [Xf(), Xf(borderId: 1)],
            borders:
            [
                BorderRecord.None,
                BorderRecord.None with
                {
                    Diagonal = Edge(BorderStyle.Double, 0x654321),
                    DiagonalDown = true,
                },
            ]);

        IReadOnlyList<IrLineOp> ops = Paint(Of([PlainRow(1, Blank("A1", 1))]), styles, Slice(1, 1, 1, 1));

        // The negative offset first, as BorderStroke.Offsets lists them, and both lines carry
        // `double`'s per-line 0.75 pt width rather than its 3 px weight class.
        ops.Select(static op => (op.X1, op.Y1, op.X2, op.Y2)).ShouldBe(
            [
                (0.0, -0.75, ColumnPt, RowPt - 0.75),
                (0.0, 0.75, ColumnPt, RowPt + 0.75),
            ]);
        ops.Select(static op => op.WidthPt).ShouldBe([0.75, 0.75]);
    }

    [Fact]
    public void A_diagonal_of_style_none_draws_nothing_however_the_flags_are_set()
    {
        // FS-01 §6.6's own note: "diagonalUp="1" beside a diagonal of style none states which
        // diagonal WOULD be drawn and draws neither". §9.1's rank 0 says the same from this side.
        StyleTable styles = Styles(
            [Xf(), Xf(borderId: 1)],
            borders: [BorderRecord.None, BorderRecord.None with { DiagonalUp = true, DiagonalDown = true }]);

        Paint(Of([PlainRow(1, Blank("A1", 1))]), styles, Slice(1, 1, 1, 1)).ShouldBeEmpty();
    }

    [Fact]
    public void A_merged_ranges_perimeter_takes_the_anchors_record_and_its_interior_declares_nothing()
    {
        // FS-03 §8.9, both halves, under OPEN-29's implemented reading: the anchor's four sides are
        // the union's four sides, and "interior edges have no borders". Every member carries a
        // record of its own, so a painter that read the members rather than the merge would draw
        // eight interior edges the section forbids.
        Sheet sheet = Of(
            [
                PlainRow(1, Blank("A1", 1), Blank("B1", 2)),
                PlainRow(2, Blank("A2", 2), Blank("B2", 2)),
            ],
            merges: [Range("A1", "B2")]);
        StyleTable styles = Styles(
            [Xf(), Xf(borderId: 1), Xf(borderId: 2)],
            borders:
            [
                BorderRecord.None,
                new BorderRecord(
                    Edge(BorderStyle.Thin, 0x0000AA),
                    Edge(BorderStyle.Thin, 0x00AA00),
                    Edge(BorderStyle.Thin, 0xAA0000),
                    Edge(BorderStyle.Thin, 0xAAAA00),
                    BorderEdge.None,
                    DiagonalUp: false,
                    DiagonalDown: false),
                BorderRecord.None with
                {
                    Left = Edge(BorderStyle.Thick, 0x111111),
                    Right = Edge(BorderStyle.Thick, 0x222222),
                    Top = Edge(BorderStyle.Thick, 0x333333),
                    Bottom = Edge(BorderStyle.Thick, 0x444444),
                },
            ]);

        List<IrLineOp> ops = Paint(sheet, styles, Slice(1, 2, 1, 2));

        // Four perimeter edges in the anchor's colours, each spanning the whole union side, and no
        // interior edge at all — which is what makes the op count four rather than twelve.
        ops.Select(static op => (op.X1, op.Y1, op.X2, op.Y2, op.Rgba)).ShouldBe(
        [
            (0.0, 0.0, 2 * ColumnPt, 0.0, Rgba.FromRgb(0xAA0000u).Value),
            (0.0, 2 * RowPt, 2 * ColumnPt, 2 * RowPt, Rgba.FromRgb(0xAAAA00u).Value),
            (0.0, 0.0, 0.0, 2 * RowPt, Rgba.FromRgb(0x0000AAu).Value),
            (2 * ColumnPt, 0.0, 2 * ColumnPt, 2 * RowPt, Rgba.FromRgb(0x00AA00u).Value),
        ]);
    }

    [Fact]
    public void A_cell_outside_a_merge_still_competes_for_the_ranges_perimeter_edge()
    {
        // The merge maps the range's sides onto its members; it does not exempt the perimeter from
        // §9.1. The neighbour to the right declares a higher rank than the anchor's right edge, so
        // the neighbour wins — which is the difference between a mapping and an override.
        Sheet sheet = Of([PlainRow(1, Blank("A1", 1), Blank("B1", 1), Blank("C1", 2))], merges: [Range("A1", "B1")]);
        StyleTable styles = Styles(
            [Xf(), Xf(borderId: 1), Xf(borderId: 2)],
            borders:
            [
                BorderRecord.None,
                BorderRecord.None with { Right = Edge(BorderStyle.Thin, 0x0000AA) },
                BorderRecord.None with { Left = Edge(BorderStyle.Thick, 0xAA0000) },
            ]);

        List<IrLineOp> ops = Paint(sheet, styles, Slice(1, 1, 1, 3));

        ops.ShouldHaveSingleItem();
        ops[0].X1.ShouldBe(2 * ColumnPt);
        ops[0].Rgba.ShouldBe(Rgba.FromRgb(0xAA0000u).Value, "thick outranks thin whichever side declares it");
    }

    [Fact]
    public void A_merge_just_outside_a_page_is_still_mapped_so_both_pages_agree_on_their_shared_edge()
    {
        // §9.3 step 5 makes the two pages sharing a strip boundary draw the same stroke, and step
        // 2's gather is what makes that possible — but the gather has to see §8.9's merge mapping
        // too. Here the merge lies wholly on page 1 and only its last column is gathered by page 2,
        // whose own cells are not in it: a page that mapped only the merges overlapping its slice
        // would read the member cell's own record instead of the anchor's and draw a different
        // stroke at the same x.
        Sheet sheet = Of(
            [PlainRow(1, Blank("A1", 1), Blank("B1", 2), Blank("C1", 0))],
            merges: [Range("A1", "B1")]);
        StyleTable styles = Styles(
            [Xf(), Xf(borderId: 1), Xf(borderId: 2)],
            borders:
            [
                BorderRecord.None,

                // The anchor, whose right side is the union's right side (OPEN-29's reading).
                BorderRecord.None with { Right = Edge(BorderStyle.Thick, 0xAA0000) },

                // The non-anchor member, declaring a different rank in a different colour — what a
                // gather that skipped the mapping would find instead.
                BorderRecord.None with { Right = Edge(BorderStyle.Thin, 0x0000AA) },
            ]);

        var layer = new BorderLayer(sheet, styles, NoCellFacets.Instance);
        SheetGrid grid = Grid(1, 3);

        List<IrLineOp> first = [.. layer.Page(grid, Slice(1, 1, 1, 2), 0.0, 0.0).Cast<IrLineOp>()];
        List<IrLineOp> second = [.. layer.Page(grid, Slice(1, 1, 3, 3), 0.0, 0.0).Cast<IrLineOp>()];

        // Page 1 draws the union's right side at its own right edge; page 2 draws the same stroke at
        // its left edge, which is the body origin. The two interior edges of the merge draw nothing
        // on either page, which is what makes each count one.
        first.ShouldHaveSingleItem();
        second.ShouldHaveSingleItem();
        first[0].X1.ShouldBe(2 * ColumnPt, tolerance: 1e-9);
        second[0].X1.ShouldBe(0.0);
        second[0].Rgba.ShouldBe(first[0].Rgba, "the anchor's right side, on both pages");
        second[0].Rgba.ShouldBe(Rgba.FromRgb(0xAA0000u).Value);
        second[0].WidthPt.ShouldBe(first[0].WidthPt);
        second[0].WidthPt.ShouldBe(BorderStroke.ThreePixelsPt);
    }

    [Fact]
    public void A_hidden_row_collapses_its_two_horizontal_edges_onto_one_y_and_still_wins_the_conflict()
    {
        // §3.1 resolves a hidden row to 0 pt, so its top and its bottom land at the same y — two
        // DIFFERENT shared edges that coincide, each drawn once, which is the consequence
        // BorderLayer's remarks call deliberate. And §9.1 has no clause excusing a hidden neighbour
        // from the ranking, so the hidden row's thick top still beats the visible row's thin bottom.
        Sheet sheet = Of([PlainRow(1, Blank("A1", 1)), PlainRow(2, Blank("A2", 2))]);
        StyleTable styles = Styles(
            [Xf(), Xf(borderId: 1), Xf(borderId: 2)],
            borders:
            [
                BorderRecord.None,
                BorderRecord.None with
                {
                    Top = Edge(BorderStyle.Thin, 0x0000AA),
                    Bottom = Edge(BorderStyle.Thin, 0x00AA00),
                },
                BorderRecord.None with
                {
                    Top = Edge(BorderStyle.Thick, 0xAA0000),
                    Bottom = Edge(BorderStyle.Thick, 0xAAAA00),
                },
            ]);

        List<IrLineOp> ops = Paint(
            sheet,
            styles,
            Slice(1, 2, 1, 1),
            grid: Grid(2, 1, hiddenRows: new HashSet<int> { 2 }));

        // Row 1's top at y = 0; the edge row 1 and row 2 share, at y = 20, won by row 2's thick top;
        // and row 2's own bottom, also at y = 20 because the row has no height, won by itself.
        ops.Select(static op => (op.Y1, op.Rgba, op.WidthPt)).ShouldBe(
        [
            (0.0, Rgba.FromRgb(0x0000AAu).Value, BorderStroke.OnePixelPt),
            (RowPt, Rgba.FromRgb(0xAA0000u).Value, BorderStroke.ThreePixelsPt),
            (RowPt, Rgba.FromRgb(0xAAAA00u).Value, BorderStroke.ThreePixelsPt),
        ]);

        // The hidden row's VERTICAL edges are the ones with no length, and those are dropped: every
        // op above is horizontal.
        ops.ShouldAllBe(op => op.Y1 == op.Y2);
    }

    [Fact]
    public void A_hidden_column_leaves_its_horizontal_edges_unemitted()
    {
        // The transpose: a zero-width column's top and bottom have no length. Its vertical edges do,
        // and both of them are drawn — they are two different shared edges that happen to coincide.
        Sheet sheet = Of([PlainRow(1, Blank("A1", 1))]);
        StyleTable styles = Styles(
            [Xf(), Xf(borderId: 1)],
            borders: [BorderRecord.None, new BorderRecord(
                Edge(BorderStyle.Thin, 0x0000AA),
                Edge(BorderStyle.Thin, 0x00AA00),
                Edge(BorderStyle.Thin, 0xAA0000),
                Edge(BorderStyle.Thin, 0xAAAA00),
                BorderEdge.None,
                DiagonalUp: true,
                DiagonalDown: true)]);

        List<IrLineOp> ops = Paint(sheet, styles, Slice(1, 1, 1, 1), grid: Grid(1, 1, hiddenColumns: new HashSet<int> { 1 }));

        // No horizontal edge, no diagonal (the rect has no width), and the two vertical edges at the
        // same x — the left one first, which is boundary order.
        ops.Select(static op => (op.X1, op.Rgba)).ShouldBe(
        [
            (0.0, Rgba.FromRgb(0x0000AAu).Value),
            (0.0, Rgba.FromRgb(0x00AA00u).Value),
        ]);
    }

    [Fact]
    public void A_zero_extent_edge_records_nothing_because_it_draws_nothing()
    {
        // The other half of the hidden-entry rule. BorderLayer drops a zero-length segment at
        // emission, and its report is gated on the edge's OWN entry — the column's width for a
        // horizontal edge — so a stroke that produced no ink earns no occurrence. It matters most
        // for the approximated one: FS-09 §4 makes a single `approximated` occurrence exit 1, so
        // recording §9.2's deviation for a border nobody can see would fail a conversion over ink
        // that was never laid down.
        Sheet sheet = Of([PlainRow(1, Blank("A1", 1))]);
        StyleTable styles = Styles(
            [Xf(), Xf(borderId: 1)],
            borders:
            [
                BorderRecord.None,
                BorderRecord.None with
                {
                    Top = Edge(BorderStyle.SlantDashDot, 0xAA0000),
                    Bottom = Edge(BorderStyle.Thin, 0x00AA00),
                },
            ]);

        var layer = new BorderLayer(sheet, styles, NoCellFacets.Instance);
        var report = new ReportBuilder(LayoutWarnings.Messages);

        // The one column is hidden, so both of the cell's horizontal edges have zero length.
        layer.Page(
            Grid(1, 1, hiddenColumns: new HashSet<int> { 1 }),
            Slice(1, 1, 1, 1),
            0.0,
            0.0).ShouldBeEmpty();
        layer.Report(report);

        // Neither status: no `approximated` for the slanted top and no `rendered` for the thin
        // bottom, because the sheet drew neither.
        LayoutReport.Seal(report).Features.ShouldBeEmpty();
    }

    [Fact]
    public void The_gather_reaches_the_row_above_and_the_column_left_of_the_slice()
    {
        // §9.3 step 2's "≤2 adjacent cells" is about the sheet's outer boundary and not about the
        // page's, and step 5 needs it to be: two pages that gathered only their own cells would
        // compute two different winners for the shared edge between them. Here the cells outside the
        // slice outrank the cells inside it, so a gather stopping at the slice draws the wrong colour.
        Sheet sheet = Of(
        [
            PlainRow(1, Blank("A1", 2), Blank("B1", 2)),
            PlainRow(2, Blank("A2", 2), Blank("B2", 1)),
        ]);
        StyleTable styles = Styles(
            [Xf(), Xf(borderId: 1), Xf(borderId: 2)],
            borders:
            [
                BorderRecord.None,
                BorderRecord.None with
                {
                    Top = Edge(BorderStyle.Thin, 0x0000AA),
                    Left = Edge(BorderStyle.Thin, 0x00AA00),
                },
                BorderRecord.None with
                {
                    Bottom = Edge(BorderStyle.Thick, 0xAA0000),
                    Right = Edge(BorderStyle.Thick, 0xAAAA00),
                },
            ]);

        // The slice is B2 alone; A2 is to its left and B1 above it, both outside the page.
        List<IrLineOp> ops = Paint(sheet, styles, Slice(2, 2, 2, 2, originX: 0.0, originY: 0.0), grid: Grid(2, 2));

        ops.Select(static op => (op.Rgba, op.WidthPt)).ShouldBe(
        [
            (Rgba.FromRgb(0xAA0000u).Value, BorderStroke.ThreePixelsPt),
            (Rgba.FromRgb(0xAAAA00u).Value, BorderStroke.ThreePixelsPt),
        ]);
    }

    [Fact]
    public void A_band_boundary_edge_is_drawn_on_both_of_the_pages_that_share_it()
    {
        // §9.3 step 5: "an edge on a strip boundary is drawn on both adjacent pages (each page shows
        // the full boundary of its cells)". The row direction, because the fixture pins the column
        // one. Both pages have to agree about the stroke, which is only possible because the gather
        // crosses the boundary.
        Sheet sheet = Of([PlainRow(1, Blank("A1", 1)), PlainRow(2, Blank("A2", 2))]);
        StyleTable styles = Styles(
            [Xf(), Xf(borderId: 1), Xf(borderId: 2)],
            borders:
            [
                BorderRecord.None,
                BorderRecord.None with { Bottom = Edge(BorderStyle.Thin, 0xAA0000) },
                BorderRecord.None with { Top = Edge(BorderStyle.Thick, 0x0000AA) },
            ]);

        var layer = new BorderLayer(sheet, styles, NoCellFacets.Instance);
        SheetGrid grid = Grid(2, 1);

        List<IrLineOp> first = [.. layer.Page(grid, Slice(1, 1, 1, 1), 0.0, 0.0).Cast<IrLineOp>()];
        List<IrLineOp> second = [.. layer.Page(grid, Slice(2, 2, 1, 1), 0.0, 0.0).Cast<IrLineOp>()];

        // Page 1 draws it at its bottom, page 2 at its top, and the stroke is the same: row 2's
        // thick top outranks row 1's thin bottom on both.
        first.ShouldHaveSingleItem();
        second.ShouldHaveSingleItem();
        first[0].Rgba.ShouldBe(Rgba.FromRgb(0x0000AAu).Value);
        second[0].Rgba.ShouldBe(first[0].Rgba);
        first[0].WidthPt.ShouldBe(second[0].WidthPt);
        first[0].Y1.ShouldBe(RowPt, tolerance: 1e-9);
        second[0].Y1.ShouldBe(0.0);
    }

    [Fact]
    public void The_body_slice_starts_after_the_title_band_on_a_page_that_repeats_it()
    {
        // §6.5's block is the repeated titles plus the body slice, so the body's own origin is the
        // block origin plus the titles' extent at final scale. A painter that ignored the band would
        // draw every edge of a page 2 on top of the titles.
        Sheet sheet = Of([PlainRow(3, Blank("A3", 1))]);
        StyleTable styles = Styles(
            [Xf(), Xf(borderId: 1)],
            borders: [BorderRecord.None, BorderRecord.None with { Top = Edge(BorderStyle.Thin, 0xAA0000) }]);

        var layer = new BorderLayer(sheet, styles, NoCellFacets.Instance);
        SheetGrid grid = Grid(3, 1);

        List<IrLineOp> repeated =
        [
            .. layer
                .Page(grid, Slice(3, 3, 1, 1, titleRows: true, originY: 100.0), titleWidthPt: 0.0, titleHeightPt: 2 * RowPt)
                .Cast<IrLineOp>(),
        ];

        repeated.ShouldHaveSingleItem();
        repeated[0].Y1.ShouldBe(100.0 + (2 * RowPt));
    }

    [Fact]
    public void Every_coordinate_is_multiplied_by_the_pages_scale()
    {
        // §5.3's closing paragraph makes the placement the one place scale is applied, and §9.3's
        // coordinates are sheet space until then. A layer that scaled the extents but not the origin
        // — or neither — puts the whole grid somewhere else on the page.
        Sheet sheet = Of([PlainRow(1, Blank("A1", 1), Blank("B1", 1))]);
        StyleTable styles = Styles(
            [Xf(), Xf(borderId: 1)],
            borders: [BorderRecord.None, BorderRecord.None with { Right = Edge(BorderStyle.Thin, 0xAA0000) }]);

        List<IrLineOp> ops = Paint(
            sheet,
            styles,
            Slice(1, 1, 1, 2, scale: 0.5, originX: 7.0, originY: 9.0),
            grid: Grid(1, 2));

        // The boundary after column A, and the one after column B where the right cell declares
        // nothing to the right of it.
        ops.Select(static op => (op.X1, op.Y1, op.Y2)).ShouldBe(
        [
            (7.0 + (ColumnPt * 0.5), 9.0, 9.0 + (RowPt * 0.5)),
            (7.0 + (2 * ColumnPt * 0.5), 9.0, 9.0 + (RowPt * 0.5)),
        ]);
    }

    [Fact]
    public void A_conditional_border_claim_replaces_the_cells_own_edge_before_the_conflict()
    {
        // §9.1 resolves an edge "after FS-01 style resolution, FS-04 CF borders, and merge perimeter
        // mapping". The seam ships with the fixed point wired (NoCellFacets), so the control arm is
        // the base record and the test arm is a claim, which wins over the neighbour's own edge.
        Sheet sheet = Of([PlainRow(1, Blank("A1", 1), Blank("B1", 2))]);
        StyleTable styles = Styles(
            [Xf(), Xf(borderId: 1), Xf(borderId: 2)],
            borders:
            [
                BorderRecord.None,
                BorderRecord.None with { Right = Edge(BorderStyle.Thin, 0x0000AA) },
                BorderRecord.None with { Left = Edge(BorderStyle.Medium, 0xAA0000) },
            ]);

        Paint(sheet, styles, Slice(1, 1, 1, 2), grid: Grid(1, 2))
            .Single()
            .Rgba.ShouldBe(Rgba.FromRgb(0xAA0000u).Value, "medium outranks thin");

        var facets = new ClaimsBorderRight(Ref("A1"), Edge(BorderStyle.Thick, 0x00AA00));
        Paint(sheet, styles, Slice(1, 1, 1, 2), grid: Grid(1, 2), facets: facets)
            .Single()
            .Rgba.ShouldBe(Rgba.FromRgb(0x00AA00u).Value, "the claimed edge stands");
    }

    [Theory]
    [InlineData(BorderStyle.Hair, BorderStyle.Double)]
    [InlineData(BorderStyle.Dotted, BorderStyle.Medium)]
    [InlineData(BorderStyle.Medium, BorderStyle.Hair)]
    public void A_rules_edge_is_drawn_over_the_neighbours_own_whatever_their_ranks(BorderStyle ruled, BorderStyle own)
    {
        // Excel's page for sheet RuleEdge of tools/oracle-probe/fs04-cf-paint-author.py.
        Sheet sheet = Of([PlainRow(1, Blank("A1", 0), Blank("B1", 1))]);
        StyleTable styles = Styles(
            [Xf(), Xf(borderId: 1)],
            borders: [BorderRecord.None, BorderRecord.None with { Left = Edge(own, 0xAA0000) }]);
        var facets = new ClaimsBorderRight(Ref("A1"), Edge(ruled, 0x00AA00));

        List<IrLineOp> ops = Paint(sheet, styles, Slice(1, 1, 1, 2), grid: Grid(1, 2), facets: facets);
        ops.ShouldNotBeEmpty();
        ops.ShouldAllBe(static op => op.Rgba == Rgba.FromRgb(0x00AA00u).Value);
    }

    [Fact]
    public void A_rules_edge_without_a_style_leaves_the_neighbours_own()
    {
        Sheet sheet = Of([PlainRow(1, Blank("A1", 0), Blank("B1", 1))]);
        StyleTable styles = Styles(
            [Xf(), Xf(borderId: 1)],
            borders: [BorderRecord.None, BorderRecord.None with { Left = Edge(BorderStyle.Thin, 0xAA0000) }]);

        Paint(sheet, styles, Slice(1, 1, 1, 2), grid: Grid(1, 2), facets: new ClaimsBorderRight(Ref("A1"), BorderEdge.None))
            .Single()
            .Rgba.ShouldBe(Rgba.FromRgb(0xAA0000u).Value);
    }

    [Fact]
    public void A_column_style_borders_its_cells_with_no_cell_element_present_at_all()
    {
        // FS-01 §6.2's third rung, and the case a pass over stated cells alone would miss entirely:
        // selecting a column in Excel and adding a border writes cols/col/@style and no `c` elements.
        Sheet sheet = Of(rows: [], columns: [StyledColumns(1, 2, 1)]);
        StyleTable styles = Styles(
            [Xf(), Xf(borderId: 1)],
            borders: [BorderRecord.None, BorderRecord.None with { Top = Edge(BorderStyle.Thin, 0xAA0000) }]);

        // Two edges, and the second is the point: the span covers row 2 as well, which the sheet
        // states no `row` element for at all, so the edge below row 1 is that row's top.
        Paint(sheet, styles, Slice(1, 1, 1, 2), grid: Grid(1, 2))
            .Select(static op => (op.X1, op.X2, op.Y1))
            .ShouldBe([(0.0, 2 * ColumnPt, 0.0), (0.0, 2 * ColumnPt, RowPt)]);
    }

    [Fact]
    public void Two_cols_spans_covering_one_column_resolve_to_the_first_in_document_order()
    {
        // §6.2's third rung is spelled twice — once in StyleTable.StyleIndexFor and once in
        // SheetBorders, which has to reach a cell no `c` element states. The schema does not stop a
        // producer writing two spans over one column, and "first match wins" is what StyleIndexFor
        // resolves the overlap to, so the border pass has to answer the same way: a second spelling
        // that took the last span would border a fully-styled column differently from every other
        // consumer of the same file.
        Sheet sheet = Of(rows: [PlainRow(1)], columns: [StyledColumns(1, 3, 1), StyledColumns(2, 4, 2)]);
        StyleTable styles = Styles(
            [Xf(), Xf(borderId: 1), Xf(borderId: 2)],
            borders:
            [
                BorderRecord.None,
                BorderRecord.None with { Left = Edge(BorderStyle.Thick, 0xAA0000) },
                BorderRecord.None with { Left = Edge(BorderStyle.Thick, 0x0000AA) },
            ]);

        // Column 2 is covered by both spans; so is column 3, which the page gathers for its right
        // boundary. Both edges are the FIRST span's, which is the red one.
        Paint(sheet, styles, Slice(1, 1, 2, 2), grid: Grid(1, 3))
            .Select(static op => (op.X1, op.Rgba))
            .ShouldBe(
            [
                (0.0, Rgba.FromRgb(0xAA0000u).Value),
                (ColumnPt, Rgba.FromRgb(0xAA0000u).Value),
            ]);
    }

    [Fact]
    public void A_rows_customFormat_style_borders_the_cells_it_states_nothing_for()
    {
        // §6.2's second rung, and its condition: the row's @s applies only with @customFormat, so
        // the same style on a row without the flag borders nothing.
        StyleTable styles = Styles(
            [Xf(), Xf(borderId: 1)],
            borders: [BorderRecord.None, BorderRecord.None with { Top = Edge(BorderStyle.Thin, 0xAA0000) }]);

        Paint(Of([StyledRow(1, 1)]), styles, Slice(1, 1, 1, 2), grid: Grid(1, 2))
            .Select(static op => (op.X1, op.X2))
            .ShouldBe([(0.0, 2 * ColumnPt)]);

        Paint(Of([PlainRow(1)]), styles, Slice(1, 1, 1, 2), grid: Grid(1, 2)).ShouldBeEmpty();
    }

    [Fact]
    public void A_sheet_that_declares_no_border_emits_nothing_and_records_nothing()
    {
        var layer = new BorderLayer(Of([PlainRow(1, Blank("A1", 0))]), StyleTable.Synthetic, NoCellFacets.Instance);
        var report = new ReportBuilder(LayoutWarnings.Messages);

        layer.Page(Grid(1, 1), Slice(1, 1, 1, 1), 0.0, 0.0).ShouldBeEmpty();
        layer.Report(report);

        LayoutReport.Seal(report).Features.ShouldBeEmpty();
    }

    [Fact]
    public void A_sheet_whose_only_border_is_slanted_reports_the_approximation_and_no_rendered()
    {
        // §9.2's deviation rides the feature status (FS-09 §4: an approximated occurrence alone is
        // exit 1), and the sheet drew nothing faithfully — so claiming `rendered` beside it would
        // say the sheet has a border §9.2 reproduces, which it has not.
        Sheet sheet = Of([PlainRow(1, Blank("A1", 1))]);
        StyleTable styles = Styles(
            [Xf(), Xf(borderId: 1)],
            borders: [BorderRecord.None, BorderRecord.None with { Top = Edge(BorderStyle.SlantDashDot, 0xAA0000) }]);

        var layer = new BorderLayer(sheet, styles, NoCellFacets.Instance);
        var report = new ReportBuilder(LayoutWarnings.Messages);

        List<IrLineOp> ops = [.. layer.Page(Grid(1, 1), Slice(1, 1, 1, 1), 0.0, 0.0).Cast<IrLineOp>()];
        layer.Report(report);

        ops.ShouldHaveSingleItem();
        ops[0].Dash.ShouldBe(BorderStroke.Dash(BorderStyle.DashDot)!);
        ops[0].WidthPt.ShouldBe(BorderStroke.TwoPixelsPt);

        CompatibilityReport built = LayoutReport.Seal(report);
        built.Warnings.ShouldBeEmpty("§9 defines no W3xxx row");

        // Member by member rather than record by record: FS-08 §6's own caveat applies to every
        // record with a collection member, and FeatureEntry.Locations compares by reference.
        FeatureEntry entry = built.Features.ShouldHaveSingleItem();
        entry.Id.ShouldBe(Features.F_LAY_Borders);
        entry.Status.ShouldBe(FeatureStatus.Approximated);
        entry.Count.ShouldBe(1);
        entry.Locations.ShouldBe([ReportLocation.ForCell("Sheet1", "A1")]);
        entry.LocationsTruncated.ShouldBeFalse();
        entry.Detail.ShouldBe(BorderLayer.SlantDashDotDetail);
    }

    [Fact]
    public void A_slanted_edge_on_a_page_boundary_is_recorded_once_however_many_pages_draw_it()
    {
        // The reason the record is per sheet and not per page: the same shared edge is drawn twice
        // (§9.3 step 5) and is one deviation. A per-page report would count it twice and name the
        // same cell twice in the location list.
        Sheet sheet = Of([PlainRow(1, Blank("A1", 1)), PlainRow(2, Blank("A2", 0))]);
        StyleTable styles = Styles(
            [Xf(), Xf(borderId: 1)],
            borders: [BorderRecord.None, BorderRecord.None with { Bottom = Edge(BorderStyle.SlantDashDot, 0xAA0000) }]);

        var layer = new BorderLayer(sheet, styles, NoCellFacets.Instance);
        var report = new ReportBuilder(LayoutWarnings.Messages);
        SheetGrid grid = Grid(2, 1);

        layer.Page(grid, Slice(1, 1, 1, 1), 0.0, 0.0).ShouldHaveSingleItem();
        layer.Page(grid, Slice(2, 2, 1, 1), 0.0, 0.0).ShouldHaveSingleItem();
        layer.Report(report);

        FeatureEntry entry = LayoutReport.Seal(report).Features.ShouldHaveSingleItem();
        entry.Status.ShouldBe(FeatureStatus.Approximated);
        entry.Count.ShouldBe(1);
        entry.Locations.ShouldBe([ReportLocation.ForCell("Sheet1", "A1")]);
    }

    [Fact]
    public void The_twenty_locations_kept_are_the_first_twenty_in_workbook_order_and_not_in_page_order()
    {
        // FS-09 §6 keeps twenty locations per aggregate and keeps the twenty recorded FIRST
        // (ReportBuilder.Record), so WHICH twenty a sheet publishes is decided by the order the
        // border pass hands them over — and the page walk's order is not the workbook's. Here the
        // sheet is two column strips, so the pass records every slanted cell of columns A–C before
        // it reaches any cell of column D; ordering by (row, column) before recording is what makes
        // the kept set a function of the workbook rather than of how it happened to paginate.
        const int rows = 6;
        const int columns = 4;

        Sheet sheet = Of(
        [
            .. Enumerable.Range(1, rows).Select(row => PlainRow(
                row,
                [.. Enumerable.Range(1, columns).Select(column => new Cell(
                    new CellRef(row, column),
                    CellValue.Blank.Instance,
                    1,
                    Formula: null))])),
        ]);
        StyleTable styles = Styles(
            [Xf(), Xf(borderId: 1)],
            borders: [BorderRecord.None, BorderRecord.None with { Left = Edge(BorderStyle.SlantDashDot, 0xAA0000) }]);

        var layer = new BorderLayer(sheet, styles, NoCellFacets.Instance);
        var report = new ReportBuilder(LayoutWarnings.Messages);
        SheetGrid grid = Grid(rows, columns);

        layer.Page(grid, Slice(1, rows, 1, 2), 0.0, 0.0).ShouldNotBeEmpty();
        layer.Page(grid, Slice(1, rows, 3, columns), 0.0, 0.0).ShouldNotBeEmpty();
        layer.Report(report);

        FeatureEntry entry = LayoutReport.Seal(report).Features.ShouldHaveSingleItem();
        entry.Status.ShouldBe(FeatureStatus.Approximated);
        entry.Count.ShouldBe(rows * columns, "every cell's left side is drawn as slantDashDot");
        entry.LocationsTruncated.ShouldBeTrue();

        // The first twenty cells of the sheet read row by row — A1..D5 — and not the first twenty
        // the two pages happened to produce, which would reach A6..C6 before ever seeing D1.
        entry.Locations.ShouldBe(
            Enumerable.Range(1, rows)
                .SelectMany(row => Enumerable.Range(1, columns).Select(column => new CellRef(row, column)))
                .Take(ReportBuilder.MaxLocations)
                .Select(static cell => ReportLocation.ForCell("Sheet1", cell.ToA1()))
                .Order(ReportLocationComparer.Instance));
    }

    [Fact]
    public void The_layer_refuses_the_arguments_it_cannot_paint_from()
    {
        var layer = new BorderLayer(Of(), StyleTable.Synthetic, NoCellFacets.Instance);
        SheetGrid grid = Grid(1, 1);

        Should.Throw<ArgumentNullException>(() => new BorderLayer(null!, StyleTable.Synthetic, NoCellFacets.Instance));
        Should.Throw<ArgumentNullException>(() => new BorderLayer(Of(), null!, NoCellFacets.Instance));
        Should.Throw<ArgumentNullException>(() => new BorderLayer(Of(), StyleTable.Synthetic, null!));
        Should.Throw<ArgumentNullException>(() => layer.Page(null!, Slice(1, 1, 1, 1), 0.0, 0.0));
        Should.Throw<ArgumentNullException>(() => layer.Page(grid, null!, 0.0, 0.0));
        Should.Throw<ArgumentNullException>(() => layer.Report(null!));
        Should.Throw<ArgumentOutOfRangeException>(() => layer.Page(grid, Slice(1, 1, 1, 1), -1.0, 0.0));
        Should.Throw<ArgumentOutOfRangeException>(() => layer.Page(grid, Slice(1, 1, 1, 1), 0.0, double.NaN));

        // A grid that does not cover the slice is a caller error and not something to paint around.
        Should.Throw<ArgumentOutOfRangeException>(() => layer.Page(grid, Slice(1, 1, 1, 4), 0.0, 0.0));
        Should.Throw<ArgumentOutOfRangeException>(() => layer.Page(grid, Slice(1, 4, 1, 1), 0.0, 0.0));
    }

    /// <summary>An <see cref="ICellFacets"/> that claims one cell's right edge — the seam's test arm.</summary>
    private sealed class ClaimsBorderRight(CellRef cell, BorderEdge edge) : ICellFacets
    {
        public CfResolvedFacets For(Sheet sheet, CellRef at)
        {
            ArgumentNullException.ThrowIfNull(sheet);
            if (at != cell)
            {
                return CfResolvedFacets.None;
            }

            CfRule rule = new(
                Priority: 1,
                CfRuleType.NotContainsBlanks,
                StopIfTrue: false,
                DxfId: 0,
                Ranges: [],
                Operator: null,
                Text: null,
                TimePeriod: null,
                Rank: null,
                Percent: false,
                Bottom: false,
                AboveAverage: false,
                EqualAverage: false,
                StdDev: null,
                Operands: [],
                ColorScale: null,
                DataBar: null,
                IconSet: null,
                TwinId: null);

            DxfRecord dxf = DxfRecord.None with { Border = DxfBorder.None with { Right = edge } };
            return new CfResolvedFacets(
                [rule],
                [new CfFacetClaim(CfFacet.BorderRight, rule, dxf)],
                DataBar: null,
                Icon: null,
                SuppressTextOps: false);
        }
    }

    private static BorderEdge Edge(BorderStyle style, uint rgb) => new(style, Rgba.FromRgb(rgb));

    private static BorderRecord Diagonal(bool up, bool down) => BorderRecord.None with
    {
        Diagonal = Edge(BorderStyle.Thin, 0x654321),
        DiagonalUp = up,
        DiagonalDown = down,
    };

    /// <summary>Which grid a line op came from: horizontal edge, vertical edge, or diagonal.</summary>
    private static string Kind(IrLineOp op) => (op.X1 == op.X2, op.Y1 == op.Y2) switch
    {
        (false, true) => "h",
        (true, false) => "v",
        _ => "d",
    };

    /// <summary>A grid of uniform rows and columns, with the hidden ones at zero extent.</summary>
    private static SheetGrid Grid(
        int rows,
        int columns,
        HashSet<int>? hiddenRows = null,
        HashSet<int>? hiddenColumns = null) => new(
        [
            .. Enumerable.Range(1, columns).Select(index => new ColMetric(
                index,
                hiddenColumns?.Contains(index) == true ? 0.0 : ColumnPt,
                hiddenColumns?.Contains(index) == true)),
        ],
        [
            .. Enumerable.Range(1, rows).Select(index => new RowMetric(
                index,
                hiddenRows?.Contains(index) == true ? 0.0 : RowPt,
                hiddenRows?.Contains(index) == true,
                AutoGrown: false)),
        ],
        ColumnPt,
        RowPt,
        MdwPx: 7);

    /// <summary>A page over one rectangle of the grid.</summary>
    private static PagePlacement Slice(
        int r1,
        int r2,
        int c1,
        int c2,
        double scale = 1.0,
        double originX = 0.0,
        double originY = 0.0,
        bool titleRows = false,
        bool titleCols = false) => new(
        new PageSlice(AreaIndex: 0, RowBand: 0, ColStrip: 0, r1, r2, c1, c2, titleRows, titleCols),
        scale,
        BlockWidthPt: 0.0,
        BlockHeightPt: 0.0,
        originX,
        originY);

    /// <summary>One page of one sheet's border layer, as line ops.</summary>
    private static List<IrLineOp> Paint(
        Sheet sheet,
        StyleTable styles,
        PagePlacement page,
        SheetGrid? grid = null,
        ICellFacets? facets = null) =>
    [
        .. new BorderLayer(sheet, styles, facets ?? NoCellFacets.Instance)
            .Page(
                grid ?? Grid(page.Slice.R2, page.Slice.C2),
                page,
                titleWidthPt: 0.0,
                titleHeightPt: 0.0)
            .Cast<IrLineOp>(),
    ];

    /// <summary>A sheet whose every cell declares a different stroke on every side.</summary>
    private static Sheet Grid(int rows, int columns, bool distinct)
    {
        distinct.ShouldBeTrue();
        return Of(
        [
            .. Enumerable.Range(1, rows).Select(row => PlainRow(
                row,
                [.. Enumerable.Range(1, columns).Select(column => new Cell(
                    new CellRef(row, column),
                    CellValue.Blank.Instance,
                    ((row - 1) * columns) + column,
                    Formula: null))])),
        ]);
    }

    /// <summary>The style table <see cref="Grid(int, int, bool)"/> is declared against.</summary>
    private static StyleTable DistinctStyles(int rows, int columns)
    {
        List<BorderRecord> borders = [BorderRecord.None];
        List<CellFormat> formats = [Xf()];

        for (int row = 1; row <= rows; row++)
        {
            for (int column = 1; column <= columns; column++)
            {
                uint seed = (uint)(((row * 16) + column) * 0x010101);

                borders.Add(new BorderRecord(
                    Edge(BorderStyle.Thin, seed + 1),
                    Edge(BorderStyle.Thin, seed + 2),
                    Edge(BorderStyle.Thin, seed + 3),
                    Edge(BorderStyle.Thin, seed + 4),
                    BorderEdge.None,
                    DiagonalUp: false,
                    DiagonalDown: false));
                formats.Add(Xf(borderId: borders.Count - 1));
            }
        }

        return Styles(formats, borders: borders);
    }
}
