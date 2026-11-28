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
/// disagree here. The first is half-open coverage: "a cell spans <c>[left, left + width)</c>" and "a
/// zero-area overlap is not one", from which a zero-width column and a zero-height row are covered
/// by nothing at all. The second is the clamp: "a frame hanging past it covers the last column and
/// row and nothing beyond", written for a frame genuinely off the sheet. A sheet whose axis has
/// little or no extent puts an ordinary frame past the end of that axis <em>at the origin</em>, and
/// the clamp answers first — so a picture at the sheet's top-left is reported as covering XFD, or
/// row 1 048 576, which the half-open rule says it covers zero of.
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
/// <b>What these assert, and what they leave open.</b> Neither FS-03 §4.2(e) nor §14 states an
/// answer for a collapsed axis, so nothing here pins one: a contribution of <see langword="null"/>,
/// of the first cell, or of the last cell that has any extent all pass. What fails is only the
/// reading that cannot be right under the module's own half-open sentence — that a frame at the
/// sheet origin begins at the <em>last</em> addressable index.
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
        ImagePartName: null);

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

    private static SheetAxisMetrics Metrics(Sheet sheet) =>
        SheetAxisMetrics.For(sheet, LayoutEngineRun.NormalFace, LayoutEngineRun.NormalSizePt);

    private static SheetPages Paginate(Sheet sheet, ReportBuilder report) => SheetPaginator.Paginate(
        sheet,
        [],
        LayoutFixtures.Styles(),
        NoConditionalFormatFacets.Instance,
        LayoutEngineRun.NormalFace,
        LayoutEngineRun.NormalSizePt,
        report,
        LayoutReport.Budget(),
        LayoutReport.Grids(),
        NoAutoHeightCells.Instance);
}
