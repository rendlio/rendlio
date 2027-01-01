using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;

namespace Rendlio.Model;

/// <summary>
/// The workbook's style tables (FS-01 §6.1) and the xf resolution of §6.2. Immutable, built once
/// when <c>xl/styles.xml</c> is read, and shared by every stage downstream of parsing.
/// </summary>
/// <remarks>
/// <para><b>What is here and what is not.</b> §6.1's tables are all represented. All four an
/// <c>xf</c> indexes carry parsed records — <c>cellXfs</c> and <c>cellStyleXfs</c>, which resolve a
/// cell's format (§6.2), <c>fonts</c> (§6.4), <c>fills</c> (§6.5) and <c>borders</c> (§6.6) — and
/// so does <c>dxfs</c> (<see cref="DifferentialFormats"/>), whose records are the per-property
/// overrides §6.2's tail declares. <c>tableStyles</c> is still a count, which §6.1 asks for
/// ("recorded only").</para>
/// <para><b>Resolution is a lookup.</b> §6.2 asks for a resolved xf "cached per <c>cellXfs</c>
/// index (pure function)", and after OPEN-1 the function is the identity on the table:
/// <see cref="Resolve(int)"/> hands back the very <see cref="CellFormat"/> instance the parse
/// produced, so the same index always yields the same object and the cache cannot go stale. See
/// <see cref="CellFormat"/> for why there is no separate "resolved" type.</para>
/// <para>An instance is safe to share across threads: every member is immutable and nothing is
/// computed lazily.</para>
/// </remarks>
public sealed class StyleTable
{
    /// <summary><c>cellStyles/cellStyle/@builtinId</c> for the <em>Normal</em> style (FS-01 §6.1).</summary>
    public const int NormalBuiltInId = 0;

    /// <summary>
    /// The style index a cell falls back to when neither it, its row nor its column states one
    /// (FS-01 §6.2's last line).
    /// </summary>
    public const int DefaultStyleIndex = 0;

    /// <summary>
    /// The font the workbook's grid is measured in and a font record inherits from: the first of
    /// <c>fonts</c>, whatever the Normal style says (FS-01 §6.1).
    /// </summary>
    /// <remarks>
    /// Measured in Excel with workbooks whose first font, Normal style and default cell format name three
    /// different fonts: every column is as wide as the first font makes it. In a file Excel wrote, the three
    /// are one font.
    /// </remarks>
    public const int DefaultFontId = 0;

    private static readonly ImmutableDictionary<string, TableStyle> NoTableStyles =
        ImmutableDictionary.Create<string, TableStyle>(StringComparer.OrdinalIgnoreCase);

    private readonly ImmutableArray<CellFormat> _cellFormats;
    private readonly ImmutableArray<CellFormat> _namedFormats;
    private readonly ImmutableArray<NamedCellStyle> _namedStyles;
    private readonly ImmutableArray<FontRecord> _fonts;
    private readonly ImmutableArray<BorderRecord> _borders;
    private readonly ImmutableDictionary<int, string> _numberFormats;
    private readonly ImmutableArray<Fill> _fills;
    private readonly ImmutableArray<DxfRecord> _differentialFormats;

    /// <summary>Creates a style table from the tables one <c>styles.xml</c> declared.</summary>
    /// <param name="cellFormats"><c>cellXfs</c>, in document order.</param>
    /// <param name="namedFormats"><c>cellStyleXfs</c>, in document order.</param>
    /// <param name="namedStyles"><c>cellStyles</c>, in document order.</param>
    /// <param name="numberFormats">
    /// The workbook's own <c>numFmts</c>: id → format code. These override the built-in table on
    /// collision, with no warning (§6.3).
    /// </param>
    /// <param name="fonts"><c>fonts</c>, in document order — the records of §6.4.</param>
    /// <param name="fills">
    /// <c>fills</c>, in document order — one record per slot, colours already resolved through
    /// §6.7 (§6.5). An <c>xf</c>'s <c>@fillId</c> indexes this list.
    /// </param>
    /// <param name="borders"><c>borders</c>, in document order — the records of §6.6.</param>
    /// <param name="differentialFormats">
    /// <c>dxfs</c>, in document order — §6.2's per-property overrides, colours already resolved
    /// through §6.7. A <c>cfRule</c>'s <c>@dxfId</c> indexes this list; use
    /// <see cref="TryResolveDifferentialFormat(int, out DxfRecord)"/> rather than indexing it
    /// directly.
    /// </param>
    /// <param name="tableStyleCount">How many <c>tableStyles/tableStyle</c> entries the part declares.</param>
    /// <param name="palette">
    /// The legacy indexed palette, with any <c>colors/indexedColors</c> override already applied
    /// (§6.7.1). <see cref="IndexedPalette.Default"/> for a workbook that declares none.
    /// </param>
    /// <exception cref="ArgumentNullException">Any reference argument is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A count is negative.</exception>
    public StyleTable(
        IReadOnlyList<CellFormat> cellFormats,
        IReadOnlyList<CellFormat> namedFormats,
        IReadOnlyList<NamedCellStyle> namedStyles,
        IReadOnlyDictionary<int, string> numberFormats,
        IReadOnlyList<FontRecord> fonts,
        IReadOnlyList<Fill> fills,
        IReadOnlyList<BorderRecord> borders,
        IReadOnlyList<DxfRecord> differentialFormats,
        int tableStyleCount,
        IndexedPalette palette)
    {
        ArgumentNullException.ThrowIfNull(cellFormats);
        ArgumentNullException.ThrowIfNull(namedFormats);
        ArgumentNullException.ThrowIfNull(namedStyles);
        ArgumentNullException.ThrowIfNull(numberFormats);
        ArgumentNullException.ThrowIfNull(fonts);
        ArgumentNullException.ThrowIfNull(fills);
        ArgumentNullException.ThrowIfNull(borders);
        ArgumentNullException.ThrowIfNull(differentialFormats);
        ArgumentNullException.ThrowIfNull(palette);
        ArgumentOutOfRangeException.ThrowIfNegative(tableStyleCount);

        // Copied rather than aliased: a caller keeping its builder alive could otherwise mutate a
        // table the whole pipeline reads, and §6.2's "pure function" would stop being one.
        _cellFormats = [.. cellFormats];
        _namedFormats = [.. namedFormats];
        _namedStyles = [.. namedStyles];
        _fonts = [.. fonts];
        _borders = [.. borders];
        _numberFormats = numberFormats.ToImmutableDictionary();
        _fills = [.. fills];
        _differentialFormats = [.. differentialFormats];

        TableStyleCount = tableStyleCount;
        Palette = palette;

        NormalStyle = _namedStyles.FirstOrDefault(style => style.BuiltInId == NormalBuiltInId);
    }

    /// <summary>
    /// The style table of a workbook with no <c>styles.xml</c> (FS-01 §6.1): one <c>cellXfs</c>
    /// entry — <c>xf</c> 0 — resolving to <c>General</c>, the default font slot,
    /// <see cref="Fill.None"/> and no border, with the default legacy palette.
    /// </summary>
    /// <remarks>
    /// The three tables an <c>xf</c> indexes are given one slot each rather than none: <c>xf</c> 0
    /// names font 0, fill 0 and border 0, and a table declaring zero slots would make its own
    /// synthetic default out of range. Each fills that slot with the record §6.1's wording
    /// describes — <see cref="FontRecord.Default"/> for "default font", <see cref="Fill.None"/>
    /// for "no fill", <see cref="BorderRecord.None"/> for "no border". A workbook that was read has
    /// the font its theme gives in that slot: <see cref="WithoutStyles"/>.
    /// </remarks>
    public static StyleTable Synthetic { get; } = WithoutStyles(FontRecord.Default);

    /// <summary>The table of <see cref="Synthetic"/> with a default font that is known.</summary>
    /// <param name="defaultFont">The font of every cell and of the grid.</param>
    /// <returns>The table.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="defaultFont"/> is <see langword="null"/>.</exception>
    public static StyleTable WithoutStyles(FontRecord defaultFont)
    {
        ArgumentNullException.ThrowIfNull(defaultFont);
        return new StyleTable(
            cellFormats: [CellFormat.Default],
            namedFormats: [],
            namedStyles: [],
            numberFormats: ImmutableDictionary<int, string>.Empty,
            fonts: [defaultFont],
            fills: [Fill.None],
            borders: [BorderRecord.None],
            differentialFormats: [],
            tableStyleCount: 0,
            IndexedPalette.Default)
        {
            HasFontOfNewWorkbook = defaultFont.Name == "Aptos Narrow",
        };
    }

    /// <summary>
    /// Whether the first font is, as the file states it, the one that Excel gives a new workbook: Aptos Narrow in
    /// 11 pt, in the theme's first text colour and as its body typeface. A file without a font has it too. Only then
    /// are the words before the notes at the end of a sheet bold (FS-03 §16.1).
    /// </summary>
    public bool HasFontOfNewWorkbook { get; init; }

    /// <summary><c>cellXfs</c>, in document order. A cell's <c>@s</c> indexes this table (§6.2).</summary>
    public IReadOnlyList<CellFormat> CellFormats => _cellFormats;

    /// <summary>
    /// <c>cellStyleXfs</c>, in document order — the records the named styles of
    /// <see cref="NamedStyles"/> are.
    /// </summary>
    /// <remarks>
    /// Never consulted when resolving a cell: §6.2 states that "a producer's <c>cellStyleXfs</c>
    /// content can never change a cell's appearance". It is here because §6.1's default-font rule
    /// reads it and because reporting style usage needs it.
    /// </remarks>
    public IReadOnlyList<CellFormat> NamedFormats => _namedFormats;

    /// <summary><c>cellStyles</c>, in document order.</summary>
    public IReadOnlyList<NamedCellStyle> NamedStyles => _namedStyles;

    /// <summary>
    /// The workbook's own <c>numFmts</c>: id → format code, overriding the built-in table on
    /// collision with no warning (§6.3).
    /// </summary>
    public IReadOnlyDictionary<int, string> NumberFormats => _numberFormats;

    /// <summary>
    /// <c>fonts</c>, in document order — the records of §6.4. An <c>xf</c>'s
    /// <see cref="CellFormat.FontId"/> indexes this table; use
    /// <see cref="TryResolveFont(int, out FontRecord)"/> rather than indexing it directly.
    /// </summary>
    public IReadOnlyList<FontRecord> Fonts => _fonts;

    /// <summary>
    /// <c>borders</c>, in document order — the records of §6.6. An <c>xf</c>'s
    /// <see cref="CellFormat.BorderId"/> indexes this table; use
    /// <see cref="TryResolveBorder(int, out BorderRecord)"/> rather than indexing it directly.
    /// </summary>
    public IReadOnlyList<BorderRecord> Borders => _borders;

    /// <summary>How many <c>fonts/font</c> slots the part declares.</summary>
    public int FontCount => _fonts.Length;

    /// <summary>
    /// <c>fills</c>, in document order (FS-01 §6.5). An <c>xf</c>'s <c>@fillId</c> indexes this
    /// list; <see cref="Fill.M1Solid"/> is what M1 paints for each entry.
    /// </summary>
    public IReadOnlyList<Fill> Fills => _fills;

    /// <summary>How many <c>fills/fill</c> slots the part declares.</summary>
    /// <remarks>
    /// <see cref="Fills"/>'s own length, kept as a named member because that is the number an
    /// <c>xf</c>'s <c>@fillId</c> is range-checked against and the three sibling tables still spell
    /// it the same way.
    /// </remarks>
    public int FillCount => _fills.Length;

    /// <summary>How many <c>borders/border</c> slots the part declares.</summary>
    public int BorderCount => _borders.Length;

    /// <summary>
    /// <c>dxfs</c>, in document order — the differential formats of §6.2's tail. A <c>cfRule</c>'s
    /// <c>@dxfId</c> and a table style's indexes address this list; use
    /// <see cref="TryResolveDifferentialFormat(int, out DxfRecord)"/> rather than indexing it
    /// directly.
    /// </summary>
    public IReadOnlyList<DxfRecord> DifferentialFormats => _differentialFormats;

    /// <summary>
    /// How many <c>dxfs/dxf</c> slots the part declares. An index past this is <b>W2006</b>, which
    /// the consumer that read the index raises (§6.2).
    /// </summary>
    public int DifferentialFormatCount => _differentialFormats.Length;

    /// <summary>How many <c>tableStyles/tableStyle</c> entries the part declares (§6.1).</summary>
    public int TableStyleCount { get; }

    /// <summary>
    /// The looks a table of this workbook can ask for, by name whatever the case: the workbook's own
    /// <c>tableStyles</c> and, where a sheet has a table, the ones that come with Excel (§6.9).
    /// </summary>
    public ImmutableDictionary<string, TableStyle> TableStyles { get; init; } = NoTableStyles;

    /// <summary>
    /// Cell formats made after the file was read, for cells that take a look from elsewhere (§6.9): -1 names the
    /// first of them, -2 the second.
    /// </summary>
    /// <remarks>
    /// Behind the file's own they would have a number that a file can state: a row or a cell that names a format its
    /// workbook does not have would take the look of another cell. A number in a file is never negative.
    /// </remarks>
    public ImmutableArray<CellFormat> AddedFormats { get; init; } = [];

    /// <summary>Fonts made after the file was read, numbered like <see cref="AddedFormats"/>.</summary>
    public ImmutableArray<FontRecord> AddedFonts { get; init; } = [];

    /// <summary>The legacy indexed palette, including any <c>colors/indexedColors</c> override (§6.7.1).</summary>
    public IndexedPalette Palette { get; }

    /// <summary>
    /// The styles its slicers and timelines can name (FS-01 §6.10), those of Excel among them;
    /// <see cref="SlicerStyles.None"/> for a workbook that has neither.
    /// </summary>
    public SlicerStyles SlicerStyles { get; init; } = SlicerStyles.None;

    /// <summary>
    /// The <em>Normal</em> named style — the <c>cellStyles/cellStyle</c> with
    /// <c>@builtinId="0"</c> — or <see langword="null"/> when the workbook declares none.
    /// </summary>
    /// <remarks>
    /// Matched on <c>@builtinId</c> alone, which is what §6.1 keys the rule on — an entry with no
    /// <c>@name</c> is still <em>Normal</em> if it says so. The first such entry in document order
    /// wins: §6.1 speaks of "the named style with <c>builtinId="0"</c>" in the singular and the
    /// schema does not stop a producer writing two; first-wins is this project's convention for a
    /// slot the format admits only once.
    /// </remarks>
    public NamedCellStyle? NormalStyle { get; }

    /// <summary>
    /// FS-01 §6.2's <c>s(cell)</c>: which <c>cellXfs</c> index applies to a cell, first match wins.
    /// </summary>
    /// <param name="cell">The cell.</param>
    /// <param name="row">The row the cell is in.</param>
    /// <param name="columns">The sheet's <c>cols</c> spans, in document order.</param>
    /// <returns>The style index; <see cref="DefaultStyleIndex"/> when nothing states one.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <remarks>
    /// <para>The order is the section's, verbatim: the cell's own <c>@s</c> <b>if present</b>, else
    /// the row's <c>@s</c> when the row carries <c>@customFormat="1"</c>, else the <c>@style</c> of
    /// a <c>cols/col</c> span covering the column, else 0. "If present" is why
    /// <see cref="Cell.XfIndex"/> is nullable — the schema's own default for <c>c/@s</c> is 0, so
    /// an explicit <c>s="0"</c> and an absent <c>@s</c> are the same value and only presence
    /// separates them (FS-01 OPEN-28).</para>
    /// <para>A covering span that states no <c>@style</c> does not end the search: §6.2's condition
    /// is that a covering span <em>defines</em> <c>@style</c>. Where two spans overlap and both
    /// define one, the earlier in document order wins — <c>cols</c> spans do not overlap in a valid
    /// file and §6.2 states no tie-break (OPEN-28).</para>
    /// <para>The column scan is linear. A sheet's <c>cols</c> list is a handful of spans, and a
    /// consumer painting millions of cells is expected to hoist its own per-column lookup rather
    /// than have this method keep an index the model would then have to keep consistent.</para>
    /// </remarks>
    public static int StyleIndexFor(Cell cell, Row row, IReadOnlyList<ColumnSpan> columns)
    {
        ArgumentNullException.ThrowIfNull(cell);
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(columns);

        if (cell.XfIndex is int own)
        {
            return own;
        }

        if (row.CustomFormat)
        {
            return row.StyleXf;
        }

        int column = cell.Ref.Col1;
        foreach (ColumnSpan span in columns)
        {
            if (column >= span.Min && column <= span.Max && span.StyleXf is int spanStyle)
            {
                return spanStyle;
            }
        }

        return DefaultStyleIndex;
    }

    /// <summary>
    /// The effective format for a style index (FS-01 §6.2), or <see cref="CellFormat.Default"/>
    /// when the index addresses no <c>cellXfs</c> entry.
    /// </summary>
    /// <param name="index">A <c>cellXfs</c> index, from <see cref="StyleIndexFor"/>.</param>
    /// <returns>The format. The same instance every time for the same in-range index.</returns>
    /// <remarks>
    /// Callers that must report an index addressing nothing use
    /// <see cref="TryResolve(int, out CellFormat)"/> — FS-01 states no rule and no warning code for
    /// that case (OPEN-28), so this overload cannot report it and does not pretend to.
    /// </remarks>
    public CellFormat Resolve(int index)
    {
        TryResolve(index, out CellFormat format);
        return format;
    }

    /// <summary>
    /// The effective format for a style index, and whether the index addressed a record at all.
    /// </summary>
    /// <param name="index">A <c>cellXfs</c> index, or the negative number of one of <see cref="AddedFormats"/>.</param>
    /// <param name="format">
    /// The format: the table's own record, or <see cref="CellFormat.Default"/> when
    /// <paramref name="index"/> addresses nothing.
    /// </param>
    /// <returns>
    /// <see langword="false"/> when the index addresses no <c>cellXfs</c> entry. FS-01 assigns that
    /// case no warning code, so the reading — the schema-default format — is signalled here and the
    /// consumer that resolved the cell owns the report entry (FS-01 OPEN-28).
    /// </returns>
    public bool TryResolve(int index, out CellFormat format)
    {
        bool found = TryFind(index, _cellFormats, AddedFormats, out CellFormat? record);
        format = record ?? CellFormat.Default;
        return found;
    }

    /// <summary>The record a number names: of the file's own, or below zero of the added ones.</summary>
    private static bool TryFind<T>(int number, ImmutableArray<T> own, ImmutableArray<T> added, out T? record)
        where T : class
    {
        (ImmutableArray<T> records, int at) = number >= 0 ? (own, number) : (added, ~number);
        record = at < records.Length ? records[at] : null;
        return record is not null;
    }

    /// <summary>
    /// The font record a <c>fontId</c> names (§6.4), or <see cref="FontRecord.Default"/> when the
    /// id addresses no <c>fonts/font</c> record.
    /// </summary>
    /// <param name="fontId">An <c>xf</c>'s <see cref="CellFormat.FontId"/>.</param>
    /// <returns>The record. The same instance every time for the same in-range id.</returns>
    /// <remarks>
    /// Callers that must report an id addressing nothing use
    /// <see cref="TryResolveFont(int, out FontRecord)"/>, for the reason
    /// <see cref="Resolve(int)"/> gives about its own out-of-range arm (FS-01 OPEN-28 (a)).
    /// </remarks>
    public FontRecord ResolveFont(int fontId)
    {
        TryResolveFont(fontId, out FontRecord font);
        return font;
    }

    /// <summary>
    /// The font record a <c>fontId</c> names, and whether the id addressed a record at all.
    /// </summary>
    /// <param name="fontId">
    /// An <c>xf</c>'s <see cref="CellFormat.FontId"/>; a negative one names one of <see cref="AddedFonts"/>.
    /// </param>
    /// <param name="font">
    /// The record, or <see cref="FontRecord.Default"/> when <paramref name="fontId"/> addresses
    /// nothing.
    /// </param>
    /// <returns>
    /// <see langword="false"/> when the id addresses no record. FS-01 assigns that case no warning
    /// code — the same silence §6.2 leaves for a style index past <c>cellXfs</c> — so the reading
    /// is signalled here and the consumer owns the report entry (FS-01 OPEN-32).
    /// </returns>
    public bool TryResolveFont(int fontId, out FontRecord font)
    {
        bool found = TryFind(fontId, _fonts, AddedFonts, out FontRecord? record);
        font = record ?? FontRecord.Default;
        return found;
    }

    /// <summary>
    /// The border record a <c>borderId</c> names (§6.6), or <see cref="BorderRecord.None"/> when
    /// the id addresses no <c>borders/border</c> record.
    /// </summary>
    /// <param name="borderId">An <c>xf</c>'s <see cref="CellFormat.BorderId"/>.</param>
    /// <returns>The record. The same instance every time for the same in-range id.</returns>
    public BorderRecord ResolveBorder(int borderId)
    {
        TryResolveBorder(borderId, out BorderRecord border);
        return border;
    }

    /// <summary>
    /// The border record a <c>borderId</c> names, and whether the id addressed a record at all.
    /// </summary>
    /// <param name="borderId">An <c>xf</c>'s <see cref="CellFormat.BorderId"/>.</param>
    /// <param name="border">
    /// The record, or <see cref="BorderRecord.None"/> when <paramref name="borderId"/> addresses
    /// nothing.
    /// </param>
    /// <returns>
    /// <see langword="false"/> when the id addresses no record, for the reason
    /// <see cref="TryResolveFont(int, out FontRecord)"/> gives (FS-01 OPEN-32).
    /// </returns>
    public bool TryResolveBorder(int borderId, out BorderRecord border)
    {
        if (borderId >= 0 && borderId < _borders.Length)
        {
            border = _borders[borderId];
            return true;
        }

        border = BorderRecord.None;
        return false;
    }

    /// <summary>
    /// The differential format a <c>dxf</c> index names (§6.2), and whether the index addressed a
    /// record at all.
    /// </summary>
    /// <param name="index">A <c>dxfs</c> index — a <c>cfRule</c>'s <c>@dxfId</c>, or a table style's.</param>
    /// <param name="dxf">
    /// The record, or <see cref="DxfRecord.None"/> — which overrides nothing — when
    /// <paramref name="index"/> addresses no <c>dxfs/dxf</c> record.
    /// </param>
    /// <returns>
    /// <see langword="false"/> when the index addresses no record. That is §6.2's <b>W2006</b>
    /// path — "dxf index out of range; differential format ignored" — and the substitution is
    /// already made: <see cref="DxfRecord.None"/> claims no facet, so composing it changes nothing.
    /// </returns>
    /// <remarks>
    /// <para><b>There is no silent overload</b>, unlike <see cref="Resolve(int)"/>,
    /// <see cref="ResolveFont(int)"/> and <see cref="ResolveBorder(int)"/>. Those three answer
    /// cases FS-01 gives no warning code (OPEN-28, OPEN-32), so a caller that cannot report is not
    /// hiding anything. This one has a code, and FS-00 §3's rule is that a deviation is recorded at
    /// the moment of decision — an overload that dropped a differential format without saying so
    /// would be a silent approximation with a documented code sitting unused.</para>
    /// <para><b>The check is here so both consumers share it.</b> A <c>cfRule/@dxfId</c> is read
    /// while a worksheet is parsed and FS-04 §6's composition runs long afterwards, and a range
    /// check written twice is a range check that can disagree with itself. The <em>code</em> is the
    /// caller's: FS-01 §6.2 gives this shape W2006 while FS-04 §3 step 6 gives a CF rule's
    /// unresolvable <c>@dxfId</c> its own W2504, and which of the two a call site owes is a
    /// question for those two sections rather than for this method (FS-01 <b>OPEN-33</b>).</para>
    /// </remarks>
    public bool TryResolveDifferentialFormat(int index, out DxfRecord dxf)
    {
        if (index >= 0 && index < _differentialFormats.Length)
        {
            dxf = _differentialFormats[index];
            return true;
        }

        dxf = DxfRecord.None;
        return false;
    }

    /// <summary>
    /// The format code the workbook's own <c>numFmts</c> gives an id (§6.3).
    /// </summary>
    /// <param name="id">The <c>numFmtId</c>.</param>
    /// <param name="code">The format code, or <see langword="null"/> when the workbook defines none.</param>
    /// <returns>
    /// Whether the workbook defines the id. <see langword="true"/> wins over the built-in table
    /// with no warning — redefining a built-in id is valid per ECMA-376 (§6.3).
    /// </returns>
    public bool TryGetNumberFormatCode(int id, [NotNullWhen(true)] out string? code) =>
        _numberFormats.TryGetValue(id, out code);

    /// <summary>
    /// FS-01 §6.3's effective id resolution: whether an id names a format at all — the workbook's
    /// own <c>numFmts</c> first, then FS-02 §16's built-in ids.
    /// </summary>
    /// <param name="id">The <c>numFmtId</c>.</param>
    /// <returns>
    /// <see langword="false"/> is the <b>W2001</b> path: the id names nothing and <c>General</c> is
    /// used.
    /// </returns>
    public bool IsKnownNumberFormatId(int id) =>
        _numberFormats.ContainsKey(id) || BuiltInNumberFormats.Contains(id);
}
