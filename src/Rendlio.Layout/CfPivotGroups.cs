using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// The groups of a pivot table that a top, bottom or average rule is worked out for one by one, each with the value that
/// its cells are compared with (FS-04 §5.5 and §5.6).
/// </summary>
/// <remarks>
/// <para>
/// A group by rows is the cells of one column beside the items of a field that stand under one item of the field before
/// it; a group by columns is the same across, the cells of one row. The place of several value fields is no field here:
/// the rule is one for a single of them.
/// </para>
/// <para>
/// One number is kept for a group, whatever it holds, and the numbers of all groups stand in one list while these are
/// worked out: a group may be a single cell, and then there are as many of them as the rule has cells. Each is charged to
/// the look-ups of the sheet (FS-04 §8), and the numbers of the items are one list for all rules of a table.
/// </para>
/// </remarks>
internal sealed class CfPivotGroups
{
    /// <summary>The detail of the report for a rule that is not <see cref="LikeExcels"/>.</summary>
    internal const string UnlikeDetail =
        "a top, bottom or average rule for each group of a pivot table that has no field on its rows, or no field but the "
        + "values on the side of the groups: Excel may paint other cells";

    /// <summary>What a group costs in look-ups: its place in the table of the bounds.</summary>
    private const int LookUpsPerGroup = 4;

    private readonly SheetPivotTable _pivot;
    private readonly bool _byColumns;
    private readonly CfRule _rule;
    private readonly CfCaps? _caps;
    private readonly int _first;
    private readonly Lazy<int[]> _items;
    private readonly Lazy<Dictionary<(int Line, int Item), double>> _bounds;

    /// <summary>Binds a rule to its pivot table. Nothing is read until a cell asks.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="pivot">The pivot table.</param>
    /// <param name="byColumns">Whether a group is a part of a row (<see cref="PivotGroupedRule.ByColumns"/>).</param>
    /// <param name="items">What <see cref="ItemsOf"/> says of the axis that the groups are of.</param>
    /// <param name="rule">The rule, for the top, the bottom or what is off the average.</param>
    /// <param name="caps">What the walks are charged to, or <see langword="null"/>.</param>
    internal CfPivotGroups(Sheet sheet, SheetPivotTable pivot, bool byColumns, Lazy<int[]> items, CfRule rule, CfCaps? caps)
    {
        _pivot = pivot;
        _byColumns = byColumns;
        _rule = rule;
        _caps = caps;
        _first = byColumns ? pivot.FirstValue.Col1 : pivot.FirstValue.Row1;
        _items = items;
        _bounds = new Lazy<Dictionary<(int Line, int Item), double>>(() => Bounds(CfRangeCells.In(sheet, rule.Ranges, caps)));
    }

    /// <summary>
    /// Whether Excel does the same. By columns it does something else in a table without a field on the rows, and so does its
    /// average along an axis that has the values alone (measured).
    /// </summary>
    internal bool LikeExcels => _byColumns
        ? _pivot.Rows.Fields.Count > 0 && !AveragesValuesAlone(_pivot.Columns)
        : !AveragesValuesAlone(_pivot.Rows);

    /// <summary>Whether a rule can be one for groups: for a top, a bottom or what is off an average.</summary>
    /// <param name="rule">The rule.</param>
    /// <returns>Whether it can.</returns>
    internal static bool Takes(CfRule rule) => rule.Type is CfRuleType.Top10 or CfRuleType.AboveAverage;

    /// <summary>The value that the cells of one cell's group are compared with.</summary>
    /// <param name="cell">The cell.</param>
    /// <returns>The value, or <see langword="null"/> where the group has none.</returns>
    internal double? BoundOf(CellRef cell) =>
        _bounds.Value.TryGetValue(KeyOf(cell.Row1, cell.Col1), out double bound) ? bound : null;

    /// <summary>
    /// For each line of an axis the number of the item it stands under of the field before its own: a line of a field, its
    /// item or the subtotal behind it, ends what stood under the one before. What is no field of the data is passed over.
    /// </summary>
    /// <param name="axis">The axis.</param>
    /// <returns>A number for each line, the same for those under one item.</returns>
    internal static int[] ItemsOf(PivotAxis axis)
    {
        IReadOnlyList<PivotAxisField> fields = axis.Fields;
        var numbers = new Dictionary<(int Field, int Begun), int>();
        int[] begun = new int[fields.Count + 1];
        int[] items = new int[axis.Lines.Count];
        for (int at = 0; at < items.Length; at++)
        {
            PivotLine line = axis.Lines[at];
            for (int field = line.Level + 1; field > 0 && field < begun.Length; field++)
            {
                begun[field]++;
            }

            int own = (int)Math.Min((long)line.Level + Math.Max(line.Labels, 1) - 1, fields.Count - 1);
            while (own > 0 && fields[own].IsValues)
            {
                own--;
            }

            (int Field, int Begun) item = own < 0 ? (-1, 0) : (own, begun[own]);
            if (!numbers.TryGetValue(item, out int number))
            {
                number = numbers.Count;
                numbers.Add(item, number);
            }

            items[at] = number;
        }

        return items;
    }

    private bool AveragesValuesAlone(PivotAxis axis) =>
        NeedsEveryNumber && axis.Fields.Count > 0 && axis.Fields.All(static field => field.IsValues);

    /// <summary>An average, not one with deviations, is none where a cell of the group has no number (measured).</summary>
    private bool NeedsEveryNumber => _rule is { Type: CfRuleType.AboveAverage, StdDev: null };

    private (int Line, int Item) KeyOf(int row, int column)
    {
        int line = (_byColumns ? column : row) - _first;
        int item = line >= 0 && line < _items.Value.Length ? _items.Value[line] : -1;
        return (_byColumns ? row : column, item);
    }

    private Dictionary<(int Line, int Item), double> Bounds(IEnumerable<Cell> cells)
    {
        // First the cells with the number of their group, then the cells of each group behind each other as they came.
        var groups = new Dictionary<(int Line, int Item), int>();
        var members = new List<(int Group, Cell Cell)>();
        var ends = new List<int>();
        foreach (Cell cell in cells)
        {
            (int Line, int Item) key = KeyOf(cell.Ref.Row1, cell.Ref.Col1);
            if (!groups.TryGetValue(key, out int group))
            {
                if (_caps?.MayLookUp(LookUpsPerGroup) == false)
                {
                    return [];
                }

                group = ends.Count;
                groups.Add(key, group);
                ends.Add(0);
            }

            members.Add((group, cell));
            ends[group]++;
        }

        int before = 0;
        for (int group = 0; group < ends.Count; group++)
        {
            (ends[group], before) = (before, before + ends[group]);
        }

        var sorted = new Cell[members.Count];
        foreach ((int group, Cell cell) in members)
        {
            sorted[ends[group]++] = cell;
        }

        int[] sizes = NeedsEveryNumber ? SizesOf(groups) : new int[groups.Count];
        var bounds = new Dictionary<(int Line, int Item), double>(groups.Count);
        foreach (((int Line, int Item) key, int group) in groups)
        {
            int start = group == 0 ? 0 : ends[group - 1];
            int count = ends[group] - start;
            var statistics = CfRangeStatistics.Of(new ArraySegment<Cell>(sorted, start, count), count);
            double? bound = statistics.Count < sizes[group] ? null
                : _rule.Type is CfRuleType.Top10 ? CfTop10.BoundOf(_rule, statistics)
                : CfAboveAverage.BoundOf(_rule, statistics);
            if (bound is { } known)
            {
                bounds.Add(key, known);
            }
        }

        return bounds;
    }

    /// <summary>How many cells each group has, the empty ones too: those of the table in the ranges of the rule.</summary>
    private int[] SizesOf(Dictionary<(int Line, int Item), int> groups)
    {
        int[] sizes = new int[groups.Count];
        CellRange table = _pivot.Range;
        CellRange span = CfRanges.BoundingBox(_rule.Ranges) ?? table;
        int left = Math.Max(span.From.Col1, table.From.Col1);
        int right = Math.Min(span.To.Col1, table.To.Col1);
        int last = Math.Min(span.To.Row1, table.To.Row1);
        var sweep = new CfRangeSweep(_rule.Ranges);
        for (long row = Math.Max(span.From.Row1, table.From.Row1); row <= last && left <= right; row++)
        {
            sweep.MoveTo(row);
            if (sweep.CoveredColumns == 0)
            {
                // To the row before the next one of the ranges.
                row = (sweep.NextChange ?? last + 1L) - 1;
                continue;
            }

            if (_caps?.MayLookUp(right - left + 1) == false)
            {
                break;
            }

            for (int column = left; column <= right; column++)
            {
                if (sweep.Covers(column) && groups.TryGetValue(KeyOf((int)row, column), out int group))
                {
                    sizes[group]++;
                }
            }
        }

        return sizes;
    }
}
