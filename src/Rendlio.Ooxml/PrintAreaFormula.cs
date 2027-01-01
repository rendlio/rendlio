using System.Globalization;
using System.Text;
using Rendlio.Model;

namespace Rendlio.Ooxml;

/// <summary>
/// FS-01 §4.6: the areas a name gives that is a formula, <c>OFFSET(Data!$A$1,0,0,COUNTA(Data!$A:$A),5)</c> for one.
/// It is a print area, or what a chart or a linked shape shows (<see cref="NamedCells"/>).
/// </summary>
/// <remarks>
/// <para>
/// Excel works such a name out each time it prints. Here it is worked out from the values that are printed, with the
/// functions such names are written with. All of them were compared with Excel's own pages (FS-01 §4.6). Whatever
/// else a formula has in it, or needs a result that is not there, is not guessed at: the name then has no areas, and
/// the report says so.
/// </para>
/// <para>
/// One instance reads all the names of a workbook, on one allowance: a name can call other names and count whole
/// columns, and a small file could ask for that as often as whoever made it likes.
/// </para>
/// </remarks>
internal sealed class PrintAreaFormula
{
    /// <summary>What the formulas of one workbook may cost: a step is a term, or a row or a cell looked at.</summary>
    internal const long MaxSteps = 20_000_000;

    // Excel's own two limits: the characters of a formula, and those of a text.
    private const int MaxLength = 8_192;
    private const int MaxText = 32_767;

    // Parentheses, calls and names inside each other. Excel allows 64 calls.
    private const int MaxDepth = 64;
    private const int MaxAreas = 1_024;

    private readonly Dictionary<string, Sheet> _sheets = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (string Sheet, SheetTable Table)> _tables = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(string Name, int? Sheet), DefinedName> _names = [];
    private long _steps;

    /// <summary>Whether the last formula names cells that are not there: <c>#REF!</c>, a table or a part of one.</summary>
    private bool _isGone;

    /// <summary>Binds the reader to a workbook whose sheets have been read.</summary>
    /// <param name="workbook">The workbook.</param>
    /// <param name="steps">The allowance; <see cref="MaxSteps"/> but for a test.</param>
    internal PrintAreaFormula(WorkbookModel workbook, long steps = MaxSteps)
    {
        _steps = steps;
        foreach (Sheet sheet in workbook.Sheets)
        {
            _sheets.TryAdd(sheet.Name, sheet);
            foreach (SheetTable table in sheet.Tables)
            {
                _tables.TryAdd(table.Name, (sheet.Name, table));
            }
        }

        foreach (DefinedName name in workbook.DefinedNames)
        {
            _names.TryAdd((name.Name.ToUpperInvariant(), name.LocalSheetId), name);
        }
    }

    private enum Kind
    {
        /// <summary>Not to be told: a function that is not read, or a result that is not there.</summary>
        Unknown,
        Error,

        /// <summary>An argument that is not there, or an empty cell.</summary>
        Nothing,
        Number,
        Text,
        Truth,
        Areas,

        /// <summary>What <c>ROW</c> and <c>COLUMN</c> give, and what is worked out from it: a value for each row or column.</summary>
        List,

        /// <summary>The first of many references, which a function of a whole list takes as it stands and no other function does.</summary>
        First,
    }

    /// <summary>The areas a formula gives on a sheet.</summary>
    /// <param name="text">The text of the name.</param>
    /// <param name="sheet">The sheet it is the print area of.</param>
    /// <returns>The areas in their order, or an empty list when the formula gives none, or none that can be told.</returns>
    internal IReadOnlyList<NameArea> AreasOf(string text, Sheet sheet) =>
        Find(text, sheet) is { Kind: NameTargetKind.Cells } cells ? cells.Areas : [];

    /// <summary>What a formula comes to, areas or not.</summary>
    /// <param name="text">The text of a name, or the formula a shape is linked to.</param>
    /// <param name="sheet">
    /// The sheet a reference without one is on: that of a print area. A chart and a shape have none for a name, and
    /// <c>INDIRECT("B2")</c> gives an error there.
    /// </param>
    /// <param name="inName">Whether it is a name, where every reference that is written out states its sheet.</param>
    /// <returns>Its areas, or what it is in place of them.</returns>
    internal NameTarget Find(string text, Sheet? sheet, bool inName = true)
    {
        _isGone = false;
        Value value = Evaluate(text, sheet, depth: 0, inName);

        // Of cells that are gone Excel makes #REF! when it opens the file. That alone is no reference any more, and
        // inside a function it is an error like any other.
        bool isNowhere = _isGone && !text.Contains('(', StringComparison.Ordinal);
        return value.Kind switch
        {
            Kind.Areas => new NameTarget(value.IsReference ? NameTargetKind.Cells : NameTargetKind.ValuesOfCells, value.Areas!),
            Kind.Error or Kind.Unknown when isNowhere => new NameTarget(NameTargetKind.Nowhere, []),
            Kind.Error => new NameTarget(NameTargetKind.Error, []),
            Kind.Unknown or Kind.First => new NameTarget(NameTargetKind.NotTold, []),
            _ => new NameTarget(NameTargetKind.Value, []),
        };
    }

    private Value Evaluate(string text, Sheet? sheet, int depth, bool inName, bool inList = false, bool isReference = false)
    {
        if (text.Length > MaxLength || depth > MaxDepth || !Charge(text.Length / 8))
        {
            return default;
        }

        var cursor = new Cursor(text, sheet, depth, inName) { Lists = inList ? 1 : 0, IsReference = isReference };
        Value value = isReference ? Span(cursor) : Union(cursor);
        cursor.SkipBlanks();
        return cursor.AtEnd && !cursor.Failed ? value : default;
    }

    private bool Charge(long steps)
    {
        // Kept from going round: a list over whole columns costs up to 10 to the 17th at once.
        _steps = Math.Max(-1, _steps - Math.Max(1, steps));
        return _steps >= 0;
    }

    private Sheet? NamedSheet(string name) => _sheets.GetValueOrDefault(name);

    // ---- the grammar, loosest first ------------------------------------------------------------------------------

    /// <summary>What stands between two parentheses, or the whole formula: areas put one after the other by commas.</summary>
    private Value Union(Cursor at)
    {
        Value value = Comparison(at);
        while (at.Take(','))
        {
            Value next = Comparison(at);
            value = (value.Kind, next.Kind) switch
            {
                (Kind.Areas, Kind.Areas) when value.IsReference && next.IsReference
                    && value.Areas!.Count + next.Areas!.Count <= MaxAreas
                    && Charge(value.Areas.Count + next.Areas.Count) => Value.Of([.. value.Areas, .. next.Areas]),
                (Kind.Error, _) or (_, Kind.Error) => Value.Error,
                _ => default,
            };
        }

        return value;
    }

    private Value Comparison(Cursor at)
    {
        Value value = Joined(at);
        while (at.TakeComparison() is { } operation)
        {
            value = Each(given => Compare(given[0], given[1], operation), value, Joined(at));
        }

        return value;
    }

    private Value Joined(Cursor at)
    {
        Value value = Sum(at);
        while (at.Take('&'))
        {
            value = Each(
                given => Shown(given[0]) is { } one && Shown(given[1]) is { } other
                    && one.Length + other.Length <= MaxText
                    && Charge(one.Length + other.Length)
                        ? Value.Of(one + other)
                        : EitherError(given[0], given[1]),
                value,
                Sum(at));
        }

        return value;
    }

    private Value Sum(Cursor at)
    {
        Value value = Product(at);
        while (at.TakeAny('+', '-') is { } operation)
        {
            value = Calculate(value, Product(at), operation == '+' ? static (a, b) => a + b : static (a, b) => a - b);
        }

        return value;
    }

    private Value Product(Cursor at)
    {
        Value value = Power(at);
        while (at.TakeAny('*', '/') is { } operation)
        {
            value = Calculate(value, Power(at), operation == '*' ? static (a, b) => a * b : static (a, b) => a / b);
        }

        return value;
    }

    private Value Power(Cursor at)
    {
        Value value = Signed(at);
        while (at.Take('^'))
        {
            value = Calculate(value, Signed(at), Math.Pow);
        }

        return value;
    }

    // In Excel the sign goes before the power: -2^2 is 4.
    private Value Signed(Cursor at)
    {
        bool negative = false;
        bool signed = false;
        while (at.TakeAny('+', '-') is { } sign)
        {
            signed = true;
            negative ^= sign == '-';
        }

        Value value = Shared(at);
        if (negative || (signed && value.Kind != Kind.Areas))
        {
            value = Calculate(value, Value.Of(negative ? -1.0 : 1.0), static (a, b) => a * b);
        }

        while (at.Take('%'))
        {
            value = Calculate(value, Value.Of(100.0), static (a, b) => a / b);
        }

        return value;
    }

    /// <summary>Two areas with nothing but blanks between them: the cells both have.</summary>
    private Value Shared(Cursor at)
    {
        Value value = Span(at);
        while (value.Kind == Kind.Areas && at.BlanksBeforeATerm())
        {
            Value next = Span(at);
            value = value.One is { } a && next.One is { } b && SameSheet(a, b)
                ? Area(
                    a.Sheet,
                    Math.Max(a.Range.From.Row1, b.Range.From.Row1),
                    Math.Max(a.Range.From.Col1, b.Range.From.Col1),
                    Math.Min(a.Range.To.Row1, b.Range.To.Row1),
                    Math.Min(a.Range.To.Col1, b.Range.To.Col1))
                : default;
        }

        return value;
    }

    /// <summary>Two references with a colon between them: everything from the one to the other.</summary>
    private Value Span(Cursor at)
    {
        Value value = Term(at, sheet: null);
        while (at.Take(':'))
        {
            Value next = Term(at, value.One?.Sheet);
            value = value.One is { } a && next.One is { } b && SameSheet(a, b)
                ? Area(
                    a.Sheet,
                    Math.Min(a.Range.From.Row1, b.Range.From.Row1),
                    Math.Min(a.Range.From.Col1, b.Range.From.Col1),
                    Math.Max(a.Range.To.Row1, b.Range.To.Row1),
                    Math.Max(a.Range.To.Col1, b.Range.To.Col1))
                : EitherError(value, next);
        }

        return value;
    }

    /// <summary>A number, a text, a call, a reference or a name, or what stands in parentheses.</summary>
    /// <param name="at">The place in the formula.</param>
    /// <param name="sheet">The sheet of the cells before the colon, which holds for <c>$B$4</c> and not for a name.</param>
    private Value Term(Cursor at, string? sheet)
    {
        if (!Charge(1))
        {
            return at.Fail();
        }

        at.SkipBlanks();
        switch (at.Next)
        {
            case '(':
                return at.Deeper() ? Closed(at, Union) : at.Fail();
            case '"':
                return at.TakeText() is { } text ? Value.Of(text) : at.Fail();
            case '#':
                return Gone(at);
            case (>= '0' and <= '9') or '.':
                return at.TakeNumber() is { } number ? Value.Of(number) : at.Fail();
            default:
                break;
        }

        string? word = at.TakeQuotedName() ?? at.TakeWord();
        if (word is null)
        {
            return at.Fail();
        }

        string? written = null;
        if (at.Next == '!')
        {
            at.Take('!');
            sheet = written = word;
            word = at.TakeWord();
            if (word is null)
            {
                return Gone(at);
            }
        }
        else if (at.Next == '(')
        {
            string function = word.ToUpperInvariant();
            return at.Deeper() ? Closed(at, inside => Call(function, Arguments(inside, function), at)) : at.Fail();
        }
        else if (at.Next == '[')
        {
            return at.TakeTablePart() is { } parts ? TablePart(word, parts) : at.Fail();
        }

        return Reference(at, sheet, word) ?? Named(at, written, word);
    }

    private Value Gone(Cursor at)
    {
        _isGone = at.TakeError();
        return _isGone ? Value.Error : at.Fail();
    }

    private static Value Closed(Cursor at, Func<Cursor, Value> read)
    {
        at.Take('(');
        Value value = read(at);
        if (!at.Take(')'))
        {
            return at.Fail();
        }

        at.Higher();
        return value;
    }

    private List<Value> Arguments(Cursor at, string function)
    {
        List<Value> arguments = [];
        at.SkipBlanks();
        if (at.Next == ')')
        {
            return arguments;
        }

        int taken = TakesLists(function) ? 1 : 0;
        at.Lists += taken;
        do
        {
            at.SkipBlanks();
            arguments.Add(at.Next is ',' or ')' ? Value.Missing : Comparison(at));
        }
        while (!at.Failed && at.Take(','));

        at.Lists -= taken;
        return arguments;
    }

    /// <summary><c>$B$7</c>, <c>$A:$C</c> or <c>$2:$9</c>; <see langword="null"/> for a word that is none of them.</summary>
    private Value? Reference(Cursor at, string? sheet, string word)
    {
        A1TokenKind kind = A1Reference.TryParse(word.ToUpperInvariant(), out int column, out int row);

        // A column or a row alone is a word like any other: TAX is a name, and a column.
        if (kind == A1TokenKind.None || (kind != A1TokenKind.Cell && at.Next != ':'))
        {
            return null;
        }

        // In a name every reference states its sheet: Excel opens no file with one that does not.
        string? on = sheet ?? (at.InName ? null : at.Sheet?.Name);
        if (on is null || NamedSheet(on) is null)
        {
            return kind != A1TokenKind.Cell ? at.Fail() : on is null && at.InName ? default(Value) : Value.Error;
        }

        if (kind == A1TokenKind.Cell)
        {
            // Without its $ a reference in a name moves with the cell that is selected, but not here: a sheet prints as
            // if A1 were, whichever cell is.
            return Area(on, row, column, row, column);
        }

        at.Take(':');
        string? second = at.TakeWord();
        if (second is null
            || A1Reference.TryParse(second.ToUpperInvariant(), out int toColumn, out int toRow) != kind)
        {
            return at.Fail();
        }

        return kind == A1TokenKind.Column
            ? Area(on, 1, Math.Min(column, toColumn), CellRef.MaxRow, Math.Max(column, toColumn))
            : Area(on, Math.Min(row, toRow), 1, Math.Max(row, toRow), CellRef.MaxColumn);
    }

    /// <summary>
    /// The cells that a part of a table stands for: <c>Orders[Amount]</c>, <c>Orders[[#Headers],[#Data],[Amount]]</c>.
    /// </summary>
    /// <param name="name">The name of the table.</param>
    /// <param name="parts">What stands in the brackets: columns, and <c>#All</c> and its like for rows.</param>
    private Value TablePart(string name, List<string> parts)
    {
        if (!_tables.TryGetValue(name, out (string Sheet, SheetTable Table) found))
        {
            _isGone = true;
            return default;
        }

        if (!Charge(found.Table.Columns.Count))
        {
            return default;
        }

        CellRange all = found.Table.Range;
        (int From, int To) data = (
            all.From.Row1 + (found.Table.HeaderRow ? 1 : 0),
            all.To.Row1 - (found.Table.TotalRow ? 1 : 0));
        (int From, int To)? rows = null;
        (int From, int To)? columns = null;
        foreach (string part in parts)
        {
            if (!part.StartsWith('#'))
            {
                if (ColumnOf(found.Table, part) is not { } column)
                {
                    _isGone = !part.StartsWith('@');
                    return default;
                }

                columns = With(columns, (column, column));
                continue;
            }

            (int From, int To)? these = part.ToUpperInvariant() switch
            {
                "#ALL" => (all.From.Row1, all.To.Row1),
                "#DATA" => data,
                "#HEADERS" when found.Table.HeaderRow => (all.From.Row1, all.From.Row1),
                "#TOTALS" when found.Table.TotalRow => (all.To.Row1, all.To.Row1),
                _ => null,
            };
            if (these is not { } span)
            {
                // A header or a total row that the table does not have is an error.
                _isGone = part.ToUpperInvariant() is "#HEADERS" or "#TOTALS";
                return _isGone ? Value.Error : default;
            }

            rows = With(rows, span);
        }

        (int top, int bottom) = rows ?? data;
        (int left, int right) = columns ?? (all.From.Col1, all.To.Col1);
        return Area(found.Sheet, top, left, bottom, right);

        static (int From, int To) With((int From, int To)? before, (int From, int To) more) =>
            before is { } known ? (Math.Min(known.From, more.From), Math.Max(known.To, more.To)) : more;
    }

    /// <summary>The column of a table with a name that is written as in a formula: <c>'</c> stands before a sign with a meaning.</summary>
    private static int? ColumnOf(SheetTable table, string written)
    {
        var name = new StringBuilder();
        for (int at = 0; at < written.Length; at++)
        {
            at += written[at] == '\'' && at + 1 < written.Length ? 1 : 0;
            name.Append(written[at]);
        }

        string wanted = name.ToString().Trim();
        for (int column = 0; column < table.Columns.Count; column++)
        {
            if (SameText(table.Columns[column].Trim(), wanted))
            {
                return table.Range.From.Col1 + column;
            }
        }

        return null;
    }

    private Value Named(Cursor at, string? sheet, string word)
    {
        if (sheet is null && (IsWord("TRUE") || IsWord("FALSE")))
        {
            return Value.Of(IsWord("TRUE"));
        }

        // A name of the sheet itself counts only with the sheet before it: without, Excel finds the workbook's or none.
        int? scope = null;
        if (sheet is not null)
        {
            if (NamedSheet(sheet) is not { } on)
            {
                return default;
            }

            scope = on.Index;
        }

        if (!_names.TryGetValue((word.ToUpperInvariant(), scope), out DefinedName? name))
        {
            // A table without a part of it is a word that only INDIRECT is given.
            return sheet is null && _tables.ContainsKey(word) ? TablePart(word, []) : default;
        }

        // What INDIRECT is given is one area, and no name for a formula or for several (measured).
        if (at.IsReference && name.Areas.Count != 1)
        {
            return Value.Error;
        }

        if (name.Areas.Count > 0)
        {
            return Charge(name.Areas.Count) ? Value.Of(name.Areas) : default;
        }

        // All of a name is worked out as inside a function that takes lists, and the name is the first reference of it.
        Value value = Evaluate(name.Text, at.Sheet, at.Depth + 1, inName: true, inList: true);
        return value.Kind == Kind.First ? value with { Kind = Kind.Areas } : value;

        bool IsWord(string other) => string.Equals(word, other, StringComparison.OrdinalIgnoreCase);
    }

    // ---- the functions -------------------------------------------------------------------------------------------

    /// <summary>The functions that take a list whole. Any other is given its first value.</summary>
    private static bool TakesLists(string function) => function is "COUNTA" or "COUNT" or "SUM" or "MAX" or "MIN" or "AND" or "OR";

    private Value Call(string function, List<Value> given, Cursor at) => (function, given.Count) switch
    {
        ("OFFSET", >= 3 and <= 5) => OfList(Offset(given), given, at),
        ("INDEX", 2 or 3) => Index(given),
        ("INDIRECT", 1) => OfList(Indirect(Scalar(given[0]), at), given, at),

        // With a condition for each row Excel gives the values of the cells it chooses, and no reference to them.
        ("IF", 2 or 3) => given[0].Kind == Kind.List ? Each(If, [.. given]) : If([.. given]),
        ("CHOOSE", >= 2) => given[0].Kind == Kind.List ? Each(Choose, [.. given]) : Choose([.. given]),
        ("IFERROR", 2) => given[0].Kind == Kind.List
            ? Each(static one => one[0].Kind == Kind.Error ? one[1] : one[0], [.. given])
            : Copied(Scalar(given[0]).Kind == Kind.Error ? given[1] : given[0]),
        ("COUNTA" or "COUNT" or "SUM" or "MAX" or "MIN", >= 1) => Total(function, given, at),
        ("AND" or "OR", >= 1) => AndOr(function, given),
        ("MATCH", 3) when given[2].Kind == Kind.List => default,
        ("MATCH", 2 or 3) => Each(
            wanted => Match(wanted[0], given[1], given.Count == 3 ? Whole(given[2]) : 1.0),
            given[0]),
        ("ROWS", 1) => given[0].Block is { } rows ? Value.Of(Rows(rows)) : default,
        ("COLUMNS", 1) => given[0].Block is { } columns ? Value.Of(Columns(columns)) : default,
        ("ROW", 1) => given[0].One is { Range: var rows }
            ? Value.Of(new ValueList(rows.To.Row1 - rows.From.Row1 + 1, 1, 1, 1, (row, _) => Value.Of((double)rows.From.Row1 + row)))
            : default,
        ("COLUMN", 1) => given[0].One is { Range: var columns }
            ? Value.Of(new ValueList(1, columns.To.Col1 - columns.From.Col1 + 1, 1, 1, (_, column) => Value.Of((double)columns.From.Col1 + column)))
            : default,

        // The cell a name is asked from is A1.
        ("ROW", 0) => Value.Of(new ValueList(1, 1, 1, 1, static (_, _) => Value.Of(1.0))),
        ("NOT", 1) => Each(one => Truth(one[0]) is { } truth ? Value.Of(!truth) : EitherError(one[0], default), given[0]),
        ("INT", 1) => Calculate(given[0], Value.Of(0.0), static (a, _) => Math.Floor(a)),
        _ => default,
    };

    private Value If(Value[] given) => Truth(given[0]) switch
    {
        true => given[1],
        false => given.Length == 3 ? given[2] : Value.Of(false),
        null => EitherError(Scalar(given[0]), default),
    };

    private Value Choose(Value[] given) => Whole(given[0]) is { } number
        ? number >= 1 && number < given.Length ? given[(int)number] : Value.Error
        : EitherError(Scalar(given[0]), default);

    /// <summary>
    /// A function of single values. Where one of them is a list, so is what it gives: its value for every row and column.
    /// </summary>
    /// <remarks>
    /// One row or one column serves for all the others. Past the end of the shorter of two longer ones Excel has #N/A,
    /// and an empty cell in a list is a nought (measured). Of the cells of an area nothing is told.
    /// </remarks>
    private Value Each(Func<Value[], Value> function, params Value[] given)
    {
        (int rows, int columns, int depth, long cost) = (0, 0, 0, 1);
        for (int i = 0; i < given.Length; i++)
        {
            if (given[i].Listed is { } list)
            {
                (rows, columns) = (Math.Max(rows, list.Rows), Math.Max(columns, list.Columns));
                (depth, cost) = (Math.Max(depth, list.Depth), cost + list.Cost);
            }
            else
            {
                given[i] = Scalar(given[i]);
            }
        }

        if (rows == 0)
        {
            return function(given);
        }

        // A value is asked for through all the functions it goes through, one inside the other.
        if (depth >= MaxDepth || Array.Exists(given, static one => one.Kind == Kind.Unknown))
        {
            return default;
        }

        var each = new Value[given.Length];
        return Value.Of(new ValueList(rows, columns, depth + 1, cost, (row, column) =>
        {
            for (int i = 0; i < given.Length; i++)
            {
                each[i] = given[i].Listed is { } list ? list[row, column] : given[i];
            }

            Value value = function(each);
            return value.IsMissing ? Value.Of(0.0) : value;
        }));
    }

    /// <summary>A reference whose place or size was the first value of a list.</summary>
    /// <remarks>
    /// Inside a function that takes lists Excel makes one reference for each value. <c>SUM</c>, <c>ROW</c> and the colon
    /// then take the first, but <c>ROWS</c> counts them and most others give an error (measured).
    /// </remarks>
    private static Value OfList(Value value, List<Value> given, Cursor at) =>
        at.Lists == 0 || !given.Exists(static one => one.Kind == Kind.List) ? value
            : value.Kind == Kind.Areas ? value with { Kind = Kind.First }
            : default;

    /// <summary>What <c>IFERROR</c> makes of an argument: the values that stand in the cells, and no reference to them.</summary>
    /// <remarks>
    /// So it is no print area, neither alone nor through another function (measured), but it can be counted and added.
    /// In the copy an empty cell is a nought and an error is the other argument, so of an area that holds either
    /// nothing is told.
    /// </remarks>
    private Value Copied(Value value)
    {
        if (value.Kind != Kind.Areas)
        {
            return value.Kind == Kind.First ? default : value;
        }

        if (value.Block is { } one && Rows(one) == 1 && Columns(one) == 1)
        {
            return Scalar(value);
        }

        foreach (NameArea area in value.Areas!)
        {
            double filled = Cells(area).Count(static cell => cell.Value is not (CellValue.Blank or CellValue.Error));
            if (filled < Rows(area) * Columns(area))
            {
                return default;
            }
        }

        return value with { IsReference = false };
    }

    private Value Offset(List<Value> given)
    {
        if (given[0].Kind == Kind.Error)
        {
            return Value.Error;
        }

        if (given[0].One is not { } from
            || Whole(given[1]) is not { } down
            || Whole(given[2]) is not { } right)
        {
            return default;
        }

        double? rows = given.Count > 3 && !given[3].IsMissing ? Number(given[3]) : Rows(from);
        double? columns = given.Count > 4 && !given[4].IsMissing ? Number(given[4]) : Columns(from);
        if (rows is not { } height || columns is not { } width)
        {
            return default;
        }

        double top = from.Range.From.Row1 + down;
        double left = from.Range.From.Col1 + right;
        double bottom = Last(top, height);
        double end = Last(left, width);
        return height == 0 || width == 0
            ? Value.Error
            : Area(from.Sheet, Math.Min(top, bottom), Math.Min(left, end), Math.Max(top, bottom), Math.Max(left, end));

        // Of less than one row the part behind the point is cut off too: half a row goes from its own row to the one
        // above it, and half a row upwards to the one below it (measured).
        static double Last(double first, double size) => first + Math.Truncate(size) + (size > 0 ? -1 : 1);
    }

    private Value Index(List<Value> given)
    {
        if (given[0].Kind == Kind.Error)
        {
            return Value.Error;
        }

        if (given[0].Block is not { } from || Number(given[1]) is not { } row || (given.Count == 3 ? Number(given[2]) : 0.0) is not { } column)
        {
            return default;
        }

        // -0.5 is an error, and 0.5 is nought (measured).
        if (row < 0 || column < 0)
        {
            return Value.Error;
        }

        (row, column) = (Math.Truncate(row), Math.Truncate(column));

        // One number counts along an area that has one row or one column.
        if (given.Count == 2)
        {
            if (Rows(from) == 1)
            {
                (row, column) = (1, row);
            }
            else if (Columns(from) > 1)
            {
                return Value.Error;
            }
        }

        if (row > Rows(from) || column > Columns(from))
        {
            return Value.Error;
        }

        // Nought is all of them. A part of a copy is a copy.
        Value part = Area(
            from.Sheet,
            row == 0 ? from.Range.From.Row1 : from.Range.From.Row1 + row - 1,
            column == 0 ? from.Range.From.Col1 : from.Range.From.Col1 + column - 1,
            row == 0 ? from.Range.To.Row1 : from.Range.From.Row1 + row - 1,
            column == 0 ? from.Range.To.Col1 : from.Range.From.Col1 + column - 1);
        return part with { IsReference = given[0].IsReference };
    }

    // The text is one reference, or a name for one, and never a formula. A blank before it is an error (measured).
    private Value Indirect(Value text, Cursor at)
    {
        if (text.Kind != Kind.Text || text.Written!.Contains('(', StringComparison.Ordinal))
        {
            return EitherError(text, default);
        }

        Value value = text.Written.StartsWith(' ') || text.Written.AsSpan().Count(':') > 1
            ? Value.Error
            : Evaluate(text.Written, at.Sheet, at.Depth + 1, inName: false, isReference: true);
        return value.Kind == Kind.Areas ? value : EitherError(value, default);
    }

    private Value AndOr(string function, List<Value> given)
    {
        bool all = true;
        bool any = false;
        foreach (Value one in given)
        {
            long told = 0;
            foreach (Value each in one.Listed is { } list ? Values(list) : [one])
            {
                if (one.Kind == Kind.List && each.Kind == Kind.Text)
                {
                    continue;
                }

                if (Truth(each) is not { } truth)
                {
                    return EitherError(Scalar(each), default);
                }

                told++;
                all &= truth;
                any |= truth;
            }

            // Texts in a list do not count, but a list of nothing else is an error (measured).
            if (told == 0 || _steps < 0)
            {
                return _steps < 0 || given.Count > 1 ? default : Value.Error;
            }
        }

        return Value.Of(function == "AND" ? all : any);
    }

    /// <summary>All the values of a list, one row after the other. What they cost is asked for before the first.</summary>
    private IEnumerable<Value> Values(ValueList list)
    {
        if (!Charge(list.Cost * list.Rows * list.Columns))
        {
            yield break;
        }

        for (int row = 0; row < list.Rows; row++)
        {
            for (int column = 0; column < list.Columns; column++)
            {
                yield return list[row, column];
            }
        }
    }

    private Value Total(string function, List<Value> given, Cursor at)
    {
        double sum = 0.0;
        double largest = double.NegativeInfinity;
        double smallest = double.PositiveInfinity;
        long filled = 0;
        long numbers = 0;
        foreach (Value one in given)
        {
            if (one.Kind == Kind.Unknown || (one.Kind == Kind.First && at.Lists > 0))
            {
                return default;
            }

            if (one.Listed is { } list)
            {
                // Of a list only the numbers count, and a truth is none there.
                foreach (Value each in Values(list))
                {
                    if (each.Kind == Kind.Unknown || (each.Kind == Kind.Error && function is not ("COUNT" or "COUNTA")))
                    {
                        return EitherError(each, default);
                    }

                    filled++;
                    if (each.Kind == Kind.Number)
                    {
                        Add(each.Amount);
                    }
                }

                if (_steps < 0)
                {
                    return default;
                }

                continue;
            }

            if (one.Areas is null)
            {
                filled++;
                if (function != "COUNTA")
                {
                    if (Number(one) is not { } number)
                    {
                        return EitherError(one, default);
                    }

                    Add(number);
                }

                continue;
            }

            foreach (NameArea area in one.Areas!)
            {
                foreach (Cell cell in Cells(area))
                {
                    bool hasNoResult = cell.Value is CellValue.Blank && cell.Formula is not null;
                    filled += hasNoResult || cell.Value is not CellValue.Blank ? 1 : 0;
                    if (function == "COUNTA")
                    {
                        continue;
                    }

                    if (hasNoResult)
                    {
                        return default;
                    }

                    if (cell.Value is CellValue.Error && function != "COUNT")
                    {
                        return Value.Error;
                    }

                    if (cell.Value is CellValue.Number number)
                    {
                        Add(number.Value);
                    }
                }

                if (_steps < 0)
                {
                    return default;
                }
            }
        }

        return Value.Of(function switch
        {
            "COUNTA" => filled,
            "COUNT" => numbers,
            "SUM" => sum,
            "MAX" => numbers == 0 ? 0.0 : largest,
            _ => numbers == 0 ? 0.0 : smallest,
        });

        void Add(double number)
        {
            numbers++;
            sum += number;
            largest = Math.Max(largest, number);
            smallest = Math.Min(smallest, number);
        }
    }

    /// <summary>The place of a value in a row or a column, counted from 1.</summary>
    /// <remarks>
    /// With 1 Excel halves a list that it takes for sorted. What it finds in one that is not sorted is told only where
    /// no value is past the wanted one, which is how the end of a column is looked for: <c>MATCH(9E+99,A:A)</c>. With
    /// -1 it goes down the list, sorted or not, to the first equal value or the last before a smaller one.
    /// </remarks>
    private Value Match(Value wanted, Value list, double? order)
    {
        if (order is not { } way
            || wanted.Kind is not (Kind.Number or Kind.Text)
            || list.Block is not { } line
            || (Rows(line) > 1 && Columns(line) > 1)
            || (wanted.Kind == Kind.Text && (wanted.Written!.Length == 0 || way < 0 || wanted.Written.AsSpan().ContainsAny('*', '?', '~'))))
        {
            return EitherError(wanted, list);
        }

        double found = 0.0;
        double before = double.NegativeInfinity;
        bool sorted = true;
        bool past = false;
        foreach (Cell cell in Cells(line))
        {
            Value value = ValueOf(cell);
            if (value.Kind == Kind.Unknown)
            {
                return default;
            }

            if (value.Kind != wanted.Kind)
            {
                continue;
            }

            double place = Math.Max(cell.Ref.Row1 - line.Range.From.Row1, cell.Ref.Col1 - line.Range.From.Col1) + 1;
            if (way == 0)
            {
                if (value.Kind == Kind.Number ? value.Amount == wanted.Amount : SameText(value.Written!, wanted.Written!))
                {
                    return Value.Of(place);
                }
            }
            else if (value.Kind == Kind.Text)
            {
                // The order of texts is a matter of language, but for a first letter or digit that differs.
                past |= !ComesBefore(value.Written!, wanted.Written!);
                sorted = false;
                found = place;
            }
            else
            {
                if (way < 0 && value.Amount < wanted.Amount)
                {
                    break;
                }

                if (way < 0 && value.Amount == wanted.Amount)
                {
                    return Value.Of(place);
                }

                sorted &= way < 0 || value.Amount >= before;
                before = value.Amount;
                bool within = way < 0 || value.Amount <= wanted.Amount;
                past |= !within;
                found = within ? place : found;
            }
        }

        return _steps < 0 || (!sorted && past) ? default : found > 0 ? Value.Of(found) : Value.Error;
    }

    // ---- values --------------------------------------------------------------------------------------------------

    private static double Rows(NameArea area) => area.Range.To.Row1 - area.Range.From.Row1 + 1;

    private static double Columns(NameArea area) => area.Range.To.Col1 - area.Range.From.Col1 + 1;

    private static bool SameSheet(NameArea a, NameArea b) => string.Equals(a.Sheet, b.Sheet, StringComparison.OrdinalIgnoreCase);

    private static bool SameText(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>One area, or the error Excel gives for one that is not on the sheet.</summary>
    private static Value Area(string sheet, double top, double left, double bottom, double right)
    {
        if (!(top >= 1 && left >= 1 && bottom <= CellRef.MaxRow && right <= CellRef.MaxColumn && top <= bottom && left <= right))
        {
            return Value.Error;
        }

        NameAreaKind kind = top == 1 && bottom == CellRef.MaxRow ? NameAreaKind.ColumnRange
            : left == 1 && right == CellRef.MaxColumn ? NameAreaKind.RowRange
            : NameAreaKind.Rectangle;
        return Value.Of([new NameArea(sheet, kind, new CellRange(new CellRef((int)top, (int)left), new CellRef((int)bottom, (int)right)))]);
    }

    /// <summary>The cells of an area that the file lists, by rows; each row and each cell is a step.</summary>
    private IEnumerable<Cell> Cells(NameArea area)
    {
        if (NamedSheet(area.Sheet) is not { } sheet)
        {
            yield break;
        }

        CellRange range = area.Range;
        for (int row = First(sheet.Rows, range.From.Row1, static row => row.Index1);
            row < sheet.Rows.Count && sheet.Rows[row].Index1 <= range.To.Row1;
            row++)
        {
            IReadOnlyList<Cell> cells = sheet.Rows[row].Cells;
            if (!Charge(1))
            {
                yield break;
            }

            for (int cell = First(cells, range.From.Col1, static cell => cell.Ref.Col1);
                cell < cells.Count && cells[cell].Ref.Col1 <= range.To.Col1;
                cell++)
            {
                if (!Charge(1))
                {
                    yield break;
                }

                yield return cells[cell];
            }
        }
    }

    /// <summary>The first entry of an ascending list that is not below a number.</summary>
    private static int First<T>(IReadOnlyList<T> list, int number, Func<T, int> of)
    {
        int low = 0;
        int high = list.Count;
        while (low < high)
        {
            int middle = low + ((high - low) / 2);
            if (of(list[middle]) < number)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    private Value ValueOf(Cell cell) => cell.Value switch
    {
        CellValue.Number number => Value.Of(number.Value),
        CellValue.Text text => Charge(text.Value.Runs.Sum(static run => (long)run.Text.Length) / 8)
            ? Value.Of(string.Concat(text.Value.Runs.Select(static run => run.Text)))
            : default,
        CellValue.Boolean truth => Value.Of(truth.Value),
        CellValue.Error => Value.Error,

        // A formula whose result the file does not hold has one, but not here.
        _ => cell.Formula is null ? Value.Missing : default,
    };

    /// <summary>The value of the one cell a reference names, and the first of a list; anything else is a value already.</summary>
    private Value Scalar(Value value)
    {
        if (value.Listed is { } list)
        {
            return Charge(list.Cost) ? list[0, 0] : default;
        }

        if (value.Kind != Kind.Areas)
        {
            return value.Kind == Kind.First ? default : value;
        }

        if (value.Block is not { } area || Rows(area) > 1 || Columns(area) > 1)
        {
            return default;
        }

        Cell? cell = Cells(area).FirstOrDefault();
        return cell is null ? _steps < 0 ? default : Value.Missing : ValueOf(cell);
    }

    private double? Number(Value value) => Scalar(value) switch
    {
        { Kind: Kind.Number } number => number.Amount,
        { Kind: Kind.Truth } truth => truth.Amount,
        { Kind: Kind.Nothing } => 0.0,
        { Kind: Kind.Text } text => Digits(text.Written!),
        _ => null,
    };

    // A text that is a number counts as one. With a point or a comma in it that depends on the language of the user.
    private static double? Digits(string text) =>
        text.AsSpan().Trim(' ') is { Length: > 0 and <= 15 } digits && !digits.ContainsAnyExceptInRange('0', '9')
            ? double.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture)
            : null;

    // The part behind the point is cut off, as in all of Excel's counts.
    private double? Whole(Value value) => Number(value) is { } number ? Math.Truncate(number) : null;

    private bool? Truth(Value value) =>
        Scalar(value) is { Kind: Kind.Number or Kind.Truth or Kind.Nothing } told ? told.Amount != 0.0 : null;

    /// <summary>A value as <c>&amp;</c> puts it into a text; a number with decimals is written in the language of the user.</summary>
    private static string? Shown(Value value) => value.Kind switch
    {
        Kind.Text => value.Written,
        Kind.Nothing => string.Empty,
        Kind.Number when double.IsInteger(value.Amount) && Math.Abs(value.Amount) < 1e15 =>
            ((long)value.Amount).ToString(CultureInfo.InvariantCulture),
        _ => null,
    };

    private Value Calculate(Value left, Value right, Func<double, double, double> operation) => Each(
        given =>
        {
            if (Number(given[0]) is not { } a || Number(given[1]) is not { } b)
            {
                return EitherError(given[0], given[1]);
            }

            double result = operation(a, b);
            return double.IsFinite(result) ? Value.Of(result) : Value.Error;
        },
        left,
        right);

    private static Value Compare(Value left, Value right, string operation)
    {
        if (left.Kind is Kind.Unknown or Kind.Error || right.Kind is Kind.Unknown or Kind.Error)
        {
            return EitherError(left, right);
        }

        // An empty cell is nought beside a number, and an empty text beside a text.
        left = left.Kind == Kind.Nothing ? Empty(right) : left;
        right = right.Kind == Kind.Nothing ? Empty(left) : right;

        // A number is less than any text, and a text less than any truth.
        int? order = left.Kind != right.Kind ? left.Kind.CompareTo(right.Kind)
            : left.Kind != Kind.Text ? left.Amount.CompareTo(right.Amount)
            : SameText(left.Written!, right.Written!) ? 0
            : null;
        return (operation, order) switch
        {
            ("=", _) => Value.Of(order == 0),
            ("<>", _) => Value.Of(order != 0),
            (_, null) => default,
            ("<", { } sign) => Value.Of(sign < 0),
            (">", { } sign) => Value.Of(sign > 0),
            ("<=", { } sign) => Value.Of(sign <= 0),
            (_, { } sign) => Value.Of(sign >= 0),
        };

        static Value Empty(Value beside) => beside.Kind switch
        {
            Kind.Text => Value.Of(string.Empty),
            Kind.Truth => Value.Of(false),
            _ => Value.Of(0.0),
        };
    }

    private static bool ComesBefore(string text, string wanted) =>
        text.Length == 0
        || (Rank(text[0]) is { } one && Rank(wanted[0]) is { } other && one < other);

    // Digits before letters, and a small letter beside its large one.
    private static int? Rank(char character) => char.IsAsciiLetterOrDigit(character) ? char.ToUpperInvariant(character) : null;

    private static Value EitherError(Value left, Value right) =>
        left.Kind == Kind.Error || right.Kind == Kind.Error ? Value.Error : default;

    /// <summary>What a part of the formula comes to.</summary>
    private readonly record struct Value(Kind Kind, double Amount, string? Written, IReadOnlyList<NameArea>? Areas, ValueList? Listed = null)
    {
        internal static Value Error { get; } = new(Kind.Error, 0.0, null, null);

        internal static Value Missing { get; } = new(Kind.Nothing, 0.0, null, null);

        internal bool IsMissing => Kind == Kind.Nothing;

        /// <summary>Whether the areas are the cells themselves, and not a copy of what stands in them.</summary>
        internal bool IsReference { get; init; } = true;

        /// <summary>The area of a reference to one area.</summary>
        internal NameArea? One => IsReference && Areas is [var one] ? one : null;

        /// <summary>One area, whether it is the cells themselves or a copy: what is counted, looked up and added.</summary>
        internal NameArea? Block => Kind == Kind.Areas && Areas is [var one] ? one : null;

        internal static Value Of(double number) => new(Kind.Number, number, null, null);

        internal static Value Of(bool truth) => new(Kind.Truth, truth ? 1.0 : 0.0, null, null);

        internal static Value Of(string text) => new(Kind.Text, 0.0, text, null);

        internal static Value Of(IReadOnlyList<NameArea> areas) => new(Kind.Areas, 0.0, null, areas);

        internal static Value Of(ValueList list) => new(Kind.List, 0.0, null, null, list);
    }

    /// <summary>A value for each of some rows and columns, each worked out when it is asked for.</summary>
    /// <param name="Rows">How many rows.</param>
    /// <param name="Columns">How many columns.</param>
    /// <param name="Depth">How many functions a value goes through, one inside the other.</param>
    /// <param name="Cost">What one value costs, in steps.</param>
    /// <param name="At">The value in a row and a column, both counted from nought.</param>
    private sealed record ValueList(int Rows, int Columns, int Depth, long Cost, Func<int, int, Value> At)
    {
        /// <summary>The value beside another list: one row or column stands for all, and past the end is #N/A.</summary>
        internal Value this[int row, int column] =>
            (row < Rows || Rows == 1) && (column < Columns || Columns == 1)
                ? At(Rows == 1 ? 0 : row, Columns == 1 ? 0 : column)
                : Value.Error;
    }

    /// <summary>The place in one text, and what holds for all of it.</summary>
    private sealed class Cursor(string text, Sheet? sheet, int depth, bool inName)
    {
        private int _at;

        /// <summary>The sheet a reference without one is on.</summary>
        internal Sheet? Sheet { get; } = sheet;

        internal int Depth { get; private set; } = depth;

        /// <summary>Whether this is the text of a name, and not what <c>INDIRECT</c> is given.</summary>
        internal bool InName { get; } = inName;

        /// <summary>Whether this is what <c>INDIRECT</c> is given: one reference, or a name for one area.</summary>
        internal bool IsReference { get; init; }

        /// <summary>How many functions that take a list whole this place is inside of. All of a name is inside one.</summary>
        internal int Lists { get; set; }

        internal bool Failed { get; private set; }

        internal bool AtEnd => _at >= text.Length;

        internal char Next => AtEnd ? '\0' : text[_at];

        internal bool Deeper() => ++Depth <= MaxDepth;

        internal void Higher() => Depth--;

        /// <summary>Gives the formula up: nothing behind this place is read.</summary>
        internal Value Fail()
        {
            Failed = true;
            _at = text.Length;
            return default;
        }

        internal void SkipBlanks()
        {
            while (Next is ' ' or '\n' or '\r' or '\t')
            {
                _at++;
            }
        }

        /// <summary>Takes a character and the blanks before it, or nothing.</summary>
        internal bool Take(char expected)
        {
            int from = _at;
            SkipBlanks();
            if (Next != expected || AtEnd)
            {
                _at = from;
                return false;
            }

            _at++;
            return true;
        }

        internal char? TakeAny(char one, char other) => Take(one) ? one : Take(other) ? other : null;

        internal string? TakeComparison()
        {
            int from = _at;
            SkipBlanks();
            string? operation = Next switch
            {
                '=' => "=",
                '<' => At(1) switch { '=' => "<=", '>' => "<>", _ => "<" },
                '>' => At(1) == '=' ? ">=" : ">",
                _ => null,
            };
            _at = operation is null ? from : _at + operation.Length;
            return operation;
        }

        /// <summary>Whether blanks stand here with another reference behind them; the blanks are then taken.</summary>
        internal bool BlanksBeforeATerm()
        {
            if (Next != ' ')
            {
                return false;
            }

            SkipBlanks();
            return Next is '(' or '\'' or '$' || FormulaText.BelongsToAName(Next);
        }

        internal string? TakeText()
        {
            int from = _at + 1;
            for (int at = from; at < text.Length; at++)
            {
                if (text[at] != '"')
                {
                    continue;
                }

                if (at + 1 < text.Length && text[at + 1] == '"')
                {
                    at++;
                    continue;
                }

                _at = at + 1;
                return text[from..at].Replace("\"\"", "\"", StringComparison.Ordinal);
            }

            return null;
        }

        /// <summary>A sheet's name in its quotation marks, when an exclamation mark follows it.</summary>
        internal string? TakeQuotedName()
        {
            if (Next != '\'')
            {
                return null;
            }

            for (int at = _at + 1; at < text.Length; at++)
            {
                if (text[at] != '\'')
                {
                    continue;
                }

                if (at + 1 < text.Length && text[at + 1] == '\'')
                {
                    at++;
                    continue;
                }

                string name = text[(_at + 1)..at].Replace("''", "'", StringComparison.Ordinal);
                _at = at + 1;
                return Next == '!' ? name : null;
            }

            return null;
        }

        internal string? TakeWord()
        {
            int from = _at;
            while (Next == '$' || FormulaText.BelongsToAName(Next))
            {
                _at++;
            }

            return _at > from ? text[from.._at] : null;
        }

        /// <summary>
        /// What stands in the brackets behind the name of a table, or <see langword="null"/> where one is missing. Two
        /// columns with a colon between them are all from the one to the other.
        /// </summary>
        internal List<string>? TakeTablePart()
        {
            _at++;
            SkipBlanks();
            if (Next != '[')
            {
                return TakeToBracket() is not { } only ? null : string.IsNullOrWhiteSpace(only) ? [] : [only];
            }

            List<string> parts = [];
            while (Next == '[')
            {
                _at++;
                if (TakeToBracket() is not { } part)
                {
                    return null;
                }

                parts.Add(part);
                if (Take(']'))
                {
                    return parts;
                }

                if (TakeAny(',', ':') is null)
                {
                    return null;
                }

                SkipBlanks();
            }

            return null;
        }

        /// <summary>Everything before the next bracket, which has to be a closing one. A <c>'</c> takes the meaning from a sign.</summary>
        private string? TakeToBracket()
        {
            int from = _at;
            while (Next is not ('[' or ']') && !AtEnd)
            {
                _at += Next == '\'' ? 2 : 1;
            }

            return Next == ']' ? text[from.._at++] : null;
        }

        internal double? TakeNumber()
        {
            int from = _at;
            SkipDigits();
            _at += Next == '.' ? 1 : 0;
            SkipDigits();
            if (Next is 'E' or 'e')
            {
                _at += At(1) is '+' or '-' ? 2 : 1;
                SkipDigits();
            }

            return double.TryParse(text.AsSpan(from, _at - from), NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
                && double.IsFinite(number)
                && !char.IsLetterOrDigit(Next)
                    ? number
                    : null;
        }

        internal bool TakeError()
        {
            foreach (string error in (string[])["#REF!", "#N/A", "#VALUE!", "#NAME?", "#DIV/0!", "#NUM!", "#NULL!"])
            {
                if (text.AsSpan(Math.Min(_at, text.Length)).StartsWith(error, StringComparison.OrdinalIgnoreCase))
                {
                    _at += error.Length;
                    return true;
                }
            }

            return false;
        }

        private void SkipDigits()
        {
            while (char.IsAsciiDigit(Next))
            {
                _at++;
            }
        }

        private char At(int ahead) => _at + ahead < text.Length ? text[_at + ahead] : '\0';
    }
}
