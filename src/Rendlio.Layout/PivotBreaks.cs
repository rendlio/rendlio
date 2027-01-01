using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>FS-03 §6.7: the pages that the pivot tables of a sheet end, which are not among the breaks the sheet states.</summary>
/// <remarks>
/// <para>
/// The innermost of the row fields with <c>@insertPageBreak</c> ends a page behind each of its items, together with the
/// subtotals and the empty row that follow it. The others with it do nothing, and the last field on the rows never does,
/// the values being a field. The last item stays with the grand totals.
/// </para>
/// <para>
/// Excel asks for the next of these ends once for a page that begins by itself, at the start of the sheet, behind a full
/// page or behind such an end, and not again before the next one of them. The item it asks for is the one that the page
/// goes on with, or the first one that begins on it. When the end would stand right behind the first row of items on the
/// page, one of an outer field's among them, there is none, and none of the ends that would follow it on the page either.
/// </para>
/// </remarks>
internal sealed class PivotBreaks
{
    /// <summary>What <see cref="After"/> says where no pivot table ends the page.</summary>
    internal const int None = int.MaxValue;

    private readonly List<Field> _fields = [];

    /// <summary>Looks at the pivot tables of a sheet.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="lastRow">The last row that is printed.</param>
    /// <exception cref="ArgumentNullException"><paramref name="sheet"/> is <see langword="null"/>.</exception>
    internal PivotBreaks(Sheet sheet, int lastRow)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        foreach (SheetPivotTable pivot in sheet.PivotTables)
        {
            for (int field = pivot.Rows.Fields.Count - 2; field >= 0; field--)
            {
                if (pivot.Rows.Fields[field].BreaksPages)
                {
                    _fields.Add(new Field(pivot, field, lastRow));
                    break;
                }
            }
        }
    }

    /// <summary>The row after which a pivot table ends the page that begins at a row.</summary>
    /// <param name="row">The 1-based row; each call names a later one than the call before.</param>
    /// <returns>Its 1-based number, or <see cref="None"/>.</returns>
    internal int After(int row)
    {
        int after = None;
        foreach (Field field in _fields)
        {
            after = Math.Min(after, field.After(row));
        }

        return after;
    }

    /// <summary>The field of one pivot table that ends pages.</summary>
    private sealed class Field(SheetPivotTable pivot, int index, int lastRow)
    {
        private readonly IReadOnlyList<PivotLine> _lines = pivot.Rows.Lines;
        private readonly int _first = pivot.FirstValue.Row1;
        private readonly int _count = Math.Min(pivot.Rows.Lines.Count, Math.Min(pivot.Range.To.Row1, lastRow) - pivot.FirstValue.Row1 + 1);

        /// <summary>The line of the item that was asked for last which stood first on its page.</summary>
        private int _from;

        /// <summary>The line that begins the item after that one, or the number of lines.</summary>
        private int _next;

        internal int After(int row)
        {
            int item = Math.Max(0, row - _first);
            _from = Math.Max(_from, item);

            // The first row of items on the page; no item of the field begins before it.
            while (item < _count && _lines[item].Kind is not PivotLineKind.Item)
            {
                item++;
            }

            // Both only ever move on, so that all pages together look at each line twice at most.
            while (_from < _count && !Holds(_lines[_from]))
            {
                _from++;
            }

            _next = Math.Max(_next, _from + 1);
            while (_next < _count && !(_lines[_next].Kind is PivotLineKind.Item && _lines[_next].Level <= index))
            {
                _next++;
            }

            return _next >= _count || _next - item < 2 ? None : _first + _next - 1;
        }

        /// <summary>Whether a line begins an item of the field or goes on with one.</summary>
        private bool Holds(PivotLine line) => line.Kind is PivotLineKind.Item && (line.Level > index || line.Begins(index));
    }
}
