using System.Text;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The generator behind <c>spec/fixtures/SEC/*/input.xlsx</c>. The committed files are what the
/// tests read — a fixture that is generated at run time proves nothing about the bytes a
/// reviewer looked at — but the generator stays here so each one can be rebuilt, inspected and
/// varied without archaeology.
/// </summary>
/// <remarks>
/// Every fixture is a real OPC package apart from the one thing it is testing. That matters:
/// a hostile file that is also structurally broken would be rejected for the wrong reason and
/// the guard under test would never run.
/// </remarks>
internal static class HostileFixtures
{
    internal const string ZipSlip = "SEC/zip-slip";
    internal const string RatioBomb = "SEC/ratio-bomb";
    internal const string Xxe = "SEC/xxe";
    internal const string DeepXml = "SEC/deep-xml";
    internal const string SandboxOptions = "SEC/sandbox-options";

    /// <summary>Element nesting in the deep-xml fixture — well past the 128 default (FS-12 §5).</summary>
    internal const int DeepXmlNesting = 200;

    /// <summary>Uncompressed size of the ratio-bomb part: over the 1 MB floor, far over 200:1.</summary>
    internal const int RatioBombBytes = 4 * 1024 * 1024;

    private const string ContentTypes =
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/></Types>""";

    private const string PackageRels =
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>""";

    private const string Workbook =
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="Sheet1" sheetId="1" r:id="rId1"/></sheets></workbook>""";

    private const string WorkbookRels =
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/></Relationships>""";

    private const string BenignSheet =
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData><row r="1"><c r="A1" t="inlineStr"><is><t>ok</t></is></c></row></sheetData></worksheet>""";

    /// <summary>The bytes of one fixture's <c>input.xlsx</c>.</summary>
    /// <param name="fixture">One of the <c>SEC/*</c> constants on this type.</param>
    /// <returns>The container bytes.</returns>
    internal static byte[] Build(string fixture) => fixture switch
    {
        ZipSlip => BuildZipSlip(),
        RatioBomb => BuildRatioBomb(),
        Xxe => BuildXxe(),
        DeepXml => BuildDeepXml(),

        // The one SEC fixture whose container is not the hostile part: FS-12 §16 refuses the
        // OPTION before the file is opened, so the workbook has to be beyond reproach for the
        // W8112 assertion to be about the deny-list and nothing else.
        SandboxOptions => BuildBenign(),
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown SEC fixture."),
    };

    /// <summary>Every fixture this generator can produce.</summary>
    internal static IReadOnlyList<string> All => [ZipSlip, RatioBomb, Xxe, DeepXml, SandboxOptions];

    private static byte[] BuildZipSlip() => ZipBuilder.Build(
    [
        ZipEntrySpec.Text("[Content_Types].xml", ContentTypes),
        ZipEntrySpec.Text("_rels/.rels", PackageRels),
        ZipEntrySpec.Text("xl/workbook.xml", Workbook),
        ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", WorkbookRels),
        ZipEntrySpec.Text("xl/worksheets/sheet1.xml", BenignSheet),

        // The literal traversal and the percent-encoded form of the same thing. A walker that
        // only refuses the first is a walker that can be talked into the second.
        ZipEntrySpec.Text("../../evil.xml", "<evil/>"),
        ZipEntrySpec.Text("%2e%2e%2f%2e%2e%2fevil2.xml", "<evil/>"),
    ]);

    private static byte[] BuildRatioBomb()
    {
        // A single repeating byte inflates at roughly 1000:1 under deflate — five times past
        // the 200:1 cap, so the fixture stays over the line whatever the deflate implementation
        // on the day happens to emit.
        byte[] bomb = new byte[RatioBombBytes];
        Array.Fill(bomb, (byte)'A');

        return ZipBuilder.Build(
        [
            ZipEntrySpec.Text("[Content_Types].xml", ContentTypes),
            ZipEntrySpec.Text("_rels/.rels", PackageRels),
            ZipEntrySpec.Text("xl/workbook.xml", Workbook),
            ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", WorkbookRels),
            new ZipEntrySpec("xl/sharedStrings.xml", bomb),
            ZipEntrySpec.Text("xl/worksheets/sheet1.xml", BenignSheet),
        ]);
    }

    private static byte[] BuildXxe()
    {
        const string Sheet =
            """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <!DOCTYPE worksheet [ <!ENTITY xxe SYSTEM "file:///etc/passwd"> ]>
            <worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData><row r="1"><c r="A1" t="inlineStr"><is><t>&xxe;</t></is></c></row></sheetData></worksheet>
            """;

        return ZipBuilder.Build(
        [
            ZipEntrySpec.Text("[Content_Types].xml", ContentTypes),
            ZipEntrySpec.Text("_rels/.rels", PackageRels),
            ZipEntrySpec.Text("xl/workbook.xml", Workbook),
            ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", WorkbookRels),
            ZipEntrySpec.Text("xl/worksheets/sheet1.xml", Sheet),
        ]);
    }

    private static byte[] BuildDeepXml() => ZipBuilder.Build(
    [
        ZipEntrySpec.Text("[Content_Types].xml", ContentTypes),
        ZipEntrySpec.Text("_rels/.rels", PackageRels),
        ZipEntrySpec.Text("xl/workbook.xml", Workbook),
        ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", WorkbookRels),
        ZipEntrySpec.Text("xl/worksheets/sheet1.xml", DeeplyNestedSheet()),
    ]);

    /// <summary>
    /// A well-formed worksheet part whose <c>extLst</c> holds <see cref="DeepXmlNesting"/>
    /// nested elements. Well-formed on purpose: the depth guard has to be what stops it, not
    /// the XML parser.
    /// </summary>
    internal static string DeeplyNestedSheet()
    {
        var builder = new StringBuilder();
        builder.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        builder.Append("""<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">""");
        builder.Append("<sheetData/><extLst>");
        for (int level = 0; level < DeepXmlNesting; level++)
        {
            builder.Append("<n>");
        }

        builder.Append("deep");
        for (int level = 0; level < DeepXmlNesting; level++)
        {
            builder.Append("</n>");
        }

        builder.Append("</extLst></worksheet>");
        return builder.ToString();
    }

    /// <summary>A structurally sound package with nothing hostile in it — the control case.</summary>
    internal static byte[] BuildBenign() => ZipBuilder.Build(
    [
        ZipEntrySpec.Text("[Content_Types].xml", ContentTypes),
        ZipEntrySpec.Text("_rels/.rels", PackageRels),
        ZipEntrySpec.Text("xl/workbook.xml", Workbook),
        ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", WorkbookRels),
        ZipEntrySpec.Text("xl/worksheets/sheet1.xml", BenignSheet),
    ]);

    /// <summary>A package whose only worksheet part carries the supplied XML.</summary>
    /// <param name="sheetXml">The worksheet part's content.</param>
    /// <returns>The container bytes.</returns>
    internal static byte[] BuildWithSheet(string sheetXml) => ZipBuilder.Build(
    [
        ZipEntrySpec.Text("[Content_Types].xml", ContentTypes),
        ZipEntrySpec.Text("_rels/.rels", PackageRels),
        ZipEntrySpec.Text("xl/workbook.xml", Workbook),
        ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", WorkbookRels),
        ZipEntrySpec.Text("xl/worksheets/sheet1.xml", sheetXml),
    ]);
}
