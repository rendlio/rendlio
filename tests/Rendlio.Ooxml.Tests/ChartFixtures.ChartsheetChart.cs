using System.Globalization;
using System.Text;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <c>CHT/chartsheet-chart</c> — one chart hosted on a chartsheet rather than in a worksheet's
/// drawing: FS-05 §12's detection and §3.1's render reached through FS-01 §2.1's
/// <c>chartsheet</c> relationship, on the page FS-03 §4.3 gives a chartsheet.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why a CHT fixture needs a chartsheet of its own.</b> Every other CHT workbook anchors its
/// charts in a worksheet's drawing, so a chart reached only through
/// <c>xl/chartsheets/sheetN.xml.rels → xl/drawings/drawingN.xml → xl/charts/chartN.xml</c> was a
/// path FS-05's own suite never walked — and the path FS-01's part graph did not follow until it
/// gained the relationship row, which is why charts on chartsheets reported no <c>F-CHT-*</c> tag at
/// all (RE-1941, RE-1163).
/// </para>
/// <para>
/// <b>The chart is <c>CHT/column-clustered-basic</c>'s</b> — the same
/// <see cref="ColumnClusteredBasicChart"/> over the same grid and the same caches — so what a
/// reader compares between the two goldens is the host and the frame, and nothing FS-05 §2 reads
/// about the chart itself. Its <c>c:f</c> name the cells of the data sheet, called <c>Data</c>, that
/// hold the cached names and values: desktop Excel evaluates them and replaces the caches, FS-05 does
/// not, so the two agree only where the references do.
/// </para>
/// <para>
/// <b>The chartsheet is written the way desktop Excel writes a new one</b> (FS-03's chartsheet
/// probe, §3.9): <c>pageMargins</c> at the Normal preset, <c>pageSetup orientation="landscape"</c>,
/// and one <c>xdr:absoluteAnchor</c> at <c>xdr:pos</c> (0, 0). Its <c>xdr:ext</c> is a round
/// 648 × 432 pt rather than the size Excel's own save picked, so the page rectangle is arithmetic:
/// the body's corner (50.4, 54) plus the position, at the anchor's own size. No
/// <c>printerSettings</c> part, for <c>LayoutFixtures</c>' reason, and no <c>headerFooter</c>,
/// because a new chartsheet has none. <c>LAY/chartsheet-page</c> is the fixture that states a
/// position other than zero, its own margins and a header and footer.
/// </para>
/// </remarks>
internal static partial class ChartFixtures
{
    /// <summary>One chart on a chartsheet, after a data sheet.</summary>
    internal const string ChartsheetChart = "CHT/chartsheet-chart";

    /// <summary>
    /// The worksheet the chart's references and caches quote — the first sheet, and the first page.
    /// </summary>
    internal const string ChartsheetDataSheetName = "Data";

    /// <summary>The chartsheet — the second sheet, and the second page.</summary>
    internal const string ChartsheetSheetName = "Chart";

    /// <summary>The chart frame's <c>xdr:cNvPr/@name</c>.</summary>
    internal const string ChartsheetFrameName = "Chart 1";

    /// <summary>The frame's <c>xdr:ext/@cx</c>: 648 pt.</summary>
    internal const long ChartsheetFrameWidthEmu = 8_229_600;

    /// <summary>The frame's <c>xdr:ext/@cy</c>: 432 pt.</summary>
    internal const long ChartsheetFrameHeightEmu = 5_486_400;

    /// <summary>The one chart part, reached through the chartsheet's drawing.</summary>
    private static ChartSpec ChartsheetChartPart =>
        new("xl/charts/chart1.xml", ColumnClusteredBasicChart(), ChartsheetFrameName);

    /// <summary>The data sheet: <c>CHT/column-clustered-basic</c>'s grid, with no drawing.</summary>
    private static RenderSheet ChartsheetDataSheet =>
        new(
            ChartsheetDataSheetName,
            Grid(ColumnClusteredCategories, ColumnClusteredSeriesNames, ColumnClusteredValues),
            []);

    /// <summary>
    /// <see cref="ChartsheetChart"/>'s <c>input.xlsx</c>: the data worksheet, the chartsheet, its
    /// drawing, the chart, a theme and a style table, in a fixed entry order.
    /// </summary>
    /// <returns>The container bytes, packed stored (<c>spec/fixtures/README.md</c> §4).</returns>
    private static byte[] BuildChartsheetPackage()
    {
        ChartSpec chart = ChartsheetChartPart;

        return ZipBuilder.BuildStored(new List<ZipEntrySpec>
        {
            ZipEntrySpec.Text("[Content_Types].xml", ChartsheetContentTypes(chart)),
            ZipEntrySpec.Text("_rels/.rels", PackageRels()),
            ZipEntrySpec.Text("xl/workbook.xml", ChartsheetWorkbook()),
            ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", ChartsheetWorkbookRels()),
            ZipEntrySpec.Text("xl/worksheets/sheet1.xml", RenderWorksheet(ChartsheetDataSheet, drawing: false)),
            ZipEntrySpec.Text("xl/chartsheets/sheet1.xml", ChartsheetPart()),
            ZipEntrySpec.Text(
                "xl/chartsheets/_rels/sheet1.xml.rels",
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"""{Prologue}<Relationships xmlns="{OoxmlNamespaces.PackageRelationships}"><Relationship Id="rId1" Type="{OoxmlNamespaces.OfficeDocumentRelationships}/drawing" Target="../drawings/drawing1.xml"/></Relationships>""")),
            ZipEntrySpec.Text("xl/drawings/drawing1.xml", ChartsheetDrawing(chart)),
            ZipEntrySpec.Text("xl/drawings/_rels/drawing1.xml.rels", DrawingRels([chart])),
            ZipEntrySpec.Text(chart.PartName, Prologue + chart.Body),
            ZipEntrySpec.Text("xl/theme/theme1.xml", RenderTheme()),
            ZipEntrySpec.Text("xl/styles.xml", RenderStyles()),
        });
    }

    private static string ChartsheetContentTypes(ChartSpec chart)
    {
        var xml = new StringBuilder();
        xml.Append(Prologue);
        xml.Append(CultureInfo.InvariantCulture, $"""<Types xmlns="{OoxmlNamespaces.ContentTypes}">""");
        xml.Append(
            """<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>""");
        xml.Append("""<Default Extension="xml" ContentType="application/xml"/>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<Override PartName="/xl/workbook.xml" ContentType="{MainPartContentTypes.Workbook}"/>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<Override PartName="/xl/worksheets/sheet1.xml" ContentType="{SheetPartContentTypes.Worksheet}"/>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<Override PartName="/xl/chartsheets/sheet1.xml" ContentType="{SheetPartContentTypes.Chartsheet}"/>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<Override PartName="/xl/drawings/drawing1.xml" ContentType="{DrawingContentType}"/>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<Override PartName="/{chart.PartName}" ContentType="{ChartContentType}"/>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<Override PartName="/xl/theme/theme1.xml" ContentType="{ThemeContentType}"/>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<Override PartName="/xl/styles.xml" ContentType="{StylesContentType}"/>""");
        xml.Append("</Types>");
        return xml.ToString();
    }

    private static string ChartsheetWorkbook() => string.Create(
        CultureInfo.InvariantCulture,
        $"""{Prologue}<workbook xmlns="{OoxmlNamespaces.SpreadsheetMl}" xmlns:r="{OoxmlNamespaces.OfficeDocumentRelationships}"><sheets><sheet name="{ChartsheetDataSheetName}" sheetId="1" r:id="rId1"/><sheet name="{ChartsheetSheetName}" sheetId="2" r:id="rId2"/></sheets></workbook>""");

    /// <summary>
    /// The worksheet, then the chartsheet by FS-01 §2.1's <c>chartsheet</c> relationship type, then
    /// the theme and the style table.
    /// </summary>
    private static string ChartsheetWorkbookRels() => string.Create(
        CultureInfo.InvariantCulture,
        $"""{Prologue}<Relationships xmlns="{OoxmlNamespaces.PackageRelationships}"><Relationship Id="rId1" Type="{OoxmlNamespaces.OfficeDocumentRelationships}/worksheet" Target="worksheets/sheet1.xml"/><Relationship Id="rId2" Type="{OoxmlNamespaces.OfficeDocumentRelationships}/chartsheet" Target="chartsheets/sheet1.xml"/><Relationship Id="rId3" Type="{OoxmlNamespaces.OfficeDocumentRelationships}/theme" Target="theme/theme1.xml"/><Relationship Id="rId4" Type="{OoxmlNamespaces.OfficeDocumentRelationships}/styles" Target="styles.xml"/></Relationships>""");

    /// <summary>
    /// The chartsheet part, in <c>CT_Chartsheet</c>'s sequence: <c>sheetViews</c> (required, and
    /// never empty — <c>spec/fixtures/README.md</c> §3), the Normal preset's margins, landscape, and
    /// the <c>drawing</c> the schema requires and desktop Excel refuses a chartsheet without.
    /// </summary>
    private static string ChartsheetPart() => string.Create(
        CultureInfo.InvariantCulture,
        $"""{Prologue}<chartsheet xmlns="{OoxmlNamespaces.SpreadsheetMl}" xmlns:r="{OoxmlNamespaces.OfficeDocumentRelationships}"><sheetViews><sheetView workbookViewId="0"/></sheetViews><pageMargins left="0.7" right="0.7" top="0.75" bottom="0.75" header="0.3" footer="0.3"/><pageSetup orientation="landscape"/><drawing r:id="rId1"/></chartsheet>""");

    /// <summary>
    /// One <c>xdr:absoluteAnchor</c> at the origin around one chart frame — the anchor desktop Excel
    /// writes on a chartsheet. Its <c>xdr:xfrm</c> is a placeholder at zero, as in every other CHT
    /// drawing here: FS-03 §14 resolves the anchor and never the frame transform.
    /// </summary>
    private static string ChartsheetDrawing(ChartSpec chart)
    {
        var xml = new StringBuilder();
        xml.Append(Prologue);
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<xdr:wsDr xmlns:xdr="{SpreadsheetDrawingNamespace}" xmlns:a="{OoxmlNamespaces.DrawingMl}" xmlns:r="{OoxmlNamespaces.OfficeDocumentRelationships}">""");
        xml.Append("<xdr:absoluteAnchor>");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<xdr:pos x="0" y="0"/><xdr:ext cx="{ChartsheetFrameWidthEmu}" cy="{ChartsheetFrameHeightEmu}"/>""");
        xml.Append("""<xdr:graphicFrame macro="">""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<xdr:nvGraphicFramePr><xdr:cNvPr id="2" name="{chart.FrameName}"/><xdr:cNvGraphicFramePr/></xdr:nvGraphicFramePr>""");
        xml.Append("""<xdr:xfrm><a:off x="0" y="0"/><a:ext cx="0" cy="0"/></xdr:xfrm>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<a:graphic><a:graphicData uri="{ChartNamespace}"><c:chart xmlns:c="{ChartNamespace}" xmlns:r="{OoxmlNamespaces.OfficeDocumentRelationships}" r:id="{ChartRelationshipId(0)}"/></a:graphicData></a:graphic>""");
        xml.Append("</xdr:graphicFrame><xdr:clientData/></xdr:absoluteAnchor>");
        xml.Append("</xdr:wsDr>");
        return xml.ToString();
    }
}
