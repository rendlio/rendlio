using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>Where the next shown column of a sheet stands, to the right or to the left.</summary>
/// <remarks>
/// A run of hidden columns is gone over once and not again for every text beside it: a file of a megabyte can hold two
/// hundred thousand texts that run on over sixteen thousand hidden columns, and one by one they took four minutes.
/// </remarks>
/// <param name="width">The width of a column by its 1-based number; zero for a hidden one.</param>
internal sealed class ShownColumns(Func<int, double> width)
{
    private const int Unknown = -1;

    private int[]? _right;
    private int[]? _left;

    /// <summary>The first shown column, from one on.</summary>
    /// <param name="column">The 1-based column to begin with.</param>
    /// <param name="step">1 to go to the right, -1 to go to the left.</param>
    /// <returns>
    /// The column itself if it is shown; where no shown one follows, the number behind the last column or before the
    /// first.
    /// </returns>
    internal int From(int column, int step)
    {
        int[] known = step > 0 ? _right ??= None() : _left ??= None();
        int end = column;
        while (IsColumn(end) && known[end] == Unknown && width(end) <= 0.0)
        {
            end += step;
        }

        int shown = IsColumn(end) && known[end] != Unknown ? known[end] : end;
        for (int hidden = column; hidden != end; hidden += step)
        {
            known[hidden] = shown;
        }

        return shown;
    }

    private static bool IsColumn(int column) => column is >= 1 and <= CellRef.MaxColumn;

    private static int[] None()
    {
        int[] none = new int[CellRef.MaxColumn + 1];
        Array.Fill(none, Unknown);
        return none;
    }
}
