using System.Globalization;
using System.Text;

namespace Rendlio.Harness;

/// <summary>
/// The generator behind the FS-02 <c>NUM/*</c> fixture workbooks. Same contract as
/// <c>HostileFileFactory</c>: the committed bytes are what the tests read, and this type exists so
/// they can be rebuilt and inspected rather than excavated.
/// </summary>
/// <remarks>
/// <para><b>Why the writer lives in the harness.</b> This project deliberately references no engine
/// project, which is exactly right for a fixture whose bytes must not follow the code under test —
/// a change to the number-format compiler cannot quietly change its own input. The FS-02 test
/// project compiles this file and <see cref="ZipBuilder"/> in by source, the way
/// <c>tests/Rendlio.Ooxml.Tests</c> already does for <c>HostileFileFactory</c>.</para>
/// <para><b>Deterministic bytes.</b> Entries are written in a fixed order and
/// <see cref="ZipBuilder"/> pins every timestamp to 1980-01-01, so identical inputs give identical
/// files on every machine — which is what lets <c>spec/excel-verdicts.json</c> hash-pin them.</para>
/// </remarks>
internal static class NumFixtures
{
    /// <summary>FS-02 §4/§5 — the compile-time diagnostics and their General fallback.</summary>
    internal const string InvalidFormats = "NUM/invalid-formats";

    /// <summary>FS-02 §5 — the compiled-format memo at and past its 10 000-entry capacity.</summary>
    internal const string CacheDeterminism = "NUM/cache-determinism";

    /// <summary>FS-02 §11/§16 — the General algorithm's 11-character budget over numFmtId 0.</summary>
    internal const string General11Char = "NUM/general-11char";

    /// <summary>The <c>input.xlsx</c> of a fixture directory.</summary>
    internal const string InputFileName = "input.xlsx";

    /// <summary>The first <c>numFmtId</c> a workbook may define for itself.</summary>
    /// <remarks>
    /// Ids 0–163 are the built-in space (FS-02 §16 pins 0–58; the rest are reserved), so a custom
    /// <c>numFmt</c> starts here — the convention every Excel-written styles part follows.
    /// </remarks>
    internal const int FirstCustomNumberFormatId = 164;

    /// <summary>
    /// The built-in id FS-02 §16 pins to <c>General</c>. Ids 0–49 are implicit, so a workbook uses
    /// this one without declaring a <c>numFmt</c> for it — which is why
    /// <see cref="General11Char"/>'s styles part carries no <c>numFmts</c> element at all.
    /// </summary>
    internal const int GeneralNumberFormatId = 0;

    /// <summary>How many distinct format codes <see cref="CacheDeterminism"/> carries.</summary>
    /// <remarks>
    /// One past FS-02 §5's capacity, so the fixture forces eviction rather than merely filling the
    /// memo — the boundary is the whole point.
    /// </remarks>
    internal const int CacheDeterminismCodeCount = 10_001;

    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private const string RelationshipsPrefix =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    private const string StylesContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml";

    private const string WorkbookContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml";

    private const string WorksheetContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml";

    /// <summary>Every fixture this generator can produce.</summary>
    internal static IReadOnlyList<string> All => [InvalidFormats, CacheDeterminism, General11Char];

    /// <summary>
    /// <see cref="General11Char"/>'s values, one per cell from <c>A1</c> down. Every cell carries
    /// the same format — numFmtId 0, which FS-02 §16 pins to <c>General</c> — so a difference
    /// between two cells is attributable to the value and nothing else, the mirror image of
    /// <see cref="InvalidFormatCodes"/>.
    /// </summary>
    /// <remarks>
    /// The order is the fixture's contract: <c>expected-strings.json</c> binds a case to a cell and
    /// <c>ExpectedStringsFixtureTests</c> cross-checks the two lists, so neither can drift. The
    /// first six are FS-02 §18 rows 1–6 in order; the rest are §11's own example and one value per
    /// branch boundary the numbered algorithm has (see the fixture README's table).
    /// </remarks>
    internal static IReadOnlyList<double> General11CharValues { get; } =
    [
        0,
        1234.567,
        1234567890123,
        123456789.123456,
        0.000123456789,
        0.000012345,
        0.00001,
        1,
        99999999999,
        100000000000,
        0.0001,
        0.00009999,
        0.5,
        1.0000000001,
        12345678901.6,
        -123456789.123456,
        -1234567890123,
    ];

    /// <summary>
    /// <see cref="InvalidFormats"/>'s format codes, one per cell from <c>A1</c> down. The order is
    /// the fixture's contract: <c>expected-strings.json</c> binds a case to a cell, and
    /// <c>ExpectedStringsFixtureTests</c> cross-checks the two lists against each other so neither
    /// can drift.
    /// </summary>
    /// <remarks>
    /// Twelve codes: the six grammar violations §5 step 6 rejects, the three decisions §4 records
    /// and renders through (a clamped subsecond, an ignored second fill, dropped era tokens), and
    /// the three boundaries §4's unrecognised-modifier note draws — letters-only bracket content is
    /// dropped and reported, while a non-letters-only bracket and a <c>[ColorN]</c> with an
    /// out-of-range operand stay malformed codes.
    /// </remarks>
    internal static IReadOnlyList<string> InvalidFormatCodes { get; } =
    [
        "0;0;0;0;0",
        "0\"abc",
        new string('0', 300),
        "[>1]0;0;[<0]0",
        "0@",
        "s.0000",
        "*x0*y",
        "ggge\"年\"",
        "B2mm/dd/yyyy",
        "[ENG]0",
        "[123]0",
        "[Color99]0",
    ];

    /// <summary>
    /// <see cref="CacheDeterminism"/>'s format codes: <c>"c0"</c> … <c>"c10000"</c>, each a quoted
    /// literal and therefore a literal-only section (FS-02 §5 step 3), so the fixture asserts a
    /// rendered string rather than only a compiled shape.
    /// </summary>
    internal static IReadOnlyList<string> CacheDeterminismCodes { get; } =
    [
        .. Enumerable.Range(0, CacheDeterminismCodeCount)
            .Select(static index => "\"c" + index.ToString(CultureInfo.InvariantCulture) + "\""),
    ];

    /// <summary>Builds a fixture's <c>input.xlsx</c>.</summary>
    /// <param name="fixture">One of <see cref="All"/>.</param>
    /// <returns>The container bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The fixture is not one this generator knows.</exception>
    internal static byte[] Build(string fixture) => fixture switch
    {
        InvalidFormats => Package(InvalidFormatCodes),
        CacheDeterminism => Package(CacheDeterminismCodes),
        General11Char => GeneralPackage(General11CharValues),
        _ => throw new ArgumentOutOfRangeException(
            nameof(fixture),
            fixture,
            "Not a NUM fixture this generator produces."),
    };

    /// <summary>The <c>A1</c>-style reference of the cell carrying the code at an index.</summary>
    /// <param name="index">The index into the fixture's code list.</param>
    /// <returns>The reference, e.g. <c>A1</c>.</returns>
    internal static string CellReference(int index) =>
        "A" + (index + 1).ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// A workbook with one <c>numFmt</c>, one <c>cellXfs</c> entry and one cell per format code —
    /// the shape that lets a later end-to-end tier read the same codes out of the file the compile
    /// tier asserts against.
    /// </summary>
    private static byte[] Package(IReadOnlyList<string> codes) =>
        ZipBuilder.Build(
            ZipEntrySpec.Text("[Content_Types].xml", ContentTypes()),
            ZipEntrySpec.Text("_rels/.rels", PackageRels()),
            ZipEntrySpec.Text("xl/workbook.xml", Workbook()),
            ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", WorkbookRels()),
            ZipEntrySpec.Text("xl/styles.xml", Styles(codes)),
            ZipEntrySpec.Text("xl/worksheets/sheet1.xml", Sheet(codes.Count)));

    /// <summary>
    /// The same six-part package with the two lists swapped: one <c>cellXfs</c> entry naming
    /// numFmtId 0 and one cell per value, all sharing it. FS-02 §16 makes ids 0–49 implicit, so
    /// there is no <c>numFmts</c> element to write — asserting §11 through the id a workbook uses
    /// without declaring anything, which is how General reaches almost every real cell.
    /// </summary>
    private static byte[] GeneralPackage(IReadOnlyList<double> values) =>
        ZipBuilder.Build(
            ZipEntrySpec.Text("[Content_Types].xml", ContentTypes()),
            ZipEntrySpec.Text("_rels/.rels", PackageRels()),
            ZipEntrySpec.Text("xl/workbook.xml", Workbook()),
            ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", WorkbookRels()),
            ZipEntrySpec.Text("xl/styles.xml", GeneralStyles()),
            ZipEntrySpec.Text("xl/worksheets/sheet1.xml", Sheet(values)));

    private static string ContentTypes()
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append("""<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">""");
        xml.Append(
            """<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>""");
        xml.Append("""<Default Extension="xml" ContentType="application/xml"/>""");
        Override(xml, "/xl/workbook.xml", WorkbookContentType);
        Override(xml, "/xl/worksheets/sheet1.xml", WorksheetContentType);
        Override(xml, "/xl/styles.xml", StylesContentType);
        xml.Append("</Types>");
        return xml.ToString();
    }

    private static void Override(StringBuilder xml, string partName, string contentType) =>
        xml.Append("<Override PartName=\"").Append(partName)
            .Append("\" ContentType=\"").Append(contentType).Append("\"/>");

    private static string PackageRels() =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="{RelationshipsPrefix}/officeDocument" Target="xl/workbook.xml"/></Relationships>""";

    private static string Workbook() =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="{Main}" xmlns:r="{RelationshipsPrefix}"><sheets><sheet name="Sheet1" sheetId="1" r:id="rId1"/></sheets></workbook>""";

    private static string WorkbookRels() =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="{RelationshipsPrefix}/worksheet" Target="worksheets/sheet1.xml"/><Relationship Id="rId2" Type="{RelationshipsPrefix}/styles" Target="styles.xml"/></Relationships>""";

    private static string Styles(IReadOnlyList<string> codes)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append("<styleSheet xmlns=\"").Append(Main).Append("\">");
        xml.Append(CultureInfo.InvariantCulture, $"""<numFmts count="{codes.Count}">""");
        for (int index = 0; index < codes.Count; index++)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<numFmt numFmtId="{FirstCustomNumberFormatId + index}" formatCode="{Escape(codes[index])}"/>""");
        }

        xml.Append("</numFmts>");
        xml.Append(
            """<fonts count="1"><font><sz val="11"/><name val="Calibri"/></font></fonts>""");
        xml.Append(
            """<fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills>""");
        xml.Append("""<borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>""");
        xml.Append("""<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<cellXfs count="{codes.Count}">""");
        for (int index = 0; index < codes.Count; index++)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<xf numFmtId="{FirstCustomNumberFormatId + index}" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>""");
        }

        xml.Append("</cellXfs>");
        xml.Append("""<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>""");
        xml.Append("""<dxfs count="0"/>""");
        xml.Append("</styleSheet>");
        return xml.ToString();
    }

    /// <summary>
    /// The same styles part with the <c>numFmts</c> element dropped and one <c>cellXfs</c> entry
    /// naming <see cref="GeneralNumberFormatId"/>. Everything else — element order, the single font,
    /// the two fills — is byte-identical to <see cref="Styles"/>, so the two fixtures differ in the
    /// number format and in nothing else that could explain a different Excel verdict.
    /// </summary>
    private static string GeneralStyles()
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append("<styleSheet xmlns=\"").Append(Main).Append("\">");
        xml.Append(
            """<fonts count="1"><font><sz val="11"/><name val="Calibri"/></font></fonts>""");
        xml.Append(
            """<fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills>""");
        xml.Append("""<borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>""");
        xml.Append("""<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<cellXfs count="1"><xf numFmtId="{GeneralNumberFormatId}" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/></cellXfs>""");
        xml.Append("""<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>""");
        xml.Append("""<dxfs count="0"/>""");
        xml.Append("</styleSheet>");
        return xml.ToString();
    }

    /// <summary>
    /// One numeric cell per format code. The value is the same in every cell — the fixture is about
    /// the code, so a varying value would make a difference attributable to two things at once.
    /// </summary>
    private static string Sheet(int rows)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append("<worksheet xmlns=\"").Append(Main).Append("\"><sheetData>");
        for (int index = 0; index < rows; index++)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<row r="{index + 1}"><c r="{CellReference(index)}" s="{index}"><v>1234.5</v></c></row>""");
        }

        xml.Append("</sheetData></worksheet>");
        return xml.ToString();
    }

    /// <summary>
    /// One numeric cell per value, every one carrying the single <c>cellXfs</c> entry
    /// <see cref="GeneralStyles"/> writes.
    /// </summary>
    /// <remarks>
    /// The values are written with <c>"R"</c> under the invariant culture: it is the shortest form
    /// that round-trips back to the same double, so the committed XML says exactly which double the
    /// case asserts about — and FS-01 §4.3 parses <c>&lt;v&gt;</c> with the same culture, so nothing
    /// is lost between the two. An exponent (<c>1E+11</c>) is inside <c>xsd:double</c>'s lexical
    /// space and inside the <c>NumberStyles.Float</c> that reader accepts.
    /// </remarks>
    private static string Sheet(IReadOnlyList<double> values)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append("<worksheet xmlns=\"").Append(Main).Append("\"><sheetData>");
        for (int index = 0; index < values.Count; index++)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<row r="{index + 1}"><c r="{CellReference(index)}" s="0"><v>{values[index].ToString("R", CultureInfo.InvariantCulture)}</v></c></row>""");
        }

        xml.Append("</sheetData></worksheet>");
        return xml.ToString();
    }

    /// <summary>
    /// XML attribute escaping. Format codes routinely carry <c>"</c>, <c>&lt;</c> and <c>&gt;</c> —
    /// a quoted literal, a condition modifier — so this is load-bearing rather than defensive.
    /// </summary>
    private static string Escape(string text) => text
        .Replace("&", "&amp;", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal)
        .Replace("\"", "&quot;", StringComparison.Ordinal);
}
