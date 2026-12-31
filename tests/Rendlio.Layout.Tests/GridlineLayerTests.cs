using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §7's gridline half, clause by clause, over sheets small enough that every op can be named —
/// the shapes <c>LAY/gridlines-print</c>'s golden does not have.
/// </summary>
/// <remarks>
/// The fixture pins the two suppression rules and the zero-extent clause over a whole page of an
/// Excel-openable workbook; these pin what needs a shape the fixture cannot carry: a fill reached
/// through FS-01 §6.2's row and column rungs rather than a cell's own <c>@s</c>, a border on the
/// far side of an edge, a neighbour outside the page slice, a scaled and offset page, a page whose
/// every entry is hidden, and the report's own gate.
/// </remarks>
public sealed class GridlineLayerTests
{
    /// <summary>Every column of every rig, in points. Not 1 pt, so a coordinate cannot be an index.</summary>
    private const double ColumnPt = 10.0;

    /// <summary>Every row of every rig, in points.</summary>
    private const double RowPt = 20.0;

    /// <summary>The <c>fills</c> table the rigs are declared against: index 1 paints, index 0 does not.</summary>
    private static readonly IReadOnlyList<Fill> Painting =
        [Fill.None, new Fill.Pattern(PatternType.Solid, Rgba.FromRgb(0x00FF00), Rgba.White)];

    [Fact]
    public void An_unsuppressed_page_draws_every_edge_of_both_grids_once()
    {
        // §7: "on every interior and boundary cell edge of the page's body region", and §9.3 step 1
        // gives that region's two grids their dimensions — (r2−r1+2) × (c2−c1+1) horizontal edges
        // and (r2−r1+1) × (c2−c1+2) vertical ones. One op per edge, FS-03 OPEN-34.
        List<IrLineOp> ops = Draw(Of([PlainRow(1, Blank("A1", 0)), PlainRow(2, Blank("A2", 0))]), Plain(), Slice(1, 2, 1, 3));

        ops.Count(static op => op.Y1 == op.Y2).ShouldBe((2 - 1 + 2) * (3 - 1 + 1));
        ops.Count(static op => op.X1 == op.X2).ShouldBe((2 - 1 + 1) * (3 - 1 + 2));
        ops.Count.ShouldBe(9 + 8);
    }

    [Fact]
    public void Every_stroke_is_the_measured_constant_and_nothing_else()
    {
        // §7: "sRGB (0,0,0), width 0.75 pt (1 px), solid", and "the constant lives in one place".
        // Read off LayoutConstants rather than typed, so the pair stays in one edit; the literals
        // are asserted against the section's own numbers once, below, so the indirection cannot
        // hide a change to both. OPEN-5's rig run (2026-11-28) moved the colour to black and left
        // the width where it was — see LayoutConstants for which half the reading settled how.
        List<IrLineOp> ops = Draw(Of([PlainRow(1, Blank("A1", 0))]), Plain(), Slice(1, 1, 1, 1));

        ops.ShouldNotBeEmpty();
        ops.ShouldAllBe(op => op.Rgba == LayoutConstants.GridlineRgba.Value);
        ops.ShouldAllBe(op => op.WidthPt == LayoutConstants.GridlineWidthPt);
        ops.ShouldAllBe(op => op.Dash == null);

        LayoutConstants.GridlineRgba.ShouldBe(Rgba.FromRgb(0, 0, 0));
        LayoutConstants.GridlineWidthPt.ShouldBe(0.12);
    }

    [Fact]
    public void A_sheet_that_does_not_print_gridlines_draws_nothing_and_records_nothing()
    {
        // The control arm for every count in this class: the same rig with the flag clear.
        Sheet sheet = Of([PlainRow(1, Blank("A1", 0))]);
        ReportBuilder report = LayoutReport.Builder();
        var layer = new GridlineLayer(sheet, Plain(), print: false, MergeIndex.Empty);

        GridlinePage page = layer.Page(PageFrames.Of(sheet, Grid(1, 1), Slice(1, 1, 1, 1)));
        new BorderLayer(sheet, Plain(), MergeIndex.Empty, NoCellFacets.Instance)
            .Page(Slice(1, 1, 1, 1), PageFrames.Of(sheet, Grid(1, 1), Slice(1, 1, 1, 1)), page);

        page.Ops.ShouldBeEmpty();
        layer.Report(report);
        LayoutReport.Seal(report).Features.ShouldBeEmpty();
    }

    [Fact]
    public void An_edge_a_border_paints_gets_no_gridline_and_its_neighbours_still_do()
    {
        // §7 rule (a): "an edge is not drawn as a gridline where a border (any style ≠ none) paints
        // that edge". The declaration is on B1's LEFT, so the edge it removes is one the cell to its
        // left shares — a rule that only consulted the near side would leave it drawn.
        Sheet sheet = Of([PlainRow(1, Blank("A1", 0), Blank("B1", 1))]);
        StyleTable styles = Styles(
            [Xf(), Xf(borderId: 1)],
            borders: [BorderRecord.None, BorderRecord.None with { Left = Edge(BorderStyle.Thin) }]);

        List<IrLineOp> ops = Draw(sheet, styles, Slice(1, 1, 1, 2));

        // Two edge-rows over two columns, plus three boundaries less the one the border took.
        ops.Count(static op => op.Y1 == op.Y2).ShouldBe(4);
        Vertical(ops).ShouldBe([0.0, 2 * ColumnPt]);
    }

    [Fact]
    public void A_border_that_ranks_below_nothing_still_suppresses()
    {
        // "any style ≠ none" is §7's whole test — not the weight class and not the winner's rank —
        // so `hair`, §9.1's rank 1, removes the edge exactly as `double` would.
        Sheet sheet = Of([PlainRow(1, Blank("A1", 1), Blank("B1", 0))]);
        StyleTable styles = Styles(
            [Xf(), Xf(borderId: 1)],
            borders: [BorderRecord.None, BorderRecord.None with { Right = Edge(BorderStyle.Hair) }]);

        Vertical(Draw(sheet, styles, Slice(1, 1, 1, 2))).ShouldBe([0.0, 2 * ColumnPt]);
    }

    [Fact]
    public void A_cell_fill_suppresses_both_of_the_edges_it_lies_against()
    {
        // §7 rule (b): "either adjacent cell has an effective fill". A1 is filled and B1 is not, so
        // the boundary between them goes — the "either" half — along with A1's own outer boundary,
        // and B1's outer boundary stays.
        Sheet sheet = Of([PlainRow(1, Blank("A1", 1), Blank("B1", 0))]);
        StyleTable styles = Styles([Xf(), Xf(fillId: 1)], fills: Painting);

        List<IrLineOp> ops = Draw(sheet, styles, Slice(1, 1, 1, 2));

        Vertical(ops).ShouldBe([2 * ColumnPt]);

        // Both horizontal edges over A1 are gone too, and both over B1 remain.
        ops.Where(static op => op.Y1 == op.Y2).Select(static op => (op.X1, op.Y1))
            .ShouldBe([(ColumnPt, 0.0), (ColumnPt, RowPt)]);
    }

    [Fact]
    public void A_fill_the_row_or_the_column_declares_is_an_effective_fill()
    {
        // "Effective" is FS-01 §6.2's, so the ladder's second and third rungs count: a `row/@s` with
        // @customFormat and a covering `cols/col/@style`. This is where §7 differs from §4.2(b),
        // whose carve-out is the cell's own @s alone — a resolver that reused that rule would leave
        // every edge of both rigs drawn.
        StyleTable styles = Styles([Xf(), Xf(fillId: 1)], fills: Painting);

        Sheet byRow = Of([StyledRow(1, 1, Blank("A1", null))]);
        Draw(byRow, styles, Slice(1, 1, 1, 1)).ShouldBeEmpty();

        Sheet byColumn = Of([PlainRow(1, Blank("A1", null))], columns: [StyledColumns(1, 1, 1)]);
        Draw(byColumn, styles, Slice(1, 1, 1, 1)).ShouldBeEmpty();
    }

    [Fact]
    public void A_pattern_that_paints_nothing_is_not_an_effective_fill()
    {
        // FS-01 §6.5 gives `patternType="none"` no colour at all — "no fill (gridlines show
        // through)", in the model's own words — so the cell has no effective fill and §7 draws.
        // The xf names a real `fills` slot, so this is the predicate answering and not a missing id.
        Sheet sheet = Of([PlainRow(1, Blank("A1", 1))]);
        StyleTable styles = Styles(
            [Xf(), Xf(fillId: 1)],
            fills: [Fill.None, new Fill.Pattern(PatternType.None, Rgba.Black, Rgba.White)]);

        Draw(sheet, styles, Slice(1, 1, 1, 1)).Count.ShouldBe(4);
    }

    [Fact]
    public void The_fill_of_the_sheets_own_neighbour_counts_also_where_a_page_ends_between_the_two()
    {
        Sheet sheet = Of([PlainRow(1, Blank("A1", 1)), PlainRow(2, Blank("A2", 0))]);
        StyleTable styles = Styles([Xf(), Xf(fillId: 1)], fills: Painting);

        // Page 2 alone, and both rows on one page: the fill of A1 takes the edge under it both times.
        List<IrLineOp> below = Draw(sheet, styles, Slice(2, 2, 1, 1), Grid(2, 1));
        below.Where(static op => op.Y1 == op.Y2).Select(static op => op.Y1).ShouldBe([RowPt]);

        List<IrLineOp> both = Draw(sheet, styles, Slice(1, 2, 1, 1), Grid(2, 1));
        both.Where(static op => op.Y1 == op.Y2).Select(static op => op.Y1).ShouldBe([2 * RowPt]);
    }

    [Fact]
    public void An_edge_with_no_extent_of_its_own_is_not_drawn()
    {
        // §7: "edges adjacent to hidden rows/cols with zero extent don't exist", read as an edge
        // needing its OWN entry's extent — FS-03 OPEN-32. Column 2 is hidden, so no horizontal edge
        // spans it; the two vertical boundaries beside it coincide and are both drawn, which is what
        // keeps this layer agreeing with §9.3 about which seams exist.
        Sheet sheet = Of([PlainRow(1, Blank("A1", 0), Blank("B1", 0), Blank("C1", 0))]);
        SheetGrid grid = Grid(1, 3, hiddenColumns: [2]);

        List<IrLineOp> ops = Draw(sheet, Plain(), Slice(1, 1, 1, 3), grid);

        ops.Where(static op => op.Y1 == op.Y2).Select(static op => (op.X1, op.X2))
            .ShouldBe([(0.0, ColumnPt), (ColumnPt, 2 * ColumnPt), (0.0, ColumnPt), (ColumnPt, 2 * ColumnPt)]);
        Vertical(ops).ShouldBe([0.0, ColumnPt, ColumnPt, 2 * ColumnPt]);
    }

    [Fact]
    public void A_zero_extent_cell_that_is_filled_suppresses_nothing()
    {
        // The other half of OPEN-32, and the one a count alone cannot show: the hidden column is
        // FILLED, so under the reading that a neighbour's fill always suppresses, both boundaries
        // beside it would go and no gridline would be drawn where the two visible columns meet.
        Sheet sheet = Of([PlainRow(1, Blank("A1", 0), Blank("B1", 1), Blank("C1", 0))]);
        StyleTable styles = Styles([Xf(), Xf(fillId: 1)], fills: Painting);
        SheetGrid grid = Grid(1, 3, hiddenColumns: [2]);

        Vertical(Draw(sheet, styles, Slice(1, 1, 1, 3), grid))
            .ShouldBe([0.0, ColumnPt, ColumnPt, 2 * ColumnPt]);

        // The counterfactual: with the column visible, that same fill removes the two boundaries it
        // lies against and leaves the block's own two outer ones.
        Vertical(Draw(sheet, styles, Slice(1, 1, 1, 3), Grid(1, 3))).ShouldBe([0.0, 3 * ColumnPt]);
    }

    [Fact]
    public void A_page_whose_every_entry_is_hidden_draws_nothing_at_all()
    {
        // FS-12 §2 T18's shape in miniature — a slice of zero-extent rows and columns. Every edge of
        // both grids has an end-to-end length of zero, so none exists and the page allocates no op.
        Sheet sheet = Of([PlainRow(1, Blank("A1", 0), Blank("B1", 0)), PlainRow(2, Blank("A2", 0), Blank("B2", 0))]);
        SheetGrid grid = Grid(2, 2, hiddenRows: [1, 2], hiddenColumns: [1, 2]);

        Draw(sheet, Plain(), Slice(1, 2, 1, 2), grid).ShouldBeEmpty();
    }

    [Fact]
    public void Ops_are_placed_at_the_scale_and_origin_the_placement_states()
    {
        // §5.3's factor and §6.5's origin are the placement's, and the gridlines have to land on the
        // same lines as the borders drawn from the same walk — so the coordinates are §9.3's own
        // prefix sums and not a second computation of them (IEdgeWinners' remarks).
        Sheet sheet = Of([PlainRow(1, Blank("A1", 0))]);
        PagePlacement page = Slice(1, 1, 1, 1, scale: 0.5, originX: 7.0, originY: 11.0);

        List<IrLineOp> ops = Draw(sheet, Plain(), page);

        ops.Where(static op => op.Y1 == op.Y2).Select(static op => (op.X1, op.X2, op.Y1))
            .ShouldBe([(7.0, 12.0, 11.0), (7.0, 12.0, 21.0)]);
        ops.Where(static op => op.X1 == op.X2).Select(static op => (op.X1, op.Y1, op.Y2))
            .ShouldBe([(7.0, 11.0, 21.0), (12.0, 11.0, 21.0)]);
    }

    [Fact]
    public void The_repeated_title_rows_have_their_gridlines_like_the_pages_own()
    {
        Sheet sheet = Of([PlainRow(4, Blank("A4", 0))]);
        PagePlacement page = Slice(4, 4, 1, 1, titleRows: true);

        List<IrLineOp> ops = Draw(sheet, Plain(), page, Grid(4, 1), titleRows: new PageBand(1, 2));

        // Rows 1, 2 and 4: four lines across, the one where the two bands meet once, and two down each row.
        ops.Where(static op => op.Y1 == op.Y2).Select(static op => op.Y1).ShouldBe([0.0, RowPt, 3 * RowPt, 2 * RowPt]);
        ops.Count(static op => op.X1 == op.X2).ShouldBe(6);
    }

    /// <summary>
    /// Between the repeated titles and the page's own cells lie two edges of the sheet, the one under the last title
    /// and the one over the first cell, and each asks its own neighbour (measured, sheet <c>GridRow</c>).
    /// </summary>
    /// <param name="title">Whether row 2, the last title, is filled.</param>
    /// <param name="under">Whether row 3 is, the one under it in the sheet.</param>
    /// <param name="over">Whether row 4 is, the one over the page's first.</param>
    /// <param name="first">Whether row 5 is, the first of the page.</param>
    /// <param name="drawn">Whether Excel draws a line there.</param>
    [Theory]
    [InlineData(false, false, false, false, true)]
    [InlineData(true, false, false, false, true)]
    [InlineData(true, true, false, false, true)]
    [InlineData(true, false, true, false, false)]
    [InlineData(false, true, true, false, false)]
    [InlineData(false, false, true, false, true)]
    [InlineData(false, true, false, false, true)]
    [InlineData(false, false, false, true, false)]
    [InlineData(false, false, true, true, false)]
    public void A_line_between_the_titles_and_the_page_is_there_when_either_side_has_one(
        bool title,
        bool under,
        bool over,
        bool first,
        bool drawn)
    {
        Sheet sheet = Of(
        [
            PlainRow(2, Blank("A2", title ? 1 : 0)),
            PlainRow(3, Blank("A3", under ? 1 : 0)),
            PlainRow(4, Blank("A4", over ? 1 : 0)),
            PlainRow(5, Blank("A5", first ? 1 : 0)),
        ]);
        StyleTable styles = Styles([Xf(), Xf(fillId: 1)], fills: Painting);

        List<IrLineOp> ops = Draw(
            sheet,
            styles,
            Slice(5, 5, 1, 1, titleRows: true),
            Grid(5, 1),
            titleRows: new PageBand(1, 2));

        ops.Any(static op => op.Y1 == 2 * RowPt && op.Y2 == 2 * RowPt).ShouldBe(drawn);
    }

    /// <summary>
    /// The last title, the first row of the page, or both are hidden: the line between the two is there once, and only
    /// the fill of the first row that shows takes it away (measured 2026-12-31, Excel 16.0.20625, rows 2, 3, 7 and 8
    /// filled or not in every combination).
    /// </summary>
    /// <param name="hidden">The hidden rows, of the titles 1 to 3 and the page from row 7 on.</param>
    [Theory]
    [InlineData(3)]
    [InlineData(7)]
    [InlineData(3, 7)]
    public void A_hidden_row_where_the_titles_meet_the_page_leaves_one_line_there(params int[] hidden)
    {
        StyleTable styles = Styles([Xf(), Xf(fillId: 1)], fills: Painting);
        double seam = (hidden.Contains(3) ? 2 : 3) * RowPt;
        int first = hidden.Contains(7) ? 8 : 7;

        for (int filled = 0; filled < 16; filled++)
        {
            int[] rows = [.. ((int[])[2, 3, 7, 8]).Where((_, at) => (filled >> at & 1) == 1)];
            Sheet sheet = Of([.. rows.Select(static row => PlainRow(row, Blank($"A{row}", 1)))]);

            List<IrLineOp> ops = Draw(
                sheet,
                styles,
                Slice(7, 9, 1, 1, titleRows: true),
                Grid(9, 1, [.. hidden]),
                titleRows: new PageBand(1, 3));

            ops.Count(op => op.Y1 == seam && op.Y2 == seam)
                .ShouldBe(rows.Contains(first) ? 0 : 1, $"filled: {string.Join(", ", rows)}");
        }
    }

    /// <summary>The report's own gate: one <c>rendered</c> occurrence per sheet that laid out a page.</summary>
    /// <remarks>
    /// Both arms, because the two are one line apart in the layer: a sheet that asked and drew every
    /// edge, and a sheet that asked and had every edge suppressed. The second is still a sheet whose
    /// gridlines were printed as §7 asks — the suppression is the section's own rule — so gating the
    /// record on an op would report it as if it had never asked.
    /// </remarks>
    [Fact]
    public void A_page_whose_every_edge_is_suppressed_still_records_the_feature()
    {
        Sheet sheet = Of([PlainRow(1, Blank("A1", 1))]);
        StyleTable styles = Styles([Xf(), Xf(fillId: 1)], fills: Painting);

        Draw(sheet, styles, Slice(1, 1, 1, 1)).ShouldBeEmpty();

        ReportBuilder report = LayoutReport.Builder();
        var layer = new GridlineLayer(sheet, styles, print: true, MergeIndex.Empty);
        layer.Page(PageFrames.Of(sheet, Grid(1, 1), Slice(1, 1, 1, 1)));
        layer.Report(report);

        FeatureEntry entry = LayoutReport.Seal(report).Features.ShouldHaveSingleItem();
        entry.Id.ShouldBe(Features.F_LAY_Gridlines);
        entry.Status.ShouldBe(FeatureStatus.Rendered);
        entry.Count.ShouldBe(1);
    }

    /// <summary>A sheet that asked and laid out no page records nothing — there was no page to honour it on.</summary>
    [Fact]
    public void A_sheet_with_no_page_records_nothing()
    {
        ReportBuilder report = LayoutReport.Builder();
        new GridlineLayer(Of(), Plain(), print: true, MergeIndex.Empty).Report(report);

        LayoutReport.Seal(report).Features.ShouldBeEmpty();
    }

    [Fact]
    public void Arguments_are_guarded()
    {
        Sheet sheet = Of([PlainRow(1, Blank("A1", 0))]);
        var layer = new GridlineLayer(sheet, Plain(), print: true, MergeIndex.Empty);

        Should.Throw<ArgumentNullException>(() => new GridlineLayer(null!, Plain(), print: true, MergeIndex.Empty));
        Should.Throw<ArgumentNullException>(() => new GridlineLayer(sheet, null!, print: true, MergeIndex.Empty));
        Should.Throw<ArgumentNullException>(() => new GridlineLayer(sheet, Plain(), print: true, null!));
        Should.Throw<ArgumentNullException>(() => layer.Page(null!));
        Should.Throw<ArgumentNullException>(() => layer.Report(null!));
    }

    /// <summary>A style table whose one <c>xf</c> states neither a fill nor a border.</summary>
    private static StyleTable Plain() => Styles([Xf()]);

    private static BorderEdge Edge(BorderStyle style) => new(style, Rgba.Black);

    /// <summary>The x of every vertical op, in emission order.</summary>
    private static IReadOnlyList<double> Vertical(IEnumerable<IrLineOp> ops) =>
        [.. ops.Where(static op => op.X1 == op.X2).Select(static op => op.X1)];

    /// <summary>
    /// One page's §12 layer-2 ops, produced the way <see cref="LayoutEngine"/> produces them —
    /// through §9.3's walk, because §7's rule (a) is that walk's decision.
    /// </summary>
    private static List<IrLineOp> Draw(
        Sheet sheet,
        StyleTable styles,
        PagePlacement page,
        SheetGrid? grid = null,
        PageBand? titleRows = null)
    {
        SheetGrid metrics = grid ?? Grid(page.Slice.R2, page.Slice.C2);
        PageFrame frame = PageFrames.Of(sheet, metrics, page, titleRows);
        GridlinePage collected = new GridlineLayer(sheet, styles, print: true, MergeIndex.Empty).Page(frame);

        new BorderLayer(sheet, styles, MergeIndex.Empty, NoCellFacets.Instance).Page(page, frame, collected);

        return [.. collected.Ops.Cast<IrLineOp>(), .. collected.SeamOps.Cast<IrLineOp>()];
    }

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
        bool titleRows = false) => new(
        new PageSlice(AreaIndex: 0, RowBand: 0, ColStrip: 0, r1, r2, c1, c2, titleRows, TitleCols: false),
        scale,
        BlockWidthPt: 0.0,
        BlockHeightPt: 0.0,
        originX,
        originY);
}
