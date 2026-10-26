using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// The two things FS-04 §3 asks of a rule's range union: whether it contains a cell (step 3), and
/// how to name it in a report location (FS-09 §2).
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
