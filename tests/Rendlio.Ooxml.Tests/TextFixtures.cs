using System.Globalization;
using System.Text;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The generator behind <c>spec/fixtures/TXT/*/input.xlsx</c>. Same contract as
/// <see cref="ParseFixtures"/>, <see cref="StyleFixtures"/> and <see cref="CfFixtures"/>: the
/// committed bytes are what the tests read, and this type exists so they can be rebuilt and
/// inspected rather than excavated.
/// </summary>
/// <remarks>
/// <para>
/// The expectations live in <c>tests/Rendlio.Text.Tests</c>, not here — FS-06 owns what these
/// workbooks are <em>for</em>, and this project owns only how a package is put together. The split
/// follows the fixture tree: an area's generator lives where the package helpers are, and its
/// assertions live where its FS module is implemented.
/// </para>
/// <para>
/// <b>No theme part.</b> These packages reference no theme colour and no scheme font, so a theme
/// would be a part nothing reads — and a hand-written theme is the single most expensive mistake
/// this tree has made (<c>spec/fixtures/README.md</c> §3: four of the five hand-written themes were
/// schema-incomplete and Excel refused every package carrying one). <c>CF/data-bar-classic-defaults</c>
/// is the precedent: no theme part, opens cleanly.
/// </para>
/// </remarks>
internal static class TextFixtures
{
    /// <summary>
    /// FS-06 §5 — the default-row-height derivation. A workbook whose Normal font is Carlito 11 pt
    /// which states <b>no <c>sheetFormatPr</c> at all</b> and no <c>@customHeight</c> on any row, so
    /// FS-03 §3.1 has no stored default to prefer and must derive one.
    /// </summary>
    internal const string MetricsDefaultRowHeight = "TXT/metrics-default-row-height";

    /// <summary>The one sheet of <see cref="MetricsDefaultRowHeight"/>.</summary>
    internal const string MetricsSheet = "Metrics";

    /// <summary>The Normal-style typeface <see cref="MetricsDefaultRowHeight"/> declares.</summary>
    /// <remarks>
    /// Carlito by name rather than Calibri, so the workbook needs no substitution to reach the face
    /// whose tables the assertions are computed from. FS-06 §3 maps Calibri onto Carlito anyway, but
    /// that mapping is <c>TXT/resolve-metric-subst</c>'s subject, not this fixture's — naming Carlito
    /// keeps one variable in the file.
    /// </remarks>
    internal const string MetricsFontName = "Carlito";

    /// <summary>The Normal-style size <see cref="MetricsDefaultRowHeight"/> declares, in points.</summary>
    internal const int MetricsFontSizePt = 11;

    /// <summary>The rows <see cref="MetricsDefaultRowHeight"/> writes, none of them stating a height.</summary>
    /// <remarks>
    /// Text a reader who opens the workbook can use, and deliberately <b>not</b> the names of the
    /// markup the fixture is about: a cell reading "no sheetFormatPr" would put that element's name
    /// inside a package whose whole claim is that the name does not occur, and any check phrased as
    /// a substring search would then be satisfied by the prose. The real assertion walks the XML
    /// (<c>DefaultRowHeightTests</c>), but the bytes should not be able to mislead a grep either.
    /// </remarks>
    private static readonly string[] MetricsRows =
    [
        "Normal font: Carlito 11 pt",
        "This sheet states no default row height",
        "No row fixes its own height",
    ];

    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private const string OfficeDocumentRelationships =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    private const string StylesContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml";

    /// <summary>Every fixture this generator can produce.</summary>
    internal static IReadOnlyList<string> All => [MetricsDefaultRowHeight];

    /// <summary>Builds a fixture's <c>input.xlsx</c>.</summary>
    /// <param name="fixture">The <c>AREA/name</c> id of one of <see cref="All"/>.</param>
    /// <returns>The container bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not one this generator knows.</exception>
    internal static byte[] Build(string fixture) => fixture switch
    {
        MetricsDefaultRowHeight => BuildMetricsDefaultRowHeight(),
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown TXT fixture."),
    };

    /// <summary>Builds <see cref="MetricsDefaultRowHeight"/>.</summary>
    /// <returns>The container bytes.</returns>
    private static byte[] BuildMetricsDefaultRowHeight() =>
        TestPackage.Of(
        [
            ("[Content_Types].xml", TestPackage.ContentTypes(
                ("/xl/workbook.xml", TestPackage.WorkbookType),
                ("/xl/worksheets/sheet1.xml", TestPackage.WorksheetType),
                ("/xl/styles.xml", StylesContentType))),
            ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
            ("xl/workbook.xml", Workbook(MetricsSheet)),
            ("xl/_rels/workbook.xml.rels", TestPackage.Rels(
                Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml"),
                Rel.Office("rId2", "styles", "styles.xml"))),
            ("xl/worksheets/sheet1.xml", MetricsSheetXml()),
            ("xl/styles.xml", NormalFontStyles(MetricsFontName, MetricsFontSizePt)),
        ]);

    /// <summary>
    /// A workbook part naming its one sheet. <c>TestPackage.Workbook</c> hard-codes the name, and
    /// these packages are opened by hand in Excel for the ledger probe — a named sheet is what a
    /// reader looking at the file sees first.
    /// </summary>
    /// <param name="sheetName">The sheet's <c>@name</c>.</param>
    /// <returns>The part's content.</returns>
    private static string Workbook(string sheetName) => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="{Main}" xmlns:r="{OfficeDocumentRelationships}"><sheets><sheet name="{sheetName}" sheetId="1" r:id="rId1"/></sheets></workbook>""");

    /// <summary>The worksheet part of <see cref="MetricsDefaultRowHeight"/>.</summary>
    /// <returns>The part's content.</returns>
    private static string MetricsSheetXml()
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<worksheet xmlns="{Main}">""");

        // CT_Worksheet's sequence is fixed and this file has to satisfy desktop Excel's schema check
        // rather than only Rendlio's forward read: dimension, sheetViews, then sheetData.
        xml.Append(CultureInfo.InvariantCulture, $"""<dimension ref="A1:A{MetricsRows.Length}"/>""");
        xml.Append("""<sheetViews><sheetView workbookViewId="0"/></sheetViews>""");

        // *** No sheetFormatPr. *** That absence is the whole fixture. The schema makes
        // @defaultRowHeight required once the element exists (FS-03 §3.1), so an empty sheetFormatPr
        // could not express "this workbook states no default" — only omitting the element can. Its
        // slot in CT_Worksheet's sequence is right here, between sheetViews and cols.
        //
        // No `cols` either: a stated column width would put a second derived quantity in a fixture
        // about one, and FS-03 §2's default column width has its own.
        xml.Append("<sheetData>");
        for (int index = 0; index < MetricsRows.Length; index++)
        {
            // No @ht and no @customHeight on any row — a row that fixed its own height is one
            // FS-03 §3.1 uses exactly and never derives for, which would make the fixture inert.
            xml.Append(CultureInfo.InvariantCulture, $"""<row r="{index + 1}">""");
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<c r="A{index + 1}" t="inlineStr"><is><t>{MetricsRows[index]}</t></is></c>""");
            xml.Append("</row>");
        }

        xml.Append("</sheetData>");
        xml.Append("</worksheet>");
        return xml.ToString();
    }

    /// <summary>
    /// The smallest <c>styles.xml</c> desktop Excel accepts without repairing, with the Normal
    /// style's font stated: one font, the two fills its writer always emits (<c>none</c> then
    /// <c>gray125</c>), one border, and <c>Normal</c> at <c>xfId</c> 0 over font 0.
    /// </summary>
    /// <remarks>
    /// The <c>cellStyle</c> row is what makes font 0 the <em>Normal</em> font rather than merely the
    /// first one, which is the input FS-06 §5's derivation is keyed to (FS-01 §6.1). No colour here
    /// is referenced by anything, so the package needs no theme part.
    /// </remarks>
    /// <param name="fontName">The typeface the one font states.</param>
    /// <param name="sizePt">The size the one font states, in points.</param>
    /// <returns>The part's content.</returns>
    private static string NormalFontStyles(string fontName, int sizePt) => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="{Main}"><fonts count="1"><font><sz val="{sizePt}"/><name val="{fontName}"/><family val="2"/></font></fonts><fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills><borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/></cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>""");
}
