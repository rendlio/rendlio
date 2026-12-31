using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// FS-03 §12's <b>layer 3</b> for one sheet: the fills of the cells a page shows, the repeated title rows and columns
/// among them.
/// </summary>
/// <remarks>
/// <para>
/// <b>The colour is FS-01 §6.2's effective fill</b>: the full ladder, the cell's own <c>@s</c>, else a <c>row</c> with
/// <c>@customFormat</c>, else a covering <c>cols/col/@style</c>, because a whole column that is given a fill in Excel
/// writes no <c>c</c> element at all. <see cref="SheetFills"/> is that resolution, and §7's rule for the gridlines asks
/// the same type the same question. So every visible cell of the page is asked, not only the stated ones. A member of a
/// merged range shows the fill of the range's first cell (§8.9), on the page or not.
/// </para>
/// <para>
/// <b>One colour side by side is one area.</b> Neighbours of one colour are one rectangle, across the columns and then
/// down the rows, wherever they are neighbours on the page: over a hidden row, inside a merged range, and where the
/// repeated band meets the page's own cells. Two rectangles that only touch leave a light line between them on the
/// screen, and Excel's page has none: it paints the neighbours of a row as one rectangle and lets the rows overlap
/// (measured, build 16.0.20625).
/// </para>
/// <para>
/// <b>Order:</b> by the first cell of each area, row by row and from left to right.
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
    /// <param name="merges">The sheet's §8.9 membership index: a member shows its range's fill.</param>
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

        IReadOnlyList<PageEntry> columns = frame.Columns.Shown;
        var colors = new Rgba?[columns.Count];
        List<Area> areas = [];
        List<Area> above = [];
        foreach (PageEntry row in frame.Rows.Shown)
        {
            for (int at = 0; at < colors.Length; at++)
            {
                colors[at] = ColorAt(row.Index, columns[at].Index);
            }

            List<Area> here = [];
            int next = 0;
            for (int from = 0, to; from < colors.Length; from = to)
            {
                to = from + 1;
                while (to < colors.Length && colors[to] == colors[from])
                {
                    to++;
                }

                if (colors[from] is not Rgba paint)
                {
                    continue;
                }

                // The areas of the row above begin from left to right, like the ones of this row.
                while (next < above.Count && above[next].From < from)
                {
                    next++;
                }

                if (next < above.Count && above[next] is var area && area.From == from && area.To == to && area.Color == paint)
                {
                    area.EndPt = row.EndPt;
                    here.Add(area);
                    continue;
                }

                here.Add(new Area(from, to, paint, row.OffsetPt) { EndPt = row.EndPt });
                areas.Add(here[^1]);
            }

            above = here;
        }

        return areas.ConvertAll<IrOp>(area => Fill(
            new IrRect(
                columns[area.From].OffsetPt,
                area.StartPt,
                columns[area.To - 1].EndPt - columns[area.From].OffsetPt,
                area.EndPt - area.StartPt),
            area.Color,
            page));
    }

    /// <summary>The colour a cell shows: its own, or that of the first cell of the range it is in.</summary>
    private Rgba? ColorAt(int row, int column) =>
        _fills.ColorAt(_merges.Covering(row, column)?.From ?? new CellRef(row, column));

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

    /// <summary>Neighbouring cells of one colour.</summary>
    /// <param name="From">The place on the page of its first column.</param>
    /// <param name="To">The place after its last.</param>
    /// <param name="Color">The colour.</param>
    /// <param name="StartPt">Where its first row begins on the page's block.</param>
    private sealed record Area(int From, int To, Rgba Color, double StartPt)
    {
        /// <summary>Where its last row ends.</summary>
        internal double EndPt { get; set; }
    }
}
