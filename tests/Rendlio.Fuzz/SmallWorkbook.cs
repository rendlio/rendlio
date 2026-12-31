using System.Text;

namespace Rendlio.Fuzz;

/// <summary>
/// A workbook that has one part for every reader and says little in each: what stands around the part a target
/// fuzzes, so that its reader is reached and finds what it asks for.
/// </summary>
/// <remarks>
/// Small on purpose. Every iteration writes it and reads it again, so each line here is paid for a few thousand
/// times a second. The relationship ids are the ones the committed seeds name.
/// </remarks>
internal static class SmallWorkbook
{
    internal const string WorkbookPart = "xl/workbook.xml";
    internal const string SheetPart = "xl/worksheets/sheet1.xml";
    internal const string StylesPart = "xl/styles.xml";
    internal const string SharedStringsPart = "xl/sharedStrings.xml";
    internal const string ThemePart = "xl/theme/theme1.xml";
    internal const string CalcChainPart = "xl/calcChain.xml";
    internal const string DrawingPart = "xl/drawings/drawing1.xml";
    internal const string LegacyDrawingPart = "xl/drawings/vmlDrawing1.vml";

    private const string Office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Package = "http://schemas.openxmlformats.org/package/2006";
    private const string Spreadsheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Drawing = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string SheetDrawing = "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";
    private const string Chart = "http://schemas.openxmlformats.org/drawingml/2006/chart";
    private const string SheetType = "application/vnd.openxmlformats-officedocument.spreadsheetml";
    private const string OfficeType = "application/vnd.openxmlformats-officedocument";

    /// <summary>The parts, in the order they stand in the container.</summary>
    internal static IReadOnlyList<(string Name, byte[] Content)> Parts { get; } =
    [
        Part("[Content_Types].xml", $"""
            <Types xmlns="{Package}/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="png" ContentType="image/png"/><Default Extension="vml" ContentType="{OfficeType}.vmlDrawing"/><Override PartName="/xl/workbook.xml" ContentType="{SheetType}.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="{SheetType}.worksheet+xml"/><Override PartName="/xl/styles.xml" ContentType="{SheetType}.styles+xml"/><Override PartName="/xl/sharedStrings.xml" ContentType="{SheetType}.sharedStrings+xml"/><Override PartName="/xl/calcChain.xml" ContentType="{SheetType}.calcChain+xml"/><Override PartName="/xl/theme/theme1.xml" ContentType="{OfficeType}.theme+xml"/><Override PartName="/xl/drawings/drawing1.xml" ContentType="{OfficeType}.drawing+xml"/><Override PartName="/xl/charts/chart1.xml" ContentType="{OfficeType}.drawingml.chart+xml"/><Override PartName="/xl/tables/table1.xml" ContentType="{SheetType}.table+xml"/><Override PartName="/xl/pivotTables/pivotTable1.xml" ContentType="{SheetType}.pivotTable+xml"/><Override PartName="/docProps/core.xml" ContentType="application/vnd.openxmlformats-package.core-properties+xml"/></Types>
            """),
        Relationships("_rels/.rels",
            ("officeDocument", "xl/workbook.xml"),
            ($"{Package}/relationships/metadata/core-properties", "docProps/core.xml")),
        Part("docProps/core.xml", $"""
            <cp:coreProperties xmlns:cp="{Package}/metadata/core-properties" xmlns:dc="http://purl.org/dc/elements/1.1/"><dc:title>T</dc:title><dc:creator>C</dc:creator></cp:coreProperties>
            """),
        Part(WorkbookPart, $"""
            <workbook xmlns="{Spreadsheet}" xmlns:r="{Office}"><sheets><sheet name="S" sheetId="1" r:id="rId1"/></sheets><definedNames><definedName name="_xlnm.Print_Area" localSheetId="0">S!$A$1:$C$3</definedName></definedNames></workbook>
            """),
        Relationships("xl/_rels/workbook.xml.rels",
            ("worksheet", "worksheets/sheet1.xml"),
            ("styles", "styles.xml"),
            ("sharedStrings", "sharedStrings.xml"),
            ("theme", "theme/theme1.xml"),
            ("calcChain", "calcChain.xml")),
        Part(SheetPart, $"""
            <worksheet xmlns="{Spreadsheet}" xmlns:r="{Office}"><sheetData><row r="1"><c r="A1" s="1" t="s"><v>0</v></c><c r="B1"><f>1+1</f><v>2</v></c></row></sheetData><drawing r:id="rId1"/><legacyDrawing r:id="rId4"/><oleObjects><oleObject progId="P" shapeId="1025" r:id="rId6"><objectPr r:id="rId5"><anchor><from><xdr:col xmlns:xdr="{SheetDrawing}">0</xdr:col></from></anchor></objectPr></oleObject></oleObjects><tableParts count="1"><tablePart r:id="rId2"/></tableParts></worksheet>
            """),
        Relationships("xl/worksheets/_rels/sheet1.xml.rels",
            ("drawing", "../drawings/drawing1.xml"),
            ("table", "../tables/table1.xml"),
            ("pivotTable", "../pivotTables/pivotTable1.xml"),
            ("vmlDrawing", "../drawings/vmlDrawing1.vml"),
            ("image", "../media/image1.png")),
        Part(StylesPart, $"""
            <styleSheet xmlns="{Spreadsheet}"><fonts><font><sz val="11"/><color theme="1"/><name val="Calibri"/><scheme val="minor"/></font></fonts><fills><fill><patternFill patternType="none"/></fill></fills><borders><border/></borders><cellStyleXfs><xf/></cellStyleXfs><cellXfs><xf/><xf numFmtId="14"/></cellXfs><dxfs><dxf><font><b/></font></dxf></dxfs></styleSheet>
            """),
        Part(SharedStringsPart, $"""<sst xmlns="{Spreadsheet}"><si><t>Text</t></si></sst>"""),
        Part(ThemePart, $"""
            <a:theme xmlns:a="{Drawing}"><a:themeElements><a:clrScheme name="C"><a:dk1><a:sysClr val="windowText" lastClr="000000"/></a:dk1><a:lt1><a:sysClr val="window" lastClr="FFFFFF"/></a:lt1><a:accent1><a:srgbClr val="4472C4"/></a:accent1></a:clrScheme><a:fontScheme name="F"><a:majorFont><a:latin typeface="Calibri Light"/></a:majorFont><a:minorFont><a:latin typeface="Calibri"/></a:minorFont></a:fontScheme></a:themeElements></a:theme>
            """),
        Part(CalcChainPart, $"""<calcChain xmlns="{Spreadsheet}"><c r="B1" i="1"/></calcChain>"""),
        Part(DrawingPart, $"""
            <xdr:wsDr xmlns:xdr="{SheetDrawing}" xmlns:a="{Drawing}" xmlns:r="{Office}"><xdr:absoluteAnchor><xdr:pos x="0" y="0"/><xdr:ext cx="9525" cy="9525"/><xdr:graphicFrame><xdr:nvGraphicFramePr><xdr:cNvPr id="2" name="C"/><xdr:cNvGraphicFramePr/></xdr:nvGraphicFramePr><a:graphic><a:graphicData uri="{Chart}"><c:chart xmlns:c="{Chart}" r:id="rId2"/></a:graphicData></a:graphic></xdr:graphicFrame><xdr:clientData/></xdr:absoluteAnchor></xdr:wsDr>
            """),
        Relationships("xl/drawings/_rels/drawing1.xml.rels",
            ("image", "../media/image1.png"),
            ("chart", "../charts/chart1.xml")),
        Part(LegacyDrawingPart, """
            <xml xmlns:v="urn:schemas-microsoft-com:vml" xmlns:o="urn:schemas-microsoft-com:office:office" xmlns:x="urn:schemas-microsoft-com:office:excel"><v:shapetype id="_x0000_t75"/><v:shape id="_x0000_s1025" type="#_x0000_t75"><v:imagedata o:relid="rId1"/><x:ClientData ObjectType="Pict"><x:Anchor>0, 0, 0, 0, 1, 0, 1, 0</x:Anchor></x:ClientData></v:shape></xml>
            """),
        Relationships("xl/drawings/_rels/vmlDrawing1.vml.rels", ("image", "../media/image1.png")),
        Part("xl/charts/chart1.xml", $"""
            <c:chartSpace xmlns:c="{Chart}"><c:chart><c:plotArea><c:barChart><c:ser><c:val><c:numRef><c:f>S!$B$1</c:f></c:numRef></c:val></c:ser></c:barChart></c:plotArea></c:chart></c:chartSpace>
            """),
        Part("xl/tables/table1.xml", $"""
            <table xmlns="{Spreadsheet}" id="1" name="T" displayName="T" ref="A1:B2"><tableColumns count="2"><tableColumn id="1" name="A"/><tableColumn id="2" name="B"/></tableColumns><tableStyleInfo name="TableStyleMedium2" showRowStripes="1"/></table>
            """),
        Part("xl/pivotTables/pivotTable1.xml", $"""
            <pivotTableDefinition xmlns="{Spreadsheet}" name="P" cacheId="1"><location ref="A1:B2" firstHeaderRow="1" firstDataRow="1" firstDataCol="1"/></pivotTableDefinition>
            """),
        ("xl/media/image1.png", [0x89, 0x50, 0x4E, 0x47]),
    ];

    private static (string Name, byte[] Content) Part(string name, string xml) => (name, Encoding.UTF8.GetBytes(xml));

    /// <summary>A relationship part: the ids are <c>rId1</c>, <c>rId2</c> and so on, in the order given.</summary>
    private static (string Name, byte[] Content) Relationships(string name, params (string Type, string Target)[] targets)
    {
        var xml = new StringBuilder($"""<Relationships xmlns="{Package}/relationships">""");
        for (int at = 0; at < targets.Length; at++)
        {
            (string type, string target) = targets[at];
            xml.Append("<Relationship Id=\"rId").Append(at + 1)
                .Append("\" Type=\"").Append(type.StartsWith("http", StringComparison.Ordinal) ? type : $"{Office}/{type}")
                .Append("\" Target=\"").Append(target).Append("\"/>");
        }

        return Part(name, xml.Append("</Relationships>").ToString());
    }
}
