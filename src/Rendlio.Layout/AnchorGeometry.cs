using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Text;

namespace Rendlio.Layout;

/// <summary>
/// FS-03 <b>§14</b> — the anchor → page-rectangle maths, and the cells that rectangle covers.
/// </summary>
/// <remarks>
/// <para>
/// All results are in points, top-left origin; EMU conversion is <c>pt = emu / 12700.0</c>
/// (FS-00 §6). The grid it measures against is <see cref="SheetAxisMetrics"/> — §2's and §3's
/// cumulative offsets over the whole sheet — because two of the three anchor kinds place a frame
/// by distance rather than by cell.
/// </para>
/// <para>
/// <b>What it does not do.</b> §14's last bullet maps <c>frameRect</c> "through pagination (§6) to
/// page coordinates", paints it in layer 7 of §12 and clips it to the page's own content block.
/// None of that is here — it is <see cref="DrawingLayer"/>'s — and the split is the section's own:
/// this type
/// answers "where is the frame on the sheet", which is what both of §14's consumers start from.
/// §4.2(e) asks it at §3.1's base heights and stops at <see cref="Cells"/>; the page mapping asks
/// it at the paginated grid's grown ones (FS-03 ~~OPEN-51~~) and carries the rectangle on. The
/// difference between the two is one argument to <see cref="SheetAxisMetrics.For"/> and nothing
/// here. <c>@editAs</c> is not read at all — <see cref="DrawingAnchor"/> carries no member for it,
/// for the reason §14 gives.
/// </para>
/// </remarks>
internal static class AnchorGeometry
{
    /// <summary>How far two edges may lie apart and still be one: a millionth of a point.</summary>
    private const double Hairline = 1e-6;

    /// <summary>FS-00 §6: English Metric Units per point.</summary>
    internal const double EmuPerPoint = 12700.0;

    /// <summary>
    /// §14's <c>frameRect</c> for one anchor, in points from the sheet's top-left corner.
    /// </summary>
    /// <param name="anchor">The anchor, as the file states it.</param>
    /// <param name="metrics">The sheet's cumulative column and row offsets.</param>
    /// <returns>
    /// The rectangle, or <see langword="null"/> when the anchor does not state the elements its
    /// own kind is defined by — a <c>xdr:oneCellAnchor</c> without an <c>xdr:ext</c>, a
    /// <c>xdr:twoCellAnchor</c> missing a corner, an <c>xdr:absoluteAnchor</c> without a
    /// <c>xdr:pos</c> or an <c>xdr:ext</c>. §14 states the maths over elements that are present
    /// and defines no rectangle for one that is not; substituting a zero would put a frame at the
    /// sheet origin, which is a position the file never gave it.
    /// </returns>
    /// <exception cref="ArgumentNullException">Any argument is <see langword="null"/>.</exception>
    internal static IrRect? Rect(DrawingAnchor anchor, SheetAxisMetrics metrics)
    {
        ArgumentNullException.ThrowIfNull(anchor);
        ArgumentNullException.ThrowIfNull(metrics);

        switch (anchor.Kind)
        {
            case DrawingAnchorKind.OneCell when anchor is { From: { } from, Extent: { } ext }:
                {
                    // "top-left corner = (colX(from.col) + from.colOff/12700, rowY(from.row) +
                    // from.rowOff/12700) …; size = xdr:ext @cx/@cy / 12700."
                    (double x, double y) = Corner(from, metrics);
                    return Normalised(x, y, Points(ext.XEmu), Points(ext.YEmu));
                }

            case DrawingAnchorKind.TwoCell when anchor is { From: { } from, To: { } to }:
                {
                    // "both corners resolved as above from xdr:from/xdr:to; the rect is their bounding
                    // box (its size therefore tracks row/column sizing)."
                    (double x0, double y0) = Corner(from, metrics);
                    (double x1, double y1) = Corner(to, metrics);
                    return Normalised(x0, y0, x1 - x0, y1 - y0);
                }

            case DrawingAnchorKind.Absolute:
                return AbsoluteRect(anchor);

            default:
                return null;
        }
    }

    /// <summary>
    /// §14's third bullet alone: an <c>xdr:absoluteAnchor</c>'s rectangle, which needs no grid.
    /// </summary>
    /// <param name="anchor">The anchor, as the file states it.</param>
    /// <returns>
    /// The rectangle, or <see langword="null"/> for an anchor of another kind and for an
    /// <c>xdr:absoluteAnchor</c> without both its <c>xdr:pos</c> and its <c>xdr:ext</c>.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="anchor"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// A chartsheet's page is the caller that has no grid to hand <see cref="Rect"/> (FS-03 §4.3): a
    /// chartsheet has no cells, its frame is the one kind of anchor Excel writes there, and the
    /// rectangle is the drawing's own absolute space, which §4.3 maps onto the printable body.
    /// </remarks>
    internal static IrRect? AbsoluteRect(DrawingAnchor anchor)
    {
        ArgumentNullException.ThrowIfNull(anchor);

        // "xdr:pos and xdr:ext taken directly (EMU/12700), relative to the sheet origin."
        return anchor is { Kind: DrawingAnchorKind.Absolute, Position: { } pos, Extent: { } ext }
            ? Normalised(Points(pos.XEmu), Points(pos.YEmu), Points(ext.XEmu), Points(ext.YEmu))
            : null;
    }

    /// <summary>
    /// Whether an anchor states the elements its own kind is defined by — exactly the anchors
    /// <see cref="Rect"/> answers with a rectangle, asked without a grid.
    /// </summary>
    /// <param name="anchor">The anchor, as the file states it.</param>
    /// <returns>
    /// <see langword="false"/> for a <c>xdr:oneCellAnchor</c> without an <c>xdr:from</c> or an
    /// <c>xdr:ext</c>, a <c>xdr:twoCellAnchor</c> missing a corner, and an
    /// <c>xdr:absoluteAnchor</c> without an <c>xdr:pos</c> or an <c>xdr:ext</c>.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="anchor"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// FS-09 §5's diagnose is the caller: it cuts no page, so it builds no
    /// <see cref="SheetAxisMetrics"/> to hand <see cref="Rect"/>, and whether an anchor states a
    /// rectangle at all is a fact about the markup that no metric changes. <c>AnchorGeometryTests</c>
    /// holds the two members to one answer on every anchor <see cref="Rect"/> refuses and on one it
    /// accepts per kind.
    /// </remarks>
    internal static bool StatesRectangle(DrawingAnchor anchor)
    {
        ArgumentNullException.ThrowIfNull(anchor);

        return anchor.Kind switch
        {
            DrawingAnchorKind.OneCell => anchor is { From: not null, Extent: not null },
            DrawingAnchorKind.TwoCell => anchor is { From: not null, To: not null },
            DrawingAnchorKind.Absolute => anchor is { Position: not null, Extent: not null },
            _ => false,
        };
    }

    /// <summary>
    /// Which sides of an anchor's rectangle its own markup makes nought, whatever the grid is: an
    /// <c>xdr:ext</c> of zero, or two corners in one column at one offset, or in one row at one offset.
    /// </summary>
    /// <param name="anchor">An anchor <see cref="StatesRectangle"/> accepts.</param>
    /// <returns>Whether it states no width, and whether it states no height.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="anchor"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// <b>This is how Excel stores a level or an upright line</b>, and it prints the line (FS-19 §10.1). A
    /// rectangle whose rows or columns are all hidden is another thing: only the grid sees that one, and
    /// Excel prints nothing for it.
    /// </remarks>
    internal static (bool Width, bool Height) FlatSides(DrawingAnchor anchor)
    {
        ArgumentNullException.ThrowIfNull(anchor);

        return anchor switch
        {
            { Kind: DrawingAnchorKind.TwoCell, From: { } from, To: { } to } =>
                (from.Col1 == to.Col1 && from.ColOffsetEmu == to.ColOffsetEmu,
                    from.Row1 == to.Row1 && from.RowOffsetEmu == to.RowOffsetEmu),
            { Kind: DrawingAnchorKind.OneCell or DrawingAnchorKind.Absolute, Extent: { } extent } =>
                (extent.XEmu == 0, extent.YEmu == 0),
            _ => (false, false),
        };
    }

    /// <summary>
    /// The cells a frame counts for — what FS-03 §4.2(e)'s "a drawing anchor rectangle intersects it" is
    /// asked of.
    /// </summary>
    /// <param name="rect">A rectangle in sheet space: <see cref="Rect"/>'s, or its turned bounds.</param>
    /// <param name="metrics">The sheet's cumulative column and row offsets.</param>
    /// <returns>
    /// The rectangle of cells, clamped to the addressable sheet, or <see langword="null"/> for a point, and
    /// on a sheet that has no column of any width or no row of any height for it to stand in.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="metrics"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// <para>
    /// <b>Closed at the far edge, and measured (FS-03 §4.2).</b> A frame that ends exactly where a
    /// column begins counts that column too: a two-cell anchor's <c>xdr:to</c> cell is printed whatever its
    /// offset is, and Excel takes the same cell for a frame that gets there by its size. A level line has a
    /// row and an upright one a column, so each of them extends the printed sheet, whether or not it paints
    /// anything; a point does not.
    /// </para>
    /// <para>
    /// <b>Clamped, not dropped, past the sheet's edges — and clamped to the outermost column and
    /// row that have any extent (FS-03 OPEN-52).</b> §4.1 clamps a rectangle to XFD / 1 048 576 and
    /// this is the same answer: the grid ends there, so a frame hanging past it covers the last column and
    /// row and nothing beyond. The last column and row of a sheet may have no extent of their own, so the
    /// clamp names the last column with width and the last row with height, which on any sheet whose grid
    /// reaches its far edge is XFD and 1 048 576 and nothing else. The distinction is not academic: one
    /// <c>&lt;col min="1" max="16384" hidden="1"/&gt;</c> or one <c>sheetFormatPr/@zeroHeight</c> puts an
    /// <em>ordinary</em> frame past the end of an axis at the sheet origin, and the clamp would then answer
    /// with the last addressable index for a picture in the corner.
    /// </para>
    /// <para>
    /// <b>An axis with no extent at all is covered by nothing</b>: if every column is hidden there is no
    /// column to print, so the frame extends no printed extent. It is still read, still on the model, and
    /// still there for a renderer.
    /// </para>
    /// </remarks>
    internal static CellRange? Cells(IrRect rect, SheetAxisMetrics metrics)
    {
        ArgumentNullException.ThrowIfNull(metrics);

        if ((rect.W <= 0.0 && rect.H <= 0.0) || !double.IsFinite(rect.W) || !double.IsFinite(rect.H))
        {
            return null;
        }

        int firstColumn = metrics.ColumnAt(rect.X + Hairline);
        int firstRow = metrics.RowAt(rect.Y + Hairline);

        if (firstColumn == 0 || firstRow == 0)
        {
            return null;
        }

        // The cell that holds the far edge itself. The step is far below a pixel and far above what adding
        // up a thousand rows loses, so a frame that ends on a boundary is past it and not short of it.
        int lastColumn = Math.Max(firstColumn, metrics.ColumnAt(rect.X + rect.W + Hairline));
        int lastRow = Math.Max(firstRow, metrics.RowAt(rect.Y + rect.H + Hairline));

        return new CellRange(new CellRef(firstRow, firstColumn), new CellRef(lastRow, lastColumn));
    }

    /// <summary>The cells one frame counts for (<see cref="Cells"/>), its turn included.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="metrics">The sheet's cumulative column and row offsets.</param>
    /// <returns>
    /// The cells, or <see langword="null"/> for a frame that is a point or lies over nothing but hidden rows
    /// or columns: Excel does not print it (FS-19 §10.1), and the sheet ends where it would without it.
    /// </returns>
    /// <remarks>A turned frame counts for the cells its corners reach, not for its anchor's (measured).</remarks>
    internal static CellRange? CellsOf(DrawingFrame frame, SheetAxisMetrics metrics)
    {
        if (Rect(frame.Anchor, metrics) is not { } rect)
        {
            return null;
        }

        (bool flatWidth, bool flatHeight) = FlatSides(frame.Anchor);
        return (rect.W <= 0.0 && !flatWidth) || (rect.H <= 0.0 && !flatHeight)
            ? null
            : Cells(TurnedBox.Bounds(rect, ShapeFramePainter.Rotation(frame)), metrics);
    }

    /// <summary>§14's <c>pt = emu / 12700.0</c>.</summary>
    /// <param name="emu">A distance in English Metric Units.</param>
    /// <returns>The same distance in points.</returns>
    internal static double Points(long emu) => emu / EmuPerPoint;

    /// <summary>
    /// One cell-relative corner: the cell's own offset plus the offset into it, on both axes. An offset
    /// that is longer than the column is wide, or the row high, ends where they end (§14).
    /// </summary>
    private static (double X, double Y) Corner(DrawingAnchorCell cell, SheetAxisMetrics metrics)
    {
        // A cell behind the last one begins, and ends, where the sheet ends.
        double right = metrics.ColumnOffsetPt(Math.Min(cell.Col1, CellRef.MaxColumn) + 1);
        double bottom = metrics.RowOffsetPt(Math.Min(cell.Row1, CellRef.MaxRow) + 1);
        return (
            Math.Min(metrics.ColumnOffsetPt(cell.Col1) + Points(cell.ColOffsetEmu), right),
            Math.Min(metrics.RowOffsetPt(cell.Row1) + Points(cell.RowOffsetEmu), bottom));
    }

    /// <summary>
    /// The rectangle with its corners ordered, so a negative extent — a <c>xdr:to</c> above or
    /// left of its <c>xdr:from</c>, an <c>xdr:ext</c> a file wrote negative — is the bounding box
    /// §14 asks for rather than a rectangle nothing can intersect.
    /// </summary>
    private static IrRect Normalised(double x, double y, double width, double height) => new(
        width < 0.0 ? x + width : x,
        height < 0.0 ? y + height : y,
        Math.Abs(width),
        Math.Abs(height));
}

/// <summary>
/// FS-03 §4.2(e)'s contribution to the used range, and to a §4.1 area of whole columns or rows: the cells
/// every drawing anchor on a sheet covers.
/// </summary>
/// <remarks>
/// <para>
/// <b>A seam</b>: §4.2 unions rectangles, so rectangles are the whole of what a clause contributes, and
/// the two implementations are the A/B that shows the clause doing something.
/// <see cref="DrawingAnchorBounds"/> is §14 applied to the sheet's frames;
/// <see cref="NoDrawingFacets"/> is the fixed point a workbook whose drawings were never opened
/// has, which is what every LAY fixture predating this clause asserts against.
/// </para>
/// <para>
/// <b>Why a seam at all, when the frames are on the model.</b> Because the metrics are not: §14
/// resolves an anchor against §2 and §3, and building those needs the Normal face — the one input
/// §4 otherwise never touches. Passing the answer in keeps <see cref="PrintRegions"/> a function of
/// the model and the style table, and keeps the font out of a section that has no other use for it.
/// </para>
/// </remarks>
internal interface IDrawingFacets
{
    /// <summary>
    /// The block of cells each drawing anchor on <paramref name="sheet"/> covers.
    /// </summary>
    /// <param name="sheet">The sheet, as FS-03 §4.2 is working on it.</param>
    /// <returns>
    /// One block per frame that covers a cell, in document order, its corners ordered.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="sheet"/> is <see langword="null"/>.</exception>
    public IReadOnlyList<CellRange> AnchoredBlocks(Sheet sheet);
}

/// <summary>
/// The drawing facets of a workbook whose drawing parts were never opened: none, on every sheet.
/// </summary>
internal sealed class NoDrawingFacets : IDrawingFacets
{
    /// <summary>The shared instance; the type carries no state.</summary>
    internal static NoDrawingFacets Instance { get; } = new();

    private NoDrawingFacets()
    {
    }

    /// <inheritdoc/>
    public IReadOnlyList<CellRange> AnchoredBlocks(Sheet sheet)
    {
        // Guarded even though the answer never depends on it — the argument contract is the
        // interface's, and a null tolerated here would fail inside a real implementation instead.
        ArgumentNullException.ThrowIfNull(sheet);
        return [];
    }
}

/// <summary>
/// FS-03 §4.2(e) over FS-03 §14: every frame of the sheet resolved to a rectangle and mapped to the
/// cells it covers.
/// </summary>
/// <remarks>
/// <para>
/// <b>Hidden frames are left out.</b> <c>xdr:cNvPr/@hidden</c> says Excel does not show the frame,
/// and §14 states no rule for one. What is implemented — a hidden frame covers no cell, so it
/// extends nothing — is recorded as FS-03 <b>OPEN-50</b> with the probe that would settle it.
/// </para>
/// <para>
/// <b>The metrics are built once, lazily, and only for a sheet that has a frame.</b> A sheet
/// anchoring nothing pays nothing at all — no MDW measurement, no prefix sum — which is what keeps
/// this clause off the cost of every workbook that has no drawing in it.
/// </para>
/// </remarks>
/// <param name="normalFace">The Normal cell style's resolved font, for §2.1's MDW.</param>
/// <param name="normalSizePt">The size the Normal font record states, in points.</param>
internal sealed class DrawingAnchorBounds(ResolvedFont normalFace, double normalSizePt) : IDrawingFacets
{
    private readonly ResolvedFont _normalFace = normalFace
        ?? throw new ArgumentNullException(nameof(normalFace));

    /// <inheritdoc/>
    public IReadOnlyList<CellRange> AnchoredBlocks(Sheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);

        SheetAxisMetrics? metrics = null;
        List<CellRange> blocks = [];

        foreach (DrawingFrame frame in sheet.Drawings)
        {
            if (frame.Hidden)
            {
                continue;
            }

            metrics ??= SheetAxisMetrics.For(sheet, _normalFace, normalSizePt);
            if (AnchorGeometry.CellsOf(frame, metrics) is { } cells)
            {
                blocks.Add(cells);
            }
        }

        return blocks;
    }
}
