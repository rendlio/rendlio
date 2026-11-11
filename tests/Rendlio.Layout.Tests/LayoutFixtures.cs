using System.Globalization;
using System.Text;
using Rendlio.Harness;
using Rendlio.Model;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The generator behind <c>spec/fixtures/LAY/*</c>: the two workbooks FS-03 §4 is asserted against,
/// and the model each of them declares.
/// </summary>
/// <remarks>
/// <para>
/// <b>One declaration, two spellings.</b> A fixture is stated here as
/// <c>Rendlio.Model</c> records — the sheet, its rows and cells, its merges, its defined names, its
/// style table — and the <c>input.xlsx</c> is <em>written from those records</em>. Nothing is
/// transcribed twice, so the workbook a reader opens and the model the assertions run over cannot
/// come apart. <c>LayoutFixtureRegeneration</c> holds the committed bytes to this declaration, and
/// <c>spec/excel-verdicts.json</c> holds desktop Excel's verdict to those exact bytes.
/// </para>
/// <para>
/// <b>The model is built rather than parsed, and that is the same arrangement FS-06's fixtures
/// use</b> (<c>Rendlio.Text.Tests.CjkDetectFixtureTests</c>): this project references
/// <c>Rendlio.Layout</c> and the stage above it, not <c>Rendlio.Ooxml</c>, and FS-03 §12's
/// assembly is unmerged, so nothing can yet walk a workbook end to end. Each fixture's
/// <c>README.md</c> says so and names the child that will backfill <c>expected.ir.json</c>.
/// </para>
/// <para>
/// <b>No theme part.</b> Neither package references a theme colour or a scheme font, so a theme
/// would be a part nothing reads — and <c>spec/fixtures/README.md</c> §3 records that four of the
/// tree's five hand-written themes were schema-incomplete and Excel refused every package carrying
/// one. <c>CF/data-bar-classic-defaults</c> and <c>TXT/metrics-default-row-height</c> are the
/// precedents: no theme part, opens cleanly.
/// </para>
/// <para>
/// The two packages share one <c>xl/styles.xml</c>. It is the used-range fixture's subject —
/// §4.2(b)'s fill and border against the font-only and number-format-only styling that must not
/// count — and the print-area fixture uses only <c>xf</c> 0 of it. One table rather than two keeps
/// the generator's own style indices unambiguous.
/// </para>
/// </remarks>
internal static class LayoutFixtures
{
    /// <summary>
    /// FS-03 §4.1 — <c>_xlnm.Print_Area</c> as a union of two rectangles, each paginated separately
    /// in the order listed, and neither of them trimmed to the content it happens to contain.
    /// </summary>
    internal const string PrintAreaMulti = "LAY/print-area-multi";

    /// <summary>
    /// FS-03 §4.2 — the significance predicate (a)–(c) and its normative row/column carve-out, read
    /// off a sheet whose tight bounding box is smaller than its addressed extent on all four sides.
    /// </summary>
    internal const string UsedRangeTrim = "LAY/used-range-trim";

    /// <summary>
    /// FS-03 §4.2(d) — the clause the sibling fixture cannot state: a sheet whose trimmed rectangle
    /// is larger with FS-04's evaluation wired in than without it, because its only content past the
    /// data block is a cell conditional formatting paints and nothing else does.
    /// </summary>
    internal const string UsedRangeCf = "LAY/used-range-cf";

    /// <summary>The one sheet of <see cref="PrintAreaMulti"/>.</summary>
    internal const string PrintAreaSheetName = "Areas";

    /// <summary>The one sheet of <see cref="UsedRangeTrim"/>.</summary>
    internal const string UsedRangeSheetName = "Used";

    /// <summary>The one sheet of <see cref="UsedRangeCf"/>.</summary>
    internal const string CfUsedSheetName = "CfUsed";

    /// <summary>
    /// <see cref="PrintAreaMulti"/>'s <c>_xlnm.Print_Area</c> text, exactly as the workbook writes
    /// it.
    /// </summary>
    /// <remarks>
    /// The right-hand block is listed <b>first</b>, on purpose. §4.1 says the ranges are paginated
    /// "separately, in the order listed", and a union written left-to-right agrees with a
    /// hypothetical implementation that sorted by coordinate — so it could not tell the two apart.
    /// This one can.
    /// </remarks>
    internal const string PrintAreaText = "Areas!$H$1:$M$40,Areas!$A$1:$F$40";

    /// <summary>The <c>cellXfs</c> entry whose only non-default property is its font (§4.2(b)).</summary>
    internal const int FontOnlyXf = 1;

    /// <summary>The <c>cellXfs</c> entry whose only non-default property is its number format.</summary>
    internal const int NumberFormatOnlyXf = 2;

    /// <summary>The <c>cellXfs</c> entry that paints a solid fill, and nothing else.</summary>
    internal const int FillXf = 3;

    /// <summary>The <c>cellXfs</c> entry that draws a thin bottom edge, and nothing else.</summary>
    internal const int BottomBorderXf = 4;

    /// <summary>
    /// The <c>cellXfs</c> entry that draws a <b>diagonal</b> and none of §4.2(b)'s four edges.
    /// </summary>
    internal const int DiagonalOnlyXf = 5;

    /// <summary>The column <see cref="UsedRangeTrim"/> styles through <c>col/@style</c>.</summary>
    internal const int StyledColumn = 11;

    /// <summary>
    /// The <c>dxfs</c> record that claims FS-04 §6's <b>fill</b> facet — one of §4.2(d)'s four.
    /// </summary>
    internal const int CfFillDxf = 0;

    /// <summary>
    /// The <c>dxfs</c> record that claims a font facet and none of §4.2(d)'s four — (d)'s
    /// counterpart to §4.2(b)'s "font-only … styling does not count".
    /// </summary>
    internal const int CfFontOnlyDxf = 1;

    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private const string Relationships =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    private const string PackageRelationships =
        "http://schemas.openxmlformats.org/package/2006/relationships";

    private const string ContentTypesNamespace =
        "http://schemas.openxmlformats.org/package/2006/content-types";

    private const string WorkbookType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml";

    private const string WorksheetType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml";

    private const string StylesType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml";

    /// <summary>
    /// The workbook's <c>fonts</c>: the record the model carries, beside the markup that spells it.
    /// </summary>
    /// <remarks>
    /// Nothing in §4.2 reads a font — that is the point of <see cref="FontOnlyXf"/> — so the second
    /// face exists to make "font-only styling does not count" a claim about a cell that really is
    /// styled rather than about one that is not.
    /// </remarks>
    private static readonly (FontRecord Record, string Xml)[] Fonts =
    [
        (
            new FontRecord(
                Name: "Calibri",
                SizePt: 11,
                Bold: false,
                Italic: false,
                UnderlineKind.None,
                Strike: false,
                VertAlignKind.Baseline,
                Color: null,
                Family: 2,
                Charset: null,
                Scheme: null),
            """<font><sz val="11"/><name val="Calibri"/><family val="2"/></font>"""),
        (
            new FontRecord(
                Name: "Calibri",
                SizePt: 11,
                Bold: true,
                Italic: false,
                UnderlineKind.None,
                Strike: false,
                VertAlignKind.Baseline,
                Color: Rgba.FromRgb(0xC0, 0x00, 0x00),
                Family: 2,
                Charset: null,
                Scheme: null),
            """<font><b/><sz val="11"/><color rgb="FFC00000"/><name val="Calibri"/><family val="2"/></font>"""),
    ];

    /// <summary>The workbook's <c>fills</c>, record beside markup.</summary>
    /// <remarks>
    /// Slots 0 and 1 are the pair every Excel writer emits first (<c>none</c> then <c>gray125</c>),
    /// kept so the table looks like one a producer wrote. Slot 2 is <see cref="FillXf"/>'s, and its
    /// <c>patternFill</c> states only a <c>fgColor</c>: FS-01 §6.5's omitted-<c>bgColor</c> default
    /// is <c>FFFFFFFF</c>, so leaving the element out is the one spelling whose model value needs no
    /// palette lookup to state here.
    /// </remarks>
    private static readonly (Fill Record, string Xml)[] Fills =
    [
        (Fill.None, """<fill><patternFill patternType="none"/></fill>"""),
        (
            new Fill.Pattern(PatternType.Gray125, Rgba.Black, Rgba.White),
            """<fill><patternFill patternType="gray125"/></fill>"""),
        (
            new Fill.Pattern(PatternType.Solid, Rgba.FromRgb(0xFF, 0xF2, 0xCC), Rgba.White),
            """<fill><patternFill patternType="solid"><fgColor rgb="FFFFF2CC"/></patternFill></fill>"""),
    ];

    /// <summary>The workbook's <c>borders</c>, record beside markup.</summary>
    /// <remarks>
    /// The children are written in <c>CT_Border</c>'s own sequence — left, right, top, bottom,
    /// diagonal — because a fixture that stated them out of order is one of the two accidents that
    /// made desktop Excel refuse <c>STY/borders-all-styles</c> (<c>spec/fixtures/README.md</c> §3).
    /// </remarks>
    private static readonly (BorderRecord Record, string Xml)[] Borders =
    [
        (BorderRecord.None, """<border><left/><right/><top/><bottom/><diagonal/></border>"""),
        (
            new BorderRecord(
                Left: BorderEdge.None,
                Right: BorderEdge.None,
                Top: BorderEdge.None,
                Bottom: new BorderEdge(BorderStyle.Thin, Rgba.Black),
                Diagonal: BorderEdge.None,
                DiagonalUp: false,
                DiagonalDown: false),
            """<border><left/><right/><top/><bottom style="thin"><color rgb="FF000000"/></bottom><diagonal/></border>"""),
        (
            new BorderRecord(
                Left: BorderEdge.None,
                Right: BorderEdge.None,
                Top: BorderEdge.None,
                Bottom: BorderEdge.None,
                Diagonal: new BorderEdge(BorderStyle.Thin, Rgba.Black),
                DiagonalUp: false,
                DiagonalDown: true),
            """<border diagonalDown="1"><left/><right/><top/><bottom/><diagonal style="thin"><color rgb="FF000000"/></diagonal></border>"""),
    ];

    /// <summary>The workbook's <c>cellXfs</c>, record beside markup — the six §4.2(b) is read with.</summary>
    private static readonly (CellFormat Record, string Xml)[] CellFormats =
    [
        (
            CellFormat.Default with { StyleXfId = 0 },
            """<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>"""),
        (
            new CellFormat(0, 1, 0, 0, CellAlignment.Default, CellProtection.Default, StyleXfId: 0),
            """<xf numFmtId="0" fontId="1" fillId="0" borderId="0" xfId="0" applyFont="1"/>"""),
        (
            new CellFormat(4, 0, 0, 0, CellAlignment.Default, CellProtection.Default, StyleXfId: 0),
            """<xf numFmtId="4" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>"""),
        (
            new CellFormat(0, 0, 2, 0, CellAlignment.Default, CellProtection.Default, StyleXfId: 0),
            """<xf numFmtId="0" fontId="0" fillId="2" borderId="0" xfId="0" applyFill="1"/>"""),
        (
            new CellFormat(0, 0, 0, 1, CellAlignment.Default, CellProtection.Default, StyleXfId: 0),
            """<xf numFmtId="0" fontId="0" fillId="0" borderId="1" xfId="0" applyBorder="1"/>"""),
        (
            new CellFormat(0, 0, 0, 2, CellAlignment.Default, CellProtection.Default, StyleXfId: 0),
            """<xf numFmtId="0" fontId="0" fillId="0" borderId="2" xfId="0" applyBorder="1"/>"""),
    ];

    /// <summary>
    /// <see cref="UsedRangeCf"/>'s <c>dxfs</c>, record beside markup — the two a CF rule's
    /// <c>@dxfId</c> reaches, and the pair FS-03 §4.2(d)'s "fill, border, icon, or data bar" is read
    /// against.
    /// </summary>
    /// <remarks>
    /// Only this fixture's package carries a <c>dxfs</c> group. The other two share
    /// <c>xl/styles.xml</c> with each other and neither states a CF rule, so writing the group into
    /// theirs would change committed bytes that <c>spec/excel-verdicts.json</c> pins for no gain.
    /// </remarks>
    private static readonly (DxfRecord Record, string Xml)[] Dxfs =
    [
        (
            new DxfRecord(
                Font: null,
                NumberFormat: null,
                new Fill.Pattern(PatternType.Solid, Rgba.Black, Rgba.FromRgb(0xC6, 0xEF, 0xCE)),
                Border: null,
                Alignment: null,
                Protection: null),
            """<dxf><fill><patternFill patternType="solid"><bgColor rgb="FFC6EFCE"/></patternFill></fill></dxf>"""),
        (
            new DxfRecord(
                new DxfFont(
                    Name: null,
                    SizePt: null,
                    Bold: true,
                    Italic: null,
                    Underline: null,
                    Strike: null,
                    VertAlign: null,
                    Color: null,
                    Family: null,
                    Charset: null,
                    Scheme: null),
                NumberFormat: null,
                Fill: null,
                Border: null,
                Alignment: null,
                Protection: null),
            """<dxf><font><b/></font></dxf>"""),
    ];

    /// <summary>Every fixture this generator produces, in ordinal id order.</summary>
    internal static IReadOnlyList<string> All => [PrintAreaMulti, UsedRangeCf, UsedRangeTrim];

    /// <summary>
    /// §4.2's answer for <see cref="UsedRangeTrim"/>: <c>C4:G10</c>.
    /// </summary>
    /// <remarks>
    /// Trimmed on all four sides of the sheet's addressed extent (<c>A2:K10</c>), and each of the
    /// four edges is somebody's: row 4 is <c>D4</c>'s, column C is the fill-only <c>C5</c>'s,
    /// column G is the border-only <c>G6</c>'s, and row 10 is the merge's. Every insignificant cell
    /// sits outside at least one of them — rows 2 and 3, columns A and B, and columns H, J and K —
    /// so a predicate that counted one of them would move an edge rather than pass unnoticed.
    /// </remarks>
    internal static CellRange UsedRangeTrimExpected { get; } =
        new(new CellRef(Row1: 4, Col1: 3), new CellRef(Row1: 10, Col1: 7));

    /// <summary>
    /// §4.1's answer for <see cref="PrintAreaMulti"/>: <c>H1:M40</c> then <c>A1:F40</c>, in the
    /// order <see cref="PrintAreaText"/> lists them and at their full stated extent.
    /// </summary>
    internal static IReadOnlyList<CellRange> PrintAreaMultiExpected { get; } =
    [
        new(new CellRef(Row1: 1, Col1: 8), new CellRef(Row1: 40, Col1: 13)),
        new(new CellRef(Row1: 1, Col1: 1), new CellRef(Row1: 40, Col1: 6)),
    ];

    /// <summary>
    /// §4.2's answer for <see cref="UsedRangeCf"/> with clause (d) left at
    /// <see cref="NoConditionalFormatFacets"/>: <c>B2:C3</c>, the data block and nothing else.
    /// </summary>
    /// <remarks>
    /// The <b>control</b> arm of the fixture's A/B. Every other cell of the sheet is a bare
    /// <c>c</c> element with no value and no <c>@s</c>, which (a) and (b) both decline, so this is
    /// the whole of what §4.2 can say before FS-04 is asked.
    /// </remarks>
    internal static CellRange UsedRangeCfWithoutFacets { get; } =
        new(new CellRef(Row1: 2, Col1: 2), new CellRef(Row1: 3, Col1: 3));

    /// <summary>
    /// §4.2's answer for <see cref="UsedRangeCf"/> with clause (d) answered by
    /// <see cref="CfPaintedBounds"/>: <c>B2:E6</c>.
    /// </summary>
    /// <remarks>
    /// <c>E6</c> is the cell CF alone makes significant — the rectangle's bottom edge and its right
    /// edge, both moved by (d) and by nothing else. <c>G8</c> is the negative and sits outside both:
    /// its rule matches too, and claims a font facet, which §4.2(d)'s "fill, border, icon, or data
    /// bar" excludes — so counting it would move two edges rather than pass unnoticed.
    /// </remarks>
    internal static CellRange UsedRangeCfExpected { get; } =
        new(new CellRef(Row1: 2, Col1: 2), new CellRef(Row1: 6, Col1: 5));

    /// <summary>The sheet a fixture declares.</summary>
    /// <param name="fixture">One of <see cref="All"/>.</param>
    /// <returns>The sheet, as FS-01 would build it from this fixture's <c>input.xlsx</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not one this generator knows.</exception>
    internal static Sheet Worksheet(string fixture) => fixture switch
    {
        PrintAreaMulti => PrintAreaWorksheet(),
        UsedRangeTrim => UsedRangeWorksheet(),
        UsedRangeCf => CfUsedWorksheet(),
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown LAY fixture."),
    };

    /// <summary>The workbook's defined names for a fixture, in document order.</summary>
    /// <param name="fixture">One of <see cref="All"/>.</param>
    /// <returns>The names; empty for a fixture that declares none.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not one this generator knows.</exception>
    internal static IReadOnlyList<DefinedName> DefinedNames(string fixture) => fixture switch
    {
        PrintAreaMulti =>
        [
            new DefinedName(
                DefinedName.PrintArea,
                LocalSheetId: 0,
                PrintAreaText,
                [
                    new NameArea(PrintAreaSheetName, NameAreaKind.Rectangle, PrintAreaMultiExpected[0]),
                    new NameArea(PrintAreaSheetName, NameAreaKind.Rectangle, PrintAreaMultiExpected[1]),
                ]),
        ],
        UsedRangeTrim => [],
        UsedRangeCf => [],
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown LAY fixture."),
    };

    /// <summary>The style table the two §4.2 fixtures without conditional formatting share (FS-01 §6.1).</summary>
    /// <returns>The table, built from the records this file declares beside their markup.</returns>
    internal static StyleTable Styles() => Table(differentialFormats: []);

    /// <summary>The style table one fixture's package states.</summary>
    /// <param name="fixture">One of <see cref="All"/>.</param>
    /// <returns>
    /// <see cref="Styles()"/> for the two that state no <c>dxfs</c>, and that table plus
    /// <see cref="Dxfs"/> for <see cref="UsedRangeCf"/>.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not one this generator knows.</exception>
    internal static StyleTable Styles(string fixture) => fixture switch
    {
        PrintAreaMulti or UsedRangeTrim => Styles(),
        UsedRangeCf => Table([.. Dxfs.Select(static entry => entry.Record)]),
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown LAY fixture."),
    };

    /// <summary>A fixture's <c>input.xlsx</c>, written from the records above.</summary>
    /// <param name="fixture">One of <see cref="All"/>.</param>
    /// <returns>The container bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not one this generator knows.</exception>
    internal static byte[] Workbook(string fixture)
    {
        Sheet sheet = Worksheet(fixture);
        return ZipBuilder.BuildStored(
            ZipEntrySpec.Text("[Content_Types].xml", ContentTypes()),
            ZipEntrySpec.Text("_rels/.rels", PackageRels()),
            ZipEntrySpec.Text("xl/workbook.xml", WorkbookPart(sheet, DefinedNames(fixture))),
            ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", WorkbookRels()),
            ZipEntrySpec.Text("xl/worksheets/sheet1.xml", WorksheetPart(sheet)),
            ZipEntrySpec.Text("xl/styles.xml", StylesPart(fixture)));
    }

    private static StyleTable Table(IReadOnlyList<DxfRecord> differentialFormats) => new(
        cellFormats: [.. CellFormats.Select(static entry => entry.Record)],
        namedFormats: [CellFormat.Default],
        namedStyles: [new NamedCellStyle("Normal", StyleXfId: 0, BuiltInId: StyleTable.NormalBuiltInId)],
        numberFormats: new Dictionary<int, string>(),
        fonts: [.. Fonts.Select(static entry => entry.Record)],
        fills: [.. Fills.Select(static entry => entry.Record)],
        borders: [.. Borders.Select(static entry => entry.Record)],
        differentialFormats,
        tableStyleCount: 0,
        IndexedPalette.Default);

    private static Sheet PrintAreaWorksheet() => new(
        Index: 0,
        SheetId: 1,
        Name: PrintAreaSheetName,
        Kind: SheetKind.Worksheet,
        Visibility: SheetVisibility.Visible,
        RightToLeft: false,
        Format: SheetFormat.Unspecified,
        Columns: [],

        // Three cells, all of them far inside the first listed area and none of them anywhere near
        // its edges: the used range of §4.2 would be A1:H2, so an implementation that trimmed an
        // explicit area — which §4.1 forbids — could not produce the expected rectangles by
        // accident.
        Rows:
        [
            PlainRow(1, TestSheets.Text("A1", "Left block"), TestSheets.Text("H1", "Right block")),
            PlainRow(2, Number("B2", 7)),
        ],
        Merges: [],
        Hyperlinks: [],
        ConditionalFormatting: [],
        ConditionalFormattingExtensions: [],
        Print: null,
        Detections: SheetDetections.None);

    private static Sheet UsedRangeWorksheet() => new(
        Index: 0,
        SheetId: 1,
        Name: UsedRangeSheetName,
        Kind: SheetKind.Worksheet,
        Visibility: SheetVisibility.Visible,
        RightToLeft: false,
        Format: SheetFormat.Unspecified,

        // Column K is styled through `col/@style` — §4.2's carve-out names this attribute — and K3
        // below is a cell with no `@s` of its own sitting in it. FS-01 §6.2's s(cell) would resolve
        // K3 to the filled xf; §4.2(b) reads the cell's own `@s` and finds none.
        Columns: [StyledColumns(StyledColumn, StyledColumn, FillXf)],
        Rows:
        [
            // Row 1 is absent entirely — the leading empty row §4.2's "trimmed on all four sides"
            // has to exclude, and the one no predicate can accidentally keep.
            //
            // Row 2 carries `@s` + `@customFormat="1"`, the other half of the carve-out. A2 states
            // its own font-only `@s` and B2 states none at all, so neither is significant: one for
            // the "font-only ... does not count" clause and one for the row-default rule.
            StyledRow(2, FillXf, Blank("A2", FontOnlyXf), Blank("B2", style: null)),

            // A3 is number-format-only. B3 states `s="0"` explicitly, which is a present `@s`
            // resolving to a format that paints nothing — the case that separates "has a
            // cell-level `@s`" from "is significant". K3 is the column-default probe.
            PlainRow(
                3,
                Blank("A3", NumberFormatOnlyXf),
                Blank("B3", 0),
                Blank("K3", style: null)),

            // (a). The first significant row, and the answer's top edge.
            PlainRow(4, TestSheets.Text("D4", "Alpha"), Number("E4", 42)),

            // (b), fill: a cell with no value at all whose own `@s` paints a solid fill. It owns
            // the answer's left edge, which is FS-03's own key assertion for this fixture — "style
            // -only fills extend range" is a claim about a boundary, so the cell that makes it is
            // on one.
            PlainRow(5, Blank("C5", FillXf)),

            // (b), border: one of §4.2(b)'s four edges, owning the answer's right edge.
            PlainRow(6, Blank("G6", BottomBorderXf)),

            // (a), "whitespace-only counts": one space, and nothing else.
            PlainRow(7, TestSheets.Text("E7", " ")),

            // Neither, and both outside the right edge so that counting either would move it: text
            // with no characters at all, and a border record that draws only a diagonal — which
            // §4.2(b)'s "four borders" excludes.
            PlainRow(8, TestSheets.Text("H8", string.Empty), Blank("J8", DiagonalOnlyXf)),

            // (c): the anchor is significant under (a) and the merge runs a row past it, which is
            // what puts the answer's bottom edge on row 10.
            PlainRow(9, TestSheets.Text("D9", "Merged")),
        ],
        Merges: [Range("D9", "E10")],
        Hyperlinks: [],
        ConditionalFormatting: [],
        ConditionalFormattingExtensions: [],
        Print: null,
        Detections: SheetDetections.None);

    /// <summary>
    /// <see cref="UsedRangeCf"/>'s sheet: a two-cell data block, and two cells that exist in
    /// <c>sheetData</c> holding nothing at all.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Every cell past <c>C3</c> is a bare <c>&lt;c/&gt;</c>.</b> That is what makes the A/B
    /// legible: (a) declines a cell with no cached value, (b) declines one with no cell-level
    /// <c>@s</c>, and (c) has no merge to work from — so §4.2 without clause (d) can only answer
    /// <c>B2:C3</c>, and any larger rectangle is (d)'s doing and nobody else's.
    /// </para>
    /// <para>
    /// <b>They are <em>present</em> rather than absent</b>, which is the point FS-03 OPEN-23 turns
    /// on: FS-01 §3's used range is the extent the sheet's cells span, so writing <c>E6</c> and
    /// <c>G8</c> into <c>sheetData</c> puts them inside the clip (d) is taken over. A fixture whose
    /// painted cell was outside that extent would assert the clip rather than the clause.
    /// </para>
    /// <para>
    /// <b>Two rules, one matching kind, two dxfs.</b> Both are <c>containsBlanks</c> and both match
    /// — the difference between the cells is entirely which facets their <c>@dxfId</c> claims, so
    /// the fixture separates "a CF rule applies to it" from "a CF rule applies <em>one of §4.2(d)'s
    /// four</em> to it" and nothing else varies with it.
    /// </para>
    /// </remarks>
    private static Sheet CfUsedWorksheet() => new(
        Index: 0,
        SheetId: 1,
        Name: CfUsedSheetName,
        Kind: SheetKind.Worksheet,
        Visibility: SheetVisibility.Visible,
        RightToLeft: false,
        Format: SheetFormat.Unspecified,
        Columns: [],
        Rows:
        [
            // (a). The data block, and the whole of the control arm's rectangle.
            PlainRow(2, TestSheets.Text("B2", "Alpha")),
            PlainRow(3, Number("C3", 7)),

            // Painted by CF, and by nothing else: the cell that moves the bottom and right edges.
            PlainRow(6, Blank("E6", style: null)),

            // Matched by CF, claiming a font facet only — outside both edges above, so a (d) that
            // counted a font claim would move them.
            PlainRow(8, Blank("G8", style: null)),
        ],
        Merges: [],
        Hyperlinks: [],
        ConditionalFormatting:
        [
            new CfBlock(
                [Range("E6", "E6")],
                [ContainsBlanks(priority: 1, dxfId: CfFillDxf, Range("E6", "E6"))],
                Pivot: false),
            new CfBlock(
                [Range("G8", "G8")],
                [ContainsBlanks(priority: 2, dxfId: CfFontOnlyDxf, Range("G8", "G8"))],
                Pivot: false),
        ],
        ConditionalFormattingExtensions: [],
        Print: null,
        Detections: SheetDetections.None);

    /// <summary>One <c>containsBlanks</c> rule over one range (FS-04 §5.3).</summary>
    private static CfRule ContainsBlanks(int priority, int dxfId, CellRange range) => new(
        priority,
        CfRuleType.ContainsBlanks,
        StopIfTrue: false,
        dxfId,
        [range],
        Operator: null,
        Text: null,
        TimePeriod: null,
        Rank: null,
        Percent: false,
        Bottom: false,
        AboveAverage: false,
        EqualAverage: false,
        StdDev: null,
        Operands: [],
        ColorScale: null,
        DataBar: null,
        IconSet: null,
        TwinId: null);

    private static string ContentTypes()
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<Types xmlns="{ContentTypesNamespace}">""");
        xml.Append(
            """<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>""");
        xml.Append("""<Default Extension="xml" ContentType="application/xml"/>""");
        foreach ((string part, string type) in ((string, string)[])
            [("/xl/workbook.xml", WorkbookType),
             ("/xl/worksheets/sheet1.xml", WorksheetType),
             ("/xl/styles.xml", StylesType)])
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<Override PartName="{part}" ContentType="{type}"/>""");
        }

        xml.Append("</Types>");
        return xml.ToString();
    }

    private static string PackageRels() =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="{PackageRelationships}"><Relationship Id="rId1" Type="{Relationships}/officeDocument" Target="xl/workbook.xml"/></Relationships>""";

    private static string WorkbookRels() =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="{PackageRelationships}"><Relationship Id="rId1" Type="{Relationships}/worksheet" Target="worksheets/sheet1.xml"/><Relationship Id="rId2" Type="{Relationships}/styles" Target="styles.xml"/></Relationships>""";

    private static string WorkbookPart(Sheet sheet, IReadOnlyList<DefinedName> names)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<workbook xmlns="{Main}" xmlns:r="{Relationships}">""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<sheets><sheet name="{Escape(sheet.Name)}" sheetId="1" r:id="rId1"/></sheets>""");

        // CT_Workbook's sequence puts definedNames after sheets; a name written before them is a
        // package Excel repairs rather than opens.
        if (names.Count > 0)
        {
            xml.Append("<definedNames>");
            foreach (DefinedName name in names)
            {
                xml.Append(
                    CultureInfo.InvariantCulture,
                    $"""<definedName name="{Escape(name.Name)}" localSheetId="{name.LocalSheetId}">{Escape(name.Text)}</definedName>""");
            }

            xml.Append("</definedNames>");
        }

        xml.Append("</workbook>");
        return xml.ToString();
    }

    private static string WorksheetPart(Sheet sheet)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<worksheet xmlns="{Main}">""");

        // CT_Worksheet's sequence, which desktop Excel checks and Rendlio's forward reader does
        // not: dimension, sheetViews, cols, sheetData, mergeCells. CT_SheetViews requires at least
        // one sheetView — an empty element is one of the two accidents that made Excel refuse
        // PARSE/defined-names-print (spec/fixtures/README.md §3).
        xml.Append(CultureInfo.InvariantCulture, $"""<dimension ref="{AddressedExtent(sheet)}"/>""");
        xml.Append("""<sheetViews><sheetView workbookViewId="0"/></sheetViews>""");

        if (sheet.Columns.Count > 0)
        {
            xml.Append("<cols>");
            foreach (ColumnSpan span in sheet.Columns)
            {
                xml.Append(string.Create(
                    CultureInfo.InvariantCulture,
                    $"<col min=\"{span.Min}\" max=\"{span.Max}\" style=\"{span.StyleXf}\"/>"));
            }

            xml.Append("</cols>");
        }

        xml.Append("<sheetData>");
        foreach (Row row in sheet.Rows)
        {
            xml.Append(row.CustomFormat
                ? string.Create(
                    CultureInfo.InvariantCulture,
                    $"<row r=\"{row.Index1}\" s=\"{row.StyleXf}\" customFormat=\"1\">")
                : string.Create(CultureInfo.InvariantCulture, $"<row r=\"{row.Index1}\">"));
            foreach (Cell cell in row.Cells)
            {
                xml.Append(CellXml(cell));
            }

            xml.Append("</row>");
        }

        xml.Append("</sheetData>");

        if (sheet.Merges.Count > 0)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<mergeCells count="{sheet.Merges.Count}">""");
            foreach (CellRange merge in sheet.Merges)
            {
                xml.Append(
                    CultureInfo.InvariantCulture,
                    $"""<mergeCell ref="{merge.From.ToA1()}:{merge.To.ToA1()}"/>""");
            }

            xml.Append("</mergeCells>");
        }

        // CT_Worksheet's sequence again: `conditionalFormatting` follows `mergeCells`. Every rule of
        // a block carries the block's own `@sqref`, which is FS-01 §4.1's arrangement and why the
        // block's ranges are written and the rules' are not.
        foreach (CfBlock block in sheet.ConditionalFormatting)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<conditionalFormatting sqref="{Sqref(block.Ranges)}">""");
            foreach (CfRule rule in block.Rules)
            {
                xml.Append(CfRuleXml(rule));
            }

            xml.Append("</conditionalFormatting>");
        }

        xml.Append("</worksheet>");
        return xml.ToString();
    }

    /// <summary>A block's <c>@sqref</c> — its ranges, space separated, in document order.</summary>
    private static string Sqref(IReadOnlyList<CellRange> ranges) =>
        string.Join(' ', ranges.Select(static range => range.From == range.To
            ? range.From.ToA1()
            : range.From.ToA1() + ":" + range.To.ToA1()));

    /// <summary>
    /// One <c>cfRule</c>, for the rule kinds these fixtures state.
    /// </summary>
    /// <remarks>
    /// The <c>default</c> arm throws rather than writing an empty element: a fixture that gained a
    /// rule type this writer does not spell would otherwise ship a package whose markup and whose
    /// declaration say different things, which is the one failure "one declaration, two spellings"
    /// exists to make impossible.
    /// </remarks>
    private static string CfRuleXml(CfRule rule) => rule.Type switch
    {
        CfRuleType.ContainsBlanks => string.Create(
            CultureInfo.InvariantCulture,
            $"<cfRule type=\"containsBlanks\" dxfId=\"{rule.DxfId}\" priority=\"{rule.Priority}\"/>"),
        _ => throw new NotSupportedException(
            $"LayoutFixtures writes no markup for a {rule.Type} rule; add the arm with the fixture."),
    };

    private static string CellXml(Cell cell)
    {
        string reference = cell.Ref.ToA1();
        string style = cell.XfIndex is int xf
            ? string.Create(CultureInfo.InvariantCulture, $" s=\"{xf}\"")
            : string.Empty;

        return cell.Value switch
        {
            CellValue.Number number => string.Create(
                CultureInfo.InvariantCulture,
                $"<c r=\"{reference}\"{style}><v>{number.Value}</v></c>"),

            // Inline strings rather than a shared table: the fixture's subject is which cells
            // count, and an `is` element keeps the text beside the cell that carries it. Text with
            // no characters is written as a bare `<t/>`, which is what a cell holding the empty
            // string is and what §4.2(a)'s "non-empty" clause is asserted against.
            CellValue.Text text => Concatenated(text.Value) is { Length: > 0 } characters
                ? $"<c r=\"{reference}\"{style} t=\"inlineStr\"><is><t xml:space=\"preserve\">{Escape(characters)}</t></is></c>"
                : $"<c r=\"{reference}\"{style} t=\"inlineStr\"><is><t/></is></c>",

            // Blank: a `c` element with a style and no value, which is the whole of §4.2(b)'s case.
            _ => $"<c r=\"{reference}\"{style}/>",
        };
    }

    private static string StylesPart(string fixture)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<styleSheet xmlns="{Main}">""");
        Group(xml, "fonts", Fonts.Select(static entry => entry.Xml));
        Group(xml, "fills", Fills.Select(static entry => entry.Xml));
        Group(xml, "borders", Borders.Select(static entry => entry.Xml));
        xml.Append("""<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>""");
        Group(xml, "cellXfs", CellFormats.Select(static entry => entry.Xml));
        xml.Append("""<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>""");

        // CT_Stylesheet's sequence puts `dxfs` after `cellStyles`, which is where a desktop Excel
        // writes it and where an out-of-order group is a package Excel repairs rather than opens.
        if (string.Equals(fixture, UsedRangeCf, StringComparison.Ordinal))
        {
            Group(xml, "dxfs", Dxfs.Select(static entry => entry.Xml));
        }

        xml.Append("</styleSheet>");
        return xml.ToString();
    }

    private static void Group(StringBuilder xml, string element, IEnumerable<string> children)
    {
        string[] all = [.. children];
        xml.Append(CultureInfo.InvariantCulture, $"""<{element} count="{all.Length}">""");
        foreach (string child in all)
        {
            xml.Append(child);
        }

        xml.Append(CultureInfo.InvariantCulture, $"</{element}>");
    }

    /// <summary>
    /// The rectangle a sheet's <c>c</c> elements and merges actually address — <c>dimension/@ref</c>,
    /// which is what Excel writes and is deliberately <b>not</b> §4.2's used range.
    /// </summary>
    private static string AddressedExtent(Sheet sheet)
    {
        int top = int.MaxValue;
        int left = int.MaxValue;
        int bottom = 0;
        int right = 0;

        foreach (Row row in sheet.Rows)
        {
            foreach (Cell cell in row.Cells)
            {
                top = Math.Min(top, cell.Ref.Row1);
                left = Math.Min(left, cell.Ref.Col1);
                bottom = Math.Max(bottom, cell.Ref.Row1);
                right = Math.Max(right, cell.Ref.Col1);
            }
        }

        foreach (CellRange merge in sheet.Merges)
        {
            top = Math.Min(top, merge.From.Row1);
            left = Math.Min(left, merge.From.Col1);
            bottom = Math.Max(bottom, merge.To.Row1);
            right = Math.Max(right, merge.To.Col1);
        }

        return new CellRef(top, left).ToA1() + ":" + new CellRef(bottom, right).ToA1();
    }

    private static string Concatenated(RichText text) =>
        string.Concat(text.Runs.Select(static run => run.Text));

    private static string Escape(string text) => text
        .Replace("&", "&amp;", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal);
}
