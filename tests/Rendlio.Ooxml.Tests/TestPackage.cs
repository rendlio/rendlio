using System.Globalization;
using System.Text;

namespace Rendlio.Ooxml.Tests;

/// <summary>One relationship to write into a <c>.rels</c> part.</summary>
/// <param name="Id">The <c>Id</c> attribute.</param>
/// <param name="Type">The full relationship-type URI.</param>
/// <param name="Target">The <c>Target</c> attribute.</param>
/// <param name="External">Whether to write <c>TargetMode="External"</c>.</param>
internal sealed record Rel(string Id, string Type, string Target, bool External = false)
{
    /// <summary>A relationship of one of the <c>officeDocument/2006/relationships/</c> types.</summary>
    /// <param name="id">The <c>Id</c>.</param>
    /// <param name="suffix">The type suffix, as FS-01 §2.1's table spells it.</param>
    /// <param name="target">The <c>Target</c>.</param>
    /// <returns>The relationship.</returns>
    internal static Rel Office(string id, string suffix, string target) =>
        new(id, RelationshipRegistry.OfficeDocumentPrefix + suffix, target);
}

/// <summary>
/// Composes OPC packages part by part, so a part-graph test can state the one thing it is about
/// — an unknown relationship type, an absent target, an unconventional part name — and inherit
/// a package that is otherwise ordinary.
/// </summary>
internal static class TestPackage
{
    internal const string WorkbookType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml";

    internal const string WorksheetType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml";

    internal const string CorePropertiesType = "application/vnd.openxmlformats-package.core-properties+xml";

    private const string ContentTypesNamespace =
        "http://schemas.openxmlformats.org/package/2006/content-types";

    private const string RelationshipsNamespace =
        "http://schemas.openxmlformats.org/package/2006/relationships";

    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    /// <summary>Markup Compatibility, so a body can wrap markup in an <c>mc:AlternateContent</c>.</summary>
    private const string MarkupCompatibility = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    /// <summary>
    /// A namespace this engine does not read, declared on the <c>worksheet</c> root of every package
    /// built by <see cref="WithWorksheetBody"/> and named in its <c>mc:Ignorable</c>.
    /// </summary>
    /// <remarks>
    /// So a body can write <c>&lt;foo:ext&gt;</c> without re-declaring anything, which is what
    /// FS-01 §2.3's "ignoring unknown attributes/elements in listed namespaces without warning"
    /// has to be tested against. A <c>urn:</c> name rather than an <c>http:</c> one so it can never
    /// be mistaken for something resolvable.
    /// </remarks>
    internal const string ForeignNamespace = "urn:rendlio-tests:not-understood";

    private const string RelationshipsPrefix = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>Builds a package from explicit parts.</summary>
    /// <param name="parts">Part name and content, in the order they should appear.</param>
    /// <returns>The container bytes.</returns>
    internal static byte[] Of(params (string Name, string Content)[] parts) =>
        ZipBuilder.Build([.. parts.Select(static part => ZipEntrySpec.Text(part.Name, part.Content))]);

    /// <summary>
    /// The same parts as <see cref="Of"/>, <b>stored</b> rather than deflated — so the container
    /// bytes are a function of the content alone.
    /// </summary>
    /// <param name="parts">Part name and content, in the order they should appear.</param>
    /// <returns>The container bytes.</returns>
    /// <remarks>
    /// <para>
    /// <see cref="Of"/>'s bytes are not: deflate output depends on the runtime that produced it,
    /// and .NET 8 and .NET 10 disagree. Measured on this repository — the same
    /// <c>xl/worksheets/sheet1.xml</c>, byte-identical at 5 782 bytes, deflates to 1 004 bytes
    /// under net10.0 and 1 003 under net8.0 at <c>CompressionLevel.SmallestSize</c>. Small parts
    /// happen to agree, which is why this has stayed invisible.
    /// </para>
    /// <para>
    /// That matters wherever a fixture's bytes are themselves the evidence: this project's test
    /// projects multi-target, so a "the committed bytes still match the generator" assertion runs
    /// under both runtimes and **cannot** be satisfied by any single file once a part crosses the
    /// size where the two implementations diverge. Storing removes the runtime from the answer.
    /// Use it for a fixture whose exact bytes are cited somewhere — an oracle probe input, whose
    /// SHA-256 appears in a probe record, a README and <c>spec/excel-verdicts.json</c>.
    /// </para>
    /// </remarks>
    internal static byte[] Stored(params (string Name, string Content)[] parts) =>
        ZipBuilder.Build(
            [.. parts.Select(static part => ZipEntrySpec.Text(part.Name, part.Content, ZipMethod.Stored))]);

    /// <summary>
    /// The ordinary five-part package: content types, package rels, workbook, workbook rels and
    /// one worksheet — with the workbook's own relationships replaced by
    /// <paramref name="workbookRels"/>.
    /// </summary>
    /// <param name="workbookRels">The workbook's relationships. A worksheet is not implied.</param>
    /// <param name="extra">Further parts to include.</param>
    /// <returns>The container bytes.</returns>
    internal static byte[] WithWorkbookRels(
        IEnumerable<Rel> workbookRels,
        params (string Name, string Content)[] extra) =>
        Of(
        [
            ("[Content_Types].xml", ContentTypes(("/xl/workbook.xml", WorkbookType))),
            ("_rels/.rels", Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
            ("xl/workbook.xml", Workbook()),
            ("xl/_rels/workbook.xml.rels", Rels([.. workbookRels])),
            .. extra,
        ]);

    /// <summary>A <c>[Content_Types].xml</c> with the two conventional defaults plus overrides.</summary>
    /// <param name="overrides">Package-absolute part name and content type.</param>
    /// <returns>The part's content.</returns>
    internal static string ContentTypes(params (string PartName, string Type)[] overrides)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append("<Types xmlns=\"").Append(ContentTypesNamespace).Append("\">");
        xml.Append(
            """<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>""");
        xml.Append("""<Default Extension="xml" ContentType="application/xml"/>""");
        foreach ((string partName, string type) in overrides)
        {
            xml.Append("<Override PartName=\"").Append(partName)
                .Append("\" ContentType=\"").Append(type).Append("\"/>");
        }

        xml.Append("</Types>");
        return xml.ToString();
    }

    /// <summary>A <c>.rels</c> part.</summary>
    /// <param name="relationships">The relationships to write.</param>
    /// <returns>The part's content.</returns>
    internal static string Rels(params Rel[] relationships)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append("<Relationships xmlns=\"").Append(RelationshipsNamespace).Append("\">");
        foreach (Rel relationship in relationships)
        {
            xml.Append("<Relationship Id=\"").Append(relationship.Id)
                .Append("\" Type=\"").Append(relationship.Type)
                .Append("\" Target=\"").Append(relationship.Target).Append('"');
            if (relationship.External)
            {
                xml.Append(" TargetMode=\"External\"");
            }

            xml.Append("/>");
        }

        xml.Append("</Relationships>");
        return xml.ToString();
    }

    /// <summary>
    /// The ordinary package with <c>workbook.xml</c>'s <em>content</em> supplied by the caller —
    /// for the tests whose subject is that part rather than the graph around it.
    /// </summary>
    /// <param name="workbookBody">
    /// The children of the <c>workbook</c> element: <c>workbookPr</c>, <c>sheets</c>,
    /// <c>definedNames</c>, <c>calcPr</c>. The root element and its namespaces are supplied.
    /// </param>
    /// <param name="workbookRels">The workbook's relationships. A worksheet is not implied.</param>
    /// <param name="extra">Further parts to include.</param>
    /// <returns>The container bytes.</returns>
    internal static byte[] WithWorkbookBody(
        string workbookBody,
        IEnumerable<Rel> workbookRels,
        params (string Name, string Content)[] extra) =>
        Of(
        [
            ("[Content_Types].xml", ContentTypes(("/xl/workbook.xml", WorkbookType))),
            ("_rels/.rels", Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
            (
                "xl/workbook.xml",
                $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="{Main}" xmlns:r="{RelationshipsPrefix}">{workbookBody}</workbook>"""),
            ("xl/_rels/workbook.xml.rels", Rels([.. workbookRels])),
            .. extra,
        ]);

    /// <summary>
    /// The ordinary package with the <em>worksheet</em>'s content supplied by the caller — for the
    /// tests whose subject is FS-01 §3's streamed pass rather than the graph or the workbook.
    /// </summary>
    /// <param name="worksheetBody">
    /// The children of the <c>worksheet</c> element: <c>sheetPr</c>, <c>sheetFormatPr</c>,
    /// <c>cols</c>, <c>sheetData</c>, and whatever else the case is about. The root element and its
    /// namespaces — including <c>r</c>, for a <c>drawing</c> — are supplied.
    /// </param>
    /// <param name="sheetRels">
    /// The worksheet's own relationships, or empty for a sheet with no <c>.rels</c> part at all.
    /// </param>
    /// <param name="extra">Further parts to include.</param>
    /// <returns>The container bytes.</returns>
    internal static byte[] WithWorksheetBody(
        string worksheetBody,
        IEnumerable<Rel>? sheetRels = null,
        params (string Name, string Content)[] extra)
    {
        List<Rel> relationships = [.. sheetRels ?? []];
        return Of(
        [
            (
                "[Content_Types].xml",
                ContentTypes(("/xl/workbook.xml", WorkbookType), ("/xl/worksheets/sheet1.xml", WorksheetType))),
            ("_rels/.rels", Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
            ("xl/workbook.xml", Workbook()),
            ("xl/_rels/workbook.xml.rels", Rels(Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml"))),
            (
                "xl/worksheets/sheet1.xml",
                $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="{Main}" xmlns:r="{RelationshipsPrefix}" xmlns:mc="{MarkupCompatibility}" xmlns:foo="{ForeignNamespace}" mc:Ignorable="foo">{worksheetBody}</worksheet>"""),
            .. relationships.Count == 0
                ? Array.Empty<(string, string)>()
                : [("xl/worksheets/_rels/sheet1.xml.rels", Rels([.. relationships]))],
            .. extra,
        ]);
    }

    /// <summary>
    /// The same package with <em>several</em> worksheets, one body each — for the tests whose
    /// subject is a per-sheet fact, which needs a second sheet before it is one at all.
    /// </summary>
    /// <param name="worksheetBodies">
    /// The children of each <c>worksheet</c> element, in workbook sheet order. Sheet <c>n</c> is
    /// named <c>Sheet{n}</c> and lives in <c>xl/worksheets/sheet{n}.xml</c>, so the workbook's
    /// <c>sheets</c> order and its worksheet relationships agree — which is what
    /// <see cref="WorksheetRun"/> matches parts to sheets by.
    /// </param>
    /// <returns>The container bytes.</returns>
    /// <remarks>
    /// Kept beside <see cref="WithWorksheetBody"/> rather than folded into it: that one declares
    /// the <c>mc</c> and <c>foo</c> namespaces its callers write markup-compatibility bodies
    /// against, and a sheet count is not the axis those tests vary.
    /// </remarks>
    internal static byte[] WithWorksheetBodies(params string[] worksheetBodies)
    {
        var sheets = new StringBuilder();
        List<(string PartName, string Type)> overrides = [("/xl/workbook.xml", WorkbookType)];
        var relationships = new List<Rel>();
        var parts = new List<(string Name, string Content)>();

        for (int index = 0; index < worksheetBodies.Length; index++)
        {
            string id = string.Create(CultureInfo.InvariantCulture, $"rId{index + 1}");
            string target = string.Create(CultureInfo.InvariantCulture, $"worksheets/sheet{index + 1}.xml");
            sheets.Append(
                CultureInfo.InvariantCulture,
                $"""<sheet name="Sheet{index + 1}" sheetId="{index + 1}" r:id="{id}"/>""");
            overrides.Add(("/xl/" + target, WorksheetType));
            relationships.Add(Rel.Office(id, "worksheet", target));
            parts.Add((
                "xl/" + target,
                $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="{Main}">{worksheetBodies[index]}</worksheet>"""));
        }

        return Of(
        [
            ("[Content_Types].xml", ContentTypes([.. overrides])),
            ("_rels/.rels", Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
            (
                "xl/workbook.xml",
                $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="{Main}" xmlns:r="{RelationshipsPrefix}"><sheets>{sheets}</sheets></workbook>"""),
            ("xl/_rels/workbook.xml.rels", Rels([.. relationships])),
            .. parts,
        ]);
    }

    /// <summary>A minimal workbook part in a given main namespace.</summary>
    /// <param name="mainNamespace">The root element's namespace; transitional by default.</param>
    /// <returns>The part's content.</returns>
    internal static string Workbook(string? mainNamespace = null) =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="{mainNamespace ?? Main}" xmlns:r="{RelationshipsPrefix}"><sheets><sheet name="Sheet1" sheetId="1" r:id="rId1"/></sheets></workbook>""";

    /// <summary>A minimal worksheet part.</summary>
    /// <returns>The part's content.</returns>
    internal static string Worksheet() =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="{Main}"><sheetData/></worksheet>""";

    /// <summary>A core-properties part carrying a title and a creator.</summary>
    /// <param name="title">The <c>dc:title</c>, or null to omit the element.</param>
    /// <param name="creator">The <c>dc:creator</c>, or null to omit the element.</param>
    /// <returns>The part's content.</returns>
    internal static string CoreProperties(string? title, string? creator)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(
            """<cp:coreProperties xmlns:cp="http://schemas.openxmlformats.org/package/2006/metadata/core-properties" xmlns:dc="http://purl.org/dc/elements/1.1/" xmlns:dcterms="http://purl.org/dc/terms/">""");

        // Written in the order Excel writes them, with a dcterms element between the two, so the
        // reader is shown a part where the two elements it wants are not adjacent.
        if (title is not null)
        {
            xml.Append("<dc:title>").Append(title).Append("</dc:title>");
        }

        xml.Append("""<dcterms:created xsi:type="dcterms:W3CDTF" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">1970-01-01T00:00:00Z</dcterms:created>""");
        if (creator is not null)
        {
            xml.Append("<dc:creator>").Append(creator).Append("</dc:creator>");
        }

        xml.Append("<cp:revision>1</cp:revision>");
        xml.Append("</cp:coreProperties>");
        return xml.ToString();
    }
}
