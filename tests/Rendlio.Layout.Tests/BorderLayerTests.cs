using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §8.9's and §9.3's rules, one by one, over sheets small enough that every line can be named.
/// </summary>
/// <remarks>
/// What Excel does in each of these cases was read off its own PDF of
/// <c>tools/oracle-probe/fs03-borders.py</c>; a test that repeats one of its sheets names it. The widths and
/// the dashes of the styles are <see cref="BorderStrokeTests"/>', the ranks <see cref="BorderPrecedenceTests"/>'.
/// </remarks>
public sealed class BorderLayerTests
{
    /// <summary>Every column of every rig, in points. Not 1 pt, so a coordinate cannot be an index.</summary>
    private const double ColumnPt = 10.0;

    /// <summary>Every row of every rig, in points.</summary>
    private const double RowPt = 20.0;

    private const uint Red = 0xAA0000;
    private const uint Green = 0x00AA00;
    private const uint Blue = 0x0000AA;

    [Fact]
    public void The_two_edge_grids_have_the_dimensions_section_9_3_step_1_states()
    {
        // Every position of both grids draws a stroke nothing else shares, so the op count is the grid size.
        List<IrLineOp> ops = Paint(DistinctGrid(3, 2), DistinctStyles(3, 2), Slice(1, 3, 1, 2));

        ops.Count(static op => op.Y1 == op.Y2).ShouldBe((3 + 1) * 2);
        ops.Count(static op => op.X1 == op.X2).ShouldBe(3 * (2 + 1));
        ops.Count.ShouldBe(((3 + 1) * 2) + (3 * (2 + 1)));
    }

    [Theory]
    [InlineData(Red, Blue)]
    [InlineData(Blue, Red)]
    public void Two_equal_lines_on_one_edge_are_drawn_once_in_the_darker_colour(uint near, uint far)
    {
        // Sheet Ties: which of the two cells states it makes no difference. Blue is the darker one here.
        StyleTable styles = Borders(
            BorderRecord.None with { Bottom = Edge(BorderStyle.Thin, near) },
            BorderRecord.None with { Top = Edge(BorderStyle.Thin, far) },
            BorderRecord.None with { Right = Edge(BorderStyle.Thin, near) },
            BorderRecord.None with { Left = Edge(BorderStyle.Thin, far) });

        List<IrLineOp> across = Paint(Of([Cells(1, 1), Cells(2, 2)]), styles, Slice(1, 2, 1, 1));
        Lines(across).ShouldBe([(0.0, RowPt, ColumnPt, RowPt)]);
        across[0].Rgba.ShouldBe(Colour(Blue));

        List<IrLineOp> down = Paint(Of([Cells(1, 3, 4)]), styles, Slice(1, 1, 1, 2));
        Lines(down).ShouldBe([(ColumnPt, 0.0, ColumnPt, RowPt)]);
        down[0].Rgba.ShouldBe(Colour(Blue));
    }

    [Fact]
    public void Collinear_edges_sharing_a_stroke_become_one_op_and_a_change_of_colour_splits_them()
    {
        StyleTable styles = Borders(
            BorderRecord.None with { Top = Edge(BorderStyle.Thin, Red) },
            BorderRecord.None with { Top = Edge(BorderStyle.Thin, Blue) });

        IrLineOp one = Paint(Of([PlainRow(1, Blank("A1", 1), Blank("B1", 1), Blank("C1", 1))]), styles, Slice(1, 1, 1, 3))
            .ShouldHaveSingleItem();
        (one.X1, one.X2).ShouldBe((0.0, 3 * ColumnPt));

        Paint(Of([PlainRow(1, Blank("A1", 1), Blank("B1", 2), Blank("C1", 1))]), styles, Slice(1, 1, 1, 3))
            .Select(static op => (op.X1, op.X2, op.Rgba))
            .ShouldBe(
            [
                (0.0, ColumnPt, Colour(Red)),
                (ColumnPt, 2 * ColumnPt, Colour(Blue)),
                (2 * ColumnPt, 3 * ColumnPt, Colour(Red)),
            ]);
    }

    [Fact]
    public void The_corners_of_a_box_are_closed()
    {
        // Sheet Boxes: a line goes on past the corner by half the width of the one it meets there. A line
        // that meets none ends with its cell.
        const double half = 1.92 / 2.0;
        Lines(Paint(Of([PlainRow(1, Blank("A1", 1))]), Borders(Four(BorderStyle.Medium, Red)), Slice(1, 1, 1, 1))).ShouldBe(
        [
            (-half, 0.0, ColumnPt + half, 0.0),
            (-half, RowPt, ColumnPt + half, RowPt),
            (0.0, -half, 0.0, RowPt + half),
            (ColumnPt, -half, ColumnPt, RowPt + half),
        ]);
    }

    [Fact]
    public void A_double_box_is_two_boxes_one_inside_the_other()
    {
        // Sheet Boxes. The two lines are 0.96 pt to each side of the edge and 0.96 pt wide, so the outer box
        // reaches 1.44 pt past the corner and the inner one begins 0.48 pt before it.
        List<IrLineOp> ops = Paint(Of([PlainRow(1, Blank("A1", 1))]), Borders(Four(BorderStyle.Double, Red)), Slice(1, 1, 1, 1));

        ops.ShouldAllBe(static op => op.WidthPt == 0.96 && op.Dash == null);
        Lines(ops).ShouldBe(
        [
            (-1.44, -0.96, ColumnPt + 1.44, -0.96),
            (0.48, 0.96, ColumnPt - 0.48, 0.96),
            (0.48, RowPt - 0.96, ColumnPt - 0.48, RowPt - 0.96),
            (-1.44, RowPt + 0.96, ColumnPt + 1.44, RowPt + 0.96),
            (-0.96, -1.44, -0.96, RowPt + 1.44),
            (0.96, 0.48, 0.96, RowPt - 0.48),
            (ColumnPt - 0.96, 0.48, ColumnPt - 0.96, RowPt - 0.48),
            (ColumnPt + 0.96, -1.44, ColumnPt + 0.96, RowPt + 1.44),
        ]);
    }

    [Fact]
    public void A_double_line_opens_where_another_double_one_leaves_it()
    {
        // Sheet Corners, "Tee": the line on the far side goes on, the one on the near side leaves the gap open.
        StyleTable styles = Borders(
            BorderRecord.None with { Top = Edge(BorderStyle.Double, Red), Right = Edge(BorderStyle.Double, Red) },
            BorderRecord.None with { Top = Edge(BorderStyle.Double, Red) });

        List<IrLineOp> top =
        [
            .. Paint(Of([PlainRow(1, Blank("A1", 1), Blank("B1", 2))]), styles, Slice(1, 1, 1, 2))
                .Where(static op => op.Y1 == op.Y2),
        ];

        Lines(top.Where(static op => op.Y1 > 0.0)).ShouldBe(
            [(0.0, 0.96, ColumnPt - 0.48, 0.96), (ColumnPt + 0.48, 0.96, 2 * ColumnPt, 0.96)]);
        Lines(top.Where(static op => op.Y1 < 0.0)).ShouldBe(
            [(0.0, -0.96, ColumnPt + 1.44, -0.96), (ColumnPt - 1.44, -0.96, 2 * ColumnPt, -0.96)]);
    }

    [Fact]
    public void The_sides_of_a_total_go_on_to_the_far_line_of_its_double_bottom()
    {
        // Sheet Corners, "Total": the sides close the corner by themselves, so the two lines of the bottom are
        // as long as the cell.
        BorderEdge thin = Edge(BorderStyle.Thin, Red);
        BorderRecord total = BorderRecord.None with { Left = thin, Right = thin, Bottom = Edge(BorderStyle.Double, Red) };

        Lines(Paint(Of([Cells(1, 1)]), Borders(total), Slice(1, 1, 1, 1))).ShouldBe(
        [
            (0.0, RowPt - 0.96, ColumnPt, RowPt - 0.96),
            (0.0, RowPt + 0.96, ColumnPt, RowPt + 0.96),
            (0.0, 0.0, 0.0, RowPt + 1.44),
            (ColumnPt, 0.0, ColumnPt, RowPt + 1.44),
        ]);
    }

    [Theory]
    [InlineData(BorderStyle.Medium, 0.0)]
    [InlineData(BorderStyle.Double, 0.96)]
    public void A_line_that_ends_at_one_which_goes_on_ends_on_it_and_on_the_nearer_one_of_a_double_line(
        BorderStyle through, double end)
    {
        // Sheet Corners, "Frame" and "DoubleFrame": the lines inside a frame, once from its top and once from its side.
        BorderEdge bar = Edge(through, Red);
        BorderEdge stem = Edge(BorderStyle.Medium, Blue);

        Lines(Paint(
                Of([Cells(1, 1, 2)]),
                Borders(BorderRecord.None with { Top = bar, Right = stem }, BorderRecord.None with { Top = bar }),
                Slice(1, 1, 1, 2))
            .Where(static op => op.Rgba == Colour(Blue))).ShouldBe([(ColumnPt, end, ColumnPt, RowPt)]);

        Lines(Paint(
                Of([Cells(1, 1), Cells(2, 2)]),
                Borders(BorderRecord.None with { Left = bar, Bottom = stem }, BorderRecord.None with { Left = bar }),
                Slice(1, 2, 1, 1))
            .Where(static op => op.Rgba == Colour(Blue))).ShouldBe([(end, RowPt, ColumnPt, RowPt)]);
    }

    [Fact]
    public void The_ops_come_out_horizontals_then_verticals_then_diagonals()
    {
        StyleTable styles = Borders(
            Four(BorderStyle.Thin, Red) with { Diagonal = Edge(BorderStyle.Thin, Red), DiagonalUp = true, DiagonalDown = true });

        Paint(Of([PlainRow(1, Blank("A1", 1))]), styles, Slice(1, 1, 1, 1))
            .Select(static op => op.X1 == op.X2 ? "v" : op.Y1 == op.Y2 ? "h" : "d")
            .ShouldBe(["h", "h", "v", "v", "d", "d"]);
    }

    /// <summary>
    /// A line in the system's background is painted first and cuts into none that it meets. On a sheet in black and white
    /// (§5.5) it stays white, and every other one is black, a white one too.
    /// </summary>
    /// <param name="isBlack">Whether the sheet asks for it.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_line_in_the_systems_background_lies_under_all_others_and_stays_white(bool isBlack)
    {
        StyleTable styles = Borders(BorderRecord.None with
        {
            Left = Edge(BorderStyle.Thin, 0xFFFFFF),
            Right = new BorderEdge(BorderStyle.Thick, Rgba.White) { IsBackground = true },
            Top = Edge(BorderStyle.Thin, Red),
            Diagonal = new BorderEdge(BorderStyle.Medium, Rgba.White) { IsBackground = true },
            DiagonalUp = true,
        });

        PaintAll(Of([PlainRow(1, Blank("A1", 1))]), styles, Slice(1, 1, 1, 1), isBlack: isBlack).Cast<IrLineOp>()
            .Select(static op => (op.WidthPt, op.Rgba)).ShouldBe(
            [
                (2.88, Rgba.White.Value),
                (0.96, isBlack ? Rgba.Black.Value : Colour(Red)),
                (0.96, isBlack ? Rgba.Black.Value : Rgba.White.Value),
                (1.92, Rgba.White.Value),
            ]);
    }

    [Fact]
    public void Diagonals_cross_the_cell_rect_corners_with_up_before_down()
    {
        StyleTable styles = Borders(
            Diagonal(BorderStyle.Thin, up: true, down: false),
            Diagonal(BorderStyle.Thin, up: false, down: true),
            Diagonal(BorderStyle.Thin, up: true, down: true),
            Diagonal(BorderStyle.None, up: true, down: true));

        (double, double, double, double)[] Of1(int style) =>
            Lines(Paint(Of([PlainRow(1, Blank("A1", style))]), styles, Slice(1, 1, 1, 1)));

        Of1(1).ShouldBe([(0.0, RowPt, ColumnPt, 0.0)]);
        Of1(2).ShouldBe([(0.0, 0.0, ColumnPt, RowPt)]);
        Of1(3).ShouldBe([(0.0, RowPt, ColumnPt, 0.0), (0.0, 0.0, ColumnPt, RowPt)]);
        Of1(4).ShouldBeEmpty("the flags say which diagonal would be drawn, and the style draws neither");
    }

    [Fact]
    public void A_double_diagonal_is_a_thick_line_with_a_thin_white_one_on_it()
    {
        // Sheet Diagonal, on a cell wider than high and on one higher than wide.
        List<IrLineOp> ops = Paint(
            Of([PlainRow(1, Blank("A1", 1))]), Borders(Diagonal(BorderStyle.Double, up: false, down: true)), Slice(1, 1, 1, 1));

        ops.Select(static op => (op.WidthPt, op.Rgba)).ShouldBe([(2.88, Colour(0x654321)), (0.96, Rgba.White.Value)]);
        Lines(ops).Distinct().ShouldBe([(0.0, 0.0, ColumnPt, RowPt)]);
    }

    [Fact]
    public void Every_cell_on_the_edge_of_a_merged_range_gives_its_own_side()
    {
        // Sheet Merge, "All" and "Styles": nine cells, each with four sides of a colour of its own.
        List<BorderRecord> records = [];
        for (uint cell = 1; cell <= 9; cell++)
        {
            records.Add(Four(BorderStyle.Thin, cell * 0x101010));
        }

        List<IrLineOp> ops = Paint(
            Of([Cells(1, 1, 2, 3), Cells(2, 4, 5, 6), Cells(3, 7, 8, 9)], merges: [Range("A1", "C3")]),
            Borders([.. records]),
            Slice(1, 3, 1, 3));

        uint[] Sides(Func<IrLineOp, bool> side) => [.. ops.Where(side).Select(static op => op.Rgba >> 8)];
        Sides(static op => op.Y1 == 0.0 && op.Y2 == 0.0).ShouldBe([0x101010u, 0x202020u, 0x303030u]);
        Sides(static op => op.Y1 == 3 * RowPt && op.Y2 == op.Y1).ShouldBe([0x707070u, 0x808080u, 0x909090u]);
        Sides(static op => op.X1 == 0.0 && op.X2 == 0.0).ShouldBe([0x101010u, 0x404040u, 0x707070u]);
        Sides(static op => op.X1 == 3 * ColumnPt && op.X2 == op.X1).ShouldBe([0x303030u, 0x606060u, 0x909090u]);
        ops.Count.ShouldBe(12, "no edge inside the range is drawn");
    }

    [Theory]
    [InlineData("A1", "top left")]
    [InlineData("C3", "right bottom")]
    [InlineData("B2", "")]
    public void One_member_that_states_four_sides_gives_the_range_only_those_on_its_edge(string cell, string sides)
    {
        // Sheet Merge, "First", "Last" and "Middle". A box over B3:D4 written as Excel writes it is whole for
        // the same reason: each of its corners states its own two sides.
        Sheet sheet = Of(
            [.. Enumerable.Range(1, 3).Select(row => PlainRow(row, [.. new[] { Blank(cell, 1) }.Where(it => it.Ref.Row1 == row)]))],
            merges: [Range("A1", "C3")]);

        List<IrLineOp> ops = Paint(sheet, Borders(Four(BorderStyle.Thin, Red)), Slice(1, 3, 1, 3));

        string.Join(' ', ops.Select(static op => op.Y1 == op.Y2
                ? op.Y1 == 0.0 ? "top" : op.Y1 == 3 * RowPt ? "bottom" : "inside"
                : op.X1 == 0.0 ? "left" : op.X1 == 3 * ColumnPt ? "right" : "inside")
            .Order(StringComparer.Ordinal).Reverse()).ShouldBe(sides);
    }

    [Fact]
    public void A_cell_beside_a_merged_range_competes_for_the_edge_they_share()
    {
        // Sheet Merge, "Ring".
        IrLineOp line = Paint(
            Of([PlainRow(1, Blank("A1", 0), Blank("B1", 1), Blank("C1", 2))], merges: [Range("A1", "B1")]),
            Borders(BorderRecord.None with { Right = Edge(BorderStyle.Thin, Blue) }, BorderRecord.None with { Left = Edge(BorderStyle.Thick, Red) }),
            Slice(1, 1, 1, 3)).ShouldHaveSingleItem();

        line.X1.ShouldBe(2 * ColumnPt);
        line.Rgba.ShouldBe(Colour(Red), "thick outranks thin whichever side states it");
    }

    [Fact]
    public void A_side_whose_cells_are_hidden_is_missing_from_a_merged_range()
    {
        // Sheet Hidden: the row below does not take the place of a hidden first one.
        Sheet sheet = Of([Cells(1, 1, 1), Cells(2, 1, 1), Cells(3, 1, 1)], merges: [Range("A1", "B3")]);

        Lines(Paint(sheet, Borders(Four(BorderStyle.Thin, Red)), Slice(1, 3, 1, 2), Grid(3, 2, hiddenRows: [1]))).ShouldBe(
        [
            (-0.48, 2 * RowPt, (2 * ColumnPt) + 0.48, 2 * RowPt),
            (0.0, 0.0, 0.0, (2 * RowPt) + 0.48),
            (2 * ColumnPt, 0.0, 2 * ColumnPt, (2 * RowPt) + 0.48),
        ]);
    }

    [Fact]
    public void A_merged_range_whose_last_column_is_hidden_is_open_on_that_side()
    {
        // The column before does not take the place of a hidden last one.
        Sheet sheet = Of([Cells(1, 1, 1, 1)], merges: [Range("A1", "C1")]);

        Lines(Paint(sheet, Borders(Four(BorderStyle.Thin, Red)), Slice(1, 1, 1, 3), Grid(1, 3, hiddenColumns: [3]))).ShouldBe(
        [
            (-0.48, 0.0, 2 * ColumnPt, 0.0),
            (-0.48, RowPt, 2 * ColumnPt, RowPt),
            (0.0, -0.48, 0.0, RowPt + 0.48),
        ]);
    }

    [Fact]
    public void The_diagonal_of_a_merged_range_is_its_first_cells_from_corner_to_corner()
    {
        // Sheet Diagonal, "DiagonalAll", "DiagonalFirst" and "DiagonalLast".
        StyleTable styles = Borders(Diagonal(BorderStyle.Thin, up: false, down: true));
        CellRange merge = Range("A1", "B2");

        Lines(Paint(Of([Cells(1, 1, 1), Cells(2, 1, 1)], merges: [merge]), styles, Slice(1, 2, 1, 2)))
            .ShouldBe([(0.0, 0.0, 2 * ColumnPt, 2 * RowPt)]);
        Paint(Of([Cells(1, 0, 0), Cells(2, 0, 1)], merges: [merge]), styles, Slice(1, 2, 1, 2)).ShouldBeEmpty();
    }

    [Fact]
    public void A_merged_range_over_a_page_break_has_no_line_there_and_its_diagonal_is_cut_in_two()
    {
        // Sheet Break, "Across". The diagonal is laid out once and each page shows its own part of it.
        Sheet sheet = Of([Cells(1, 1, 1)], merges: [Range("A1", "B1")]);
        StyleTable styles = Borders(
            Four(BorderStyle.Thin, Red) with { Diagonal = Edge(BorderStyle.Thin, Blue), DiagonalDown = true });
        SheetGrid grid = Grid(1, 2);

        IReadOnlyList<IrOp> first = PaintAll(sheet, styles, Slice(1, 1, 1, 1), grid);
        IReadOnlyList<IrOp> second = PaintAll(sheet, styles, Slice(1, 1, 2, 2), grid);

        Lines(first.OfType<IrLineOp>()).ShouldBe(
        [
            (-0.48, 0.0, ColumnPt, 0.0),
            (-0.48, RowPt, ColumnPt, RowPt),
            (0.0, -0.48, 0.0, RowPt + 0.48),
            (0.0, 0.0, 2 * ColumnPt, RowPt),
        ]);
        Lines(second.OfType<IrLineOp>()).ShouldBe(
        [
            (0.0, 0.0, ColumnPt + 0.48, 0.0),
            (0.0, RowPt, ColumnPt + 0.48, RowPt),
            (ColumnPt, -0.48, ColumnPt, RowPt + 0.48),
            (-ColumnPt, 0.0, ColumnPt, RowPt),
        ]);

        foreach (IReadOnlyList<IrOp> page in (IReadOnlyList<IrOp>[])[first, second])
        {
            page.TakeLast(4).Select(static op => op.GetType())
                .ShouldBe([typeof(IrSaveOp), typeof(IrClipRectOp), typeof(IrLineOp), typeof(IrRestoreOp)]);
            page.OfType<IrClipRectOp>().Single().Rect.ShouldBe(new IrRect(0.0, 0.0, ColumnPt, RowPt));
        }
    }

    [Fact]
    public void The_part_of_a_diagonal_a_page_shows_follows_the_print_scale_and_the_pages_own_corner()
    {
        // A1:B2 is cut both ways, and this is the page of B2 alone at 50 %: the line begins one cell above and
        // to the left of the page's corner, and the page shows the half of it that lies on B2.
        IReadOnlyList<IrOp> ops = PaintAll(
            Of([Cells(1, 1)], merges: [Range("A1", "B2")]),
            Borders(Diagonal(BorderStyle.Thin, up: false, down: true)),
            Slice(2, 2, 2, 2, scale: 0.5, originX: 7.0, originY: 9.0),
            Grid(2, 2));

        ops.Select(static op => op.GetType())
            .ShouldBe([typeof(IrSaveOp), typeof(IrClipRectOp), typeof(IrLineOp), typeof(IrRestoreOp)]);
        ops.OfType<IrClipRectOp>().Single().Rect.ShouldBe(new IrRect(7.0, 9.0, ColumnPt / 2.0, RowPt / 2.0));
        Lines(ops.OfType<IrLineOp>()).ShouldBe(
            [(7.0 - (ColumnPt / 2.0), 9.0 - (RowPt / 2.0), 7.0 + (ColumnPt / 2.0), 9.0 + (RowPt / 2.0))]);
    }

    [Fact]
    public void The_cells_before_and_after_a_hidden_row_meet_and_the_hidden_one_states_nothing()
    {
        // Sheet Seams: thick lines on every side of the hidden cells, and none of them is printed.
        StyleTable styles = Borders(
            BorderRecord.None with { Bottom = Edge(BorderStyle.Thin, Red) },
            Four(BorderStyle.Thick, Green),
            BorderRecord.None with { Top = Edge(BorderStyle.Medium, Blue) });

        IrLineOp seam = Paint(
            Of([Cells(1, 1), Cells(2, 2), Cells(3, 3)]), styles, Slice(1, 3, 1, 1), Grid(3, 1, hiddenRows: [2])).ShouldHaveSingleItem();
        (seam.Y1, seam.WidthPt, seam.Rgba).ShouldBe((RowPt, 1.92, Colour(Blue)));

        Paint(Of([Cells(1, 0), Cells(2, 2), Cells(3, 0)]), styles, Slice(1, 3, 1, 1), Grid(3, 1, hiddenRows: [2])).ShouldBeEmpty();
        Paint(Of([Cells(1, 0, 2, 0)]), styles, Slice(1, 1, 1, 3), Grid(1, 3, hiddenColumns: [2])).ShouldBeEmpty();
    }

    [Fact]
    public void The_cells_before_and_after_a_hidden_column_meet_in_the_same_way()
    {
        StyleTable styles = Borders(
            BorderRecord.None with { Right = Edge(BorderStyle.Thin, Red) },
            Four(BorderStyle.Thick, Green),
            BorderRecord.None with { Left = Edge(BorderStyle.Medium, Blue) });

        IrLineOp seam = Paint(Of([Cells(1, 1, 2, 3)]), styles, Slice(1, 1, 1, 3), Grid(1, 3, hiddenColumns: [2]))
            .ShouldHaveSingleItem();
        (seam.X1, seam.WidthPt, seam.Rgba).ShouldBe((ColumnPt, 1.92, Colour(Blue)));
    }

    [Fact]
    public void A_page_whose_rows_or_columns_are_all_hidden_has_no_border()
    {
        Sheet sheet = Of([Cells(1, 1, 1), Cells(2, 1, 1)], merges: [Range("A1", "B1")]);
        StyleTable styles = Borders(
            Four(BorderStyle.Double, Red) with { Diagonal = Edge(BorderStyle.Thin, Blue), DiagonalUp = true });

        PaintAll(sheet, styles, Slice(1, 2, 1, 2), Grid(2, 2, hiddenRows: [1, 2])).ShouldBeEmpty();
        PaintAll(sheet, styles, Slice(1, 2, 1, 2), Grid(2, 2, hiddenColumns: [1, 2])).ShouldBeEmpty();
    }

    [Fact]
    public void An_edge_on_a_page_break_is_drawn_on_the_page_of_the_cell_that_states_it()
    {
        // Sheet Break, "Edge upper" and "Edge lower": row 1 states its bottom, row 3 its top, and row 2 nothing.
        Sheet sheet = Of([Cells(1, 1), Cells(2, 0), Cells(3, 2)]);
        StyleTable styles = Borders(
            BorderRecord.None with { Bottom = Edge(BorderStyle.Thin, Red) }, BorderRecord.None with { Top = Edge(BorderStyle.Thick, Blue) });
        SheetGrid grid = Grid(3, 1);

        Paint(sheet, styles, Slice(1, 1, 1, 1), grid).ShouldHaveSingleItem().Rgba.ShouldBe(Colour(Red));
        Paint(sheet, styles, Slice(2, 2, 1, 1), grid).ShouldBeEmpty();
        Paint(sheet, styles, Slice(3, 3, 1, 1), grid).ShouldHaveSingleItem().Rgba.ShouldBe(Colour(Blue));
    }

    [Fact]
    public void The_rows_a_page_repeats_keep_their_borders()
    {
        // Sheet Titles: row 1 is repeated above row 3. Its bottom line is there, and where row 3 states a
        // heavier top, that one.
        Sheet sheet = Of([Cells(1, 1, 1), Cells(2, 0, 0), Cells(3, 0, 2)]);
        StyleTable styles = Borders(
            BorderRecord.None with { Bottom = Edge(BorderStyle.Thin, Red) }, BorderRecord.None with { Top = Edge(BorderStyle.Medium, Blue) });

        List<IrLineOp> ops = Paint(
            sheet, styles, Slice(3, 3, 1, 2, originY: 100.0, titleRows: true), Grid(3, 2), titleRows: new PageBand(1, 1));

        ops.Select(static op => (op.X1, op.X2, op.Y1, op.Rgba)).ShouldBe(
        [
            (0.0, ColumnPt, 100.0 + RowPt, Colour(Red)),
            (ColumnPt, 2 * ColumnPt, 100.0 + RowPt, Colour(Blue)),
        ]);
    }

    [Fact]
    public void The_columns_a_page_repeats_keep_their_borders()
    {
        // The same sideways: column A is repeated to the left of column C.
        Sheet sheet = Of([Cells(1, 1, 0, 0), Cells(2, 1, 0, 2)]);
        StyleTable styles = Borders(
            BorderRecord.None with { Right = Edge(BorderStyle.Thin, Red) }, BorderRecord.None with { Left = Edge(BorderStyle.Medium, Blue) });

        List<IrLineOp> ops = Paint(
            sheet, styles, Slice(1, 2, 3, 3, originX: 100.0, titleColumns: true), Grid(2, 3), titleColumns: new PageBand(1, 1));

        ops.Select(static op => (op.X1, op.Y1, op.Y2, op.Rgba)).ShouldBe(
        [
            (100.0 + ColumnPt, 0.0, RowPt, Colour(Red)),
            (100.0 + ColumnPt, RowPt, 2 * RowPt, Colour(Blue)),
        ]);
    }

    [Fact]
    public void The_print_scale_makes_the_grid_and_the_lines_smaller()
    {
        List<IrLineOp> ops = Paint(
            Of([Cells(1, 1, 1)]),
            Borders(BorderRecord.None with { Right = Edge(BorderStyle.Medium, Red) }),
            Slice(1, 1, 1, 2, scale: 0.5, originX: 7.0, originY: 9.0));

        ops.Select(static op => (op.X1, op.Y1, op.Y2, op.WidthPt)).ShouldBe(
        [
            (7.0 + (ColumnPt * 0.5), 9.0, 9.0 + (RowPt * 0.5), 0.96),
            (7.0 + (2 * ColumnPt * 0.5), 9.0, 9.0 + (RowPt * 0.5), 0.96),
        ]);
    }

    [Fact]
    public void A_conditional_border_claim_replaces_the_cells_own_edge_before_the_conflict()
    {
        // §9.1 resolves an edge after FS-04's CF borders. The control arm is the base record, the test arm a
        // claim, which wins over the neighbour's own edge.
        Sheet sheet = Of([Cells(1, 1, 2)]);
        StyleTable styles = Borders(
            BorderRecord.None with { Right = Edge(BorderStyle.Thin, Blue) }, BorderRecord.None with { Left = Edge(BorderStyle.Medium, Red) });

        Paint(sheet, styles, Slice(1, 1, 1, 2)).Single().Rgba.ShouldBe(Colour(Red), "medium outranks thin");
        Paint(sheet, styles, Slice(1, 1, 1, 2), facets: new ClaimsBorderRight(Ref("A1"), Edge(BorderStyle.Thick, Green)))
            .Single()
            .Rgba.ShouldBe(Colour(Green), "the claimed edge stands");
    }

    [Theory]
    [InlineData(BorderStyle.Thin, BorderStyle.Double)]
    [InlineData(BorderStyle.Dotted, BorderStyle.Medium)]
    [InlineData(BorderStyle.Medium, BorderStyle.Hair)]
    public void A_rules_edge_is_drawn_over_the_neighbours_own_whatever_their_ranks(BorderStyle ruled, BorderStyle own)
    {
        // Excel's page for sheet RuleEdge of tools/oracle-probe/fs04-cf-paint-author.py.
        List<IrLineOp> ops = Paint(
            Of([Cells(1, 0, 1)]),
            Borders(BorderRecord.None with { Left = Edge(own, Red) }),
            Slice(1, 1, 1, 2),
            facets: new ClaimsBorderRight(Ref("A1"), Edge(ruled, Green)));

        ops.ShouldNotBeEmpty();
        ops.ShouldAllBe(static op => op.Rgba == Colour(Green));
    }

    [Fact]
    public void A_rules_edge_without_a_style_leaves_the_neighbours_own() =>
        Paint(
            Of([Cells(1, 0, 1)]),
            Borders(BorderRecord.None with { Left = Edge(BorderStyle.Thin, Red) }),
            Slice(1, 1, 1, 2),
            facets: new ClaimsBorderRight(Ref("A1"), BorderEdge.None))
        .Single()
        .Rgba.ShouldBe(Colour(Red));

    [Fact]
    public void A_rule_that_reaches_one_member_of_a_merged_range_gives_it_that_members_side()
    {
        // Sheets RuleOnMerge and RuleAndSides: B1 is not the first cell of the range, and its right side is
        // the rule's while the rest of the range keeps its own.
        List<IrLineOp> ops = Paint(
            Of([Cells(1, 1, 1)], merges: [Range("A1", "B1")]),
            Borders(Four(BorderStyle.Medium, Red)),
            Slice(1, 1, 1, 2),
            facets: new ClaimsBorderRight(Ref("B1"), Edge(BorderStyle.Thin, Green)));

        ops.Where(static op => op.Rgba == Colour(Green)).ShouldHaveSingleItem().X1.ShouldBe(2 * ColumnPt);
        ops.Count(static op => op.Rgba == Colour(Red)).ShouldBe(3);
    }

    [Fact]
    public void A_column_style_borders_its_cells_with_no_cell_element_present_at_all()
    {
        // FS-01 §6.2's third rung: selecting a column in Excel and adding a border writes cols/col/@style and
        // no `c` elements.
        Paint(
            Of(rows: [], columns: [StyledColumns(1, 2, 1)]),
            Borders(BorderRecord.None with { Top = Edge(BorderStyle.Thin, Red) }),
            Slice(1, 2, 1, 2))
            .Select(static op => (op.X1, op.X2, op.Y1))
            .ShouldBe([(0.0, 2 * ColumnPt, 0.0), (0.0, 2 * ColumnPt, RowPt)]);
    }

    [Fact]
    public void Two_cols_spans_covering_one_column_resolve_to_the_first_in_document_order()
    {
        // §6.2's third rung is spelled twice — once in StyleTable.StyleIndexFor and once in SheetBorders, which
        // has to reach a cell no `c` element states — and both have to answer an overlap the same way.
        Paint(
            Of(rows: [PlainRow(1)], columns: [StyledColumns(1, 3, 1), StyledColumns(2, 4, 2)]),
            Borders(BorderRecord.None with { Left = Edge(BorderStyle.Thick, Red) }, BorderRecord.None with { Left = Edge(BorderStyle.Thick, Blue) }),
            Slice(1, 1, 2, 3))
            .Select(static op => (op.X1, op.Rgba))
            .ShouldBe([(0.0, Colour(Red)), (ColumnPt, Colour(Red))]);
    }

    [Fact]
    public void A_rows_customFormat_style_borders_the_cells_it_states_nothing_for()
    {
        // §6.2's second rung, and its condition: the row's @s applies only with @customFormat.
        StyleTable styles = Borders(BorderRecord.None with { Top = Edge(BorderStyle.Thin, Red) });

        Lines(Paint(Of([StyledRow(1, 1)]), styles, Slice(1, 1, 1, 2))).ShouldBe([(0.0, 0.0, 2 * ColumnPt, 0.0)]);
        Paint(Of([PlainRow(1)]), styles, Slice(1, 1, 1, 2)).ShouldBeEmpty();
    }

    [Fact]
    public void A_sheet_that_drew_a_border_records_it_once_and_a_hidden_one_records_nothing()
    {
        // Two pages, one record. slantDashDot is drawn as Excel draws it, so it owes no deviation.
        Sheet sheet = Of([Cells(1, 1), Cells(2, 1)]);
        StyleTable styles = Borders(BorderRecord.None with { Top = Edge(BorderStyle.SlantDashDot, Red) });

        FeatureEntry entry = Report(sheet, styles, Grid(2, 1), Slice(1, 1, 1, 1), Slice(2, 2, 1, 1)).Features.ShouldHaveSingleItem();
        entry.Id.ShouldBe(Features.F_LAY_Borders);
        entry.Status.ShouldBe(FeatureStatus.Rendered);
        entry.Count.ShouldBe(1);
        entry.Locations.ShouldBe([ReportLocation.ForSheet("Sheet1")]);

        Report(sheet, styles, Grid(2, 1, hiddenColumns: [1]), Slice(1, 2, 1, 1)).Features.ShouldBeEmpty();
        Report(Of([Cells(1, 0)]), styles, Grid(1, 1), Slice(1, 1, 1, 1)).Features.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(45, "left", RowPt)]
    [InlineData(135, "left", -RowPt)]
    [InlineData(45, "right", RowPt)]
    [InlineData(45, "top", RowPt)]
    [InlineData(0, "left", 0.0)]
    [InlineData(90, "left", 0.0)]
    [InlineData(180, "top", 0.0)]
    [InlineData(CellAlignment.StackedRotation, "left", 0.0)]
    public void The_borders_of_a_text_at_a_slant_lean_with_it(int rotation, string side, double lean)
    {
        // At 45 degrees by the height of the row; one above stays level and goes over with the top of the sides.
        BorderEdge edge = Edge(BorderStyle.Thin, Red);
        StyleTable styles = Styles(
            [Xf(), Xf(borderId: 1) with { Alignment = CellAlignment.Default with { TextRotation = rotation } }],
            borders:
            [
                BorderRecord.None,
                side switch
                {
                    "left" => BorderRecord.None with { Left = edge },
                    "right" => BorderRecord.None with { Right = edge },
                    _ => BorderRecord.None with { Top = edge },
                },
            ]);
        (double, double, double, double) At(double leanPt) => side switch
        {
            "left" => (ColumnPt, RowPt, ColumnPt + leanPt, 0.0),
            "right" => (2 * ColumnPt, RowPt, (2 * ColumnPt) + leanPt, 0.0),
            _ => (ColumnPt + leanPt, 0.0, (2 * ColumnPt) + leanPt, 0.0),
        };

        Drawn(Of([PlainRow(1, TestSheets.Text("B1", "x", 1))])).ShouldBe(At(lean));
        Drawn(Of([PlainRow(1, Blank("B1", 1))])).ShouldBe(At(0.0), "a cell without a text");
        Drawn(Of([PlainRow(1, TestSheets.Text("B1", "x", 1))], [Range("B1", "B2")])).ShouldBe(At(0.0), "a merged range");

        // From its foot upwards, whichever way it is drawn.
        (double, double, double, double) Drawn(Sheet sheet)
        {
            IrLineOp line = PaintAll(sheet, styles, Slice(1, 1, 1, 4), Grid(2, 4)).OfType<IrLineOp>().ShouldHaveSingleItem();
            return line.Y1 > line.Y2 || (line.Y1 == line.Y2 && line.X1 <= line.X2)
                ? (line.X1, line.Y1, line.X2, line.Y2)
                : (line.X2, line.Y2, line.X1, line.Y1);
        }
    }

    [Theory]
    [InlineData("B3", "right", 0, 0, true)]
    [InlineData("B3", "left", 0, 0, false)]
    [InlineData("D3", "left", 0, 0, true)]
    [InlineData("C2", "bottom", 0, 0, true)]
    [InlineData("C2", "top", 0, 0, false)]
    [InlineData("C4", "top", 0, 0, true)]
    [InlineData("A3", "right", 0, 2, true)]
    [InlineData("E3", "left", 0, 4, true)]
    [InlineData("C1", "bottom", 2, 0, true)]
    [InlineData("C5", "top", 4, 0, true)]
    public void A_border_from_any_side_makes_a_cell_lean(string at, string side, int hiddenRow, int hiddenColumn, bool leans)
    {
        // The text at a slant stands in C3 and has no border of its own. A hidden row or column between the two counts for nothing.
        BorderEdge edge = Edge(BorderStyle.Thin, Red);
        StyleTable styles = Styles(
            [Xf(), Slanted(45), Xf(borderId: 1)],
            borders:
            [
                BorderRecord.None,
                side switch
                {
                    "left" => BorderRecord.None with { Left = edge },
                    "right" => BorderRecord.None with { Right = edge },
                    "top" => BorderRecord.None with { Top = edge },
                    _ => BorderRecord.None with { Bottom = edge },
                },
            ]);
        Cell[] cells = [TestSheets.Text("C3", "x", 1), Blank(at, 2)];
        Cell[] In(int row) => [.. cells.Where(cell => cell.Ref.Row1 == row).OrderBy(static cell => cell.Ref.Col1)];
        Sheet sheet = Of(
            [.. Enumerable.Range(1, 5).Select(row => row == hiddenRow ? HiddenRow(row, In(row)) : PlainRow(row, In(row)))],
            columns: hiddenColumn > 0 ? [HiddenColumns(hiddenColumn, hiddenColumn)] : null);

        new LeaningCells(sheet, styles, MergeIndex.Empty, new SheetBorders(sheet, styles, NoCellFacets.Instance))
            .At(3, 3).Leans.ShouldBe(leans);
    }

    [Fact]
    public void A_side_between_two_cells_that_lean_has_the_angle_of_the_right_one()
    {
        // 45 degrees beside 30, each with a border on its left.
        StyleTable styles = Styles(
            [Xf(), Slanted(45, borderId: 1), Slanted(30, borderId: 1)],
            borders: [BorderRecord.None, BorderRecord.None with { Left = Edge(BorderStyle.Thin, Red) }]);
        Sheet sheet = Of([PlainRow(1, TestSheets.Text("A1", "x", 1), TestSheets.Text("B1", "x", 2))]);
        var leaning = new LeaningCells(sheet, styles, MergeIndex.Empty, new SheetBorders(sheet, styles, NoCellFacets.Instance));

        leaning.At(1, 1).Shift(RowPt).ShouldBe(RowPt, tolerance: 1e-9);
        leaning.RightShift(1, leaning.At(1, 1), RowPt).ShouldBe(RowPt * Math.Sqrt(3.0), tolerance: 1e-9);
        leaning.RightShift(1, leaning.At(1, 2), RowPt).ShouldBe(RowPt * Math.Sqrt(3.0), tolerance: 1e-9);
    }

    /// <summary>§5.5 for a cell that leans: its sides and the border above it, which are drawn apart from all others.</summary>
    /// <param name="isBlack">Whether the sheet is printed in black and white.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_borders_of_a_cell_that_leans_are_black_on_a_sheet_in_black_and_white(bool isBlack)
    {
        StyleTable styles = LeaningAt(45, Four(BorderStyle.Thin, Red));
        Sheet sheet = Of([PlainRow(1, TestSheets.Text("A1", "x", 1))]);

        IrLineOp[] lines = [.. PaintAll(sheet, styles, Slice(1, 1, 1, 4), Grid(1, 4), isBlack: isBlack).OfType<IrLineOp>()];

        lines.Count(static line => line.X1 != line.X2 && line.Y1 != line.Y2).ShouldBe(2, "its two sides");
        lines.Count(static line => line.Y1 == line.Y2).ShouldBe(2, "above it and below");
        lines.Select(static line => line.Rgba).Distinct().ShouldHaveSingleItem().ShouldBe(isBlack ? Rgba.Black.Value : Colour(Red));
    }

    [Fact]
    public void A_line_that_leans_goes_under_a_merged_range_and_comes_out_behind_it()
    {
        // From the right of A at 30 degrees, 34.64 pt to the side; C1:C2 is merged.
        Sheet sheet = Of([PlainRow(1, TestSheets.Text("A1", "x", 1))], [Range("C1", "C2")]);
        IReadOnlyList<IrOp> ops = PaintAll(
            sheet, LeaningAt(30, BorderRecord.None with { Right = Edge(BorderStyle.Thin, Red) }), Slice(1, 2, 1, 8), Grid(2, 8));

        ops.OfType<IrClipRectOp>().Select(static clip => (clip.Rect.X, clip.Rect.X + clip.Rect.W))
            .ShouldBe([(0.0, 2 * ColumnPt), (3 * ColumnPt, 8 * ColumnPt)]);
        Lines(ops.OfType<IrLineOp>()).ShouldBe(
            Enumerable.Repeat((Math.Round(ColumnPt + (RowPt * Math.Sqrt(3.0)), 9), 0.0, ColumnPt, RowPt), 2));
    }

    [Fact]
    public void A_cell_beside_the_page_leans_into_it_and_not_over_the_repeated_columns()
    {
        // C1 stands before the page of D to F, and there the repeated column A. Its left side begins 10 pt before D and ends
        // 10 pt behind the beginning of D.
        StyleTable styles = LeaningAt(45, BorderRecord.None with { Left = Edge(BorderStyle.Thin, Red) });
        Sheet sheet = Of([PlainRow(1, TestSheets.Text("C1", "x", 1))]);

        Lines(PaintAll(sheet, styles, Slice(1, 1, 4, 6), Grid(1, 6)).OfType<IrLineOp>())
            .ShouldBe([(ColumnPt, 0.0, -ColumnPt, RowPt)]);

        IReadOnlyList<IrOp> repeated = PaintAll(
            sheet, styles, Slice(1, 1, 4, 6, titleColumns: true), Grid(1, 6), titleColumns: new PageBand(1, 1));
        Lines(repeated.OfType<IrLineOp>()).ShouldBe([(2 * ColumnPt, 0.0, 0.0, RowPt)]);
        IrRect clip = repeated.OfType<IrClipRectOp>().ShouldHaveSingleItem().Rect;
        (clip.X, clip.X + clip.W).ShouldBe((ColumnPt, 4 * ColumnPt));
    }

    [Fact]
    public void The_border_above_a_leaning_cell_of_the_next_page_stands_at_the_foot_of_this_one()
    {
        // Level, and moved to the side as far as the row it belongs to is high. The text at a slant in the last row of the
        // page brings the borders of the next one onto it.
        StyleTable styles = Styles(
            [Xf(), Slanted(45, borderId: 1), Slanted(45)],
            borders: [BorderRecord.None, BorderRecord.None with { Top = Edge(BorderStyle.Thin, Red) }]);
        Sheet sheet = Of([PlainRow(1, TestSheets.Text("D1", "x", 2)), PlainRow(2, TestSheets.Text("B2", "x", 1))]);

        Lines(PaintAll(sheet, styles, Slice(1, 1, 1, 6), Grid(2, 6)).OfType<IrLineOp>())
            .ShouldBe([(ColumnPt + RowPt, RowPt, (2 * ColumnPt) + RowPt, RowPt)]);
    }

    [Fact]
    public void A_border_on_the_first_page_alone_is_recorded_after_the_last_one()
    {
        Sheet sheet = Of([Cells(1, 1), Cells(2, 0)]);
        StyleTable styles = Borders(BorderRecord.None with { Top = Edge(BorderStyle.Thin, Red) });

        Report(sheet, styles, Grid(2, 1), Slice(1, 1, 1, 1), Slice(2, 2, 1, 1)).Features
            .ShouldHaveSingleItem().Id.ShouldBe(Features.F_LAY_Borders);
    }

    [Fact]
    public void The_layer_refuses_the_arguments_it_cannot_paint_from()
    {
        var layer = new BorderLayer(Of(), StyleTable.Synthetic, MergeIndex.Empty, NoCellFacets.Instance);
        PageFrame frame = PageFrames.Of(Of(), Grid(1, 1), Slice(1, 1, 1, 1));

        Should.Throw<ArgumentNullException>(() => new BorderLayer(null!, StyleTable.Synthetic, MergeIndex.Empty, NoCellFacets.Instance));
        Should.Throw<ArgumentNullException>(() => new BorderLayer(Of(), null!, MergeIndex.Empty, NoCellFacets.Instance));
        Should.Throw<ArgumentNullException>(() => new BorderLayer(Of(), StyleTable.Synthetic, null!, NoCellFacets.Instance));
        Should.Throw<ArgumentNullException>(() => new BorderLayer(Of(), StyleTable.Synthetic, MergeIndex.Empty, null!));
        Should.Throw<ArgumentNullException>(() => layer.Page(null!, frame, NoEdgeWinners.Instance));
        Should.Throw<ArgumentNullException>(() => layer.Page(Slice(1, 1, 1, 1), null!, NoEdgeWinners.Instance));
        Should.Throw<ArgumentNullException>(() => layer.Page(Slice(1, 1, 1, 1), frame, null!));
        Should.Throw<ArgumentNullException>(() => layer.Report(null!));
        Should.Throw<ArgumentOutOfRangeException>(() => CellBorders.None.Edge(CellSides.Left | CellSides.Right));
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

    private static CellFormat Slanted(int rotation, int borderId = 0) =>
        Xf(borderId: borderId) with { Alignment = CellAlignment.Default with { TextRotation = rotation } };

    /// <summary>A style table whose format 1 is a text at an angle with the borders given.</summary>
    private static StyleTable LeaningAt(int rotation, BorderRecord borders) =>
        Styles([Xf(), Slanted(rotation, borderId: 1)], borders: [BorderRecord.None, borders]);

    private static BorderEdge Edge(BorderStyle style, uint rgb) => new(style, Rgba.FromRgb(rgb));

    private static uint Colour(uint rgb) => Rgba.FromRgb(rgb).Value;

    private static BorderRecord Four(BorderStyle style, uint rgb) => BorderRecord.None with
    {
        Left = Edge(style, rgb),
        Right = Edge(style, rgb),
        Top = Edge(style, rgb),
        Bottom = Edge(style, rgb),
    };

    private static BorderRecord Diagonal(BorderStyle style, bool up, bool down) => BorderRecord.None with
    {
        Diagonal = Edge(style, 0x654321),
        DiagonalUp = up,
        DiagonalDown = down,
    };

    /// <summary>A style table whose format 1 has the first borders given, format 2 the second, and format 0 none.</summary>
    private static StyleTable Borders(params BorderRecord[] records) => Styles(
        [Xf(), .. records.Select(static (_, index) => Xf(borderId: index + 1))],
        borders: [BorderRecord.None, .. records]);

    /// <summary>One row of empty cells from column A on, each with the format of the number given.</summary>
    private static Row Cells(int row, params int[] formats) => PlainRow(
        row,
        [.. formats.Select((format, index) => new Cell(new CellRef(row, index + 1), CellValue.Blank.Instance, format, Formula: null))]);

    private static (double X1, double Y1, double X2, double Y2)[] Lines(IEnumerable<IrLineOp> ops) =>
    [
        .. ops.Select(static op => (Math.Round(op.X1, 9), Math.Round(op.Y1, 9), Math.Round(op.X2, 9), Math.Round(op.Y2, 9))),
    ];

    /// <summary>A grid of uniform rows and columns, with the hidden ones at zero extent.</summary>
    private static SheetGrid Grid(int rows, int columns, int[]? hiddenRows = null, int[]? hiddenColumns = null) => new(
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
        bool titleColumns = false) => new(
        new PageSlice(AreaIndex: 0, RowBand: 0, ColStrip: 0, r1, r2, c1, c2, titleRows, titleColumns),
        scale,
        BlockWidthPt: 0.0,
        BlockHeightPt: 0.0,
        originX,
        originY);

    private static IReadOnlyList<IrOp> PaintAll(
        Sheet sheet,
        StyleTable styles,
        PagePlacement page,
        SheetGrid? grid = null,
        ICellFacets? facets = null,
        PageBand? titleRows = null,
        PageBand? titleColumns = null,
        bool isBlack = false) =>
        new BorderLayer(sheet, styles, new MergeIndex(sheet.Merges), facets ?? NoCellFacets.Instance, isBlack).Page(
            page,
            PageFrames.Of(sheet, grid ?? Grid(page.Slice.R2, page.Slice.C2), page, titleRows, titleColumns),
            NoEdgeWinners.Instance);

    /// <summary>One page of one sheet's border layer that draws nothing but lines.</summary>
    private static List<IrLineOp> Paint(
        Sheet sheet,
        StyleTable styles,
        PagePlacement page,
        SheetGrid? grid = null,
        ICellFacets? facets = null,
        PageBand? titleRows = null,
        PageBand? titleColumns = null) =>
        [.. PaintAll(sheet, styles, page, grid, facets, titleRows, titleColumns).Cast<IrLineOp>()];

    /// <summary>What a sheet's layer records after the pages given.</summary>
    private static CompatibilityReport Report(Sheet sheet, StyleTable styles, SheetGrid grid, params PagePlacement[] pages)
    {
        var layer = new BorderLayer(sheet, styles, new MergeIndex(sheet.Merges), NoCellFacets.Instance);
        foreach (PagePlacement page in pages)
        {
            layer.Page(page, PageFrames.Of(sheet, grid, page), NoEdgeWinners.Instance);
        }

        var report = new ReportBuilder(LayoutWarnings.Messages);
        layer.Report(report);
        return LayoutReport.Seal(report);
    }

    /// <summary>A sheet whose every cell states a different stroke on every side.</summary>
    private static Sheet DistinctGrid(int rows, int columns) => Of(
    [
        .. Enumerable.Range(0, rows).Select(row => Cells(
            row + 1, [.. Enumerable.Range(1, columns).Select(column => (row * columns) + column)])),
    ]);

    /// <summary>The style table <see cref="DistinctGrid"/> is declared against.</summary>
    private static StyleTable DistinctStyles(int rows, int columns) => Borders(
    [
        .. Enumerable.Range(1, rows * columns).Select(static cell => BorderRecord.None with
        {
            Left = Edge(BorderStyle.Thin, (uint)(cell * 0x100000) + 1),
            Right = Edge(BorderStyle.Thin, (uint)(cell * 0x100000) + 2),
            Top = Edge(BorderStyle.Thin, (uint)(cell * 0x100000) + 3),
            Bottom = Edge(BorderStyle.Thin, (uint)(cell * 0x100000) + 4),
        }),
    ]);
}
