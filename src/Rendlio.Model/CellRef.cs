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
    /// <para><b>Total, and deliberately so.</b> It formats an address
    /// <see cref="IsAddressable"/> rejects, because the W1016 that reports such a cell has to name
    /// it and a formatter that threw would turn a reportable finding into an unhandled exception
    /// (exit 5) on input FS-12 requires be refused gracefully. Every positive
    /// <see cref="Col1"/> up to <see cref="int.MaxValue"/> is spelled in full; a
    /// <see cref="Col1"/> of zero or below names no column and contributes no letters, so the
    /// result is the row number alone.</para>
    /// </remarks>
    public string ToA1()
    {
        // Seven, which is what bijective base-26 needs for int.MaxValue: six letters reach
        // 321 272 406 and the seventh covers the rest of the range. Not four — the widest column
        // the engine itself formats is 16 385 (XFE, three letters, §4.2's W1016 path) — but this
        // is public surface over an unvalidated struct, and a buffer sized to the engine's own
        // needs would silently return a *wrong* reference for a column a consumer can construct.
        Span<char> letters = stackalloc char[7];
        int at = letters.Length;
        for (int remaining = Col1; remaining > 0; remaining = (remaining - 1) / 26)
        {
            letters[--at] = (char)('A' + ((remaining - 1) % 26));
        }

        return string.Concat(letters[at..], Row1.ToString(CultureInfo.InvariantCulture));
    }

    /// <inheritdoc/>
    public override int GetHashCode() => KeyHash.Of(Row1, Col1);
}

/// <summary>A rectangular block of cells (FS-01 §4.1), inclusive at both corners.</summary>
/// <param name="From">The top-left corner.</param>
/// <param name="To">The bottom-right corner.</param>
public readonly record struct CellRange(CellRef From, CellRef To);
