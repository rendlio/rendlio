using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §14 over a sheet whose grid is shorter or narrower than the frame anchored on it — the
/// case <see cref="SheetAxisMetrics"/>'s two clamps meet from the wrong side.
/// </summary>
/// <remarks>
/// <para>
/// <b>The clamp and the collapse are different facts and the arithmetic cannot tell them apart.</b>
/// <see cref="AnchorGeometry.Cells"/> documents two rules that agree on every ordinary sheet and
/// disagree here. The first is that a hidden column or row has no place for a frame to stand in, so a
/// zero-width column and a zero-height row are covered by nothing at all. The second is the clamp: "a frame hanging past it covers the last column and
/// row and nothing beyond", written for a frame genuinely off the sheet. A sheet whose axis has
/// little or no extent puts an ordinary frame past the end of that axis <em>at the origin</em>, and
/// the clamp answers first — so a picture at the sheet's top-left is reported as covering XFD, or
/// row 1 048 576, where it is not.
/// </para>
/// <para>
/// <b>Both shapes are what the reader really produces.</b> A single
/// <c>&lt;col min="1" max="16384" hidden="1"/&gt;</c> — what Excel writes when every column is
/// hidden — is one <see cref="ColumnSpan"/>, and <c>SheetGridBuilder.ColumnMetric</c> gives each of
/// its columns 0 pt. <c>sheetFormatPr/@zeroHeight</c> is read by
/// <c>WorksheetReader</c> into <see cref="SheetFormat.ZeroHeight"/>, and
/// <see cref="SheetAxisMetrics"/>'s own gap-run rule then gives every row with no entry of its own
/// 0 pt — so a sheet stating two rows is 30 pt tall in total and any picture taller than that hangs
/// off the bottom of the whole sheet.
/// </para>
/// <para>
/// <b>What the first three assert, and what they leave open.</b> When they were written neither
/// FS-03 §4.2(e) nor §14 stated an answer for a collapsed axis. The silence is now FS-03
/// <b>OPEN-52</b> — implemented as "the clamps name the outermost column that has width and row
/// that has height, and an axis with no extent at all is covered by nothing" — and these three
/// still pin none of it: a contribution of <see langword="null"/>, of the first cell, or of the
/// last cell that has any extent all pass, so they survive that row being answered the other way.
/// What fails is only the reading that cannot be right —
/// that a frame at the sheet origin begins at the <em>last</em> addressable index.
/// </para>
/// <para>
/// <b>The five that follow pin the arm OPEN-52 records</b>, a branch each: the far clamp on both
/// axes, the near clamp where a hidden column <c>A</c> or row 1 separates the two readings, the axis
/// that has nothing to clamp to, and the printed extent §4.2(e) then produces — against the same
/// sheet with its frame taken off, which is the answer this clause had before it was wired.
/// </para>
/// </remarks>
public sealed class AnchorGeometryCollapsedAxisTests
{
    /// <summary>A 100 pt square at the sheet's top-left corner, stated absolutely.</summary>
    private static readonly DrawingFrame OriginFrame = new(
        DrawingFrameKind.Picture,
        GraphicFrameContent.None,
        new DrawingAnchor(
            DrawingAnchorKind.Absolute,
            From: null,
            To: null,
            new EmuVector(0L, 0L),
            new EmuVector(100L * 12700L, 100L * 12700L)),
        "Picture 1",
        Hidden: false,
        ChartPartName: null,
        ImagePartName: null,
        PictureSource.None,
        Content: null,
        PrintsWithSheet: true);

    /// <summary>
    /// A frame at the left edge of a sheet with every column hidden does not begin in the last
    /// addressable column.
    /// </summary>
    [Fact]
    public void A_frame_at_the_left_edge_of_an_all_hidden_grid_does_not_start_at_XFD()
    {
        SheetAxisMetrics metrics = Metrics(AllColumnsHidden());

        CellRange? covered = AnchorGeometry.Cells(new IrRect(0.0, 0.0, 100.0, 100.0), metrics);

        if (covered is { } cells)
        {
            cells.From.Col1.ShouldBe(
                1,
                "the frame's left edge is the sheet's left edge, so whatever column it covers first "
                + "is the first one — not XFD, which it overlaps by zero points");
            cells.To.Col1.ShouldBeLessThan(CellRef.MaxColumn);
        }
    }

    /// <summary>
    /// A frame taller than the whole of a <c>zeroHeight</c> sheet does not begin in the last
    /// addressable row.
    /// </summary>
    [Fact]
    public void A_frame_taller_than_a_zero_height_sheet_does_not_start_at_the_last_row()
    {
        SheetAxisMetrics metrics = Metrics(ZeroHeightSheet());

        CellRange? covered = AnchorGeometry.Cells(new IrRect(0.0, 0.0, 100.0, 100.0), metrics);

        if (covered is { } cells)
        {
            cells.From.Row1.ShouldBe(
                1,
                "the frame's top edge is the sheet's top edge, so the first row it covers is row 1");
            cells.To.Row1.ShouldBeLessThan(CellRef.MaxRow);
        }
    }

    /// <summary>
    /// The same sheet through §4.2 and §6 — the extent the engine prints and the rectangle the
    /// compat report names.
    /// </summary>
    /// <remarks>
    /// The A/B is the same sheet with its one frame removed, which is what §4.2(e) contributed
    /// before this clause was wired: <c>A1:A2</c>. §4.2(e) may legitimately widen that — a 100 pt
    /// square is wider than one default column — but it may not turn a two-row sheet into a
    /// 1 048 576-row one, and <c>F-LAY-used-range</c>'s location is a shipped field of FS-09's
    /// report rather than an internal number.
    /// </remarks>
    [Fact]
    public void The_used_range_a_frame_produces_on_a_zero_height_sheet_is_not_the_whole_sheet()
    {
        ReportBuilder report = LayoutReport.Builder();
        SheetPages pages = Paginate(ZeroHeightSheet(), report);

        CellRange used = pages.Regions.Areas.ShouldHaveSingleItem();
        used.From.ShouldBe(new CellRef(1, 1));
        used.To.Row1.ShouldBeLessThan(CellRef.MaxRow);

        FeatureEntry entry = LayoutReport.Seal(report)
            .Feature(Features.F_LAY_UsedRange, FeatureStatus.Rendered)
            .ShouldNotBeNull();

        entry.Locations.ShouldHaveSingleItem().Ref
            .ShouldNotBe("A1:C1048576", "the report names the extent the engine actually printed");
    }

    /// <summary>
    /// <see cref="SheetAxisMetrics"/> and <see cref="SheetGridBuilder"/> are two implementations of
    /// FS-03 §2 and §3.1, and they have to agree column for column and row for row.
    /// </summary>
    /// <remarks>
    /// <see cref="SheetPaginator"/> states the claim — the Normal face it hands the seam is "the
    /// same one §2.1's MDW is taken from below, which is what makes the rectangle a frame covers
    /// agree with the columns the grid will then be built from" — and nothing asserted it. A drift
    /// of one pixel in the MDW, or a different reading of <c>@customHeight</c>, would place every
    /// frame against a grid the page is not built from, and no fixture would see it: the two
    /// answers only ever meet at a cell address, which rounds the disagreement away until it
    /// crosses a boundary.
    /// </remarks>
    [Fact]
    public void The_metrics_a_frame_is_placed_against_are_the_grid_the_page_is_built_from()
    {
        Sheet sheet = TestSheets.Of(
            rows:
            [
                new Row(1, 32.0, Hidden: false, CustomHeight: true, StyleXf: 0, CustomFormat: false, OutlineLevel: 0, Cells: []),
                new Row(2, null, Hidden: true, CustomHeight: false, StyleXf: 0, CustomFormat: false, OutlineLevel: 0, Cells: []),
                new Row(5, 9.5, Hidden: false, CustomHeight: true, StyleXf: 0, CustomFormat: false, OutlineLevel: 0, Cells: []),
            ],
            columns:
            [
                new ColumnSpan(1, 3, 18.25, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0),
                new ColumnSpan(4, 4, 12.0, Hidden: true, CustomWidth: true, StyleXf: null, OutlineLevel: 0),
                new ColumnSpan(6, 8, 0.0, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0),
            ]);

        var range = new CellRange(new CellRef(1, 1), new CellRef(9, 9));
        SheetGrid grid = SheetGridBuilder.Build(
            sheet,
            range,
            LayoutEngineRun.NormalFace,
            LayoutEngineRun.NormalSizePt,
            LayoutReport.Builder());
        SheetAxisMetrics metrics = Metrics(sheet);

        for (int index = 0; index < grid.Cols.Count; index++)
        {
            int column = range.From.Col1 + index;
            (metrics.ColumnOffsetPt(column + 1) - metrics.ColumnOffsetPt(column))
                .ShouldBe(grid.Cols[index].WidthPt, 1e-9, "column " + column);
        }

        for (int index = 0; index < grid.Rows.Count; index++)
        {
            int row = range.From.Row1 + index;
            (metrics.RowOffsetPt(row + 1) - metrics.RowOffsetPt(row))
                .ShouldBe(grid.Rows[index].HeightPt, 1e-9, "row " + row);
        }
    }

    /// <summary>
    /// FS-03 §14: an offset ends where its column or its row does, whichever corner states it, and in a hidden
    /// one it is nothing.
    /// </summary>
    /// <param name="column">The column of both corners' cell, from 1.</param>
    /// <param name="offset">The offset both corners state on both axes, in points.</param>
    /// <param name="x">How much of it counts across, in points; -1 for the whole width of the column.</param>
    [Theory]
    [InlineData(1, 5.0, 5.0)]
    [InlineData(1, 5_000.0, -1.0)]
    [InlineData(4, 5.0, 0.0)]
    [InlineData(CellRef.MaxColumn, 5_000.0, -1.0)]
    [InlineData(int.MaxValue, 5_000.0, -1.0)]
    public void An_offset_ends_at_the_end_of_its_cell(int column, double offset, double x)
    {
        // Columns A to C have a width, D is hidden. Row 3 is as high as any.
        SheetAxisMetrics metrics = Metrics(TestSheets.Of(
            rows: [],
            columns: [new ColumnSpan(4, 4, 12.0, Hidden: true, CustomWidth: true, StyleXf: null, OutlineLevel: 0)]));
        int addressed = Math.Min(column, CellRef.MaxColumn);
        double width = metrics.ColumnOffsetPt(addressed + 1) - metrics.ColumnOffsetPt(addressed);
        double height = metrics.RowOffsetPt(4) - metrics.RowOffsetPt(3);
        var stated = new DrawingAnchorCell(column, (long)(offset * 12_700.0), 3, (long)(offset * 12_700.0));
        var start = new DrawingAnchorCell(1, 0, 1, 0);

        IrRect rect = AnchorGeometry.Rect(
            new DrawingAnchor(DrawingAnchorKind.TwoCell, start, stated, Position: null, Extent: null),
            metrics).ShouldNotBeNull();

        rect.W.ShouldBe(metrics.ColumnOffsetPt(addressed) + (x < 0.0 ? width : x), 1e-6);
        rect.H.ShouldBe(metrics.RowOffsetPt(3) + Math.Min(offset, height), 1e-6);
    }

    /// <summary>
    /// FS-03 OPEN-52's far clamp on the row axis: a frame hanging off the bottom of a
    /// <c>zeroHeight</c> sheet stops at the last row that has height.
    /// </summary>
    /// <remarks>
    /// The frame is 100 pt tall on a sheet about 30 pt tall, so it is past the end of the axis;
    /// row 2 is the last row with any height and row 1 048 576 is the last addressable one, which
    /// is the whole difference between this row and the version of the clamp that shipped.
    /// </remarks>
    [Fact]
    public void A_frame_hanging_off_a_zero_height_sheet_stops_at_the_last_row_with_height()
    {
        CellRange cells = AnchorGeometry.Cells(
            new IrRect(0.0, 0.0, 100.0, 100.0),
            Metrics(ZeroHeightSheet())).ShouldNotBeNull();

        cells.From.Row1.ShouldBe(1);
        cells.To.Row1.ShouldBe(2);
    }

    /// <summary>The same clamp on the column axis, where the sheet's tail columns are hidden.</summary>
    [Fact]
    public void A_frame_hanging_off_a_grid_whose_tail_is_hidden_stops_at_the_last_column_with_width()
    {
        CellRange cells = AnchorGeometry.Cells(
            new IrRect(0.0, 0.0, 1e6, 10.0),
            Metrics(ThreeColumnsThenHidden())).ShouldNotBeNull();

        cells.From.Col1.ShouldBe(1);
        cells.To.Col1.ShouldBe(3);
    }

    /// <summary>
    /// OPEN-52's near clamp: a frame off the near edge starts at the first entry that has extent,
    /// which on a sheet whose column <c>A</c> or row 1 is hidden is the second.
    /// </summary>
    /// <remarks>
    /// A negative <c>xdr:pos</c> is what puts a frame there. The sheet matters: with <c>A</c>
    /// visible the clamped answer is <c>A</c> under either reading, and
    /// <c>AnchorGeometryTests.A_rectangle_covers_the_cells_it_overlaps_with_area</c>'s fourth row
    /// is that case.
    /// </remarks>
    [Fact]
    public void A_frame_off_the_near_edge_starts_at_the_first_entry_with_extent()
    {
        CellRange columns = AnchorGeometry.Cells(
            new IrRect(-100.0, 0.0, 50.0, 10.0),
            Metrics(FirstColumnHidden())).ShouldNotBeNull();

        columns.From.Col1.ShouldBe(2);
        columns.To.Col1.ShouldBe(2);

        CellRange rows = AnchorGeometry.Cells(
            new IrRect(0.0, -100.0, 10.0, 50.0),
            Metrics(FirstRowHidden())).ShouldNotBeNull();

        rows.From.Row1.ShouldBe(2);
        rows.To.Row1.ShouldBe(2);
    }

    /// <summary>
    /// OPEN-52's other arm: an axis no entry of which has any extent offers no cell to clamp to,
    /// and the frame covers none.
    /// </summary>
    /// <remarks>
    /// Both axes, because the two are separate branches over separate structures — a prefix sum
    /// over 16 384 columns and a list of row runs — and a sheet reaches each of them by a different
    /// attribute.
    /// </remarks>
    [Fact]
    public void A_frame_on_an_axis_with_no_extent_at_all_covers_nothing()
    {
        var rect = new IrRect(0.0, 0.0, 100.0, 100.0);

        AnchorGeometry.Cells(rect, Metrics(AllColumnsHidden())).ShouldBeNull();
        AnchorGeometry.Cells(rect, Metrics(ZeroHeightSheet() with { Rows = [] })).ShouldBeNull();
    }

    /// <summary>
    /// The same sheet through §4.2(e): a frame that covers no cell extends nothing, so the printed
    /// extent is the one the sheet has with no frame on it at all — which for this sheet is no
    /// extent at all, because §4.2 does not print a rectangle with no column left in it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The control arm is what makes this a claim about the clause rather than about the sheet —
    /// <c>Drawings = []</c> is exactly the state every workbook was in before this branch opened a
    /// drawing part, and <see cref="NoDrawingFacets"/> is its fixed point.
    /// </para>
    /// <para>
    /// <b>This asserted one rectangle, <c>A1:A1</c>, until RE-1455.</b> §4.2's own paragraph on
    /// OPEN-52 already read the rig's arm (i) as "not merely a narrower extent but a sheet with no
    /// printable content, which is this section's own <c>W3021</c>" — and the trimming did not
    /// implement it, so this sheet paginated to one page of nothing. It does not any more, and the
    /// equality above is the part of this test that was ever about §4.2(e).
    /// </para>
    /// <para>
    /// Empty equals empty is a weak claim on its own, so the second half un-hides the columns and
    /// leaves everything else alone: the same frame over the same cell on an axis that HAS extent
    /// does reach past <c>A1</c>. Without it this test would pass with §4.2(e) deleted.
    /// </para>
    /// </remarks>
    [Fact]
    public void The_printed_extent_of_a_grid_with_no_width_is_the_one_it_has_with_no_frame()
    {
        Sheet sheet = AllColumnsHidden();

        SheetPrintRegions anchored = Paginate(sheet, LayoutReport.Builder()).Regions;
        SheetPrintRegions control = Paginate(sheet with { Drawings = [] }, LayoutReport.Builder()).Regions;

        anchored.Areas.ShouldBe(control.Areas);
        anchored.Areas.ShouldBeEmpty("§4.2 prints no rectangle whose every column is hidden");

        // The same frame on the same cell, with the one span that hid every column removed. The
        // rectangle is PINNED rather than merely differenced from A1:A1: a ShouldNotBe passes for
        // every rectangle but one, so it would guard the empty-equals-empty vacuity above and
        // nothing else. Over the default grid the 100 pt square at the origin reaches into column
        // B and row 7, and that is what §4.2(e) unions with the one cell at A1.
        SheetPrintRegions withWidth = Paginate(sheet with { Columns = [] }, LayoutReport.Builder()).Regions;
        withWidth.Areas.ShouldHaveSingleItem().ShouldBe(TestSheets.Range("A1", "B7"));
    }

    /// <summary>Every column hidden by one span, which is the one element Excel writes for it.</summary>
    private static Sheet AllColumnsHidden() => TestSheets.Of(
        rows: [TestSheets.PlainRow(1, TestSheets.Text("A1", "x"))],
        columns:
        [
            new ColumnSpan(
                1,
                CellRef.MaxColumn,
                WidthChars: null,
                Hidden: true,
                CustomWidth: false,
                StyleXf: null,
                OutlineLevel: 0),
        ]) with
    { Drawings = [OriginFrame] };

    /// <summary>
    /// Two stated rows on a sheet whose <c>sheetFormatPr/@zeroHeight</c> hides every other one, so
    /// the whole sheet is about 30 pt tall and a 100 pt frame hangs off the bottom of it.
    /// </summary>
    private static Sheet ZeroHeightSheet() => TestSheets.Of(
        rows:
        [
            TestSheets.PlainRow(1, TestSheets.Text("A1", "x")),
            TestSheets.PlainRow(2, TestSheets.Text("A2", "y")),
        ]) with
    {
        Format = new SheetFormat(
            DefaultRowHeightPt: null,
            CustomHeight: false,
            BaseColumnWidth: null,
            DefaultColumnWidthChars: null,
            ZeroHeight: true),
        Drawings = [OriginFrame],
    };

    /// <summary>Three columns with width, and every column after them hidden.</summary>
    private static Sheet ThreeColumnsThenHidden() => TestSheets.Of(
        rows: [TestSheets.PlainRow(1, TestSheets.Text("A1", "x"))],
        columns:
        [
            new ColumnSpan(1, 3, 10.0, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0),
            new ColumnSpan(
                4,
                CellRef.MaxColumn,
                WidthChars: null,
                Hidden: true,
                CustomWidth: false,
                StyleXf: null,
                OutlineLevel: 0),
        ]);

    /// <summary>Row 1 hidden; every other row at the sheet default.</summary>
    private static Sheet FirstRowHidden() => TestSheets.Of(
        rows:
        [
            new Row(
                1,
                HeightPt: null,
                Hidden: true,
                CustomHeight: false,
                StyleXf: 0,
                CustomFormat: false,
                OutlineLevel: 0,
                Cells: []),
        ]);

    /// <summary>Column <c>A</c> hidden; every other column at the sheet default.</summary>
    private static Sheet FirstColumnHidden() => TestSheets.Of(
        rows: [TestSheets.PlainRow(1, TestSheets.Text("A1", "x"))],
        columns:
        [
            new ColumnSpan(
                1,
                1,
                WidthChars: null,
                Hidden: true,
                CustomWidth: false,
                StyleXf: null,
                OutlineLevel: 0),
        ]);

    private static SheetAxisMetrics Metrics(Sheet sheet) =>
        SheetAxisMetrics.For(sheet, LayoutEngineRun.NormalFace, LayoutEngineRun.NormalSizePt);

    private static SheetPages Paginate(Sheet sheet, ReportBuilder report) => SheetPaginator.Paginate(
        sheet,
        [],
        LayoutFixtures.Styles(),
        LayoutEngineRun.NormalFace,
        LayoutEngineRun.NormalSizePt,
        report,
        LayoutReport.Budget(),
        LayoutReport.Grids(),
        NoAutoHeightCells.Instance);
}
