using System.Globalization;
using System.Text;
using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// The address a <c>HYPERLINK</c> formula names (FS-03 §15.1). No formula is calculated: read are texts,
/// cells, and both put together with <c>&amp;</c> or <c>CONCATENATE</c>, which is how lists of links are
/// written, and a call inside <c>IF</c> or <c>IFERROR</c> when the cell shows that it was the one taken.
/// Everything else has no answer here, and the report says so.
/// </summary>
internal static class LinkFormulaAddress
{
    // A formula that names an address is short and hardly nested. Without an end, a hundred thousand cells
    // that share one long formula would keep the layout busy for as long as whoever made the file likes.
    private const int MaxDepth = 8;
    private const int MaxLength = 1_024;

    /// <summary>What a cell's formula makes of it, as far as reading tells.</summary>
    /// <param name="formula">The formula and its cell.</param>
    /// <param name="sheet">The sheet the cell is on.</param>
    /// <param name="workbook">The workbook, for a reference to another sheet.</param>
    /// <param name="address">
    /// The address as the formula gives it, or <see langword="null"/> when the cell shows a value that is no link.
    /// </param>
    /// <returns>False when it takes more than reading to find the address.</returns>
    internal static bool TryRead(LinkFormula formula, Sheet sheet, LinkTargets workbook, out string? address)
    {
        address = null;
        if (formula.Text.Length > MaxLength)
        {
            return false;
        }

        (bool read, address) = Address(formula.Text, formula, sheet, workbook, MaxDepth);
        return read;
    }

    private static (bool Read, string? Address) Address(
        string expression,
        LinkFormula formula,
        Sheet sheet,
        LinkTargets workbook,
        int depth)
    {
        if (!expression.Contains("HYPERLINK", StringComparison.OrdinalIgnoreCase))
        {
            return (true, null);
        }

        expression = expression.Trim();
        string? shown = Shown(sheet, formula.Cell);
        if (depth == 0)
        {
            return default;
        }

        if (Inside(expression, "HYPERLINK") is { } inside)
        {
            // Without a second argument the cell shows the address itself.
            List<string> arguments = Split(inside, ',');
            string? address = Text(arguments[0], formula, sheet, workbook, depth - 1)
                ?? (arguments.Count == 1 && shown is { Length: > 0 } ? shown : null);
            return (address is not null, address);
        }

        return Inside(expression, "IF") is { } choice && Split(choice, ',') is [_, var yes, var no]
            ? OneOf(yes, no)
            : Inside(expression, "IFERROR") is { } attempt && Split(attempt, ',') is [var value, var otherwise]
                ? OneOf(value, otherwise)
                : default;

        // The cell shows one of the two. If it is not what the one gives, it is the other.
        (bool Read, string? Address) OneOf(string one, string other) =>
            IsNotShown(other) ? Address(one, formula, sheet, workbook, depth - 1)
            : IsNotShown(one) ? Address(other, formula, sheet, workbook, depth - 1)
            : default;

        bool IsNotShown(string side) =>
            shown is not null
            && Text(Inside(side.Trim(), "HYPERLINK") is { } call ? Split(call, ',')[^1] : side, formula, sheet, workbook, depth - 1)
                is { } text
            && !string.Equals(text, shown, StringComparison.Ordinal);
    }

    /// <summary>The text an expression gives, or <see langword="null"/> for one that is not only read.</summary>
    private static string? Text(string expression, LinkFormula formula, Sheet sheet, LinkTargets workbook, int depth)
    {
        if (depth == 0)
        {
            return null;
        }

        List<string> parts = Split(expression, '&');
        if (parts.Count == 1 && Inside(expression.Trim(), "CONCATENATE") is { } inside)
        {
            parts = Split(inside, ',');
        }
        else if (parts.Count == 1)
        {
            string term = expression.Trim();
            return Literal(term) ?? Reference(term, formula, sheet, workbook);
        }

        var joined = new StringBuilder();
        foreach (string part in parts)
        {
            if (Text(part, formula, sheet, workbook, depth - 1) is not { } text
                || joined.Append(text).Length > IrLinkUri.MaxLength)
            {
                return null;
            }
        }

        return joined.ToString();
    }

    /// <summary>What stands between the parentheses of a call of <paramref name="function"/> that is the whole expression.</summary>
    private static string? Inside(string expression, string function)
    {
        if (!expression.StartsWith(function + "(", StringComparison.OrdinalIgnoreCase) || !expression.EndsWith(')'))
        {
            return null;
        }

        // The closing parenthesis has to be the one of this call: F(1)&G(2) ends in one too.
        string inside = expression[(function.Length + 1)..^1];
        return Closes(inside) ? inside : null;
    }

    private static bool Closes(string text)
    {
        int depth = 0;
        foreach ((char character, _) in Outside(text))
        {
            depth += character switch { '(' or '{' => 1, ')' or '}' => -1, _ => 0 };
            if (depth < 0)
            {
                return false;
            }
        }

        return depth == 0;
    }

    /// <summary>Cuts at a character wherever it stands outside of texts, sheet names, parentheses and braces.</summary>
    private static List<string> Split(string text, char separator)
    {
        List<string> parts = [];
        int from = 0;
        int depth = 0;
        foreach ((char character, int at) in Outside(text))
        {
            depth += character switch { '(' or '{' => 1, ')' or '}' => -1, _ => 0 };
            if (character == separator && depth == 0)
            {
                parts.Add(text[from..at]);
                from = at + 1;
            }
        }

        parts.Add(text[from..]);
        return parts;
    }

    /// <summary>The characters outside of a text in quotation marks or a sheet name in apostrophes.</summary>
    /// <remarks>A doubled mark inside ends the text and begins the next one, which comes to the same.</remarks>
    private static IEnumerable<(char Character, int At)> Outside(string text)
    {
        char quote = '\0';
        for (int at = 0; at < text.Length; at++)
        {
            char character = text[at];
            if (quote != '\0')
            {
                quote = character == quote ? '\0' : quote;
            }
            else if (character is '"' or '\'')
            {
                quote = character;
            }
            else
            {
                yield return (character, at);
            }
        }
    }

    /// <summary>A text in quotation marks, with each doubled one inside it single.</summary>
    private static string? Literal(string term)
    {
        if (term.Length < 2 || term[0] != '"' || term[^1] != '"')
        {
            return null;
        }

        string inside = term[1..^1];
        string single = inside.Replace("\"\"", "\"", StringComparison.Ordinal);

        // A mark that is not doubled ends the text before the end of the term.
        return inside.Count(static c => c == '"') == 2 * single.Count(static c => c == '"') ? single : null;
    }

    /// <summary>The text of a cell that is referred to, on this sheet or another.</summary>
    private static string? Reference(string term, LinkFormula formula, Sheet sheet, LinkTargets workbook)
    {
        int mark = term.LastIndexOf('!');
        if (mark >= 0)
        {
            string name = term[..mark];
            if (name.Length > 2 && name[0] == '\'' && name[^1] == '\'')
            {
                name = name[1..^1].Replace("''", "'", StringComparison.Ordinal);
            }

            if (workbook.SheetNamed(name) is not { } other)
            {
                return null;
            }

            sheet = other;
        }

        return TryCell(term.AsSpan(mark + 1), formula, out CellRef cell) ? Shown(sheet, cell) : null;
    }

    /// <summary><c>B7</c>, <c>$B7</c>, <c>B$7</c> or <c>$B$7</c>, moved as far as the formula was filled.</summary>
    private static bool TryCell(ReadOnlySpan<char> token, LinkFormula formula, out CellRef cell)
    {
        cell = default;
        int at = 0;
        bool columnStays = Take(token, ref at, '$');
        int column = 0;
        for (; at < token.Length && char.IsAsciiLetter(token[at]) && column <= CellRef.MaxColumn; at++)
        {
            column = (column * 26) + (char.ToUpperInvariant(token[at]) - 'A' + 1);
        }

        bool rowStays = Take(token, ref at, '$');
        if (column == 0
            || at == token.Length
            || !int.TryParse(token[at..], NumberStyles.None, CultureInfo.InvariantCulture, out int row))
        {
            return false;
        }

        column += columnStays ? 0 : formula.Cell.Col1 - formula.WrittenFor.Col1;
        row += rowStays ? 0 : formula.Cell.Row1 - formula.WrittenFor.Row1;
        if (column is < 1 or > CellRef.MaxColumn || row is < 1 or > CellRef.MaxRow)
        {
            return false;
        }

        cell = new CellRef(row, column);
        return true;
    }

    private static bool Take(ReadOnlySpan<char> token, ref int at, char expected)
    {
        if (at >= token.Length || token[at] != expected)
        {
            return false;
        }

        at++;
        return true;
    }

    /// <summary>
    /// The value of a cell as <c>&amp;</c> puts it into a text: a whole number with all of its up to 15
    /// digits, whatever its format. A number with decimals and a truth value have no answer, because Excel
    /// writes both in the language it runs in; nor has a formula without a result.
    /// </summary>
    private static string? Shown(Sheet sheet, CellRef at)
    {
        Row? row = PageContent.RowAt(sheet.Rows, at.Row1);
        Cell? cell = row is null ? null : CenterContinuousRuns.CellAt(row, at.Col1);
        return cell?.Value switch
        {
            null => string.Empty,
            CellValue.Blank => cell.Formula is null ? string.Empty : null,
            CellValue.Text text => string.Concat(text.Value.Runs.Select(static run => run.Text)),
            CellValue.Number { Value: var number } when double.IsInteger(number) && Math.Abs(number) < 1e15 =>
                ((long)number).ToString(CultureInfo.InvariantCulture),
            _ => null,
        };
    }
}
