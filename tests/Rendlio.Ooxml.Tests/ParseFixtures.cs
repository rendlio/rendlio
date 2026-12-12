using System.Globalization;
using System.Text;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The generator behind <c>spec/fixtures/PARSE/*/input.xlsx</c> for the FS-01 §1.1 and §2.3
/// fixtures. Same contract as <see cref="HostileFileFactory"/>: the committed bytes are what the
/// tests read, and this type exists so they can be rebuilt and inspected rather than excavated.
/// </summary>
internal static class ParseFixtures
{
    /// <summary>FS-01 §2.3 — Choice/Fallback selection and the no-branch skip.</summary>
    internal const string McAlternateContent = "PARSE/mc-alternatecontent";

    /// <summary>FS-01 §2.3 — a workbook root in the strict namespace.</summary>
    internal const string StrictNamespace = "PARSE/strict-namespace";

    /// <summary>FS-01 §1.1 rule 2 — a compound file carrying an <c>EncryptedPackage</c> stream.</summary>
    internal const string EncryptedCfb = "PARSE/encrypted-cfb";

    /// <summary>FS-01 §1.1 rule 2 — a compound file carrying a <c>Workbook</c> stream.</summary>
    internal const string LegacyXlsCfb = "PARSE/legacy-xls-cfb";

    /// <summary>
    /// FS-01 §1.1 — an OPC package whose main part declares the <c>.xlsb</c> binary content type,
    /// refused with W1006 before the part is opened.
    /// </summary>
    internal const string XlsbRefusal = "PARSE/xlsb-refusal";

    /// <summary>
    /// FS-01 §4.1/§4.5 rule 4 — the sheet list in workbook order across all four
    /// <c>SheetKind</c>s and all three <c>@state</c>s, plus <c>date1904</c> and both
    /// <c>calcPr</c> flags.
    /// </summary>
    internal const string WorkbookSheets = "PARSE/workbook-sheets";

    /// <summary>FS-01 §4.6 — the defined-name grammar and the two print built-ins.</summary>
    internal const string DefinedNamesPrint = "PARSE/defined-names-print";

    /// <summary>
    /// FS-01 §3/§4.2 — the streamed worksheet pass: <c>sheetPr</c>, <c>sheetViews</c>,
    /// <c>sheetFormatPr</c>, <c>cols</c>, the sparse row/cell grid with implicit and out-of-order
    /// <c>@r</c>, a reference outside the grid, and the <c>drawing</c>/<c>legacyDrawing</c>
    /// relationships.
    /// </summary>
    internal const string WorksheetStream = "PARSE/worksheet-stream";

    /// <summary>
    /// FS-01 §2.2/§4.8/§4.9 — every detect-only construct whose compat status is
    /// <c>skipped</c>, in one macro-enabled workbook: the five §2.2 part families that warn
    /// (vbaProject, externalLink, connections + pivotCache + customXml, comments +
    /// threadedComment + vmlDrawing) plus the silent calcChain, and the §4.9 content rules
    /// (dataValidations, sheetProtection, autoFilter, phonetic) alongside §4.8's hyperlinks.
    /// </summary>
    /// <remarks>
    /// Deliberately holds nothing that reports <c>unsupported</c> — no table part, no embedded
    /// object, no displayed phonetics, no selected chartsheet — so the fixture's whole claim is
    /// the FS-09 §4 ladder's exit 1. The unsupported rows of the same tables are pinned by
    /// targeted tests, which can hold one construct each.
    /// </remarks>
    internal const string DetectOnlyParts = "PARSE/detect-only-parts";

    /// <summary>The one sheet of <see cref="DetectOnlyParts"/>.</summary>
    internal const string DetectOnlySheet = "Detect";

    /// <summary>The worksheet part of <see cref="DetectOnlyParts"/>.</summary>
    internal const string DetectOnlyWorksheetPart = "xl/worksheets/sheet1.xml";

    /// <summary>How many <c>dataValidation</c> rules <see cref="DetectOnlyParts"/> declares (W1015).</summary>
    internal const int DetectOnlyValidationCount = 3;

    /// <summary>
    /// FS-01 §2.4 and §4.9 end to end: the package an ordinary Excel save produces, carrying every
    /// construct RE-1148 silenced and nothing else, so its whole claim is <b>exit 0</b>.
    /// </summary>
    internal const string PlainExcelExitZero = "PARSE/plain-excel-exit-0";

    /// <summary>The one sheet of <see cref="PlainExcelExitZero"/>.</summary>
    internal const string PlainExcelSheet = "Report";

    /// <summary>The non-print defined name <see cref="PlainExcelExitZero"/> declares (§4.6).</summary>
    internal const string PlainExcelName = "TaxRate";

    /// <summary>How many <c>dataValidation</c> rules <see cref="PlainExcelExitZero"/> declares.</summary>
    internal const int PlainExcelValidationCount = 2;

    /// <summary>The external target of the fixture's one external hyperlink (§4.8).</summary>
    /// <remarks>
    /// A <c>.invalid</c> host (RFC 2606 §2), for the reason
    /// <see cref="NotUnderstoodNamespace"/> gives: the fixture cannot become a network
    /// dependency even by accident, and FS-01 §7 forbids the engine from resolving it anyway.
    /// </remarks>
    internal const string DetectOnlyHyperlinkTarget = "https://example.invalid/handbook";

    /// <summary>The sheet name <see cref="WorksheetStream"/> declares — what W1030 and W1016 quote.</summary>
    internal const string WorksheetStreamSheet = "Stream";

    /// <summary>The <c>drawing/@r:id</c> of <see cref="WorksheetStream"/>'s only sheet (§3).</summary>
    internal const string WorksheetStreamDrawingId = "rId1";

    /// <summary>The <c>legacyDrawing/@r:id</c> of <see cref="WorksheetStream"/>'s only sheet (§3).</summary>
    internal const string WorksheetStreamLegacyDrawingId = "rId2";

    /// <summary>The drawing part <see cref="WorksheetStreamDrawingId"/> resolves to.</summary>
    internal const string WorksheetStreamDrawingPart = "xl/drawings/drawing1.xml";

    /// <summary>The VML part <see cref="WorksheetStreamLegacyDrawingId"/> resolves to.</summary>
    internal const string WorksheetStreamLegacyDrawingPart = "xl/drawings/vmlDrawing1.vml";

    /// <summary>The worksheet part of <see cref="WorksheetStream"/>.</summary>
    internal const string WorksheetStreamPart = "xl/worksheets/sheet1.xml";

    /// <summary>
    /// The one reference in <see cref="WorksheetStream"/> outside §4.2's grid — column 16 385, one
    /// past <c>XFD</c> — which W1016 quotes verbatim.
    /// </summary>
    internal const string WorksheetStreamOutOfLimitsRef = "XFE9";

    /// <summary>
    /// FS-01 §5 — shared and inline strings: runs, <c>rPr</c>, the <c>_xHHHH_</c> escape grammar
    /// and <c>xml:space="preserve"</c>.
    /// </summary>
    internal const string RichTextEscapes = "PARSE/rich-text-escapes";

    /// <summary>
    /// FS-04 §1–§2 through the FS-01 §3 seam — the classic <c>conditionalFormatting</c> blocks and
    /// the sheet's x14 twin carrier.
    /// </summary>
    internal const string ConditionalFormattingBlocks = "PARSE/cf-blocks-parse";

    /// <summary>The sheet name <see cref="ConditionalFormattingBlocks"/> declares.</summary>
    internal const string CfSheet = "CF";

    /// <summary>The worksheet part of <see cref="ConditionalFormattingBlocks"/>.</summary>
    internal const string CfPart = "xl/worksheets/sheet1.xml";

    /// <summary>The theme part of <see cref="ConditionalFormattingBlocks"/>.</summary>
    internal const string CfThemePart = "xl/theme/theme1.xml";

    /// <summary>
    /// The styles part of <see cref="ConditionalFormattingBlocks"/>. It exists for one reason: two
    /// of the fixture's rules state <c>@dxfId</c>, and a <c>@dxfId</c> naming a <c>dxf</c> no part
    /// supplies is one of the four constructs desktop Excel refuses to load the package over
    /// (the unpublished oracle-probe record cf-blocks-parse-refusal §4.2).
    /// </summary>
    internal const string CfStylesPart = "xl/styles.xml";

    /// <summary>
    /// The <c>x14:cfRule/@id</c> of the data-bar twin — FS-04 §1's twin key, which must survive
    /// the parse intact and unmerged.
    /// </summary>
    internal const string CfDataBarTwinId = "{FEDCBA98-7654-4321-ABCD-0123456789AB}";

    /// <summary>The <c>x14:cfRule/@id</c> of the icon-set twin, whose content §1 does not read.</summary>
    internal const string CfIconSetTwinId = "{01234567-89AB-4CDE-8F01-23456789ABCD}";

    /// <summary>
    /// The <c>ext/@uri</c> a producer hangs the classic side's twin GUID under — FS-04 §1's
    /// <c>cfRule/extLst/ext[@uri=…]/x14:id</c>, which the fixture states and the reader reads into
    /// <see cref="Rendlio.Model.CfRule.TwinId"/>. Taken from the reader's own constant so the
    /// two spellings cannot drift.
    /// </summary>
    internal const string CfClassicTwinExtUri = ConditionalFormattingReader.ClassicTwinIdUri;

    /// <summary>
    /// The theme slot <see cref="ConditionalFormattingBlocks"/> reaches with <c>@theme="4"</c> —
    /// <c>accent1</c> through FS-01 §6.7.2's swap table.
    /// </summary>
    internal const string CfThemeAccent1 = "4472C4";

    /// <summary>The <c>dk1</c> slot, which <c>@theme="1"</c> reaches.</summary>
    internal const string CfThemeDark1 = "000000";

    /// <summary>
    /// Every <c>ST_CfType</c> value, in the order <see cref="ConditionalFormattingBlocks"/>'s
    /// third block writes them — one minimal <c>cfRule</c> each, so all eighteen have to round-trip
    /// the enum in one read (FS-04 §1, §5).
    /// </summary>
    internal static IReadOnlyList<string> CfRuleTypeNames =>
    [
        "cellIs",
        "containsText",
        "notContainsText",
        "beginsWith",
        "endsWith",
        "containsBlanks",
        "notContainsBlanks",
        "containsErrors",
        "notContainsErrors",
        "duplicateValues",
        "uniqueValues",
        "top10",
        "aboveAverage",
        "timePeriod",
        "colorScale",
        "dataBar",
        "iconSet",
        "expression",
    ];

    /// <summary>FS-01 §4.7 — the overlap rule (W1020) and the silent clip to sheet limits.</summary>
    internal const string MergedOverlap = "PARSE/merged-overlap";

    /// <summary>§4.7's control: the first merge, which every later one is tested against.</summary>
    internal const string MergedOverlapAccepted = "A1:B2";

    /// <summary>Overlaps <see cref="MergedOverlapAccepted"/> at <c>B2</c>: dropped, W1020.</summary>
    internal const string MergedOverlapOverlapping = "B2:C3";

    /// <summary>Names column 16 385, so §4.7 clips it to <c>A10:XFD12</c> — silently.</summary>
    internal const string MergedOverlapClipped = "A10:XFE12";

    /// <summary>
    /// Overlaps <see cref="MergedOverlapClipped"/> only <em>after</em> that one was clipped, which
    /// is what pins the order of §4.7's two rules.
    /// </summary>
    internal const string MergedOverlapAfterClip = "XFD12:XFD13";

    /// <summary>Names row 1 048 580, so §4.7 clips it to <c>A1048575:B1048576</c> — silently.</summary>
    internal const string MergedOverlapClippedRow = "A1048575:B1048580";

    /// <summary>A single-cell <c>@ref</c> — ST_Ref admits one, and it is the degenerate range.</summary>
    internal const string MergedOverlapSingleCell = "D5";

    /// <summary>
    /// The <c>mergeCell</c> refs of <see cref="MergedOverlap"/>, in document order — which is the
    /// order §4.7's rule is stated in ("a <em>previously</em> accepted merge").
    /// </summary>
    internal static IReadOnlyList<string> MergedOverlapRefs =>
    [
        MergedOverlapAccepted,
        MergedOverlapOverlapping,
        MergedOverlapClipped,
        MergedOverlapAfterClip,
        MergedOverlapClippedRow,
        MergedOverlapSingleCell,
    ];

    /// <summary>
    /// FS-01 §3/§4.10 — the six print elements into <c>PrintSettings</c>, fully populated, sparsely
    /// populated and absent.
    /// </summary>
    internal const string PrintSettings = "PARSE/print-settings";

    /// <summary>Every carried attribute stated (§4.10).</summary>
    internal const string PrintSettingsFullSheet = "Full";

    /// <summary>Elements present, almost every attribute absent — the nullability case.</summary>
    internal const string PrintSettingsSparseSheet = "Sparse";

    /// <summary>No print markup at all, so <c>Sheet.Print</c> is null.</summary>
    internal const string PrintSettingsBareSheet = "Bare";

    /// <summary>
    /// The <c>oddHeader</c> of <see cref="PrintSettingsFullSheet"/>, as the model must carry it —
    /// untokenised (FS-03 §11.1 owns the tokenizer) and with the XML entity decoded.
    /// </summary>
    internal const string PrintSettingsOddHeader = "&LOdd left&CO-C&ROdd right";

    /// <summary>The <c>oddFooter</c>, carrying two of FS-03 §11.2's field codes.</summary>
    internal const string PrintSettingsOddFooter = "&CPage &P of &N";

    /// <summary>The <c>evenHeader</c>.</summary>
    internal const string PrintSettingsEvenHeader = "&LEven left";

    /// <summary>The <c>evenFooter</c>.</summary>
    internal const string PrintSettingsEvenFooter = "&CEven footer";

    /// <summary>The <c>firstHeader</c>.</summary>
    internal const string PrintSettingsFirstHeader = "&CFirst header";

    /// <summary>The <c>firstFooter</c>.</summary>
    internal const string PrintSettingsFirstFooter = "&CFirst footer";

    /// <summary>The namespace used to make an <c>mc:Choice</c> unsatisfiable.</summary>
    /// <remarks>
    /// A <c>.invalid</c> host name (RFC 2606 §2) — guaranteed never to resolve, so the fixture
    /// cannot become a network dependency even by accident.
    /// </remarks>
    internal const string NotUnderstoodNamespace = "http://example.invalid/not-understood";

    /// <summary>The text the Fallback branch contributes when the Choice cannot be taken.</summary>
    internal const string FallbackText = "from-fallback";

    /// <summary>The text an unsatisfiable Choice would have contributed. Must never be read.</summary>
    internal const string RejectedChoiceText = "from-rejected-choice";

    /// <summary>The text the understood Choice contributes when its requirements resolve.</summary>
    internal const string UnderstoodChoiceText = "from-understood-choice";

    /// <summary>The text of the Fallback that loses to the understood Choice.</summary>
    internal const string UnusedFallbackText = "from-unused-fallback";

    /// <summary>The text outside every AlternateContent — the control.</summary>
    internal const string PlainText = "plain";

    /// <summary>The strict SpreadsheetML root namespace, from FS-01 §2.3.</summary>
    internal const string StrictSpreadsheetMl = "http://purl.oclc.org/ooxml/spreadsheetml/main";

    /// <summary>
    /// The main part of <see cref="XlsbRefusal"/>, named and placed the way a real <c>.xlsb</c>
    /// names it — a `.bin` under `xl/`, reached through the package's `officeDocument`
    /// relationship. The name is never what the refusal keys on (§1.1 reads the declared content
    /// type), and it is spelled realistically so the fixture cannot be mistaken for one that
    /// passes by having an odd file name.
    /// </summary>
    internal const string BinaryWorkbookPart = "xl/workbook.bin";

    /// <summary>
    /// What stands in for the BIFF12 record stream in <see cref="XlsbRefusal"/>. Deliberately not
    /// a forged one: §1.1 refuses on the declared content type and never opens the part, so bytes
    /// shaped like [MS-XLSB] records would be a claim about a format this repo does not read and
    /// cannot check. The placeholder says what it is instead, so nobody unpacking the fixture has
    /// to work it out.
    /// </summary>
    internal const string BinaryWorkbookPlaceholder =
        "Not a BIFF12 record stream. FS-01 §1.1 refuses this package on the main part's declared "
        + "content type, before the part is opened, so these bytes are never read.";

    private const string TransitionalMain = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private const string X14Namespace = "http://schemas.microsoft.com/office/spreadsheetml/2009/9/main";

    private const string XmNamespace = "http://schemas.microsoft.com/office/excel/2006/main";

    private const string DrawingMlNamespace = "http://schemas.openxmlformats.org/drawingml/2006/main";

    private const string PackageRelationshipsNamespace =
        "http://schemas.openxmlformats.org/package/2006/relationships";

    private const string ContentTypesNamespace =
        "http://schemas.openxmlformats.org/package/2006/content-types";

    private const string OfficeDocumentRelationships =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    private const string WorkbookContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml";

    /// <summary>
    /// The <c>.xlsb</c> main-part content type, spelled out here rather than taken from
    /// <see cref="MainPartContentTypes.BinaryWorkbook"/>. Every content type in this generator is
    /// its own copy on purpose: the committed bytes must not be a function of the production
    /// constant they are the test of, or a typo in that constant would rewrite the fixture to
    /// match itself. <c>The_binary_main_part_declares_the_content_type_FS_01_names</c> is what
    /// holds the two together.
    /// </summary>
    private const string BinaryWorkbookContentType =
        "application/vnd.ms-excel.sheet.binary.macroEnabled.main+xml";

    private const string WorksheetContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml";

    private const string ChartsheetContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.chartsheet+xml";

    private const string DialogSheetContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.dialogsheet+xml";

    private const string MacroSheetContentType = "application/vnd.ms-excel.macrosheet+xml";

    private const string SharedStringsContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sharedStrings+xml";

    private const string ThemeContentType = "application/vnd.openxmlformats-officedocument.theme+xml";

    /// <summary>DrawingML main — the <c>a:</c> namespace of a theme part (FS-01 §6.7.2, §6.4).</summary>
    private const string DrawingMl = "http://schemas.openxmlformats.org/drawingml/2006/main";

    /// <summary>
    /// The Excel 4.0 macro-sheet relationship type. Written in full because it is a Microsoft
    /// extension rather than one of the <c>officeDocument/2006/relationships/</c> suffixes.
    /// </summary>
    private const string XlMacrosheetRelationship =
        "http://schemas.microsoft.com/office/2006/relationships/xlMacrosheet";

    /// <summary>Every fixture this generator can produce.</summary>
    internal static IReadOnlyList<string> All =>
    [
        McAlternateContent,
        StrictNamespace,
        EncryptedCfb,
        LegacyXlsCfb,
        XlsbRefusal,
        WorkbookSheets,
        DefinedNamesPrint,
        WorksheetStream,
        RichTextEscapes,
        ConditionalFormattingBlocks,
        DetectOnlyParts,
        PlainExcelExitZero,
        MergedOverlap,
        PrintSettings,
    ];

    /// <summary>The sheets of <see cref="PrintSettings"/>, in workbook order.</summary>
    internal static IReadOnlyList<SheetSpec> PrintSettingsSheets =>
    [
        new(PrintSettingsFullSheet, null, "worksheet", WorksheetContentType, "worksheets/sheet1.xml"),
        new(PrintSettingsSparseSheet, null, "worksheet", WorksheetContentType, "worksheets/sheet2.xml"),
        new(PrintSettingsBareSheet, null, "worksheet", WorksheetContentType, "worksheets/sheet3.xml"),
    ];

    /// <summary>The sheets of <see cref="WorkbookSheets"/>, in the order the workbook declares them.</summary>
    /// <remarks>
    /// <c>Alpha</c> deliberately carries no <c>@state</c> at all, so the fixture exercises the
    /// schema default alongside all three spelled values.
    /// </remarks>
    internal static IReadOnlyList<SheetSpec> WorkbookSheetsSheets =>
    [
        new("Alpha", null, "worksheet", WorksheetContentType, "worksheets/sheet1.xml"),
        new("Beta", "hidden", "worksheet", WorksheetContentType, "worksheets/sheet2.xml"),
        new("Gamma", "veryHidden", "worksheet", WorksheetContentType, "worksheets/sheet3.xml"),
        new("Chart", "visible", "chartsheet", ChartsheetContentType, "chartsheets/sheet1.xml"),
        new("Dialog", "visible", "dialogsheet", DialogSheetContentType, "dialogsheets/sheet1.xml"),
        new("Macro4", "visible", XlMacrosheetRelationship, MacroSheetContentType, "macrosheets/sheet1.xml"),
    ];

    /// <summary>The sheets of <see cref="DefinedNamesPrint"/>, in workbook order.</summary>
    /// <remarks>
    /// Two of the three names cannot be written unquoted in a reference: <c>Data Sheet</c> holds a
    /// space, and <c>It's Here</c> holds the apostrophe that §4.6's <c>''</c> escape exists for.
    /// </remarks>
    internal static IReadOnlyList<SheetSpec> DefinedNamesPrintSheets =>
    [
        new("Sheet1", null, "worksheet", WorksheetContentType, "worksheets/sheet1.xml"),
        new("Data Sheet", null, "worksheet", WorksheetContentType, "worksheets/sheet2.xml"),
        new("It's Here", null, "worksheet", WorksheetContentType, "worksheets/sheet3.xml"),
    ];

    /// <summary>
    /// The defined names of <see cref="DefinedNamesPrint"/>, in document order. Six entries, each
    /// carrying one thing §4.6 states.
    /// </summary>
    internal static IReadOnlyList<NameSpec> DefinedNamesPrintNames =>
    [
        // A union of two rectangles: "union = multiple print areas, each paginated separately".
        new("_xlnm.Print_Area", 0, "Sheet1!$A$1:$F$40,Sheet1!$H$1:$M$40"),

        // "At most one row range and one column range, in either order" — rows first here.
        new("_xlnm.Print_Titles", 0, "Sheet1!$1:$2,Sheet1!$A:$B"),

        // A quoted sheet name, and the $-optional form on the second corner.
        new("_xlnm.Print_Area", 1, "'Data Sheet'!$B$2:D10"),

        // The other order, and the '' escape for an apostrophe inside a quoted name.
        new("_xlnm.Print_Titles", 2, "'It''s Here'!$A:$A,'It''s Here'!$3:$3"),

        // Not a literal reference union: W1023, ignored for print, still reported.
        new("Dynamic", null, "OFFSET(Sheet1!$A$1,0,0,10,3)"),

        // "_xlnm._FilterDatabase is recorded and ignored."
        new("_xlnm._FilterDatabase", 1, "'Data Sheet'!$B$2:$D$10"),
    ];

    /// <summary>The <c>a:majorFont</c> latin typeface of <see cref="RichTextEscapes"/>' theme.</summary>
    internal const string RichTextMajorLatin = "Cambria";

    /// <summary>The <c>a:minorFont</c> latin typeface of <see cref="RichTextEscapes"/>' theme.</summary>
    internal const string RichTextMinorLatin = "Calibri";

    /// <summary>
    /// The <c>a:accent1</c> slot of <see cref="RichTextEscapes"/>' theme — what <c>@theme="4"</c>
    /// resolves to through §6.7.2's dk/lt swap table.
    /// </summary>
    internal const string RichTextAccent1 = "4472C4";

    /// <summary>The <c>@rgb</c> the fully-propertied run carries.</summary>
    internal const string RichTextRunRgb = "FFCC0000";

    /// <summary>The <c>@rgb</c> the inline string's run carries.</summary>
    internal const string RichTextInlineRgb = "FF0000FF";

    /// <summary>
    /// The <c>rFont</c> the <see cref="RichTextScheme"/> run declares alongside its
    /// <c>scheme</c>. §6.4 has the scheme replace it, so a reader that keeps this instead has
    /// resolved nothing.
    /// </summary>
    internal const string RichTextOverriddenFont = "ShouldBeReplaced";

    /// <summary>The <c>sz</c> the fully-propertied run declares, in points.</summary>
    internal const double RichTextRunSizePt = 14.5;

    /// <summary>Case name — a plain <c>t</c> child: §5's "one run, no properties".</summary>
    internal const string RichTextPlain = "plain";

    /// <summary>Case name — <c>_xHHHH_</c> with upper-case hex digits.</summary>
    internal const string RichTextUpperHex = "upper-hex";

    /// <summary>Case name — <c>_xHHHH_</c> with lower-case hex digits, twice running.</summary>
    internal const string RichTextLowerHex = "lower-hex";

    /// <summary>Case name — <c>_x005F_x0041_</c>: the literal-escape interplay §5 spells out.</summary>
    internal const string RichTextLiteralEscape = "literal-escape";

    /// <summary>Case name — an escaped underscore followed by a real escape.</summary>
    internal const string RichTextLiteralThenEscape = "literal-then-escape";

    /// <summary>Case name — four shapes that look like escapes and are not.</summary>
    internal const string RichTextNotAnEscape = "not-an-escape";

    /// <summary>Case name — <c>xml:space="preserve"</c> with leading and trailing spaces.</summary>
    internal const string RichTextPreserve = "space-preserve";

    /// <summary>Case name — an all-whitespace <c>t</c> with no <c>xml:space</c>.</summary>
    internal const string RichTextNoPreserve = "space-default";

    /// <summary>Case name — two runs, the first carrying every §5 run property.</summary>
    internal const string RichTextRuns = "runs";

    /// <summary>Case name — <c>scheme val="minor"</c> plus a themed colour.</summary>
    internal const string RichTextScheme = "scheme";

    /// <summary>Case name — all four legacy run properties, switched on.</summary>
    internal const string RichTextLegacyOn = "legacy-on";

    /// <summary>Case name — legacy run properties switched explicitly off.</summary>
    internal const string RichTextLegacyOff = "legacy-off";

    /// <summary>Case name — <c>u val="wavy"</c>: outside the enumeration.</summary>
    internal const string RichTextUnknownUnderline = "unknown-underline";

    /// <summary>Case name — an <c>rPh</c> phonetic run whose <c>t</c> must not be folded in.</summary>
    internal const string RichTextPhonetic = "phonetic";

    /// <summary>Case name — <c>&lt;si&gt;&lt;/si&gt;</c>: open, closed, and holding nothing.</summary>
    internal const string RichTextEmptyOpen = "empty-open";

    /// <summary>Case name — <c>&lt;si/&gt;</c>: the self-closing form of the same thing.</summary>
    internal const string RichTextEmptyClosed = "empty-closed";

    /// <summary>
    /// The <c>si</c> entries of <see cref="RichTextEscapes"/>, in document order. Each element is
    /// written verbatim into <c>sharedStrings.xml</c>, and the expected runs are what FS-01 §5's
    /// rules produce from it — computed by hand from the section's text and restated in the
    /// fixture's <c>README.md</c>, so the assertions are double entry rather than a tautology.
    /// </summary>
    internal static IReadOnlyList<StringSpec> RichTextStrings { get; } =
    [
        new(RichTextPlain, "<si><t>plain</t></si>", ["plain"]),
        new(RichTextUpperHex, "<si><t>_x0041_lpha</t></si>", ["Alpha"]),

        // Two escapes running, both spelled with lower-case hex digits: 004A = 'J', 00E9 = 'e'
        // with an acute accent. The expectation is written as the character itself, the way the
        // rest of the repo writes non-ASCII in a string literal — the file is UTF-8 without a BOM
        // and the format gate keeps it that way.
        new(RichTextLowerHex, "<si><t>_x004a__x00e9_</t></si>", ["Jé"]),

        // §5: "_x005F_ decodes to _ first-match, left-to-right in a single pass". The residue
        // x0041_ then cannot start an escape, so the seven characters _x0041_ come back.
        new(RichTextLiteralEscape, "<si><t>_x005F_x0041_</t></si>", ["_x0041_"]),

        // The same escape immediately followed by a real one: _ then A.
        new(RichTextLiteralThenEscape, "<si><t>_x005F__x0041_</t></si>", ["_A"]),

        // Four near-misses, all literal: non-hex digits, two digits instead of four, an
        // upper-case X (ST_Xstring's escape is written with a lower-case x), and a truncated tail.
        new(RichTextNotAnEscape, "<si><t>_xZZZZ_ _x12_ _X0041_ _x00</t></si>", ["_xZZZZ_ _x12_ _X0041_ _x00"]),

        new(
            RichTextPreserve,
            """<si><t xml:space="preserve">  padded  </t></si>""",
            ["  padded  "]),

        // No xml:space, and nothing but whitespace: XmlReader reports it as Whitespace rather
        // than SignificantWhitespace and the text is empty. FS-01 OPEN-24 records the reading.
        new(RichTextNoPreserve, "<si><t>   </t></si>", [""]),

        new(
            RichTextRuns,
            $"""<si><r><rPr><rFont val="Consolas"/><sz val="14.5"/><b/><i val="1"/><u val="double"/><strike/><vertAlign val="superscript"/><color rgb="{RichTextRunRgb}"/></rPr><t>Loud</t></r><r><t xml:space="preserve"> and quiet</t></r></si>""",
            ["Loud", " and quiet"]),

        new(
            RichTextScheme,
            $"""<si><r><rPr><rFont val="{RichTextOverriddenFont}"/><scheme val="minor"/><color theme="4"/></rPr><t>Themed</t></r></si>""",
            ["Themed"]),

        // b is present so the run has a modelled property too — otherwise "carries legacy
        // properties" and "carries properties at all" could not be told apart.
        new(
            RichTextLegacyOn,
            """<si><r><rPr><b/><outline/><shadow val="1"/><condense val="true"/><extend/></rPr><t>Legacy</t></r></si>""",
            ["Legacy"]),

        new(
            RichTextLegacyOff,
            """<si><r><rPr><i/><outline val="0"/><shadow val="false"/><condense val="0"/><extend val="0"/></rPr><t>NotLegacy</t></r></si>""",
            ["NotLegacy"]),

        new(
            RichTextUnknownUnderline,
            """<si><r><rPr><u val="wavy"/></rPr><t>Wavy</t></r></si>""",
            ["Wavy"]),

        // The tripwire: rPh holds a t of its own, and phoneticPr follows the runs. A reader that
        // matched t by name at any depth would splice "furigana" into the string.
        new(
            RichTextPhonetic,
            """<si><r><t>_x6F22__x5B57_</t></r><rPh sb="0" eb="2"><t>furigana</t></rPh><phoneticPr fontId="1" type="Hiragana"/></si>""",
            ["漢字"]),

        new(RichTextEmptyOpen, "<si></si>", [""]),
        new(RichTextEmptyClosed, "<si/>", [""]),
    ];

    /// <summary>
    /// The <c>is</c> element of <see cref="RichTextEscapes"/>' one inline-string cell — the same
    /// content model as a <c>si</c>, read by the same reader (§5), carrying an escape, a preserved
    /// trailing space, run properties and an <c>rPh</c> tripwire in one element.
    /// </summary>
    internal static StringSpec RichTextInline { get; } = new(
        "inline",
        $"""<is><r><rPr><b/><u/><color rgb="{RichTextInlineRgb}"/></rPr><t xml:space="preserve">in _x006C_ine </t></r><r><t>_x005F_x0042_</t></r><rPh sb="0" eb="1"><t>ignored</t></rPh></is>""",
        ["in line ", "_x0042_"]);

    /// <summary>The bytes of one fixture's <c>input.xlsx</c>.</summary>
    /// <param name="fixture">One of the constants on this type.</param>
    /// <returns>The file's bytes.</returns>
    internal static byte[] Build(string fixture) => fixture switch
    {
        McAlternateContent => BuildPackage(TransitionalMain, AlternateContentSheet()),
        StrictNamespace => BuildPackage(StrictSpreadsheetMl, BenignSheet(TransitionalMain)),
        EncryptedCfb => BuildCompoundFile("EncryptedPackage"),
        LegacyXlsCfb => BuildCompoundFile("Workbook"),
        XlsbRefusal => BuildBinaryWorkbookPackage(),
        WorkbookSheets => BuildWorkbook(
            WorkbookSheetsSheets,
            [],
            """<workbookPr date1904="1"/>""",
            """<calcPr calcId="191029" calcMode="manual" fullCalcOnLoad="1"/>"""),
        DefinedNamesPrint => BuildWorkbook(DefinedNamesPrintSheets, DefinedNamesPrintNames, string.Empty, string.Empty),
        WorksheetStream => BuildWorksheetStream(),
        RichTextEscapes => BuildRichText(),
        ConditionalFormattingBlocks => BuildConditionalFormatting(),
        DetectOnlyParts => BuildDetectOnlyParts(),
        PlainExcelExitZero => BuildPlainExcelExitZero(),
        MergedOverlap => BuildPackage(TransitionalMain, MergedOverlapSheetXml()),
        PrintSettings => BuildWorkbook(PrintSettingsSheets, PrintSettingsSheetXml),
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown PARSE fixture."),
    };

    /// <summary>The index of one <see cref="RichTextStrings"/> entry, by name.</summary>
    /// <param name="name">One of the <c>RichText*</c> name constants.</param>
    /// <returns>The entry's <c>si</c> index in the generated table.</returns>
    /// <exception cref="ArgumentOutOfRangeException">No entry carries that name.</exception>
    /// <remarks>
    /// Looked up rather than hard-coded so a case inserted in the middle of the table cannot
    /// silently re-point the assertions that follow it.
    /// </remarks>
    internal static int RichTextIndexOf(string name)
    {
        for (int index = 0; index < RichTextStrings.Count; index++)
        {
            if (string.Equals(RichTextStrings[index].Name, name, StringComparison.Ordinal))
            {
                return index;
            }
        }

        throw new ArgumentOutOfRangeException(nameof(name), name, "Unknown rich-text fixture case.");
    }

    /// <summary>One <c>sheets/sheet</c> entry of a generated fixture, and the part behind it.</summary>
    /// <param name="Name">The <c>@name</c>.</param>
    /// <param name="State">The <c>@state</c> as the schema spells it, or null to omit the attribute.</param>
    /// <param name="Relationship">
    /// The relationship type — a suffix of the <c>officeDocument/2006/relationships/</c> prefix, or
    /// a full URI for the Microsoft macro-sheet extension.
    /// </param>
    /// <param name="ContentType">The <c>[Content_Types].xml</c> override for the part.</param>
    /// <param name="Target">The part's location, relative to <c>xl/</c>.</param>
    internal sealed record SheetSpec(
        string Name,
        string? State,
        string Relationship,
        string ContentType,
        string Target);

    /// <summary>One <c>definedNames/definedName</c> entry of a generated fixture.</summary>
    /// <param name="Name">The <c>@name</c>.</param>
    /// <param name="LocalSheetId">The <c>@localSheetId</c>, or null to leave the name workbook-scoped.</param>
    /// <param name="Text">The element's text content — the reference union under test.</param>
    internal sealed record NameSpec(string Name, int? LocalSheetId, string Text);

    /// <summary>One string of <see cref="RichTextEscapes"/>: the markup, and what §5 makes of it.</summary>
    /// <param name="Name">The case's name, for <see cref="RichTextIndexOf(string)"/>.</param>
    /// <param name="Element">
    /// The whole <c>si</c> or <c>is</c> element, written verbatim. Spelled out rather than
    /// templated, because half of these cases are about the exact characters between the tags.
    /// </param>
    /// <param name="ExpectedRuns">
    /// The decoded text of each run, in order — computed by hand from FS-01 §5 and restated in the
    /// fixture's README.
    /// </param>
    internal sealed record StringSpec(string Name, string Element, IReadOnlyList<string> ExpectedRuns);

    /// <summary>
    /// A package whose <c>workbook.xml</c> is the thing under test: an arbitrary sheet list, an
    /// arbitrary defined-name list, and the two optional property elements FS-01 reads.
    /// </summary>
    /// <remarks>
    /// The sheet parts themselves are stubs. Both fixtures built this way are about
    /// <c>workbook.xml</c>: the kind of a sheet comes from the part's declared content type and the
    /// parts are never followed at M1, so putting content in them would only invite an assertion
    /// that is really about a reader that does not exist yet.
    /// </remarks>
    private static byte[] BuildWorkbook(
        IReadOnlyList<SheetSpec> sheets,
        IReadOnlyList<NameSpec> names,
        string workbookProperties,
        string calculationProperties)
    {
        var entries = new List<ZipEntrySpec>
        {
            ZipEntrySpec.Text("[Content_Types].xml", WorkbookContentTypes(sheets)),
            ZipEntrySpec.Text("_rels/.rels", PackageRels()),
            ZipEntrySpec.Text(
                "xl/workbook.xml",
                SheetListWorkbook(sheets, names, workbookProperties, calculationProperties)),
            ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", SheetListWorkbookRels(sheets)),
        };

        foreach (SheetSpec sheet in sheets)
        {
            entries.Add(ZipEntrySpec.Text("xl/" + sheet.Target, SheetStub(sheet)));
        }

        return ZipBuilder.BuildStored(entries);
    }

    /// <summary>
    /// The same package with real worksheet bodies rather than stubs, for a fixture whose subject
    /// is a worksheet element the sheet list only has to reach.
    /// </summary>
    /// <param name="sheets">The sheet list.</param>
    /// <param name="body">The <c>worksheet</c> element's children for one sheet.</param>
    /// <returns>The file's bytes.</returns>
    private static byte[] BuildWorkbook(IReadOnlyList<SheetSpec> sheets, Func<SheetSpec, string> body)
    {
        var entries = new List<ZipEntrySpec>
        {
            ZipEntrySpec.Text("[Content_Types].xml", WorkbookContentTypes(sheets)),
            ZipEntrySpec.Text("_rels/.rels", PackageRels()),
            ZipEntrySpec.Text("xl/workbook.xml", SheetListWorkbook(sheets, [], string.Empty, string.Empty)),
            ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", SheetListWorkbookRels(sheets)),
        };

        foreach (SheetSpec sheet in sheets)
        {
            entries.Add(ZipEntrySpec.Text(
                "xl/" + sheet.Target,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="{TransitionalMain}" xmlns:r="{OfficeDocumentRelationships}">{body(sheet)}</worksheet>""")));
        }

        return ZipBuilder.BuildStored(entries);
    }

    private static string WorkbookContentTypes(IReadOnlyList<SheetSpec> sheets)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<Types xmlns="{ContentTypesNamespace}">""");
        xml.Append(
            """<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>""");
        xml.Append("""<Default Extension="xml" ContentType="application/xml"/>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<Override PartName="/xl/workbook.xml" ContentType="{WorkbookContentType}"/>""");
        foreach (SheetSpec sheet in sheets)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<Override PartName="/xl/{sheet.Target}" ContentType="{sheet.ContentType}"/>""");
        }

        xml.Append("</Types>");
        return xml.ToString();
    }

    private static string SheetListWorkbook(
        IReadOnlyList<SheetSpec> sheets,
        IReadOnlyList<NameSpec> names,
        string workbookProperties,
        string calculationProperties)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<workbook xmlns="{TransitionalMain}" xmlns:r="{OfficeDocumentRelationships}">""");
        xml.Append(workbookProperties);
        xml.Append("<sheets>");
        for (int index = 0; index < sheets.Count; index++)
        {
            SheetSpec sheet = sheets[index];
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<sheet name="{Xml(sheet.Name)}" sheetId="{index + 1}" """);
            if (sheet.State is not null)
            {
                xml.Append(CultureInfo.InvariantCulture, $"""state="{sheet.State}" """);
            }

            xml.Append(CultureInfo.InvariantCulture, $"""r:id="{RelationshipId(index)}"/>""");
        }

        xml.Append("</sheets>");

        // Schema order: definedNames sits between sheets and calcPr, which is also the order a
        // producer writes them in — the reader must not depend on it, and it is written correctly
        // here so that the fixture is a workbook rather than a probe of the reader's tolerance.
        if (names.Count > 0)
        {
            xml.Append("<definedNames>");
            foreach (NameSpec name in names)
            {
                xml.Append(CultureInfo.InvariantCulture, $"""<definedName name="{Xml(name.Name)}" """);
                if (name.LocalSheetId is int localSheetId)
                {
                    xml.Append(CultureInfo.InvariantCulture, $"""localSheetId="{localSheetId}" """);
                }

                // The attribute chunks above each carry their trailing space, so the last one
                // leaves one before the '>'. Trim it, so the committed bytes read like a producer
                // wrote them and a reviewer diffing them is not distracted.
                xml.Length -= 1;
                xml.Append(CultureInfo.InvariantCulture, $">{Xml(name.Text)}</definedName>");
            }

            xml.Append("</definedNames>");
        }

        xml.Append(calculationProperties);
        xml.Append("</workbook>");
        return xml.ToString();
    }

    private static string SheetListWorkbookRels(IReadOnlyList<SheetSpec> sheets)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<Relationships xmlns="{PackageRelationshipsNamespace}">""");
        for (int index = 0; index < sheets.Count; index++)
        {
            SheetSpec sheet = sheets[index];
            string type = sheet.Relationship.Contains("://", StringComparison.Ordinal)
                ? sheet.Relationship
                : OfficeDocumentRelationships + "/" + sheet.Relationship;
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<Relationship Id="{RelationshipId(index)}" Type="{type}" Target="{sheet.Target}"/>""");
        }

        xml.Append("</Relationships>");
        return xml.ToString();
    }

    private static string RelationshipId(int index) =>
        string.Create(CultureInfo.InvariantCulture, $"rId{index + 1}");

    /// <summary>
    /// Escapes a spec string for an attribute value or element content. Nothing in today's specs
    /// needs it — the committed bytes are unchanged by this — but a future spec containing
    /// <c>&amp;</c>, <c>&lt;</c> or <c>"</c> would otherwise generate malformed XML, and the
    /// failure would surface as a parse error blamed on the fixture rather than on the generator.
    /// </summary>
    private static string Xml(string value) => value
        .Replace("&", "&amp;", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal)
        .Replace("\"", "&quot;", StringComparison.Ordinal);

    /// <summary>
    /// The smallest body ECMA-376 lets each sheet root carry, plus the one element the chart sheet
    /// keeps for shape (remarks). Not one template for all three:
    /// <c>CT_Worksheet</c> requires a <c>sheetData</c>, <c>CT_DialogSheet</c> requires nothing, and
    /// <c>CT_SheetViews</c> requires at least one <c>sheetView</c> — so the
    /// <c>&lt;sheetViews/&gt;</c> these stubs used to share was invalid in every one of them and
    /// was, measured, enough on its own to stop desktop Excel opening either fixture that uses it
    /// (the unpublished oracle-probe record RE-141-fixture-refusals §§3–4).
    /// </summary>
    /// <remarks>
    /// A chart sheet is the one root whose minimum a stub cannot meet: <c>CT_Chartsheet</c> requires
    /// a <c>drawing</c>, which means a drawing part and a chart part, which is a chart — the thing a
    /// stub is not. So <c>PARSE/workbook-sheets</c> declares the resulting refusal in its README
    /// rather than growing a chart it never reads. The <c>sheetViews</c> the chartsheet stub still
    /// carries is shape, not verdict: measured, a bare <c>&lt;chartsheet/&gt;</c> refuses identically
    /// (same §4).
    /// </remarks>
    private static string SheetStub(SheetSpec sheet)
    {
        string body = sheet.ContentType switch
        {
            ChartsheetContentType =>
                $"""<chartsheet xmlns="{TransitionalMain}"><sheetViews><sheetView workbookViewId="0"/></sheetViews></chartsheet>""",
            DialogSheetContentType => $"""<dialogsheet xmlns="{TransitionalMain}"/>""",
            _ => $"""<worksheet xmlns="{TransitionalMain}"><sheetData/></worksheet>""",
        };

        return string.Create(
            CultureInfo.InvariantCulture,
            $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>{body}""");
    }

    /// <summary>
    /// The FS-01 §3 fixture: one worksheet carrying every element the streamed pass owns, plus the
    /// two relationships §3's last two rows ask to be recorded.
    /// </summary>
    /// <remarks>
    /// <para>The <c>sheetData</c> is deliberately not in order. Document order is rows
    /// <c>1</c>, implicit, <c>4</c>, <c>3</c>, <c>9</c>, so one pass exercises all four of §3's
    /// index rules against each other: an explicit <c>@r</c>, an omitted one resolving to
    /// "previous row + 1" (row 2, with both its cells omitting <c>@r</c> too), a row whose cells
    /// arrive <c>C, A, B</c>, and a row lower than a preceding one. Only the last two are §3's
    /// out-of-order case, and the fixture's point is that they raise <b>one</b> W1030 for the
    /// sheet while the implicit-<c>@r</c> row beside them raises none.</para>
    /// <para><c>XFE9</c> is column 16 385 — one past <c>XFD</c> — so it is §4.2's
    /// "outside these limits" case and the only cell the sheet loses (W1016). It sits in the same
    /// row as a cell that is fine, so the assertion can tell "the cell was skipped" from "the row
    /// was".</para>
    /// <para>Three elements a sibling module owns are present and must be passed over untouched:
    /// <c>mergeCells</c>, <c>pageMargins</c> and <c>pageSetup</c>. Their children carry no
    /// spreadsheet-namespace name the pass matches, so a reader that walked into them instead of
    /// consuming them would still parse — which is exactly why the fixture holds a
    /// <c>mergeCell</c>: the merge list must come back empty, not "empty because nothing looked".</para>
    /// </remarks>
    private static byte[] BuildWorksheetStream()
    {
        const string drawingContentType = "application/vnd.openxmlformats-officedocument.drawing+xml";
        const string vmlContentType = "application/vnd.openxmlformats-officedocument.vmlDrawing";

        string contentTypes = string.Create(
            CultureInfo.InvariantCulture,
            $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="{ContentTypesNamespace}"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Default Extension="vml" ContentType="{vmlContentType}"/><Override PartName="/xl/workbook.xml" ContentType="{WorkbookContentType}"/><Override PartName="/{WorksheetStreamPart}" ContentType="{WorksheetContentType}"/><Override PartName="/{WorksheetStreamDrawingPart}" ContentType="{drawingContentType}"/></Types>""");

        string workbook = string.Create(
            CultureInfo.InvariantCulture,
            $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="{TransitionalMain}" xmlns:r="{OfficeDocumentRelationships}"><sheets><sheet name="{WorksheetStreamSheet}" sheetId="1" r:id="rId1"/></sheets></workbook>""");

        string sheetRels = string.Create(
            CultureInfo.InvariantCulture,
            $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="{PackageRelationshipsNamespace}"><Relationship Id="{WorksheetStreamDrawingId}" Type="{OfficeDocumentRelationships}/drawing" Target="../drawings/drawing1.xml"/><Relationship Id="{WorksheetStreamLegacyDrawingId}" Type="{OfficeDocumentRelationships}/vmlDrawing" Target="../drawings/vmlDrawing1.vml"/></Relationships>""");

        // A well-formed but empty DrawingML part: the fixture is about the r:id being recorded and
        // resolving to a part the package really holds, not about anchors (FS-03 §14 owns those).
        const string drawing =
            """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><xdr:wsDr xmlns:xdr="http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing"/>""";

        // VML is not XML-with-a-schema Rendlio reads; it is a detect-only part (§2.2), so the
        // bytes only have to exist and be addressable.
        const string vml = """<xml xmlns:v="urn:schemas-microsoft-com:vml"><v:shape/></xml>""";

        return ZipBuilder.BuildStored(
        [
            ZipEntrySpec.Text("[Content_Types].xml", contentTypes),
            ZipEntrySpec.Text("_rels/.rels", PackageRels()),
            ZipEntrySpec.Text("xl/workbook.xml", workbook),
            ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", WorkbookRels()),
            ZipEntrySpec.Text(WorksheetStreamPart, WorksheetStreamSheetXml()),
            ZipEntrySpec.Text("xl/worksheets/_rels/sheet1.xml.rels", sheetRels),
            ZipEntrySpec.Text(WorksheetStreamDrawingPart, drawing),
            ZipEntrySpec.Text(WorksheetStreamLegacyDrawingPart, vml),
        ]);
    }

    private static string WorksheetStreamSheetXml()
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<worksheet xmlns="{TransitionalMain}" xmlns:r="{OfficeDocumentRelationships}">""");

        // §3: tabColor is read and ignored; pageSetUpPr/@fitToPage is stored for the print module.
        xml.Append("""<sheetPr><tabColor rgb="FFFF0000"/><pageSetUpPr fitToPage="1"/></sheetPr>""");

        // §3: ignored outright. It disagrees with the cells on purpose — a reader that trusted it
        // would compute a used range of 16 384 × 9 instead of 4 × 9.
        xml.Append("""<dimension ref="A1:XFD9"/>""");

        // §3: sheetView/@rightToLeft only; @tabSelected and @zoomScale must not survive anywhere.
        xml.Append("""<sheetViews><sheetView rightToLeft="1" tabSelected="1" zoomScale="120" workbookViewId="0"/></sheetViews>""");
        xml.Append(
            """<sheetFormatPr defaultRowHeight="15.75" customHeight="1" baseColWidth="10" defaultColWidth="12.5"/>""");

        // Two spans, so the list is order-bearing: a multi-column one carrying every optional
        // attribute, and a bare hidden single column whose width and style stay null.
        xml.Append("<cols>");
        xml.Append("""<col min="1" max="2" width="20.25" customWidth="1" style="3" outlineLevel="1"/>""");
        xml.Append("""<col min="4" max="4" hidden="1"/>""");
        xml.Append("</cols>");

        xml.Append("<sheetData>");

        // Ordered and explicit: the control.
        xml.Append("""<row r="1"><c r="A1"><v>11</v></c><c r="B1"><v>12</v></c></row>""");

        // Every index implicit — row 2 from "previous row + 1", A2/B2 from "previous cell + 1".
        // §3: never warned about.
        xml.Append("""<row hidden="1"><c><v>21</v></c><c><v>22</v></c></row>""");

        // Cells emitted C, A, B, on a row carrying every optional row attribute.
        xml.Append(
            """<row r="4" ht="24.5" customHeight="1" s="7" customFormat="1" outlineLevel="2"><c r="C4" s="5"><v>43</v></c><c r="A4"><v>41</v></c><c r="B4"><v>42</v></c></row>""");

        // A row lower than a preceding one.
        xml.Append("""<row r="3"><c r="A3"><f>SUM(A1:A2)</f><v>32</v></c></row>""");

        // XFE is column 16 385: §4.2's "outside these limits", W1016, cell skipped. D9 beside it
        // is fine, so the row survives.
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<row r="9"><c r="{WorksheetStreamOutOfLimitsRef}"><v>99</v></c><c r="D9"><v>49</v></c></row>""");
        xml.Append("</sheetData>");

        // Owned by sibling modules: recognised, consumed whole, and parsed by nobody yet.
        xml.Append("""<mergeCells count="1"><mergeCell ref="A1:B1"/></mergeCells>""");
        xml.Append("""<pageMargins left="0.7" right="0.7" top="0.75" bottom="0.75" header="0.3" footer="0.3"/>""");
        xml.Append("""<pageSetup orientation="landscape" paperSize="9"/>""");

        // §3's last two rows: "drawing/legacyDrawing (r:id recorded)".
        xml.Append(CultureInfo.InvariantCulture, $"""<drawing r:id="{WorksheetStreamDrawingId}"/>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<legacyDrawing r:id="{WorksheetStreamLegacyDrawingId}"/>""");
        xml.Append("</worksheet>");
        return xml.ToString();
    }

    /// <summary>
    /// The <see cref="RichTextEscapes"/> package: workbook, one worksheet, the shared-string table
    /// under test, and a theme so the <c>scheme</c> and <c>@theme</c> run properties have something
    /// to resolve against.
    /// </summary>
    private static byte[] BuildRichText() => ZipBuilder.BuildStored(
    [
        ZipEntrySpec.Text(
            "[Content_Types].xml",
            TestPackage.ContentTypes(
                ("/xl/workbook.xml", WorkbookContentType),
                ("/xl/worksheets/sheet1.xml", WorksheetContentType),
                ("/xl/sharedStrings.xml", SharedStringsContentType),
                ("/xl/theme/theme1.xml", ThemeContentType))),
        ZipEntrySpec.Text("_rels/.rels", PackageRels()),
        ZipEntrySpec.Text("xl/workbook.xml", Workbook(TransitionalMain)),
        ZipEntrySpec.Text(
            "xl/_rels/workbook.xml.rels",
            TestPackage.Rels(
                Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml"),
                Rel.Office("rId2", "sharedStrings", "sharedStrings.xml"),
                Rel.Office("rId3", "theme", "theme/theme1.xml"))),
        ZipEntrySpec.Text("xl/worksheets/sheet1.xml", RichTextSheet()),
        ZipEntrySpec.Text("xl/sharedStrings.xml", SharedStrings()),
        ZipEntrySpec.Text("xl/theme/theme1.xml", RichTextTheme()),
    ]);

    /// <summary>
    /// The shared-string table. <c>@count</c> and <c>@uniqueCount</c> are written
    /// <b>deliberately wrong</b>: §3 says both are ignored and the actual count is used, so a
    /// fixture that declared them correctly could not tell a reader that trusts them from one that
    /// does not.
    /// </summary>
    private static string SharedStrings()
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<sst xmlns="{TransitionalMain}" count="3" uniqueCount="2">""");
        foreach (StringSpec entry in RichTextStrings)
        {
            xml.Append(entry.Element);
        }

        xml.Append("</sst>");
        return xml.ToString();
    }

    /// <summary>
    /// The worksheet of <see cref="RichTextEscapes"/>: three <c>t="s"</c> cells so the table has
    /// consumers for §4.3's front to find, and one <c>t="inlineStr"</c> cell carrying
    /// <see cref="RichTextInline"/>.
    /// </summary>
    private static string RichTextSheet()
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<worksheet xmlns="{TransitionalMain}"><sheetData>""");
        xml.Append("""<row r="1">""");
        string[] referenced = [RichTextPlain, RichTextLiteralEscape, RichTextRuns];
        for (int column = 0; column < referenced.Length; column++)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<c r="{(char)('A' + column)}1" t="s"><v>{RichTextIndexOf(referenced[column])}</v></c>""");
        }

        xml.Append("</row>");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<row r="2"><c r="B2" t="inlineStr">{RichTextInline.Element}</c></row>""");
        xml.Append("</sheetData></worksheet>");
        return xml.ToString();
    }

    /// <summary>
    /// A minimal theme: §6.7.2's twelve <c>a:clrScheme</c> slots and §6.4's two latin typefaces.
    /// Only <c>accent1</c> and the <c>a:minorFont</c> face are read by this fixture; the other
    /// eleven slots are declared because <c>CT_ColorScheme</c> requires all twelve, and their
    /// values are distinct so a wrong-slot read is visible rather than a coincidence.
    /// </summary>
    /// <remarks>
    /// Minimal but <b>schema-complete</b>, which the first cut of this part was not:
    /// <c>CT_FontCollection</c> requires <c>a:ea</c> and <c>a:cs</c> beside <c>a:latin</c>, and
    /// <c>CT_BaseStyles</c> requires an <c>a:fmtScheme</c> after the two schemes. Nothing here
    /// reads either — <c>ThemeReader</c> takes the latin faces only, and FS-01 states no reading
    /// for <c>a:fmtScheme</c> at all — but desktop Excel 16.0.20326 refuses to load the workbook
    /// when <em>either</em> is absent, each independently of the other, and that is what put this
    /// fixture's <c>spec/excel-verdicts.json</c> row on <c>refuses-undeclared</c> the day it
    /// landed. Both omissions were bisected against Excel one at a time; see the fixture's
    /// README §"Ground truth".
    /// </remarks>
    private static string RichTextTheme()
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<a:theme xmlns:a="{DrawingMl}" name="RendlioRichTextFixture">""");
        xml.Append("""<a:themeElements><a:clrScheme name="RendlioRichTextFixture">""");
        foreach ((string slot, string rgb) in RichTextThemeSlots)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<a:{slot}><a:srgbClr val="{rgb}"/></a:{slot}>""");
        }

        xml.Append("</a:clrScheme>");
        xml.Append("""<a:fontScheme name="RendlioRichTextFixture">""");

        // ST_TextTypeface is an xsd:string, so typeface="" is legal markup for "no face here".
        // FS-01 §6.4 states no reading for it — it gives the scheme/major/minor *latin* rule and
        // defers the east-asian and complex-script faces to the text module at shaping time (M5) —
        // so leaving both empty keeps the two latin faces the only ones this part names.
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<a:majorFont><a:latin typeface="{RichTextMajorLatin}"/><a:ea typeface=""/><a:cs typeface=""/></a:majorFont>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<a:minorFont><a:latin typeface="{RichTextMinorLatin}"/><a:ea typeface=""/><a:cs typeface=""/></a:minorFont>""");
        xml.Append("</a:fontScheme>");
        xml.Append(RichTextFormatScheme());
        xml.Append("</a:themeElements></a:theme>");
        return xml.ToString();
    }

    /// <summary>
    /// The <c>a:fmtScheme</c> <c>CT_BaseStyles</c> requires: four style lists, each with the three
    /// entries <c>CT_StyleMatrix</c>'s minimum states, every one of them the same placeholder
    /// (<c>phClr</c>) fill. The fixture reads none of it and the values carry no meaning — the
    /// element is here because the workbook does not load without it.
    /// </summary>
    private static string RichTextFormatScheme()
    {
        const string fill = """<a:solidFill><a:schemeClr val="phClr"/></a:solidFill>""";
        const string line = $"<a:ln>{fill}</a:ln>";
        const string effect = "<a:effectStyle><a:effectLst/></a:effectStyle>";

        return """<a:fmtScheme name="RendlioRichTextFixture">"""
            + $"<a:fillStyleLst>{fill}{fill}{fill}</a:fillStyleLst>"
            + $"<a:lnStyleLst>{line}{line}{line}</a:lnStyleLst>"
            + $"<a:effectStyleLst>{effect}{effect}{effect}</a:effectStyleLst>"
            + $"<a:bgFillStyleLst>{fill}{fill}{fill}</a:bgFillStyleLst>"
            + "</a:fmtScheme>";
    }

    /// <summary>
    /// The theme slots <see cref="RichTextEscapes"/> declares, in theme order. Every value is
    /// distinct, so a reader that resolved <c>@theme="4"</c> to the wrong slot cannot pass.
    /// </summary>
    private static IReadOnlyList<(string Slot, string Rgb)> RichTextThemeSlots =>
    [
        ("dk1", "010101"),
        ("lt1", "020202"),
        ("dk2", "030303"),
        ("lt2", "040404"),
        ("accent1", RichTextAccent1),
        ("accent2", "060606"),
        ("accent3", "070707"),
        ("accent4", "080808"),
        ("accent5", "090909"),
        ("accent6", "0A0A0A"),
        ("hlink", "0B0B0B"),
        ("folHlink", "0C0C0C"),
    ];

    /// <summary>
    /// The FS-04 §1–§2 fixture: one worksheet whose four <c>conditionalFormatting</c> blocks and
    /// one <c>extLst</c> carry every shape §1 names, plus the theme part §1's last bullet needs
    /// ("all <c>color</c> elements … resolved to sRGB RGBA … per FS-01 before this module runs").
    /// </summary>
    /// <remarks>
    /// <para>Deliberately a <b>faithful</b> document: every rule here is representable, so the
    /// read must produce no warning and no deviation entry at all. "Faithful model building is
    /// not a deviation" is a claim about the reader, and a fixture that also carried malformed
    /// markup could not make it — the drop and W2010 paths are unit-tested instead.</para>
    /// <para>The four blocks each carry one job. Block 1 (<c>A1:B10 D2:D20</c>, two ranges) holds
    /// the six <c>cellIs</c> rules that span §5.1's operand grammar, a three-stop
    /// <c>colorScale</c> reaching all three rungs of §6.7's colour ladder, and an
    /// <c>iconSet</c> with every attribute stated — and its priorities are deliberately
    /// <b>not</b> ascending, because §3 step 2's sort is the CF module's and this reader must
    /// record document order. Block 2 (<c>C1:C10</c>) is the classic <c>dataBar</c> with
    /// <c>@minLength</c>, <c>@maxLength</c> and <c>@showValue</c> all omitted, so the parse has to
    /// produce §1's 10/90/1 — and the x14 twin below states <c>minLength="0"</c> and omits
    /// <c>@maxLength</c>, which is the exact shape that would overwrite them if the merge
    /// happened here. Block 3 (<c>F1:F18</c>) is one minimal rule per <c>ST_CfType</c>, so all
    /// eighteen round-trip the enum in one read. Block 4 (<c>H1:H5</c>) states the attributes the
    /// other blocks leave defaulted, and adds the two <c>formula</c> cfvos §4 splits by whether
    /// <c>@val</c> is a bare numeric literal.</para>
    /// <para>The <c>extLst</c> holds two x14 entries, so the carrier's unread-content flag is
    /// pinned both ways: a <c>x14:dataBar</c> whose every listed attribute and colour §1 reads,
    /// and an <c>x14:iconSet</c> with a <c>x14:cfIcon</c>, which §1 does not read at all and
    /// which FS-04's W2507 is for.</para>
    /// </remarks>
    private static byte[] BuildConditionalFormatting()
    {
        const string themeContentType = "application/vnd.openxmlformats-officedocument.theme+xml";
        const string stylesContentType =
            "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml";

        string contentTypes = string.Create(
            CultureInfo.InvariantCulture,
            $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="{ContentTypesNamespace}"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="{WorkbookContentType}"/><Override PartName="/{CfPart}" ContentType="{WorksheetContentType}"/><Override PartName="/{CfStylesPart}" ContentType="{stylesContentType}"/><Override PartName="/{CfThemePart}" ContentType="{themeContentType}"/></Types>""");

        string workbook = string.Create(
            CultureInfo.InvariantCulture,
            $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="{TransitionalMain}" xmlns:r="{OfficeDocumentRelationships}"><sheets><sheet name="{CfSheet}" sheetId="1" r:id="rId1"/></sheets></workbook>""");

        string workbookRels = string.Create(
            CultureInfo.InvariantCulture,
            $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="{PackageRelationshipsNamespace}"><Relationship Id="rId1" Type="{OfficeDocumentRelationships}/worksheet" Target="worksheets/sheet1.xml"/><Relationship Id="rId2" Type="{OfficeDocumentRelationships}/styles" Target="styles.xml"/><Relationship Id="rId3" Type="{OfficeDocumentRelationships}/theme" Target="theme/theme1.xml"/></Relationships>""");

        return ZipBuilder.BuildStored(
        [
            ZipEntrySpec.Text("[Content_Types].xml", contentTypes),
            ZipEntrySpec.Text("_rels/.rels", PackageRels()),
            ZipEntrySpec.Text("xl/workbook.xml", workbook),
            ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", workbookRels),
            ZipEntrySpec.Text(CfPart, ConditionalFormattingSheetXml()),
            ZipEntrySpec.Text(CfStylesPart, ConditionalFormattingStylesXml()),
            ZipEntrySpec.Text(CfThemePart, ConditionalFormattingThemeXml()),
        ]);
    }

    private static string ConditionalFormattingSheetXml()
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<worksheet xmlns="{TransitionalMain}" xmlns:r="{OfficeDocumentRelationships}" xmlns:x14="{X14Namespace}" xmlns:xm="{XmNamespace}">""");

        // A grid to hang the rules on. The values are irrelevant to this fixture — FS-04 §3
        // onward evaluates them and none of that is parsed here — but a sheet with no cells at
        // all would be a stranger document than the one the CF markup belongs to.
        xml.Append("<sheetData>");
        for (int row = 1; row <= 3; row++)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<row r="{row}"><c r="A{row}"><v>{row}</v></c><c r="B{row}"><v>{row * 10}</v></c></row>""");
        }

        xml.Append("</sheetData>");

        // --- Block 1: two ranges, six cellIs rules, a colorScale and an iconSet. Priorities run
        // 3, 1, 5, 2, 6, 7, 4, 9 — document order is what the model keeps.
        xml.Append("""<conditionalFormatting sqref="A1:B10 D2:D20">""");
        xml.Append(
            """<cfRule type="cellIs" dxfId="0" priority="3" operator="between" stopIfTrue="1"><formula>-2.5</formula><formula>1E3</formula></cfRule>""");
        // A quoted string literal in which `""` escapes one quote — §5.1's `string` production.
        // The C# raw string needs four-quote delimiters, because the markup itself ends on three.
        xml.Append(
            """"<cfRule type="cellIs" dxfId="1" priority="1" operator="equal"><formula>"quoted ""text"""</formula></cfRule>"""");
        xml.Append(
            """<cfRule type="cellIs" priority="5" operator="notBetween"><formula>TRUE</formula><formula>false</formula></cfRule>""");
        xml.Append(
            """<cfRule type="cellIs" priority="2" operator="greaterThan"><formula>$B$7</formula></cfRule>""");

        // The other three `$` spellings of that same address. FS-04 §5.1 shifts the parts carrying no
        // marker by the evaluated cell's Δ and holds the parts carrying one, so all four have to reach
        // the model distinguishably — which is what FS-01 §4.2 was amended for. Before that, every
        // one of the four arrived as the same bare CellRef and nothing here could tell.
        xml.Append(
            """<cfRule type="cellIs" priority="8" operator="greaterThan"><formula>B7</formula></cfRule>""");
        xml.Append(
            """<cfRule type="cellIs" priority="11" operator="greaterThan"><formula>$B7</formula></cfRule>""");
        xml.Append(
            """<cfRule type="cellIs" priority="12" operator="greaterThan"><formula>B$7</formula></cfRule>""");
        xml.Append(
            """<cfRule type="cellIs" priority="6" operator="lessThan"><formula>SUM(A1:A2)</formula></cfRule>""");

        // A sheet-qualified single cell reference — the operand FS-04 Open 10 (b) is about, and
        // §5.1 now puts one out of scope at M1: kept verbatim as an Expression for W2501 rather
        // than retargeted by dropping the sheet name.
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<cfRule type="cellIs" priority="7" operator="greaterThanOrEqual"><formula>'{CfSheet}'!$A$1</formula></cfRule>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<cfRule type="colorScale" priority="4"><colorScale><cfvo type="min"/><cfvo type="percentile" val="50"/><cfvo type="max"/><color rgb="FFF8696B"/><color theme="4"/><color indexed="3"/></colorScale></cfRule>""");
        xml.Append(
            """<cfRule type="iconSet" priority="9"><iconSet iconSet="3Arrows" showValue="0" reverse="1" percent="1"><cfvo type="percent" val="0"/><cfvo type="percent" val="33" gte="0"/><cfvo type="percent" val="67"/></iconSet></cfRule>""");
        xml.Append("</conditionalFormatting>");

        // --- Block 2: the classic dataBar. Every attribute §1 gives a classic default is omitted,
        // and the @rgb alpha nibble pair is 00 — which §6.7 ignores, so the fill still resolves
        // opaque. The trailing extLst is where a producer keeps the classic side's twin GUID.
        xml.Append("""<conditionalFormatting sqref="C1:C10">""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<cfRule type="dataBar" priority="10"><dataBar><cfvo type="min"/><cfvo type="max"/><color rgb="00638EC6"/></dataBar><extLst><ext uri="{CfClassicTwinExtUri}"><x14:id>{CfDataBarTwinId}</x14:id></ext></extLst></cfRule>""");
        xml.Append("</conditionalFormatting>");

        // --- Block 3: one minimal rule per ST_CfType, priorities 101 upward in the same order.
        xml.Append("""<conditionalFormatting sqref="F1:F18">""");
        for (int index = 0; index < CfRuleTypeNames.Count; index++)
        {
            string type = CfRuleTypeNames[index];

            // @type and @priority and nothing else — with one measured exception. A cellIs rule
            // stating no @operator is a construct desktop Excel refuses to load the package over,
            // and it is the only one of these eighteen it objects to: the childless colorScale,
            // dataBar and iconSet rules and the top10 with no @rank all load
            // (the unpublished oracle-probe record cf-blocks-parse-refusal §4.3). @operator costs this
            // block nothing — block 1 asserts the attribute and block 4's aboveAverage rule
            // asserts §1's default column — so stating it here is cheaper than a fixture Excel
            // cannot open.
            string statedOperator = string.Equals(type, "cellIs", StringComparison.Ordinal)
                ? " operator=\"equal\""
                : "";

            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<cfRule type="{type}" priority="{101 + index}"{statedOperator}/>""");
        }

        xml.Append("</conditionalFormatting>");

        // --- Block 4: the attributes the blocks above leave defaulted, stated.
        xml.Append("""<conditionalFormatting sqref="H1:H5">""");
        xml.Append(
            """<cfRule type="aboveAverage" priority="201" aboveAverage="0" equalAverage="1" stdDev="2"/>""");
        xml.Append("""<cfRule type="top10" priority="202" rank="10" percent="1" bottom="1"/>""");
        xml.Append("""<cfRule type="containsText" priority="203" text="abc"/>""");
        xml.Append("""<cfRule type="timePeriod" priority="204" timePeriod="lastWeek"/>""");

        // §4 splits the `formula` cfvo by whether @val is a bare numeric literal: the first
        // resolves to 42, the second cannot and is FS-04's W2501 rather than a guess here.
        xml.Append(
            """<cfRule type="colorScale" priority="205"><colorScale><cfvo type="formula" val="42"/><cfvo type="formula" val="A1+1"/><color rgb="FFFFFFFF"/><color rgb="FF000000"/></colorScale></cfRule>""");
        xml.Append("</conditionalFormatting>");

        // --- The sheet's extLst: FS-04 §1's x14 carrier, plus one ext this module does not read.
        xml.Append("<extLst>");

        // The decoy: an ext whose uri FS-04 §1 does not name, so a uri-blind reader claims it and
        // a correct one leaves it alone. The uri is the decoy's whole job — the group inside it is
        // there because an EMPTY x14:sparklineGroups is a construct desktop Excel refuses to load
        // the package over (the unpublished oracle-probe record cf-blocks-parse-refusal §4.4). D1 is
        // outside every conditionalFormatting sqref of this sheet, so the sparkline cannot be
        // mistaken for CF content.
        xml.Append(
            """<ext uri="{05C60535-1F16-4fd2-B633-F4F36F0B64E0}"><x14:sparklineGroups><x14:sparklineGroup><x14:sparklines><x14:sparkline>""");
        xml.Append(CultureInfo.InvariantCulture, $"<xm:f>{CfSheet}!A1:A3</xm:f><xm:sqref>D1</xm:sqref>");
        xml.Append("""</x14:sparkline></x14:sparklines></x14:sparklineGroup></x14:sparklineGroups></ext>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<ext uri="{ConditionalFormattingReader.X14ConditionalFormattingUri}">""");
        xml.Append("<x14:conditionalFormattings>");
        xml.Append("<x14:conditionalFormatting>");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<x14:cfRule type="dataBar" id="{CfDataBarTwinId}">""");
        xml.Append(
            """<x14:dataBar minLength="0" border="1" gradient="0" direction="rightToLeft" negativeBarColorSameAsPositive="1" negativeBarBorderColorSameAsPositive="0" axisPosition="middle">""");
        xml.Append("""<x14:cfvo type="autoMin"/><x14:cfvo type="autoMax"/>""");
        xml.Append("""<x14:borderColor rgb="FF638EC6"/><x14:negativeFillColor rgb="FFFF0000"/><x14:axisColor theme="1"/>""");
        xml.Append("</x14:dataBar>");
        xml.Append("</x14:cfRule>");
        xml.Append("<xm:sqref>C1:C10</xm:sqref>");
        xml.Append("</x14:conditionalFormatting>");
        xml.Append("<x14:conditionalFormatting>");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<x14:cfRule type="iconSet" id="{CfIconSetTwinId}"><x14:iconSet iconSet="3Triangles"><x14:cfvo type="percent"><xm:f>0</xm:f></x14:cfvo><x14:cfIcon iconSet="3Symbols" iconId="0"/></x14:iconSet></x14:cfRule>""");
        xml.Append("<xm:sqref>E1:E5</xm:sqref>");
        xml.Append("</x14:conditionalFormatting>");
        xml.Append("</x14:conditionalFormattings>");
        xml.Append("</ext>");
        xml.Append("</extLst>");

        xml.Append("</worksheet>");
        return xml.ToString();
    }

    /// <summary>
    /// The styles part: the <c>dxfs</c> collection the fixture's two <c>@dxfId</c> attributes name,
    /// and the minimum <c>CT_Stylesheet</c> content around it.
    /// </summary>
    /// <remarks>
    /// Nothing here is read. FS-01's front does not parse styles and FS-04 §3 step 6 — where a
    /// <c>@dxfId</c> that resolves to nothing becomes W2504 — is the evaluation module's, so the
    /// only assertion this part touches is the one it makes possible:
    /// <c>A_cellIs_rule_records_every_attribute_it_states_and_defaults_the_rest</c> pins
    /// <c>DxfId: 0</c>, and a <c>@dxfId</c> naming a <c>dxf</c> no part supplies is a construct
    /// desktop Excel refuses to load the package over
    /// (the unpublished oracle-probe record cf-blocks-parse-refusal §4.2). Two <c>dxf</c>s
    /// because the fixture states <c>dxfId="0"</c> and <c>dxfId="1"</c>; their content is arbitrary
    /// and no assertion looks at it.
    /// </remarks>
    private static string ConditionalFormattingStylesXml()
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<styleSheet xmlns="{TransitionalMain}">""");

        // CT_Stylesheet makes every child optional, but the cellXfs chain is what a producer
        // writes and what keeps this a plausible document rather than a dxfs container.
        xml.Append("""<fonts count="1"><font><sz val="11"/><name val="Calibri"/></font></fonts>""");
        xml.Append(
            """<fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills>""");
        xml.Append("""<borders count="1"><border/></borders>""");
        xml.Append("""<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>""");
        xml.Append("""<cellXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/></cellXfs>""");
        xml.Append("""<dxfs count="2">""");
        xml.Append(
            """<dxf><font><color rgb="FF9C0006"/></font><fill><patternFill><bgColor rgb="FFFFC7CE"/></patternFill></fill></dxf>""");
        xml.Append(
            """<dxf><font><color rgb="FF006100"/></font><fill><patternFill><bgColor rgb="FFC6EFCE"/></patternFill></fill></dxf>""");
        xml.Append("</dxfs>");
        xml.Append("</styleSheet>");
        return xml.ToString();
    }

    /// <summary>
    /// FS-01 §4.7's two rules against each other in one <c>mergeCells</c> element: an overlap the
    /// rule drops, a clip it applies silently, and an overlap that exists <em>only</em> because of
    /// the clip.
    /// </summary>
    private static string MergedOverlapSheetXml()
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<worksheet xmlns="{TransitionalMain}">""");

        // One cell, so the sheet is a workbook rather than a bare mergeCells element. A1 is the
        // anchor of the first merge, which is where §4.7 says the value comes from.
        xml.Append("""<sheetData><row r="1"><c r="A1"><v>1</v></c></row></sheetData>""");

        // Schema order: mergeCells follows sheetData (CT_Worksheet). @count is truthful, and is
        // ignored either way — the elements are tallied (§3's sharedStrings precedent).
        xml.Append("""<mergeCells count="6">""");
        foreach (string reference in MergedOverlapRefs)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<mergeCell ref="{reference}"/>""");
        }

        xml.Append("</mergeCells></worksheet>");
        return xml.ToString();
    }

    /// <summary>
    /// The theme part: the twelve <c>a:clrScheme</c> slots, so <c>@theme="4"</c> and
    /// <c>@theme="1"</c> resolve through FS-01 §6.7.2's swap table rather than through its
    /// no-theme substitution.
    /// </summary>
    /// <remarks>
    /// Minimal but <b>schema-complete</b>, which the first cut of this part was not — the same two
    /// omissions <see cref="RichTextTheme"/> carried and for the same reason:
    /// <c>CT_FontCollection</c> requires <c>a:ea</c> and <c>a:cs</c> beside <c>a:latin</c>, and
    /// <c>CT_StyleMatrix</c> gives each of <c>a:fmtScheme</c>'s four style lists a minimum of three
    /// entries. Each omission was measured to refuse the package on its own
    /// (the unpublished oracle-probe record cf-blocks-parse-refusal §4.1).
    /// </remarks>
    private static string ConditionalFormattingThemeXml()
    {
        (string Slot, string Rgb)[] slots =
        [
            ("dk1", CfThemeDark1),
            ("lt1", "FFFFFF"),
            ("dk2", "44546A"),
            ("lt2", "E7E6E6"),
            ("accent1", CfThemeAccent1),
            ("accent2", "ED7D31"),
            ("accent3", "A5A5A5"),
            ("accent4", "FFC000"),
            ("accent5", "5B9BD5"),
            ("accent6", "70AD47"),
            ("hlink", "0563C1"),
            ("folHlink", "954F72"),
        ];

        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<a:theme xmlns:a="{DrawingMlNamespace}" name="RendlioCfFixture">""");
        xml.Append("""<a:themeElements><a:clrScheme name="RendlioCfFixture">""");
        foreach ((string slot, string rgb) in slots)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<a:{slot}><a:srgbClr val="{rgb}"/></a:{slot}>""");
        }

        xml.Append("</a:clrScheme>");

        // ST_TextTypeface is an xsd:string, so typeface="" is legal markup for "no face here".
        // FS-01 §6.4 states no reading for the east-asian and complex-script faces, so leaving
        // both empty adds nothing this fixture could read while satisfying CT_FontCollection.
        xml.Append("""<a:fontScheme name="RendlioCfFixture">""");
        xml.Append(
            """<a:majorFont><a:latin typeface="Cambria"/><a:ea typeface=""/><a:cs typeface=""/></a:majorFont>""");
        xml.Append(
            """<a:minorFont><a:latin typeface="Calibri"/><a:ea typeface=""/><a:cs typeface=""/></a:minorFont>""");
        xml.Append("</a:fontScheme>");
        xml.Append(ConditionalFormattingFormatScheme());
        xml.Append("</a:themeElements></a:theme>");
        return xml.ToString();
    }

    /// <summary>
    /// The <c>a:fmtScheme</c> <c>CT_BaseStyles</c> requires: four style lists, each with the three
    /// entries <c>CT_StyleMatrix</c>'s minimum states, every one of them the same placeholder
    /// (<c>phClr</c>) fill. The fixture reads none of it and the values carry no meaning — the
    /// element is filled because the workbook does not load otherwise.
    /// </summary>
    private static string ConditionalFormattingFormatScheme()
    {
        const string fill = """<a:solidFill><a:schemeClr val="phClr"/></a:solidFill>""";
        const string line = $"<a:ln>{fill}</a:ln>";
        const string effect = "<a:effectStyle><a:effectLst/></a:effectStyle>";

        return """<a:fmtScheme name="RendlioCfFixture">"""
            + $"<a:fillStyleLst>{fill}{fill}{fill}</a:fillStyleLst>"
            + $"<a:lnStyleLst>{line}{line}{line}</a:lnStyleLst>"
            + $"<a:effectStyleLst>{effect}{effect}{effect}</a:effectStyleLst>"
            + $"<a:bgFillStyleLst>{fill}{fill}{fill}</a:bgFillStyleLst>"
            + "</a:fmtScheme>";
    }

    /// <summary>
    /// The FS-01 §2.2/§4.8/§4.9 fixture: one macro-enabled workbook carrying every detect-only
    /// construct whose compat status is <c>skipped</c>.
    /// </summary>
    /// <remarks>
    /// <para>Nine detect-only parts, each reached by the relationship type §2.2's table names for
    /// it and none of them ever opened: <c>vbaProject.bin</c> (W1010), one
    /// <c>externalLink</c> (W1011), <c>connections.xml</c> + a <c>pivotCacheDefinition</c> +
    /// a package-level <c>customXml</c> item (W1012, one warning per kind), a <c>comments</c>
    /// part + a <c>threadedComment</c> part written with the 2017/10 Microsoft relationship type
    /// + a <c>vmlDrawing</c> (W1013), and <c>calcChain.xml</c>, whose whole assertion is that it
    /// is silent.</para>
    /// <para>The bodies of those parts are stubs — a root element and nothing else. That is the
    /// point: §2.2 says they are never followed, so a fixture whose assertions depended on their
    /// content would be asserting against a reader that must not exist. <c>vbaProject.bin</c> is
    /// eight bytes of the CFB signature for the same reason: enough to be a real thing in the
    /// package, and never decompressed (FS-01 §1.2 rule 3).</para>
    /// <para>The worksheet carries §4.9's content rules and §4.8's hyperlinks in schema order:
    /// <c>col/@phonetic</c> (present, never displayed — <c>c/@ph</c> is deliberately absent, so
    /// the sheet stays at W1025 <c>info</c> and the file stays at exit 1), a
    /// <c>sheetProtection</c> (W1027), an <c>autoFilter</c> with a <c>filterColumn</c> child that
    /// must be consumed in silence, three <c>dataValidation</c> rules (W1015 quotes the count),
    /// and three hyperlinks — external, internal, and one whose <c>@ref</c> names a range no grid
    /// can hold.</para>
    /// </remarks>
    private static byte[] BuildDetectOnlyParts()
    {
        const string macroWorkbookType = "application/vnd.ms-excel.sheet.macroEnabled.main+xml";
        const string vbaType = "application/vnd.ms-office.vbaProject";
        const string vmlType = "application/vnd.openxmlformats-officedocument.vmlDrawing";
        const string commentsType =
            "application/vnd.openxmlformats-officedocument.spreadsheetml.comments+xml";
        const string threadedCommentsType = "application/vnd.ms-excel.threadedcomments+xml";
        const string externalLinkType =
            "application/vnd.openxmlformats-officedocument.spreadsheetml.externalLink+xml";
        const string connectionsType =
            "application/vnd.openxmlformats-officedocument.spreadsheetml.connections+xml";
        const string pivotCacheType =
            "application/vnd.openxmlformats-officedocument.spreadsheetml.pivotCacheDefinition+xml";
        const string calcChainType =
            "application/vnd.openxmlformats-officedocument.spreadsheetml.calcChain+xml";
        const string threadedCommentRelationship =
            "http://schemas.microsoft.com/office/2017/10/relationships/threadedComment";
        const string vbaRelationship = "http://schemas.microsoft.com/office/2006/relationships/vbaProject";

        string contentTypes = string.Create(
            CultureInfo.InvariantCulture,
            $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="{ContentTypesNamespace}"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Default Extension="vml" ContentType="{vmlType}"/><Default Extension="bin" ContentType="{vbaType}"/><Override PartName="/xl/workbook.xml" ContentType="{macroWorkbookType}"/><Override PartName="/{DetectOnlyWorksheetPart}" ContentType="{WorksheetContentType}"/><Override PartName="/xl/comments1.xml" ContentType="{commentsType}"/><Override PartName="/xl/threadedComments/threadedComment1.xml" ContentType="{threadedCommentsType}"/><Override PartName="/xl/externalLinks/externalLink1.xml" ContentType="{externalLinkType}"/><Override PartName="/xl/connections.xml" ContentType="{connectionsType}"/><Override PartName="/xl/pivotCache/pivotCacheDefinition1.xml" ContentType="{pivotCacheType}"/><Override PartName="/xl/calcChain.xml" ContentType="{calcChainType}"/></Types>""");

        // The customXml item hangs off the package, the way Excel writes it; everything else
        // hangs off the workbook or the sheet.
        string packageRels = string.Create(
            CultureInfo.InvariantCulture,
            $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="{PackageRelationshipsNamespace}"><Relationship Id="rId1" Type="{OfficeDocumentRelationships}/officeDocument" Target="xl/workbook.xml"/><Relationship Id="rId2" Type="{OfficeDocumentRelationships}/customXml" Target="customXml/item1.xml"/></Relationships>""");

        string workbook = string.Create(
            CultureInfo.InvariantCulture,
            $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="{TransitionalMain}" xmlns:r="{OfficeDocumentRelationships}"><sheets><sheet name="{DetectOnlySheet}" sheetId="1" r:id="rId1"/></sheets></workbook>""");

        string workbookRels = string.Create(
            CultureInfo.InvariantCulture,
            $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="{PackageRelationshipsNamespace}"><Relationship Id="rId1" Type="{OfficeDocumentRelationships}/worksheet" Target="worksheets/sheet1.xml"/><Relationship Id="rId2" Type="{vbaRelationship}" Target="vbaProject.bin"/><Relationship Id="rId3" Type="{OfficeDocumentRelationships}/externalLink" Target="externalLinks/externalLink1.xml"/><Relationship Id="rId4" Type="{OfficeDocumentRelationships}/connections" Target="connections.xml"/><Relationship Id="rId5" Type="{OfficeDocumentRelationships}/pivotCacheDefinition" Target="pivotCache/pivotCacheDefinition1.xml"/><Relationship Id="rId6" Type="{OfficeDocumentRelationships}/calcChain" Target="calcChain.xml"/></Relationships>""");

        string sheetRels = string.Create(
            CultureInfo.InvariantCulture,
            $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="{PackageRelationshipsNamespace}"><Relationship Id="rId1" Type="{OfficeDocumentRelationships}/comments" Target="../comments1.xml"/><Relationship Id="rId2" Type="{threadedCommentRelationship}" Target="../threadedComments/threadedComment1.xml"/><Relationship Id="rId3" Type="{OfficeDocumentRelationships}/vmlDrawing" Target="../drawings/vmlDrawing1.vml"/><Relationship Id="rId4" Type="{OfficeDocumentRelationships}/hyperlink" Target="{DetectOnlyHyperlinkTarget}" TargetMode="External"/></Relationships>""");

        // Eight bytes of the [MS-CFB] signature — a vbaProject.bin really is a compound file.
        // Never opened: FS-01 §2.2 makes the part detect-only and §1.2 rule 3 keeps its bytes
        // out of memory entirely.
        byte[] vbaProject = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];

        return ZipBuilder.BuildStored(
        [
            ZipEntrySpec.Text("[Content_Types].xml", contentTypes),
            ZipEntrySpec.Text("_rels/.rels", packageRels),
            ZipEntrySpec.Text("customXml/item1.xml", """<?xml version="1.0" encoding="UTF-8"?><root/>"""),
            ZipEntrySpec.Text("xl/workbook.xml", workbook),
            ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", workbookRels),
            ZipEntrySpec.Text(DetectOnlyWorksheetPart, DetectOnlySheetXml()),
            ZipEntrySpec.Text("xl/worksheets/_rels/sheet1.xml.rels", sheetRels),
            new("xl/vbaProject.bin", vbaProject),
            ZipEntrySpec.Text("xl/comments1.xml", Stub("comments", TransitionalMain)),
            ZipEntrySpec.Text(
                "xl/threadedComments/threadedComment1.xml",
                Stub("ThreadedComments", "http://schemas.microsoft.com/office/spreadsheetml/2018/threadedcomments")),
            ZipEntrySpec.Text("xl/externalLinks/externalLink1.xml", Stub("externalLink", TransitionalMain)),
            ZipEntrySpec.Text("xl/connections.xml", Stub("connections", TransitionalMain)),
            ZipEntrySpec.Text(
                "xl/pivotCache/pivotCacheDefinition1.xml",
                Stub("pivotCacheDefinition", TransitionalMain)),
            ZipEntrySpec.Text("xl/calcChain.xml", Stub("calcChain", TransitionalMain)),
            ZipEntrySpec.Text(
                "xl/drawings/vmlDrawing1.vml",
                """<xml xmlns:v="urn:schemas-microsoft-com:vml"><v:shape/></xml>"""),
        ]);
    }

    /// <summary>
    /// The shape of an ordinary Excel save, reduced to the constructs FS-01 §2.4 and §4.9 make
    /// silent. Written by hand rather than captured, for the reason
    /// <c>CommittedWorkbookCompressionTests</c> gives: a committed Excel save would be deflated,
    /// and its bytes would then be a property of whatever wrote it.
    /// </summary>
    /// <remarks>
    /// <para><b>What is in it, and why each one.</b> Five housekeeping parts every Excel save
    /// writes — <c>docProps/app.xml</c> (<c>extended-properties</c>, in 768 of 768 sampled
    /// workbooks), <c>docProps/custom.xml</c>, a <c>printerSettings</c> part, the sensitivity
    /// label <c>docMetadata/LabelInfo.xml</c> and a package thumbnail — each of which was W1009
    /// before RE-1148. A <c>customXml</c> item and a <c>connections</c> part, which were W1012.
    /// Two <c>dataValidation</c> rules, which were W1015. An <c>mc:AlternateContent</c> element
    /// with no understood branch, which was W1029. A non-print defined name whose text is a
    /// constant, which was W1023. A date cell and a Calibri normal font, which are the two
    /// constructs W2112 and W5002 fire on. Between them those were the 13 warnings of the report
    /// this fixture is named for, and none of them survives.</para>
    /// <para><b>What is deliberately NOT in it.</b> A date on a <em>machine-composed built-in</em>
    /// <c>numFmtId</c> — FS-02 §16.3's ids 14–17 and 20–22. Those record <c>F-NUM-builtin</c>
    /// <c>approximated</c>, which is FS-09 §4's other disjunct and still exit 1; the floor took
    /// the warning out of the verdict and not the occurrence, and re-grading the occurrence needs
    /// the regional profile FS-02 §16.3 names. So the date here carries an <b>explicit
    /// <c>numFmt</c></b>, which is what Excel itself writes for a format a user picked, and the
    /// fixture's exit 0 is a claim about housekeeping rather than a claim the number-format front
    /// has not earned yet.</para>
    /// </remarks>
    private static byte[] BuildPlainExcelExitZero()
    {
        const string appType =
            "application/vnd.openxmlformats-officedocument.extended-properties+xml";
        const string customPropertiesType =
            "application/vnd.openxmlformats-officedocument.custom-properties+xml";
        const string corePropertiesType = "application/vnd.openxmlformats-package.core-properties+xml";
        const string printerSettingsType = "application/vnd.openxmlformats-officedocument.spreadsheetml.printerSettings";
        const string connectionsType =
            "application/vnd.openxmlformats-officedocument.spreadsheetml.connections+xml";
        const string labelInfoType = "application/vnd.ms-office.classificationlabels+xml";
        const string thumbnailType = "image/jpeg";
        const string stylesType =
            "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml";
        const string labelsRelationship =
            "http://schemas.microsoft.com/office/2020/02/relationships/classificationlabels";

        string contentTypes = string.Create(
            CultureInfo.InvariantCulture,
            $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="{ContentTypesNamespace}"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Default Extension="bin" ContentType="{printerSettingsType}"/><Default Extension="jpeg" ContentType="{thumbnailType}"/><Override PartName="/xl/workbook.xml" ContentType="{WorkbookContentType}"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="{WorksheetContentType}"/><Override PartName="/xl/styles.xml" ContentType="{stylesType}"/><Override PartName="/xl/connections.xml" ContentType="{connectionsType}"/><Override PartName="/docProps/core.xml" ContentType="{corePropertiesType}"/><Override PartName="/docProps/app.xml" ContentType="{appType}"/><Override PartName="/docProps/custom.xml" ContentType="{customPropertiesType}"/><Override PartName="/docMetadata/LabelInfo.xml" ContentType="{labelInfoType}"/></Types>""");

        // Everything an Excel save hangs off the package rels, in the order Excel writes them.
        string packageRels = string.Create(
            CultureInfo.InvariantCulture,
            $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="{PackageRelationshipsNamespace}"><Relationship Id="rId1" Type="{OfficeDocumentRelationships}/officeDocument" Target="xl/workbook.xml"/><Relationship Id="rId2" Type="{PackageRelationshipsNamespace}/metadata/core-properties" Target="docProps/core.xml"/><Relationship Id="rId3" Type="{OfficeDocumentRelationships}/extended-properties" Target="docProps/app.xml"/><Relationship Id="rId4" Type="{OfficeDocumentRelationships}/custom-properties" Target="docProps/custom.xml"/><Relationship Id="rId5" Type="{PackageRelationshipsNamespace}/metadata/thumbnail" Target="docProps/thumbnail.jpeg"/><Relationship Id="rId6" Type="{labelsRelationship}" Target="docMetadata/LabelInfo.xml"/><Relationship Id="rId7" Type="{OfficeDocumentRelationships}/customXml" Target="customXml/item1.xml"/></Relationships>""");

        string workbook = string.Create(
            CultureInfo.InvariantCulture,
            $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="{TransitionalMain}" xmlns:r="{OfficeDocumentRelationships}"><sheets><sheet name="{PlainExcelSheet}" sheetId="1" r:id="rId1"/></sheets><definedNames><definedName name="{PlainExcelName}">0.19</definedName></definedNames></workbook>""");

        string workbookRels = string.Create(
            CultureInfo.InvariantCulture,
            $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="{PackageRelationshipsNamespace}"><Relationship Id="rId1" Type="{OfficeDocumentRelationships}/worksheet" Target="worksheets/sheet1.xml"/><Relationship Id="rId2" Type="{OfficeDocumentRelationships}/styles" Target="styles.xml"/><Relationship Id="rId3" Type="{OfficeDocumentRelationships}/connections" Target="connections.xml"/></Relationships>""");

        string sheetRels = string.Create(
            CultureInfo.InvariantCulture,
            $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="{PackageRelationshipsNamespace}"><Relationship Id="rId1" Type="{OfficeDocumentRelationships}/printerSettings" Target="../printerSettings/printerSettings1.bin"/></Relationships>""");

        return ZipBuilder.BuildStored(
        [
            ZipEntrySpec.Text("[Content_Types].xml", contentTypes),
            ZipEntrySpec.Text("_rels/.rels", packageRels),
            ZipEntrySpec.Text("docProps/core.xml", PlainExcelCoreProperties()),
            ZipEntrySpec.Text("docProps/app.xml", PlainExcelAppProperties()),
            ZipEntrySpec.Text("docProps/custom.xml", PlainExcelCustomProperties()),

            // Two bytes of JFIF-shaped nothing. The thumbnail is never opened — §2.4 is the whole
            // of what the graph does with it — so content would be a claim about a reader that
            // must not exist.
            new("docProps/thumbnail.jpeg", [0xFF, 0xD8]),
            ZipEntrySpec.Text("docMetadata/LabelInfo.xml", PlainExcelLabelInfo()),
            ZipEntrySpec.Text("customXml/item1.xml", """<?xml version="1.0" encoding="UTF-8"?><properties/>"""),
            ZipEntrySpec.Text("xl/workbook.xml", workbook),
            ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", workbookRels),
            ZipEntrySpec.Text("xl/styles.xml", PlainExcelStyles()),
            ZipEntrySpec.Text("xl/connections.xml", PlainExcelConnections()),
            ZipEntrySpec.Text("xl/worksheets/sheet1.xml", PlainExcelSheetXml()),
            ZipEntrySpec.Text("xl/worksheets/_rels/sheet1.xml.rels", sheetRels),
            new("xl/printerSettings/printerSettings1.bin", [0x00, 0x00]),
        ]);
    }

    /// <summary>
    /// One web query — the <c>connections</c> part of §2.2, which since RE-1148 records the
    /// <c>F-PARSE-pivot-refresh</c> occurrence and no warning.
    /// </summary>
    /// <remarks>
    /// A real <c>connection</c> child rather than <see cref="Stub(string, string)"/>'s bare root,
    /// which <c>CT_Connections</c> forbids: the empty form is one of the five constructs that put
    /// <c>PARSE/detect-only-parts</c> on <c>refuses-by-design</c>, and this fixture's whole point
    /// is that Excel opens it. The URL is a <c>.invalid</c> host (RFC 2606 §2) so the fixture can
    /// never become a network dependency, and FS-01 §2.2 never opens the part in any case.
    /// </remarks>
    private static string PlainExcelConnections() => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><connections xmlns="{TransitionalMain}" count="1"><connection id="1" name="Rates" type="4" refreshedVersion="8" background="1"><webPr xml="1" sourceData="1" url="https://example.invalid/rates" htmlTables="1"/></connection></connections>""");

    /// <summary>The two core properties §2.1 offers the PDF emitter, and nothing else.</summary>
    private static string PlainExcelCoreProperties() => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><cp:coreProperties xmlns:cp="http://schemas.openxmlformats.org/package/2006/metadata/core-properties" xmlns:dc="http://purl.org/dc/elements/1.1/"><dc:title>Quarterly report</dc:title><dc:creator>A. Author</dc:creator></cp:coreProperties>""");

    /// <summary>
    /// <c>docProps/app.xml</c>, the part W1009 named in the report this fixture is for.
    /// </summary>
    /// <remarks>
    /// <c>Application</c> deliberately does <b>not</b> read "Microsoft Excel".
    /// <c>Fs06Open2ProbeEvidenceTests</c> keys "Excel-authored" on exactly that string and holds
    /// every such file under <c>spec/fixtures/</c> to a <em>declared</em> list — an Excel save is a
    /// measurement, so a new one is admitted there with the reason it had to be one, and the set
    /// cannot grow by accident. This package is not a measurement: were it to name Excel it would
    /// be counted as one, and that census would red rather than quietly gain a witness. The part is
    /// here for its <em>relationship type</em>, which is what §2.4 classifies; the application name
    /// is not read by anything.
    /// </remarks>
    private static string PlainExcelAppProperties() => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Properties xmlns="http://schemas.openxmlformats.org/officeDocument/2006/extended-properties"><Application>Rendlio Sheets fixture generator</Application><DocSecurity>0</DocSecurity><ScaleCrop>false</ScaleCrop><Company/><LinksUpToDate>false</LinksUpToDate><SharedDoc>false</SharedDoc><HyperlinksChanged>false</HyperlinksChanged></Properties>""");

    /// <summary>One custom document property — the <c>custom-properties</c> part of §2.4.</summary>
    private static string PlainExcelCustomProperties() =>
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Properties xmlns="http://schemas.openxmlformats.org/officeDocument/2006/custom-properties" xmlns:vt="http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes"><property fmtid="{D5CDD505-2E9C-101B-9397-08002B2CF9AE}" pid="2" name="Department"><vt:lpwstr>Finance</vt:lpwstr></property></Properties>""";

    /// <summary>The sensitivity label part, whose W1009 the RE-1148 report quoted four times.</summary>
    private static string PlainExcelLabelInfo() =>
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><clbl:labelList xmlns:clbl="http://schemas.microsoft.com/office/2020/mipLabelMetadata"><clbl:label id="{00000000-0000-0000-0000-000000000000}" enabled="0" method="" siteId="" contentBits="0" removed="0"/></clbl:labelList>""";

    /// <summary>
    /// Calibri as the normal font, and one <b>explicit</b> date format code.
    /// </summary>
    /// <remarks>
    /// <para>The <c>numFmt</c> is spelled out rather than left to built-in id 14 on purpose — see
    /// the second paragraph of <see cref="BuildPlainExcelExitZero"/>. Its id is 164, the first
    /// custom id ECMA-376 admits.</para>
    /// <para>Three details are Excel's requirements rather than FS-01's, and were each measured
    /// by bisection against desktop Excel 16.0 while authoring this fixture: the second
    /// <c>gray125</c> fill, the <c>cellStyles</c> entry, and the <b>absence</b> of
    /// <c>font/scheme</c> — which names a theme's font scheme, and this package carries no theme
    /// part. Any of the three missing takes the package to a repair prompt, which would make the
    /// ledger row read <c>refuses-by-design</c> and cost the fixture the one thing it is for: it
    /// claims to be the shape of an ordinary save, so it has to be openable.</para>
    /// </remarks>
    private static string PlainExcelStyles() => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="{TransitionalMain}"><numFmts count="1"><numFmt numFmtId="164" formatCode="dd/mm/yyyy"/></numFmts><fonts count="1"><font><sz val="11"/><color rgb="FF000000"/><name val="Calibri"/><family val="2"/></font></fonts><fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills><borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="2"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/><xf numFmtId="164" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/></cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>""");

    /// <summary>
    /// The sheet: a date, a number, two validation rules, and one unresolvable
    /// <c>mc:AlternateContent</c>.
    /// </summary>
    private static string PlainExcelSheetXml()
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<worksheet xmlns="{TransitionalMain}" xmlns:r="{OfficeDocumentRelationships}" xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006" xmlns:un="{NotUnderstoodNamespace}">""");

        // A2 is serial 45 000 under the 1900 system, formatted by the explicit numFmt above.
        xml.Append("""<sheetData><row r="1"><c r="A1"><v>42</v></c></row>""");
        xml.Append("""<row r="2"><c r="A2" s="1"><v>45000</v></c></row></sheetData>""");

        // §4.9 — two rules, neither of which changes a printed mark. The occurrences carry the
        // count; no warning does.
        xml.Append("""<dataValidations count="2">""");
        xml.Append("""<dataValidation type="list" sqref="A1"><formula1>"yes,no"</formula1></dataValidation>""");
        xml.Append("""<dataValidation type="whole" operator="greaterThan" sqref="A2"><formula1>0</formula1></dataValidation>""");
        xml.Append("</dataValidations>");

        // §2.3 — a Choice nobody can satisfy and no Fallback, which is the shape that records the
        // F-PARSE-mc-compat occurrence. Last, so the parts above are read before the filter drops
        // anything.
        xml.Append("""<mc:AlternateContent><mc:Choice Requires="un"><ext/></mc:Choice></mc:AlternateContent>""");

        xml.Append("</worksheet>");
        return xml.ToString();
    }

    private static string DetectOnlySheetXml()
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<worksheet xmlns="{TransitionalMain}" xmlns:r="{OfficeDocumentRelationships}">""");

        // §4.9's phonetic *presence* — a column default, which is not "a flag set on a rendered
        // cell", so W1025 stays info and the file stays at exit 1.
        xml.Append("""<cols><col min="1" max="2" width="14" phonetic="1"/></cols>""");
        xml.Append("""<sheetData><row r="1"><c r="A1"><v>1</v></c><c r="B1"><v>2</v></c></row></sheetData>""");

        // §4.9 — W1027 (info), no rendering effect.
        xml.Append("""<sheetProtection sheet="1" objects="1" scenarios="1"/>""");

        // §4.9 — "ignored silently". The filterColumn child is what makes the silence testable:
        // a pass that walked in instead of consuming the element would still find no name it
        // matches, so the fixture has to contain something for it to walk into.
        xml.Append(
            """<autoFilter ref="A1:B1"><filterColumn colId="0"><filters><filter val="1"/></filters></filterColumn></autoFilter>""");

        // §4.9 — three rules, so W1015's {count} is a number the assertion can pin. The third
        // omits @sqref, which the schema requires, so the report entry falls back to the sheet.
        xml.Append("""<dataValidations count="3">""");
        xml.Append("""<dataValidation type="list" sqref="A1:A10"><formula1>"alpha,beta"</formula1></dataValidation>""");
        xml.Append("""<dataValidation type="whole" operator="between" sqref="B1 B5:B9"><formula1>1</formula1><formula2>9</formula2></dataValidation>""");
        xml.Append("""<dataValidation type="textLength"/>""");
        xml.Append("</dataValidations>");

        // §4.8 — external (through the sheet's rels), internal (@location), and one @ref that
        // names no addressable rectangle, which is dropped from the model and says so.
        xml.Append("<hyperlinks>");
        xml.Append("""<hyperlink ref="A1" r:id="rId4" tooltip="Handbook"/>""");
        xml.Append("""<hyperlink ref="B1:B3" location="Detect!A1" tooltip="Back to the top"/>""");
        xml.Append("""<hyperlink ref="1:3" r:id="rId4"/>""");
        xml.Append("</hyperlinks>");

        xml.Append("</worksheet>");
        return xml.ToString();
    }

    /// <summary>A well-formed part with a root element and nothing inside it.</summary>
    private static string Stub(string root, string ns) => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><{root} xmlns="{ns}"/>""");

    /// <summary>
    /// One sheet of <see cref="PrintSettings"/>: every carried attribute, almost none of them, or
    /// no print markup at all.
    /// </summary>
    private static string PrintSettingsSheetXml(SheetSpec sheet) => sheet.Name switch
    {
        PrintSettingsFullSheet => FullPrintSettingsSheetXml(),
        PrintSettingsSparseSheet => SparsePrintSettingsSheetXml(),
        _ => "<sheetData/>",
    };

    private static string FullPrintSettingsSheetXml()
    {
        var xml = new StringBuilder();

        // §3: fitToPage is a grandchild of sheetPr, and the streamed pass hands it to the print
        // carrier — FS-03 §5.3 step 1 keys its whole fit-versus-scale branch on it.
        xml.Append("""<sheetPr><pageSetUpPr fitToPage="1"/></sheetPr>""");
        xml.Append("""<sheetData><row r="1"><c r="A1"><v>1</v></c></row></sheetData>""");

        // Schema order for CT_Worksheet: printOptions, pageMargins, pageSetup, headerFooter,
        // rowBreaks, colBreaks — which is also FS-01 §3's own order.
        //
        // @gridLinesSet is present and must NOT be carried: FS-03 §5.5 makes it "legacy and
        // ignored", and ignored silently means no member and no report entry.
        xml.Append(
            """<printOptions horizontalCentered="1" verticalCentered="1" gridLines="1" headings="1" gridLinesSet="0"/>""");

        // Six distinct inch values, so an attribute read into the wrong slot cannot pass.
        xml.Append(
            """<pageMargins left="0.25" right="0.35" top="0.45" bottom="0.55" header="0.15" footer="0.65"/>""");

        // @paperWidth/@paperHeight keep their unit suffixes (FS-03 §5.1 parses them). The five
        // attributes after @cellComments are the ones FS-03 §5/§5.5 ignores silently — the r:id to
        // printerSettings*.bin, the two dpi hints, @copies and @usePrinterDefaults — present so
        // that "not carried" is exercised rather than only documented. No relationship backs the
        // r:id on purpose: a printerSettings part would take W1009 for its relationship type
        // (FS-01 OPEN-14) and this fixture is not about that.
        xml.Append(
            """<pageSetup paperSize="9" paperWidth="210mm" paperHeight="297mm" orientation="landscape" """
            + """scale="85" fitToWidth="2" fitToHeight="3" firstPageNumber="7" useFirstPageNumber="1" """
            + """pageOrder="overThenDown" errors="dash" blackAndWhite="1" draft="1" cellComments="asDisplayed" """
            + """r:id="rId9" horizontalDpi="600" verticalDpi="1200" copies="3" usePrinterDefaults="0"/>""");

        xml.Append(
            """<headerFooter differentFirst="1" differentOddEven="1" scaleWithDoc="0" alignWithMargins="0">""");
        xml.Append(CultureInfo.InvariantCulture, $"<oddHeader>{Xml(PrintSettingsOddHeader)}</oddHeader>");
        xml.Append(CultureInfo.InvariantCulture, $"<oddFooter>{Xml(PrintSettingsOddFooter)}</oddFooter>");
        xml.Append(CultureInfo.InvariantCulture, $"<evenHeader>{Xml(PrintSettingsEvenHeader)}</evenHeader>");
        xml.Append(CultureInfo.InvariantCulture, $"<evenFooter>{Xml(PrintSettingsEvenFooter)}</evenFooter>");
        xml.Append(CultureInfo.InvariantCulture, $"<firstHeader>{Xml(PrintSettingsFirstHeader)}</firstHeader>");
        xml.Append(CultureInfo.InvariantCulture, $"<firstFooter>{Xml(PrintSettingsFirstFooter)}</firstFooter>");
        xml.Append("</headerFooter>");

        // One manual break and one cached auto-break per axis, because FS-03 §6.2 honours only the
        // manual ones and a carrier that dropped the others would make that filter unobservable.
        xml.Append(
            """<rowBreaks count="2" manualBreakCount="1"><brk id="10" max="16383" man="1"/><brk id="20" min="0" max="16383"/></rowBreaks>""");
        xml.Append(
            """<colBreaks count="1" manualBreakCount="1"><brk id="3" min="0" max="1048575" man="1"/></colBreaks>""");
        return xml.ToString();
    }

    private static string SparsePrintSettingsSheetXml()
    {
        var xml = new StringBuilder();

        // A pageSetUpPr with no @fitToPage: the element's presence is the fact, so the flag reads
        // false rather than null (§3, and the schema default for the attribute).
        xml.Append("<sheetPr><pageSetUpPr/></sheetPr>");
        xml.Append("<sheetData/>");

        // Elements present, attributes almost entirely absent: every member FS-03 has a default for
        // must come back null so FS-03 can apply it (§4.10 rule 2).
        xml.Append("""<pageMargins left="0.7"/>""");
        xml.Append("<pageSetup/>");

        // An empty oddHeader — present and empty, which FS-03 §11.3 reads as "no header" and which
        // is still not the same fact as absent.
        xml.Append("<headerFooter><oddHeader/></headerFooter>");

        // An empty rowBreaks: §4.10 gives an absent element and an empty one the same empty list,
        // because FS-03 §6.2 acts on the breaks and never on the element.
        xml.Append("<rowBreaks/>");
        return xml.ToString();
    }

    private static byte[] BuildPackage(string workbookNamespace, string sheetXml) => ZipBuilder.BuildStored(
    [
        ZipEntrySpec.Text("[Content_Types].xml", ContentTypes()),
        ZipEntrySpec.Text("_rels/.rels", PackageRels()),
        ZipEntrySpec.Text("xl/workbook.xml", Workbook(workbookNamespace)),
        ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", WorkbookRels()),
        ZipEntrySpec.Text("xl/worksheets/sheet1.xml", sheetXml),
    ]);

    /// <summary>
    /// FS-01 §1.1's binary main part: a structurally sound OPC package — real ZIP, real
    /// <c>[Content_Types].xml</c>, real package relationship — whose only fault is that the main
    /// part it points at declares the <c>.xlsb</c> content type. Everything else is in contract so
    /// the refusal cannot be credited to something else going wrong first.
    /// </summary>
    /// <returns>The archive bytes.</returns>
    private static byte[] BuildBinaryWorkbookPackage() => ZipBuilder.BuildStored(
        ZipEntrySpec.Text("[Content_Types].xml", BinaryWorkbookContentTypes()),
        ZipEntrySpec.Text("_rels/.rels", BinaryWorkbookRels()),
        ZipEntrySpec.Text(BinaryWorkbookPart, BinaryWorkbookPlaceholder));

    /// <summary>
    /// The <c>.xlsb</c> package's content types. The main part is declared with an
    /// <c>Override</c>, which is how a workbook Excel saves as <c>.xlsb</c> declares it — a
    /// <c>Default Extension="bin"</c> would type every <c>.bin</c> part in the package as a main
    /// workbook, and §1.1's rule is about the main part alone.
    /// </summary>
    /// <returns>The part's XML.</returns>
    private static string BinaryWorkbookContentTypes() =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="{ContentTypesNamespace}"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/{BinaryWorkbookPart}" ContentType="{BinaryWorkbookContentType}"/></Types>""";

    /// <summary>The package relationship pointing at the binary main part.</summary>
    /// <returns>The part's XML.</returns>
    private static string BinaryWorkbookRels() =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="{PackageRelationshipsNamespace}"><Relationship Id="rId1" Type="{OfficeDocumentRelationships}/officeDocument" Target="{BinaryWorkbookPart}"/></Relationships>""";

    private static string ContentTypes() =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="{ContentTypesNamespace}"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="{WorkbookContentType}"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="{WorksheetContentType}"/></Types>""";

    private static string PackageRels() =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="{PackageRelationshipsNamespace}"><Relationship Id="rId1" Type="{OfficeDocumentRelationships}/officeDocument" Target="xl/workbook.xml"/></Relationships>""";

    private static string Workbook(string mainNamespace) =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="{mainNamespace}" xmlns:r="{OfficeDocumentRelationships}"><sheets><sheet name="Sheet1" sheetId="1" r:id="rId1"/></sheets></workbook>""";

    private static string WorkbookRels() =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="{PackageRelationshipsNamespace}"><Relationship Id="rId1" Type="{OfficeDocumentRelationships}/worksheet" Target="worksheets/sheet1.xml"/></Relationships>""";

    private static string BenignSheet(string mainNamespace) =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="{mainNamespace}"><sheetData><row r="1"><c r="A1" t="inlineStr"><is><t>{PlainText}</t></is></c></row></sheetData></worksheet>""";

    /// <summary>
    /// A worksheet exercising all three FS-01 §2.3 outcomes in one part, plus
    /// <c>mc:Ignorable</c>:
    /// <list type="number">
    /// <item>a Choice requiring an unknown namespace, with a Fallback — the Fallback is read;</item>
    /// <item>the same Choice with no Fallback — the element is skipped and W1029 raised;</item>
    /// <item>a Choice requiring <c>x14ac</c>, which is in the understood set — the Choice wins
    /// over its own Fallback;</item>
    /// <item>an <c>x14ac:dyDescent</c> attribute on ordinary markup, declared ignorable, which
    /// must pass without a warning.</item>
    /// </list>
    /// </summary>
    private static string AlternateContentSheet()
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<worksheet xmlns="{TransitionalMain}" xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006" xmlns:x14ac="http://schemas.microsoft.com/office/spreadsheetml/2009/9/ac" xmlns:un="{NotUnderstoodNamespace}" mc:Ignorable="x14ac">""");
        xml.Append("<sheetData>");

        xml.Append("<mc:AlternateContent>");
        xml.Append(CultureInfo.InvariantCulture, $"""<mc:Choice Requires="un">{Row(1, "A1", RejectedChoiceText)}</mc:Choice>""");
        xml.Append(CultureInfo.InvariantCulture, $"<mc:Fallback>{Row(1, "A1", FallbackText)}</mc:Fallback>");
        xml.Append("</mc:AlternateContent>");

        xml.Append("<mc:AlternateContent>");
        xml.Append(CultureInfo.InvariantCulture, $"""<mc:Choice Requires="un">{Row(2, "A2", RejectedChoiceText)}</mc:Choice>""");
        xml.Append("</mc:AlternateContent>");

        xml.Append("<mc:AlternateContent>");
        xml.Append(CultureInfo.InvariantCulture, $"""<mc:Choice Requires="x14ac">{Row(3, "A3", UnderstoodChoiceText)}</mc:Choice>""");
        xml.Append(CultureInfo.InvariantCulture, $"<mc:Fallback>{Row(3, "A3", UnusedFallbackText)}</mc:Fallback>");
        xml.Append("</mc:AlternateContent>");

        xml.Append(CultureInfo.InvariantCulture, $"""<row r="4" x14ac:dyDescent="0.25"><c r="A4" t="inlineStr"><is><t>{PlainText}</t></is></c></row>""");
        xml.Append("</sheetData></worksheet>");
        return xml.ToString();
    }

    private static string Row(int row, string reference, string text) => string.Create(
        CultureInfo.InvariantCulture,
        $"""<row r="{row}"><c r="{reference}" t="inlineStr"><is><t>{text}</t></is></c></row>""");

    /// <summary>
    /// A minimal OLE compound file carrying <paramref name="streamName"/> as a UTF-16LE
    /// directory-entry name.
    /// </summary>
    /// <remarks>
    /// Synthetic, and deliberately so. FS-01 §1.1 rule 2 matches on the 8-byte signature and
    /// then scans a bounded window for the stream name — "the CFB directory is never parsed
    /// beyond this bounded name scan" — so a file with a conformant header and one directory
    /// sector exercises exactly the implemented rule. Building it here rather than committing a
    /// real password-protected workbook also keeps the fixture free of anyone's document and
    /// well under the 200 KB limit.
    /// </remarks>
    private static byte[] BuildCompoundFile(string streamName)
    {
        const int sectorSize = 512;
        byte[] file = new byte[sectorSize * 2];

        // [MS-CFB] §2.2 header. Only the signature is load-bearing for FS-01 §1.1; the rest is
        // filled with the values a real compound file carries so the fixture is not mistakable
        // for random bytes that happen to start correctly.
        ReadOnlySpan<byte> signature = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];
        signature.CopyTo(file);
        file[0x18] = 0x3E;   // minor version 0x003E
        file[0x1A] = 0x03;   // major version 3
        file[0x1C] = 0xFE;   // byte order 0xFFFE, little-endian
        file[0x1D] = 0xFF;
        file[0x1E] = 0x09;   // sector shift 0x0009 → 512-byte sectors
        file[0x20] = 0x06;   // mini sector shift 0x0006

        // The directory sector: one entry whose name is the UTF-16LE string the sniffer looks
        // for ([MS-CFB] §2.6.1 stores directory-entry names exactly this way).
        byte[] name = Encoding.Unicode.GetBytes(streamName);
        name.CopyTo(file, sectorSize);
        return file;
    }
}
