using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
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

    [Theory]
    [InlineData(1.0)]
    [InlineData(0.5)]
    public void A_pattern_is_its_dots_over_its_background_on_the_pages_own_grid(double scale)
    {
        // A1 and B1 hold one pattern, C1 the same one with its colours changed round. The picture is 0.96 pt wide and
        // begins at the corner of the page, whatever the scale and wherever the cell lies.
        StyleTable styles = Filled(
            new Fill.Pattern(PatternType.DarkUp, Red, Green),
            new Fill.Pattern(PatternType.DarkUp, Green, Red));
        Sheet sheet = Of([PlainRow(1, Blank("A1", 1), Blank("B1", 1), Blank("C1", 2))]);
        PagePlacement page = Page(1, 1, 1, 3, scale, originX: 7.0, originY: 9.0);

        List<IrFillRectOp> ops = Draw(sheet, styles, page, Frame(sheet, page));

        ops.Count.ShouldBe(2);
        ops[0].Rect.ShouldBe(Filled(7.0, 9.0, 20.0 * scale, 20.0 * scale));
        ops[0].Rgba.ShouldBe(Red.Value);
        ops[0].Tile.ShouldBe(new IrTile(0x3C_78_F0_E1_C3_87_0F_1E, Green.Value, 0.96, 0.0, 0.0));
        ops[1].Rgba.ShouldBe(Green.Value);
        ops[1].Tile.ShouldBe(new IrTile(0x3C_78_F0_E1_C3_87_0F_1E, Red.Value, 0.96, 0.0, 0.0));
    }

    [Fact]
    public void A_pattern_of_one_colour_is_that_colour()
    {
        Sheet sheet = Of([PlainRow(1, Blank("A1", 1))]);
        PagePlacement page = Page(1, 1, 1, 1);

        IrFillRectOp op = Draw(sheet, Filled(new Fill.Pattern(PatternType.DarkUp, Red, Red)), page, Frame(sheet, page))
            .ShouldHaveSingleItem();
        op.Rgba.ShouldBe(Red.Value);
        op.Tile.ShouldBeNull();
    }

    [Fact]
    public void A_gradient_runs_over_each_cell_anew_and_over_a_merged_range_once()
    {
        // A1 and B1 side by side: two gradients from black to white. A2:B2 merged: one, twice as wide.
        Sheet sheet = Of(
            [PlainRow(1, Blank("A1", 1), Blank("B1", 1)), PlainRow(2, Blank("A2", 1), Blank("B2", 1))],
            merges: [Range("A2", "B2")]);
        PagePlacement page = Page(1, 2, 1, 2);

        List<IrFillRectOp> ops = Draw(sheet, Filled(ToTheRight), page, Frame(sheet, page));

        List<IrFillRectOp> above = [.. ops.Where(static op => op.Rect.Y < RowPt)];
        Grey(above, 1.0).ShouldBeLessThan(40);
        Grey(above, 9.0).ShouldBeGreaterThan(215);
        Grey(above, 11.0).ShouldBeLessThan(40);
        Grey(above, 19.0).ShouldBeGreaterThan(215);

        List<IrFillRectOp> below = [.. ops.Where(static op => op.Rect.Y >= RowPt)];
        Grey(below, 1.0).ShouldBeLessThan(20);
        Grey(below, 10.0).ShouldBeInRange(120, 135);
        Grey(below, 19.0).ShouldBeGreaterThan(235);
        below.Max(static op => op.Rect.X + op.Rect.W).ShouldBe(20.0 + CellFillLayer.OverlapPt, 1e-9);
    }

    [Fact]
    public void A_page_that_shows_a_part_of_a_merged_range_shows_that_part_of_its_gradient()
    {
        // A1:D1 merged, two columns a page: the second page goes on where the first one ended.
        Sheet sheet = Of([PlainRow(1, Blank("A1", 1))], merges: [Range("A1", "D1")]);
        PagePlacement first = Page(1, 1, 1, 2);
        PagePlacement second = Page(1, 1, 3, 4);
        StyleTable styles = Filled(ToTheRight);

        List<IrFillRectOp> left = Draw(sheet, styles, first, Frame(sheet, first));
        List<IrFillRectOp> right = Draw(sheet, styles, second, Frame(sheet, second));

        Grey(left, 0.5).ShouldBeLessThan(10);
        Grey(left, 19.5).ShouldBeInRange(118, 128);
        Grey(right, 0.5).ShouldBeInRange(127, 137);
        Grey(right, 19.5).ShouldBeGreaterThan(245);
    }

    [Fact]
    public void Neighbours_share_a_gradient_only_along_its_lines_of_one_colour()
    {
        // Straight down, a row of cells is one area; straight to the right, a column of cells is.
        Sheet sheet = Of(
            [PlainRow(1, Blank("A1", 1), Blank("B1", 1)), PlainRow(2, Blank("A2", 1), Blank("B2", 1))]);
        PagePlacement page = Page(1, 2, 1, 2);
        PageFrame frame = Frame(sheet, page);

        List<IrFillRectOp> down = Draw(sheet, Filled(ToTheRight with { Degree = 270.0 }), page, frame);
        down.ShouldAllBe(static op => op.Rect.X == 0.0 && op.Rect.W == 20.0 + CellFillLayer.OverlapPt);
        down.Count(static op => op.Rect.Y >= RowPt).ShouldBe(down.Count / 2);

        List<IrFillRectOp> right = Draw(sheet, Filled(ToTheRight with { Degree = 180.0 }), page, frame);
        right.ShouldAllBe(static op => op.Rect.Y == 0.0 && op.Rect.H == 40.0 + CellFillLayer.OverlapPt);
        right.Count(static op => op.Rect.X >= ColumnPt).ShouldBe(right.Count / 2);
    }

    [Fact]
    public void A_page_with_too_many_gradients_draws_them_in_few_bands_and_the_sheet_says_so_once()
    {
        // 200 by 150 cells are 30,000 gradients, more than the bands of a page: each is one colour.
        Row[] rows = [.. Enumerable.Range(1, 150).Select(static row => new Row(row, null, false, false, StyleXf: 1, CustomFormat: true, 0, []))];
        Sheet sheet = Of(rows);
        PagePlacement page = Page(1, 150, 1, 200);
        PageFrame frame = Frame(sheet, page, gridRows: 150, gridColumns: 200);
        var layer = new CellFillLayer(sheet, Filled(ToTheRight with { Degree = 45.0 }), MergeIndex.Empty, new BandBudget(CellGradients.DocumentBands));

        layer.Page(page, frame).Count.ShouldBe(30_000);
        layer.Page(page, frame).Count.ShouldBe(30_000);

        CompatibilityReport report = Reported(layer);
        ReportWarning warning = report.Warnings.ShouldHaveSingleItem();
        warning.Code.ShouldBe(ParseWarnings.GradientFillApproximated);
        warning.Message.ShouldContain(sheet.Name);
        FeatureEntry entry = report.Features.ShouldHaveSingleItem();
        entry.Id.ShouldBe(Features.F_STY_FillsGradient);
        entry.Status.ShouldBe(FeatureStatus.Approximated);
        entry.Detail.ShouldBe(CellFillLayer.CoarseDetail);
    }

    [Fact]
    public void The_bands_are_shared_by_the_gradients_of_a_page_and_then_by_the_pages()
    {
        // Two cells, and the document has ten bands left: five for each, and none for the page after it, whose cells
        // are one colour each.
        Sheet sheet = Of([PlainRow(1, Blank("A1", 1), Blank("B1", 1))]);
        PagePlacement page = Page(1, 1, 1, 2);
        PageFrame frame = Frame(sheet, page);
        var bands = new BandBudget(10);
        var layer = new CellFillLayer(sheet, Filled(ToTheRight), MergeIndex.Empty, bands);

        layer.Page(page, frame).Count.ShouldBe(10);
        bands.Left.ShouldBe(0);
        layer.Page(page, frame).Count.ShouldBe(2);
        Reported(layer).Warnings.ShouldHaveSingleItem();

        // With enough of them nothing is said.
        var rich = new CellFillLayer(sheet, Filled(ToTheRight), MergeIndex.Empty, new BandBudget(1000));
        rich.Page(page, frame);
        CompatibilityReport report = Reported(rich);
        report.Warnings.ShouldBeEmpty();
        report.Features.ShouldBeEmpty();
    }

    [Fact]
    public void A_fill_that_leans_runs_a_little_further_under_the_one_that_leans_beside_it()
    {
        // A1 and B1 lean at 45 degrees with their borders; the joint between the two is never on whole pixels.
        StyleTable styles = Styles(
            [Xf(), Xf(borderId: 1, fillId: 1) with { Alignment = CellAlignment.Default with { TextRotation = 45 } }],
            fills: Painting,
            borders: [BorderRecord.None, BorderRecord.None with { Left = new BorderEdge(BorderStyle.Thin, Red) }]);
        Sheet sheet = Of([PlainRow(1, TestSheets.Text("A1", "x", 1), TestSheets.Text("B1", "x", 1))]);
        PagePlacement page = Page(1, 1, 1, 6);
        var leaning = new LeaningCells(sheet, styles, MergeIndex.Empty, new SheetBorders(sheet, styles, NoCellFacets.Instance));

        IReadOnlyList<IrOp> ops = new CellFillLayer(sheet, styles, MergeIndex.Empty, new BandBudget(0), leaning: leaning).Page(page, Frame(sheet, page));

        ops.OfType<IrFillPathOp>().Select(static op => Math.Round(op.Path[2].Args[0], 6)).ShouldBe([ColumnPt + 0.6, (2 * ColumnPt) + CellFillLayer.OverlapPt]);
    }

    [Fact]
    public void A_gradient_that_leans_runs_from_the_corner_furthest_left_to_the_one_furthest_right()
    {
        // B1 leans at 45 degrees in a row of 20 pt: its corners stand at 10 and 20 below, at 30 and 40 above.
        List<IrOp> ops = Leaning(PatternedOr(ToTheRight), TestSheets.Text("B1", "x", 1));

        Shown(ops, 11.0).ShouldBeLessThan(20);
        Shown(ops, 25.0).ShouldBeInRange(120, 135);
        Shown(ops, 39.0).ShouldBeGreaterThan(235);
    }

    [Fact]
    public void What_a_leaning_cell_leaves_free_shows_the_gradient_beside_it_anew()
    {
        // A1 is upright, B1 leans away from it: the gradient of A1 stands in A1 and once more in the rectangle of B1.
        List<IrOp> ops = Leaning(PatternedOr(ToTheRight), Blank("A1", 2), TestSheets.Text("B1", "x", 3));

        ops[^1].ShouldBeOfType<IrFillPathOp>().Rgba.ShouldBe(Green.Value);
        ops.RemoveAt(ops.Count - 1);
        Shown(ops, 1.0).ShouldBeLessThan(40);
        Shown(ops, 9.0).ShouldBeGreaterThan(215);
        Shown(ops, 11.0).ShouldBeLessThan(40);
        Shown(ops, 19.0).ShouldBeGreaterThan(215);
    }

    [Fact]
    public void The_dots_of_a_pattern_stay_where_they_are_in_a_cell_that_leans()
    {
        List<IrOp> ops = Leaning(
            PatternedOr(new Fill.Pattern(PatternType.DarkUp, Red, Green)), TestSheets.Text("A1", "x", 1));

        IrFillPathOp op = ops.ShouldHaveSingleItem().ShouldBeOfType<IrFillPathOp>();
        op.Rgba.ShouldBe(Red.Value);
        op.Tile.ShouldBe(new IrTile(0x3C_78_F0_E1_C3_87_0F_1E, Green.Value, 0.96, 0.0, 0.0));
    }

    /// <summary><c>cellXfs</c>: 1 leans with this fill, 2 is upright with it, 3 leans in green.</summary>
    private static StyleTable PatternedOr(Fill fill)
    {
        CellAlignment turned = CellAlignment.Default with { TextRotation = 45 };
        return Styles(
            [Xf(), Xf(borderId: 1, fillId: 1) with { Alignment = turned }, Xf(fillId: 1), Xf(borderId: 1, fillId: 2) with { Alignment = turned }],
            fills: [Fill.None, fill, new Fill.Pattern(PatternType.Solid, Green, Rgba.White)],
            borders: [BorderRecord.None, BorderRecord.None with { Left = new BorderEdge(BorderStyle.Thin, Red) }]);
    }

    /// <summary>The ops of a page with these cells in its one row.</summary>
    private static List<IrOp> Leaning(StyleTable styles, params Cell[] cells)
    {
        Sheet sheet = Of([PlainRow(1, cells)]);
        PagePlacement page = Page(1, 1, 1, 6);
        var leaning = new LeaningCells(sheet, styles, MergeIndex.Empty, new SheetBorders(sheet, styles, NoCellFacets.Instance));
        var layer = new CellFillLayer(sheet, styles, MergeIndex.Empty, new BandBudget(CellGradients.DocumentBands), leaning: leaning);
        return [.. layer.Page(page, Frame(sheet, page))];
    }

    /// <summary>The red channel at a place across the page: that of the last op that reaches over it.</summary>
    private static int Shown(List<IrOp> ops, double x) =>
        (int)(ops.Select(static op => op switch
        {
            IrFillRectOp rect => (From: rect.Rect.X, To: rect.Rect.X + rect.Rect.W, rect.Rgba),
            IrFillPathOp path => (
                From: path.Path.Where(static segment => segment.Cmd != 'Z').Min(static segment => segment.Args[0]),
                To: path.Path.Where(static segment => segment.Cmd != 'Z').Max(static segment => segment.Args[0]),
                path.Rgba),
            _ => throw new InvalidOperationException(op.Op),
        }).Last(op => op.From <= x && x < op.To).Rgba >> 24);

    [Fact]
    public void Arguments_are_guarded()
    {
        Sheet sheet = Of([PlainRow(1, Blank("A1", 1))]);
        StyleTable styles = Styled();
        var bands = new BandBudget(1);
        var layer = new CellFillLayer(sheet, styles, MergeIndex.Empty, bands);
        PagePlacement page = Page(1, 1, 1, 1);

        Should.Throw<ArgumentNullException>(() => new CellFillLayer(null!, styles, MergeIndex.Empty, bands));
        Should.Throw<ArgumentNullException>(() => new CellFillLayer(sheet, null!, MergeIndex.Empty, bands));
        Should.Throw<ArgumentNullException>(() => new CellFillLayer(sheet, styles, null!, bands));
        Should.Throw<ArgumentNullException>(() => new CellFillLayer(sheet, styles, MergeIndex.Empty, null!));
        Should.Throw<ArgumentNullException>(() => layer.Report(null!));
        Should.Throw<ArgumentNullException>(() => layer.Page(null!, Frame(sheet, page)));
        Should.Throw<ArgumentNullException>(() => layer.Page(page, null!));
    }

    /// <summary>A gradient from black on the left to white on the right.</summary>
    private static readonly Fill.Gradient ToTheRight = new(
        GradientType.Linear, 0, 0, 0, 0, 0, [new GradientStop(0.0, Rgba.Black), new GradientStop(1.0, Rgba.White)]);

    /// <summary><c>cellXfs</c>: 0 unfilled, then one for each fill.</summary>
    private static StyleTable Filled(params Fill[] fills) => Styles(
        [Xf(), .. Enumerable.Range(1, fills.Length).Select(static at => Xf(fillId: at))],
        fills: [Fill.None, .. fills]);

    /// <summary>The red channel at a place across the page: that of the last op painted over it.</summary>
    private static int Grey(List<IrFillRectOp> ops, double x) =>
        (int)(ops.Last(op => op.Rect.X <= x && x < op.Rect.X + op.Rect.W).Rgba >> 24);

    private static CompatibilityReport Reported(CellFillLayer layer)
    {
        var report = new ReportBuilder(CfRun.Messages);
        layer.Report(report);
        return CfRun.Seal(report);
    }

    /// <summary>One page's layer-3 ops, produced the way <see cref="LayoutEngine"/> produces them.</summary>
    private static List<IrFillRectOp> Draw(Sheet sheet, StyleTable styles, PagePlacement page, PageFrame frame) =>
    [
        .. new CellFillLayer(sheet, styles, new MergeLayout(sheet, []).Index, new BandBudget(CellGradients.DocumentBands))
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
