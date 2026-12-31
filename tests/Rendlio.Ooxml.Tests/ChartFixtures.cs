using System.Globalization;
using System.Text;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// One chart part of a fixture package: where it sits, the <c>c:chartSpace</c> (or dialect) body,
/// and the name the graphic frame that embeds it carries.
/// </summary>
/// <param name="PartName">The part name inside the package.</param>
/// <param name="Body">The part's XML, prologue excluded.</param>
/// <param name="FrameName">The <c>xdr:cNvPr/@name</c> of the graphic frame that embeds it.</param>
internal sealed record ChartSpec(string PartName, string Body, string FrameName);

/// <summary>
/// The generator behind <c>spec/fixtures/CHT/detect-families/*.xlsx</c> — FS-05 <b>§12</b>'s
/// detection table, one chart part per row.
/// </summary>
/// <remarks>
/// <para>Same division of labour as <see cref="LayoutFixtures"/> and <see cref="TextFixtures"/>:
/// FS-05 owns what the workbooks are <em>for</em> and its expectations live in
/// <c>tests/Rendlio.Charts.Tests</c>; this project owns only how a package is put together, which
/// is why the generator sits here beside the PARSE, IMG, STY, CF and LAY ones and shares their
/// <see cref="ZipBuilder"/>, their fixed entry order and their 1980-01-01 timestamps.</para>
/// <para><b>Three workbooks, because two of the rows cannot share a package with the others.</b>
/// A malformed chart part and a chart part in a dialect this engine does not read are both things
/// desktop Excel is entitled to refuse, and a fixture whose whole point is the eight well-formed
/// ChartML parts must not be refused along with them. So they are separate files, each with its own
/// row in <c>spec/excel-verdicts.json</c> — the same trade, and the same reason, as
/// <c>CF/cellis-cellref</c>'s second workbook.</para>
/// <para><b>Every chart part is written the way Excel writes one</b>, as far as the constructs §12
/// keys on go: a <c>c:ser</c> carries <c>c:idx</c>, <c>c:order</c>, a cached name, cached categories
/// and cached values; an axis carries its <c>c:axId</c>, <c>c:scaling</c>, <c>c:delete</c>,
/// <c>c:axPos</c> and <c>c:crossAx</c>, and a plot names the axes it crosses. None of that is read
/// by §12 — it reads element names — and all of it is there so the package is one Excel can open,
/// which is what makes the ledger row worth having.</para>
/// <para><b>The negative arms are in the same parts as the positive ones</b>, because a detection
/// rule with an ancestor or an attribute condition is only pinned when the same package holds the
/// case it must ignore: a <c>c:numFmt</c> inside a <c>c:dLbls</c> (not an axis format), a
/// <c>c:manualLayout</c> under a title (not the plot area's), a <c>c:dLbls</c> switched off by
/// <c>c:delete</c>, a <c>c:symbol val="none"</c>, a <c>c:smooth val="0"</c>, a
/// <c>c:explosion val="0"</c>, and a scatter chart's two value axes, which are its primary pair
/// rather than a secondary one.</para>
/// </remarks>
internal static partial class ChartFixtures
{
    /// <summary>FS-05 §12 — the detection table, one chart part per row.</summary>
    internal const string DetectFamilies = "CHT/detect-families";

    /// <summary>The eight well-formed ChartML parts.</summary>
    internal const string MainWorkbook = "input.xlsx";

    /// <summary>§12's W4020 row: one chart part that is not well-formed XML.</summary>
    internal const string MalformedWorkbook = "malformed.xlsx";

    /// <summary>§12's dialect row: one chart part whose root is outside the ChartML namespace.</summary>
    internal const string DialectWorkbook = "dialect.xlsx";

    /// <summary>The one sheet of every workbook here.</summary>
    internal const string SheetName = "Sales";

    /// <summary>The worksheet part of every workbook here.</summary>
    internal const string WorksheetPart = "xl/worksheets/sheet1.xml";

    /// <summary>The drawing part every sheet's <c>drawing/@r:id</c> resolves to.</summary>
    internal const string DrawingPart = "xl/drawings/drawing1.xml";

    /// <summary>
    /// The picture fill <c>xl/charts/chart1.xml</c> reaches through its own <c>.rels</c> — FS-01
    /// §2.1's chart-sourced-image boundary and FS-05 §12's last paragraph, in one part.
    /// </summary>
    internal const string ChartFillMedia = "xl/media/chartfill.bmp";

    /// <summary>The content type <c>xl/drawings/drawing1.xml</c> declares.</summary>
    internal const string DrawingContentType = "application/vnd.openxmlformats-officedocument.drawing+xml";

    /// <summary>The content type every chart part declares.</summary>
    internal const string ChartContentType =
        "application/vnd.openxmlformats-officedocument.drawingml.chart+xml";

    /// <summary>
    /// The namespace <see cref="DialectWorkbook"/>'s chart part is written in — a
    /// <c>urn:</c> name, so it can never be mistaken for a real chartEx URI. FS-05 <b>Open 13</b>
    /// recorded that no in-tree artefact stated the real one; RE-1240 has since settled that row on
    /// the rig and committed <c>spec/fixtures/CHT/chartex</c>, which states it. §12 still decides
    /// the row from "the root is not ChartML" rather than from a URI — which is what reaches a
    /// dialect no registry knows — so this fixture does not need one either.
    /// </summary>
    internal const string DialectNamespace = "urn:rendlio-tests:chart-dialect";

    private const string SpreadsheetDrawingNamespace =
        "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";

    private const string ChartNamespace = "http://schemas.openxmlformats.org/drawingml/2006/chart";

    /// <summary>Every fixture this generator can produce.</summary>
    /// <remarks>
    /// <see cref="DetectFamilies"/> is FS-05 §12's detection package; the four after it are §3.1's
    /// render fixtures, the next two §3.2's, the next six the cross-family render fixtures, then
    /// §3.4's, §3.3's and §3.5's (RE-1163), each in its own partial file. They share this type's <c>ZipBuilder</c>, its fixed
    /// entry order and its 1980-01-01 timestamps, and nothing else: a render fixture is assembled by
    /// <see cref="BuildRenderPackage"/>, which writes a theme and a style table the detection
    /// package deliberately has not got.
    /// </remarks>
    internal static IReadOnlyList<string> All =>
    [
        DetectFamilies,
        ColumnClusteredBasic,
        BarClusteredNegative,
        AxisAutoscaleMatrix,
        NoCacheDetect,
        LineMarkersGaps,
        SeriesColorCycle,
        AxisExplicit,
        CategoryLabelSkip,
        LegendPositions,
        NumFmtSourceLinked,
        TitleLegendText,
        UnsupportedDetect,
        AreaBasic,
        PieFirstSliceAng,
        ScatterStyles,
        ChartsheetChart,
    ];

    /// <summary>
    /// <see cref="MainWorkbook"/>'s chart parts, in the order the drawing embeds them. Which
    /// constructs each one is expected to yield is FS-05's business and lives in
    /// <c>Rendlio.Charts.Tests</c>; what is here is the markup.
    /// </summary>
    internal static IReadOnlyList<ChartSpec> MainCharts =>
    [
        new("xl/charts/chart1.xml", Pie(), "Pie 1"),
        new("xl/charts/chart2.xml", ColumnClustered(), "Column 2"),
        new("xl/charts/chart3.xml", BarClustered(), "Bar 3"),
        new("xl/charts/chart4.xml", LineWithMarkers(), "Line 4"),
        new("xl/charts/chart5.xml", LineStacked(), "Stacked 5"),
        new("xl/charts/chart6.xml", Scatter(), "Scatter 6"),
        new("xl/charts/chart7.xml", AreaWithSecondaryAxis(), "Area 7"),
        new("xl/charts/chart8.xml", Doughnut(), "Doughnut 8"),
    ];

    /// <summary>
    /// <see cref="MalformedWorkbook"/>'s one chart part: a complete <c>c:pieChart</c> followed by a
    /// <c>c:barChart</c> whose element is never closed. Truncation rather than a stray character,
    /// because that is what a file cut short by a failed save looks like, and because the position
    /// W4020 reports is then the end of the part.
    /// </summary>
    /// <remarks>
    /// The complete plot in front of the break is the point of the part, not padding: §12 keeps what
    /// it had already read, so a truncated chart still reports the constructs that were fully in the
    /// file (<c>F-CHT-pie</c>, <c>F-CHT-series-colors</c>) and does <em>not</em> report the one whose
    /// reading was cut off — a <c>c:barChart</c> is column-clustered only when its <c>c:barDir</c>
    /// and <c>c:grouping</c> were absent, and a truncation is not absence. Both halves are
    /// asserted.
    /// </remarks>
    internal static ChartSpec MalformedChart => new(
        "xl/charts/chart1.xml",
        string.Create(
            CultureInfo.InvariantCulture,
            $"""<c:chartSpace xmlns:c="{ChartNamespace}"><c:chart><c:plotArea><c:layout/><c:pieChart><c:ser/></c:pieChart><c:barChart>"""),
        "Truncated 1");

    /// <summary>
    /// <see cref="DialectWorkbook"/>'s one chart part: a <c>chartSpace</c> root in a namespace this
    /// engine does not read, which is the shape a <c>cx:</c> chartEx part has.
    /// </summary>
    internal static ChartSpec DialectChart => new(
        "xl/charts/chart1.xml",
        string.Create(
            CultureInfo.InvariantCulture,
            $"""<cx:chartSpace xmlns:cx="{DialectNamespace}"><cx:chartData/><cx:chart><cx:plotArea><cx:plotAreaRegion><cx:series layoutId="treemap"/></cx:plotAreaRegion></cx:plotArea></cx:chart></cx:chartSpace>"""),
        "Treemap 1");

    /// <summary>Every file one fixture directory holds, in a fixed order.</summary>
    /// <param name="fixture">One of the constants on this type.</param>
    /// <returns>The file name and bytes of each workbook.</returns>
    /// <exception cref="ArgumentOutOfRangeException">No such fixture.</exception>
    internal static IReadOnlyList<(string FileName, byte[] Bytes)> Files(string fixture) => fixture switch
    {
        DetectFamilies =>
        [
            (MainWorkbook, BuildPackage(MainCharts, chartFill: true)),
            (MalformedWorkbook, BuildPackage([MalformedChart], chartFill: false)),
            (DialectWorkbook, BuildPackage([DialectChart], chartFill: false)),
        ],
        ColumnClusteredBasic => [(MainWorkbook, BuildRenderPackage(ColumnClusteredBasicSheets))],
        BarClusteredNegative => [(MainWorkbook, BuildRenderPackage(BarClusteredNegativeSheets))],
        AxisAutoscaleMatrix => [(MainWorkbook, BuildRenderPackage(AxisAutoscaleMatrixSheets))],
        NoCacheDetect => [(MainWorkbook, BuildRenderPackage(NoCacheDetectSheets))],
        LineMarkersGaps => [(MainWorkbook, BuildRenderPackage(LineMarkersGapsSheets))],
        SeriesColorCycle => [(MainWorkbook, BuildRenderPackage(SeriesColorCycleSheets))],
        AxisExplicit => [(MainWorkbook, BuildRenderPackage(AxisExplicitSheets))],
        CategoryLabelSkip => [(MainWorkbook, BuildRenderPackage(CategoryLabelSkipSheets))],
        LegendPositions => [(MainWorkbook, BuildRenderPackage(LegendPositionsSheets))],
        NumFmtSourceLinked => [(MainWorkbook, BuildRenderPackage(NumFmtSourceLinkedSheets))],
        TitleLegendText => [(MainWorkbook, BuildRenderPackage(TitleLegendTextSheets))],
        UnsupportedDetect =>
        [
            (MainWorkbook, BuildRenderPackage(UnsupportedDetectSheets)),
            (DialectWorkbook, BuildRenderPackage(UnsupportedDialectSheets)),
        ],
        AreaBasic => [(MainWorkbook, BuildRenderPackage(AreaBasicSheets))],
        PieFirstSliceAng => [(MainWorkbook, BuildRenderPackage(PieFirstSliceAngSheets))],
        ScatterStyles =>
        [
            (MainWorkbook, BuildRenderPackage(ScatterStylesSheets, date1904: true)),
            (ScatterNoneWorkbook, BuildRenderPackage(ScatterNoneSheets)),
        ],
        ChartsheetChart => [(MainWorkbook, BuildChartsheetPackage())],
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown CHT fixture."),
    };

    /// <summary>The relationship id the drawing gives the chart part at <paramref name="index"/>.</summary>
    /// <param name="index">Position in the chart list.</param>
    /// <returns>The <c>c:chart/@r:id</c> value.</returns>
    internal static string ChartRelationshipId(int index) =>
        string.Create(CultureInfo.InvariantCulture, $"rId{index + 1}");

    /// <summary>
    /// One workbook, one worksheet with a small grid the cached series values quote, one drawing,
    /// and one graphic frame per chart part. No <c>xl/styles.xml</c> and no theme, for the reason
    /// <c>IMG/raster-transcode</c>'s README gives: neither is needed to anchor a chart, and the
    /// parts that are not the subject are the ones to leave out.
    /// </summary>
    private static byte[] BuildPackage(IReadOnlyList<ChartSpec> charts, bool chartFill)
    {
        var entries = new List<ZipEntrySpec>
        {
            ZipEntrySpec.Text("[Content_Types].xml", ContentTypes(charts, chartFill)),
            ZipEntrySpec.Text("_rels/.rels", PackageRels()),
            ZipEntrySpec.Text("xl/workbook.xml", Workbook()),
            ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", WorkbookRels()),
            ZipEntrySpec.Text(WorksheetPart, Worksheet()),
            ZipEntrySpec.Text("xl/worksheets/_rels/sheet1.xml.rels", WorksheetRels()),
            ZipEntrySpec.Text(DrawingPart, Drawing(charts)),
            ZipEntrySpec.Text("xl/drawings/_rels/drawing1.xml.rels", DrawingRels(charts)),
        };

        foreach (ChartSpec chart in charts)
        {
            entries.Add(ZipEntrySpec.Text(chart.PartName, Prologue + chart.Body));
        }

        if (chartFill)
        {
            // The chart's OWN relationships, which is what makes the media part chart-sourced
            // rather than drawing-sourced: FS-01 §2.1 keeps it out of F-IMG-* and FS-05 §12 is what
            // reports the chart it belongs to. Only chart1 has a .rels part, so the other seven
            // charts are also the control for it.
            entries.Add(ZipEntrySpec.Text("xl/charts/_rels/chart1.xml.rels", ChartRels()));
            entries.Add(new ZipEntrySpec(ChartFillMedia, ImageFixtures.Bmp()));
        }

        return ZipBuilder.BuildStored(entries);
    }

    private const string Prologue = """<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""";

    private static string ContentTypes(IReadOnlyList<ChartSpec> charts, bool chartFill)
    {
        var xml = new StringBuilder();
        xml.Append(Prologue);
        xml.Append(CultureInfo.InvariantCulture, $"""<Types xmlns="{OoxmlNamespaces.ContentTypes}">""");
        xml.Append(
            """<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>""");
        xml.Append("""<Default Extension="xml" ContentType="application/xml"/>""");

        if (chartFill)
        {
            xml.Append("""<Default Extension="bmp" ContentType="image/bmp"/>""");
        }

        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<Override PartName="/xl/workbook.xml" ContentType="{MainPartContentTypes.Workbook}"/>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<Override PartName="/{WorksheetPart}" ContentType="{SheetPartContentTypes.Worksheet}"/>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<Override PartName="/{DrawingPart}" ContentType="{DrawingContentType}"/>""");

        foreach (ChartSpec chart in charts)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<Override PartName="/{chart.PartName}" ContentType="{ChartContentType}"/>""");
        }

        xml.Append("</Types>");
        return xml.ToString();
    }

    private static string PackageRels() => string.Create(
        CultureInfo.InvariantCulture,
        $"""{Prologue}<Relationships xmlns="{OoxmlNamespaces.PackageRelationships}"><Relationship Id="rId1" Type="{OoxmlNamespaces.OfficeDocumentRelationships}/officeDocument" Target="xl/workbook.xml"/></Relationships>""");

    private static string Workbook() => string.Create(
        CultureInfo.InvariantCulture,
        $"""{Prologue}<workbook xmlns="{OoxmlNamespaces.SpreadsheetMl}" xmlns:r="{OoxmlNamespaces.OfficeDocumentRelationships}"><sheets><sheet name="{SheetName}" sheetId="1" r:id="rId1"/></sheets></workbook>""");

    private static string WorkbookRels() => string.Create(
        CultureInfo.InvariantCulture,
        $"""{Prologue}<Relationships xmlns="{OoxmlNamespaces.PackageRelationships}"><Relationship Id="rId1" Type="{OoxmlNamespaces.OfficeDocumentRelationships}/worksheet" Target="worksheets/sheet1.xml"/></Relationships>""");

    /// <summary>
    /// A four-row grid, so the cached series values below quote a range that is really there. The
    /// one <c>sheetView</c> is not decoration: an empty <c>sheetViews</c> is a construct desktop
    /// Excel refuses (RE-141), and the whole point of committing these bytes is that Excel opens
    /// them.
    /// </summary>
    private static string Worksheet() => string.Create(
        CultureInfo.InvariantCulture,
        $"""{Prologue}<worksheet xmlns="{OoxmlNamespaces.SpreadsheetMl}" xmlns:r="{OoxmlNamespaces.OfficeDocumentRelationships}"><dimension ref="A1:B4"/><sheetViews><sheetView workbookViewId="0"/></sheetViews><sheetData><row r="1"><c r="A1" t="inlineStr"><is><t>region</t></is></c><c r="B1" t="inlineStr"><is><t>revenue</t></is></c></row><row r="2"><c r="A2" t="inlineStr"><is><t>North</t></is></c><c r="B2"><v>1200</v></c></row><row r="3"><c r="A3" t="inlineStr"><is><t>South</t></is></c><c r="B3"><v>980</v></c></row><row r="4"><c r="A4" t="inlineStr"><is><t>East</t></is></c><c r="B4"><v>1540</v></c></row></sheetData><drawing r:id="rId1"/></worksheet>""");

    private static string WorksheetRels() => string.Create(
        CultureInfo.InvariantCulture,
        $"""{Prologue}<Relationships xmlns="{OoxmlNamespaces.PackageRelationships}"><Relationship Id="rId1" Type="{OoxmlNamespaces.OfficeDocumentRelationships}/drawing" Target="../drawings/drawing1.xml"/></Relationships>""");

    private static string ChartRels() => string.Create(
        CultureInfo.InvariantCulture,
        $"""{Prologue}<Relationships xmlns="{OoxmlNamespaces.PackageRelationships}"><Relationship Id="rId1" Type="{OoxmlNamespaces.OfficeDocumentRelationships}/image" Target="../media/chartfill.bmp"/></Relationships>""");

    /// <summary>
    /// One <c>twoCellAnchor</c> per chart part, each four columns further along so no two frames
    /// overlap. <c>twoCellAnchor</c> rather than <c>oneCellAnchor</c> because that is what Excel
    /// writes for a chart, and a chart's frame is the rectangle FS-05 §1 resolves.
    /// </summary>
    private static string Drawing(IReadOnlyList<ChartSpec> charts)
    {
        var xml = new StringBuilder();
        xml.Append(Prologue);
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<xdr:wsDr xmlns:xdr="{SpreadsheetDrawingNamespace}" xmlns:a="{OoxmlNamespaces.DrawingMl}" xmlns:r="{OoxmlNamespaces.OfficeDocumentRelationships}">""");

        for (int index = 0; index < charts.Count; index++)
        {
            int from = 3 + (index * 4);
            xml.Append("<xdr:twoCellAnchor>");
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<xdr:from><xdr:col>{from}</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>1</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from>""");
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<xdr:to><xdr:col>{from + 3}</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>16</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:to>""");
            xml.Append("""<xdr:graphicFrame macro="">""");
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<xdr:nvGraphicFramePr><xdr:cNvPr id="{index + 2}" name="{charts[index].FrameName}"/><xdr:cNvGraphicFramePr/></xdr:nvGraphicFramePr>""");
            xml.Append("""<xdr:xfrm><a:off x="0" y="0"/><a:ext cx="0" cy="0"/></xdr:xfrm>""");
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<a:graphic><a:graphicData uri="{ChartNamespace}"><c:chart xmlns:c="{ChartNamespace}" xmlns:r="{OoxmlNamespaces.OfficeDocumentRelationships}" r:id="{ChartRelationshipId(index)}"/></a:graphicData></a:graphic>""");
            xml.Append("</xdr:graphicFrame><xdr:clientData/></xdr:twoCellAnchor>");
        }

        xml.Append("</xdr:wsDr>");
        return xml.ToString();
    }

    private static string DrawingRels(IReadOnlyList<ChartSpec> charts)
    {
        var xml = new StringBuilder();
        xml.Append(Prologue);
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<Relationships xmlns="{OoxmlNamespaces.PackageRelationships}">""");

        for (int index = 0; index < charts.Count; index++)
        {
            // Relative to the declaring part's own directory, xl/drawings/, so one step up and back
            // down into xl/charts/. That is what makes the chart parts reachable *through the
            // drawing* rather than by their conventional names, which FS-01 §2 says are
            // illustrative — and a resolved name is what the graph keys the part on.
            string target = "../" + charts[index].PartName["xl/".Length..];
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<Relationship Id="{ChartRelationshipId(index)}" Type="{OoxmlNamespaces.OfficeDocumentRelationships}/chart" Target="{target}"/>""");
        }

        xml.Append("</Relationships>");
        return xml.ToString();
    }

    // ------------------------------------------------------------ the parts ---

    /// <summary>
    /// §12's pie row, and three of its negative arms. Positive: <c>c:pieChart</c>, <c>c:ser</c>,
    /// <c>c:explosion</c> above zero, a live <c>c:dLbls</c>, a <c>c:title</c>, a <c>c:legend</c>.
    /// Negative: the <c>c:numFmt</c> is inside the <c>c:dLbls</c> rather than an axis, and the
    /// <c>c:manualLayout</c> is the title's rather than the plot area's — this part has no
    /// <c>F-CHT-axis-numfmt</c> and no <c>F-CHT-manual-layout</c> in it.
    /// </summary>
    private static string Pie() => ChartSpace(
        title: """<c:title><c:tx><c:rich><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>Revenue share</a:t></a:r></a:p></c:rich></c:tx><c:layout><c:manualLayout><c:x val="0.25"/><c:y val="0.05"/></c:manualLayout></c:layout><c:overlay val="0"/></c:title><c:autoTitleDeleted val="0"/>""",
        layout: "<c:layout/>",
        plot: """<c:pieChart><c:varyColors val="1"/><c:ser><c:idx val="0"/><c:order val="0"/>"""
            + SeriesName()
            + """<c:explosion val="25"/><c:dLbls><c:numFmt formatCode="0.0%" sourceLinked="0"/><c:showVal val="1"/></c:dLbls>"""
            + SeriesData()
            + """</c:ser><c:firstSliceAng val="0"/></c:pieChart>""",
        axes: string.Empty,
        legend: true,
        pictureFill: true);

    /// <summary>
    /// §12's clustered-column row with both axis rows, gridlines and an axis number format. Both
    /// axes carry <c>c:delete val="0"</c>, so the deleted-axis arm in <see cref="Doughnut"/>'s
    /// neighbour <see cref="AreaWithSecondaryAxis"/> has a control.
    /// </summary>
    private static string ColumnClustered() => ChartSpace(
        title: """<c:autoTitleDeleted val="1"/>""",
        layout: "<c:layout/>",
        plot: """<c:barChart><c:barDir val="col"/><c:grouping val="clustered"/><c:varyColors val="0"/><c:ser><c:idx val="0"/><c:order val="0"/>"""
            + SeriesName()
            + SeriesData()
            + """</c:ser><c:gapWidth val="150"/><c:axId val="111111111"/><c:axId val="222222222"/></c:barChart>""",
        axes: CategoryAxis("111111111", "222222222", deleted: false)
            + ValueAxis("222222222", "111111111", gridlines: true, numberFormat: true, deleted: false),
        legend: false);

    /// <summary>
    /// §12's clustered-bar row. <c>c:grouping</c> is <em>absent</em> on purpose: §12 reads an absent
    /// grouping as clustered, and a part that stated it would not pin that half of the rule.
    /// </summary>
    private static string BarClustered() => ChartSpace(
        title: """<c:autoTitleDeleted val="1"/>""",
        layout: "<c:layout/>",
        plot: """<c:barChart><c:barDir val="bar"/><c:varyColors val="0"/><c:ser><c:idx val="0"/><c:order val="0"/>"""
            + SeriesName()
            + SeriesData()
            + """</c:ser><c:gapWidth val="150"/><c:axId val="111111111"/><c:axId val="222222222"/></c:barChart>""",
        axes: CategoryAxis("111111111", "222222222", deleted: false)
            + ValueAxis("222222222", "111111111", gridlines: false, numberFormat: false, deleted: false),
        legend: false);

    /// <summary>
    /// §12's line, markers, smooth and manual-layout rows, and the <c>c:dLbls</c> negative arm: the
    /// labels here are switched off by a <c>c:delete val="1"</c> that is a <em>direct child</em> of
    /// the <c>c:dLbls</c>, which §4.8 does not call a request for labels. The per-point
    /// <c>c:delete</c> inside the <c>c:dLbl</c> of <see cref="Scatter"/> is the other half.
    /// </summary>
    private static string LineWithMarkers() => ChartSpace(
        title: """<c:autoTitleDeleted val="1"/>""",
        layout: """<c:layout><c:manualLayout><c:layoutTarget val="inner"/><c:xMode val="edge"/><c:x val="0.1"/><c:y val="0.1"/><c:w val="0.8"/><c:h val="0.8"/></c:manualLayout></c:layout>""",
        plot: """<c:lineChart><c:grouping val="standard"/><c:varyColors val="0"/><c:ser><c:idx val="0"/><c:order val="0"/>"""
            + SeriesName()
            + """<c:marker><c:symbol val="circle"/><c:size val="5"/></c:marker>"""
            + SeriesData()
            + """<c:smooth val="1"/></c:ser><c:dLbls><c:delete val="1"/></c:dLbls><c:marker val="1"/><c:axId val="111111111"/><c:axId val="222222222"/></c:lineChart>""",
        axes: CategoryAxis("111111111", "222222222", deleted: false)
            + ValueAxis("222222222", "111111111", gridlines: false, numberFormat: false, deleted: false),
        legend: false);

    /// <summary>
    /// §12's stacked row, which is the same <c>c:lineChart</c> element as
    /// <see cref="LineWithMarkers"/> under a percentStacked grouping — so the two parts together
    /// pin that the grouping decides the row and the element alone does not. Its
    /// <c>c:smooth val="0"</c> is the smooth negative arm.
    /// </summary>
    private static string LineStacked() => ChartSpace(
        title: """<c:autoTitleDeleted val="1"/>""",
        layout: "<c:layout/>",
        plot: """<c:lineChart><c:grouping val="percentStacked"/><c:varyColors val="0"/><c:ser><c:idx val="0"/><c:order val="0"/>"""
            + SeriesName()
            + SeriesData()
            + """<c:smooth val="0"/></c:ser><c:marker val="0"/><c:axId val="111111111"/><c:axId val="222222222"/></c:lineChart>""",
        axes: CategoryAxis("111111111", "222222222", deleted: false)
            + ValueAxis("222222222", "111111111", gridlines: false, numberFormat: false, deleted: false),
        legend: false);

    /// <summary>
    /// §12's scatter row, and three negative arms in one part: a <c>c:symbol val="none"</c> draws no
    /// marker, a per-point <c>c:delete</c> inside a <c>c:dLbl</c> leaves the enclosing
    /// <c>c:dLbls</c> a live request, and a scatter's <b>two</b> <c>c:valAx</c> are its primary pair
    /// rather than a secondary one — the case §12's axis-count proxy must not fire on. The smooth
    /// row is reached here through <c>c:scatterStyle</c> rather than <c>c:smooth</c>.
    /// </summary>
    private static string Scatter() => ChartSpace(
        title: """<c:autoTitleDeleted val="1"/>""",
        layout: "<c:layout/>",
        plot: """<c:scatterChart><c:scatterStyle val="smoothMarker"/><c:varyColors val="0"/><c:ser><c:idx val="0"/><c:order val="0"/>"""
            + SeriesName()
            + """<c:marker><c:symbol val="none"/></c:marker><c:dLbls><c:dLbl><c:idx val="0"/><c:delete val="1"/></c:dLbl><c:showVal val="1"/></c:dLbls>"""
            + ScatterSeriesData()
            + """</c:ser><c:axId val="333333333"/><c:axId val="222222222"/></c:scatterChart>""",
        axes: ValueAxis("333333333", "222222222", gridlines: false, numberFormat: false, deleted: false)
            + ValueAxis("222222222", "333333333", gridlines: false, numberFormat: false, deleted: false),
        legend: false);

    /// <summary>
    /// §12's area, date-axis and secondary-axis rows. A <b>real</b> combo rather than an orphan
    /// third axis: the area plot is bound to the date/value pair and the line plot to a second
    /// category/value pair, which is what §1's rule is about and — measured — what desktop Excel
    /// will open. Four axis elements in one <c>c:plotArea</c> is what §12's count proxy fires on
    /// (Open 9). The <c>c:dateAx</c> carries <c>c:delete val="1"</c>: §4.4 keeps a deleted axis's
    /// scale, so the row is still reported, which is the arm a delete-guard on axes would break.
    /// </summary>
    private static string AreaWithSecondaryAxis() => ChartSpace(
        title: """<c:autoTitleDeleted val="1"/>""",
        layout: "<c:layout/>",
        plot: """<c:areaChart><c:grouping val="standard"/><c:varyColors val="0"/><c:ser><c:idx val="0"/><c:order val="0"/>"""
            + SeriesName()
            + SeriesData()
            + """</c:ser><c:axId val="444444444"/><c:axId val="222222222"/></c:areaChart>"""
            + """<c:lineChart><c:grouping val="standard"/><c:varyColors val="0"/><c:ser><c:idx val="1"/><c:order val="1"/>"""
            + SeriesName()
            + SeriesData()
            + """</c:ser><c:marker val="0"/><c:axId val="666666666"/><c:axId val="555555555"/></c:lineChart>""",
        axes: """<c:dateAx><c:axId val="444444444"/><c:scaling><c:orientation val="minMax"/></c:scaling><c:delete val="1"/><c:axPos val="b"/><c:crossAx val="222222222"/><c:baseTimeUnit val="months"/></c:dateAx>"""
            + ValueAxis("222222222", "444444444", gridlines: false, numberFormat: false, deleted: false)
            + CategoryAxis("666666666", "555555555", deleted: true)
            + ValueAxis("555555555", "666666666", gridlines: false, numberFormat: false, deleted: false),
        legend: false);

    /// <summary>
    /// §12's other-families row, and the explosion negative arm: <c>c:explosion val="0"</c> is not
    /// an explosion, so this part carries <c>F-CHT-other</c> and no <c>F-CHT-pie-explosion</c>.
    /// </summary>
    private static string Doughnut() => ChartSpace(
        title: """<c:autoTitleDeleted val="1"/>""",
        layout: "<c:layout/>",
        plot: """<c:doughnutChart><c:varyColors val="1"/><c:ser><c:idx val="0"/><c:order val="0"/>"""
            + SeriesName()
            + """<c:explosion val="0"/>"""
            + SeriesData()
            + """</c:ser><c:firstSliceAng val="0"/><c:holeSize val="50"/></c:doughnutChart>""",
        axes: string.Empty,
        legend: false);

    private static string CategoryAxis(string axisId, string crossId, bool deleted) => string.Create(
        CultureInfo.InvariantCulture,
        $"""<c:catAx><c:axId val="{axisId}"/><c:scaling><c:orientation val="minMax"/></c:scaling><c:delete val="{(deleted ? 1 : 0)}"/><c:axPos val="b"/><c:crossAx val="{crossId}"/></c:catAx>""");

    private static string ValueAxis(string axisId, string crossId, bool gridlines, bool numberFormat, bool deleted)
    {
        var xml = new StringBuilder();
        xml.Append(CultureInfo.InvariantCulture, $"""<c:valAx><c:axId val="{axisId}"/>""");
        xml.Append("""<c:scaling><c:orientation val="minMax"/></c:scaling>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<c:delete val="{(deleted ? 1 : 0)}"/>""");
        xml.Append("""<c:axPos val="l"/>""");

        if (gridlines)
        {
            xml.Append("<c:majorGridlines/>");
        }

        if (numberFormat)
        {
            xml.Append("""<c:numFmt formatCode="#,##0" sourceLinked="0"/>""");
        }

        xml.Append(CultureInfo.InvariantCulture, $"""<c:crossAx val="{crossId}"/></c:valAx>""");
        return xml.ToString();
    }

    /// <summary>
    /// The series name, cached. Split from the categories and values below because
    /// <c>CT_*Ser</c>'s sequence puts <c>c:tx</c> immediately after <c>c:order</c> and
    /// <c>c:cat</c>/<c>c:val</c> at the very end, with <c>c:explosion</c>, <c>c:marker</c> and
    /// <c>c:dLbls</c> in between — a series that spelled all three in one string could only be
    /// schema-valid for the parts that need nothing in between, and desktop Excel refuses the whole
    /// workbook over one out-of-order child. §12 reads none of these cached values; they are here
    /// because a chart Excel opens is a chart whose series resolve.
    /// </summary>
    private static string SeriesName() =>
        """<c:tx><c:strRef><c:f>Sales!$B$1</c:f><c:strCache><c:ptCount val="1"/><c:pt idx="0"><c:v>revenue</c:v></c:pt></c:strCache></c:strRef></c:tx>""";

    /// <summary>The cached categories and values, in <c>CT_*Ser</c>'s trailing position.</summary>
    private static string SeriesData() =>
        """<c:cat><c:strRef><c:f>Sales!$A$2:$A$4</c:f><c:strCache><c:ptCount val="3"/><c:pt idx="0"><c:v>North</c:v></c:pt><c:pt idx="1"><c:v>South</c:v></c:pt><c:pt idx="2"><c:v>East</c:v></c:pt></c:strCache></c:strRef></c:cat>"""
        + """<c:val><c:numRef><c:f>Sales!$B$2:$B$4</c:f><c:numCache><c:formatCode>General</c:formatCode><c:ptCount val="3"/><c:pt idx="0"><c:v>1200</c:v></c:pt><c:pt idx="1"><c:v>980</c:v></c:pt><c:pt idx="2"><c:v>1540</c:v></c:pt></c:numCache></c:numRef></c:val>""";

    /// <summary>§3.5's series data: <c>c:xVal</c> and <c>c:yVal</c> rather than cat/val.</summary>
    private static string ScatterSeriesData() =>
        """<c:xVal><c:numRef><c:f>Sales!$B$2:$B$4</c:f><c:numCache><c:formatCode>General</c:formatCode><c:ptCount val="3"/><c:pt idx="0"><c:v>1200</c:v></c:pt><c:pt idx="1"><c:v>980</c:v></c:pt><c:pt idx="2"><c:v>1540</c:v></c:pt></c:numCache></c:numRef></c:xVal>"""
        + """<c:yVal><c:numRef><c:f>Sales!$B$2:$B$4</c:f><c:numCache><c:formatCode>General</c:formatCode><c:ptCount val="3"/><c:pt idx="0"><c:v>1540</c:v></c:pt><c:pt idx="1"><c:v>980</c:v></c:pt><c:pt idx="2"><c:v>1200</c:v></c:pt></c:numCache></c:numRef></c:yVal>""";

    /// <summary>One <c>c:chartSpace</c>, assembled in <c>CT_ChartSpace</c>/<c>CT_Chart</c> order.</summary>
    /// <param name="title">The <c>c:title</c> plus <c>c:autoTitleDeleted</c>, or just the latter.</param>
    /// <param name="layout">The plot area's <c>c:layout</c>, empty or manual.</param>
    /// <param name="plot">The chart-type children, in document order.</param>
    /// <param name="axes">The axis elements, after the plots as <c>CT_PlotArea</c> requires.</param>
    /// <param name="legend">Whether to write a <c>c:legend</c>.</param>
    /// <param name="pictureFill">
    /// Whether the chart area is filled with the picture <see cref="ChartRels"/> points at. On for
    /// <see cref="Pie"/> alone, and it is what makes that media part <em>reachable</em> rather than
    /// merely declared: an <c>image</c> relationship no element embeds is markup Excel is entitled
    /// to reject, and FS-01 §2.1's chart-sourced boundary is only worth pinning against a picture
    /// fill a renderer would really have painted.
    /// </param>
    private static string ChartSpace(
        string title,
        string layout,
        string plot,
        string axes,
        bool legend,
        bool pictureFill = false)
    {
        var xml = new StringBuilder();
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<c:chartSpace xmlns:c="{ChartNamespace}" xmlns:a="{OoxmlNamespaces.DrawingMl}" xmlns:r="{OoxmlNamespaces.OfficeDocumentRelationships}"><c:chart>""");
        xml.Append(title);
        xml.Append("<c:plotArea>");
        xml.Append(layout);
        xml.Append(plot);
        xml.Append(axes);
        xml.Append("</c:plotArea>");

        if (legend)
        {
            xml.Append("""<c:legend><c:legendPos val="r"/><c:overlay val="0"/></c:legend>""");
        }

        xml.Append("""<c:plotVisOnly val="1"/><c:dispBlanksAs val="gap"/></c:chart>""");

        // CT_ChartSpace puts c:spPr after c:chart.
        if (pictureFill)
        {
            xml.Append(
                """<c:spPr><a:blipFill><a:blip r:embed="rId1"/><a:stretch><a:fillRect/></a:stretch></a:blipFill></c:spPr>""");
        }

        xml.Append("</c:chartSpace>");
        return xml.ToString();
    }
}
