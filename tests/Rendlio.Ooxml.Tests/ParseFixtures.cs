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
    /// FS-01 §4.1/§4.5 rule 4 — the sheet list in workbook order across all four
    /// <c>SheetKind</c>s and all three <c>@state</c>s, plus <c>date1904</c> and both
    /// <c>calcPr</c> flags.
    /// </summary>
    internal const string WorkbookSheets = "PARSE/workbook-sheets";

    /// <summary>FS-01 §4.6 — the defined-name grammar and the two print built-ins.</summary>
    internal const string DefinedNamesPrint = "PARSE/defined-names-print";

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

    private const string TransitionalMain = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private const string PackageRelationshipsNamespace =
        "http://schemas.openxmlformats.org/package/2006/relationships";

    private const string ContentTypesNamespace =
        "http://schemas.openxmlformats.org/package/2006/content-types";

    private const string OfficeDocumentRelationships =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    private const string WorkbookContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml";

    private const string WorksheetContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml";

    private const string ChartsheetContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.chartsheet+xml";

    private const string DialogSheetContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.dialogsheet+xml";

    private const string MacroSheetContentType = "application/vnd.ms-excel.macrosheet+xml";

    /// <summary>
    /// The Excel 4.0 macro-sheet relationship type. Written in full because it is a Microsoft
    /// extension rather than one of the <c>officeDocument/2006/relationships/</c> suffixes.
    /// </summary>
    private const string XlMacrosheetRelationship =
        "http://schemas.microsoft.com/office/2006/relationships/xlMacrosheet";

    /// <summary>Every fixture this generator can produce.</summary>
    internal static IReadOnlyList<string> All =>
        [McAlternateContent, StrictNamespace, EncryptedCfb, LegacyXlsCfb, WorkbookSheets, DefinedNamesPrint];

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

    /// <summary>The bytes of one fixture's <c>input.xlsx</c>.</summary>
    /// <param name="fixture">One of the constants on this type.</param>
    /// <returns>The file's bytes.</returns>
    internal static byte[] Build(string fixture) => fixture switch
    {
        McAlternateContent => BuildPackage(TransitionalMain, AlternateContentSheet()),
        StrictNamespace => BuildPackage(StrictSpreadsheetMl, BenignSheet(TransitionalMain)),
        EncryptedCfb => BuildCompoundFile("EncryptedPackage"),
        LegacyXlsCfb => BuildCompoundFile("Workbook"),
        WorkbookSheets => BuildWorkbook(
            WorkbookSheetsSheets,
            [],
            """<workbookPr date1904="1"/>""",
            """<calcPr calcId="191029" calcMode="manual" fullCalcOnLoad="1"/>"""),
        DefinedNamesPrint => BuildWorkbook(DefinedNamesPrintSheets, DefinedNamesPrintNames, string.Empty, string.Empty),
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown PARSE fixture."),
    };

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

        return ZipBuilder.Build(entries);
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

    private static string SheetStub(SheetSpec sheet)
    {
        string root = sheet.ContentType switch
        {
            ChartsheetContentType => "chartsheet",
            DialogSheetContentType => "dialogsheet",
            _ => "worksheet",
        };

        return string.Create(
            CultureInfo.InvariantCulture,
            $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><{root} xmlns="{TransitionalMain}"><sheetViews/></{root}>""");
    }

    private static byte[] BuildPackage(string workbookNamespace, string sheetXml) => ZipBuilder.Build(
    [
        ZipEntrySpec.Text("[Content_Types].xml", ContentTypes()),
        ZipEntrySpec.Text("_rels/.rels", PackageRels()),
        ZipEntrySpec.Text("xl/workbook.xml", Workbook(workbookNamespace)),
        ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", WorkbookRels()),
        ZipEntrySpec.Text("xl/worksheets/sheet1.xml", sheetXml),
    ]);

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
