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

    /// <summary>
    /// FS-03 §4.1's whole-axis rule (OPEN-48) — a whole-column and a whole-row print area, each met
    /// with FS-01 §3's used range on the axis its reference left unstated and neither trimmed on the
    /// axis it states.
    /// </summary>
    internal const string PrintAreaWholeColumn = "LAY/print-area-whole-column";

    /// <summary>
    /// FS-03 §4.2(e) and §14 — the clause neither sibling can state: a sheet whose trimmed
    /// rectangle is decided entirely by <c>xl/drawings/drawing1.xml</c>, because the only cells
    /// (a)–(d) count sit well inside it.
    /// </summary>
    internal const string DrawingExtent = "LAY/drawing-extent";

    /// <summary>The one sheet of <see cref="DrawingExtent"/>.</summary>
    internal const string DrawingSheetName = "Frames";

    /// <summary>
    /// <see cref="DrawingExtent"/>'s stated column width, in <c>@width</c>'s character units.
    /// </summary>
    /// <remarks>
    /// The same number <c>LAY/col-width-mdw</c> pins: with the Normal face's MDW at 7 px, FS-03
    /// §2.2 takes it to 75 px and then to <b>56.25 pt exactly</b>. Stated on every column the
    /// fixture's anchors reach so that §14's arithmetic is exact rather than a font measurement —
    /// an <c>xdr:ext</c> is an absolute size and the columns it covers depend on their widths.
    /// </remarks>
    internal const double DrawingColumnWidthChars = 10.7109375;

    /// <summary>Every column of <see cref="DrawingExtent"/> is this wide, in points.</summary>
    internal const double DrawingColumnWidthPt = 56.25;

    /// <summary>
    /// <see cref="DrawingExtent"/>'s <c>sheetFormatPr/@defaultRowHeight</c>, in points — a stated
    /// number, so no row of the sheet is a font measurement either (FS-03 §3.1).
    /// </summary>
    internal const double DrawingRowHeightPt = 20.0;

    /// <summary>The one sheet of <see cref="PrintAreaMulti"/>.</summary>
    internal const string PrintAreaSheetName = "Areas";

    /// <summary><see cref="PrintAreaWholeColumn"/>'s first sheet: the column-range arm.</summary>
    internal const string WholeColumnSheetName = "Columns";

    /// <summary><see cref="PrintAreaWholeColumn"/>'s second sheet: the row-range arm.</summary>
    internal const string WholeRowSheetName = "Rows";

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

    /// <summary>
    /// <see cref="PrintAreaWholeColumn"/>'s <c>_xlnm.Print_Area</c> on <see cref="WholeColumnSheetName"/>
    /// — eight whole columns, as the workbook writes it.
    /// </summary>
    /// <remarks>
    /// Eight columns and not three: the sheet's cells occupy <c>B</c> to <c>D</c>, so <c>A</c> and
    /// <c>E</c>–<c>H</c> are inside the area and outside the used range. §4.1 does not trim the axis
    /// the reference states, so all eight print — and an implementation that intersected both axes
    /// would lose five columns here rather than pass unnoticed.
    /// </remarks>
    internal const string WholeColumnAreaText = WholeColumnSheetName + "!$A:$H";

    /// <summary>
    /// <see cref="PrintAreaWholeColumn"/>'s <c>_xlnm.Print_Area</c> on <see cref="WholeRowSheetName"/>
    /// — seven whole rows, the transposed arm.
    /// </summary>
    /// <remarks>
    /// The sheet's cells occupy rows 5 and 6, so rows 3, 4 and 7–9 are inside the area and outside the
    /// used range, and print for the same reason the empty columns above do.
    /// </remarks>
    internal const string WholeRowAreaText = WholeRowSheetName + "!$3:$9";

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

    private const string DrawingType = "application/vnd.openxmlformats-officedocument.drawing+xml";

    private const string SpreadsheetDrawing =
        "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";

    private const string DrawingMl = "http://schemas.openxmlformats.org/drawingml/2006/main";

    /// <summary>The OPC part name of <see cref="DrawingExtent"/>'s one drawing.</summary>
    internal const string DrawingPart = "xl/drawings/drawing1.xml";

    /// <summary>The OPC part name the two <c>xdr:pic</c> frames embed.</summary>
    /// <remarks>
    /// The 1x1 truecolor PNG <c>Rendlio.Ir.Tests.IrFixtures</c> already uses, transcribed rather
    /// than referenced: this assembly does not reference that one, and the bytes are 69 of them.
    /// Both pictures embed the <b>same</b> part, which is the case FS-01 §2.1's media pass is
    /// written for ("a part two drawings embed is still one picture").
    /// </remarks>
    internal const string DrawingImagePart = "xl/media/image1.png";

    /// <summary>
    /// The <c>xdr:spPr</c> every frame of <see cref="DrawingExtent"/> carries.
    /// </summary>
    /// <remarks>
    /// Its <c>a:xfrm</c> is deliberately a <b>placeholder</b> — one 9 525-EMU pixel at the origin —
    /// and deliberately disagrees with the anchor above it. FS-03 §14 resolves an anchor and never
    /// a shape transform, and a fixture whose <c>a:xfrm</c> happened to match its anchor could not
    /// tell a reader that read the right element from one that read the wrong one. Excel recomputes
    /// this element from the anchor on open, which is why a producer's own copy is not authoritative
    /// either.
    /// </remarks>
    private const string PlaceholderShapeProperties =
        """<xdr:spPr><a:xfrm><a:off x="0" y="0"/><a:ext cx="9525" cy="9525"/></a:xfrm>"""
        + """<a:prstGeom prst="rect"><a:avLst/></a:prstGeom></xdr:spPr>""";

    private const string OnePixelPngBase64 =
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR42mNoaGgAAAMEAYF1LgG8AAAAAElFTkSuQmCC";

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
    internal static IReadOnlyList<string> All =>
        [DrawingExtent, PrintAreaMulti, PrintAreaWholeColumn, UsedRangeCf, UsedRangeTrim];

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
    /// §4.1's answer for <see cref="PrintAreaWholeColumn"/>'s column-range sheet: <c>A4:H43</c>.
    /// </summary>
    /// <remarks>
    /// <b>Both corners of the clipped axis move.</b> The sheet's cells span rows 4 to 43, so the rows
    /// <c>$A:$H</c> never named are met at the top as well as at the bottom — an implementation that
    /// cut only the bottom would answer <c>A1:H43</c> and pay a page for three empty rows. The
    /// columns are the reference's own and are not trimmed, which is the other half: the cells stop
    /// at <c>D</c> and the area still runs to <c>H</c>.
    /// </remarks>
    internal static CellRange WholeColumnExpected { get; } =
        new(new CellRef(Row1: 4, Col1: 1), new CellRef(Row1: 43, Col1: 8));

    /// <summary>
    /// §4.1's answer for <see cref="PrintAreaWholeColumn"/>'s row-range sheet: <c>C3:F9</c>.
    /// </summary>
    /// <remarks>
    /// The same rule transposed. The cells span columns C to F, so the columns <c>$3:$9</c> never
    /// named are met on both sides; rows 3 to 9 are the reference's own and stand whether or not a
    /// cell sits on them, which is why rows 3, 4 and 7–9 are empty here.
    /// </remarks>
    internal static CellRange WholeRowExpected { get; } =
        new(new CellRef(Row1: 3, Col1: 3), new CellRef(Row1: 9, Col1: 6));

    /// <summary>
    /// FS-01 §3's used range of <see cref="PrintAreaWholeColumn"/>'s two sheets, in sheet order —
    /// what the clip above is taken against, and deliberately smaller than either area on both axes.
    /// </summary>
    internal static IReadOnlyList<CellRange> WholeAxisUsedRanges { get; } =
    [
        new(new CellRef(Row1: 4, Col1: 2), new CellRef(Row1: 43, Col1: 4)),
        new(new CellRef(Row1: 5, Col1: 3), new CellRef(Row1: 6, Col1: 6)),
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

    /// <summary>
    /// §4.2's answer for <see cref="DrawingExtent"/> with clause (e) left at
    /// <see cref="NoDrawingFacets"/>: <c>C4:D5</c>, the data block and nothing else.
    /// </summary>
    /// <remarks>
    /// The <b>control</b> arm of the fixture's A/B. The sheet states exactly two cells with a
    /// value and no cell-level <c>@s</c> anywhere, no merge and no conditional formatting, so
    /// (a)–(d) can say nothing else whatever order they are asked in.
    /// </remarks>
    internal static CellRange DrawingExtentWithoutFacets { get; } =
        new(new CellRef(Row1: 4, Col1: 3), new CellRef(Row1: 5, Col1: 4));

    /// <summary>
    /// §4.2's answer for <see cref="DrawingExtent"/> with clause (e) answered by
    /// <see cref="DrawingAnchorBounds"/>: <c>A2:M16</c>.
    /// </summary>
    /// <remarks>
    /// All four edges are a frame's, and a different frame owns each side of the sheet: the
    /// one-cell anchor owns row 2, the two-cell anchor owns column M, and the absolute anchor owns
    /// column A and row 16. The data block sits strictly inside, so no edge of this rectangle can
    /// be produced by (a).
    /// </remarks>
    internal static CellRange DrawingExtentExpected { get; } =
        new(new CellRef(Row1: 2, Col1: 1), new CellRef(Row1: 16, Col1: 13));

    /// <summary>The sheet a fixture declares.</summary>
    /// <param name="fixture">One of <see cref="All"/>.</param>
    /// <returns>The sheet, as FS-01 would build it from this fixture's <c>input.xlsx</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not one this generator knows.</exception>
    internal static Sheet Worksheet(string fixture) => Worksheets(fixture).Count == 1
        ? Worksheets(fixture)[0]
        : throw new ArgumentOutOfRangeException(
            nameof(fixture),
            fixture,
            "This LAY fixture declares more than one sheet; ask Worksheets for them.");

    /// <summary>The sheets a fixture declares, in workbook order.</summary>
    /// <param name="fixture">One of <see cref="All"/>.</param>
    /// <returns>The sheets, as FS-01 would build them from this fixture's <c>input.xlsx</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not one this generator knows.</exception>
    internal static IReadOnlyList<Sheet> Worksheets(string fixture) => fixture switch
    {
        DrawingExtent => [DrawingWorksheet()],
        PrintAreaMulti => [PrintAreaWorksheet()],
        PrintAreaWholeColumn => [WholeColumnWorksheet(), WholeRowWorksheet()],
        UsedRangeTrim => [UsedRangeWorksheet()],
        UsedRangeCf => [CfUsedWorksheet()],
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
        DrawingExtent => [],
        PrintAreaWholeColumn =>
        [
            // Each sheet carries its own name, scoped by @localSheetId — which is also what makes
            // the pair one workbook rather than two: §4.1 selects by that attribute, so the row-range
            // sheet cannot be answered by the column-range sheet's name however the clip is written.
            new DefinedName(
                DefinedName.PrintArea,
                LocalSheetId: 0,
                WholeColumnAreaText,
                [
                    new NameArea(
                        WholeColumnSheetName,
                        NameAreaKind.ColumnRange,
                        new CellRange(new CellRef(1, 1), new CellRef(CellRef.MaxRow, 8))),
                ]),
            new DefinedName(
                DefinedName.PrintArea,
                LocalSheetId: 1,
                WholeRowAreaText,
                [
                    new NameArea(
                        WholeRowSheetName,
                        NameAreaKind.RowRange,
                        new CellRange(new CellRef(3, 1), new CellRef(9, CellRef.MaxColumn))),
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
        DrawingExtent or PrintAreaMulti or PrintAreaWholeColumn or UsedRangeTrim => Styles(),
        UsedRangeCf => Table([.. Dxfs.Select(static entry => entry.Record)]),
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown LAY fixture."),
    };

    /// <summary>A fixture's <c>input.xlsx</c>, written from the records above.</summary>
    /// <param name="fixture">One of <see cref="All"/>.</param>
    /// <returns>The container bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not one this generator knows.</exception>
    internal static byte[] Workbook(string fixture)
    {
        IReadOnlyList<Sheet> sheets = Worksheets(fixture);
        bool drawings = sheets[0].Drawings.Count > 0;
        List<ZipEntrySpec> entries =
        [
            ZipEntrySpec.Text("[Content_Types].xml", ContentTypes(sheets.Count, drawings)),
            ZipEntrySpec.Text("_rels/.rels", PackageRels()),
            ZipEntrySpec.Text("xl/workbook.xml", WorkbookPart(sheets, DefinedNames(fixture))),
            ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", WorkbookRels(sheets.Count)),
        ];

        for (int at = 0; at < sheets.Count; at++)
        {
            entries.Add(ZipEntrySpec.Text(
                string.Create(CultureInfo.InvariantCulture, $"xl/worksheets/sheet{at + 1}.xml"),
                WorksheetPart(sheets[at])));
        }

        // The drawing half, written only for the sheet that declares a frame: four parts, in the
        // order a producer writes them — the sheet's own relationships, the drawing, the drawing's
        // relationships, and the bytes the two pictures embed. The part names this generator writes
        // are the first sheet's, because LAY/drawing-extent is the only fixture that carries a
        // drawing and it is single-sheet; a second drawing-bearing sheet would need a name per
        // sheet, and no fixture here states that shape.
        if (drawings)
        {
            entries.Add(ZipEntrySpec.Text("xl/worksheets/_rels/sheet1.xml.rels", WorksheetRels()));
            entries.Add(ZipEntrySpec.Text(DrawingPart, DrawingPartXml(sheets[0])));
            entries.Add(ZipEntrySpec.Text("xl/drawings/_rels/drawing1.xml.rels", DrawingRels()));
            entries.Add(new ZipEntrySpec(DrawingImagePart, Convert.FromBase64String(OnePixelPngBase64)));
        }

        entries.Add(ZipEntrySpec.Text("xl/styles.xml", StylesPart(fixture)));
        return ZipBuilder.BuildStored([.. entries]);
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

    /// <summary>
    /// <see cref="DrawingExtent"/>'s sheet: two stated cells, and four anchored frames that decide
    /// every edge of the printed rectangle between them.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The grid is stated, not measured.</b> Every column is <see cref="DrawingColumnWidthPt"/>
    /// and every row is <see cref="DrawingRowHeightPt"/>, both from the file — a <c>cols</c> span
    /// covering columns 1–40 and a <c>sheetFormatPr/@defaultRowHeight</c>. FS-03 §14 resolves an
    /// <c>xdr:ext</c> and an <c>xdr:pos</c> against those metrics, so a fixture that left them to
    /// the Normal font would be asserting a font measurement wearing an anchor's clothes.
    /// </para>
    /// <para>
    /// <b>Each frame owns an edge, and the fourth owns none on purpose.</b> The one-cell anchor's
    /// rectangle starts on row 2 (the top), the absolute anchor's spans column A and ends on row 16
    /// (the left and the bottom), and the two-cell anchor's reaches column M (the right). The hidden
    /// picture is anchored at <c>Z30:AE40</c>, far outside all three — so a run that counted it
    /// would not fail by a column, it would fail by seventeen.
    /// </para>
    /// </remarks>
    private static Sheet DrawingWorksheet() => new(
        Index: 0,
        SheetId: 1,
        Name: DrawingSheetName,
        Kind: SheetKind.Worksheet,
        Visibility: SheetVisibility.Visible,
        RightToLeft: false,
        Format: new SheetFormat(
            DrawingRowHeightPt,
            CustomHeight: true,
            BaseColumnWidth: null,
            DefaultColumnWidthChars: null,
            ZeroHeight: false),
        Columns: [new ColumnSpan(1, 40, DrawingColumnWidthChars, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0)],

        // (a), and nothing else on the sheet: no cell states an `@s`, there is no merge and there
        // are no CF rules, so clauses (b), (c) and (d) contribute nothing whatever order §4.2 asks
        // them in. C4:D5 is therefore the control arm exactly.
        Rows:
        [
            PlainRow(4, TestSheets.Text("C4", "Alpha")),
            PlainRow(5, Number("D5", 7)),
        ],
        Merges: [],
        Hyperlinks: [],
        ConditionalFormatting: [],
        ConditionalFormattingExtensions: [],
        SparklineGroups: [],
        Print: null,
        Detections: SheetDetections.None,
        Drawings:
        [
            // §14 bullet 2 — twoCellAnchor. from K8, to N12 with both offsets zero, so the
            // rectangle stops where column N and row 12 begin: it covers K8:M11. That last step is
            // the half-open reading FS-03 OPEN-49 records, and the one this frame is here to hold.
            new DrawingFrame(
                DrawingFrameKind.Picture,
                GraphicFrameContent.None,
                new DrawingAnchor(
                    DrawingAnchorKind.TwoCell,
                    new DrawingAnchorCell(Col1: 11, ColOffsetEmu: 0, Row1: 8, RowOffsetEmu: 0),
                    new DrawingAnchorCell(Col1: 14, ColOffsetEmu: 0, Row1: 12, RowOffsetEmu: 0),
                    Position: null,
                    Extent: null),
                "Picture 1",
                Hidden: false,
                ChartPartName: null,
                ImagePartName: DrawingImagePart),

            // §14 bullet 1 — oneCellAnchor. J2 plus an ext of 112.5 pt x 60 pt, which is exactly
            // two columns and three rows of this sheet: J2:K4.
            new DrawingFrame(
                DrawingFrameKind.Shape,
                GraphicFrameContent.None,
                new DrawingAnchor(
                    DrawingAnchorKind.OneCell,
                    new DrawingAnchorCell(Col1: 10, ColOffsetEmu: 0, Row1: 2, RowOffsetEmu: 0),
                    To: null,
                    Position: null,
                    new EmuVector(1_428_750, 762_000)),
                "Rectangle 2",
                Hidden: false,
                ChartPartName: null,
                ImagePartName: null),

            // §14 bullet 3 — absoluteAnchor. (0, 280 pt) is the top-left corner of A15, reached by
            // distance rather than by a cell reference, and an ext of 56.25 pt x 40 pt makes it
            // A15:A16. This is the frame no anchor-to-cell shortcut could place.
            new DrawingFrame(
                DrawingFrameKind.Shape,
                GraphicFrameContent.None,
                new DrawingAnchor(
                    DrawingAnchorKind.Absolute,
                    From: null,
                    To: null,
                    new EmuVector(0, 3_556_000),
                    new EmuVector(714_375, 508_000)),
                "Rectangle 3",
                Hidden: false,
                ChartPartName: null,
                ImagePartName: null),

            // cNvPr/@hidden — FS-03 OPEN-50. Anchored Z30:AE40, so counting it would put the
            // printed rectangle at A2:AD39 instead of A2:M16.
            new DrawingFrame(
                DrawingFrameKind.Picture,
                GraphicFrameContent.None,
                new DrawingAnchor(
                    DrawingAnchorKind.TwoCell,
                    new DrawingAnchorCell(Col1: 26, ColOffsetEmu: 0, Row1: 30, RowOffsetEmu: 0),
                    new DrawingAnchorCell(Col1: 31, ColOffsetEmu: 0, Row1: 40, RowOffsetEmu: 0),
                    Position: null,
                    Extent: null),
                "Picture 4",
                Hidden: true,
                ChartPartName: null,
                ImagePartName: DrawingImagePart),
        ]);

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
        SparklineGroups: [],
        Print: null,
        Detections: SheetDetections.None,
        Drawings: []);

    /// <summary>
    /// <see cref="PrintAreaWholeColumn"/>'s column-range sheet: forty used rows, three used columns,
    /// and an eight-column whole-column print area over both.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Nothing is on row 1, 2 or 3, on purpose.</b> The rows a <c>$A:$H</c> reference never named
    /// run from 1, so a clip that met only the bottom of the used range would answer <c>A1:H43</c>
    /// and this sheet is where the difference shows: three empty rows at the top of the first page.
    /// </para>
    /// <para>
    /// <b>And nothing is in A, or in E through H.</b> Those five columns are the reference's own
    /// words, so §4.1 does not trim them — the area is eight columns wide over three used ones, and
    /// an implementation that intersected the stated axis too would answer <c>B4:D43</c>.
    /// </para>
    /// <para>
    /// <b>Row 43 is the fortieth used row and carries a cell of its own.</b> Without it the used
    /// range would end at whatever the last populated row happened to be, and the fixture would be
    /// asserting a number nothing in the workbook states.
    /// </para>
    /// </remarks>
    private static Sheet WholeColumnWorksheet() => new(
        Index: 0,
        SheetId: 1,
        Name: WholeColumnSheetName,
        Kind: SheetKind.Worksheet,
        Visibility: SheetVisibility.Visible,
        RightToLeft: false,
        Format: SheetFormat.Unspecified,
        Columns: [],
        Rows:
        [
            PlainRow(4, TestSheets.Text("B4", "First used row"), Number("D4", 1)),
            PlainRow(20, TestSheets.Text("C20", "Middle")),
            PlainRow(43, TestSheets.Text("B43", "Last used row"), Number("D43", 2)),
        ],
        Merges: [],
        Hyperlinks: [],
        ConditionalFormatting: [],
        ConditionalFormattingExtensions: [],
        SparklineGroups: [],
        Print: null,
        Detections: SheetDetections.None,
        Drawings: []);

    /// <summary>
    /// <see cref="PrintAreaWholeColumn"/>'s row-range sheet: the same rule transposed, so that a
    /// clip written for one axis alone cannot satisfy the fixture.
    /// </summary>
    /// <remarks>
    /// Cells in columns C to F and in rows 5 and 6 only. The area states rows 3 to 9 and no columns,
    /// so the rows stand as written — rows 3, 4 and 7 to 9 print empty — and the columns are met with
    /// the used range: A and B fall away, and so does everything past F.
    /// </remarks>
    private static Sheet WholeRowWorksheet() => new(
        Index: 1,
        SheetId: 2,
        Name: WholeRowSheetName,
        Kind: SheetKind.Worksheet,
        Visibility: SheetVisibility.Visible,
        RightToLeft: false,
        Format: SheetFormat.Unspecified,
        Columns: [],
        Rows:
        [
            PlainRow(5, TestSheets.Text("C5", "Row band"), Number("F5", 7)),
            PlainRow(6, TestSheets.Text("D6", "Second")),
        ],
        Merges: [],
        Hyperlinks: [],
        ConditionalFormatting: [],
        ConditionalFormattingExtensions: [],
        SparklineGroups: [],
        Print: null,
        Detections: SheetDetections.None,
        Drawings: []);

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
        SparklineGroups: [],
        Print: null,
        Detections: SheetDetections.None,
        Drawings: []);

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
        SparklineGroups: [],
        Print: null,
        Detections: SheetDetections.None,
        Drawings: []);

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

    private static string ContentTypes(int sheets, bool drawings)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<Types xmlns="{ContentTypesNamespace}">""");
        xml.Append(
            """<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>""");
        xml.Append("""<Default Extension="xml" ContentType="application/xml"/>""");

        // A Default for the media part's extension rather than an Override, which is what Excel
        // writes and what FS-01 §2.1's media classification reads first.
        if (drawings)
        {
            xml.Append("""<Default Extension="png" ContentType="image/png"/>""");
        }

        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<Override PartName="/xl/workbook.xml" ContentType="{WorkbookType}"/>""");

        // One per worksheet, in sheet order. A one-sheet package therefore writes exactly the three
        // Override elements it always did, in the order it always did, which is what keeps the three
        // fixtures that predate the second sheet byte-identical.
        for (int at = 1; at <= sheets; at++)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<Override PartName="/xl/worksheets/sheet{at}.xml" ContentType="{WorksheetType}"/>""");
        }

        // The drawing part is written between the worksheets and the styles — where the one fixture
        // that carries a drawing wrote it when this generator knew only a single sheet.
        if (drawings)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<Override PartName="/{DrawingPart}" ContentType="{DrawingType}"/>""");
        }

        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<Override PartName="/xl/styles.xml" ContentType="{StylesType}"/>""");
        xml.Append("</Types>");
        return xml.ToString();
    }

    private static string WorksheetRels() =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="{PackageRelationships}"><Relationship Id="rId1" Type="{Relationships}/drawing" Target="../drawings/drawing1.xml"/></Relationships>""";

    private static string DrawingRels() =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="{PackageRelationships}"><Relationship Id="rId1" Type="{Relationships}/image" Target="../media/image1.png"/></Relationships>""";

    private static string PackageRels() =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="{PackageRelationships}"><Relationship Id="rId1" Type="{Relationships}/officeDocument" Target="xl/workbook.xml"/></Relationships>""";

    /// <summary>
    /// The workbook part's relationships: one per worksheet in sheet order, then the style table.
    /// </summary>
    /// <remarks>
    /// The ids are positional — <c>rId1</c> is the first sheet and the styles relationship is
    /// <c>rId(n+1)</c> — which is what <see cref="WorkbookPart"/>'s <c>@r:id</c> attributes name.
    /// </remarks>
    private static string WorkbookRels(int sheets)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<Relationships xmlns="{PackageRelationships}">""");
        for (int at = 1; at <= sheets; at++)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<Relationship Id="rId{at}" Type="{Relationships}/worksheet" Target="worksheets/sheet{at}.xml"/>""");
        }

        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<Relationship Id="rId{sheets + 1}" Type="{Relationships}/styles" Target="styles.xml"/>""");
        xml.Append("</Relationships>");
        return xml.ToString();
    }

    private static string WorkbookPart(IReadOnlyList<Sheet> sheets, IReadOnlyList<DefinedName> names)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<workbook xmlns="{Main}" xmlns:r="{Relationships}">""");
        xml.Append("<sheets>");
        for (int at = 0; at < sheets.Count; at++)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<sheet name="{Escape(sheets[at].Name)}" sheetId="{at + 1}" r:id="rId{at + 1}"/>""");
        }

        xml.Append("</sheets>");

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
        xml.Append(sheet.Drawings.Count > 0
            ? string.Create(CultureInfo.InvariantCulture, $"<worksheet xmlns=\"{Main}\" xmlns:r=\"{Relationships}\">")
            : string.Create(CultureInfo.InvariantCulture, $"<worksheet xmlns=\"{Main}\">"));

        // CT_Worksheet's sequence, which desktop Excel checks and Rendlio's forward reader does
        // not: dimension, sheetViews, cols, sheetData, mergeCells. CT_SheetViews requires at least
        // one sheetView — an empty element is one of the two accidents that made Excel refuse
        // PARSE/defined-names-print (spec/fixtures/README.md §3).
        xml.Append(CultureInfo.InvariantCulture, $"""<dimension ref="{AddressedExtent(sheet)}"/>""");
        xml.Append("""<sheetViews><sheetView workbookViewId="0"/></sheetViews>""");

        // CT_Worksheet puts sheetFormatPr between sheetViews and cols. Written only for a sheet
        // that states one, so the packages that declare SheetFormat.Unspecified keep their bytes.
        if (sheet.Format.DefaultRowHeightPt is double defaultRowHeight)
        {
            xml.Append(string.Create(
                CultureInfo.InvariantCulture,
                $"<sheetFormatPr defaultRowHeight=\"{defaultRowHeight}\" customHeight=\"1\"/>"));
        }

        if (sheet.Columns.Count > 0)
        {
            xml.Append("<cols>");
            foreach (ColumnSpan span in sheet.Columns)
            {
                xml.Append(span.WidthChars is double width
                    ? string.Create(
                        CultureInfo.InvariantCulture,
                        $"<col min=\"{span.Min}\" max=\"{span.Max}\" width=\"{width}\" customWidth=\"1\"/>")
                    : string.Create(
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

        // CT_Worksheet's sequence puts `drawing` after everything above, which is where Excel
        // writes it and where a forward reader meets it last.
        if (sheet.Drawings.Count > 0)
        {
            xml.Append("""<drawing r:id="rId1"/>""");
        }

        xml.Append("</worksheet>");
        return xml.ToString();
    }

    /// <summary>
    /// <see cref="DrawingExtent"/>'s <c>xl/drawings/drawing1.xml</c>, written from the sheet's own
    /// <see cref="Sheet.Drawings"/> so the package and the declaration cannot come apart.
    /// </summary>
    /// <remarks>
    /// The <c>xdr:col</c> and <c>xdr:row</c> written are <b>0-based</b>, which is what the schema
    /// says and what the model's 1-based numerals are one more than — the conversion the reader
    /// undoes, spelled once here and once there, in opposite directions.
    /// </remarks>
    private static string DrawingPartXml(Sheet sheet)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(string.Create(
            CultureInfo.InvariantCulture,
            $"<xdr:wsDr xmlns:xdr=\"{SpreadsheetDrawing}\" xmlns:a=\"{DrawingMl}\" xmlns:r=\"{Relationships}\">"));

        int id = 2;
        foreach (DrawingFrame frame in sheet.Drawings)
        {
            string element = frame.Anchor.Kind switch
            {
                DrawingAnchorKind.OneCell => "oneCellAnchor",
                DrawingAnchorKind.TwoCell => "twoCellAnchor",
                DrawingAnchorKind.Absolute => "absoluteAnchor",
                _ => throw new NotSupportedException($"No markup for a {frame.Anchor.Kind} anchor."),
            };

            xml.Append(CultureInfo.InvariantCulture, $"<xdr:{element}>");

            if (frame.Anchor.From is { } from)
            {
                Corner(xml, "from", from);
            }

            if (frame.Anchor.To is { } to)
            {
                Corner(xml, "to", to);
            }

            if (frame.Anchor.Position is { } position)
            {
                xml.Append(string.Create(
                    CultureInfo.InvariantCulture,
                    $"<xdr:pos x=\"{position.XEmu}\" y=\"{position.YEmu}\"/>"));
            }

            if (frame.Anchor.Extent is { } extent)
            {
                xml.Append(string.Create(
                    CultureInfo.InvariantCulture,
                    $"<xdr:ext cx=\"{extent.XEmu}\" cy=\"{extent.YEmu}\"/>"));
            }

            xml.Append(frame.Kind switch
            {
                DrawingFrameKind.Picture => Picture(id, frame),
                DrawingFrameKind.Shape => Shape(id, frame),
                _ => throw new NotSupportedException($"No markup for a {frame.Kind} frame."),
            });

            xml.Append("<xdr:clientData/>");
            xml.Append(CultureInfo.InvariantCulture, $"</xdr:{element}>");
            id++;
        }

        xml.Append("</xdr:wsDr>");
        return xml.ToString();
    }

    private static void Corner(StringBuilder xml, string element, DrawingAnchorCell cell) => xml.Append(string.Create(
        CultureInfo.InvariantCulture,
        $"<xdr:{element}><xdr:col>{cell.Col1 - 1}</xdr:col><xdr:colOff>{cell.ColOffsetEmu}</xdr:colOff>"
        + $"<xdr:row>{cell.Row1 - 1}</xdr:row><xdr:rowOff>{cell.RowOffsetEmu}</xdr:rowOff></xdr:{element}>"));

    private static string Picture(int id, DrawingFrame frame) => string.Concat(
        string.Create(
            CultureInfo.InvariantCulture,
            $"<xdr:pic><xdr:nvPicPr><xdr:cNvPr id=\"{id}\" name=\"{Escape(frame.Name ?? string.Empty)}\"{Hidden(frame)}/>"),
        """<xdr:cNvPicPr><a:picLocks noChangeAspect="1"/></xdr:cNvPicPr></xdr:nvPicPr>""",
        """<xdr:blipFill><a:blip r:embed="rId1"/><a:stretch><a:fillRect/></a:stretch></xdr:blipFill>""",
        PlaceholderShapeProperties,
        "</xdr:pic>");

    private static string Shape(int id, DrawingFrame frame) => string.Concat(
        string.Create(
            CultureInfo.InvariantCulture,
            $"<xdr:sp macro=\"\" textlink=\"\"><xdr:nvSpPr><xdr:cNvPr id=\"{id}\" name=\"{Escape(frame.Name ?? string.Empty)}\"{Hidden(frame)}/>"),
        "<xdr:cNvSpPr/></xdr:nvSpPr>",
        PlaceholderShapeProperties,
        """<xdr:txBody><a:bodyPr/><a:lstStyle/><a:p><a:endParaRPr lang="en-US"/></a:p></xdr:txBody></xdr:sp>""");

    private static string Hidden(DrawingFrame frame) => frame.Hidden ? " hidden=\"1\"" : string.Empty;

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
