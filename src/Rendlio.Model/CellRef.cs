using System.Globalization;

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

    /// <summary>
    /// The address as an A1 reference — <c>A1</c>, <c>XFD1048576</c> — for a report location or a
    /// warning message.
    /// </summary>
    /// <returns>The reference, with no <c>$</c> markers.</returns>
    /// <remarks>
    /// <para>The inverse of §4.2's algorithm, so that <c>value(A) = 1</c> makes the arithmetic
    /// bijective rather than positional: the letters are a bijective base-26 numeral, which is why
    /// the loop subtracts one before each division.</para>
    /// <para>It formats an address <see cref="IsAddressable"/> rejects, deliberately — the
    /// W1016 that reports such a cell has to name it, and a formatter that refused would leave
    /// the message with nothing to quote.</para>
    /// </remarks>
    public string ToA1()
    {
        // Four, not three: XFD is the last addressable column, but §4.2's W1016 path formats the
        // column past it and a fourth letter has to fit.
        Span<char> letters = stackalloc char[4];
        int at = letters.Length;
        for (int remaining = Col1; remaining > 0 && at > 0; remaining = (remaining - 1) / 26)
        {
            letters[--at] = (char)('A' + ((remaining - 1) % 26));
        }

        return string.Concat(letters[at..], Row1.ToString(CultureInfo.InvariantCulture));
    }
}

/// <summary>A rectangular block of cells (FS-01 §4.1), inclusive at both corners.</summary>
/// <param name="From">The top-left corner.</param>
/// <param name="To">The bottom-right corner.</param>
public readonly record struct CellRange(CellRef From, CellRef To);
