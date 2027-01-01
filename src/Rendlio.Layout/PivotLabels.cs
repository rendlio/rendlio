using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>Which cells of a sheet are labels of a pivot table that keep room for the button that folds an item (FS-03 §8.11).</summary>
/// <remarks>
/// The items of every field that has another behind it on its axis. Fields that share a column, the compact form, share
/// this too: there the innermost has the room as well, and the names of the values, although nothing of them folds.
/// </remarks>
internal sealed class PivotLabels
{
    private static readonly PivotLabels None = new(MergeIndex.Empty, []);

    private readonly MergeIndex _ranges;
    private readonly Dictionary<CellRange, SheetPivotTable> _pivots;

    private PivotLabels(MergeIndex ranges, Dictionary<CellRange, SheetPivotTable> pivots)
    {
        _ranges = ranges;
        _pivots = pivots;
    }

    /// <summary>Whether the sheet has no such label.</summary>
    internal bool IsEmpty => _pivots.Count == 0;

    /// <summary>The labels of a sheet.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <returns>The labels.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="sheet"/> is <see langword="null"/>.</exception>
    internal static PivotLabels Of(Sheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        var pivots = new Dictionary<CellRange, SheetPivotTable>();
        foreach (SheetPivotTable pivot in sheet.PivotTables)
        {
            if (pivot is { FoldButtons: true } and ({ Rows.Fields.Count: > 1 } or { Columns.Fields.Count: > 1 }))
            {
                _ = pivots.TryAdd(pivot.Range, pivot);
            }
        }

        return pivots.Count == 0 ? None : new PivotLabels(new MergeIndex([.. pivots.Keys]), pivots);
    }

    /// <summary>What one cell is.</summary>
    /// <param name="cell">The cell.</param>
    /// <returns><see cref="PivotLabelKind.None"/> for one that is no such label.</returns>
    internal PivotLabelKind At(CellRef cell)
    {
        if (_ranges.Covering(cell.Row1, cell.Col1) is not CellRange range)
        {
            return PivotLabelKind.None;
        }

        SheetPivotTable pivot = _pivots[range];
        (int firstRow, int firstColumn) = pivot.FirstValue;
        if (cell.Row1 >= firstRow && cell.Col1 < firstColumn)
        {
            return cell.Row1 - firstRow < pivot.Rows.Lines.Count
                ? OfRow(pivot, pivot.Rows.Lines[cell.Row1 - firstRow], cell.Col1 - pivot.Range.From.Col1)
                : PivotLabelKind.None;
        }

        int field = cell.Row1 - pivot.FirstColumnLabels;
        return field >= 0
            && cell.Col1 >= firstColumn
            && cell.Col1 - firstColumn < pivot.Columns.Lines.Count
            && pivot.Columns.Lines[cell.Col1 - firstColumn].Kind is PivotLineKind.Item
            && Folds(pivot.Columns.Fields, field)
                ? PivotLabelKind.Foldable
                : PivotLabelKind.None;
    }

    /// <summary>A cell beside the values; <paramref name="column"/> is counted from the first of the pivot table.</summary>
    /// <remarks>Every line of items counts: where the table repeats a label, the label has the room again.</remarks>
    private static PivotLabelKind OfRow(SheetPivotTable pivot, PivotLine line, int column)
    {
        IReadOnlyList<PivotAxisField> fields = pivot.Rows.Fields;
        int first = 0;
        while (column > 0 && first < fields.Count)
        {
            column -= fields[first].SharesItsColumn ? 0 : 1;
            first++;
        }

        if (column > 0 || first >= fields.Count || line.Kind is not PivotLineKind.Item)
        {
            return PivotLabelKind.None;
        }

        bool shared = first < fields.Count - 1 && fields[first].SharesItsColumn;
        return !shared && !Folds(fields, first) ? PivotLabelKind.None
            : shared && pivot.Indent == 0 && !line.Begins(first) ? PivotLabelKind.FoldableInSteps
            : PivotLabelKind.Foldable;
    }

    /// <summary>Whether there is something to fold under an item of a field: the items of another. The names of values are none.</summary>
    internal static bool Folds(IReadOnlyList<PivotAxisField> fields, int field)
    {
        if (field >= fields.Count || fields[field].IsValues)
        {
            return false;
        }

        int behind = field + 1;
        while (behind < fields.Count && fields[behind].IsValues)
        {
            behind++;
        }

        return behind < fields.Count;
    }
}
