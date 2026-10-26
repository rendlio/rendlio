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
    /// FS-03 §5.1–§5.2 — the paper table, the explicit-dimension override and the landscape swap,
    /// with §5.5's silently-ignored attributes and §10's screen-only artefacts riding along so that
    /// their silence is observable rather than assumed.
    /// </summary>
    internal const string PaperOrientation = "LAY/paper-orientation";

    /// <summary>FS-03 §5.3 step 1 — the fixed-scale clamp, and the fit branch that skips it.</summary>
    internal const string ScaleClamp = "LAY/scale-clamp";

    /// <summary><see cref="PaperOrientation"/>'s four sheets, in workbook order.</summary>
    internal static IReadOnlyList<string> PaperSheets { get; } =
        ["A4Landscape", "UnknownCode", "ExplicitDimensions", "Default"];

    /// <summary><see cref="ScaleClamp"/>'s four sheets, in workbook order.</summary>
    internal static IReadOnlyList<string> ScaleSheets { get; } =
        ["TooLarge", "TooSmall", "InRange", "FitMode"];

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
    /// The six <c>pageMargins</c> attributes, stated in full on every sheet that has the element.
    /// </summary>
    /// <remarks>
    /// All six or none: each one is individually required, and omitting any single one is what makes
    /// <c>PARSE/print-settings</c> a workbook desktop Excel refuses
    /// (<c>docs/internal/oracle-probes/FS-01-merged-overlap-and-print-settings-refusals.md</c> §3).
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

    /// <summary>Every fixture this generator can produce.</summary>
    internal static IReadOnlyList<string> All => [PaperOrientation, ScaleClamp];

    /// <summary>Builds a fixture's <c>input.xlsx</c>.</summary>
    /// <param name="fixture">The <c>AREA/name</c> id of one of <see cref="All"/>.</param>
    /// <returns>The container bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not one this generator knows.</exception>
    internal static byte[] Build(string fixture) => fixture switch
    {
        PaperOrientation => Package(PaperSheets, PaperOrientationSheets()),
        ScaleClamp => Package(ScaleSheets, ScaleClampSheets()),
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown LAY fixture."),
    };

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
