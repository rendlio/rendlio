using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// Which rows, or which columns, of a sheet are hidden: for a table that counts the others (FS-01 §6.9), and for the
/// lines at the end of a page, which ask the next cell that is shown.
/// </summary>
internal sealed class HiddenLines
{
    /// <summary>The hidden ones in ascending order; the shown ones where <see cref="_othersHidden"/>.</summary>
    private readonly int[] _listed;

    private readonly bool _othersHidden;

    /// <summary>For a caller that has nothing to ask: no line is hidden.</summary>
    internal static HiddenLines None { get; } = new([], othersHidden: false);

    private HiddenLines(int[] listed, bool othersHidden)
    {
        _listed = listed;
        _othersHidden = othersHidden;
    }

    /// <summary>The rows of a sheet: with <c>@zeroHeight</c>, one the file does not state is hidden too.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <returns>Its hidden rows.</returns>
    internal static HiddenLines Rows(Sheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        bool others = sheet.Format.ZeroHeight;
        return new HiddenLines(
            [.. sheet.Rows.Where(row => (row.Hidden || row.HeightPt is 0.0) != others).Select(static row => row.Index1)],
            others);
    }

    /// <summary>The columns of a sheet.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <returns>Its hidden columns.</returns>
    internal static HiddenLines Columns(Sheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        var hidden = new List<int>();
        int next = 1;
        foreach (ColumnSpan span in sheet.Columns
            .Where(static span => span.Hidden || span.WidthChars is 0.0)
            .OrderBy(static span => span.Min))
        {
            for (next = Math.Max(next, span.Min); next <= Math.Min(span.Max, CellRef.MaxColumn); next++)
            {
                hidden.Add(next);
            }
        }

        return new HiddenLines([.. hidden], othersHidden: false);
    }

    /// <summary>Whether one is hidden.</summary>
    /// <param name="line">Its 1-based index.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    internal bool Contains(int line) => Array.BinarySearch(_listed, line) >= 0 != _othersHidden;

    /// <summary>How many are shown from one up to another, that one not included.</summary>
    /// <param name="first">The 1-based index of the first.</param>
    /// <param name="end">The index behind the last.</param>
    /// <returns>The count.</returns>
    internal int ShownIn(int first, int end)
    {
        if (end <= first)
        {
            return 0;
        }

        int listed = Before(end) - Before(first);
        return _othersHidden ? listed : end - first - listed;
    }

    private int Before(int line)
    {
        int at = Array.BinarySearch(_listed, line);
        return at < 0 ? ~at : at;
    }
}
