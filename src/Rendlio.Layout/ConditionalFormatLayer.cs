using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// FS-03 §12's <b>layer 4</b> for one sheet: the data bars and the sparklines, over the cell fills and
/// under the borders and the text.
/// </summary>
/// <remarks>
/// <para><b>What is not here.</b> A rule's fill and a colour scale's colour are the cell's own fill and
/// layer 3 draws them in its place, so that a cell is painted once (<see cref="SheetFills"/>). A rule's
/// border is layer 5's (<see cref="SheetBorders"/>), its icon, font and number format are layer 6's
/// (<see cref="PageContent"/>).</para>
/// <para><b>The walk is layer 3's</b>: dense and row-major over the page slice, a merged range drawn
/// once, from its anchor, over the union of its cells. FS-04 §3 evaluates a merged range at its anchor,
/// and Excel draws neither the bar nor the fill of a rule that covers another member alone.</para>
/// <para>Pure over (sheet, facets, page): no clock, no culture, no randomness (FS-00 §3 R3/R4).</para>
/// </remarks>
internal sealed class ConditionalFormatLayer
{
    private readonly Sheet _sheet;
    private readonly ICellFacets _facets;
    private readonly MergeIndex _merges;
    private readonly Dictionary<CellRef, SparklineCell> _sparklines = [];

    /// <summary>Builds the layer over one sheet.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="facets">What the sheet's rules decided per cell.</param>
    /// <param name="sparklines">The sheet's sparklines that are drawn (<see cref="SparklineLayer.Plan"/>).</param>
    /// <param name="merges">The sheet's §8.9 membership index.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal ConditionalFormatLayer(
        Sheet sheet,
        ICellFacets facets,
        IReadOnlyList<SparklineCell> sparklines,
        MergeIndex merges)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(facets);
        ArgumentNullException.ThrowIfNull(sparklines);
        ArgumentNullException.ThrowIfNull(merges);

        _sheet = sheet;
        _facets = facets;
        _merges = merges;

        // One cell, one sparkline: Excel keeps one per cell, and of two that a file states for one cell
        // the later one is the later statement.
        foreach (SparklineCell sparkline in sparklines)
        {
            _sparklines[sparkline.Host] = sparkline;
        }
    }

    /// <summary>The layer-4 ops of one page, in paint order.</summary>
    /// <param name="page">The page, as §6.5 placed it.</param>
    /// <param name="frame">The page's shared sheet-space geometry.</param>
    /// <returns>The ops; empty for a page with no bar and no sparkline.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal IReadOnlyList<IrOp> Page(PagePlacement page, PageFrame frame)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(frame);

        if (_sparklines.Count == 0 && ReferenceEquals(_facets, NoCellFacets.Instance))
        {
            return [];
        }

        PageSlice slice = page.Slice;
        List<IrOp> ops = [];

        // Every range the slice shows part of, at the first of its cells the slice shows.
        var ranges = new Dictionary<CellRef, MergePlacement>();
        foreach (MergePlacement placement in frame.Merges)
        {
            CellRange merge = placement.Merge;
            if (merge.From.Row1 <= slice.R2 && merge.To.Row1 >= slice.R1
                && merge.From.Col1 <= slice.C2 && merge.To.Col1 >= slice.C1)
            {
                ranges.Add(
                    new CellRef(Math.Max(merge.From.Row1, slice.R1), Math.Max(merge.From.Col1, slice.C1)),
                    placement);
            }
        }

        for (int row = slice.R1; row <= slice.R2; row++)
        {
            bool shown = frame.Rows.TryLocate(row, out double y, out double height, out _) && height > 0.0;

            for (int column = slice.C1; column <= slice.C2; column++)
            {
                var cell = new CellRef(row, column);
                if (_merges.Covering(row, column) is not null)
                {
                    if (ranges.TryGetValue(cell, out MergePlacement? range))
                    {
                        Draw(range, page, ops);
                    }

                    continue;
                }

                if (shown
                    && frame.Columns.TryLocate(column, out double x, out double width, out _)
                    && width > 0.0)
                {
                    Draw(cell, new IrRect(x, y, width, height), page, ops);
                }
            }
        }

        return ops;
    }

    /// <summary>What a merged range shows, cut to the part of it that is on the page.</summary>
    private void Draw(MergePlacement range, PagePlacement page, List<IrOp> ops)
    {
        if (range.PaintLimit is not IrRect limit)
        {
            Draw(range.Merge.From, range.UnionRect, page, ops);
            return;
        }

        List<IrOp> cut = [];
        Draw(range.Merge.From, range.UnionRect, page, cut);
        if (cut.Count > 0)
        {
            ops.Add(new IrSaveOp());
            ops.Add(new IrClipRectOp(
                OnPage(new IrRect(range.XPt + limit.X, range.YPt + limit.Y, limit.W, limit.H), page)));
            ops.AddRange(cut);
            ops.Add(new IrRestoreOp());
        }
    }

    /// <summary>One cell's bar and then its sparkline (FS-04 §9.7), at the page.</summary>
    private void Draw(CellRef cell, IrRect rect, PagePlacement page, List<IrOp> ops)
    {
        if (rect.W <= 0.0 || rect.H <= 0.0)
        {
            return;
        }

        if (_facets.For(_sheet, cell).DataBar is CfDataBarPlan bar)
        {
            ops.AddRange(CfCellPaint.DataBar(OnPage(rect, page), bar, page.ScaleFactor));
        }

        if (_sparklines.TryGetValue(cell, out SparklineCell? sparkline))
        {
            ops.AddRange(SparklinePlot.Build(sparkline.Group, sparkline.Values, rect)
                .Select(op => PageContent.Place(op, page.OriginXPt, page.OriginYPt, page.ScaleFactor)));
        }
    }

    private static IrRect OnPage(IrRect rect, PagePlacement page) => new(
        page.OriginXPt + (page.ScaleFactor * rect.X),
        page.OriginYPt + (page.ScaleFactor * rect.Y),
        page.ScaleFactor * rect.W,
        page.ScaleFactor * rect.H);
}
