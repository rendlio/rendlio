using System.Diagnostics.CodeAnalysis;
using System.Text;
using Rendlio.Model;

namespace Rendlio.Ooxml;

/// <summary>
/// FS-01 §4.6's reference grammar, and nothing else:
/// <code>
/// refUnion  := ref (',' ref)*
/// ref       := sheet '!' area
/// sheet     := unquoted-name | "'" (char | "''")* "'"
/// area      := $A$1-style rect ($A$1:$B$5 | $A$1) | rowRange ($1:$3) | colRange ($A:$C)
/// </code>
/// </summary>
/// <remarks>
/// <para>A defined name whose text does not match is not an error and is not dropped: §4.6 makes
/// it W1023, ignored for print, and still reported. So this type answers one question — does the
/// text denote a literal union of areas — and the caller decides what that means.</para>
/// <para>There is no whitespace production in the grammar and none is admitted here. Nor is there
/// a production for a formula, a constant, a 3-D reference or an external reference: those simply
/// fail, which is the outcome §4.6 assigns them.</para>
/// <para>The one place the grammar leaves a hole is <c>unquoted-name</c>, which §4.6 does not
/// define. The three characters the grammar itself spends are excluded — <c>!</c> ends the sheet
/// part, <c>,</c> separates refs, <c>'</c> introduces the quoted form — and every other character
/// is admitted, because narrowing it further would be inventing a sheet-naming rule the FS does
/// not state. FS-01 OPEN-18 records the consequence.</para>
/// </remarks>
public static class DefinedNameGrammar
{
    private const char SheetSeparator = '!';
    private const char RefSeparator = ',';
    private const char Quote = '\'';
    private const char AreaSeparator = ':';

    /// <summary>
    /// Parses a defined name's text as a reference union.
    /// </summary>
    /// <param name="text">The <c>definedName</c> element's text content, verbatim.</param>
    /// <param name="areas">
    /// The areas in the order written, or <see langword="null"/> when the text is not a reference
    /// union.
    /// </param>
    /// <returns>Whether the text matched the grammar.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    public static bool TryParse(string text, [NotNullWhen(true)] out IReadOnlyList<NameArea>? areas)
    {
        ArgumentNullException.ThrowIfNull(text);

        areas = null;
        if (text.Length == 0)
        {
            return false;
        }

        var parsed = new List<NameArea>();
        int index = 0;
        while (true)
        {
            if (!TryReadSheet(text, ref index, out string? sheet)
                || index >= text.Length
                || text[index] != SheetSeparator)
            {
                return false;
            }

            index++;

            // An area holds no commas, so the next one — or the end of the text — is exactly
            // where this ref stops. No lookahead subtler than that is needed.
            int end = text.IndexOf(RefSeparator, index);
            if (end < 0)
            {
                end = text.Length;
            }

            if (!TryReadArea(text.AsSpan(index, end - index), out NameAreaKind kind, out CellRange range))
            {
                return false;
            }

            parsed.Add(new NameArea(sheet, kind, range));
            index = end;
            if (index == text.Length)
            {
                areas = parsed;
                return true;
            }

            // A trailing separator with no ref after it is not "(',' ref)*".
            index++;
            if (index == text.Length)
            {
                return false;
            }
        }
    }

    private static bool TryReadSheet(string text, ref int index, [NotNullWhen(true)] out string? sheet)
    {
        sheet = null;
        if (index >= text.Length)
        {
            return false;
        }

        return text[index] == Quote
            ? TryReadQuotedSheet(text, ref index, out sheet)
            : TryReadUnquotedSheet(text, ref index, out sheet);
    }

    private static bool TryReadQuotedSheet(string text, ref int index, [NotNullWhen(true)] out string? sheet)
    {
        sheet = null;
        int position = index + 1;
        var name = new StringBuilder();
        while (position < text.Length)
        {
            if (text[position] != Quote)
            {
                name.Append(text[position]);
                position++;
                continue;
            }

            // "'" (char | "''")* "'" — a doubled quote is one apostrophe in the name, a single
            // one closes it. Which of the two it is can only be told by looking ahead.
            if (position + 1 < text.Length && text[position + 1] == Quote)
            {
                name.Append(Quote);
                position += 2;
                continue;
            }

            index = position + 1;
            sheet = name.ToString();
            return sheet.Length > 0;
        }

        return false;
    }

    private static bool TryReadUnquotedSheet(string text, ref int index, [NotNullWhen(true)] out string? sheet)
    {
        int start = index;
        while (index < text.Length
            && text[index] != SheetSeparator
            && text[index] != RefSeparator
            && text[index] != Quote)
        {
            index++;
        }

        sheet = text[start..index];
        return sheet.Length > 0;
    }

    private static bool TryReadArea(ReadOnlySpan<char> area, out NameAreaKind kind, out CellRange range)
    {
        kind = NameAreaKind.Rectangle;
        range = default;

        int separator = area.IndexOf(AreaSeparator);
        if (separator < 0)
        {
            // "$A$1" — a single cell is the degenerate rectangle. §4.6 spells it as one of the
            // rect forms, so it is not a fourth kind.
            if (A1Reference.TryParse(area, out int column, out int row) != A1TokenKind.Cell)
            {
                return false;
            }

            range = new CellRange(new CellRef(row, column), new CellRef(row, column));
            return true;
        }

        ReadOnlySpan<char> left = area[..separator];
        ReadOnlySpan<char> right = area[(separator + 1)..];

        // A second ':' would make this neither a rect nor a row/column range; the right-hand
        // token carries it into A1Reference, which refuses it.
        A1TokenKind leftKind = A1Reference.TryParse(left, out int leftColumn, out int leftRow);
        A1TokenKind rightKind = A1Reference.TryParse(right, out int rightColumn, out int rightRow);
        if (leftKind != rightKind)
        {
            return false;
        }

        switch (leftKind)
        {
            case A1TokenKind.Cell:
                kind = NameAreaKind.Rectangle;
                range = Ordered(leftRow, leftColumn, rightRow, rightColumn);
                return true;

            case A1TokenKind.Row:
                // §4.6's rowRange spans the sheet's width, which is also the clamp FS-03 §4.1
                // asks a consumer to apply — done once, here.
                kind = NameAreaKind.RowRange;
                range = Ordered(leftRow, 1, rightRow, CellRef.MaxColumn);
                return true;

            case A1TokenKind.Column:
                kind = NameAreaKind.ColumnRange;
                range = Ordered(1, leftColumn, CellRef.MaxRow, rightColumn);
                return true;

            default:
                return false;
        }
    }

    // A rectangle is its two corners, and "$B$5:$A$1" names the same rectangle as "$A$1:$B$5" —
    // so the corners are ordered here rather than at every consumer that would otherwise have to
    // cope with a From below its To.
    private static CellRange Ordered(int rowA, int columnA, int rowB, int columnB) => new(
        new CellRef(Math.Min(rowA, rowB), Math.Min(columnA, columnB)),
        new CellRef(Math.Max(rowA, rowB), Math.Max(columnA, columnB)));
}
