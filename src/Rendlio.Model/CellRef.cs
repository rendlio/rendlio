namespace Rendlio.Model;

/// <summary>
/// A 1-based cell address (FS-01 §4.1, §4.2). A struct because a large sheet holds one per
/// cell: two ints beat a reference plus a heap object by an order of magnitude at a million
/// cells, which is the budget §3 sets.
/// </summary>
/// <param name="Row1">The row, 1-based.</param>
/// <param name="Col1">The column, 1-based — <c>A</c> is 1, <c>XFD</c> is 16 384.</param>
public readonly record struct CellRef(int Row1, int Col1)
{
    /// <summary>The highest addressable row (§4.2).</summary>
    public const int MaxRow = 1_048_576;

    /// <summary>The highest addressable column — <c>XFD</c> (§4.2).</summary>
    public const int MaxColumn = 16_384;

    /// <summary>
    /// Whether the address lies inside the sheet's addressable range (§4.2). A reference outside
    /// it names no cell in any workbook, whatever the markup says.
    /// </summary>
    public bool IsAddressable => Row1 is >= 1 and <= MaxRow && Col1 is >= 1 and <= MaxColumn;
}

/// <summary>A rectangular block of cells (FS-01 §4.1), inclusive at both corners.</summary>
/// <param name="From">The top-left corner.</param>
/// <param name="To">The bottom-right corner.</param>
public readonly record struct CellRange(CellRef From, CellRef To);
