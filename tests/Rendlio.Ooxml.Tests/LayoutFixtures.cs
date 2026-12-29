using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The generator behind <c>spec/fixtures/LAY/*/input.xlsx</c>. Same contract as
/// <see cref="ParseFixtures"/>, <see cref="StyleFixtures"/>, <see cref="CfFixtures"/> and
/// <see cref="TextFixtures"/>: the committed bytes are what the tests read, and this type exists so
/// they can be rebuilt and inspected rather than excavated.
/// </summary>
/// <remarks>
/// <para>
/// The expectations live in <c>tests/Rendlio.Layout.Tests</c>, not here — FS-03 owns what these
/// workbooks are <em>for</em>, and this project owns only how a package is put together. The split
/// follows the fixture tree and the precedent <see cref="TextFixtures"/> set for FS-06.
/// </para>
/// <para>
/// <b>Every one of the five grid-metric fixtures declares the same Normal font: Calibri 11 pt,
/// regular.</b> That is the one row of FS-03 §2.1 step 2's calibration table, so the sheet MDW is
/// <b>7 px</b> and every expected width in <see cref="GridMetrics"/> is the FS's own arithmetic
/// rather than a number this generator chose. It is also the font both of §2's worked examples are
/// computed in. Calibri by name and not Carlito: unlike <c>TXT/metrics-default-row-height</c>, whose
/// subject is a measurement of the face's own tables, these fixtures' subject is the calibrated
/// constant — which is keyed on the family the workbook asks for, and which exists precisely because
/// measuring the substitute face yields a different pixel (7.43… → 8 for Carlito 11). The §5 page-
/// setup fixtures are not keyed to it: their geometry comes from the paper table, so nothing in them
/// turns on the Normal font.
/// </para>
/// <para>
/// <b>No theme part.</b> These packages reference no theme colour and no scheme font, so a theme
/// would be a part nothing reads — and a hand-written theme is the single most expensive mistake
/// this tree has made (<c>spec/fixtures/README.md</c> §3: four of the five hand-written themes were
/// schema-incomplete and Excel refused every package carrying one).
/// </para>
/// <para>
/// <b>No <c>printerSettings</c> part either</b>, although FS-03 §10 names one. Its relationship type
/// is one FS-01 §2.1 does not recognise, so the package would take <c>W1009</c> and this fixture's
/// exit code would stop being about layout — the same reasoning, and the same omission, as
/// <c>PARSE/print-settings</c>, whose dangling <c>r:id</c> is deliberately backed by nothing.
/// </para>
/// </remarks>
internal static class LayoutFixtures
{
    /// <summary>
    /// FS-03 §2.2 — the <c>px(w)</c> formula at the FS's own worked example. Column A states
    /// <c>width="10.7109375"</c>, which is 75 px and 56.25 pt exactly at MDW 7; column B states no
    /// width at all, so the same sheet also shows §2.3's default beside it.
    /// </summary>
    internal const string ColWidthMdw = "LAY/col-width-mdw";

    /// <summary>
    /// FS-03 §2.3 branch 2 — <c>sheetFormatPr</c> present but stating no <c>@defaultColWidth</c> and
    /// no <c>@baseColWidth</c>, so the default is derived: <c>8 × 7 + 5 = 61 → 64 px → 48 pt</c>.
    /// The sheet states no <c>cols</c> at all, so nothing can shadow the derivation.
    /// </summary>
    internal const string ColDefaultBase = "LAY/col-default-base";

    /// <summary>
    /// FS-03 §2.3 branch 1 — <c>@defaultColWidth="10"</c>, taken through <c>px(w)</c> verbatim with
    /// no multiple-of-8 rounding and no <c>+5</c>: 70 px → 52.5 pt. The pair with
    /// <see cref="ColDefaultBase"/>, whose branch does both.
    /// </summary>
    internal const string ColDefaultExplicit = "LAY/col-default-explicit";

    /// <summary>
    /// FS-03 §2.4 steps 1–2 and its closing paragraph — a collapsed outline group written the way
    /// Excel writes one (<c>hidden="1"</c> on the members, <c>collapsed="1"</c> on the summary
    /// column, which hides nothing), plus the <c>width="0"</c> route into the same rule, plus an
    /// overlapping pair of spans for the last-in-document-order tie-break.
    /// </summary>
    internal const string ColHiddenOutline = "LAY/col-hidden-outline";

    /// <summary>
    /// FS-03 §3.1 and §3.3 — all five row-height rules on one sheet: <c>@customHeight</c> exact,
    /// <c>@ht</c> as a base, an entry stating no height, <c>@hidden</c>, and
    /// <c>@zeroHeight</c> hiding the rows that have no entry of their own.
    /// </summary>
    internal const string RowHeights = "LAY/row-heights";

    /// <summary>
    /// FS-03 §5.1–§5.2 — the paper table, the explicit-dimension override and the landscape swap,
    /// with §5.5's silently-ignored attributes and §10's screen-only artefacts riding along so that
    /// their silence is observable rather than assumed.
    /// </summary>
    internal const string PaperOrientation = "LAY/paper-orientation";

    /// <summary>
    /// FS-03 §5.1 — the three ways a sheet can name no paper, beside codes 2 and 10 and a sheet that
    /// names Legal. FS-10 §2's <c>--default-paper</c> moves the first three and no other.
    /// </summary>
    internal const string DefaultPaper = "LAY/default-paper";

    /// <summary>FS-03 §5.3 step 1 — the fixed-scale clamp, and the fit branch that skips it.</summary>
    internal const string ScaleClamp = "LAY/scale-clamp";

    /// <summary>
    /// FS-03 §10's one exception — the sheet background image (<c>picture</c>), which Excel never
    /// prints either, so it is reported rather than ignored: one <c>W3015</c> and one
    /// <c>F-LAY-background</c> occurrence per sheet that states the element.
    /// </summary>
    internal const string BackgroundImage = "LAY/background-image";

    /// <summary>The Normal-style typeface every grid-metric fixture declares.</summary>
    internal const string NormalFontName = "Calibri";

    /// <summary>The Normal-style size every grid-metric fixture declares, in points.</summary>
    internal const int NormalFontSizePt = 11;

    /// <summary>
    /// The stored width <see cref="ColWidthMdw"/>'s column A carries — FS-03 §2.2's worked example,
    /// spelled exactly as the document spells it.
    /// </summary>
    internal const string WorkedExampleWidth = "10.7109375";

    /// <summary>The stored width <see cref="ColDefaultExplicit"/>'s <c>@defaultColWidth</c> carries.</summary>
    internal const string ExplicitDefaultWidth = "10";

    /// <summary>The stored width the columns of <see cref="ColHiddenOutline"/> carry.</summary>
    internal const string OutlineWidth = "12";

    /// <summary>
    /// The stored width of the span <see cref="ColHiddenOutline"/> expects §2.4 step 1's
    /// last-in-document-order tie-break to <em>discard</em> — FS-03 §2.4 step 5's own upper clamp,
    /// so it is both far from every other answer in the sheet and a legal width no reader may
    /// reject.
    /// </summary>
    internal const string TieBreakLoserWidth = "255";

    /// <summary>
    /// The <c>@defaultRowHeight</c> the four sheets that state a <c>sheetFormatPr</c> carry.
    /// </summary>
    /// <remarks>
    /// 15, which FS-03 §3.1 is careful to say is <em>predicted</em> rather than observed — Excel
    /// computes the value in whole device pixels at the authoring display's DPI, so an Excel-written
    /// file from a scaled box stores 14.6. This is generator-written, so 15 is this file's choice of
    /// a round number and is not evidence of anything; §3.1's rule is that the stored number is used
    /// as stored, which is what the fixtures assert.
    /// </remarks>
    internal const string StatedDefaultRowHeight = "15";

    /// <summary><see cref="PaperOrientation"/>'s four sheets, in workbook order.</summary>
    internal static IReadOnlyList<string> PaperSheets { get; } =
        ["A4Landscape", "UnknownCode", "ExplicitDimensions", "Default"];

    /// <summary><see cref="DefaultPaper"/>'s six sheets, in workbook order.</summary>
    internal static IReadOnlyList<string> DefaultPaperNames { get; } =
        ["NoPageSetup", "NoCode", "CodeZero", "LetterSmall", "A4Small", "Legal"];

    /// <summary><see cref="ScaleClamp"/>'s four sheets, in workbook order.</summary>
    internal static IReadOnlyList<string> ScaleSheets { get; } =
        ["TooLarge", "TooSmall", "InRange", "FitMode"];

    /// <summary><see cref="BackgroundImage"/>'s two sheets, in workbook order.</summary>
    /// <remarks>
    /// The second sheet is the control arm and is what makes the first one's entries observable:
    /// §10's rule has two halves — one <c>W3015</c> where the element is stated, and <b>nothing</b>
    /// where it is not — and a workbook made only of backgrounds would pass a resolver that
    /// reported on every sheet it was handed.
    /// </remarks>
    internal static IReadOnlyList<string> BackgroundSheets { get; } = ["Background", "NoBackground"];

    /// <summary>The media part <see cref="BackgroundImage"/>'s first sheet points at.</summary>
    internal const string BackgroundMediaPart = "xl/media/image1.png";

    /// <summary>The <c>picture/@r:id</c> that sheet states.</summary>
    internal const string BackgroundRelationshipId = "rId1";

    /// <summary>The <c>@paperSize</c> code neither §5.1 row tabulates, used by two sheets.</summary>
    internal const int UnknownPaperCode = 99;

    /// <summary>The out-of-range scale FS-03's fixture table names ("scale=500 → 400 + W3002").</summary>
    internal const int TooLargeScale = 500;

    /// <summary>The out-of-range scale below §5.3's floor.</summary>
    internal const int TooSmallScale = 5;

    /// <summary>The in-range scale, so the clamp has a control arm that must not fire.</summary>
    internal const int InRangeScale = 250;

    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private const string OfficeDocumentRelationships =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    private const string StylesContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml";

    /// <summary>
    /// The <c>[Content_Types].xml</c> namespace. Spelled here because
    /// <see cref="BackgroundImage"/> is the one LAY package needing a <c>Default</c> element,
    /// which <c>TestPackage.ContentTypes</c> does not write.
    /// </summary>
    private const string ContentTypesNamespace =
        "http://schemas.openxmlformats.org/package/2006/content-types";

    /// <summary>
    /// The six <c>pageMargins</c> attributes, stated in full on every sheet that has the element.
    /// </summary>
    /// <remarks>
    /// All six or none: each one is individually required, and omitting any single one is what makes
    /// <c>PARSE/print-settings</c> a workbook desktop Excel refuses
    /// (the unpublished oracle-probe record FS-01-merged-overlap-and-print-settings-refusals §3).
    /// FS-03 §5.4's per-attribute fallback (OPEN-18) is therefore pinned by a unit test over the
    /// carrier and never by a committed workbook.
    /// </remarks>
    private const string FullMargins =
        """<pageMargins left="0.7" right="0.7" top="0.75" bottom="0.75" header="0.3" footer="0.3"/>""";

    /// <summary>
    /// FS-03 §10's screen-only artefacts, as one worksheet's worth of markup: a tab colour, frozen
    /// panes with a selection, a zoom, a <c>topLeftCell</c>, a view type, and the <em>screen</em>
    /// gridline toggle cleared. Not one of them may reach the report.
    /// </summary>
    private const string ScreenOnlyArtefacts =
        """<sheetViews><sheetView showGridLines="0" zoomScale="145" zoomScaleNormal="145" """
        + """topLeftCell="B2" view="pageBreakPreview" workbookViewId="0">"""
        + """<pane xSplit="1" ySplit="1" topLeftCell="B2" activePane="bottomRight" state="frozen"/>"""
        + """<selection pane="bottomRight" activeCell="C3" sqref="C3"/>"""
        + """</sheetView></sheetViews>""";

    /// <summary>
    /// The FS-03 §2/§3 grid-metric fixtures: one worksheet each, every one of them declaring the
    /// Normal font §2's arithmetic is keyed to.
    /// </summary>
    /// <remarks>
    /// Named separately from <see cref="All"/> because the two properties answer different
    /// questions. Everything under <see cref="All"/> is a LAY package and is held to this project's
    /// package bar; only these five carry a per-fixture <c>sheetFormatPr</c>/<c>cols</c>/<c>row</c>
    /// expectation, and only these five are single-sheet — the §5 pair has four sheets apiece, so a
    /// readback assertion written for one sheet cannot be pointed at them.
    /// </remarks>
    internal static IReadOnlyList<string> GridMetrics =>
        [ColWidthMdw, ColDefaultBase, ColDefaultExplicit, ColHiddenOutline, RowHeights];

    /// <summary>Every fixture this generator can produce, in the order FS-03's fixture table lists them.</summary>
    internal static IReadOnlyList<string> All =>
        [.. GridMetrics, PaperOrientation, DefaultPaper, ScaleClamp, BackgroundImage];

    /// <summary>Builds a fixture's <c>input.xlsx</c>.</summary>
    /// <param name="fixture">The <c>AREA/name</c> id of one of <see cref="All"/>.</param>
    /// <returns>The container bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not one this generator knows.</exception>
    internal static byte[] Build(string fixture) => fixture switch
    {
        ColWidthMdw => Package("Widths", ColWidthMdwSheet()),
        ColDefaultBase => Package("Defaults", ColDefaultBaseSheet()),
        ColDefaultExplicit => Package("Defaults", ColDefaultExplicitSheet()),
        ColHiddenOutline => Package("Outline", ColHiddenOutlineSheet()),
        RowHeights => Package("Rows", RowHeightsSheet()),
        PaperOrientation => Package(PaperSheets, PaperOrientationSheets()),
        DefaultPaper => Package(DefaultPaperNames, DefaultPaperSheets()),
        ScaleClamp => Package(ScaleSheets, ScaleClampSheets()),
        BackgroundImage => BackgroundImagePackage(),
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown LAY fixture."),
    };

    /// <summary>
    /// The worksheet of <see cref="ColWidthMdw"/>.
    /// </summary>
    /// <returns>The part's content.</returns>
    private static string ColWidthMdwSheet() => Worksheet(
        "A1:B1",

        // No @defaultColWidth, so column B — which no `col` entry covers — takes §2.3 branch 2's
        // derived 64 px beside column A's stated 75. Two widths from two rules, in one sheet.
        $"""<sheetFormatPr defaultRowHeight="{StatedDefaultRowHeight}"/>""",
        $"""<cols><col min="1" max="1" width="{WorkedExampleWidth}" customWidth="1"/></cols>""",
        ("A1", "width 10.7109375 is 75 px"),
        ("B1", "this column states none"));

    /// <summary>The worksheet of <see cref="ColDefaultBase"/>.</summary>
    /// <returns>The part's content.</returns>
    private static string ColDefaultBaseSheet() => Worksheet(
        "A1:B1",

        // The whole fixture is what this element does NOT say: no @defaultColWidth (which would
        // take §2.3 branch 1) and no @baseColWidth (which would displace the default of 8).
        $"""<sheetFormatPr defaultRowHeight="{StatedDefaultRowHeight}"/>""",

        // And no `cols` element at all — a stated width would shadow the very default being pinned.
        columns: null,
        ("A1", "no defaultColWidth"),
        ("B1", "no baseColWidth either"));

    /// <summary>The worksheet of <see cref="ColDefaultExplicit"/>.</summary>
    /// <returns>The part's content.</returns>
    private static string ColDefaultExplicitSheet() => Worksheet(
        "A1:B1",
        $"""<sheetFormatPr defaultRowHeight="{StatedDefaultRowHeight}" defaultColWidth="{ExplicitDefaultWidth}"/>""",
        columns: null,
        ("A1", "defaultColWidth is 10"),
        ("B1", "70 px, not rounded to 8"));

    /// <summary>The worksheet of <see cref="ColHiddenOutline"/>.</summary>
    /// <returns>The part's content.</returns>
    private static string ColHiddenOutlineSheet() => Worksheet(
        "A1:F1",
        $"""<sheetFormatPr defaultRowHeight="{StatedDefaultRowHeight}" outlineLevelCol="1"/>""",

        // Written the way Excel writes a collapsed group: @hidden on the MEMBERS (B, C) and
        // @collapsed on the summary column (D) beside them, which marks the group and hides
        // nothing.
        //
        // Then the tie-break of §2.4 step 1. A wide span covers E and F; a later span narrows E to
        // width="0" — step 2's second route — and another later span gives F an ordinary width. So
        // BOTH of the overlapped columns are decided by a span that is not the first one covering
        // them, and the loser is 255 characters wide, which no correct reading can produce for
        // either: at MDW 7 the three answers are 0 pt, 63 pt and 1338.75 pt.
        $"""<cols><col min="1" max="1" width="{OutlineWidth}" customWidth="1"/><col min="2" max="3" width="{OutlineWidth}" hidden="1" outlineLevel="1" customWidth="1"/><col min="4" max="4" width="{OutlineWidth}" collapsed="1" customWidth="1"/><col min="5" max="6" width="{TieBreakLoserWidth}" customWidth="1"/><col min="5" max="5" width="0" customWidth="1"/><col min="6" max="6" width="{OutlineWidth}" customWidth="1"/></cols>""",
        ("A1", "ordinary"),
        ("D1", "summary column, not hidden"),
        ("F1", "two spans cover me"));

    /// <summary>The worksheet of <see cref="RowHeights"/>.</summary>
    /// <returns>The part's content.</returns>
    private static string RowHeightsSheet()
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<worksheet xmlns="{Main}">""");
        xml.Append("""<dimension ref="A1:A6"/>""");
        xml.Append("""<sheetViews><sheetView workbookViewId="0"/></sheetViews>""");

        // zeroHeight is the attribute the whole fixture turns on, and its effect is on rows 4 and 6
        // — which are not in the file at all. Nothing else can express that.
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<sheetFormatPr defaultRowHeight="{StatedDefaultRowHeight}" zeroHeight="1"/>""");
        xml.Append("<sheetData>");

        // Row 1: @customHeight — used exactly, never grown or shrunk.
        xml.Append("""<row r="1" ht="30" customHeight="1">""");
        xml.Append("""<c r="A1" t="inlineStr"><is><t>customHeight 30</t></is></c></row>""");

        // Row 2: @ht with no @customHeight — a BASE that auto-height may later grow above.
        xml.Append("""<row r="2" ht="24">""");
        xml.Append("""<c r="A2" t="inlineStr"><is><t>ht 24, growable</t></is></c></row>""");

        // Row 3: an entry that states no height at all — the sheet default applies, and the entry's
        // existence is what keeps zeroHeight off it.
        xml.Append("""<row r="3">""");
        xml.Append("""<c r="A3" t="inlineStr"><is><t>no ht, default applies</t></is></c></row>""");

        // Row 5: @hidden, which wins over any height the entry could state. It states one anyway,
        // so the assertion is not satisfied by there being nothing to override.
        xml.Append("""<row r="5" ht="40" hidden="1">""");
        xml.Append("""<c r="A5" t="inlineStr"><is><t>hidden despite ht 40</t></is></c></row>""");

        // Rows 4 and 6 are deliberately absent. They are what zeroHeight acts on.
        xml.Append("</sheetData>");
        xml.Append("</worksheet>");
        return xml.ToString();
    }

    /// <summary>The four worksheet parts of <see cref="PaperOrientation"/>, in workbook order.</summary>
    /// <returns>Each sheet's part content.</returns>
    private static IReadOnlyList<string> PaperOrientationSheets() =>
    [
        // §5.2's swap over §5.1's A4 row: 841.89 × 595.28 pt. Every screen-only artefact §10 lists
        // rides on this sheet, so a resolver that read one would be caught on the sheet whose page
        // geometry is asserted hardest.
        Worksheet(
            ["A4 landscape", "paperSize=9, orientation=landscape", "expect 841.89 x 595.28 pt"],
            sheetPr: """<sheetPr><tabColor rgb="FFFF0000"/></sheetPr>""",
            sheetViews: ScreenOnlyArtefacts,
            printMarkup: FullMargins + """<pageSetup paperSize="9" orientation="landscape"/>"""),

        // §5.1's unknown-code branch, carrying the four attributes §5.5 ignores silently so their
        // silence is observable: the sheet's whole report contribution has to be W3001 and nothing
        // else.
        Worksheet(
            ["Unknown paper code", "paperSize=99 with no explicit dimensions", "expect Letter + W3001"],
            printMarkup: FullMargins
                + string.Create(
                    CultureInfo.InvariantCulture,
                    $"""<pageSetup paperSize="{UnknownPaperCode}" horizontalDpi="600" verticalDpi="600" """)
                + """copies="3" usePrinterDefaults="0"/>"""),

        // The override: the same unknown code, with both dimensions stated. A resolver that read the
        // table first would substitute Letter here and warn.
        Worksheet(
            ["Explicit dimensions", "paperSize=99 with paperWidth/paperHeight", "expect A4 portrait, no warning"],
            printMarkup: FullMargins
                + string.Create(
                    CultureInfo.InvariantCulture,
                    $"""<pageSetup paperSize="{UnknownPaperCode}" paperWidth="210mm" paperHeight="297mm"/>""")),

        // No print markup at all — §5's defaults, which is the most common input there is.
        Worksheet(["Default", "no print markup at all", "expect Letter portrait at 100%"]),
    ];

    /// <summary>The six worksheet parts of <see cref="DefaultPaper"/>, in workbook order.</summary>
    /// <returns>Each sheet's part content.</returns>
    private static IReadOnlyList<string> DefaultPaperSheets() =>
    [
        Worksheet(["No pageSetup at all", "names no paper"]),

        // Landscape, so the run's paper is seen to be turned as a named one is.
        Worksheet(
            ["pageSetup without paperSize, landscape", "names no paper"],
            printMarkup: FullMargins + """<pageSetup orientation="landscape"/>"""),
        Worksheet(
            ["paperSize=0", "names no paper"],
            printMarkup: FullMargins + """<pageSetup paperSize="0"/>"""),
        Worksheet(
            ["paperSize=2, Letter Small", "expect Letter"],
            printMarkup: FullMargins + """<pageSetup paperSize="2"/>"""),
        Worksheet(
            ["paperSize=10, A4 Small", "expect A4"],
            printMarkup: FullMargins + """<pageSetup paperSize="10"/>"""),
        Worksheet(
            ["paperSize=5, Legal", "expect Legal, whatever the default paper"],
            printMarkup: FullMargins + """<pageSetup paperSize="5"/>"""),
    ];

    /// <summary>The four worksheet parts of <see cref="ScaleClamp"/>, in workbook order.</summary>
    /// <returns>Each sheet's part content.</returns>
    private static IReadOnlyList<string> ScaleClampSheets() =>
    [
        Worksheet(
            ["Scale above the ceiling", "scale=500", "expect 400 + W3002"],
            printMarkup: FullMargins + Scale(TooLargeScale)),

        Worksheet(
            ["Scale below the floor", "scale=5", "expect 10 + W3002"],
            printMarkup: FullMargins + Scale(TooSmallScale)),

        Worksheet(
            ["Scale inside the range", "scale=250", "expect 250, no warning"],
            printMarkup: FullMargins + Scale(InRangeScale)),

        // §5.3 step 1 is skipped entirely when fitToPage is set, so the same out-of-range scale must
        // clamp on the sheets above and be ignored — silently — here.
        Worksheet(
            ["Fit to page", "fitToPage=1 with fitToWidth=2, fitToHeight=0", "expect no clamp and no W3002"],
            sheetPr: """<sheetPr><pageSetUpPr fitToPage="1"/></sheetPr>""",
            printMarkup: FullMargins
                + string.Create(
                    CultureInfo.InvariantCulture,
                    $"""<pageSetup scale="{TooLargeScale}" fitToWidth="2" fitToHeight="0"/>""")),
    ];

    private static string Scale(int percent) =>
        string.Create(CultureInfo.InvariantCulture, $"""<pageSetup scale="{percent}"/>""");

    /// <summary>
    /// <see cref="BackgroundImage"/>'s package: two worksheets, one of which declares a
    /// <c>picture</c>, plus the media part that <c>picture</c>'s <c>@r:id</c> resolves to.
    /// </summary>
    /// <returns>The container bytes.</returns>
    /// <remarks>
    /// <para>
    /// Built here rather than through <see cref="Package(IReadOnlyList{string}, IReadOnlyList{string})"/>
    /// because this is the one LAY package with a worksheet-level <c>.rels</c> part and a
    /// non-XML part — and both are what make the fixture ordinary input rather than a
    /// <c>picture</c> pointing at nothing. FS-01 §2.1 gives the <c>image</c> relationship type a
    /// row, so the target is recorded by the graph and raises no <c>W1009</c>; nothing reads its
    /// bytes at M1, and FS-03 §10 says nothing ever will.
    /// </para>
    /// <para>
    /// <b>No print markup on either sheet.</b> §10's rule is about a construct that has no print
    /// semantics, so the sheets take §5's defaults whole — which keeps each sheet's expected
    /// report down to the three unconditional §5 occurrences plus, on the first, exactly what §10
    /// owes.
    /// </para>
    /// </remarks>
    private static byte[] BackgroundImagePackage()
    {
        const string SheetRelationships = "xl/worksheets/_rels/sheet1.xml.rels";

        return ZipBuilder.BuildStored(
            ZipEntrySpec.Text("[Content_Types].xml", BackgroundContentTypes()),
            ZipEntrySpec.Text(
                "_rels/.rels",
                TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
            ZipEntrySpec.Text("xl/workbook.xml", BackgroundWorkbook()),
            ZipEntrySpec.Text(
                "xl/_rels/workbook.xml.rels",
                TestPackage.Rels(
                    Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml"),
                    Rel.Office("rId2", "worksheet", "worksheets/sheet2.xml"),
                    Rel.Office("rId3", "styles", "styles.xml"))),
            ZipEntrySpec.Text(
                "xl/worksheets/sheet1.xml",
                BackgroundWorksheet(
                    ["Sheet background", "picture r:id=rId1 -> xl/media/image1.png", "expect W3015"],
                    background: true)),

            // Target is relative to the declaring part's own directory, xl/worksheets/ — one step
            // up and back down into xl/media/, the shape ImageFixtures' drawing rels use and the
            // only spelling that makes the media part reachable *through* the sheet.
            ZipEntrySpec.Text(
                SheetRelationships,
                TestPackage.Rels(Rel.Office(BackgroundRelationshipId, "image", "../media/image1.png"))),
            ZipEntrySpec.Text(
                "xl/worksheets/sheet2.xml",
                BackgroundWorksheet(
                    ["No sheet background", "no picture element at all", "expect neither entry"],
                    background: false)),
            ZipEntrySpec.Text("xl/styles.xml", MinimalStyles()),
            new ZipEntrySpec(BackgroundMediaPart, Png()));
    }

    /// <summary>
    /// <see cref="BackgroundImage"/>'s content types. A <c>Default</c> for <c>png</c> rather than
    /// an <c>Override</c> per part, because that is how Excel declares media and it puts the
    /// extension — the only thing a codec sniffer has before it opens the bytes — into the
    /// package's own contract (the reasoning <see cref="ImageFixtures"/> records).
    /// </summary>
    /// <returns>The part's content.</returns>
    private static string BackgroundContentTypes()
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<Types xmlns="{ContentTypesNamespace}">""");
        xml.Append(
            """<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>""");
        xml.Append("""<Default Extension="xml" ContentType="application/xml"/>""");
        xml.Append("""<Default Extension="png" ContentType="image/png"/>""");
        foreach ((string part, string type) in ((string, string)[])
            [("/xl/workbook.xml", TestPackage.WorkbookType),
             ("/xl/worksheets/sheet1.xml", TestPackage.WorksheetType),
             ("/xl/worksheets/sheet2.xml", TestPackage.WorksheetType),
             ("/xl/styles.xml", StylesContentType)])
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<Override PartName="{part}" ContentType="{type}"/>""");
        }

        xml.Append("</Types>");
        return xml.ToString();
    }

    /// <summary>The workbook part naming <see cref="BackgroundSheets"/>.</summary>
    /// <returns>The part's content.</returns>
    private static string BackgroundWorkbook()
    {
        var sheets = new StringBuilder();
        for (int index = 0; index < BackgroundSheets.Count; index++)
        {
            sheets.Append(
                CultureInfo.InvariantCulture,
                $"""<sheet name="{BackgroundSheets[index]}" sheetId="{index + 1}" r:id="rId{index + 1}"/>""");
        }

        return string.Create(
            CultureInfo.InvariantCulture,
            $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="{Main}" xmlns:r="{OfficeDocumentRelationships}"><sheets>{sheets}</sheets></workbook>""");
    }

    /// <summary>One worksheet of <see cref="BackgroundImage"/>.</summary>
    /// <param name="rows">One inline string per row, so a reader who opens the file sees the intent.</param>
    /// <param name="background">Whether to state the <c>picture</c> element.</param>
    /// <returns>The part's content.</returns>
    /// <remarks>
    /// <c>picture</c> sits at the end of <c>CT_Worksheet</c>'s sequence — after <c>sheetData</c>
    /// and after the print elements, which these sheets do not state — and desktop Excel checks
    /// that sequence. Both sheets are otherwise byte-identical apart from their row text, so the
    /// element is the only thing that differs between the arm and the control.
    /// </remarks>
    private static string BackgroundWorksheet(IReadOnlyList<string> rows, bool background)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<worksheet xmlns="{Main}" xmlns:r="{OfficeDocumentRelationships}">""");
        xml.Append(CultureInfo.InvariantCulture, $"""<dimension ref="A1:A{rows.Count}"/>""");
        xml.Append("""<sheetViews><sheetView workbookViewId="0"/></sheetViews>""");
        xml.Append("<sheetData>");
        for (int index = 0; index < rows.Count; index++)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<row r="{index + 1}">""");
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<c r="A{index + 1}" t="inlineStr"><is><t>{rows[index]}</t></is></c>""");
            xml.Append("</row>");
        }

        xml.Append("</sheetData>");
        if (background)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<picture r:id="{BackgroundRelationshipId}"/>""");
        }

        xml.Append("</worksheet>");
        return xml.ToString();
    }

    /// <summary>
    /// A 2 × 2 8-bit truecolour PNG: the signature, <c>IHDR</c>, one <c>IDAT</c> and <c>IEND</c>.
    /// </summary>
    /// <returns>The image bytes.</returns>
    /// <remarks>
    /// <para>
    /// Hand-authored and small enough to audit byte by byte, for the reason
    /// <see cref="ImageFixtures"/> gives: an image produced by a library is an image whose bytes
    /// move when the library moves, and FS-00 §3 R4 makes the committed package a pure function of
    /// this file. It is a <em>real</em> PNG rather than a stub because desktop Excel opens this
    /// package and a background it cannot decode is a repair prompt.
    /// </para>
    /// <para>
    /// PNG's chunk CRC is CRC-32/ISO-HDLC — the same polynomial, reflection and final complement
    /// the ZIP central directory uses (PNG 1.2 §Annex D) — so
    /// <see cref="ZipBuilder.Crc32(ReadOnlySpan{byte})"/> computes it rather than a second copy of
    /// the same table living here.
    /// </para>
    /// <para>
    /// <b>Internal rather than private</b>, and read by <see cref="ImageFixtures"/> too: FS-01
    /// §2.1's pass-through fixture needs a PNG with exactly these properties, and a second
    /// hand-authored copy of the same twenty-eight bytes would be two things to keep in step for no
    /// gain. The sheet background and the anchored picture are different constructs over one
    /// payload, which is the same relationship <c>MediaParts</c> draws between them.
    /// </para>
    /// </remarks>
    internal static byte[] Png()
    {
        // Two scanlines, each a filter-type byte (0 = None) then two RGB triples: the top row red
        // and the bottom row blue, so a decoder that flipped them would be visibly wrong rather
        // than merely wrong — the reason ImageFixtures' BMP also writes two different rows.
        byte[] raw =
        [
            0x00, 0xFF, 0x00, 0x00, 0xFF, 0x00, 0x00,
            0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0xFF,
        ];

        // Colour type 2 = truecolour, three channels, no palette.
        return Png(width: 2, height: 2, colourType: 2, raw);
    }

    /// <summary>
    /// An 8-bit PNG over scanlines the caller has already laid out: the signature, <c>IHDR</c>, one
    /// stored <c>IDAT</c> and <c>IEND</c>.
    /// </summary>
    /// <param name="width">The pixel width <c>IHDR</c> declares.</param>
    /// <param name="height">The pixel height it declares.</param>
    /// <param name="colourType">PNG 1.2 §11.2.2's colour type: 2 truecolour, 6 truecolour with alpha.</param>
    /// <param name="raw">Every scanline, each a filter-type byte and then its samples.</param>
    /// <returns>The image bytes.</returns>
    /// <remarks>
    /// The one place this assembly writes a PNG, shared by <see cref="Png()"/> and by
    /// <see cref="ImageFixtures"/>' RGBA picture, so that the chunk framing and the stored zlib
    /// stream are one implementation however many fixtures carry a PNG.
    /// </remarks>
    internal static byte[] Png(uint width, uint height, byte colourType, byte[] raw)
    {
        byte[] ihdr = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(ihdr, width);
        BinaryPrimitives.WriteUInt32BigEndian(ihdr.AsSpan(4), height);
        ihdr[8] = 8;            // bit depth
        ihdr[9] = colourType;
        ihdr[10] = 0;           // compression method 0 = deflate, the only one PNG defines
        ihdr[11] = 0;           // filter method 0
        ihdr[12] = 0;           // interlace method 0 = none

        List<byte> png = [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];
        Chunk(png, "IHDR", ihdr);
        Chunk(png, "IDAT", Zlib(raw));
        Chunk(png, "IEND", []);
        return [.. png];

        static void Chunk(List<byte> png, string type, byte[] data)
        {
            byte[] length = new byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(length, (uint)data.Length);
            png.AddRange(length);

            // The CRC covers the type and the data, and not the length field (PNG 1.2 §5.3).
            byte[] body = [.. Encoding.ASCII.GetBytes(type), .. data];
            png.AddRange(body);

            byte[] crc = new byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(crc, ZipBuilder.Crc32(body));
            png.AddRange(crc);
        }
    }

    /// <summary>Wraps bytes in a zlib stream that stores them rather than compressing them.</summary>
    /// <param name="raw">The bytes to carry.</param>
    /// <returns>The stream, ready to be an <c>IDAT</c> payload.</returns>
    /// <remarks>
    /// Stored rather than compressed so the payload is a pure function of <paramref name="raw"/>:
    /// a deflate encoder's output is not — .NET 8 and .NET 10 disagree at
    /// <c>CompressionLevel.SmallestSize</c>, which <c>ZipBuilder.BuildStored</c> records — and this
    /// project multi-targets both, so a compressed payload could make the committed bytes
    /// unreproducible under one of them. A stored block is legal deflate (RFC 1951 §3.2.4) and
    /// every PNG decoder reads it.
    /// </remarks>
    private static byte[] Zlib(byte[] raw)
    {
        // 0x78 0x01 — deflate with a 32 KiB window, no preset dictionary, and a check byte chosen
        // so that (0x78 << 8 | 0x01) % 31 == 0, which is the header's own validity rule
        // (RFC 1950 §2.2).
        List<byte> stream = [0x78, 0x01];

        // One final STORED block: BFINAL=1 and BTYPE=00 in the first byte, then LEN and its ones'
        // complement, both little-endian, then the bytes verbatim.
        stream.Add(0x01);
        stream.Add((byte)raw.Length);
        stream.Add((byte)(raw.Length >> 8));
        stream.Add((byte)~raw.Length);
        stream.Add((byte)(~raw.Length >> 8));
        stream.AddRange(raw);

        // Adler-32 of the UNCOMPRESSED bytes, big-endian (RFC 1950 §2.2, §9).
        uint low = 1;
        uint high = 0;
        foreach (byte value in raw)
        {
            low = (low + value) % 65521;
            high = (high + low) % 65521;
        }

        byte[] adler = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(adler, (high << 16) | low);
        stream.AddRange(adler);
        return [.. stream];
    }

    /// <summary>
    /// A worksheet part in <c>CT_Worksheet</c>'s required element order: <c>dimension</c>,
    /// <c>sheetViews</c>, <c>sheetFormatPr</c>, <c>cols</c>, <c>sheetData</c>.
    /// </summary>
    /// <remarks>
    /// The order is fixed by the schema and these files have to satisfy desktop Excel's check, not
    /// only Rendlio's forward read — the same constraint <see cref="TextFixtures"/> documents.
    /// </remarks>
    /// <param name="dimension">The <c>dimension/@ref</c>.</param>
    /// <param name="sheetFormat">The <c>sheetFormatPr</c> element.</param>
    /// <param name="columns">The <c>cols</c> element, or null for a sheet that states none.</param>
    /// <param name="cells">Row-1 cells as (reference, text) pairs, in ascending column order.</param>
    /// <returns>The part's content.</returns>
    private static string Worksheet(
        string dimension,
        string sheetFormat,
        string? columns,
        params (string Reference, string Text)[] cells)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<worksheet xmlns="{Main}">""");
        xml.Append(CultureInfo.InvariantCulture, $"""<dimension ref="{dimension}"/>""");
        xml.Append("""<sheetViews><sheetView workbookViewId="0"/></sheetViews>""");
        xml.Append(sheetFormat);
        if (columns is not null)
        {
            xml.Append(columns);
        }

        // One row, stating no height of its own: these four fixtures are about columns, and a row
        // that fixed its height would put a second derived quantity in a fixture about one.
        xml.Append("""<sheetData><row r="1">""");
        foreach ((string reference, string text) in cells)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<c r="{reference}" t="inlineStr"><is><t>{text}</t></is></c>""");
        }

        xml.Append("</row></sheetData>");
        xml.Append("</worksheet>");
        return xml.ToString();
    }

    /// <summary>One worksheet part.</summary>
    /// <param name="rows">One inline string per row, so a reader who opens the file sees the intent.</param>
    /// <param name="sheetPr">The <c>sheetPr</c> element, or empty.</param>
    /// <param name="sheetViews">The <c>sheetViews</c> element, or empty.</param>
    /// <param name="printMarkup">
    /// The print elements, already in <c>CT_Worksheet</c>'s order — <c>printOptions</c>,
    /// <c>pageMargins</c>, <c>pageSetup</c> — or empty for a sheet that states none.
    /// </param>
    /// <returns>The part's content.</returns>
    private static string Worksheet(
        IReadOnlyList<string> rows,
        string sheetPr = "",
        string sheetViews = "",
        string printMarkup = "")
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<worksheet xmlns="{Main}">""");

        // CT_Worksheet's sequence is fixed and these files have to satisfy desktop Excel's schema
        // check as well as Rendlio's forward read: sheetPr, dimension, sheetViews, sheetData, then
        // printOptions/pageMargins/pageSetup.
        xml.Append(sheetPr);
        xml.Append(CultureInfo.InvariantCulture, $"""<dimension ref="A1:A{rows.Count}"/>""");
        xml.Append(sheetViews);
        xml.Append("<sheetData>");
        for (int index = 0; index < rows.Count; index++)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<row r="{index + 1}">""");
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<c r="A{index + 1}" t="inlineStr"><is><t>{rows[index]}</t></is></c>""");
            xml.Append("</row>");
        }

        xml.Append("</sheetData>");
        xml.Append(printMarkup);
        xml.Append("</worksheet>");
        return xml.ToString();
    }

    /// <summary>The five-part package the grid-metric fixtures share.</summary>
    /// <param name="sheetName">The sheet's <c>@name</c>.</param>
    /// <param name="worksheet">The worksheet part's content.</param>
    /// <returns>The container bytes.</returns>
    private static byte[] Package(string sheetName, string worksheet) => TestPackage.Of(
    [
        ("[Content_Types].xml", TestPackage.ContentTypes(
            ("/xl/workbook.xml", TestPackage.WorkbookType),
            ("/xl/worksheets/sheet1.xml", TestPackage.WorksheetType),
            ("/xl/styles.xml", StylesContentType))),
        ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
        ("xl/workbook.xml", Workbook(sheetName)),
        ("xl/_rels/workbook.xml.rels", TestPackage.Rels(
            Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml"),
            Rel.Office("rId2", "styles", "styles.xml"))),
        ("xl/worksheets/sheet1.xml", worksheet),
        ("xl/styles.xml", NormalFontStyles(NormalFontName, NormalFontSizePt)),
    ]);

    /// <summary>Packages several named worksheets, a workbook, its relationships and one style part.</summary>
    /// <param name="names">The sheet names, in workbook order.</param>
    /// <param name="sheets">Each sheet's part content, in the same order.</param>
    /// <returns>The container bytes.</returns>
    private static byte[] Package(IReadOnlyList<string> names, IReadOnlyList<string> sheets)
    {
        var overrides = new List<(string PartName, string Type)> { ("/xl/workbook.xml", TestPackage.WorkbookType) };
        var relationships = new List<Rel>();
        var parts = new List<(string Name, string Content)>();
        var declarations = new StringBuilder();

        for (int index = 0; index < names.Count; index++)
        {
            string id = string.Create(CultureInfo.InvariantCulture, $"rId{index + 1}");
            string target = string.Create(CultureInfo.InvariantCulture, $"worksheets/sheet{index + 1}.xml");

            declarations.Append(
                CultureInfo.InvariantCulture,
                $"""<sheet name="{names[index]}" sheetId="{index + 1}" r:id="{id}"/>""");
            overrides.Add(("/xl/" + target, TestPackage.WorksheetType));
            relationships.Add(Rel.Office(id, "worksheet", target));
            parts.Add(("xl/" + target, sheets[index]));
        }

        // The style part comes last so its relationship id follows the sheets', which is the order
        // Excel itself writes and the order TXT/metrics-default-row-height is packaged in.
        string stylesId = string.Create(CultureInfo.InvariantCulture, $"rId{names.Count + 1}");
        overrides.Add(("/xl/styles.xml", StylesContentType));
        relationships.Add(Rel.Office(stylesId, "styles", "styles.xml"));

        return TestPackage.Of(
        [
            ("[Content_Types].xml", TestPackage.ContentTypes([.. overrides])),
            ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
            (
                "xl/workbook.xml",
                $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="{Main}" xmlns:r="{OfficeDocumentRelationships}"><sheets>{declarations}</sheets></workbook>"""),
            ("xl/_rels/workbook.xml.rels", TestPackage.Rels([.. relationships])),
            .. parts,
            ("xl/styles.xml", MinimalStyles()),
        ]);
    }

    /// <summary>A workbook part naming its one sheet.</summary>
    /// <param name="sheetName">The sheet's <c>@name</c>.</param>
    /// <returns>The part's content.</returns>
    private static string Workbook(string sheetName) => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="{Main}" xmlns:r="{OfficeDocumentRelationships}"><sheets><sheet name="{sheetName}" sheetId="1" r:id="rId1"/></sheets></workbook>""");

    /// <summary>
    /// The smallest <c>styles.xml</c> desktop Excel accepts without repairing, with the Normal
    /// style's font stated — the input FS-03 §2.1 step 1 resolves and §2's whole arithmetic is keyed
    /// to (FS-01 §6.1). Byte-identical in shape to <see cref="TextFixtures"/>'s, which is the
    /// package this tree already knows Excel opens.
    /// </summary>
    /// <param name="fontName">The typeface the one font states.</param>
    /// <param name="sizePt">The size the one font states, in points.</param>
    /// <returns>The part's content.</returns>
    private static string NormalFontStyles(string fontName, int sizePt) => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="{Main}"><fonts count="1"><font><sz val="{sizePt}"/><name val="{fontName}"/><family val="2"/></font></fonts><fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills><borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/></cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>""");

    /// <summary>
    /// The smallest <c>styles.xml</c> desktop Excel accepts without repairing: one font, the two
    /// fills its writer always emits, one border, and <c>Normal</c> at <c>xfId</c> 0.
    /// </summary>
    /// <returns>The part's content.</returns>
    /// <remarks>
    /// Byte-for-byte the shape <see cref="TextFixtures"/> uses, which is a package desktop Excel
    /// opens. Nothing here is referenced by a colour or a scheme font, so no theme part is needed.
    /// </remarks>
    private static string MinimalStyles() => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="{Main}"><fonts count="1"><font><sz val="11"/><name val="Calibri"/><family val="2"/></font></fonts><fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills><borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/></cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>""");
}
