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
/// 1-based index, and the <c>$</c> markers accepted — surfaced by
/// <see cref="TryParse(ReadOnlySpan{char}, out int, out int, out bool, out bool)"/> and dropped by
/// every other entry point here.
/// </summary>
/// <remarks>
/// <para><b>Accepted, not discarded — §4.2 was amended.</b> The sentence this summary used to
/// quote ("the <c>$</c> markers accepted and discarded (absoluteness is irrelevant to cached
/// rendering)") is superseded: §4.2 now states the discriminator instead, which is whether the
/// reference names a <em>fixed area</em> or is <em>shifted</em>. Every consumer in this file's own
/// neighbourhood — a cell address, a merge, a hyperlink target, a CF <c>@sqref</c> range — names a
/// fixed area, and a fixed area does not move, so they still discard the markers and still take
/// the three-out overload. The one shifted reference in the engine at M1 is FS-04 §5.1's
/// <c>cellIs</c> operand, whose Δ shift moves the parts with no marker and holds the parts with
/// one, so <c>ConditionalFormattingReader</c> takes the five-out overload and FS-04 §2's
/// <c>CfOperand</c> carries what it reports.</para>
/// <para>Internal on purpose. §4.2's own rule — a reference outside the addressable range makes
/// the <em>cell</em> skipped with W1016 — belongs to the worksheet reader, which does not exist
/// yet; publishing a shape now would fix it before the module that has to live with it has an
/// opinion. What is shared here is only the token grammar, which §4.2 states once and every
/// reader of an A1 string needs, plus the two-corner rectangle that grammar composes into —
/// <c>hyperlink/@ref</c> (§4.8) and <c>mergeCell/@ref</c> (§4.7) are the same production.</para>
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
    internal static A1TokenKind TryParse(ReadOnlySpan<char> token, out int column, out int row) =>
        Scan(token, clip: false, out column, out row, out _, out _);

    /// <summary>
    /// The same token grammar, also reporting the two <c>$</c> markers — FS-04 §5.1's
    /// <c>cellref</c> operand, the one reference at M1 that is shifted rather than resolved.
    /// </summary>
    /// <param name="token">The token, with no surrounding whitespace.</param>
    /// <param name="column">The 1-based column, or 0 when the token names none.</param>
    /// <param name="row">The 1-based row, or 0 when the token names none.</param>
    /// <param name="columnAbsolute">Whether a <c>$</c> preceded the column letters.</param>
    /// <param name="rowAbsolute">Whether a <c>$</c> preceded the row digits.</param>
    /// <returns>
    /// The shape, or <see cref="A1TokenKind.None"/> when the token is malformed or addresses
    /// outside the sheet's range (§4.2).
    /// </returns>
    /// <remarks>
    /// Both flags are <see langword="false"/> on a refused token, so a caller that ignores the
    /// return value cannot read absoluteness out of a reference that was never parsed. On a
    /// <see cref="A1TokenKind.Column"/> or <see cref="A1TokenKind.Row"/> token the flag for the
    /// part the token does not state is <see langword="false"/> too — there is no marker on a part
    /// that is not there.
    /// </remarks>
    internal static A1TokenKind TryParse(
        ReadOnlySpan<char> token,
        out int column,
        out int row,
        out bool columnAbsolute,
        out bool rowAbsolute)
    {
        A1TokenKind kind = Scan(token, clip: false, out column, out row, out columnAbsolute, out rowAbsolute);
        if (kind == A1TokenKind.None)
        {
            columnAbsolute = false;
            rowAbsolute = false;
        }

        return kind;
    }

    /// <summary>
    /// The same token grammar with FS-01 §4.7's clip applied: a column or row past the grid's edge
    /// is <b>saturated</b> at that edge instead of refusing the token.
    /// </summary>
    /// <param name="token">The token, with no surrounding whitespace.</param>
    /// <param name="column">The 1-based column, never above <see cref="CellRef.MaxColumn"/>.</param>
    /// <param name="row">The 1-based row, never above <see cref="CellRef.MaxRow"/>.</param>
    /// <returns>The shape, or <see cref="A1TokenKind.None"/> when the token is malformed.</returns>
    /// <remarks>
    /// <para>§4.2 and §4.7 want opposite things from the same grammar. §4.2 makes a reference
    /// outside the grid a <em>skip</em> — the cell is dropped and W1016 says so — while §4.7 says
    /// "merges are clipped to sheet limits (clip silently)", which only means anything if the token
    /// naming the out-of-grid corner still parses. Hence one scanner and two edge rules rather than
    /// two grammars.</para>
    /// <para>What is <b>not</b> clipped is a token that names no column at all: four or more
    /// letters still fails, here as in
    /// <see cref="TryParse(ReadOnlySpan{char}, out int, out int)"/>. §4.7 clips a range to the grid; it
    /// does not repair a reference, and reading <c>AAAA1</c> as <c>XFD1</c> would be inventing a
    /// corner the file never wrote.</para>
    /// </remarks>
    internal static A1TokenKind TryParseClipped(ReadOnlySpan<char> token, out int column, out int row) =>
        Scan(token, clip: true, out column, out row, out _, out _);

    private static A1TokenKind Scan(
        ReadOnlySpan<char> token,
        bool clip,
        out int column,
        out int row,
        out bool columnAbsolute,
        out bool rowAbsolute)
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

        columnAbsolute = false;
        rowAbsolute = false;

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

        if (letters > 0 && !TryColumn(token, dollarBeforeLetters ? 1 : 0, letters, clip, out column))
        {
            return A1TokenKind.None;
        }

        if (digits > 0 && !TryRow(token[(index - digits)..], clip, out row))
        {
            return A1TokenKind.None;
        }

        // A marker belongs to the part it introduces, and is reported only once that part is known
        // to be there — so the flags are set per shape rather than off the two scan positions. A
        // bare row is the case that separates them: "$1" leaves its only '$' in the *letters* slot
        // because there are no letters for it to precede, and it is still an absolute row.
        if (letters > 0 && digits > 0)
        {
            columnAbsolute = dollarBeforeLetters;
            rowAbsolute = dollarBeforeDigits;
            return A1TokenKind.Cell;
        }

        // A '$' introduces the part that follows it, so one with nothing after it — "$A$" or
        // "$$1" — is markup no producer writes and no rule interprets.
        if (letters > 0)
        {
            if (dollarBeforeDigits)
            {
                return A1TokenKind.None;
            }

            columnAbsolute = dollarBeforeLetters;
            return A1TokenKind.Column;
        }

        if (digits > 0)
        {
            if (dollarBeforeLetters && dollarBeforeDigits)
            {
                return A1TokenKind.None;
            }

            rowAbsolute = dollarBeforeLetters || dollarBeforeDigits;
            return A1TokenKind.Row;
        }

        return A1TokenKind.None;
    }

    /// <summary>
    /// Parses an <c>ST_Ref</c> — one rectangle, written either as a single cell (<c>A1</c>) or as
    /// two corners (<c>A1:B5</c>) — with the corners ordered.
    /// </summary>
    /// <param name="text">The attribute value, with no surrounding whitespace.</param>
    /// <param name="range">The rectangle, or <see langword="default"/> when the text is not one.</param>
    /// <returns>Whether the text names a rectangle every corner of which §4.2 can address.</returns>
    /// <remarks>
    /// Cell tokens only. A row range (<c>1:3</c>) or a column range (<c>A:C</c>) is a
    /// <c>ST_Sqref</c> shape that §4.6's defined-name grammar admits and <c>ST_Ref</c> does not,
    /// so it fails here rather than being widened to the whole sheet — the caller reports a ref it
    /// cannot place and drops it, which is the outcome that cannot silently move content.
    /// </remarks>
    internal static bool TryParseRectangle(ReadOnlySpan<char> text, out CellRange range)
    {
        range = default;

        int separator = text.IndexOf(':');
        if (separator < 0)
        {
            if (TryParse(text, out int column, out int row) != A1TokenKind.Cell)
            {
                return false;
            }

            range = new CellRange(new CellRef(row, column), new CellRef(row, column));
            return true;
        }

        if (TryParse(text[..separator], out int fromColumn, out int fromRow) != A1TokenKind.Cell
            || TryParse(text[(separator + 1)..], out int toColumn, out int toRow) != A1TokenKind.Cell)
        {
            return false;
        }

        // "B5:A1" names the same rectangle as "A1:B5", so the corners are ordered here rather
        // than at every consumer that would otherwise have to cope with a From below its To.
        range = new CellRange(
            new CellRef(Math.Min(fromRow, toRow), Math.Min(fromColumn, toColumn)),
            new CellRef(Math.Max(fromRow, toRow), Math.Max(fromColumn, toColumn)));
        return true;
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
    private static bool TryColumn(ReadOnlySpan<char> token, int start, int length, bool clip, out int column)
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

        if (column <= CellRef.MaxColumn)
        {
            return column >= 1;
        }

        // Three letters reach ZZZ = 18 278, so the accumulation cannot overflow and the only way
        // out of range is past XFD: §4.2 refuses it, §4.7 clips to the edge.
        column = CellRef.MaxColumn;
        return clip;
    }

    private static bool TryRow(ReadOnlySpan<char> digits, bool clip, out int row)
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
                // Every remaining digit only makes it larger, so the answer is settled here — and
                // returning now is also what keeps the accumulation inside an int for a token
                // carrying a hundred digits.
                row = CellRef.MaxRow;
                return clip;
            }
        }

        return row >= 1;
    }
}
