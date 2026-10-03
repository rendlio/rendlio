using Rendlio.Model;

namespace Rendlio.Ooxml;

/// <summary>
/// What one A1 token turned out to name: a cell, a bare column, or a bare row. The three cases
/// are what FS-01 §4.6's <c>area</c> production is built out of.
/// </summary>
internal enum A1TokenKind
{
    /// <summary>The token is not a well-formed A1 token at all.</summary>
    None,

    /// <summary>Column letters and row digits: <c>$A$1</c>, <c>A1</c>.</summary>
    Cell,

    /// <summary>Column letters only: <c>$A</c>, <c>A</c>.</summary>
    Column,

    /// <summary>Row digits only: <c>$1</c>, <c>1</c>.</summary>
    Row,
}

/// <summary>
/// A1 reference parsing per FS-01 §4.2: column letters to a 1-based index, row digits to a
/// 1-based index, and the <c>$</c> markers accepted and discarded ("absoluteness is irrelevant
/// to cached rendering").
/// </summary>
/// <remarks>
/// <para>Internal on purpose. §4.2's own rule — a reference outside the addressable range makes
/// the <em>cell</em> skipped with W1016 — belongs to the worksheet reader, which does not exist
/// yet; publishing a shape now would fix it before the module that has to live with it has an
/// opinion. What is shared here is only the token grammar, which §4.2 states once and every
/// reader of an A1 string needs.</para>
/// <para>Column letters are matched <b>uppercase only</b>, as §4.2 writes them ("column letters
/// L1..Ln (A–Z, at most 3) … with value(A)=1"). Admitting lowercase would widen the grammar the
/// FS states, and the cost of not admitting it is a reported refusal (W1023 for a defined name)
/// rather than a silent misread — see FS-01 OPEN-18.</para>
/// </remarks>
internal static class A1Reference
{
    /// <summary>
    /// Column letters per token. §4.2: "at most 3" — <c>XFD</c> is the last column, so a fourth
    /// letter cannot name one.
    /// </summary>
    internal const int MaxColumnLetters = 3;

    /// <summary>
    /// Parses one A1 token — optional <c>$</c>, optional column letters, optional <c>$</c>,
    /// optional row digits — and says which of the three shapes it is.
    /// </summary>
    /// <param name="token">The token, with no surrounding whitespace.</param>
    /// <param name="column">The 1-based column, or 0 when the token names none.</param>
    /// <param name="row">The 1-based row, or 0 when the token names none.</param>
    /// <returns>
    /// The shape, or <see cref="A1TokenKind.None"/> when the token is malformed or addresses
    /// outside the sheet's range (§4.2).
    /// </returns>
    internal static A1TokenKind TryParse(ReadOnlySpan<char> token, out int column, out int row)
    {
        column = 0;
        row = 0;

        int index = 0;
        bool dollarBeforeLetters = Consume(token, ref index, '$');

        int letters = index;
        while (index < token.Length && token[index] is >= 'A' and <= 'Z')
        {
            index++;
        }

        letters = index - letters;
        bool dollarBeforeDigits = Consume(token, ref index, '$');

        int digits = index;
        while (index < token.Length && token[index] is >= '0' and <= '9')
        {
            index++;
        }

        digits = index - digits;

        // Trailing anything means the token was never one of the three shapes: a partial match
        // must fail rather than silently address whatever prefix happened to parse.
        if (index != token.Length)
        {
            return A1TokenKind.None;
        }

        if (letters > 0 && !TryColumn(token, dollarBeforeLetters ? 1 : 0, letters, out column))
        {
            return A1TokenKind.None;
        }

        if (digits > 0 && !TryRow(token[(index - digits)..], out row))
        {
            return A1TokenKind.None;
        }

        if (letters > 0 && digits > 0)
        {
            return A1TokenKind.Cell;
        }

        // A '$' introduces the part that follows it, so one with nothing after it — "$A$" or
        // "$$1" — is markup no producer writes and no rule interprets.
        if (letters > 0)
        {
            return dollarBeforeDigits ? A1TokenKind.None : A1TokenKind.Column;
        }

        if (digits > 0)
        {
            return dollarBeforeLetters && dollarBeforeDigits ? A1TokenKind.None : A1TokenKind.Row;
        }

        return A1TokenKind.None;
    }

    private static bool Consume(ReadOnlySpan<char> token, ref int index, char expected)
    {
        if (index >= token.Length || token[index] != expected)
        {
            return false;
        }

        index++;
        return true;
    }

    /// <summary>
    /// §4.2's column algorithm: <c>col = Σ (value(Li) × 26^(n−i))</c> with <c>value(A) = 1</c>.
    /// </summary>
    private static bool TryColumn(ReadOnlySpan<char> token, int start, int length, out int column)
    {
        column = 0;
        if (length > MaxColumnLetters)
        {
            return false;
        }

        for (int index = start; index < start + length; index++)
        {
            column = (column * 26) + (token[index] - 'A' + 1);
        }

        return column is >= 1 and <= CellRef.MaxColumn;
    }

    private static bool TryRow(ReadOnlySpan<char> digits, out int row)
    {
        row = 0;

        // Accumulated by hand rather than through int.TryParse so that a row number wider than
        // an int — which a hostile file can write and which §4.2's range refuses anyway — is a
        // refusal rather than an overflow to guard against.
        foreach (char digit in digits)
        {
            row = (row * 10) + (digit - '0');
            if (row > CellRef.MaxRow)
            {
                return false;
            }
        }

        return row >= 1;
    }
}
