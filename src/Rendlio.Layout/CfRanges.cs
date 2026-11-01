using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// What FS-04 asks of a rule's range union: whether it contains a cell (§3 step 3), the rectangle
/// that bounds it (§4's walk), and how to name it in a report location (FS-09 §2).
/// </summary>
internal static class CfRanges
{
    /// <summary>Whether a range contains an address, both corners inclusive.</summary>
    /// <param name="range">The range.</param>
    /// <param name="cell">The address.</param>
    /// <returns>Whether the cell is inside.</returns>
    /// <remarks>
    /// Corners are compared either way round. FS-01 §4.1 calls <see cref="CellRange"/> "inclusive
    /// at both corners" and its reader orders them, but the type is a public struct a consumer can
    /// construct inverted, and a containment test that answered "no" for every cell of an inverted
    /// range would drop a rule silently.
    /// </remarks>
    internal static bool Contains(CellRange range, CellRef cell) =>
        cell.Row1 >= Math.Min(range.From.Row1, range.To.Row1)
        && cell.Row1 <= Math.Max(range.From.Row1, range.To.Row1)
        && cell.Col1 >= Math.Min(range.From.Col1, range.To.Col1)
        && cell.Col1 <= Math.Max(range.From.Col1, range.To.Col1);

    /// <summary>Whether any range of a union contains an address — §3 step 3's test.</summary>
    /// <param name="ranges">The union, in document order.</param>
    /// <param name="cell">The address.</param>
    /// <returns>Whether the cell is inside any of them.</returns>
    internal static bool Contains(IReadOnlyList<CellRange> ranges, CellRef cell)
    {
        for (int at = 0; at < ranges.Count; at++)
        {
            if (Contains(ranges[at], cell))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The smallest rectangle covering a whole range union, or <see langword="null"/> when the rule
    /// states no range at all.
    /// </summary>
    /// <param name="ranges">The union, in document order.</param>
    /// <returns>The rectangle, corners the right way round.</returns>
    /// <remarks>
    /// What bounds FS-04 §4's statistics walk: a cell outside this rectangle is outside every range
    /// of the union, so a walk that starts and stops at its edges reads the cells the union covers
    /// plus the gaps between its rectangles, and never the rest of the sheet. It is a superset of
    /// the union and not the union, so <see cref="Contains(IReadOnlyList{CellRange}, CellRef)"/>
    /// still decides each cell — this only says where to stop looking. Corners are read either way
    /// round, for the reason <see cref="Contains(CellRange, CellRef)"/> compares them that way.
    /// </remarks>
    internal static CellRange? BoundingBox(IReadOnlyList<CellRange> ranges)
    {
        if (ranges.Count == 0)
        {
            return null;
        }

        int top = int.MaxValue;
        int bottom = 0;
        int left = int.MaxValue;
        int right = 0;

        for (int at = 0; at < ranges.Count; at++)
        {
            CellRange range = ranges[at];
            top = Math.Min(top, Math.Min(range.From.Row1, range.To.Row1));
            bottom = Math.Max(bottom, Math.Max(range.From.Row1, range.To.Row1));
            left = Math.Min(left, Math.Min(range.From.Col1, range.To.Col1));
            right = Math.Max(right, Math.Max(range.From.Col1, range.To.Col1));
        }

        return new CellRange(new CellRef(top, left), new CellRef(bottom, right));
    }

    /// <summary>A range as an A1 reference — <c>B7</c> for one cell, <c>A1:C30</c> otherwise.</summary>
    /// <param name="range">The range.</param>
    /// <returns>The reference, with no <c>$</c> markers.</returns>
    internal static string ToA1(CellRange range) => range.From == range.To
        ? range.From.ToA1()
        : range.From.ToA1() + ":" + range.To.ToA1();

    /// <summary>
    /// Where to say a rule is, for a report location.
    /// </summary>
    /// <param name="sheetName">The sheet the rule is on.</param>
    /// <param name="ranges">The rule's range union, in document order.</param>
    /// <returns>The location.</returns>
    /// <remarks>
    /// The <b>first</b> range of the union, because FS-09 §2's <c>ref</c> holds "an A1 cell or
    /// range" and a rule may state several. The first is not an arbitrary pick: §5.1 already
    /// defines a rule's own anchor as "the top-left cell of the FIRST range in sqref", so it is the
    /// range the rule is already identified by. A bounding rectangle over the union was the
    /// alternative and would name cells the rule does not cover, which is a false statement in a
    /// compat report. A rule with no range at all — every token of its <c>@sqref</c> was refused by
    /// FS-01 §4.2 — falls back to the sheet.
    /// </remarks>
    internal static ReportLocation Locate(string sheetName, IReadOnlyList<CellRange> ranges) =>
        ranges.Count == 0
            ? ReportLocation.ForSheet(sheetName)
            : ReportLocation.ForCell(sheetName, ToA1(ranges[0]));
}
