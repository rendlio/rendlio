using System.Globalization;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// One <c>cfRule/formula</c> child as a formula the external engine can be handed — FS-04 §5.11's
/// "the text of <c>cfRule/formula[1]</c>".
/// </summary>
/// <remarks>
/// <para><b>Why the text has to be rebuilt at all.</b> FS-01's parse classifies every
/// <c>&lt;formula&gt;</c> child against §5.1's operand grammar before this module sees it, and §2's
/// <see cref="CfOperand"/> keeps the <em>value</em> of the four kinds the grammar admits — a double,
/// an unquoted string, a flag, an address and its two <c>$</c> markers — while only
/// <see cref="CfOperandKind.Expression"/> carries characters. §5.1 needs no more than that, because
/// it resolves those four itself. §5.11 does: an <c>expression</c> rule's condition is whatever the
/// file wrote, and a file may write <c>A1</c> or <c>TRUE</c> there as legitimately as
/// <c>WEEKDAY(D$1,2)&gt;5</c>.</para>
/// <para><b>What is verbatim and what is re-spelled.</b> An <see cref="CfOperandKind.Expression"/>
/// operand is the file's characters, unchanged — the only shape a CF condition realistically takes,
/// and the one every fixture in this tree exercises. The other four are re-spelled from the parsed
/// value: the reference with its own <c>$</c> markers (lossless), the boolean as <c>TRUE</c>/
/// <c>FALSE</c> (lossless up to the case the file wrote), the string re-quoted with <c>""</c>
/// escaping (lossless), and the number through an invariant round-trip, which is the one that can
/// differ from the file's characters — <c>1.0</c> comes back as <c>1</c>. It is the same value and
/// the engine answers the same thing for it; what it is not is byte-identical, and this paragraph is
/// the record rather than a silence.</para>
/// <para><b>Nothing here parses.</b> Re-spelling a value this module already holds is not tokenising
/// formula text, which FS-11 §1 constraint 1 reserves to detection.</para>
/// </remarks>
internal static class CfOperandText
{
    /// <summary>The operand as formula text.</summary>
    /// <param name="operand">The <c>&lt;formula&gt;</c> child, as FS-01's parse classified it.</param>
    /// <returns>
    /// The text, or <see langword="null"/> when the operand's payload does not match its kind — a
    /// shape the parse front cannot produce and a hand-built record can.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="operand"/> is null.</exception>
    internal static string? Of(CfOperand operand)
    {
        ArgumentNullException.ThrowIfNull(operand);

        return operand.Kind switch
        {
            CfOperandKind.Expression => operand.Str,

            // §5.1's `string` production, inverted: '"' (any char, '""' escapes a quote) '"'.
            CfOperandKind.Text => operand.Str is string literal
                ? "\"" + literal.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""
                : null,

            CfOperandKind.Boolean => operand.Bool switch
            {
                true => "TRUE",
                false => "FALSE",
                _ => null,
            },

            // "R", the invariant round-trip FS-01 §4.3 parses a cached `v` with, so the value the
            // engine is handed is the value the parse read.
            CfOperandKind.Number => operand.Number is double number
                ? number.ToString("R", CultureInfo.InvariantCulture)
                : null,

            CfOperandKind.Reference => operand.Ref is CellRef reference
                ? Address(reference, operand.ColAbsolute, operand.RowAbsolute)
                : null,

            _ => null,
        };
    }

    /// <summary>An A1 address with the two <c>$</c> markers the file wrote.</summary>
    private static string Address(CellRef reference, bool columnAbsolute, bool rowAbsolute) =>
        (columnAbsolute ? "$" : string.Empty)
        + Column(reference.Col1)
        + (rowAbsolute ? "$" : string.Empty)
        + reference.Row1.ToString(CultureInfo.InvariantCulture);

    /// <summary>A 1-based column index as its A1 letters.</summary>
    private static string Column(int column)
    {
        Span<char> letters = stackalloc char[3];
        int at = letters.Length;

        for (int rest = column; rest > 0; rest = (rest - 1) / 26)
        {
            letters[--at] = (char)('A' + ((rest - 1) % 26));
        }

        return new string(letters[at..]);
    }
}
