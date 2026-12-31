using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §14's arithmetic on its own — the three anchor bullets, the EMU conversion, and the
/// rectangle → cells mapping §4.2(e) consumes.
/// </summary>
/// <remarks>
/// <para>
/// <b>One synthetic grid, stated here and nowhere else.</b> Twenty columns of 60.36 pt and rows of
/// 19.92 pt, the same numbers <c>LAY/drawing-extent</c>'s package states — so the fixture and this
/// class agree by construction on what <c>colX</c> and <c>rowY</c> are, and the fixture's
/// assertions are this arithmetic applied to real markup rather than a second copy of it.
/// </para>
/// <para>
/// <b>Every number is stated in the test.</b> §14's rule is three lines of arithmetic; an
/// assertion that computed the expected value the way the code does would be a tautology
/// (FS-00 §3 R2's own hazard), so each expectation below is written out.
/// </para>
/// </remarks>
public sealed class AnchorGeometryTests
{
    private const double ColumnPt = OnPaper.TenCharsPt;
    private const double RowPt = 19.92;
    private const double Emu = 12700.0;

    /// <summary>FS-00 §6's conversion, at the two ends and at a value with no exact quotient.</summary>
    [Theory]
    [InlineData(0L, 0.0)]
    [InlineData(12_700L, 1.0)]
    [InlineData(914_400L, 72.0)]
    [InlineData(-12_700L, -1.0)]
    [InlineData(1L, 1.0 / 12700.0)]
    public void Emu_becomes_points_by_dividing_by_12700(long emu, double expected) =>
        AnchorGeometry.Points(emu).ShouldBe(expected, 1e-12);

    /// <summary>The constant itself, so a respelling of the divisor is a failing test.</summary>
    [Fact]
    public void The_divisor_is_the_one_FS_00_section_6_states() =>
        AnchorGeometry.EmuPerPoint.ShouldBe(12700.0);

    /// <summary>
    /// §14 bullet 1 — <c>oneCellAnchor</c>: the <c>from</c> cell's offset plus its in-cell offset,
    /// and a size taken straight from <c>xdr:ext</c>.
    /// </summary>
    /// <remarks>
    /// The in-cell offsets are deliberately not zero and deliberately not a whole cell: 9 525 EMU
    /// is 0.75 pt — one 96-dpi pixel — so an implementation that dropped <c>colOff</c> would be off
    /// by less than a point and would still place the frame in the right cell. The rectangle is
    /// asserted, not the cell, which is what makes that visible.
    /// </remarks>
    [Fact]
    public void A_one_cell_anchor_is_its_corner_plus_its_stated_size()
    {
        IrRect rect = Rect(new DrawingAnchor(
            DrawingAnchorKind.OneCell,
            new DrawingAnchorCell(Col1: 3, ColOffsetEmu: 9_525, Row1: 4, RowOffsetEmu: 19_050),
            To: null,
            Position: null,
            new EmuVector(1_428_750, 762_000)));

        // colX(3) = 2 x 60.36 = 120.72, plus 9525/12700 = 0.75.
        rect.X.ShouldBe(121.47, 1e-9);

        // rowY(4) = 3 x 19.92 = 59.76, plus 19050/12700 = 1.5.
        rect.Y.ShouldBe(61.26, 1e-9);
        rect.W.ShouldBe(112.5, 1e-9);
        rect.H.ShouldBe(60.0, 1e-9);
    }

    /// <summary>
    /// §14 bullet 2 — <c>twoCellAnchor</c>: both corners resolved, the rect their bounding box, and
    /// no <c>xdr:ext</c> consulted.
    /// </summary>
    [Fact]
    public void A_two_cell_anchor_is_the_bounding_box_of_its_two_corners()
    {
        IrRect rect = Rect(new DrawingAnchor(
            DrawingAnchorKind.TwoCell,
            new DrawingAnchorCell(Col1: 2, ColOffsetEmu: 0, Row1: 3, RowOffsetEmu: 0),
            new DrawingAnchorCell(Col1: 5, ColOffsetEmu: 0, Row1: 7, RowOffsetEmu: 0),
            Position: null,

            // Present and wrong: a two-cell anchor states no ext, and one that did must not be read.
            new EmuVector(1, 1)));

        rect.X.ShouldBe(ColumnPt, 1e-9);
        rect.Y.ShouldBe(2 * RowPt, 1e-9);
        rect.W.ShouldBe(3 * ColumnPt, 1e-9);
        rect.H.ShouldBe(4 * RowPt, 1e-9);
    }

    /// <summary>
    /// §14 bullet 2's parenthesis: the size tracks the grid, so the same anchor over a sheet whose
    /// columns are wider is a wider rectangle.
    /// </summary>
    /// <remarks>
    /// This is the property that distinguishes a two-cell anchor from the other two kinds, and the
    /// one an implementation that resolved it through a cached <c>a:xfrm</c> would lose. Both runs
    /// use the same anchor; only the grid differs.
    /// </remarks>
    [Fact]
    public void A_two_cell_anchors_size_tracks_the_columns_it_spans()
    {
        var anchor = new DrawingAnchor(
            DrawingAnchorKind.TwoCell,
            new DrawingAnchorCell(Col1: 2, ColOffsetEmu: 0, Row1: 1, RowOffsetEmu: 0),
            new DrawingAnchorCell(Col1: 4, ColOffsetEmu: 0, Row1: 2, RowOffsetEmu: 0),
            Position: null,
            Extent: null);

        double narrow = AnchorGeometry.Rect(anchor, Metrics(widthChars: 10.7109375))!.Value.W;
        double wide = AnchorGeometry.Rect(anchor, Metrics(widthChars: 21.7109375))!.Value.W;

        narrow.ShouldBe(2 * ColumnPt, 1e-9);
        wide.ShouldBeGreaterThan(narrow);
    }

    /// <summary>§14 bullet 3 — <c>absoluteAnchor</c>: taken directly, relative to the sheet origin.</summary>
    /// <remarks>
    /// The grid is not consulted at all here, which is the bullet's own claim. The position chosen
    /// lands nowhere near a cell boundary of the synthetic grid, so a rectangle that had been
    /// snapped to one would not match.
    /// </remarks>
    [Fact]
    public void An_absolute_anchor_is_its_position_and_size_converted()
    {
        IrRect rect = Rect(new DrawingAnchor(
            DrawingAnchorKind.Absolute,
            From: null,
            To: null,
            new EmuVector(1_000_000, 2_000_000),
            new EmuVector(500_000, 250_000)));

        rect.X.ShouldBe(1_000_000 / Emu, 1e-9);
        rect.Y.ShouldBe(2_000_000 / Emu, 1e-9);
        rect.W.ShouldBe(500_000 / Emu, 1e-9);
        rect.H.ShouldBe(250_000 / Emu, 1e-9);
    }

    /// <summary>
    /// Corners out of order, and a negative <c>xdr:ext</c>, both yield the bounding box §14 asks
    /// for rather than a rectangle of negative extent.
    /// </summary>
    [Fact]
    public void Corners_are_ordered_before_the_rectangle_is_used()
    {
        IrRect reversed = Rect(new DrawingAnchor(
            DrawingAnchorKind.TwoCell,
            new DrawingAnchorCell(Col1: 5, ColOffsetEmu: 0, Row1: 7, RowOffsetEmu: 0),
            new DrawingAnchorCell(Col1: 2, ColOffsetEmu: 0, Row1: 3, RowOffsetEmu: 0),
            Position: null,
            Extent: null));

        reversed.X.ShouldBe(ColumnPt, 1e-9);
        reversed.Y.ShouldBe(2 * RowPt, 1e-9);
        reversed.W.ShouldBe(3 * ColumnPt, 1e-9);
        reversed.H.ShouldBe(4 * RowPt, 1e-9);

        IrRect negative = Rect(new DrawingAnchor(
            DrawingAnchorKind.Absolute,
            From: null,
            To: null,
            new EmuVector(1_270_000, 1_270_000),
            new EmuVector(-127_000, -254_000)));

        negative.X.ShouldBe(90.0, 1e-9);
        negative.Y.ShouldBe(80.0, 1e-9);
        negative.W.ShouldBe(10.0, 1e-9);
        negative.H.ShouldBe(20.0, 1e-9);
    }

    /// <summary>
    /// An anchor that does not state the elements its own kind is defined by yields no rectangle.
    /// </summary>
    /// <remarks>
    /// Each row omits exactly one element, so the negative is about that element rather than about
    /// an anchor that stated nothing at all.
    /// </remarks>
    [Theory]
    [MemberData(nameof(Incomplete))]
    public void An_anchor_that_states_no_rectangle_yields_none(DrawingAnchor anchor) =>
        AnchorGeometry.Rect(anchor, Metrics()).ShouldBeNull();

    /// <summary>The rows for <see cref="An_anchor_that_states_no_rectangle_yields_none"/>.</summary>
    public static TheoryData<DrawingAnchor> Incomplete =>
    [
        // oneCellAnchor without an ext, and without a from.
        new DrawingAnchor(DrawingAnchorKind.OneCell, Cell(2, 2), null, null, null),
        new DrawingAnchor(DrawingAnchorKind.OneCell, null, null, null, new EmuVector(10, 10)),

        // twoCellAnchor missing either corner.
        new DrawingAnchor(DrawingAnchorKind.TwoCell, Cell(2, 2), null, null, null),
        new DrawingAnchor(DrawingAnchorKind.TwoCell, null, Cell(4, 4), null, null),

        // absoluteAnchor missing either half.
        new DrawingAnchor(DrawingAnchorKind.Absolute, null, null, new EmuVector(0, 0), null),
        new DrawingAnchor(DrawingAnchorKind.Absolute, null, null, null, new EmuVector(10, 10)),
    ];

    /// <summary>
    /// The grid-free question FS-09 §5's diagnose asks — does the anchor state a rectangle at all —
    /// answers exactly as <see cref="AnchorGeometry.Rect"/> does, on every anchor it refuses.
    /// </summary>
    /// <remarks>
    /// The two members are written separately, because the diagnose builds no metrics to hand
    /// <see cref="AnchorGeometry.Rect"/>; this row and the next are what keep them one rule.
    /// </remarks>
    /// <param name="anchor">One anchor from <see cref="Incomplete"/>.</param>
    [Theory]
    [MemberData(nameof(Incomplete))]
    public void An_anchor_that_states_no_rectangle_says_so_without_a_grid(DrawingAnchor anchor)
    {
        AnchorGeometry.Rect(anchor, Metrics()).ShouldBeNull();
        AnchorGeometry.StatesRectangle(anchor).ShouldBeFalse();
    }

    /// <summary>The other half: one complete anchor per kind is a rectangle to both members.</summary>
    /// <param name="anchor">One anchor from <see cref="Complete"/>.</param>
    [Theory]
    [MemberData(nameof(Complete))]
    public void An_anchor_that_states_a_rectangle_says_so_without_a_grid(DrawingAnchor anchor)
    {
        AnchorGeometry.Rect(anchor, Metrics()).ShouldNotBeNull();
        AnchorGeometry.StatesRectangle(anchor).ShouldBeTrue();
    }

    /// <summary>The rows for <see cref="An_anchor_that_states_a_rectangle_says_so_without_a_grid"/>.</summary>
    public static TheoryData<DrawingAnchor> Complete =>
    [
        new DrawingAnchor(DrawingAnchorKind.OneCell, Cell(2, 2), null, null, new EmuVector(10, 10)),
        new DrawingAnchor(DrawingAnchorKind.TwoCell, Cell(2, 2), Cell(4, 4), null, null),
        new DrawingAnchor(DrawingAnchorKind.Absolute, null, null, new EmuVector(0, 0), new EmuVector(10, 10)),
    ];

    /// <summary>
    /// Which sides the markup itself makes nought — how a level or an upright line is stored — and which only
    /// look that way: one column at two offsets, two columns at one offset, and a stated size with area.
    /// </summary>
    /// <param name="anchor">The anchor.</param>
    /// <param name="width">Whether it states no width.</param>
    /// <param name="height">Whether it states no height.</param>
    [Theory]
    [MemberData(nameof(Flat))]
    public void A_side_the_markup_makes_nought_is_named_without_a_grid(DrawingAnchor anchor, bool width, bool height)
    {
        IrRect rect = Rect(anchor);
        (rect.W == 0.0, rect.H == 0.0).ShouldBe((width, height), "the grid here collapses nothing");

        AnchorGeometry.FlatSides(anchor).ShouldBe((width, height));
    }

    /// <summary>The rows for <see cref="A_side_the_markup_makes_nought_is_named_without_a_grid"/>.</summary>
    public static TheoryData<DrawingAnchor, bool, bool> Flat => new()
    {
        { TwoCell(new DrawingAnchorCell(3, 9_525, 2, 0), new DrawingAnchorCell(3, 9_525, 6, 0)), true, false },
        { TwoCell(new DrawingAnchorCell(2, 0, 4, 19_050), new DrawingAnchorCell(7, 0, 4, 19_050)), false, true },
        { TwoCell(Cell(3, 2), Cell(3, 2)), true, true },
        { new DrawingAnchor(DrawingAnchorKind.OneCell, Cell(2, 2), null, null, new EmuVector(0, 254_000)), true, false },
        { new DrawingAnchor(DrawingAnchorKind.Absolute, null, null, new EmuVector(0, 0), new EmuVector(254_000, 0)), false, true },
        { TwoCell(new DrawingAnchorCell(3, 0, 2, 0), new DrawingAnchorCell(3, 9_525, 6, 0)), false, false },
        { TwoCell(Cell(3, 2), Cell(4, 6)), false, false },
        { new DrawingAnchor(DrawingAnchorKind.OneCell, Cell(2, 2), null, null, new EmuVector(254_000, 127_000)), false, false },
    };

    /// <summary>
    /// A frame over nothing but a hidden column has no width either, but its markup states one: Excel prints
    /// nothing for it, and it counts for no cell.
    /// </summary>
    [Fact]
    public void A_frame_over_hidden_columns_alone_is_no_level_line_and_counts_for_no_cell()
    {
        DrawingAnchor anchor = TwoCell(Cell(3, 2), Cell(4, 6));
        SheetAxisMetrics hidden = Metrics(hiddenColumn: 3);

        AnchorGeometry.Rect(anchor, hidden).ShouldNotBeNull().W.ShouldBe(0.0);
        AnchorGeometry.FlatSides(anchor).ShouldBe((false, false));
        AnchorGeometry.Block(Frame(anchor), hidden).ShouldBeNull();
        AnchorGeometry.Block(Frame(anchor), Metrics()).ShouldNotBeNull().Cells.ShouldBe(TestSheets.Range("C2", "D6"));
    }

    /// <summary>
    /// A turned frame counts for the cells its corners reach: a wide one that stands on its short side
    /// reaches further down and less far across (measured, FS-03 §4.2).
    /// </summary>
    [Fact]
    public void A_turned_frame_counts_for_the_cells_its_corners_reach()
    {
        DrawingAnchor anchor = TwoCell(Cell(2, 10), Cell(4, 11));
        DrawingFrame turned = Frame(anchor) with { Transform = new PictureTransform(45 * 60_000, false, false) };

        CellRange level = AnchorGeometry.Block(Frame(anchor), Metrics()).ShouldNotBeNull().Cells;
        CellRange cells = AnchorGeometry.Block(turned, Metrics()).ShouldNotBeNull().Cells;

        level.ShouldBe(TestSheets.Range("B10", "D11"));

        // Two columns by one row at 45°: its corners lie half of both sides' share above and below the middle.
        double reach = ((2 * ColumnPt) + RowPt) * Math.Sqrt(0.5) / 2.0;
        cells.From.Row1.ShouldBe(Metrics().RowAt((9.5 * RowPt) - reach));
        cells.To.Row1.ShouldBe(Metrics().RowAt((9.5 * RowPt) + reach));
        cells.To.Row1.ShouldBeGreaterThan(level.To.Row1);
    }

    /// <summary>
    /// §4.2(e): a rectangle that ends on the edge of a column takes that column too, as in Excel; one that ends a
    /// printer pixel before it does not. A rectangle that begins on an edge begins in the column behind it.
    /// </summary>
    [Theory]
    [InlineData(0.0, 0.0, 2 * ColumnPt, 2 * RowPt, "A1", "C3")]
    [InlineData(0.0, 0.0, (2 * ColumnPt) - 0.12, (2 * RowPt) - 0.12, "A1", "B2")]
    [InlineData(0.0, 0.0, 2.01 * ColumnPt, 2.01 * RowPt, "A1", "C3")]
    [InlineData(ColumnPt, RowPt, ColumnPt, RowPt, "B2", "C3")]
    [InlineData(-100.0, -100.0, 50.0, 50.0, "A1", "A1")]
    [InlineData(0.0, 2.5 * RowPt, 1.5 * ColumnPt, 0.0, "A3", "B3")]
    [InlineData(1.5 * ColumnPt, 0.0, 0.0, 1.5 * RowPt, "B1", "B2")]
    public void A_rectangle_counts_for_the_cells_it_reaches(
        double x,
        double y,
        double width,
        double height,
        string from,
        string to) =>
        AnchoredFrames.Cells(new IrRect(x, y, width, height), Metrics())
            .ShouldBe(TestSheets.Range(from, to));

    /// <summary>
    /// A frame without a height or a width takes its cells as any other. One that lies exactly on the edge between two
    /// rows or columns takes none, unless it shows a line; a unit behind the edge is enough. The answers are Excel's (the
    /// group <c>edge-flat</c> of <c>fs03-pages.py</c>).
    /// </summary>
    [Theory]
    [InlineData(true, 0, false, null)]
    [InlineData(true, 1, false, "E3")]
    [InlineData(true, 0, true, "E3")]
    [InlineData(true, 100_000, true, "E3")]
    [InlineData(false, 0, false, null)]
    [InlineData(false, 1, false, "B6")]
    [InlineData(false, 0, true, "B6")]
    [InlineData(false, 100_000, true, "B6")]
    public void A_frame_without_area_takes_its_cells_unless_it_is_nothing_on_an_edge(bool isLevel, long into, bool showsALine, string? to)
    {
        DrawingFrame frame = AnchoredFrames.On(isLevel
            ? TwoCell(new DrawingAnchorCell(2, 0, 3, into), new DrawingAnchorCell(5, 0, 3, into))
            : TwoCell(new DrawingAnchorCell(2, into, 3, 0), new DrawingAnchorCell(2, into, 6, 0)));
        frame = showsALine ? WithALine(frame) : frame;

        CellRange? cells = AnchorGeometry.Block(frame, Metrics())?.Cells;

        cells.ShouldBe(to is null ? null : TestSheets.Range("B3", to));
    }

    /// <summary>A point in a cell takes that cell, and one on a corner none.</summary>
    [Fact]
    public void A_frame_that_is_a_point_takes_the_cell_it_lies_in()
    {
        var inside = new DrawingAnchorCell(4, 100_000, 4, 100_000);

        AnchorGeometry.Block(AnchoredFrames.On(TwoCell(inside, inside)), Metrics())
            .ShouldNotBeNull().Cells.ShouldBe(TestSheets.Range("D4", "D4"));
        AnchorGeometry.Block(AnchoredFrames.On(TwoCell(Cell(4, 4), Cell(4, 4))), Metrics()).ShouldBeNull();

        // Offsets as wide and as high as the cell on the display are its far corner, whatever its size on paper.
        var end = new DrawingAnchorCell(4, 9_000_000, 4, 9_000_000);
        AnchorGeometry.Block(AnchoredFrames.On(TwoCell(end, end)), Metrics()).ShouldBeNull();
    }

    /// <summary>A frame whose columns are all hidden has no width by the grid alone, and takes nothing, with a line or without.</summary>
    [Fact]
    public void A_frame_over_hidden_columns_alone_takes_nothing()
    {
        DrawingFrame frame = AnchoredFrames.On(TwoCell(Cell(3, 2), Cell(4, 6)));

        AnchorGeometry.Block(frame, Metrics(hiddenColumn: 3)).ShouldBeNull();
        AnchorGeometry.Block(WithALine(frame), Metrics(hiddenColumn: 3)).ShouldBeNull();
    }

    private static DrawingFrame WithALine(DrawingFrame frame) => frame with
    {
        Content = new ConnectorContent(
            null, null, null, Model.ShapeLine.Empty with { Fill = new Model.ShapeFill.Solid(null) }, default, null, null, null),
    };

    /// <summary>
    /// A frame hanging past the sheet's own edges is clamped to <c>XFD</c> / 1 048 576, as §4.1
    /// clamps a stated range.
    /// </summary>
    [Fact]
    public void A_frame_past_the_grid_is_clamped_to_it()
    {
        CellRange cells = AnchoredFrames.Cells(
            new IrRect(0.0, 0.0, 1e9, 1e9),
            Metrics()).ShouldNotBeNull();

        cells.From.ShouldBe(new CellRef(1, 1));
        cells.To.Col1.ShouldBe(CellRef.MaxColumn);
        cells.To.Row1.ShouldBe(CellRef.MaxRow);
    }

    /// <summary>
    /// §14's "hidden rows/cols contribute 0": a hidden column adds nothing to <c>colX</c>, and no
    /// point ever lands inside one.
    /// </summary>
    /// <remarks>
    /// Column 2 is hidden, so column 3 begins where column 2 would have, and a rectangle that ends two
    /// widths from the left ends on the edge of column 4 and takes it.
    /// </remarks>
    [Fact]
    public void A_hidden_column_contributes_no_width_and_is_never_landed_in()
    {
        SheetAxisMetrics metrics = Metrics(hiddenColumn: 2);

        metrics.ColumnOffsetPt(2).ShouldBe(ColumnPt, 1e-9);
        metrics.ColumnOffsetPt(3).ShouldBe(ColumnPt, 1e-9);
        metrics.ColumnAt(ColumnPt).ShouldBe(3);

        AnchoredFrames.Cells(new IrRect(0.0, 0.0, 2 * ColumnPt, RowPt), metrics)
            .ShouldBe(TestSheets.Range("A1", "D2"));
    }

    /// <summary>The same, for a hidden row (§3.3).</summary>
    [Fact]
    public void A_hidden_row_contributes_no_height_and_is_never_landed_in()
    {
        SheetAxisMetrics metrics = Metrics(hiddenRow: 2);

        metrics.RowOffsetPt(2).ShouldBe(RowPt, 1e-9);
        metrics.RowOffsetPt(3).ShouldBe(RowPt, 1e-9);
        metrics.RowAt(RowPt).ShouldBe(3);
    }

    /// <summary>
    /// <c>colX</c> and <c>rowY</c> past the last addressable index are the sheet's own extent, and
    /// below the first are its origin — the clamps §4.1 states for a range, applied to an offset.
    /// </summary>
    [Fact]
    public void The_axes_are_clamped_at_both_ends()
    {
        SheetAxisMetrics metrics = Metrics();

        metrics.ColumnOffsetPt(0).ShouldBe(0.0);
        metrics.RowOffsetPt(-5).ShouldBe(0.0);
        metrics.ColumnAt(-1.0).ShouldBe(1);
        metrics.RowAt(-1.0).ShouldBe(1);

        metrics.ColumnOffsetPt(CellRef.MaxColumn + 9)
            .ShouldBe(metrics.ColumnOffsetPt(CellRef.MaxColumn + 1));
        metrics.RowOffsetPt(CellRef.MaxRow + 9).ShouldBe(metrics.RowOffsetPt(CellRef.MaxRow + 1));
    }

    /// <summary>Every argument is guarded.</summary>
    [Fact]
    public void Every_argument_is_guarded()
    {
        var anchor = new DrawingAnchor(DrawingAnchorKind.Absolute, null, null, null, null);

        Should.Throw<ArgumentNullException>(() => AnchorGeometry.Rect(null!, Metrics()));
        Should.Throw<ArgumentNullException>(() => AnchorGeometry.Rect(anchor, null!));
        Should.Throw<ArgumentNullException>(() => AnchorGeometry.Block(AnchoredFrames.At(new IrRect(0, 0, 1, 1)), null!));
        Should.Throw<ArgumentNullException>(() => AnchorGeometry.Block(null!, Metrics()));
        Should.Throw<ArgumentNullException>(() => AnchorGeometry.StatesRectangle(null!));
        Should.Throw<ArgumentNullException>(() => AnchorGeometry.FlatSides(null!));
        Should.Throw<ArgumentNullException>(() => SheetAxisMetrics.For(null!, LayoutEngineRun.NormalFace, 11.0));
        Should.Throw<ArgumentNullException>(() => SheetAxisMetrics.For(Sheet(), null!, 11.0));
        Should.Throw<ArgumentNullException>(() => new DrawingAnchorBounds(null!, 11.0));
    }

    private static DrawingFrame Frame(DrawingAnchor anchor) => new(
        DrawingFrameKind.Picture,
        GraphicFrameContent.None,
        anchor,
        "Frame",
        Hidden: false,
        ChartPartName: null,
        ImagePartName: null,
        PictureSource.None,
        Content: null,
        PrintsWithSheet: true);

    private static DrawingAnchorCell Cell(int column, int row) => new(column, 0, row, 0);

    private static DrawingAnchor TwoCell(DrawingAnchorCell from, DrawingAnchorCell to) =>
        new(DrawingAnchorKind.TwoCell, from, to, null, null);

    private static IrRect Rect(DrawingAnchor anchor) =>
        AnchorGeometry.Rect(anchor, Metrics()).ShouldNotBeNull();

    private static SheetAxisMetrics Metrics(
        double widthChars = 10.7109375,
        int hiddenColumn = 0,
        int hiddenRow = 0) =>
        SheetAxisMetrics.For(
            Sheet(widthChars, hiddenColumn, hiddenRow),
            LayoutEngineRun.NormalFace,
            LayoutEngineRun.NormalSizePt);

    /// <summary>
    /// The synthetic grid: every column <paramref name="widthChars"/> wide, every row a stated 20 pt, with
    /// at most one of each hidden.
    /// </summary>
    private static Sheet Sheet(double widthChars = 10.7109375, int hiddenColumn = 0, int hiddenRow = 0)
    {
        List<ColumnSpan> columns =
            [new ColumnSpan(1, 40, widthChars, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0)];

        if (hiddenColumn > 0)
        {
            columns.Add(new ColumnSpan(
                hiddenColumn,
                hiddenColumn,
                widthChars,
                Hidden: true,
                CustomWidth: true,
                StyleXf: null,
                OutlineLevel: 0));
        }

        List<Row> rows = hiddenRow > 0
            ? [new Row(hiddenRow, 20.0, Hidden: true, CustomHeight: false, StyleXf: 0, CustomFormat: false, OutlineLevel: 0, Cells: [])]
            : [];

        return TestSheets.Of(rows) with
        {
            Format = new SheetFormat(20.0, CustomHeight: true, null, null, ZeroHeight: false),
            Columns = columns,
        };
    }
}
