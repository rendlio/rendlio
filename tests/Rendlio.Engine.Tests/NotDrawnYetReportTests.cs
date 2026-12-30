using System.IO.Compression;
using System.Text;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// What a report says of two things Excel prints and this engine does not make yet, over one small workbook:
/// the chart of a chart sheet (FS-05 §12) and the link of a picture or shape (FS-03 §15.3).
/// </summary>
public sealed class NotDrawnYetReportTests
{
    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Drawing = "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";
    private const string DrawingMl = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string Chart = "http://schemas.openxmlformats.org/drawingml/2006/chart";

    [Fact]
    public void The_chart_of_a_chart_sheet_that_prints_is_named_as_missing()
    {
        CompatibilityReport report = Convert(Workbook());

        report.Result.ExitCode.ShouldBe(2);
        Of(report, Features.F_LAY_Chartsheet).Status.ShouldBe(FeatureStatus.Unsupported);
        foreach (string id in new[] { Features.F_CHT_ColumnClustered, Features.F_CHT_AxisValue, Features.F_CHT_Legend })
        {
            FeatureEntry entry = Of(report, id);
            entry.Status.ShouldBe(FeatureStatus.Unsupported, id);
            entry.Count.ShouldBe(1, id);
            entry.Locations.ShouldHaveSingleItem().ObjectId.ShouldBe("xl/charts/chart1.xml");
        }

        // The part is known, so nothing calls it an unknown one.
        report.Warnings.Select(static warning => warning.Code).ShouldNotContain("W1009");
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void The_chart_of_a_chart_sheet_nobody_asked_for_is_not_missing(bool hidden, bool select)
    {
        // Hidden, or left out by --sheets: as the sheet itself, and the run does not end in exit code 2.
        CompatibilityReport report = Convert(Workbook(hidden), sheets: select ? ["Data"] : null);

        report.Result.ExitCode.ShouldBe(1);
        Of(report, Features.F_LAY_Chartsheet).Status.ShouldBe(FeatureStatus.Skipped);
        FeatureEntry chart = Of(report, Features.F_CHT_ColumnClustered);
        chart.Status.ShouldBe(FeatureStatus.Skipped);
        chart.Detail.ShouldNotBeNull().ShouldContain("outside the print selection");
    }

    [Fact]
    public void A_diagnose_names_the_chart_of_a_chart_sheet_as_well()
    {
        CompatibilityReport report = Diagnose(Workbook());

        report.Result.ExitCode.ShouldBe(2);
        Of(report, Features.F_CHT_ColumnClustered).Status.ShouldBe(FeatureStatus.Unsupported);
    }

    [Fact]
    public void Every_picture_and_shape_that_is_a_link_and_prints_is_named()
    {
        // "Off" is hidden, "Screen" does not print with its sheet, and "Plain" is no link. In the group, "Ghost"
        // is hidden and "Lost" stands in a group that is, so neither prints; "Deep" is a group further down.
        string[] named = ["Data!A1 Button", "Data!A1 Inner", "Data!A1 Deep", "Data!A1 Logo"];

        FeatureEntry converted = Of(Convert(Workbook(), sheets: ["Data"]), Features.F_LAY_DrawingLinks);
        converted.Status.ShouldBe(FeatureStatus.Approximated);
        converted.Count.ShouldBe(named.Length);
        Named(converted).ShouldBe(named, ignoreOrder: true);

        Named(Of(Diagnose(Workbook()), Features.F_LAY_DrawingLinks)).ShouldBe(named, ignoreOrder: true);
    }

    [Fact]
    public void Pictures_of_the_pages_have_nothing_to_click_and_no_such_entry()
    {
        CompatibilityReport report = Convert(Workbook(), sheets: ["Data"], format: OutputFormat.Png);

        report.Features.ShouldNotContain(static entry => entry.Id == Features.F_LAY_DrawingLinks);
    }

    private static FeatureEntry Of(CompatibilityReport report, string id) =>
        report.Features.Where(entry => entry.Id == id).ShouldHaveSingleItem();

    private static string[] Named(FeatureEntry entry) =>
        [.. entry.Locations.Select(static one => $"{one.Sheet}!{one.Ref} {one.ObjectId}")];

    private static CompatibilityReport Convert(
        byte[] workbook,
        IReadOnlyList<string>? sheets = null,
        OutputFormat format = OutputFormat.Pdf)
    {
        using var output = new OutputDirectory();
        string path = output.PathTo("input.xlsx");
        File.WriteAllBytes(path, workbook);
        return ConversionEngine.Convert(
            ConversionRun.Request(path, ConversionRun.Options(sheets: sheets, format: format)),
            WorkbookConversion.ForFile(
                path,
                format == OutputFormat.Png
                    ? ConversionDestination.ToDirectory(output.FullPath)
                    : ConversionDestination.ToFile(output.PathTo(ConversionRun.DocumentName))),
            static _ => { }).Report;
    }

    private static CompatibilityReport Diagnose(byte[] workbook)
    {
        using var output = new OutputDirectory();
        string path = output.PathTo("input.xlsx");
        File.WriteAllBytes(path, workbook);
        return ConversionEngine.Convert(
            ConversionRun.Request(path, ConversionRun.Options()) with { Mode = ReportMode.Diagnose },
            WorkbookInspection.ForFile(path, RecalcEngineSources.None),
            static _ => { }).Report;
    }

    /// <summary>A sheet with a cell, shapes, a group and a picture, and a chart sheet after it.</summary>
    private static byte[] Workbook(bool chartHidden = false)
    {
        const string Link = """<a:hlinkClick r:id="rId1"/>""";
        string shapes = string.Concat(
            Anchor(Shape("Button", Link)),
            Anchor(Shape("Plain", string.Empty)),
            Anchor(Shape("Off", Link, """ hidden="1" """)),
            Anchor(Shape("Screen", Link), """ fPrintsWithSheet="0" """),
            Anchor(Group(
                "Group",
                Shape("Inner", Link)
                + Shape("Ghost", Link, """ hidden="1" """)
                + Group("Below", Shape("Deep", Link))
                + Group("Gone", Shape("Lost", Link), """ hidden="1" """))),
            Anchor(
                $"""<xdr:pic><xdr:nvPicPr><xdr:cNvPr id="9" name="Logo">{Link}</xdr:cNvPr><xdr:cNvPicPr/></xdr:nvPicPr><xdr:blipFill><a:blip r:embed="rId2"/><a:stretch><a:fillRect/></a:stretch></xdr:blipFill><xdr:spPr><a:xfrm>{Box}</a:xfrm></xdr:spPr></xdr:pic>"""));

        using var bytes = new MemoryStream();
        using (var zip = new ZipArchive(bytes, ZipArchiveMode.Create, leaveOpen: true))
        {
            Text(zip, "[Content_Types].xml", """
                <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Default Extension="png" ContentType="image/png"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/><Override PartName="/xl/chartsheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.chartsheet+xml"/><Override PartName="/xl/drawings/drawing1.xml" ContentType="application/vnd.openxmlformats-officedocument.drawing+xml"/><Override PartName="/xl/drawings/drawing2.xml" ContentType="application/vnd.openxmlformats-officedocument.drawing+xml"/><Override PartName="/xl/charts/chart1.xml" ContentType="application/vnd.openxmlformats-officedocument.drawingml.chart+xml"/></Types>
                """);
            Text(zip, "_rels/.rels", Rels(("officeDocument", "xl/workbook.xml")));
            Text(zip, "xl/workbook.xml", $"""
                <workbook xmlns="{Main}" xmlns:r="{Office}"><sheets><sheet name="Data" sheetId="1" r:id="rId1"/><sheet name="Chart" sheetId="2" {(chartHidden ? "state=\"hidden\" " : string.Empty)}r:id="rId2"/></sheets></workbook>
                """);
            Text(zip, "xl/_rels/workbook.xml.rels", Rels(("worksheet", "worksheets/sheet1.xml"), ("chartsheet", "chartsheets/sheet1.xml")));
            Text(zip, "xl/worksheets/sheet1.xml", $"""
                <worksheet xmlns="{Main}" xmlns:r="{Office}"><sheetData><row r="1"><c r="A1"><v>1</v></c></row></sheetData><drawing r:id="rId1"/></worksheet>
                """);
            Text(zip, "xl/worksheets/_rels/sheet1.xml.rels", Rels(("drawing", "../drawings/drawing1.xml")));
            Text(zip, "xl/drawings/drawing1.xml", $"""<xdr:wsDr xmlns:xdr="{Drawing}" xmlns:a="{DrawingMl}" xmlns:r="{Office}">{shapes}</xdr:wsDr>""");
            Text(zip, "xl/drawings/_rels/drawing1.xml.rels", Rels(("hyperlink", "https://shop.example/"), ("image", "../media/image1.png")));
            using (Stream picture = zip.CreateEntry("xl/media/image1.png").Open())
            {
                picture.Write(System.Convert.FromBase64String(
                    "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg=="));
            }

            Text(zip, "xl/chartsheets/sheet1.xml", $"""<chartsheet xmlns="{Main}" xmlns:r="{Office}"><sheetViews><sheetView workbookViewId="0"/></sheetViews><drawing r:id="rId1"/></chartsheet>""");
            Text(zip, "xl/chartsheets/_rels/sheet1.xml.rels", Rels(("drawing", "../drawings/drawing2.xml")));
            Text(zip, "xl/drawings/drawing2.xml", $"""
                <xdr:wsDr xmlns:xdr="{Drawing}" xmlns:a="{DrawingMl}"><xdr:absoluteAnchor><xdr:pos x="0" y="0"/><xdr:ext cx="9296400" cy="6070600"/><xdr:graphicFrame macro=""><xdr:nvGraphicFramePr><xdr:cNvPr id="2" name="Chart 1"/><xdr:cNvGraphicFramePr/></xdr:nvGraphicFramePr><xdr:xfrm><a:off x="0" y="0"/><a:ext cx="0" cy="0"/></xdr:xfrm><a:graphic><a:graphicData uri="{Chart}"><c:chart xmlns:c="{Chart}" xmlns:r="{Office}" r:id="rId1"/></a:graphicData></a:graphic></xdr:graphicFrame><xdr:clientData/></xdr:absoluteAnchor></xdr:wsDr>
                """);
            Text(zip, "xl/drawings/_rels/drawing2.xml.rels", Rels(("chart", "../charts/chart1.xml")));
            Text(zip, "xl/charts/chart1.xml", $"""
                <c:chartSpace xmlns:c="{Chart}"><c:chart><c:plotArea><c:layout/><c:barChart><c:barDir val="col"/><c:grouping val="clustered"/><c:ser><c:idx val="0"/><c:order val="0"/><c:val><c:numRef><c:f>Data!$A$1</c:f><c:numCache><c:ptCount val="1"/><c:pt idx="0"><c:v>1</c:v></c:pt></c:numCache></c:numRef></c:val></c:ser><c:axId val="1"/><c:axId val="2"/></c:barChart><c:catAx><c:axId val="1"/><c:crossAx val="2"/></c:catAx><c:valAx><c:axId val="2"/><c:crossAx val="1"/></c:valAx></c:plotArea><c:legend><c:legendPos val="r"/></c:legend></c:chart></c:chartSpace>
                """);
        }

        return bytes.ToArray();
    }

    private const string Box = """<a:off x="0" y="0"/><a:ext cx="914400" cy="457200"/>""";

    private static string Shape(string name, string link, string more = "") =>
        $"""<xdr:sp><xdr:nvSpPr><xdr:cNvPr id="2" name="{name}"{more}>{link}</xdr:cNvPr><xdr:cNvSpPr/></xdr:nvSpPr><xdr:spPr><a:xfrm>{Box}</a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom></xdr:spPr></xdr:sp>""";

    private static string Group(string name, string members, string more = "") =>
        $"""<xdr:grpSp><xdr:nvGrpSpPr><xdr:cNvPr id="8" name="{name}"{more}/><xdr:cNvGrpSpPr/></xdr:nvGrpSpPr><xdr:grpSpPr><a:xfrm>{Box}<a:chOff x="0" y="0"/><a:chExt cx="914400" cy="457200"/></a:xfrm></xdr:grpSpPr>{members}</xdr:grpSp>""";

    private static string Anchor(string content, string client = "") =>
        $"""<xdr:oneCellAnchor><xdr:from><xdr:col>0</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>0</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from><xdr:ext cx="914400" cy="457200"/>{content}<xdr:clientData{client}/></xdr:oneCellAnchor>""";

    private static string Rels(params (string Type, string Target)[] rels) =>
        "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
        + string.Concat(rels.Select(static (rel, at) =>
            $"""<Relationship Id="rId{at + 1}" Type="{Office}/{rel.Type}" Target="{rel.Target}"{(rel.Type == "hyperlink" ? " TargetMode=\"External\"" : string.Empty)}/>"""))
        + "</Relationships>";

    private static void Text(ZipArchive zip, string name, string content)
    {
        using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
        writer.Write(content);
    }
}
