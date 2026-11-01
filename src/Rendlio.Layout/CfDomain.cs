using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// FS-04 §4's domain, for every rule of one sheet: the used range they are all clipped to, derived
/// once, and what one rule's range union comes to inside it.
/// </summary>
/// <remarks>
/// <para><b>One sheet, one used range.</b> §4 intersects a rule's ranges with "the sheet's used
/// range", which is a function of the sheet alone — the same rectangle for all 65 536 rules §8
/// admits. It is derived here at most once, and only when some rule asks, so a sheet whose rules
/// need no statistic touches nothing and a sheet of a thousand rules that do pays for the extent
/// once rather than a thousand times.</para>
/// <para><b>The used range is FS-01 §3's, not FS-03 §4.2's.</b> §3 of the parse module makes
/// <c>dimension</c> ignored and the used range "computed from actual cells", so it is the extent the
/// sheet's cells span and nothing else: a <c>@sqref</c> naming a whole column has a domain the size
/// of that column's slice of the extent rather than 1 048 576 cells. FS-03 §4.2's *trimmed* range is
/// a different set — its clause (d) counts a cell as significant when an evaluated CF rule formats
/// it, so a statistics domain defined against it would be defined in terms of its own output. §4
/// cites neither by name; FS-01 §3's is the one that is a function of the input alone.</para>
/// <para><b>Derived from the rows' ends, not from every cell.</b> FS-01 §4.1 makes each row's cells
/// sparse and <em>ascending by column</em> — the reader normalises a file that states them otherwise
/// (FS-01 §3) — and a cell's row is the <c>row</c> element that contains it (FS-01 OPEN-23 (c)). So
/// a row's leftmost and rightmost cells are its first and last, and the extent is the min and max of
/// those over the rows that hold one: the same rectangle the reader's own <c>Extend</c> grows a cell
/// at a time, reached in a pass over the <em>rows</em> and without reading a value. The rows' own
/// order is not relied on here — every corner is a min or a max — though the bounded walk in
/// <see cref="CfRangeStatistics.Compute"/> does rely on it, as §3's per-cell lookup already
/// does.</para>
/// <para><b>A domain size costs no cached value.</b> §8 caps "cells in one rule's statistics
/// domain", and <see cref="CellsFor"/> answers that from the rule's ranges and the used range alone.
/// The cap is therefore measurable <em>before</em> the walk it exists to prevent — which it would
/// not be if the only route to the number ran through
/// <see cref="CfRangeStatistics.DomainCells"/>, computed by that very walk.</para>
/// </remarks>
internal sealed class CfDomain
{
    private readonly Sheet _sheet;
    private readonly Lazy<CellRange?> _usedRange;

    /// <summary>Binds the domain to one sheet. Nothing is derived until something asks.</summary>
    /// <param name="sheet">The sheet, from the FS-01 §4.1 model.</param>
    /// <exception cref="ArgumentNullException"><paramref name="sheet"/> is null.</exception>
    internal CfDomain(Sheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);

        _sheet = sheet;
        _usedRange = new Lazy<CellRange?>(() => UsedRangeOf(sheet));
    }

    /// <summary>
    /// FS-01 §3's used range for the sheet — the extent its cells span — or <see langword="null"/>
    /// when it holds no cell at all and there is no extent to speak of.
    /// </summary>
    internal CellRange? UsedRange => _usedRange.Value;

    /// <summary>
    /// How many cells one rule's domain holds: the union of its ranges intersected with
    /// <see cref="UsedRange"/>, counted once each however many of them cover a cell.
    /// </summary>
    /// <param name="ranges">The rule's range union, in document order (FS-04 §2).</param>
    /// <returns>The count. Zero when the sheet holds no cell, or when nothing overlaps.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="ranges"/> is null.</exception>
    /// <remarks>
    /// The quantity FS-04 §8 caps ("max 4 000 000 cells in one rule's statistics domain"), and it
    /// reads no cached value: the caps child meters a rule from this, then decides whether the rule
    /// is walked at all. Overlapping <c>@sqref</c> tokens are a union rather than a sum — §4 says
    /// "the union of that rule's ranges" — so a rule stating one range twice does not read as twice
    /// the domain. It counts <em>cells</em>, not values, which is the other half of the pair §8's
    /// cap and §5.5's <c>n</c> respectively need.
    /// </remarks>
    internal long CellsFor(IReadOnlyList<CellRange> ranges)
    {
        ArgumentNullException.ThrowIfNull(ranges);

        return UsedRange is CellRange used ? UnionCells(ranges, used) : 0;
    }

    /// <summary>Computes one rule's statistics over this sheet (FS-04 §4).</summary>
    /// <param name="ranges">The rule's range union, in document order (FS-04 §2).</param>
    /// <returns>The statistics.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="ranges"/> is null.</exception>
    internal CfRangeStatistics StatisticsFor(IReadOnlyList<CellRange> ranges) =>
        CfRangeStatistics.Compute(_sheet, ranges, CellsFor(ranges));

    /// <summary>FS-01 §3's used range: the bounding box over the sheet's cells.</summary>
    private static CellRange? UsedRangeOf(Sheet sheet)
    {
        bool any = false;
        int top = 0;
        int bottom = 0;
        int left = 0;
        int right = 0;

        IReadOnlyList<Row> rows = sheet.Rows;
        for (int at = 0; at < rows.Count; at++)
        {
            Row row = rows[at];
            IReadOnlyList<Cell> cells = row.Cells;
            if (cells.Count == 0)
            {
                // A `row` element carrying only a height or a style extends nothing: FS-01 §3 grows
                // the extent per accepted *cell*, so an empty row between two populated ones is
                // inside the used range and an empty row past the last one is not.
                continue;
            }

            int first = cells[0].Ref.Col1;
            int last = cells[cells.Count - 1].Ref.Col1;

            if (any)
            {
                top = Math.Min(top, row.Index1);
                bottom = Math.Max(bottom, row.Index1);
                left = Math.Min(left, first);
                right = Math.Max(right, last);
            }
            else
            {
                top = bottom = row.Index1;
                left = first;
                right = last;
                any = true;
            }
        }

        return any ? new CellRange(new CellRef(top, left), new CellRef(bottom, right)) : null;
    }

    /// <summary>
    /// How many cells the union of <paramref name="ranges"/> covers inside <paramref name="used"/>.
    /// </summary>
    /// <remarks>
    /// A sweep over the row bands the clipped rectangles induce, merging each band's column spans —
    /// so a cell two <c>@sqref</c> tokens both name is counted once, which is what makes this the
    /// size of §4's <em>union</em> rather than the sum of its parts. Every count is a
    /// <see cref="long"/>: a whole sheet is 17 179 869 184 cells and an <see cref="int"/> would
    /// wrap on the way to §8's cap rather than trip it.
    /// </remarks>
    private static long UnionCells(IReadOnlyList<CellRange> ranges, CellRange used)
    {
        List<(int Top, int Bottom, int Left, int Right)> rectangles = [];
        foreach (CellRange range in ranges)
        {
            // Corners either way round, for the reason CfRanges.Contains compares them that way:
            // CellRange is a public struct a consumer can construct inverted, and a domain that
            // read From as the smaller corner would silently report an empty one.
            int top = Math.Max(Math.Min(range.From.Row1, range.To.Row1), used.From.Row1);
            int bottom = Math.Min(Math.Max(range.From.Row1, range.To.Row1), used.To.Row1);
            int left = Math.Max(Math.Min(range.From.Col1, range.To.Col1), used.From.Col1);
            int right = Math.Min(Math.Max(range.From.Col1, range.To.Col1), used.To.Col1);

            if (top <= bottom && left <= right)
            {
                rectangles.Add((top, bottom, left, right));
            }
        }

        if (rectangles.Count == 0)
        {
            return 0;
        }

        int[] bands =
        [
            .. rectangles.SelectMany(static rectangle => new[] { rectangle.Top, rectangle.Bottom + 1 })
                .Distinct()
                .Order(),
        ];

        long total = 0;
        for (int at = 0; at + 1 < bands.Length; at++)
        {
            total += (bands[at + 1] - bands[at]) * CoveredColumns(rectangles, bands[at]);
        }

        return total;
    }

    /// <summary>How many columns of one row the rectangles covering it span between them.</summary>
    private static long CoveredColumns(
        List<(int Top, int Bottom, int Left, int Right)> rectangles,
        int row)
    {
        List<(int Left, int Right)> spans =
        [
            .. rectangles.Where(rectangle => rectangle.Top <= row && row <= rectangle.Bottom)
                .Select(static rectangle => (rectangle.Left, rectangle.Right))
                .OrderBy(static span => span.Left),
        ];

        long covered = 0;
        int openLeft = 0;
        int openRight = 0;
        bool open = false;

        foreach ((int left, int right) in spans)
        {
            if (!open)
            {
                openLeft = left;
                openRight = right;
                open = true;
            }
            else if (left <= openRight + 1)
            {
                openRight = Math.Max(openRight, right);
            }
            else
            {
                covered += openRight - openLeft + 1;
                openLeft = left;
                openRight = right;
            }
        }

        return open ? covered + openRight - openLeft + 1 : covered;
    }
}
