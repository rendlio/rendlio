using System.Globalization;
using System.Text;
using Rendlio.Harness;
using Rendlio.Ir;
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
    /// FS-03 §4.3 — a chartsheet as a page of its own: a data worksheet and a chartsheet whose
    /// drawing holds one <c>xdr:absoluteAnchor</c> chart frame, printed at the size its anchor
    /// states, at the printable body's corner plus <c>xdr:pos</c>, on the chartsheet's own
    /// landscape page with its own margins and header and footer (RE-1941).
    /// </summary>
    internal const string ChartsheetPage = "LAY/chartsheet-page";

    /// <summary><see cref="ChartsheetPage"/>'s first sheet: the worksheet the chart's cache quotes.</summary>
    internal const string ChartsheetDataSheetName = "Data";

    /// <summary><see cref="ChartsheetPage"/>'s second sheet: the chartsheet.</summary>
    internal const string ChartsheetSheetName = "Chart";

    /// <summary>
    /// The page rectangle <see cref="ChartsheetPage"/>'s chart frame lands on, hand-computed in its
    /// <c>README.md</c>: Letter landscape (792 × 612 pt) with stated margins of 0.5 in left and right
    /// and 0.75 in top and bottom, so the body's corner is (36, 54); plus the frame's
    /// <c>xdr:pos</c> of (36, 18) pt; at its <c>xdr:ext</c> of 576 × 432 pt, unscaled.
    /// </summary>
    internal static IrRect ChartsheetFrameOnPage { get; } = new(72.0, 72.0, 576.0, 432.0);

    /// <summary>
    /// <see cref="ChartsheetPage"/>'s printable body — §5.4's rect, and the clip the chart frame is
    /// painted inside: (36, 54) to (756, 558).
    /// </summary>
    internal static IrRect ChartsheetBody { get; } = new(36.0, 54.0, 720.0, 504.0);

    /// <summary>
    /// FS-03 §4.1 — <c>_xlnm.Print_Area</c> as a union of two rectangles, each paginated separately
    /// in the order listed, and neither of them trimmed to the content it happens to contain.
    /// </summary>
    internal const string PrintAreaMulti = "LAY/print-area-multi";

    /// <summary>
    /// FS-03 §4.2 — the significance predicate (a)–(c) and its normative row/column carve-out, read
    /// off a sheet whose range begins before its first cell and ends before its last one.
    /// </summary>
    internal const string UsedRangeTrim = "LAY/used-range-trim";

    /// <summary>
    /// FS-03 §4.2 on a sheet whose only content past the data block is a cell conditional formatting
    /// paints and nothing else does: the printed block does not reach it.
    /// </summary>
    internal const string UsedRangeCf = "LAY/used-range-cf";

    /// <summary>
    /// FS-03 §4.1's whole-axis rule — a whole-column and a whole-row print area, each ending with its
    /// content on the axis its reference left unstated and neither trimmed on the axis it states.
    /// </summary>
    internal const string PrintAreaWholeColumn = "LAY/print-area-whole-column";

    /// <summary>
    /// FS-03 §4.2's zero-extent rule — <c>PUB-0076</c>'s own shape, reduced to one sheet: four cells
    /// whose every row states <c>@hidden</c>, so the trimming produces a rectangle with no row of any
    /// extent and the sheet prints nothing. Measured at the FS-13 §2 rig (RE-1455).
    /// </summary>
    internal const string HiddenRowExtent = "LAY/hidden-row-extent";

    /// <summary>The one sheet of <see cref="HiddenRowExtent"/>.</summary>
    internal const string HiddenRowSheetName = "Hidden";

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
    internal const double DrawingColumnWidthPt = OnPaper.TenCharsPt;

    /// <summary>
    /// <see cref="DrawingExtent"/>'s <c>sheetFormatPr/@defaultRowHeight</c>, in points — a stated
    /// number, so no row of the sheet is a font measurement either (FS-03 §3.1).
    /// </summary>
    internal const double DrawingRowHeightPt = 20.0;

    /// <summary>
    /// FS-03 §14's <b>fourth</b> bullet and §12's layer 7 — the clause <see cref="DrawingExtent"/>
    /// stops short of: a frame mapped through pagination (§6) onto the pages that hold it.
    /// </summary>
    /// <remarks>
    /// Its grid is <see cref="DrawingExtent"/>'s, stated in the file for the same reason — 60.36 pt
    /// columns and 19.92 pt rows, so every page rectangle below is arithmetic a reader can check
    /// rather than a font measurement.
    /// </remarks>
    internal const string DrawingFramePages = "LAY/drawing-frame-pages";

    /// <summary><see cref="DrawingFramePages"/>' first sheet: the page-break arm, at 100 %.</summary>
    internal const string StraddleSheetName = "Straddle";

    /// <summary><see cref="DrawingFramePages"/>' second sheet: the fit-to-page arm.</summary>
    internal const string ScaledSheetName = "Scaled";

    /// <summary>
    /// <see cref="ScaledSheetName"/>'s <c>_xlnm.Print_Area</c> text, exactly as the workbook writes
    /// it.
    /// </summary>
    /// <remarks>
    /// A column is 503 printer pixels, 236 at 47 % and 241 at 48, and eighteen of them are 4,248 and 4,338 of
    /// the 4,251 that FS-03 §5.3's search may fill on this page: <b>47</b>. So the sheet's scale is a consequence of its own
    /// numbers and not an <c>@scale</c> this fixture asked for, which is what makes it evidence
    /// that §5.3's search reached layer 7.
    /// </remarks>
    internal const string ScaledPrintAreaText = "Scaled!$A$1:$R$5";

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
    /// The <c>dxfs</c> record that claims FS-04 §6's <b>fill</b> facet.
    /// </summary>
    internal const int CfFillDxf = 0;

    /// <summary>
    /// The <c>dxfs</c> record that claims a font facet alone.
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

    /// <summary>A chartsheet part's content type — what Excel's own save declares for one.</summary>
    private const string ChartsheetType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.chartsheet+xml";

    private const string ChartType =
        "application/vnd.openxmlformats-officedocument.drawingml.chart+xml";

    private const string ChartMl = "http://schemas.openxmlformats.org/drawingml/2006/chart";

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
    /// <c>@dxfId</c> reaches.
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
                new DxfFill(PatternType.Solid, Foreground: null, Rgba.FromRgb(0xC6, 0xEF, 0xCE)),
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
    [
        ChartsheetPage,
        DrawingExtent,
        DrawingFramePages,
        HiddenRowExtent,
        PrintAreaMulti,
        PrintAreaWholeColumn,
        UsedRangeCf,
        UsedRangeTrim,
    ];

    /// <summary>
    /// The page rectangles <see cref="DrawingFramePages"/> asserts, in points, hand-computed from
    /// the grid the file states — the same numbers its <c>README.md</c> derives.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Both sheets lay their block out at the body's top-left corner (50.4, 54): neither states
    /// <c>printOptions</c>, so §6.5's centering does not apply.
    /// </para>
    /// <para>
    /// <b>Straddle.</b> The two-cell frame is <c>C30</c> → <c>E38</c> with every offset zero, so
    /// its sheet rectangle is <c>(120.72, 577.68, 120.72, 159.36)</c>: x from column C's left edge
    /// (2 × 60.36), y from row 30's top (29 × 19.92), two columns wide and eight rows tall. Row band 1
    /// is rows 1–34 (677.28 pt fits the 683.16 pt page; 35 rows would be 697.2) and band 2 is rows
    /// 35–37, so the frame is cut at sheet y = 677.28 — 99.6 pt of it on page 1 and the remaining
    /// 59.76 pt at the top of page 2. The absolute frame is <c>(0, 40, 56.25, 40)</c>, as the file
    /// states it, wholly inside page 1's band and outside page 2's.
    /// </para>
    /// <para>
    /// <b>Scaled.</b> §5.3's fit search lands on <b>47</b> (<see cref="ScaledPrintAreaText"/>), so
    /// the one-cell frame's sheet rectangle <c>(60.36, 19.92, 168.75, 80)</c> paints at that size,
    /// offset from the page origin by the column and the row before it as they are at that scale: 236 and 78
    /// printer pixels.
    /// </para>
    /// </remarks>
    internal static class FramePageRects
    {
        /// <summary>The straddling frame on page 1 — its first five rows, ending at the break.</summary>
        internal static IrRect StraddleFirstPage { get; } = new(171.12, 631.68, 120.72, 99.6);

        /// <summary>
        /// The same frame as its painter lays it out on page 1: FS-19 §10.1's "at full size", which
        /// the page's own block then cuts to <see cref="StraddleFirstPage"/>.
        /// </summary>
        internal static IrRect StraddleFirstPageWhole { get; } = new(171.12, 631.68, 120.72, 159.36);

        /// <summary>Its twin on page 2, whose block cuts it to <see cref="StraddleSecondPage"/>.</summary>
        internal static IrRect StraddleSecondPageWhole { get; } = new(171.12, -45.6, 120.72, 159.36);

        /// <summary>The straddling frame on page 2 — its remaining three rows, at the body's top edge.</summary>
        internal static IrRect StraddleSecondPage { get; } = new(171.12, 54.0, 120.72, 59.76);

        /// <summary>The absolute-anchored frame, whole, on page 1 and on no other page.</summary>
        internal static IrRect AbsoluteFirstPage { get; } = new(50.4, 94.0, 56.25, 40.0);

        /// <summary>The one-cell frame on the fit-to-page sheet, at §5.3's <c>s = 47</c>, as Excel prints it.</summary>
        internal static IrRect ScaledPage { get; } = new(78.72, 63.36, 79.3125, 37.6);
    }

    /// <summary>
    /// §4.2's answer for <see cref="UsedRangeTrim"/>: <c>A1:J10</c>, as Excel prints it.
    /// </summary>
    /// <remarks>
    /// The range begins at <c>A1</c>, before the sheet's first cell. Its other two edges are somebody's:
    /// column J is the diagonal-only <c>J8</c>'s and row 10 is the merge's. The insignificant cell of
    /// column K sits past them, so a predicate that counted it would move an edge; those of rows
    /// 2 and 3 are asked one by one in <see cref="UsedRangeTrimFixtureTests"/>.
    /// </remarks>
    internal static CellRange UsedRangeTrimExpected { get; } =
        new(new CellRef(Row1: 1, Col1: 1), new CellRef(Row1: 10, Col1: 10));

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
    /// §4.1's answer for <see cref="PrintAreaWholeColumn"/>'s column-range sheet: <c>A1:H43</c>.
    /// </summary>
    /// <remarks>
    /// The rows <c>$A:$H</c> never named run from 1 to the last value in those columns, in row 43. The
    /// columns are the reference's own and are not trimmed: the cells stop at <c>D</c> and the area still
    /// runs to <c>H</c>.
    /// </remarks>
    internal static CellRange WholeColumnExpected { get; } =
        new(new CellRef(Row1: 1, Col1: 1), new CellRef(Row1: 43, Col1: 8));

    /// <summary>
    /// §4.1's answer for <see cref="PrintAreaWholeColumn"/>'s row-range sheet: <c>A3:F9</c>.
    /// </summary>
    /// <remarks>
    /// The same rule transposed: the columns run from A to the last value in rows 3 to 9, in column F. The
    /// rows are the reference's own and stand whether or not a cell sits on them.
    /// </remarks>
    internal static CellRange WholeRowExpected { get; } =
        new(new CellRef(Row1: 3, Col1: 1), new CellRef(Row1: 9, Col1: 6));

    /// <summary>
    /// FS-01 §3's used range of <see cref="PrintAreaWholeColumn"/>'s two sheets, in sheet order —
    /// smaller than either area on both axes, so neither answer above can be it.
    /// </summary>
    internal static IReadOnlyList<CellRange> WholeAxisUsedRanges { get; } =
    [
        new(new CellRef(Row1: 4, Col1: 2), new CellRef(Row1: 43, Col1: 4)),
        new(new CellRef(Row1: 5, Col1: 3), new CellRef(Row1: 6, Col1: 6)),
    ];

    /// <summary>§4.2's answer for <see cref="UsedRangeCf"/>: <c>A1:C3</c>, up to the last cell of the data.</summary>
    /// <remarks>
    /// <c>E6</c> is filled by a rule and <c>G8</c> is made bold by one, and neither cell is anything else.
    /// Excel ends the printed block before both (measured on the same shape, build 16.0.20625).
    /// </remarks>
    internal static CellRange UsedRangeCfExpected { get; } =
        new(new CellRef(Row1: 1, Col1: 1), new CellRef(Row1: 3, Col1: 3));

    /// <summary>
    /// §4.2's answer for <see cref="DrawingExtent"/> with clause (e) left at
    /// <see cref="NoDrawingFacets"/>: <c>A1:D5</c>, up to the end of the data block.
    /// </summary>
    /// <remarks>
    /// The <b>control</b> arm of the fixture's A/B. The sheet states exactly two cells with a
    /// value and no cell-level <c>@s</c> anywhere, no merge and no conditional formatting, so
    /// (a)–(d) can say nothing else whatever order they are asked in.
    /// </remarks>
    internal static CellRange DrawingExtentWithoutFacets { get; } =
        new(new CellRef(Row1: 1, Col1: 1), new CellRef(Row1: 5, Col1: 4));

    /// <summary>
    /// §4.2's answer for <see cref="DrawingExtent"/> with clause (e) answered by
    /// <see cref="DrawingAnchorBounds"/>: <c>A1:N17</c>.
    /// </summary>
    /// <remarks>
    /// Both far edges are a frame's, and two different ones: the two-cell anchor owns column N, and the
    /// absolute anchor owns row 17, into which it reaches by a point. The data block sits strictly inside, so neither edge can
    /// be produced by (a).
    /// </remarks>
    internal static CellRange DrawingExtentExpected { get; } =
        new(new CellRef(Row1: 1, Col1: 1), new CellRef(Row1: 17, Col1: 14));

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
        ChartsheetPage => [ChartsheetDataWorksheet(), ChartsheetChartsheet()],
        DrawingExtent => [DrawingWorksheet()],
        DrawingFramePages => [StraddleWorksheet(), ScaledWorksheet()],
        HiddenRowExtent => [HiddenRowWorksheet()],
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

        // None, and that is the fixture: §4.1's stated area is not trimmed and prints its page
        // however little of it is displayed (measured, same batch), so a print area here would
        // answer a different section.
        HiddenRowExtent => [],

        // Only the second sheet states one. The first is paginated over §4.2's trimmed used range,
        // where clause (e) — its own frames — decides the rectangle; the second states §4.1's
        // eighteen columns outright, which is what fixes §5.3's answer at 50 and what lets its
        // second frame be anchored somewhere no page reaches.
        DrawingFramePages =>
        [
            new DefinedName(
                DefinedName.PrintArea,
                LocalSheetId: 1,
                ScaledPrintAreaText,
                [
                    new NameArea(
                        ScaledSheetName,
                        NameAreaKind.Rectangle,
                        new CellRange(new CellRef(1, 1), new CellRef(5, 18))),
                ]),
        ],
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
        ChartsheetPage => [],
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
        ChartsheetPage or DrawingExtent or DrawingFramePages or HiddenRowExtent or PrintAreaMulti
            or PrintAreaWholeColumn or UsedRangeTrim => Styles(),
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
        IReadOnlyList<(string Part, string Sheet)> charts = ChartParts(sheets);
        bool media = sheets.Any(static sheet => sheet.Drawings.Any(static frame => frame.ImagePartName is not null));
        List<ZipEntrySpec> entries =
        [
            ZipEntrySpec.Text("[Content_Types].xml", ContentTypes(sheets, media, [.. charts.Select(static chart => chart.Part)])),
            ZipEntrySpec.Text("_rels/.rels", PackageRels()),
            ZipEntrySpec.Text("xl/workbook.xml", WorkbookPart(sheets, DefinedNames(fixture))),
            ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", WorkbookRels(sheets)),
        ];

        // A worksheet part or a chartsheet part per sheet, by its kind (RE-1941's chartsheet arm).
        for (int at = 0; at < sheets.Count; at++)
        {
            entries.Add(ZipEntrySpec.Text(
                SheetPartOf(sheets[at], at + 1),
                sheets[at].Kind == SheetKind.Chartsheet ? ChartsheetPart(sheets[at]) : WorksheetPart(sheets[at])));
        }

        // The drawing half, three parts per sheet that declares a frame and in the order a producer
        // writes them: the sheet's own relationships, the drawing, and the drawing's relationships.
        // The drawing part is named for its SHEET (drawing1 for sheet1, drawing2 for sheet2), which
        // is the convention Excel writes and which a one-sheet package spells exactly as this
        // generator always did.
        for (int at = 0; at < sheets.Count; at++)
        {
            if (sheets[at].Drawings.Count == 0)
            {
                continue;
            }

            entries.Add(ZipEntrySpec.Text(SheetRelsOf(sheets[at], at + 1), WorksheetRels(at + 1)));
            entries.Add(ZipEntrySpec.Text(DrawingPartOf(at + 1), DrawingPartXml(sheets[at])));
            entries.Add(ZipEntrySpec.Text(
                string.Create(CultureInfo.InvariantCulture, $"xl/drawings/_rels/drawing{at + 1}.xml.rels"),
                DrawingRels(sheets[at])));
        }

        // The bytes every xdr:pic of this generator embeds, once — a part two drawings embed is
        // still one picture (FS-01 §2.1).
        if (media)
        {
            entries.Add(new ZipEntrySpec(DrawingImagePart, Convert.FromBase64String(OnePixelPngBase64)));
        }

        // One chart part per chart frame, in the order the drawings reference them. Each holds the
        // same clustered-bar plot over its own sheet's numbers: what this fixture is about is where a
        // frame lands on a page, and a chart that differed per frame would be five parts saying one thing.
        foreach ((string part, string sheet) in charts)
        {
            entries.Add(ZipEntrySpec.Text(part, fixture == ChartsheetPage ? ChartsheetChartXml() : ChartPartXml(sheet)));
        }

        entries.Add(ZipEntrySpec.Text("xl/styles.xml", StylesPart(fixture)));
        return ZipBuilder.BuildStored([.. entries]);
    }

    /// <summary>The OPC part name of one sheet's drawing, 1-based by sheet position.</summary>
    private static string DrawingPartOf(int sheet) =>
        string.Create(CultureInfo.InvariantCulture, $"xl/drawings/drawing{sheet}.xml");

    /// <summary>
    /// The OPC part name of one sheet, 1-based by sheet position: under <c>xl/worksheets/</c> for a
    /// worksheet, which is every name this generator wrote before RE-1941, and under
    /// <c>xl/chartsheets/</c> for a chartsheet. The name is a convention and nothing reads it (FS-01 §2
    /// classifies by relationship type); the directory is what a person opening the package expects.
    /// </summary>
    private static string SheetPartOf(Sheet sheet, int position) => sheet.Kind == SheetKind.Chartsheet
        ? string.Create(CultureInfo.InvariantCulture, $"xl/chartsheets/sheet{position}.xml")
        : string.Create(CultureInfo.InvariantCulture, $"xl/worksheets/sheet{position}.xml");

    /// <summary>The relationships part of <see cref="SheetPartOf"/>'s part.</summary>
    private static string SheetRelsOf(Sheet sheet, int position) => sheet.Kind == SheetKind.Chartsheet
        ? string.Create(CultureInfo.InvariantCulture, $"xl/chartsheets/_rels/sheet{position}.xml.rels")
        : string.Create(CultureInfo.InvariantCulture, $"xl/worksheets/_rels/sheet{position}.xml.rels");

    /// <summary>
    /// Every chart part the workbook's frames name, with the sheet it is anchored on, in sheet then
    /// document order.
    /// </summary>
    private static IReadOnlyList<(string Part, string Sheet)> ChartParts(IReadOnlyList<Sheet> sheets) =>
        [.. from sheet in sheets
            from frame in sheet.Drawings
            where frame.ChartPartName is not null
            select (frame.ChartPartName, sheet.Name)];

    /// <summary>Whether a sheet's drawing embeds the media part, and therefore declares it first.</summary>
    private static bool HasPicture(Sheet sheet) =>
        sheet.Drawings.Any(static frame => frame.ImagePartName is not null);

    /// <summary>
    /// The relationship id a drawing part gives the chart behind the frame at
    /// <paramref name="index"/>.
    /// </summary>
    /// <remarks>
    /// Offset by the one image relationship where the drawing declares one, so the two schemes
    /// cannot collide on a sheet that mixes a picture with a chart — no fixture here states that
    /// shape, and an id that silently doubled up would be a package defect nothing in this
    /// assembly could see.
    /// </remarks>
    private static string ChartRelationshipId(Sheet sheet, int index) =>
        string.Create(CultureInfo.InvariantCulture, $"rId{index + (HasPicture(sheet) ? 2 : 1)}");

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
        // them in. A1:D5 is therefore the control arm exactly.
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
            // rectangle stops where column N and row 12 begin, and counts for both: K8:N12. That last step
            // is Excel's (FS-03 §4.2), and the one this frame is here to hold.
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
                ImagePartName: DrawingImagePart,
                PictureSource.Embedded,
                Content: null,
                PrintsWithSheet: true),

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
                ImagePartName: null,
                PictureSource.None,
                Content: null,
                PrintsWithSheet: true),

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
                ImagePartName: null,
                PictureSource.None,
                Content: null,
                PrintsWithSheet: true),

            // cNvPr/@hidden — FS-03 OPEN-50. Anchored Z30:AE40, so counting it would put the
            // printed rectangle at A1:AD39 instead of A1:M17.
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
                ImagePartName: DrawingImagePart,
                PictureSource.Embedded,
                Content: null,
                PrintsWithSheet: true),
        ]);

    /// <summary>
    /// <see cref="DrawingFramePages"/>' first sheet: a chart frame cut in two by a horizontal page
    /// break, a second that page 1 holds whole and page 2 does not hold at all, and a hidden third.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>No print area, so §4.2(e) decides the rectangle</b> — and the two visible frames are most
    /// of it. Cell <c>A1</c> alone would trim to <c>A1:A1</c>; the frames take it to
    /// <c>A1:D37</c>, which is 225 pt of columns (one strip, the body holds 511.2) and 740 pt of
    /// rows (two bands, because 35 rows would be 700 pt against a 684 pt body). So the break the
    /// straddling frame is cut at is one §6.3 put there and not one the file asked for.
    /// </para>
    /// <para>
    /// <b>The hidden frame is anchored twenty-two columns and twenty-three rows away</b>, at
    /// <c>Z60:AE70</c> — <c>Z</c> against <c>D</c>, row 60 against row 37: if OPEN-50's reading
    /// inverted it would not move an edge by one, §4.2(e) would take the range out to
    /// <c>A1:AD69</c> and §6.3 over that is four column strips and three row bands against today's
    /// one and two, and the page count would say so before any rectangle was compared.
    /// </para>
    /// </remarks>
    private static Sheet StraddleWorksheet() => new(
        Index: 0,
        SheetId: 1,
        Name: StraddleSheetName,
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

        // One short label and the three numbers the chart parts' cached series quote, so that
        // every `c:f` in this package names a range that is really there. Short on purpose: a
        // longer string in a row with no `@ht` could trigger §3.2, whose step 4 padding is
        // provisional under OPEN-3, and this fixture's golden has no business encoding that. None
        // of the four moves an edge of §4.2's rectangle — the frames put it at A1:D37.
        Rows:
        [
            PlainRow(1, TestSheets.Text("A1", "Pages"), Number("B1", 12)),
            PlainRow(2, Number("B2", 9)),
            PlainRow(3, Number("B3", 15)),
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
            // The straddling frame. C30 → E38, offsets zero: (112.5, 580) to (225, 740) in sheet
            // points, so it opens 100 pt above the break at sheet y 680 and closes 60 pt below it.
            ChartFrame(
                new DrawingAnchor(
                    DrawingAnchorKind.TwoCell,
                    new DrawingAnchorCell(Col1: 3, ColOffsetEmu: 0, Row1: 30, RowOffsetEmu: 0),
                    new DrawingAnchorCell(Col1: 5, ColOffsetEmu: 0, Row1: 38, RowOffsetEmu: 0),
                    Position: null,
                    Extent: null),
                "Chart Straddle",
                "xl/charts/chart1.xml",
                hidden: false),

            // §14 bullet 3 — absoluteAnchor. (0, 40 pt) is A3's top-left corner reached by
            // distance, and an ext of 56.25 pt × 40 pt covers A3:A4. Page 1 holds it whole and
            // page 2 holds none of it, which is the other half of "clipped to its own part".
            ChartFrame(
                new DrawingAnchor(
                    DrawingAnchorKind.Absolute,
                    From: null,
                    To: null,
                    new EmuVector(0, 508_000),
                    new EmuVector(714_375, 508_000)),
                "Chart Absolute",
                "xl/charts/chart2.xml",
                hidden: false),

            // cNvPr/@hidden — FS-03 OPEN-50, on a kind the painter DOES claim, so what is asserted
            // is the hidden test and not the switch's default arm.
            ChartFrame(
                new DrawingAnchor(
                    DrawingAnchorKind.TwoCell,
                    new DrawingAnchorCell(Col1: 26, ColOffsetEmu: 0, Row1: 60, RowOffsetEmu: 0),
                    new DrawingAnchorCell(Col1: 31, ColOffsetEmu: 0, Row1: 70, RowOffsetEmu: 0),
                    Position: null,
                    Extent: null),
                "Chart Hidden",
                "xl/charts/chart3.xml",
                hidden: true),
        ]);

    /// <summary>
    /// <see cref="DrawingFramePages"/>' second sheet: §5.3's fit search at <c>s = 47</c>, and a
    /// frame no page holds.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>fitToWidth="1"</c> with <c>fitToHeight="0"</c> — the height axis unconstrained, so
    /// <c>sY</c> is 100 and <c>s</c> is the width axis's answer alone. Eighteen 56.25 pt columns
    /// against a 510.36 pt page make that answer <b>46</b> (<see cref="ScaledPrintAreaText"/>), and
    /// every coordinate of the one frame is halved by §5.3's closing paragraph.
    /// </para>
    /// <para>
    /// <b>The second frame is the one no page holds.</b> <c>Z40:AB44</c> is outside the stated
    /// print area, and §4.2 does not run for a sheet that states one — so nothing widens the range
    /// to reach it and it is planned once and painted never. That is the case FS-00 §3 R2 is about:
    /// the report a chart earns does not depend on whether pagination happened to keep it.
    /// </para>
    /// </remarks>
    private static Sheet ScaledWorksheet() => new(
        Index: 1,
        SheetId: 2,
        Name: ScaledSheetName,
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
        Rows:
        [
            PlainRow(1, TestSheets.Text("A1", "Fit"), Number("B1", 12)),
            PlainRow(2, Number("B2", 9)),
            PlainRow(3, Number("B3", 15)),
        ],
        Merges: [],
        Hyperlinks: [],
        ConditionalFormatting: [],
        ConditionalFormattingExtensions: [],
        SparklineGroups: [],
        Print: new PrintSettings(
            FitToPage: true,
            new PageSetup(
                PaperSize: null,
                PaperWidth: null,
                PaperHeight: null,
                Orientation: null,
                Scale: null,
                FitToWidth: 1,
                FitToHeight: 0,
                FirstPageNumber: null,
                UseFirstPageNumber: null,
                PageOrder: null,
                Errors: null,
                BlackAndWhite: null,
                Draft: null,
                CellComments: null),
            PrintOptions: null,
            PageMargins: null,
            HeaderFooter: null,
            RowBreaks: [],
            ColumnBreaks: []),
        Detections: SheetDetections.None,
        Drawings:
        [
            // §14 bullet 1 — oneCellAnchor. B2 plus an ext of 168.75 pt × 80 pt, which is exactly
            // three columns and four rows of this sheet: B2:D5, wholly inside the print area.
            ChartFrame(
                new DrawingAnchor(
                    DrawingAnchorKind.OneCell,
                    new DrawingAnchorCell(Col1: 2, ColOffsetEmu: 0, Row1: 2, RowOffsetEmu: 0),
                    To: null,
                    Position: null,
                    new EmuVector(2_143_125, 1_016_000)),
                "Chart Scaled",
                "xl/charts/chart4.xml",
                hidden: false),

            ChartFrame(
                new DrawingAnchor(
                    DrawingAnchorKind.TwoCell,
                    new DrawingAnchorCell(Col1: 26, ColOffsetEmu: 0, Row1: 40, RowOffsetEmu: 0),
                    new DrawingAnchorCell(Col1: 28, ColOffsetEmu: 0, Row1: 44, RowOffsetEmu: 0),
                    Position: null,
                    Extent: null),
                "Chart Offpage",
                "xl/charts/chart5.xml",
                hidden: false),
        ]);

    /// <summary>One <c>xdr:graphicFrame</c> holding a chart, as FS-01's drawing reader builds it.</summary>
    private static DrawingFrame ChartFrame(DrawingAnchor anchor, string name, string chartPart, bool hidden) => new(
        DrawingFrameKind.GraphicFrame,
        GraphicFrameContent.Chart,
        anchor,
        name,
        hidden,
        ChartPartName: chartPart,
        ImagePartName: null,
        PictureSource.None,
        Content: null,
        PrintsWithSheet: true);

    /// <summary>
    /// <see cref="ChartsheetPage"/>'s first sheet: the four rows the chart's cache quotes, so the
    /// package is one a person can open and check against the chart.
    /// </summary>
    /// <remarks>
    /// It prints its own page before the chartsheet's — §4.2's used range <c>A1:B4</c> on Letter
    /// portrait with the Normal preset, the sheet stating no print markup — which is what puts the
    /// chartsheet's page second and makes §11.2's <c>&amp;P</c> and <c>&amp;N</c> on it 2 and 2.
    /// </remarks>
    private static Sheet ChartsheetDataWorksheet() => new(
        Index: 0,
        SheetId: 1,
        Name: ChartsheetDataSheetName,
        Kind: SheetKind.Worksheet,
        Visibility: SheetVisibility.Visible,
        RightToLeft: false,
        Format: SheetFormat.Unspecified,
        Columns: [],
        Rows:
        [
            PlainRow(1, TestSheets.Text("A1", "Region"), TestSheets.Text("B1", "Revenue")),
            PlainRow(2, TestSheets.Text("A2", "North"), Number("B2", 1200)),
            PlainRow(3, TestSheets.Text("A3", "South"), Number("B3", 980)),
            PlainRow(4, TestSheets.Text("A4", "East"), Number("B4", 1540)),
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
    /// <see cref="ChartsheetPage"/>'s chartsheet: its own landscape page, its own stated margins and
    /// header and footer, and one chart frame anchored the way desktop Excel anchors one there.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Every number is stated so the page is arithmetic.</b> <c>pageSetup orientation="landscape"</c>
    /// on the default paper code is Letter turned, 792 × 612 pt (§5.1–§5.2); the margins are 0.5 in left
    /// and right and 0.75 in top and bottom, all six attributes written because a <c>pageMargins</c> with
    /// fewer is one Excel refuses, so the body is (36, 54) to (756, 558) (§5.4). The frame is an
    /// <c>xdr:absoluteAnchor</c> at <c>xdr:pos</c> (36, 18) pt with an <c>xdr:ext</c> of 576 × 432 pt,
    /// so §4.3's measured rule draws it at (72, 72, 576, 432): the body's corner plus the position, at
    /// the anchor's own size, nothing fitted — <see cref="ChartsheetFrameOnPage"/>.
    /// </para>
    /// <para>
    /// <b>A position that is not zero, on purpose.</b> Excel's own save writes (0, 0), at which "the
    /// body's corner" and "the body's corner plus the position" are one point and a page that ignored
    /// the position would pass.
    /// </para>
    /// </remarks>
    private static Sheet ChartsheetChartsheet() => new(
        Index: 1,
        SheetId: 2,
        Name: ChartsheetSheetName,
        Kind: SheetKind.Chartsheet,
        Visibility: SheetVisibility.Visible,
        RightToLeft: false,
        Format: SheetFormat.Unspecified,
        Columns: [],
        Rows: [],
        Merges: [],
        Hyperlinks: [],
        ConditionalFormatting: [],
        ConditionalFormattingExtensions: [],
        SparklineGroups: [],
        Print: new PrintSettings(
            FitToPage: null,
            new PageSetup(
                PaperSize: null,
                PaperWidth: null,
                PaperHeight: null,
                Orientation: "landscape",
                Scale: null,
                FitToWidth: null,
                FitToHeight: null,
                FirstPageNumber: null,
                UseFirstPageNumber: null,
                PageOrder: null,
                Errors: null,
                BlackAndWhite: null,
                Draft: null,
                CellComments: null),
            PrintOptions: null,
            new PageMargins(Left: 0.5, Right: 0.5, Top: 0.75, Bottom: 0.75, Header: 0.3, Footer: 0.3),
            new HeaderFooter(
                DifferentFirst: null,
                DifferentOddEven: null,
                ScaleWithDoc: null,
                AlignWithMargins: null,
                OddHeader: "&C&A",
                OddFooter: "&CPage &P of &N",
                EvenHeader: null,
                EvenFooter: null,
                FirstHeader: null,
                FirstFooter: null),
            RowBreaks: [],
            ColumnBreaks: []),
        Detections: SheetDetections.None,
        Drawings:
        [
            ChartFrame(
                new DrawingAnchor(
                    DrawingAnchorKind.Absolute,
                    From: null,
                    To: null,
                    new EmuVector(457_200, 228_600),
                    new EmuVector(7_315_200, 5_486_400)),
                "Chart 1",
                "xl/charts/chart1.xml",
                hidden: false),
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

    /// <summary>
    /// <see cref="HiddenRowExtent"/>'s one sheet: four cells, each alone in a row that states
    /// <c>@hidden="1"</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Why the cells are numbers in one column.</b> §4.2(a) counts a cached value outright, so
    /// nothing about the significance of these four cells is in question — the rectangle
    /// <c>A1:A4</c> is what every clause of §4.2 as written produces, and the fixture's whole subject
    /// is what happens to it next. A cell whose significance needed an argument would put two
    /// questions in one workbook.
    /// </para>
    /// <para>
    /// <b>No print area, no <c>zeroHeight</c>, no <c>cols</c> span.</b> Each of those reaches the
    /// same "nothing to print" by a different rule — §4.1's stated area is not trimmed at all,
    /// §3.1's <c>zeroHeight</c> bullet answers rows the file does not state, §2.4 step 2 answers
    /// columns — and this sheet states only the one the rig was asked about.
    /// </para>
    /// </remarks>
    private static Sheet HiddenRowWorksheet() => new(
        Index: 0,
        SheetId: 1,
        Name: HiddenRowSheetName,
        Kind: SheetKind.Worksheet,
        Visibility: SheetVisibility.Visible,
        RightToLeft: false,
        Format: SheetFormat.Unspecified,
        Columns: [],
        Rows:
        [
            HiddenRow(1, Number("A1", 1)),
            HiddenRow(2, Number("A2", 2)),
            HiddenRow(3, Number("A3", 3)),
            HiddenRow(4, Number("A4", 4)),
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
            // Row 1 is absent entirely — the empty row that shows §4.2's range beginning at A1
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
    /// <b>Every cell past <c>C3</c> is a bare <c>&lt;c/&gt;</c></b> under a rule that matches it: (a) declines
    /// a cell with no cached value and (b) one with no cell-level <c>@s</c>, so the sheet ends at
    /// <c>C3</c> unless a rule's format counts. <c>E6</c>'s rule fills it and <c>G8</c>'s makes it bold;
    /// neither moves the printed block.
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
        Operands:
        [
            new CfOperand(
                CfOperandKind.Expression,
                Number: null,
                Str: "LEN(TRIM(" + range.From.ToA1() + "))=0",
                Bool: null,
                Ref: null,
                ColAbsolute: false,
                RowAbsolute: false),
        ],
        ColorScale: null,
        DataBar: null,
        IconSet: null,
        TwinId: null);

    private static string ContentTypes(IReadOnlyList<Sheet> sheets, bool media, IReadOnlyList<string> charts)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<Types xmlns="{ContentTypesNamespace}">""");
        xml.Append(
            """<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>""");
        xml.Append("""<Default Extension="xml" ContentType="application/xml"/>""");

        // A Default for the media part's extension rather than an Override, which is what Excel
        // writes and what FS-01 §2.1's media classification reads first.
        if (media)
        {
            xml.Append("""<Default Extension="png" ContentType="image/png"/>""");
        }

        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<Override PartName="/xl/workbook.xml" ContentType="{WorkbookType}"/>""");

        // One per sheet, in sheet order. A one-sheet package therefore writes exactly the three
        // Override elements it always did, in the order it always did, which is what keeps the three
        // fixtures that predate the second sheet byte-identical. A chartsheet takes its own type.
        for (int at = 1; at <= sheets.Count; at++)
        {
            string type = sheets[at - 1].Kind == SheetKind.Chartsheet ? ChartsheetType : WorksheetType;
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<Override PartName="/{SheetPartOf(sheets[at - 1], at)}" ContentType="{type}"/>""");
        }

        // The drawing parts are written between the worksheets and the styles — where the one
        // fixture that carries a drawing wrote its single one when this generator knew only a
        // single sheet — then the chart parts the drawings reference.
        for (int at = 1; at <= sheets.Count; at++)
        {
            if (sheets[at - 1].Drawings.Count > 0)
            {
                xml.Append(
                    CultureInfo.InvariantCulture,
                    $"""<Override PartName="/{DrawingPartOf(at)}" ContentType="{DrawingType}"/>""");
            }
        }

        foreach (string chart in charts)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<Override PartName="/{chart}" ContentType="{ChartType}"/>""");
        }

        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<Override PartName="/xl/styles.xml" ContentType="{StylesType}"/>""");
        xml.Append("</Types>");
        return xml.ToString();
    }

    private static string WorksheetRels(int sheet) => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="{PackageRelationships}"><Relationship Id="rId1" Type="{Relationships}/drawing" Target="../drawings/drawing{sheet}.xml"/></Relationships>""");

    /// <summary>
    /// One drawing part's relationships: the media part where any frame embeds it, then one chart
    /// relationship per chart frame in document order.
    /// </summary>
    /// <remarks>
    /// Targets are relative to the declaring part's own directory, <c>xl/drawings/</c> — one step up
    /// and back down — which is what makes the chart parts reachable <em>through the drawing</em>
    /// rather than by their conventional names, and a resolved name is what the part graph keys on.
    /// </remarks>
    private static string DrawingRels(Sheet sheet)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<Relationships xmlns="{PackageRelationships}">""");

        if (HasPicture(sheet))
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<Relationship Id="rId1" Type="{Relationships}/image" Target="../media/image1.png"/>""");
        }

        for (int at = 0; at < sheet.Drawings.Count; at++)
        {
            if (sheet.Drawings[at].ChartPartName is not { } chart)
            {
                continue;
            }

            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<Relationship Id="{ChartRelationshipId(sheet, at)}" Type="{Relationships}/chart" Target="../{chart["xl/".Length..]}"/>""");
        }

        xml.Append("</Relationships>");
        return xml.ToString();
    }

    /// <summary>
    /// The <c>c:chartSpace</c> every chart frame of <see cref="DrawingFramePages"/> points at: one
    /// clustered bar series over three cached numbers, with its two axes.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The cached values are what FS-05 §2 reads</b>, and the <c>c:f</c> names the range of the
    /// chart's own sheet that holds them, so the part is not merely schema-shaped but consistent with
    /// the workbook it sits in. The sheet has to be stated: desktop Excel drops a reference without one
    /// and draws the cache alone (build 16.0.20625, 30 December 2026).
    /// </para>
    /// <para>
    /// <c>c:autoTitleDeleted</c> rather than a <c>c:title</c>, and no legend: nothing in this
    /// fixture reads either, and a construct that is not the subject is one to leave out.
    /// </para>
    /// </remarks>
    /// <param name="sheet">The name of the sheet the chart is anchored on.</param>
    /// <returns>The part.</returns>
    private static string ChartPartXml(string sheet) => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><c:chartSpace xmlns:c="{ChartMl}" xmlns:a="{DrawingMl}" xmlns:r="{Relationships}"><c:chart><c:autoTitleDeleted val="1"/><c:plotArea><c:layout/><c:barChart><c:barDir val="col"/><c:grouping val="clustered"/><c:varyColors val="0"/><c:ser><c:idx val="0"/><c:order val="0"/><c:val><c:numRef><c:f>{sheet}!$B$1:$B$3</c:f><c:numCache><c:formatCode>General</c:formatCode><c:ptCount val="3"/><c:pt idx="0"><c:v>12</c:v></c:pt><c:pt idx="1"><c:v>9</c:v></c:pt><c:pt idx="2"><c:v>15</c:v></c:pt></c:numCache></c:numRef></c:val></c:ser><c:gapWidth val="150"/><c:axId val="111111111"/><c:axId val="222222222"/></c:barChart><c:catAx><c:axId val="111111111"/><c:scaling><c:orientation val="minMax"/></c:scaling><c:delete val="0"/><c:axPos val="b"/><c:crossAx val="222222222"/></c:catAx><c:valAx><c:axId val="222222222"/><c:scaling><c:orientation val="minMax"/></c:scaling><c:delete val="0"/><c:axPos val="l"/><c:crossAx val="111111111"/></c:valAx></c:plotArea><c:plotVisOnly val="1"/><c:dispBlanksAs val="gap"/></c:chart></c:chartSpace>""");

    private static string PackageRels() =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="{PackageRelationships}"><Relationship Id="rId1" Type="{Relationships}/officeDocument" Target="xl/workbook.xml"/></Relationships>""";

    /// <summary>
    /// The workbook part's relationships: one per sheet in sheet order, then the style table.
    /// </summary>
    /// <remarks>
    /// The ids are positional — <c>rId1</c> is the first sheet and the styles relationship is
    /// <c>rId(n+1)</c> — which is what <see cref="WorkbookPart"/>'s <c>@r:id</c> attributes name. A
    /// chartsheet is reached by the <c>chartsheet</c> type Excel's own save writes, a worksheet by
    /// <c>worksheet</c>.
    /// </remarks>
    private static string WorkbookRels(IReadOnlyList<Sheet> sheets)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<Relationships xmlns="{PackageRelationships}">""");
        for (int at = 1; at <= sheets.Count; at++)
        {
            string type = sheets[at - 1].Kind == SheetKind.Chartsheet ? "chartsheet" : "worksheet";
            string target = SheetPartOf(sheets[at - 1], at)["xl/".Length..];
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<Relationship Id="rId{at}" Type="{Relationships}/{type}" Target="{target}"/>""");
        }

        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<Relationship Id="rId{sheets.Count + 1}" Type="{Relationships}/styles" Target="styles.xml"/>""");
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
        // CT_Worksheet opens with sheetPr, before dimension. Written only for a sheet that states
        // FS-03 §5.3 step 1's flag — every fixture that predates the fit arm states none.
        if (sheet.Print?.FitToPage is bool fitToPage)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<sheetPr><pageSetUpPr fitToPage="{(fitToPage ? 1 : 0)}"/></sheetPr>""");
        }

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
            // @hidden is written from the record rather than folded into one of the two shapes
            // below, because the two attributes are independent in the schema and a fixture that
            // needs both would otherwise be unwritable. It is also the one row attribute a fixture
            // can state that decides whether the sheet prints at all (FS-03 §4.2's zero-extent
            // rule), so a generator that dropped it would leave the committed bytes describing a
            // different sheet from the record every assertion reads.
            string hidden = row.Hidden ? " hidden=\"1\"" : string.Empty;
            xml.Append(row.CustomFormat
                ? string.Create(
                    CultureInfo.InvariantCulture,
                    $"<row r=\"{row.Index1}\" s=\"{row.StyleXf}\" customFormat=\"1\"{hidden}>")
                : string.Create(CultureInfo.InvariantCulture, $"<row r=\"{row.Index1}\"{hidden}>"));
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

        // CT_Worksheet's sequence puts `pageSetup` after `conditionalFormatting` (and after the
        // `printOptions`/`pageMargins` no fixture here states) and before `drawing`. Only the two
        // fit attributes are written, because they are the only two any fixture states — FS-03
        // §5.3 owns every other default and a stated one would be a number this generator invented.
        if (sheet.Print?.PageSetup is { FitToWidth: int fitToWidth, FitToHeight: int fitToHeight })
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<pageSetup fitToWidth="{fitToWidth}" fitToHeight="{fitToHeight}"/>""");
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
    /// One chartsheet part, in <c>CT_Chartsheet</c>'s own sequence: <c>sheetViews</c>, then the three
    /// print elements the sheet states, then the <c>drawing</c> the schema requires.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>sheetViews</c> holds one <c>sheetView</c> because the element is required and an empty one is
    /// a package Excel refuses (<c>spec/fixtures/README.md</c> §3), and <c>drawing</c> is written
    /// unconditionally because a chartsheet without one is a package Excel refuses too
    /// (FS-03 §4.3). Only what the declaration states is written: §5 owns every default, and a stated one
    /// would be a number this generator invented.
    /// </para>
    /// </remarks>
    private static string ChartsheetPart(Sheet sheet)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<chartsheet xmlns="{Main}" xmlns:r="{Relationships}">""");
        xml.Append("""<sheetViews><sheetView workbookViewId="0"/></sheetViews>""");

        if (sheet.Print?.PageMargins is { } margins)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<pageMargins left="{margins.Left}" right="{margins.Right}" top="{margins.Top}" bottom="{margins.Bottom}" header="{margins.Header}" footer="{margins.Footer}"/>""");
        }

        if (sheet.Print?.PageSetup is { Orientation: { } orientation })
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<pageSetup orientation="{orientation}"/>""");
        }

        if (sheet.Print?.HeaderFooter is { } headerFooter)
        {
            xml.Append("<headerFooter>");
            if (headerFooter.OddHeader is { } header)
            {
                xml.Append(CultureInfo.InvariantCulture, $"<oddHeader>{Escape(header)}</oddHeader>");
            }

            if (headerFooter.OddFooter is { } footer)
            {
                xml.Append(CultureInfo.InvariantCulture, $"<oddFooter>{Escape(footer)}</oddFooter>");
            }

            xml.Append("</headerFooter>");
        }

        xml.Append("""<drawing r:id="rId1"/>""");
        xml.Append("</chartsheet>");
        return xml.ToString();
    }

    /// <summary>
    /// <see cref="ChartsheetPage"/>'s chart: one clustered column series over <c>Data</c>'s three
    /// regions, its axes and its gridlines — <c>CHT/detect-families</c>' column chart in shape, with
    /// every reference qualified by the data sheet's name, because a chartsheet has no cells for an
    /// unqualified reference to resolve against.
    /// </summary>
    /// <remarks>
    /// The cached values are what FS-05 §2 renders from; the grid on <c>Data</c> states the same
    /// numbers so the package is one a person can check. No title and no legend: what this fixture is
    /// about is where the frame lands on the chartsheet's page, and nothing here reads either.
    /// </remarks>
    private static string ChartsheetChartXml() => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><c:chartSpace xmlns:c="{ChartMl}" xmlns:a="{DrawingMl}" xmlns:r="{Relationships}"><c:chart><c:autoTitleDeleted val="1"/><c:plotArea><c:layout/><c:barChart><c:barDir val="col"/><c:grouping val="clustered"/><c:varyColors val="0"/><c:ser><c:idx val="0"/><c:order val="0"/><c:tx><c:strRef><c:f>Data!$B$1</c:f><c:strCache><c:ptCount val="1"/><c:pt idx="0"><c:v>Revenue</c:v></c:pt></c:strCache></c:strRef></c:tx><c:cat><c:strRef><c:f>Data!$A$2:$A$4</c:f><c:strCache><c:ptCount val="3"/><c:pt idx="0"><c:v>North</c:v></c:pt><c:pt idx="1"><c:v>South</c:v></c:pt><c:pt idx="2"><c:v>East</c:v></c:pt></c:strCache></c:strRef></c:cat><c:val><c:numRef><c:f>Data!$B$2:$B$4</c:f><c:numCache><c:formatCode>General</c:formatCode><c:ptCount val="3"/><c:pt idx="0"><c:v>1200</c:v></c:pt><c:pt idx="1"><c:v>980</c:v></c:pt><c:pt idx="2"><c:v>1540</c:v></c:pt></c:numCache></c:numRef></c:val></c:ser><c:gapWidth val="150"/><c:axId val="111111111"/><c:axId val="222222222"/></c:barChart><c:catAx><c:axId val="111111111"/><c:scaling><c:orientation val="minMax"/></c:scaling><c:delete val="0"/><c:axPos val="b"/><c:crossAx val="222222222"/></c:catAx><c:valAx><c:axId val="222222222"/><c:scaling><c:orientation val="minMax"/></c:scaling><c:delete val="0"/><c:axPos val="l"/><c:majorGridlines/><c:numFmt formatCode="#,##0" sourceLinked="0"/><c:crossAx val="111111111"/></c:valAx></c:plotArea><c:plotVisOnly val="1"/><c:dispBlanksAs val="gap"/></c:chart></c:chartSpace>""");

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
        for (int index = 0; index < sheet.Drawings.Count; index++)
        {
            DrawingFrame frame = sheet.Drawings[index];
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
                DrawingFrameKind.GraphicFrame => GraphicFrame(id, frame, ChartRelationshipId(sheet, index)),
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

    /// <summary>
    /// One <c>xdr:graphicFrame</c> holding a chart — the element Excel writes for a chart placed on
    /// a sheet, and the one FS-01's reader classifies by <c>a:graphicData/@uri</c> alone.
    /// </summary>
    /// <remarks>
    /// Its <c>xdr:xfrm</c> is a placeholder at zero, for the reason
    /// <see cref="PlaceholderShapeProperties"/> gives for <c>a:xfrm</c>: FS-03 §14 resolves the
    /// anchor and never a frame transform, and Excel recomputes this element from the anchor on
    /// open.
    /// </remarks>
    private static string GraphicFrame(int id, DrawingFrame frame, string relationshipId) => string.Concat(
        """<xdr:graphicFrame macro="">""",
        string.Create(
            CultureInfo.InvariantCulture,
            $"<xdr:nvGraphicFramePr><xdr:cNvPr id=\"{id}\" name=\"{Escape(frame.Name ?? string.Empty)}\"{Hidden(frame)}/>"),
        "<xdr:cNvGraphicFramePr/></xdr:nvGraphicFramePr>",
        """<xdr:xfrm><a:off x="0" y="0"/><a:ext cx="0" cy="0"/></xdr:xfrm>""",
        string.Create(
            CultureInfo.InvariantCulture,
            $"<a:graphic><a:graphicData uri=\"{ChartMl}\"><c:chart xmlns:c=\"{ChartMl}\" xmlns:r=\"{Relationships}\" r:id=\"{relationshipId}\"/></a:graphicData></a:graphic>"),
        "</xdr:graphicFrame>");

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
            $"<cfRule type=\"containsBlanks\" dxfId=\"{rule.DxfId}\" priority=\"{rule.Priority}\"><formula>{rule.Operands[0].Str}</formula></cfRule>"),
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
