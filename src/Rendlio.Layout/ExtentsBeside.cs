using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// How much room columns or rows outside an area's grid take together. A merged range is laid out over all of its
/// columns and rows, also over those that no page shows (FS-03 §8.9, measured).
/// </summary>
/// <remarks>
/// A range may end in the last of 1,048,576 rows, so the rows that the sheet does not state are counted and not walked.
/// </remarks>
internal sealed class ExtentsBeside
{
    private readonly int[] _stated;
    private readonly double[] _before;
    private readonly double _otherPt;

    private ExtentsBeside(int[] stated, IEnumerable<double> extents, double otherPt)
    {
        _stated = stated;
        _before = new double[stated.Length + 1];
        _otherPt = otherPt;
        int at = 0;
        foreach (double extent in extents)
        {
            _before[at + 1] = _before[at] + extent;
            at++;
        }
    }

    /// <summary>Every column of the sheet.</summary>
    /// <param name="widthPt">The width of one, by its 1-based number.</param>
    /// <returns>Their widths.</returns>
    internal static ExtentsBeside Columns(Func<int, double> widthPt)
    {
        int[] all = [.. Enumerable.Range(1, CellRef.MaxColumn)];
        return new ExtentsBeside(all, all.Select(widthPt), otherPt: 0.0);
    }

    /// <summary>Every row of the sheet, as high as the file states it: one that states no height has the sheet's.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="printed">The workbook's printed grid.</param>
    /// <param name="scalePercent">The scale the sheet is printed at.</param>
    /// <returns>Their heights.</returns>
    internal static ExtentsBeside Rows(Sheet sheet, PrintedGrid printed, int scalePercent)
    {
        double defaultPt = SheetGridBuilder.DefaultRowHeightPt(sheet.Format, printed);
        return new ExtentsBeside(
            [.. sheet.Rows.Select(static row => row.Index1)],
            sheet.Rows.Select(row => Of(row)),
            Of(row: null));

        double Of(Row? row) => SheetGridBuilder.RowIsHidden(row, sheet.Format.ZeroHeight)
            ? 0.0
            : PrintedGrid.AtScale(row?.HeightPt is double stated ? printed.RowHeightPt(GridMath.ClampStoredHeight(stated)) : defaultPt, scalePercent);
    }

    /// <summary>What a run of columns or rows takes.</summary>
    /// <param name="first">The first one, 1-based.</param>
    /// <param name="last">The last one, inclusive; before the first one for none.</param>
    /// <returns>Their extents together, in points.</returns>
    internal double SumPt(int first, int last)
    {
        if (first > last)
        {
            return 0.0;
        }

        int from = At(first);
        int to = At(last + 1);
        return _before[to] - _before[from] + ((last - first + 1 - (to - from)) * _otherPt);
    }

    /// <summary>How many of the stated ones stand before an index.</summary>
    private int At(int index)
    {
        int at = Array.BinarySearch(_stated, index);
        return at < 0 ? ~at : at;
    }
}
