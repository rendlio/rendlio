using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// FS-03 §6.7: the labels of a pivot table that stand once more at the head of a page, when the items they name began on
/// a page before (<see cref="SheetPivotTable.RepeatsLabels"/>).
/// </summary>
/// <remarks>
/// The first row of a page, behind the titles it repeats, gets those of the row fields: of every field that has a column
/// of its own before that of the row's own label. The first column gets those of the column fields, each in its own row.
/// Where that row or column is hidden they are in it all the same, and nobody sees them. Such a cell is the item's own,
/// with its text, its alignment and its colours; what the style of the pivot table gives it is that of the place it
/// stands in now. Beside an item on the rows it has the room for the button that folds one, whatever it has in its own
/// row. Over an item on the columns the label of a field has it where the rows have a field behind the one of the same
/// number, the values being a field too, whatever the column fields have.
/// </remarks>
internal sealed class PivotTitles
{
    private readonly Dictionary<string, Axis[]> _sheets = [];

    /// <summary>What no page of a sheet repeats.</summary>
    internal static PivotTitles None { get; } = new();

    /// <summary>Whether no pivot table of the workbook repeats a label.</summary>
    internal bool IsEmpty => _sheets.Count == 0;

    /// <summary>Takes up the pivot tables of a sheet.</summary>
    /// <param name="sheet">The sheet as the file has it.</param>
    /// <param name="formatOf">
    /// The index of the format of a cell, given its own format's, where it is to stand and what label it is. It is asked
    /// for every row and column that could be the first of a page, so that all of these formats are known before a page is
    /// laid out.
    /// </param>
    internal void Add(Sheet sheet, Func<int, CellRef, PivotLabelKind, int> formatOf)
    {
        Axis[] axes =
        [
            .. sheet.PivotTables
                .Where(static pivot => pivot.RepeatsLabels)
                .SelectMany(pivot => new[] { new Axis(sheet, pivot, across: false, formatOf), new Axis(sheet, pivot, across: true, formatOf) })
                .Where(static axis => axis.HasTitles),
        ];
        if (axes.Length == 0 || !_sheets.TryAdd(sheet.Name, axes))
        {
            return;
        }

        foreach (Axis axis in axes)
        {
            axis.Prepare();
        }
    }

    /// <summary>A row as a page prints it.</summary>
    /// <param name="sheet">The name of its sheet.</param>
    /// <param name="row">The row.</param>
    /// <param name="firstRow">The first row of the page behind its titles.</param>
    /// <param name="firstColumn">Its first column, likewise.</param>
    /// <returns>The row, with the labels that stand in it once more.</returns>
    internal Row On(string sheet, Row row, int firstRow, int firstColumn)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (!_sheets.TryGetValue(sheet, out Axis[]? axes))
        {
            return row;
        }

        List<Cell>? labels = null;
        foreach (Axis axis in axes)
        {
            foreach (Cell label in axis.LabelsIn(row.Index1, firstRow, firstColumn))
            {
                if (CenterContinuousRuns.CellAt(row, label.Ref.Col1) is not { } there || !PrintRegions.HasContent(there.Value))
                {
                    (labels ??= []).Add(label);
                }
            }
        }

        return labels is null
            ? row
            : row with { Cells = [.. labels.Concat(row.Cells).DistinctBy(static cell => cell.Ref.Col1).OrderBy(static cell => cell.Ref.Col1)] };
    }

    /// <summary>The row or the column fields of one pivot table.</summary>
    private sealed class Axis
    {
        private readonly Sheet _sheet;
        private readonly bool _across;

        /// <summary>How many fields, from the outermost on, have the room for a button before a label that stands once more.</summary>
        private readonly int _foldable;

        private readonly Func<int, CellRef, PivotLabelKind, int> _formatOf;
        private readonly IReadOnlyList<PivotLine> _lines;

        /// <summary>Where the first line stands: its row, or its column for the column fields.</summary>
        private readonly int _first;

        /// <summary>The number of lines inside the pivot table.</summary>
        private readonly int _count;

        /// <summary>Where the labels of each field stand: in which column, or in which row for a column field.</summary>
        private readonly int[] _places;

        /// <summary>For each field the lines in which its items begin.</summary>
        private readonly List<int>[] _starts;

        /// <summary>For each field the label that was asked for last, by its line, with the index of its own format.</summary>
        private readonly (int Line, Cell? Label, int Format)[] _known;

        internal Axis(Sheet sheet, SheetPivotTable pivot, bool across, Func<int, CellRef, PivotLabelKind, int> formatOf)
        {
            PivotAxis axis = across ? pivot.Columns : pivot.Rows;
            _sheet = sheet;
            _across = across;
            _foldable = !pivot.FoldButtons ? 0 : across ? pivot.Rows.Fields.Count - 1 : int.MaxValue;
            _formatOf = formatOf;
            _lines = axis.Lines;
            _first = across ? pivot.FirstValue.Col1 : pivot.FirstValue.Row1;
            _count = Math.Min(_lines.Count, (across ? pivot.Range.To.Col1 : pivot.Range.To.Row1) - _first + 1);
            _places = new int[axis.Fields.Count];
            int place = across ? pivot.FirstColumnLabels : pivot.Range.From.Col1;
            for (int field = 0; field < _places.Length; field++)
            {
                _places[field] = place;
                place += !across && axis.Fields[field].SharesItsColumn ? 0 : 1;
            }

            _known = [.. _places.Select(static _ => (-1, (Cell?)null, 0))];
            _starts = [.. _places.Select(static _ => new List<int>())];
            for (int at = 0; at < _count; at++)
            {
                PivotLine line = _lines[at];
                for (int field = line.Level; field < _places.Length && line.Begins(field); field++)
                {
                    _starts[field].Add(at);
                }
            }
        }

        /// <summary>Whether its fields stand in more than one column, or in more than one row.</summary>
        internal bool HasTitles => _places.Length > 1 && _places[^1] > _places[0];

        /// <summary>Asks for the format of every label that the head of a page could have.</summary>
        internal void Prepare()
        {
            for (int at = 0; at < _count; at++)
            {
                if (_across || PageContent.RowAt(_sheet.Rows, _first + at) is not null)
                {
                    for (int field = 0; field < Owned(at); field++)
                    {
                        _ = LabelAt(at, field);
                    }
                }
            }
        }

        /// <summary>The labels that a row of a page has once more.</summary>
        internal IEnumerable<Cell> LabelsIn(int row, int firstRow, int firstColumn)
        {
            int at = (_across ? firstColumn : firstRow) - _first;
            if (at < 0 || at >= _count || (!_across && row != firstRow))
            {
                yield break;
            }

            for (int field = 0; field < Owned(at); field++)
            {
                if ((!_across || _places[field] == row) && LabelAt(at, field) is { } label)
                {
                    yield return label;
                }
            }
        }

        /// <summary>How many fields, from the outermost on, have their labels before the one that a line has itself.</summary>
        private int Owned(int line) => Math.Min(_lines[line].Level, _places.Length - 1);

        /// <summary>The label that a field has in a line, as it stands there once more.</summary>
        private Cell? LabelAt(int line, int field)
        {
            // Of the fields that share a column the innermost has its label there.
            if (_places[field] == _places[field + 1])
            {
                return null;
            }

            int start = _starts[field].BinarySearch(line);
            start = start >= 0 ? start : ~start - 1;
            if (start < 0 || Known(field, _starts[field][start]) is not { Label: { } label } known)
            {
                return null;
            }

            CellRef here = At(line, field);
            PivotLabelKind kind = field < _foldable && _lines[line].Kind is PivotLineKind.Item
                ? PivotLabelKind.Foldable
                : PivotLabelKind.None;
            return label with { Ref = here, XfIndex = _formatOf(known.Format, here, kind) };
        }

        private (int Line, Cell? Label, int Format) Known(int field, int line)
        {
            if (_known[field].Line != line)
            {
                CellRef from = At(line, field);
                Row? row = PageContent.RowAt(_sheet.Rows, from.Row1);
                Cell? label = row is null ? null : CenterContinuousRuns.CellAt(row, from.Col1);
                _known[field] = row is null || label is null || !PrintRegions.HasContent(label.Value)
                    ? (line, null, 0)
                    : (line, label, StyleTable.StyleIndexFor(label, row, _sheet.Columns));
            }

            return _known[field];
        }

        private CellRef At(int line, int field) =>
            _across ? new CellRef(_places[field], _first + line) : new CellRef(_first + line, _places[field]);
    }
}
