using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// A picture, a shape, a group, a chart, a diagram, an embedded object or a form control that is set not to print: Excel paints none of
/// it, and it makes no page either, wherever on the sheet it stands (FS-03 §4.2(e), OPEN-50).
/// </summary>
public sealed class UnprintedFrameTests
{
    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Package = "http://schemas.openxmlformats.org/package/2006/";
    private const string Drawing = "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";
    private const string DrawingMl = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string Chart = "http://schemas.openxmlformats.org/drawingml/2006/chart";

    private const string Box = """<a:off x="0" y="0"/><a:ext cx="914400" cy="457200"/>""";
    private const string Rectangle =
        $"""<xdr:sp><xdr:nvSpPr><xdr:cNvPr id="2" name="Shape"/><xdr:cNvSpPr/></xdr:nvSpPr><xdr:spPr><a:xfrm>{Box}</a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom><a:solidFill><a:srgbClr val="FF0000"/></a:solidFill></xdr:spPr></xdr:sp>""";

    public static TheoryData<string> Kinds { get; } = new("picture", "shape", "group", "chart", "diagram", "object", "control");

    /// <summary>Beside the cells or below them, a frame that prints is on a page of its own.</summary>
    [Theory]
    [MemberData(nameof(Kinds))]
    public void It_makes_no_page(string kind)
    {
        foreach ((int column, int row) in new[] { (12, 1), (1, 70) })
        {
            CompatibilityReport printed = Convert(kind, (column, row), prints: true);
            printed.PageCount.ShouldBe(2, "the frame lies beyond the first page");

            CompatibilityReport unprinted = Convert(kind, (column, row), prints: false);
            unprinted.PageCount.ShouldBe(1);
            unprinted.Features.ShouldNotContain(static entry => entry.Status == FeatureStatus.Unsupported, "Excel prints none of it either");
        }
    }

    /// <summary>
    /// A chart that is hidden, set not to print, or in a group that is one of them, is no loss: it is
    /// <c>skipped</c>, whichever verb is asked. A chart that prints in one place is a chart that prints.
    /// </summary>
    [Theory]
    [InlineData("chart", "", """ fPrintsWithSheet="0" """, false)]
    [InlineData("chart", """ hidden="1" """, "", false)]
    [InlineData("chart in a group", "", """ fPrintsWithSheet="0" """, false)]
    [InlineData("chart in a group", """ hidden="1" """, "", false)]
    [InlineData("chart in a shown group", """ hidden="1" """, "", false)]
    [InlineData("chart in a group", "", "", true)]
    [InlineData("chart twice", "", """ fPrintsWithSheet="0" """, true)]
    public void A_chart_that_does_not_print_is_not_missing(string kind, string hidden, string client, bool prints)
    {
        byte[] workbook = Workbook(kind, (1, 1), client, cells: true, hidden);

        Column(Diagnose(workbook)).ShouldBe([prints ? FeatureStatus.Rendered : FeatureStatus.Skipped]);
        Column(Convert(workbook)).ShouldBe(prints ? [] : [FeatureStatus.Skipped]);

        static FeatureStatus[] Column(CompatibilityReport report)
        {
            report.Warnings.ShouldNotContain(static warning => warning.Code == "W4021");
            return [.. report.Features.Where(static entry => entry.Id == Features.F_CHT_ColumnClustered).Select(static entry => entry.Status)];
        }
    }

    /// <summary>
    /// In draft quality Excel prints no drawing (FS-03 §5.5), so none is missing, whichever verb is asked. It has its
    /// pages all the same.
    /// </summary>
    [Theory]
    [MemberData(nameof(Kinds))]
    public void In_a_draft_it_has_its_page_and_is_not_missing(string kind)
    {
        byte[] workbook = Workbook(kind, (12, 1), string.Empty, cells: true, setup: """<pageSetup orientation="portrait" draft="1"/>""");

        CompatibilityReport converted = Convert(workbook);
        CompatibilityReport asked = Diagnose(workbook);

        converted.PageCount.ShouldBe(2);
        converted.Features.Concat(asked.Features)
            .Where(static entry => entry.Status != FeatureStatus.Rendered && !entry.Id.StartsWith("F-TXT-", StringComparison.Ordinal))
            .ShouldAllBe(static entry => entry.Status == FeatureStatus.Skipped);
        asked.Features.ShouldContain(static entry => entry.Detail != null && entry.Detail.Contains("draft quality", StringComparison.Ordinal));
    }

    /// <summary>Alone on its sheet it leaves nothing to print, and Excel makes no document either.</summary>
    [Theory]
    [MemberData(nameof(Kinds))]
    public void Alone_on_a_sheet_it_is_nothing_to_print(string kind)
    {
        CompatibilityReport printed = Convert(kind, (1, 1), prints: true, cells: false);
        printed.PageCount.ShouldBe(1);

        CompatibilityReport unprinted = Convert(kind, (1, 1), prints: false, cells: false);
        unprinted.Result.ExitCode.ShouldBe(3);
    }

    private static CompatibilityReport Convert(string kind, (int Column, int Row) at, bool prints, bool cells = true) =>
        Convert(Workbook(kind, at, prints ? string.Empty : " fPrintsWithSheet=\"0\"", cells));

    private static CompatibilityReport Convert(byte[] workbook)
    {
        using var scratch = new OutputDirectory();
        string path = scratch.PathTo("input.xlsx");
        File.WriteAllBytes(path, workbook);
        using ConversionRunResult run = ConversionRun.Run(path: path);
        return run.Report;
    }

    private static CompatibilityReport Diagnose(byte[] workbook)
    {
        using var scratch = new OutputDirectory();
        string path = scratch.PathTo("input.xlsx");
        File.WriteAllBytes(path, workbook);
        return ConversionEngine.Convert(
            ConversionRun.Request(path, ConversionRun.Options()) with { Mode = ReportMode.Diagnose },
            WorkbookInspection.ForFile(path, RecalcEngineSources.None),
            static _ => { }).Report;
    }

    private static byte[] Workbook(string kind, (int Column, int Row) at, string client, bool cells, string hidden = "", string setup = "")
    {
        string corners = Corners("xdr:from", at.Column, at.Row) + Corners("xdr:to", at.Column + 2, at.Row + 4);
        string chart = $"""<xdr:graphicFrame macro=""><xdr:nvGraphicFramePr><xdr:cNvPr id="2" name="Chart"{hidden}/><xdr:cNvGraphicFramePr/></xdr:nvGraphicFramePr><xdr:xfrm>{Box}</xdr:xfrm><a:graphic><a:graphicData uri="{Chart}"><c:chart xmlns:c="{Chart}" r:id="rId1"/></a:graphicData></a:graphic></xdr:graphicFrame>""";
        string content = kind switch
        {
            "picture" => $"""<xdr:pic><xdr:nvPicPr><xdr:cNvPr id="2" name="Picture"/><xdr:cNvPicPr/></xdr:nvPicPr><xdr:blipFill><a:blip r:embed="rId2"/><a:stretch><a:fillRect/></a:stretch></xdr:blipFill><xdr:spPr><a:xfrm>{Box}</a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom></xdr:spPr></xdr:pic>""",
            "shape" => Rectangle,
            "group" => Group(string.Empty, Rectangle),
            "chart in a group" => Group(hidden, chart),
            "chart in a shown group" => Group(string.Empty, chart),
            "chart" or "chart twice" => chart,
            "diagram" => $"""<xdr:graphicFrame macro=""><xdr:nvGraphicFramePr><xdr:cNvPr id="2" name="Diagram"/><xdr:cNvGraphicFramePr/></xdr:nvGraphicFramePr><xdr:xfrm>{Box}</xdr:xfrm><a:graphic><a:graphicData uri="{DrawingMl.Replace("main", "diagram", StringComparison.Ordinal)}"/></a:graphic></xdr:graphicFrame>""",
            _ => string.Empty,
        };
        string anchors = content.Length == 0
            ? string.Empty
            : Anchor(client) + (kind == "chart twice" ? Anchor(string.Empty) : string.Empty);
        string print = client.Replace("fPrintsWithSheet", "print", StringComparison.Ordinal);
        string place = $"""<anchor>{corners.Replace("<xdr:from>", "<from>", StringComparison.Ordinal).Replace("</xdr:from>", "</from>", StringComparison.Ordinal).Replace("<xdr:to>", "<to>", StringComparison.Ordinal).Replace("</xdr:to>", "</to>", StringComparison.Ordinal)}</anchor>""";
        string objects = kind switch
        {
            "object" => $"""<oleObjects><oleObject progId="Excel.Sheet.12" shapeId="1025" r:id="rId3"><objectPr r:id="rId2"{print}>{place}</objectPr></oleObject></oleObjects>""",
            "control" => $"""<legacyDrawing r:id="rId4"/><controls><control shapeId="1025" r:id="rId5" name="Check Box 1"><controlPr{print}>{place}</controlPr></control></controls>""",
            _ => string.Empty,
        };

        return ZipBuilder.BuildStored(
        [
            ZipEntrySpec.Text("[Content_Types].xml", $"""<Types xmlns="{Package}content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Default Extension="png" ContentType="image/png"/><Default Extension="vml" ContentType="application/vnd.openxmlformats-officedocument.vmlDrawing"/><Default Extension="bin" ContentType="application/vnd.openxmlformats-officedocument.oleObject"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/><Override PartName="/xl/drawings/drawing1.xml" ContentType="application/vnd.openxmlformats-officedocument.drawing+xml"/><Override PartName="/xl/ctrlProps/ctrlProp1.xml" ContentType="application/vnd.ms-excel.controlproperties+xml"/><Override PartName="/xl/charts/chart1.xml" ContentType="application/vnd.openxmlformats-officedocument.drawingml.chart+xml"/></Types>"""),
            ZipEntrySpec.Text("_rels/.rels", Relationships(("officeDocument", "xl/workbook.xml"))),
            ZipEntrySpec.Text("xl/workbook.xml", $"""<workbook xmlns="{Main}" xmlns:r="{Office}"><sheets><sheet name="Data" sheetId="1" r:id="rId1"/></sheets></workbook>"""),
            ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", Relationships(("worksheet", "worksheets/sheet1.xml"))),
            ZipEntrySpec.Text("xl/worksheets/sheet1.xml", $"""<worksheet xmlns="{Main}" xmlns:r="{Office}" xmlns:xdr="{Drawing}"><sheetData>{(cells ? "<row r=\"1\"><c r=\"A1\"><v>1</v></c></row>" : string.Empty)}</sheetData>{setup}<drawing r:id="rId1"/>{objects}</worksheet>"""),
            ZipEntrySpec.Text("xl/worksheets/_rels/sheet1.xml.rels", Relationships(("drawing", "../drawings/drawing1.xml"), ("image", "../media/image1.png"), ("oleObject", "../embeddings/oleObject1.bin"), ("vmlDrawing", "../drawings/vmlDrawing1.vml"), ("ctrlProp", "../ctrlProps/ctrlProp1.xml"))),
            ZipEntrySpec.Text("xl/drawings/drawing1.xml", $"""<xdr:wsDr xmlns:xdr="{Drawing}" xmlns:a="{DrawingMl}" xmlns:r="{Office}">{anchors}</xdr:wsDr>"""),
            ZipEntrySpec.Text("xl/drawings/_rels/drawing1.xml.rels", Relationships((kind.StartsWith("chart", StringComparison.Ordinal) ? "chart" : "hyperlink", "../charts/chart1.xml"), ("image", "../media/image1.png"))),
            ZipEntrySpec.Text("xl/embeddings/oleObject1.bin", "x"),
            ZipEntrySpec.Text("xl/drawings/vmlDrawing1.vml", """<xml xmlns:v="urn:schemas-microsoft-com:vml" xmlns:x="urn:schemas-microsoft-com:office:excel"><v:shape id="_x0000_s1025" filled="f" stroked="f"><x:ClientData ObjectType="Checkbox"/></v:shape></xml>"""),
            ZipEntrySpec.Text("xl/ctrlProps/ctrlProp1.xml", """<formControlPr xmlns="http://schemas.microsoft.com/office/spreadsheetml/2009/9/main" objectType="CheckBox"/>"""),
            new ZipEntrySpec("xl/media/image1.png", System.Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==")),
            ZipEntrySpec.Text("xl/charts/chart1.xml", $"""<c:chartSpace xmlns:c="{Chart}"><c:chart><c:plotArea><c:layout/><c:barChart><c:barDir val="col"/><c:grouping val="clustered"/><c:ser><c:idx val="0"/><c:order val="0"/><c:val><c:numRef><c:f>Data!$A$1</c:f><c:numCache><c:ptCount val="1"/><c:pt idx="0"><c:v>1</c:v></c:pt></c:numCache></c:numRef></c:val></c:ser><c:axId val="1"/><c:axId val="2"/></c:barChart><c:catAx><c:axId val="1"/><c:axPos val="b"/><c:crossAx val="2"/></c:catAx><c:valAx><c:axId val="2"/><c:axPos val="l"/><c:crossAx val="1"/></c:valAx></c:plotArea></c:chart></c:chartSpace>"""),
        ]);

        string Anchor(string client) => $"<xdr:twoCellAnchor>{corners}{content}<xdr:clientData{client}/></xdr:twoCellAnchor>";

        static string Group(string hidden, string members) =>
            $"""<xdr:grpSp><xdr:nvGrpSpPr><xdr:cNvPr id="3" name="Group"{hidden}/><xdr:cNvGrpSpPr/></xdr:nvGrpSpPr><xdr:grpSpPr><a:xfrm>{Box}<a:chOff x="0" y="0"/><a:chExt cx="914400" cy="457200"/></a:xfrm></xdr:grpSpPr>{members}</xdr:grpSp>""";
    }

    private static string Corners(string name, int column, int row) => FormattableString.Invariant(
        $"<{name}><xdr:col>{column}</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>{row}</xdr:row><xdr:rowOff>0</xdr:rowOff></{name}>");

    private static string Relationships(params (string Type, string Target)[] all) =>
        $"""<Relationships xmlns="{Package}relationships">"""
        + string.Concat(all.Select(static (one, at) => FormattableString.Invariant($"""<Relationship Id="rId{at + 1}" Type="{Office}/{one.Type}" Target="{one.Target}"/>""")))
        + "</Relationships>";
}
