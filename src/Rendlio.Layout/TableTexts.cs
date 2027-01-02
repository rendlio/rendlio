using System.Diagnostics.CodeAnalysis;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Ooxml;
using CellValue = Rendlio.Model.CellValue;

namespace Rendlio.Layout;

/// <summary>
/// The cells of a workbook's tables with the font that their table's style gives them (FS-01 §6.9), and the labels of its
/// pivot tables that keep room for a button (§6.12).
/// </summary>
/// <remarks>
/// <para>
/// <b>Done once, before anything is measured.</b> A bold heading is wider and may need a second line, so the style
/// has to be in the cell before the first row has a height. Each pair of a cell format and what a style says to it
/// becomes a cell format of its own beside those of the file (<see cref="StyleTable.AddedFormats"/>), and the cell names
/// that one: whoever reads a cell and its format afterwards has nothing to know of tables.
/// </para>
/// <para>
/// <b>A property at a time, and only where the cell is still as a new workbook makes it</b> (measured, sheets
/// <c>Loud</c>, <c>Quiet</c>, <c>Runs</c> and <c>Normal</c> of <c>tools/oracle-probe/fs01-table-paint.py</c>): the
/// cell's own has to be that of the first font of the file, and the one of the named style it is based on that font's too
/// or Normal's. Where Normal has another font than the first, that one is none of a cell's own only if the cell has the
/// fill, the border and the number format of Normal as well. The <c>apply…</c> attributes decide nothing. A typeface and
/// its family count as one property. The runs of a rich text are asked like cells.
/// </para>
/// </remarks>
internal sealed class TableTexts
{
    private readonly StyleTable _styles;
    private readonly CellFormat _normal;
    private readonly FontRecord _normalFont;
    private readonly FontRecord _firstFont;
    private readonly List<CellFormat> _formats = [];
    private readonly List<FontRecord> _fonts = [];
    private readonly Dictionary<(int Own, DxfFont Table, PivotLabelKind Label), int> _dressed = [];
    private readonly Dictionary<FontRecord, int> _newFonts = [];
    private readonly Dictionary<CellFormat, int> _newFormats = [];
    private readonly Dictionary<NumberKey, bool> _coloring = [];
    private readonly NumberFormatEngine _numbers = new();
    private readonly CheckpointCounter? _checkpoints;

    private TableTexts(StyleTable styles, ResourceGovernor? governor)
    {
        _styles = styles;
        _checkpoints = governor is null ? null : CheckpointCounter.PerEntry(governor, PipelineStage.Layout);
        _normal = SheetTables.NormalOf(styles);
        _normalFont = styles.ResolveFont(_normal.FontId);
        _firstFont = styles.ResolveFont(StyleTable.DefaultFontId);
    }

    /// <summary>Gives the cells of a workbook's tables what their styles say to a text.</summary>
    /// <param name="model">The workbook.</param>
    /// <param name="styles">Its styles.</param>
    /// <param name="dressed">The workbook with these cells; <see langword="null"/> when none of them changes.</param>
    /// <param name="extended">The styles with the formats that the cells name now.</param>
    /// <param name="titles">The labels of pivot tables that stand once more at the head of a page, in such formats too.</param>
    /// <param name="governor">The run's governor: asked about its limits every so many cells and labels.</param>
    /// <returns>Whether any cell changes.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static bool TryDress(
        WorkbookModel model,
        StyleTable styles,
        [NotNullWhen(true)] out WorkbookModel? dressed,
        [NotNullWhen(true)] out StyleTable? extended,
        out PivotTitles titles,
        ResourceGovernor? governor = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(styles);
        dressed = null;
        extended = null;
        titles = PivotTitles.None;
        if (model.Sheets.All(static sheet => sheet.Tables.Count == 0 && sheet.PivotTables.Count == 0))
        {
            return false;
        }

        var texts = new TableTexts(styles, governor);
        var repeated = new PivotTitles();
        Sheet[] sheets = [.. model.Sheets.Select(sheet => texts.Dress(sheet, repeated))];
        if (repeated.IsEmpty && sheets.SequenceEqual(model.Sheets, ReferenceEqualityComparer.Instance))
        {
            return false;
        }

        titles = repeated;
        dressed = model with { Sheets = sheets };
        extended = new StyleTable(
            styles.CellFormats,
            styles.NamedFormats,
            styles.NamedStyles,
            styles.NumberFormats,
            styles.Fonts,
            styles.Fills,
            styles.Borders,
            styles.DifferentialFormats,
            styles.TableStyleCount,
            styles.Palette)
        {
            TableStyles = styles.TableStyles,
            SlicerStyles = styles.SlicerStyles,
            AddedFormats = [.. texts._formats],
            AddedFonts = [.. texts._fonts],
            HasFontOfNewWorkbook = styles.HasFontOfNewWorkbook,
        };
        return true;
    }

    private Sheet Dress(Sheet sheet, PivotTitles titles)
    {
        var tables = SheetTables.Of(sheet, _styles);
        var labels = PivotLabels.Of(sheet);
        titles.Add(sheet, (own, cell, label) =>
        {
            _checkpoints?.Advance();
            return Dressed(own, Taken(tables.At(cell)?.Font ?? DxfFont.None, own), label);
        });
        if (tables.IsEmpty && labels.IsEmpty)
        {
            return sheet;
        }

        Row[]? rows = null;
        for (int at = 0; at < sheet.Rows.Count; at++)
        {
            if (Dress(sheet.Rows[at], sheet.Columns, tables, labels) is { } row)
            {
                (rows ??= [.. sheet.Rows])[at] = row;
            }
        }

        return rows is null ? sheet : sheet with { Rows = rows };
    }

    /// <summary>A row with its cells dressed; <see langword="null"/> when none of them changes.</summary>
    private Row? Dress(Row row, IReadOnlyList<ColumnSpan> columns, SheetTables tables, PivotLabels labels)
    {
        Cell[]? cells = null;
        for (int at = 0; at < row.Cells.Count; at++)
        {
            _checkpoints?.Advance();
            Cell cell = row.Cells[at];
            DxfFont font = tables.At(cell.Ref)?.Font ?? DxfFont.None;
            PivotLabelKind label = labels.At(cell.Ref);
            if (font == DxfFont.None && label is PivotLabelKind.None)
            {
                continue;
            }

            int own = StyleTable.StyleIndexFor(cell, row, columns);
            font = Taken(font, own);
            int index = Dressed(own, font, label);
            CellValue value = cell.Value is CellValue.Text { Value: { } rich } && rich.Runs.Any(static run => run.Props is not null)
                ? new CellValue.Text(Dressed(rich, own, font))
                : cell.Value;
            if (index != own || !ReferenceEquals(value, cell.Value))
            {
                (cells ??= [.. row.Cells])[at] = cell with { XfIndex = index, Value = value };
            }
        }

        return cells is null ? null : row with { Cells = cells };
    }

    /// <summary>
    /// What a cell takes of a table's style: no colour when the cell has the file's first font under the Normal style and
    /// its number format states one, for whatever numbers, not even for a text or for a number that the format leaves as it
    /// is.
    /// </summary>
    /// <remarks>
    /// Measured in tables, sheet <c>Coloured</c> of <c>STY/table-style-own</c> and <c>STY/table-style-normal</c>, and in
    /// pivot tables, sheet <c>Over</c> of <c>STY/pivot-style-built-in</c>. The same font in a record of its own takes the
    /// style's colour, and so does the first one under another named style, whatever Normal's own font is.
    /// </remarks>
    private DxfFont Taken(DxfFont table, int own)
    {
        if (table.Color is null)
        {
            return table;
        }

        CellFormat format = _styles.Resolve(own);
        return format.FontId == StyleTable.DefaultFontId
            && ReferenceEquals(SheetTables.ParentOf(_styles, format), _normal)
            && Colors(format.NumberFormatId)
                ? table with { Color = null }
                : table;
    }

    /// <summary>Whether a number format states a colour in any of its sections.</summary>
    private bool Colors(int numberFormat)
    {
        if (!_coloring.TryGetValue(numberFormat, out bool colors))
        {
            string code = BuiltInFormatCodes.Resolve(_styles.NumberFormats, numberFormat).Code;
            colors = _numbers.Compile(code, CultureSpec.EnUs, date1904: false, _styles.Palette.LegacyValues).Sections
                .Any(static section => section.Color is not null);
            _coloring.Add(numberFormat, colors);
        }

        return colors;
    }

    /// <summary>The index of a cell format under what a table's style says, and as the label that the cell is.</summary>
    private int Dressed(int own, DxfFont table, PivotLabelKind label)
    {
        if (_dressed.TryGetValue((own, table, label), out int known))
        {
            return known;
        }

        CellFormat format = _styles.Resolve(own);
        FontRecord font = _styles.ResolveFont(format.FontId);
        bool isNormals = format.FontId == _normal.FontId
            && format.FillId == _normal.FillId
            && format.BorderId == _normal.BorderId
            && format.NumberFormatId == _normal.NumberFormatId;
        FontRecord over = Dressed(font, isNormals ? font : _firstFont, ParentFont(format), table);
        CellFormat now = over == font ? format : format with { FontId = Interned(over, _fonts, _newFonts) };
        now = label is PivotLabelKind.None ? now : now with { Alignment = now.Alignment with { PivotLabel = label } };
        int index = ReferenceEquals(now, format) ? own : Interned(now, _formats, _newFormats);
        _dressed.Add((own, table, label), index);
        return index;
    }

    private RichText Dressed(RichText text, int own, DxfFont table)
    {
        FontRecord parent = ParentFont(_styles.Resolve(own));
        return new RichText([.. text.Runs.Select(run => run.Props is { } props
            ? run with { Props = Dressed(props, parent, table) }
            : run)]);
    }

    private RunProperties Dressed(RunProperties run, FontRecord parent, DxfFont table)
    {
        var own = new FontRecord(
            run.FontName,
            run.SizePt,
            run.Bold ?? false,
            run.Italic ?? false,
            run.Underline ?? UnderlineKind.None,
            run.Strike ?? false,
            run.VertAlign ?? VertAlignKind.Baseline,
            run.Color,
            Family: null,
            Charset: null,
            run.Scheme)
        {
            ColorKind = run.ColorKind,
        };
        FontRecord font = Dressed(own, _firstFont, parent, table);
        return new RunProperties(
            font.Name,
            font.SizePt,
            font.Bold,
            font.Italic,
            font.Underline,
            font.Strike,
            font.VertAlign,
            font.Color,
            font.Scheme)
        {
            ColorKind = font.ColorKind,
        };
    }

    /// <summary>A font with what a table's style says to it.</summary>
    /// <param name="own">The font of the cell or of a run.</param>
    /// <param name="none">The font whose properties are none of the cell's own.</param>
    /// <param name="parent">The font of the named style the cell is based on.</param>
    /// <param name="table">What the table's style says.</param>
    private FontRecord Dressed(FontRecord own, FontRecord none, FontRecord parent, DxfFont table)
    {
        return own with
        {
            Bold = Of(table.Bold, static font => font.Bold),
            Italic = Of(table.Italic, static font => font.Italic),
            Underline = Of(table.Underline, static font => font.Underline),
            Strike = Of(table.Strike, static font => font.Strike),
            VertAlign = Of(table.VertAlign, static font => font.VertAlign),
            SizePt = table.SizePt is not null && Takes(static font => font.SizePt) ? table.SizePt : own.SizePt,
            Name = TakesFace() ? table.Name : own.Name,
            Family = TakesFace() ? table.Family : own.Family,
            Charset = TakesFace() ? table.Charset : own.Charset,
            Scheme = TakesFace() ? table.Scheme : own.Scheme,
            Color = TakesColor() ? table.Color : own.Color,
            ColorKind = TakesColor() ? FontColorKind.Stated : own.ColorKind,
        };

        T Of<T>(T? stated, Func<FontRecord, T> property)
            where T : struct => stated is T value && Takes(property) ? value : property(own);

        bool TakesFace() => table.Name is not null && Takes(static font => font.Name);

        // A cell that has the colour already stays as it is: else every cell of an ordinary table would be made anew.
        bool TakesColor() => table.Color is not null && table.Color != own.Color
            && Takes(static font => (font.ColorKind, font.ColorKind == FontColorKind.Automatic ? null : font.Color));

        bool Takes<T>(Func<FontRecord, T> property) =>
            Same(property, own, none) && (Same(property, parent, _normalFont) || Same(property, parent, _firstFont));

        static bool Same<T>(Func<FontRecord, T> property, FontRecord one, FontRecord other) =>
            EqualityComparer<T>.Default.Equals(property(one), property(other));
    }

    /// <summary>The font of the named style that a cell format is based on.</summary>
    private FontRecord ParentFont(CellFormat format) =>
        _styles.ResolveFont(SheetTables.ParentOf(_styles, format).FontId);

    /// <summary>The number of an added record: -1 for the first.</summary>
    private static int Interned<T>(T record, List<T> all, Dictionary<T, int> known)
        where T : notnull
    {
        if (!known.TryGetValue(record, out int index))
        {
            index = ~all.Count;
            all.Add(record);
            known.Add(record, index);
        }

        return index;
    }
}
