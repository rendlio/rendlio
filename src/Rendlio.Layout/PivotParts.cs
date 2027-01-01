using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>Runs of rows, or of columns, that lie apart from each other: the one side of a set of rectangles.</summary>
internal abstract class Lines
{
    /// <summary>In an answer of <see cref="At"/>: the line lies in a run.</summary>
    internal const int Covered = 1;

    /// <summary>The run has a line before this one that is shown.</summary>
    internal const int GoesBack = 2;

    /// <summary>The run has one behind it that is shown.</summary>
    internal const int GoesOn = 4;

    /// <summary>What the run has before this line is hidden.</summary>
    internal const int BeginsHidden = 8;

    /// <summary>What the run has behind this line is hidden.</summary>
    internal const int EndsHidden = 16;

    /// <summary>The line is the first of all runs that is shown.</summary>
    internal const int IsFirst = 32;

    /// <summary>Where a line lies.</summary>
    /// <param name="line">The row or the column, 1-based.</param>
    /// <param name="hidden">The rows or the columns of the sheet that are hidden.</param>
    /// <returns>0 for a line outside every run, and the sum of what holds of it for one inside.</returns>
    internal abstract int At(int line, HiddenLines hidden);

    /// <summary>One run.</summary>
    /// <param name="first">Its first line.</param>
    /// <param name="last">Its last; before the first for a run without a line.</param>
    /// <returns>The run.</returns>
    internal static Lines Of(int first, int last) => Of([(first, last)]);

    /// <summary>Runs one behind the other.</summary>
    /// <param name="runs">The first and the last line of each, in their order.</param>
    /// <returns>The runs.</returns>
    internal static Lines Of(IEnumerable<(int First, int Last)> runs) => new Runs([.. runs.Where(static run => run.First <= run.Last)]);

    /// <summary>The bands of a stripe.</summary>
    /// <param name="first">The first line that is striped.</param>
    /// <param name="last">The last.</param>
    /// <param name="sizes">How many lines a band of the first stripe has, and one of the second.</param>
    /// <param name="second">Whether the second stripe is asked for.</param>
    /// <returns>The bands.</returns>
    internal static Lines Striped(int first, int last, (int First, int Second) sizes, bool second) => new Stripes(first, last, sizes, second);

    private static int Joined(bool before, bool shownBefore, bool behind, bool shownBehind) =>
        (shownBefore ? GoesBack : before ? BeginsHidden : 0) + (shownBehind ? GoesOn : behind ? EndsHidden : 0);

    private sealed class Runs((int First, int Last)[] runs) : Lines
    {
        private int? _firstShown;

        internal override int At(int line, HiddenLines hidden)
        {
            int low = 0;
            int high = runs.Length;
            while (low < high)
            {
                int middle = (low + high) / 2;
                if (runs[middle].First <= line)
                {
                    low = middle + 1;
                }
                else
                {
                    high = middle;
                }
            }

            int run = low - 1;
            if (run < 0 || line > runs[run].Last)
            {
                return 0;
            }

            _firstShown ??= Array.FindIndex(runs, one => hidden.ShownIn(one.First, one.Last + 1) > 0);
            bool shownBefore = hidden.ShownIn(runs[run].First, line) > 0;
            return Covered
                + Joined(line > runs[run].First, shownBefore, line < runs[run].Last, hidden.ShownIn(line + 1, runs[run].Last + 1) > 0)
                + (run == _firstShown && !shownBefore ? IsFirst : 0);
        }
    }

    private sealed class Stripes(int first, int last, (int First, int Second) sizes, bool second) : Lines
    {
        internal override int At(int line, HiddenLines hidden)
        {
            if (line < first || line > last)
            {
                return 0;
            }

            // Hidden lines are not counted (as for a table, §6.9).
            long both = (long)sizes.First + sizes.Second;
            int shown = hidden.ShownIn(first, line);
            long at = shown % both;
            if (at >= sizes.First != second)
            {
                return 0;
            }

            long from = second ? sizes.First : 0;
            long to = second ? both : sizes.First;
            bool behind = at + 1 < to && line < last;
            return Covered
                + Joined(at > from, at > from, behind, behind && hidden.ShownIn(line + 1, last + 1) > 0)
                + (shown == from ? IsFirst : 0);
        }
    }
}

/// <summary>Rectangles that one part of a style covers: every one of these runs of rows beside every one of these of columns.</summary>
/// <param name="Part">The part.</param>
/// <param name="Rows">The rows.</param>
/// <param name="Columns">The columns.</param>
internal readonly record struct PivotPart(TableStylePart Part, Lines Rows, Lines Columns);

/// <summary>Which rectangles of a pivot table each part of its style covers (FS-01 §6.12).</summary>
/// <param name="pivot">The pivot table.</param>
/// <param name="sizeOf">How many rows or columns one band of a stripe has.</param>
internal sealed class PivotParts(SheetPivotTable pivot, Func<TableStylePart, int> sizeOf)
{
    private static readonly TableStylePart[] RowSubheadings =
        [TableStylePart.FirstRowSubheading, TableStylePart.SecondRowSubheading, TableStylePart.ThirdRowSubheading];

    private static readonly TableStylePart[] ColumnSubheadings =
        [TableStylePart.FirstColumnSubheading, TableStylePart.SecondColumnSubheading, TableStylePart.ThirdColumnSubheading];

    private static readonly TableStylePart[] SubtotalRows =
        [TableStylePart.FirstSubtotalRow, TableStylePart.SecondSubtotalRow, TableStylePart.ThirdSubtotalRow];

    private static readonly TableStylePart[] SubtotalColumns =
        [TableStylePart.FirstSubtotalColumn, TableStylePart.SecondSubtotalColumn, TableStylePart.ThirdSubtotalColumn];

    private readonly int _top = pivot.Range.From.Row1;
    private readonly int _bottom = pivot.Range.To.Row1;
    private readonly int _left = pivot.Range.From.Col1;
    private readonly int _right = pivot.Range.To.Col1;

    /// <summary>The first row of the values.</summary>
    private readonly int _firstRow = pivot.FirstValue.Row1;

    /// <summary>The first column of the values.</summary>
    private readonly int _firstColumn = pivot.FirstValue.Col1;

    /// <summary>The pivot table and the blocks of the fields above it, each with its parts.</summary>
    /// <returns>The rectangles, a part as often as its rectangles differ in both directions.</returns>
    internal IEnumerable<(CellRange Range, IEnumerable<PivotPart> Parts)> All()
    {
        yield return (pivot.Range, Body());
        foreach (CellRange block in PageFields())
        {
            yield return (block, OfPageFields(block));
        }
    }

    private IEnumerable<PivotPart> Body()
    {
        var rows = Lines.Of(_top, _bottom);
        var columns = Lines.Of(_left, _right);
        var labels = Lines.Of(_left, _firstColumn - 1);
        yield return new(TableStylePart.WholeTable, rows, columns);
        yield return new(TableStylePart.HeaderRow, Lines.Of(_top, _firstRow - 1), columns);
        yield return new(TableStylePart.FirstColumn, rows, labels);

        // Nothing but labels is a list, and has none.
        (int, int) sizes = (sizeOf(TableStylePart.FirstRowStripe), sizeOf(TableStylePart.SecondRowStripe));
        if (_firstColumn <= _right)
        {
            yield return new(TableStylePart.FirstRowStripe, Lines.Striped(_firstRow, _bottom, sizes, second: false), columns);
            yield return new(TableStylePart.SecondRowStripe, Lines.Striped(_firstRow, _bottom, sizes, second: true), columns);
        }

        rows = Lines.Of(_firstRow, _bottom);
        sizes = (sizeOf(TableStylePart.FirstColumnStripe), sizeOf(TableStylePart.SecondColumnStripe));
        yield return new(TableStylePart.FirstColumnStripe, rows, Lines.Striped(_firstColumn, _right, sizes, second: false));
        yield return new(TableStylePart.SecondColumnStripe, rows, Lines.Striped(_firstColumn, _right, sizes, second: true));

        // What stands over the names of the row fields; without a row field all that stands over the name of the values.
        yield return new(TableStylePart.FirstHeaderCell, Lines.Of(_top, _firstRow - (pivot.Rows.Fields.Count > 0 ? 2 : 1)), labels);

        int firstLabels = pivot.FirstColumnLabels;
        IReadOnlyList<PivotLine> lines = pivot.Rows.Lines;
        int body = _bottom - _firstRow + 1;

        // Without a row field the row of the values is the grand total, where it has a label beside it.
        yield return new(
            TableStylePart.TotalRow,
            pivot is { Rows.Fields.Count: 0, FirstDataColumn: > 0 } ? Lines.Of(_firstRow, _bottom) : Lines.Of(Together(lines, body, _firstRow)),
            columns);
        yield return new(
            TableStylePart.BlankRow,
            ValuesFirst(pivot.Rows)
                ? rows
                : Lines.Of(Each(lines, body, _firstRow, static line => line.Kind is PivotLineKind.Blank)),
            columns);
        foreach (PivotPart one in OfRowFields(lines, body))
        {
            yield return one;
        }

        // A pivot table with one column beside its labels and grand totals has them there, under the column's own name. A
        // list in the classic form has more of them, for the values to be dropped on, and one of them is it.
        lines = pivot.Columns.Lines;
        body = _right - _firstColumn + 1;
        bool alone = pivot is { GrandTotals: true, Columns.Fields.Count: 0 } && (body == 1 || lines.Count == 1);
        yield return new(
            TableStylePart.LastColumn,
            Lines.Of(alone ? _firstRow - 1 : firstLabels, _bottom),
            alone ? Lines.Of(_firstColumn, _firstColumn) : Lines.Of(Together(lines, body, _firstColumn)));
        foreach (PivotPart one in OfColumnFields(lines, body, firstLabels))
        {
            yield return one;
        }
    }

    private IEnumerable<PivotPart> OfRowFields(IReadOnlyList<PivotLine> lines, int body)
    {
        IReadOnlyList<PivotAxisField> fields = pivot.Rows.Fields;
        int column = _left;
        for (int at = 0; at < fields.Count; at++)
        {
            int level = at;
            PivotAxisField field = fields[at];
            if (at < fields.Count - 1)
            {
                // An item in the outline form has a row of its own; in the tabular form its label stands beside the rows
                // of the next field.
                yield return field.Outline
                    ? new(Of(RowSubheadings, at),
                        Lines.Of(Each(lines, body, _firstRow, line => line.Begins(level))),
                        Lines.Of(column, _right))
                    : new(Of(RowSubheadings, at), Lines.Of(Items(lines, body, _firstRow, level)), Lines.Of(column, column));
            }

            if (at == 0 && ValuesFirst(pivot.Rows))
            {
                // The items of the values are then the outermost, and the grand totals look as one of them.
                yield return new(
                    TableStylePart.FirstRowSubheading,
                    Lines.Of(Each(lines, body, _firstRow, static line => line.Kind is PivotLineKind.GrandTotal)),
                    Lines.Of(Enumerable.Range(_firstColumn, _right - _firstColumn + 1)
                        .Select(static one => (one, one))
                        .Prepend((_left, _firstColumn - 1))));
            }

            if (HasSubtotals(fields, at))
            {
                yield return new(
                    Of(SubtotalRows, at),
                    Lines.Of(Each(lines, body, _firstRow, line => line.Kind is PivotLineKind.Subtotal && line.Level == level)),
                    Lines.Of(column, _right));
            }

            column += field.SharesItsColumn ? 0 : 1;
        }
    }

    private IEnumerable<PivotPart> OfColumnFields(
        IReadOnlyList<PivotLine> lines,
        int body,
        int firstLabels)
    {
        IReadOnlyList<PivotAxisField> fields = pivot.Columns.Fields;
        for (int at = 0; at < fields.Count; at++)
        {
            int level = at;
            int row = firstLabels + at;
            yield return new(
                Of(ColumnSubheadings, at),
                Lines.Of(row, row),
                Lines.Of(Items(lines, body, _firstColumn, level)
                    .Concat(Each(lines, body, _firstColumn, line =>
                        (line.Kind is PivotLineKind.Subtotal && line.Level == level)
                        || (line.Kind is PivotLineKind.GrandTotal && level == 0 && ValuesFirst(pivot.Columns))))
                    .OrderBy(static run => run.First)));
            if (HasSubtotals(fields, at))
            {
                yield return new(
                    Of(SubtotalColumns, at),
                    Lines.Of(row, _bottom),
                    Lines.Of(Each(lines, body, _firstColumn, line => line.Kind is PivotLineKind.Subtotal && line.Level == level)));
            }
        }
    }

    /// <summary>
    /// Whether the subtotals of a field have a part. Those of the innermost one, by functions it was asked for, look as its
    /// items do, and in a list without a value field all of them are nothing but rows.
    /// </summary>
    private bool HasSubtotals(IReadOnlyList<PivotAxisField> fields, int at) => pivot.HasValues && at < fields.Count - 1;

    /// <summary>The fourth field looks as the second does, the fifth as the third, and so on in turn.</summary>
    private static TableStylePart Of(TableStylePart[] parts, int level) => parts[level < 3 ? level : 1 + ((level - 1) % 2)];

    private static IEnumerable<(int First, int Last)> Each(IReadOnlyList<PivotLine> lines, int body, int first, Func<PivotLine, bool> which)
    {
        for (int at = 0; at < Math.Min(lines.Count, body); at++)
        {
            if (which(lines[at]))
            {
                yield return (first + at, first + at);
            }
        }
    }

    /// <summary>The grand totals, one behind the other as one run.</summary>
    private static IEnumerable<(int First, int Last)> Together(IReadOnlyList<PivotLine> lines, int body, int first)
    {
        int from = -1;
        int count = Math.Min(lines.Count, body);
        for (int at = 0; at <= count; at++)
        {
            bool total = at < count && lines[at].Kind is PivotLineKind.GrandTotal;
            if (total && from < 0)
            {
                from = at;
            }
            else if (!total && from >= 0)
            {
                yield return (first + from, first + at - 1);
                from = -1;
            }
        }
    }

    /// <summary>
    /// The items of a field, each from the line it begins on to the one before the next item, subtotal or total. Where the
    /// lines go on to another value field an item begins anew, with the subtotal of an inner field too.
    /// </summary>
    private static IEnumerable<(int First, int Last)> Items(IReadOnlyList<PivotLine> lines, int body, int first, int level)
    {
        int from = -1;
        int count = Math.Min(lines.Count, body);
        for (int at = 0; at <= count; at++)
        {
            bool begins = at < count && lines[at].Begins(level);
            bool ends = at == count
                || lines[at].Kind is PivotLineKind.GrandTotal
                || lines[at].Level <= level
                || (from >= 0 && lines[at].Value != lines[at - 1].Value);
            if (ends && from >= 0)
            {
                yield return (first + from, first + at - 1);

                // The same item with the next of its values.
                begins |= at < count && lines[at].Kind is not PivotLineKind.GrandTotal && lines[at].Level > level;
                from = -1;
            }

            if (begins)
            {
                from = at;
            }
        }
    }

    private static bool ValuesFirst(PivotAxis axis) => axis.Fields is [{ IsValues: true }, _, ..];

    /// <summary>The blocks of the fields above the pivot table: an empty row between, and an empty column between two blocks.</summary>
    private IEnumerable<CellRange> PageFields()
    {
        PivotPageFields fields = pivot.PageFields;
        int top = _top - 1 - fields.Rows;
        if (fields.Rows < 1 || top < 1)
        {
            yield break;
        }

        for (int block = 0; block < fields.Columns && _left + (3 * block) + 1 <= CellRef.MaxColumn; block++)
        {
            int count = fields.OverThenDown
                ? (fields.Count - block + fields.Columns - 1) / fields.Columns
                : fields.Count - (block * fields.Rows);
            if (count < 1)
            {
                yield break;
            }

            int left = _left + (3 * block);
            yield return new CellRange(new CellRef(top, left), new CellRef(top + Math.Min(count, fields.Rows) - 1, left + 1));
        }
    }

    private static IEnumerable<PivotPart> OfPageFields(CellRange block)
    {
        var rows = Lines.Of(block.From.Row1, block.To.Row1);
        yield return new(TableStylePart.WholeTable, rows, Lines.Of(block.From.Col1, block.To.Col1));
        yield return new(TableStylePart.PageFieldLabels, rows, Lines.Of(block.From.Col1, block.From.Col1));
        yield return new(TableStylePart.PageFieldValues, rows, Lines.Of(block.To.Col1, block.To.Col1));
    }
}
