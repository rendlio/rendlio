using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// FS-03 §12's <b>layer 3</b> for one sheet: "Cell fills, row-major over the page slice (incl.
/// merged-union fills)."
/// </summary>
/// <remarks>
/// <para>
/// <b>One <c>fillRect</c> per painting cell, and the colour is FS-01 §6.2's effective fill.</b> The
/// style index is the full ladder — the cell's own <c>@s</c>, else a <c>row</c> with
/// <c>@customFormat</c>, else a covering <c>cols/col/@style</c> — because selecting a whole column
/// in Excel and giving it a fill writes no <c>c</c> element at all, so a pass that walked only
/// stated cells would drop every fill a styled column declares. <see cref="SheetFills"/> is that
/// resolution, and §7's suppression rule (b) asks the same type the same question — so a suppressed
/// gridline and a painted fill are the same cell by construction rather than by agreement. The
/// construction is <b>purity, not a shared instance</b>: this layer and <see cref="GridlineLayer"/>
/// each build their own <see cref="SheetFills"/> over the same (sheet, styles), which is a pure
/// function of them, so the two cannot diverge while there is one definition of "effective fill" to
/// diverge from. One resolver handed to both would save a ladder memo per sheet and is worth doing
/// if that memo ever matters; it would not make the property any more true than it is.
/// </para>
/// <para>
/// <b>The walk is dense over the slice, and that is the difference from layer 6.</b> §8's cell pass
/// draws content, which only a stated cell has; a fill has no such requirement, so every column of
/// every row of the slice is asked. Hidden entries are 0 pt (§2.4, §3.1) and are skipped before the
/// style table is consulted — a zero-extent rect is ink nowhere and an op FS-08 §7 would carry for
/// nothing.
/// </para>
/// <para>
/// <b>Scoped to the page slice — FS-03 <b>OPEN-30</b>, as the row stands.</b> §12's line 3 says
/// "over the page slice" and <see cref="PageSlice"/>'s <c>R1..R2</c>/<c>C1..C2</c> exclude §6.1's
/// repeated title band by construction, so a title cell's fill does not repeat with the band's text
/// on pages 2+. That row is open on whether the body layers other than 6 should be widened to the
/// union of the band and the slice, it names this assembly's child as the one that "implements
/// whichever is ruled and cites this row", and nothing has been ruled — so what ships is §12's line
/// 3 verbatim. Widening it here would be the inference the project forbids, and would contradict
/// §9.3 step 1's stated grid dimensions for a layer that has to agree with this one edge for edge.
/// No report entry: the W3xxx table has no code for it and adding one is an FS change
/// (<b>OPEN-17</b>'s disposition).
/// </para>
/// <para>
/// <b>§8.9's union, drawn once, from the same rectangle layer 6 uses.</b> "The anchor's effective
/// fill paints the whole union rect" — so every member of a range, the anchor included, is skipped
/// by the cell walk and the range is painted once over
/// <see cref="MergePlacement.UnionRect"/>, the rect <see cref="MergeLayout"/> exposed for this
/// layer. A range is painted by a page when it intersects that page's slice, which is the same
/// scope the individual cells take; the clip a range crossing a page boundary owes
/// (<see cref="MergePlacement.PaintLimit"/>) is applied to the rect directly rather than through a
/// <c>save</c>/<c>clipRect</c>/<c>restore</c> wrapper, because the intersection of two rectangles is
/// a rectangle and §8.10's wrapper is text-only ("the wrapper is text-only … it reaches nothing else
/// in §12's layer 6").
/// </para>
/// <para>
/// <b>Order, stated to the tie.</b> Rows ascend, and within a row columns ascend; a merged range
/// takes the place of its first drawn member, so the range whose <see cref="MergePlacement.FirstDrawnRow"/>
/// is this row is emitted where a cell at its <see cref="MergePlacement.FirstDrawnColumn"/> would
/// have been, and two ranges reaching one row and column are ordered by their own top-left corner
/// (<see cref="MergeLayout.Page"/>'s total order). Nothing here depends on hash order, dictionary
/// order or the order the file happened to list <c>mergeCell</c> elements in.
/// </para>
/// <para>
/// <b>A rule's fill is painted here, in the cell's own place.</b> FS-04 §7 composes a cell's background
/// as "base or CF-claimed" in one op, and <see cref="SheetFills"/> answers with the composed colour —
/// so a cell is painted once whichever of the two it is, and §12's layer 4 holds what lies over a fill
/// (<see cref="ConditionalFormatLayer"/>).
/// </para>
/// <para>
/// <b>No feature id and no report entry of its own.</b> The layer paints what FS-01 §6.5 resolved;
/// which <c>fills/fill</c> records are faithful and which are the M1 approximation is decided and
/// recorded by the reader that built them (<c>Rendlio.Ooxml.FillReader</c>: <b>W2003</b>,
/// <b>W2004</b>, and an <c>approximated</c> occurrence of <c>F-STY-fills-pattern</c> /
/// <c>F-STY-fills-gradient</c> once per selectable record). FS-03's registry has no fill row of its
/// own and its W3xxx table no fill code, and inventing either would be an FS change rather than an
/// implementation choice. Described rather than named: spelling the absent id would trip
/// <c>gen-features</c>' <b>REG001</b> reference scan, whose only escape hatch is a marker
/// <c>docs/FEATURE-REGISTRY-TOOLING.md</c> §6.4 calls "a red flag" in a <c>.cs</c> file.
/// </para>
/// <para>Pure over (sheet, styles, page): no clock, no culture, no randomness (FS-00 §3 R3/R4).</para>
/// </remarks>
internal sealed class CellFillLayer
{
    /// <summary>How far a fill runs under the cells to its right and below it, in points on the page.</summary>
    /// <remarks>
    /// Excel's own fills do (measured, build 16.0.20625: every one is 0.12 pt wider and higher than the
    /// distance to the next cell). Fills that only meet leave a line of the paper's colour between two
    /// cells wherever the joint is not on a whole pixel, and a table of one colour is ruled with them.
    /// </remarks>
    internal const double OverlapPt = 0.12;

    private readonly SheetFills _fills;
    private readonly MergeIndex _merges;

    /// <summary>Builds the layer over one sheet.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="styles">The workbook's style table (FS-01 §6).</param>
    /// <param name="merges">The sheet's §8.9 membership index, so a member is not painted twice.</param>
    /// <param name="facets">
    /// What the sheet's conditional formatting decided per cell; <see langword="null"/> for a sheet
    /// that states none.
    /// </param>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    internal CellFillLayer(Sheet sheet, StyleTable styles, MergeIndex merges, ICellFacets? facets = null)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(merges);

        _fills = new SheetFills(sheet, styles, facets);
        _merges = merges;
    }

    /// <summary>The layer-3 ops of one page, in paint order.</summary>
    /// <param name="page">The page, as §6.5 placed it.</param>
    /// <param name="frame">The page's shared sheet-space geometry.</param>
    /// <returns>The ops; empty for a page no cell of which paints a fill.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal IReadOnlyList<IrOp> Page(PagePlacement page, PageFrame frame)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(frame);

        PageSlice slice = page.Slice;
        List<MergePlacement> merges = InSlice(frame.Merges, slice);
        List<IrOp> ops = [];
        int nextMerge = 0;

        for (int row = slice.R1; row <= slice.R2; row++)
        {
            int column = slice.C1;

            // The merged ranges this row reaches, interleaved into the cell walk at their first
            // drawn column so that the layer's op order is §12's row-major order over the slice.
            while (nextMerge < merges.Count && Math.Max(merges[nextMerge].FirstDrawnRow, slice.R1) <= row)
            {
                MergePlacement placement = merges[nextMerge++];
                int at = Math.Clamp(placement.FirstDrawnColumn, slice.C1, slice.C2);
                Cells(row, column, at - 1, page, frame, ops);

                // The range's own columns are its members' and are skipped by the walk below
                // (MergeIndex.Covering), so the cursor moves to the range's place and no further.
                column = Math.Max(column, at);
                Merge(placement, page, ops);
            }

            Cells(row, column, slice.C2, page, frame, ops);
        }

        return ops;
    }

    /// <summary>
    /// The ranges this page's <em>slice</em> draws, in the order §12's row-major walk over the slice
    /// reaches them.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Two things the page's own list cannot state for this layer.</b>
    /// <see cref="MergeLayout.Page"/> answers with every range the page draws part of, ordered by the
    /// first row and column of it the <em>page</em> draws — and the page draws §6.1's repeated title
    /// band, which this layer does not (OPEN-30, above). So a range whose members are all in that
    /// band is dropped here, and a range that reaches both is ordered by where the <em>slice</em>
    /// first reaches it rather than by where the band does.
    /// </para>
    /// <para>
    /// The order is total: clamped row, then clamped column, then the range's own top-left corner —
    /// the same last resort <see cref="MergeLayout.Page"/> carries, and for the same reason. A stable
    /// sort over a list that already ascends by the unclamped key would leave two ranges clamped onto
    /// one row in band order rather than in column order, which is a difference a golden sees.
    /// </para>
    /// </remarks>
    private static List<MergePlacement> InSlice(IReadOnlyList<MergePlacement> merges, PageSlice slice)
    {
        List<MergePlacement> drawn = [];
        foreach (MergePlacement placement in merges)
        {
            CellRange range = placement.Merge;
            if (range.From.Row1 <= slice.R2
                && range.To.Row1 >= slice.R1
                && range.From.Col1 <= slice.C2
                && range.To.Col1 >= slice.C1)
            {
                drawn.Add(placement);
            }
        }

        drawn.Sort((left, right) =>
        {
            int order = Math.Max(left.FirstDrawnRow, slice.R1).CompareTo(Math.Max(right.FirstDrawnRow, slice.R1));
            if (order != 0)
            {
                return order;
            }

            order = Math.Clamp(left.FirstDrawnColumn, slice.C1, slice.C2)
                .CompareTo(Math.Clamp(right.FirstDrawnColumn, slice.C1, slice.C2));
            if (order != 0)
            {
                return order;
            }

            order = left.Merge.From.Row1.CompareTo(right.Merge.From.Row1);
            return order != 0 ? order : left.Merge.From.Col1.CompareTo(right.Merge.From.Col1);
        });

        return drawn;
    }

    /// <summary>One run of a row's own cells, left to right, merged members skipped.</summary>
    private void Cells(
        int row,
        int first,
        int last,
        PagePlacement page,
        PageFrame frame,
        List<IrOp> ops)
    {
        if (!frame.Rows.TryLocate(row, out double rowY, out double height, out _) || height <= 0.0)
        {
            return;
        }

        for (int column = first; column <= last; column++)
        {
            if (!frame.Columns.TryLocate(column, out double columnX, out double width, out _) || width <= 0.0)
            {
                continue;
            }

            // §8.9: every member of a range — the anchor included — is painted once, over the union
            // rect, by the merge walk. A member reached here would be a second rect at its own cell.
            if (_merges.Covering(row, column) is not null)
            {
                continue;
            }

            if (_fills.ColorAt(new CellRef(row, column)) is not Rgba color)
            {
                continue;
            }

            ops.Add(Fill(new IrRect(columnX, rowY, width, height), color, page));
        }
    }

    /// <summary>§8.9's union rect under the anchor's effective fill, clipped to this page's slice.</summary>
    /// <remarks>
    /// The anchor supplies the fill, as it supplies the content: "content, alignment, wrap, rotation
    /// come from the top-left anchor cell only" and "the anchor's effective fill paints the whole
    /// union rect". A range whose anchor is off this page still paints — §8.9 lays the range out once
    /// in sheet space and every page draws its part — so the anchor is asked by reference and not
    /// through the page's own walk.
    /// </remarks>
    private void Merge(MergePlacement placement, PagePlacement page, List<IrOp> ops)
    {
        if (_fills.ColorAt(placement.Merge.From) is not Rgba color)
        {
            return;
        }

        IrRect rect = placement.UnionRect;
        if (placement.PaintLimit is IrRect limit)
        {
            // §8.9's "every page draws it clipped to that page's slice". PaintLimit is in coordinates
            // local to the union's top-left corner, so it is lifted into the block's space before the
            // two rectangles meet; the meet of two rectangles is a rectangle, which is why this layer
            // needs none of §8.10's wrapper machinery.
            rect = Intersect(
                rect,
                new IrRect(rect.X + limit.X, rect.Y + limit.Y, limit.W, limit.H));
        }

        if (rect.W <= 0.0 || rect.H <= 0.0)
        {
            return;
        }

        ops.Add(Fill(rect, color, page));
    }

    /// <summary>The meet of two rectangles, empty (zero-extent) when they do not overlap.</summary>
    private static IrRect Intersect(IrRect first, IrRect second)
    {
        double x = Math.Max(first.X, second.X);
        double y = Math.Max(first.Y, second.Y);
        double right = Math.Min(first.X + first.W, second.X + second.W);
        double bottom = Math.Min(first.Y + first.H, second.Y + second.H);

        return new IrRect(x, y, Math.Max(0.0, right - x), Math.Max(0.0, bottom - y));
    }

    /// <summary>
    /// A block-space rect at the page: §6.5's origin plus §5.3's scale, applied once, and
    /// <see cref="OverlapPt"/> further to the right and down.
    /// </summary>
    private static IrFillRectOp Fill(IrRect rect, Rgba color, PagePlacement page)
    {
        double scale = page.ScaleFactor;
        return new IrFillRectOp(
            new IrRect(
                page.OriginXPt + (scale * rect.X),
                page.OriginYPt + (scale * rect.Y),
                (scale * rect.W) + OverlapPt,
                (scale * rect.H) + OverlapPt),
            color.Value);
    }
}
