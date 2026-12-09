using System.Globalization;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// Model construction for these tests: a sheet, its rows and cells, and a style table, each stated
/// in as few characters as the fact under test allows.
/// </summary>
/// <remarks>
/// One spelling for the whole project. <see cref="LayoutFixtures"/> builds its two committed
/// workbooks out of these and the unit tests build their one-cell sheets out of the same ones, so a
/// fixture and the paired A/B that explains it are demonstrably the same kind of object.
/// </remarks>
internal static class TestSheets
{
    /// <summary>A worksheet with nothing but the members a test names.</summary>
    /// <param name="rows">The rows, sparse and ascending.</param>
    /// <param name="merges">The merged ranges.</param>
    /// <param name="columns">The <c>cols</c> spans.</param>
    /// <param name="kind">Worksheet, chartsheet, dialog sheet or macro sheet.</param>
    /// <param name="name">The sheet name.</param>
    /// <param name="index">The 0-based position in workbook order — what <c>@localSheetId</c> addresses.</param>
    /// <param name="format">
    /// <c>sheetFormatPr</c>, or <see langword="null"/> for <see cref="SheetFormat.Unspecified"/>.
    /// The one member any test here needs it for is <c>@zeroHeight</c>, which FS-03 §3.1 makes the
    /// answer for every row the file does not state.
    /// </param>
    /// <returns>The sheet.</returns>
    internal static Sheet Of(
        IReadOnlyList<Row>? rows = null,
        IReadOnlyList<CellRange>? merges = null,
        IReadOnlyList<ColumnSpan>? columns = null,
        SheetKind kind = SheetKind.Worksheet,
        string name = "Sheet1",
        int index = 0,
        SheetFormat? format = null) => new(
        index,
        SheetId: index + 1,
        name,
        kind,
        SheetVisibility.Visible,
        RightToLeft: false,
        format ?? SheetFormat.Unspecified,
        columns ?? [],
        rows ?? [],
        merges ?? [],
        Hyperlinks: [],
        ConditionalFormatting: [],
        ConditionalFormattingExtensions: [],
        SparklineGroups: [],
        Print: null,
        SheetDetections.None,
        Drawings: []);

    /// <summary>A row that states no format of its own.</summary>
    /// <param name="index1">The row number, 1-based.</param>
    /// <param name="cells">Its cells, ascending by column.</param>
    /// <returns>The row.</returns>
    internal static Row PlainRow(int index1, params Cell[] cells) => new(
        index1,
        HeightPt: null,
        Hidden: false,
        CustomHeight: false,
        StyleXf: 0,
        CustomFormat: false,
        OutlineLevel: 0,
        cells);

    /// <summary>
    /// A row carrying <c>@s</c> and <c>@customFormat="1"</c> — the row-default half of FS-03
    /// §4.2's carve-out, and the only shape in which <c>row/@s</c> reaches a cell at all (FS-01
    /// §6.2).
    /// </summary>
    /// <param name="index1">The row number, 1-based.</param>
    /// <param name="styleXf">The <c>cellXfs</c> index the row states.</param>
    /// <param name="cells">Its cells, ascending by column.</param>
    /// <returns>The row.</returns>
    internal static Row StyledRow(int index1, int styleXf, params Cell[] cells) => new(
        index1,
        HeightPt: null,
        Hidden: false,
        CustomHeight: false,
        styleXf,
        CustomFormat: true,
        OutlineLevel: 0,
        cells);

    /// <summary>A row carrying <c>@hidden="1"</c> — FS-03 §3.1's first hidden bullet.</summary>
    /// <param name="index1">The row number, 1-based.</param>
    /// <param name="cells">Its cells, ascending by column.</param>
    /// <returns>The row.</returns>
    internal static Row HiddenRow(int index1, params Cell[] cells) => new(
        index1,
        HeightPt: null,
        Hidden: true,
        CustomHeight: false,
        StyleXf: 0,
        CustomFormat: false,
        OutlineLevel: 0,
        cells);

    /// <summary>
    /// A row stating <c>@ht</c> and <c>@customHeight</c> and no <c>@hidden</c> — which §3.1 does
    /// <b>not</b> make hidden even at zero, because it gives rows no counterpart to §2.4 step 2's
    /// <c>width="0"</c> rule (FS-03 OPEN-58).
    /// </summary>
    /// <param name="index1">The row number, 1-based.</param>
    /// <param name="heightPt">The stated <c>@ht</c>, in points.</param>
    /// <param name="cells">Its cells, ascending by column.</param>
    /// <returns>The row.</returns>
    internal static Row RowOfHeight(int index1, double heightPt, params Cell[] cells) => new(
        index1,
        heightPt,
        Hidden: false,
        CustomHeight: true,
        StyleXf: 0,
        CustomFormat: false,
        OutlineLevel: 0,
        cells);

    /// <summary>A <c>cols/col</c> span carrying <c>@hidden="1"</c> — §2.4 step 2's first test.</summary>
    /// <param name="min">First column, 1-based.</param>
    /// <param name="max">Last column, 1-based and inclusive.</param>
    /// <returns>The span.</returns>
    internal static ColumnSpan HiddenColumns(int min, int max) => new(
        min,
        max,
        WidthChars: null,
        Hidden: true,
        CustomWidth: false,
        StyleXf: null,
        OutlineLevel: 0);

    /// <summary>A <c>cols/col</c> span stating a width — §2.4 step 2's second test at zero.</summary>
    /// <param name="min">First column, 1-based.</param>
    /// <param name="max">Last column, 1-based and inclusive.</param>
    /// <param name="widthChars">The stated <c>@width</c>, in MDW characters.</param>
    /// <returns>The span.</returns>
    internal static ColumnSpan ColumnsOfWidth(int min, int max, double widthChars) => new(
        min,
        max,
        widthChars,
        Hidden: false,
        CustomWidth: true,
        StyleXf: null,
        OutlineLevel: 0);

    /// <summary>A cell that exists and carries no value — <c>&lt;c r="A2" s="1"/&gt;</c>.</summary>
    /// <param name="a1">Where it is.</param>
    /// <param name="style">Its <c>@s</c>, or <see langword="null"/> when it states none.</param>
    /// <returns>The cell.</returns>
    internal static Cell Blank(string a1, int? style) =>
        new(Ref(a1), CellValue.Blank.Instance, style, Formula: null);

    /// <summary>A cell carrying text.</summary>
    /// <param name="a1">Where it is.</param>
    /// <param name="text">Its characters; the empty string is a cell with none.</param>
    /// <param name="style">Its <c>@s</c>, or <see langword="null"/> when it states none.</param>
    /// <returns>The cell.</returns>
    internal static Cell Text(string a1, string text, int? style = null) =>
        new(Ref(a1), new CellValue.Text(RichText.Plain(text)), style, Formula: null);

    /// <summary>
    /// A cell carrying text as several runs — the shape <see cref="Text"/> cannot state, because
    /// <see cref="RichText.Plain"/> is one run by definition.
    /// </summary>
    /// <param name="a1">Where it is.</param>
    /// <param name="runs">The runs' characters, in document order; each may be empty.</param>
    /// <returns>The cell.</returns>
    /// <remarks>
    /// FS-01 §5's other half: a <c>si</c> with several <c>r</c> children reaches the model as a
    /// <see cref="RichText"/> of that many runs, and FS-03 §4.2(a)'s "non-empty rich text" is a
    /// statement about the sequence rather than about any one of them.
    /// </remarks>
    internal static Cell RichCell(string a1, params string[] runs) => new(
        Ref(a1),
        new CellValue.Text(new RichText([.. runs.Select(static run => new RichRun(run, null))])),
        XfIndex: null,
        Formula: null);

    /// <summary>A cell carrying a number.</summary>
    /// <param name="a1">Where it is.</param>
    /// <param name="value">Its value.</param>
    /// <param name="style">Its <c>@s</c>, or <see langword="null"/> when it states none.</param>
    /// <returns>The cell.</returns>
    internal static Cell Number(string a1, double value, int? style = null) =>
        new(Ref(a1), new CellValue.Number(value), style, Formula: null);

    /// <summary>A <c>cols</c> span that states a default format for its columns.</summary>
    /// <param name="min">First column, 1-based.</param>
    /// <param name="max">Last column, 1-based and inclusive.</param>
    /// <param name="styleXf">The <c>@style</c> the span states.</param>
    /// <returns>The span.</returns>
    internal static ColumnSpan StyledColumns(int min, int max, int styleXf) => new(
        min,
        max,
        WidthChars: null,
        Hidden: false,
        CustomWidth: false,
        styleXf,
        OutlineLevel: 0);

    /// <summary>An <c>xf</c> naming a fill and a border slot and nothing else.</summary>
    /// <param name="fillId">The <c>@fillId</c>.</param>
    /// <param name="borderId">The <c>@borderId</c>.</param>
    /// <param name="fontId">The <c>@fontId</c>.</param>
    /// <param name="numberFormatId">The <c>@numFmtId</c>.</param>
    /// <returns>The format.</returns>
    internal static CellFormat Xf(
        int fillId = 0,
        int borderId = 0,
        int fontId = 0,
        int numberFormatId = 0) =>
        new(numberFormatId, fontId, fillId, borderId, CellAlignment.Default, CellProtection.Default, StyleXfId: 0);

    /// <summary>A style table holding just the slots a test names.</summary>
    /// <param name="cellFormats"><c>cellXfs</c>, in order.</param>
    /// <param name="fills"><c>fills</c>, in order.</param>
    /// <param name="borders"><c>borders</c>, in order.</param>
    /// <param name="fonts"><c>fonts</c>, in order.</param>
    /// <returns>The table.</returns>
    internal static StyleTable Styles(
        IReadOnlyList<CellFormat> cellFormats,
        IReadOnlyList<Fill>? fills = null,
        IReadOnlyList<BorderRecord>? borders = null,
        IReadOnlyList<FontRecord>? fonts = null) => new(
        cellFormats,
        namedFormats: [CellFormat.Default],
        namedStyles: [new NamedCellStyle("Normal", StyleXfId: 0, BuiltInId: StyleTable.NormalBuiltInId)],
        numberFormats: new Dictionary<int, string>(),
        fonts ?? [FontRecord.Default],
        fills ?? [Fill.None],
        borders ?? [BorderRecord.None],
        differentialFormats: [],
        tableStyleCount: 0,
        IndexedPalette.Default);

    /// <summary>A rectangle written the way a fixture reads it.</summary>
    /// <param name="from">The top-left corner, as an A1 reference.</param>
    /// <param name="to">The bottom-right corner.</param>
    /// <returns>The range.</returns>
    internal static CellRange Range(string from, string to) => new(Ref(from), Ref(to));

    /// <summary>A 1-based address written the way a fixture reads: <c>C4</c>, <c>K3</c>.</summary>
    /// <param name="a1">The reference, uppercase letters then digits, no <c>$</c>.</param>
    /// <returns>The address.</returns>
    /// <remarks>
    /// The inverse of <see cref="CellRef.ToA1"/>, and <c>LayoutFixtureRegeneration</c> asserts the
    /// round trip for every cell the fixtures declare — so a fixture that reads <c>C4</c> is at
    /// <c>C4</c>, rather than wherever ten lines of hand-written base-26 put it.
    /// </remarks>
    internal static CellRef Ref(string a1)
    {
        ArgumentException.ThrowIfNullOrEmpty(a1);

        int column = 0;
        int at = 0;
        while (at < a1.Length && a1[at] is >= 'A' and <= 'Z')
        {
            column = (column * 26) + (a1[at] - 'A' + 1);
            at++;
        }

        return new CellRef(int.Parse(a1[at..], CultureInfo.InvariantCulture), column);
    }
}
