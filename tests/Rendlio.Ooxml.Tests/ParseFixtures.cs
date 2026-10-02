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

    /// <summary>Every fixture this generator can produce.</summary>
    internal static IReadOnlyList<string> All =>
        [McAlternateContent, StrictNamespace, EncryptedCfb, LegacyXlsCfb];

    /// <summary>The bytes of one fixture's <c>input.xlsx</c>.</summary>
    /// <param name="fixture">One of the constants on this type.</param>
    /// <returns>The file's bytes.</returns>
    internal static byte[] Build(string fixture) => fixture switch
    {
        McAlternateContent => BuildPackage(TransitionalMain, AlternateContentSheet()),
        StrictNamespace => BuildPackage(StrictSpreadsheetMl, BenignSheet(TransitionalMain)),
        EncryptedCfb => BuildCompoundFile("EncryptedPackage"),
        LegacyXlsCfb => BuildCompoundFile("Workbook"),
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown PARSE fixture."),
    };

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
