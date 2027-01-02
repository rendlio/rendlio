using System.Globalization;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Report;
using ModelValue = Rendlio.Model.CellValue;

namespace Rendlio.Layout;

/// <summary>The entries of a list or a drop-down, which stand in cells or in the file itself (FS-03 §14.4).</summary>
/// <param name="Sheet">The sheet of the cells; the control's own where there are none.</param>
/// <param name="Column">Their column; of several Excel reads the first.</param>
/// <param name="FirstRow">The row of the first entry. A hidden row counts like any other.</param>
/// <param name="Count">How many entries there are, empty ones too.</param>
/// <param name="Own">The entries that stand in no cell, or <see langword="null"/>.</param>
internal sealed record FormControlEntries(Sheet Sheet, int Column, int FirstRow, int Count, IReadOnlyList<string>? Own = null);

/// <summary>What the cells of a workbook say to its form controls (FS-03 §14.4).</summary>
/// <remarks>
/// One for a whole conversion, because it also counts the entries that all lists and drop-downs show: a list is as high
/// as its file says, and a file may hold thousands of them.
/// </remarks>
internal sealed class FormControlCells
{
    /// <summary>How many entries of lists and drop-downs one document shows at most.</summary>
    internal const int MostRows = 20_000;

    /// <summary>More characters of one entry than fit across the widest page; what is behind them is not looked at.</summary>
    private const int MostCharacters = 1_000;

    private readonly LinkTargets _targets;
    private readonly CellDisplayFormatter? _display;
    private readonly StyleTable? _styles;
    private readonly Dictionary<IReadOnlyList<int>, HashSet<NumberKey>> _chosen = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Sheet, References> _references = new(ReferenceEqualityComparer.Instance);
    private int _rowsLeft = MostRows;

    /// <summary>Binds to one workbook.</summary>
    /// <param name="workbook">The workbook.</param>
    /// <param name="styles">Its styles, or <see langword="null"/> where no text is asked for.</param>
    /// <param name="display">Writes a value as its cell shows it; goes with <paramref name="styles"/>.</param>
    internal FormControlCells(WorkbookModel workbook, StyleTable? styles = null, CellDisplayFormatter? display = null)
    {
        _targets = new LinkTargets(workbook.Sheets, workbook.DefinedNames);
        _styles = styles;
        _display = display;
    }

    /// <summary>The value of the cell a control is linked to.</summary>
    /// <param name="from">The sheet the control is on.</param>
    /// <param name="reference">The reference, or <see langword="null"/>.</param>
    /// <returns>The value; <see langword="null"/> when no cell is linked, and the control keeps its own state.</returns>
    internal ModelValue? Linked(Sheet from, string? reference) =>
        reference is not null && Meant(from, reference).Cells is { } cells
            ? CellAt(cells.Sheet, cells.FirstRow, cells.Column)?.Value ?? ModelValue.Blank.Instance
            : null;

    /// <summary>The entries of a list or a drop-down.</summary>
    /// <param name="from">The sheet the control is on.</param>
    /// <param name="control">The control.</param>
    /// <param name="unknown">
    /// Whether there is a reference and nothing here works out which cells it means, as with a name that stands for a
    /// formula. Of a sheet or a cell that is gone Excel knows no more, and the control is empty there too.
    /// </param>
    /// <returns>The entries, or <see langword="null"/> for none.</returns>
    internal FormControlEntries? Entries(Sheet from, FormControl control, out bool unknown)
    {
        if (control.Entries is not { } reference)
        {
            unknown = false;
            return control.OwnEntries is { } own ? new FormControlEntries(from, 0, 0, own.Count, own) : null;
        }

        (FormControlEntries? cells, unknown) = Meant(from, reference);
        return cells;
    }

    /// <summary>Asks for the entries of one list or drop-down.</summary>
    /// <param name="rows">How many rows it shows.</param>
    /// <returns>How many of them it may have.</returns>
    internal int Take(int rows)
    {
        int taken = Math.Min(rows, _rowsLeft);
        _rowsLeft -= taken;
        return taken;
    }

    /// <summary>The entries that a list which allows several has chosen, made once for all lists that share one part.</summary>
    /// <param name="chosen">What the part names, <see cref="FormControl.AllChosen"/>.</param>
    /// <returns>The same, to be asked for one entry.</returns>
    internal HashSet<NumberKey> Several(IReadOnlyList<int> chosen)
    {
        if (!_chosen.TryGetValue(chosen, out HashSet<NumberKey>? entries))
        {
            entries = [.. chosen];
            _chosen.Add(chosen, entries);
        }

        return entries;
    }

    /// <summary>An entry as Excel writes it, on one line: as its cell shows it, or as it stands in the file.</summary>
    /// <param name="entries">The entries.</param>
    /// <param name="entry">Which one, counted from 1.</param>
    /// <returns>The text, empty for an empty cell.</returns>
    internal string Text(FormControlEntries entries, int entry)
    {
        if (entries.Own is { } own)
        {
            return OnOneLine(own[entry - 1]);
        }

        int row = entries.FirstRow + entry - 1;
        if (_display is null || _styles is null || CellAt(entries.Sheet, row, entries.Column) is not { } cell)
        {
            return string.Empty;
        }

        CellDisplay display = _display.Display(
            cell.Value,
            _styles.Resolve(cell.XfIndex ?? 0),
            ErrorDisplay.Displayed,
            ReportLocation.ForCell(entries.Sheet.Name, cell.Ref.ToA1()),
            entries.Sheet.ShowZeros);
        return OnOneLine(string.Concat(display.Segments.OfType<OutText>().Select(static segment => segment.Text)));
    }

    /// <summary>The whole number a linked cell gives a control.</summary>
    /// <param name="value">The value of the cell.</param>
    /// <returns>
    /// The number without its fraction, nought for an empty cell and for #N/A; <see langword="null"/> for a text that
    /// is no number and for any other error, which change nothing.
    /// </returns>
    internal static int? Whole(ModelValue value) => value switch
    {
        ModelValue.Blank => 0,
        ModelValue.Number number => Whole(number.Value),
        ModelValue.Boolean { Value: var set } => set ? 1 : 0,
        ModelValue.Error { Value: CellError.NA } => 0,
        ModelValue.Text text when double.TryParse(
            CfMatcher.PlainText(text.Value), NumberStyles.Float, CultureInfo.InvariantCulture, out double number) => Whole(number),
        _ => null,
    };

    private static string OnOneLine(string entry)
    {
        string text = entry.Replace("\r", string.Empty, StringComparison.Ordinal).Replace("\n", string.Empty, StringComparison.Ordinal);
        return text.Length <= MostCharacters ? text
            : text[..(char.IsHighSurrogate(text[MostCharacters - 1]) ? MostCharacters - 1 : MostCharacters)];
    }

    /// <summary>
    /// What a reference means on a sheet, worked out once: thousands of controls may name one that is as long as a text
    /// may be.
    /// </summary>
    private Meaning Meant(Sheet from, string reference)
    {
        if (!_references.TryGetValue(from, out References? known))
        {
            known = new References();
            _references.Add(from, known);
        }

        // Controls that share a part share the string too, and to compare a text is to read all of it.
        if (!known.OfString.TryGetValue(reference, out Meaning meaning))
        {
            if (!known.OfText.TryGetValue(reference, out meaning))
            {
                meaning = WorkOut(from, reference);
                known.OfText.Add(reference, meaning);
            }

            known.OfString.Add(reference, meaning);
        }

        return meaning;
    }

    private Meaning WorkOut(Sheet from, string reference)
    {
        if (_targets.Area(from, reference) is not { } area)
        {
            return new Meaning(null, !IsGone(reference) && !(_targets.Named(from, reference) is { } name && IsGone(name.Text)));
        }

        return new Meaning(
            _targets.SheetNamed(area.Sheet) is { } sheet
                ? new FormControlEntries(
                    sheet, area.Range.From.Col1, area.Range.From.Row1, area.Range.To.Row1 - area.Range.From.Row1 + 1)
                : null,
            Unknown: false);

        static bool IsGone(string text) => text.Contains("#REF!", StringComparison.OrdinalIgnoreCase);
    }

    private static int Whole(double number) =>
        double.IsNaN(number) ? 0 : (int)Math.Clamp(Math.Truncate(number), int.MinValue, int.MaxValue);

    private static Cell? CellAt(Sheet sheet, int row, int column)
    {
        IReadOnlyList<Row> rows = sheet.Rows;
        int low = 0;
        int high = rows.Count - 1;
        while (low <= high)
        {
            int middle = low + ((high - low) / 2);
            int at = rows[middle].Index1;
            if (at == row)
            {
                return CenterContinuousRuns.CellAt(rows[middle], column);
            }

            if (at < row)
            {
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        return null;
    }

    /// <summary>What a reference means.</summary>
    /// <param name="Cells">The cells, or <see langword="null"/> for none.</param>
    /// <param name="Unknown">Whether that is because nothing here works them out.</param>
    private readonly record struct Meaning(FormControlEntries? Cells, bool Unknown);

    /// <summary>The references of one sheet that are worked out.</summary>
    private sealed class References
    {
        internal Dictionary<string, Meaning> OfString { get; } = new(ReferenceEqualityComparer.Instance);

        internal Dictionary<string, Meaning> OfText { get; } = new(StringComparer.Ordinal);
    }
}
