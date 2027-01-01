using System.Globalization;
using System.Text;

namespace Rendlio.Images.Tests;

/// <summary>
/// One media part of a package: where it sits, what <c>[Content_Types].xml</c> calls it, and
/// whether the container actually carries it.
/// </summary>
/// <param name="PartName">The part name inside the package.</param>
/// <param name="Extension">The extension <c>[Content_Types].xml</c> defaults on.</param>
/// <param name="ContentType">The content type that default declares.</param>
/// <param name="Bytes">The payload.</param>
internal sealed record MediaPart(string PartName, string Extension, string ContentType, byte[] Bytes)
{
    /// <summary>
    /// Whether the container carries the part. <see langword="false"/> writes the <c>image</c>
    /// relationship and no ZIP entry — a drawing promising bytes the package does not hold.
    /// </summary>
    internal bool Committed { get; init; } = true;

    /// <summary>
    /// The relationship id the drawing declares for this part. Assigned by
    /// <see cref="MediaPackages.Build"/> from the part's position, and quoted by a
    /// <see cref="PictureFrame"/> that embeds it.
    /// </summary>
    /// <param name="index">Position in the package's part list.</param>
    /// <returns>The <c>a:blip/@r:embed</c> value.</returns>
    internal static string EmbedId(int index) =>
        string.Create(CultureInfo.InvariantCulture, $"rId{index + 1}");
}

/// <summary>One anchored <c>xdr:pic</c>, and the one way it reaches (or fails to reach) its bytes.</summary>
/// <param name="Name"><c>xdr:cNvPr/@name</c>.</param>
/// <param name="EmbedId">
/// <c>a:blip/@r:embed</c>, or <see langword="null"/> for a frame that states none. An id no
/// relationship declares is as dangling as one whose target is absent.
/// </param>
internal sealed record PictureFrame(string Name, string? EmbedId)
{
    /// <summary>
    /// <c>a:blip/@r:link</c>. Written only when <see cref="EmbedId"/> is <see langword="null"/>
    /// unless <see cref="Both"/> says otherwise, and always declared as an external relationship —
    /// which is what a linked picture is.
    /// </summary>
    internal string? LinkTarget { get; init; }

    /// <summary><c>xdr:cNvPr/@hidden</c>.</summary>
    internal bool Hidden { get; init; }

    /// <summary>
    /// <c>xdr:clientData/@fPrintsWithSheet</c>. <see langword="true"/> — the schema's default — writes
    /// no attribute; <see langword="false"/> writes <c>fPrintsWithSheet="0"</c>, a picture FS-03
    /// §14.1 does not paint.
    /// </summary>
    internal bool PrintsWithSheet { get; init; } = true;

    /// <summary>
    /// Wraps the picture in an <c>xdr:grpSp</c>, so the anchor's content element is a group and the
    /// picture is one of its members. FS-03 §14 makes that one frame of kind
    /// <c>GroupShape</c>, whose member is a picture like any other (FS-19 §9.3).
    /// </summary>
    /// <remarks>
    /// Every group written states a whole child space — <c>a:off</c>, <c>a:ext</c>, <c>a:chOff</c>
    /// and <c>a:chExt</c>, all the anchor's own square — so FS-19 §9.1 maps it and layer 7 grades
    /// the group as drawn rather than as OPEN-37's group with no child space. <see cref="Hidden"/>
    /// still hides the picture, which is then the member it hides.
    /// </remarks>
    internal bool InGroup { get; init; }

    /// <summary>
    /// How many further <c>xdr:grpSp</c> nest inside the frame's group when <see cref="InGroup"/> is
    /// set, each the one member of the group around it and the innermost holding the picture — FS-19
    /// §9.1's recursion, a member whose content is another group.
    /// </summary>
    internal int NestedGroups { get; init; }

    /// <summary>
    /// Which group carries <c>xdr:cNvPr/@hidden</c> when <see cref="InGroup"/> is set: 0 the frame's
    /// own, 1 the first nested one, and so on; <see langword="null"/> for none.
    /// </summary>
    internal int? HiddenGroup { get; init; }

    /// <summary>
    /// Writes both attributes on one <c>a:blip</c>, which the schema admits and no FS section gives
    /// a precedence for (FS-01 OPEN-43).
    /// </summary>
    internal bool Both { get; init; }

    /// <summary>A frame with no <c>a:blip</c> at all — <c>xdr:blipFill</c> with only its stretch.</summary>
    internal bool NoBlip { get; init; }

    /// <summary>
    /// The <c>asvg:svgBlip/@r:embed</c> the blip's extension list carries — FS-01 §2.1.1's SVG
    /// picture, in the shape Excel writes one — or <see langword="null"/> for an ordinary picture.
    /// </summary>
    internal string? SvgEmbedId { get; init; }

    /// <summary>The attributes of <c>a:srcRect</c>, or empty for a picture that states none.</summary>
    internal string Crop { get; init; } = string.Empty;

    /// <summary><c>a:xfrm/@rot</c>, in sixtieth-thousandths of a degree.</summary>
    internal int Rotation { get; init; }
}

/// <summary>
/// Builds the one package shape every assertion in this assembly needs: one worksheet, one drawing,
/// N media parts and M anchored pictures over them.
/// </summary>
/// <remarks>
/// <para><b>Declarative because the axis is the markup, not the workbook.</b> Every test here asks
/// what FS-01 §2.1 says about one relationship between a frame and a part — embedded, dangling,
/// linked, absent, hidden, grouped — so the builder takes exactly those and holds the rest of the
/// package fixed. What varies in a test is what varies in the file.</para>
/// <para><b>Deliberately no <c>xl/styles.xml</c> and no <c>xl/theme/theme1.xml</c>.</b> Neither is
/// needed to anchor a picture, and four of the tree's five hand-written themes turned out to be
/// packages desktop Excel refuses (<c>spec/fixtures/README.md</c> §3). The parts that are not the
/// subject are the ones to leave out.</para>
/// <para><b>Packed stored</b>, like every generated package in the tree: deflate output is a
/// property of the runtime that produced it, and <see cref="ImageGuardFixtures"/> commits one of
/// these to git.</para>
/// </remarks>
internal static class MediaPackages
{
    /// <summary>The worksheet part every package here writes.</summary>
    internal const string WorksheetPart = "xl/worksheets/sheet1.xml";

    /// <summary>The drawing part every package here writes.</summary>
    internal const string DrawingPart = "xl/drawings/drawing1.xml";

    /// <summary>The width and height every anchor states, in EMU — 0.1 inch.</summary>
    internal const int AnchorExtentEmu = 91_440;

    private const string DrawingNamespace =
        "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";

    private const string DrawingMlNamespace = "http://schemas.openxmlformats.org/drawingml/2006/main";

    private const string RelationshipsNamespace =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    private const string PackageRelationshipsNamespace =
        "http://schemas.openxmlformats.org/package/2006/relationships";

    private const string SpreadsheetMlNamespace =
        "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private const string DrawingContentType =
        "application/vnd.openxmlformats-officedocument.drawing+xml";

    private const string SvgNamespace = "http://schemas.microsoft.com/office/drawing/2016/SVG/main";

    private const string SvgExtensionUri = "{96DAC541-7B7A-43D3-8B79-37D633B846F1}";

    /// <summary>The id the drawing's own <c>drawing/@r:id</c> takes, from the worksheet.</summary>
    private const string DrawingRelationshipId = "rId1";

    /// <summary>Builds one package.</summary>
    /// <param name="sheetName">The one sheet's name.</param>
    /// <param name="parts">The media parts, in the order the drawing's relationships number them.</param>
    /// <param name="frames">The anchored pictures, in document order.</param>
    /// <param name="bundledFont">
    /// Whether the workbook has a style part, whose font is one the engine bundles, so that a conversion has
    /// nothing to say about fonts. Without one Excel's own default font is asked for (FS-01 §6.4).
    /// </param>
    /// <param name="draft">Whether the sheet asks for draft quality, in which Excel prints no drawing (FS-03 §5.5).</param>
    /// <returns>The container's bytes.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static byte[] Build(
        string sheetName,
        IReadOnlyList<MediaPart> parts,
        IReadOnlyList<PictureFrame> frames,
        bool bundledFont = false,
        bool draft = false)
    {
        ArgumentNullException.ThrowIfNull(sheetName);
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentNullException.ThrowIfNull(frames);

        var entries = new List<ZipEntrySpec>
        {
            ZipEntrySpec.Text("[Content_Types].xml", ContentTypes(parts, bundledFont)),
            ZipEntrySpec.Text("_rels/.rels", PackageRels()),
            ZipEntrySpec.Text("xl/workbook.xml", Workbook(sheetName)),
            ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", WorkbookRels(bundledFont)),
            ZipEntrySpec.Text(WorksheetPart, Worksheet(draft)),
            ZipEntrySpec.Text("xl/worksheets/_rels/sheet1.xml.rels", WorksheetRels()),
            ZipEntrySpec.Text(DrawingPart, Drawing(frames)),
            ZipEntrySpec.Text("xl/drawings/_rels/drawing1.xml.rels", DrawingRels(parts, frames)),
        };

        if (bundledFont)
        {
            entries.Add(ZipEntrySpec.Text("xl/styles.xml", Styles()));
        }

        foreach (MediaPart part in parts.Where(static part => part.Committed))
        {
            entries.Add(new ZipEntrySpec(part.PartName, part.Bytes));
        }

        return ZipBuilder.BuildStored(entries);
    }

    private static string ContentTypes(IReadOnlyList<MediaPart> parts, bool bundledFont)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append("""<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">""");
        xml.Append(
            """<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>""");
        xml.Append("""<Default Extension="xml" ContentType="application/xml"/>""");

        // One Default per EXTENSION: ECMA-376 Part 2 §10.1.2.2 makes @Extension unique, so two .png
        // parts declare it once. A Default rather than an Override per part, which is how Excel
        // declares media and what puts the extension — all a codec sniffer has before it opens a
        // byte — into the package's own contract.
        var declared = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (MediaPart part in parts.Where(part => declared.Add(part.Extension)))
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<Default Extension="{part.Extension}" ContentType="{part.ContentType}"/>""");
        }

        xml.Append(
            """<Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<Override PartName="/{WorksheetPart}" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<Override PartName="/{DrawingPart}" ContentType="{DrawingContentType}"/>""");
        if (bundledFont)
        {
            xml.Append(
                """<Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/>""");
        }

        xml.Append("</Types>");
        return xml.ToString();
    }

    private static string PackageRels() => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="{PackageRelationshipsNamespace}"><Relationship Id="rId1" Type="{RelationshipsNamespace}/officeDocument" Target="xl/workbook.xml"/></Relationships>""");

    private static string Workbook(string sheetName) => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="{SpreadsheetMlNamespace}" xmlns:r="{RelationshipsNamespace}"><sheets><sheet name="{sheetName}" sheetId="1" r:id="rId1"/></sheets></workbook>""");

    private static string Styles() => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="{SpreadsheetMlNamespace}"><fonts count="1"><font><sz val="11"/><name val="Carlito"/></font></fonts><fills count="1"><fill><patternFill patternType="none"/></fill></fills><borders count="1"><border/></borders><cellXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellXfs></styleSheet>""");

    private static string WorkbookRels(bool bundledFont) => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="{PackageRelationshipsNamespace}"><Relationship Id="rId1" Type="{RelationshipsNamespace}/worksheet" Target="worksheets/sheet1.xml"/>{(bundledFont ? $"<Relationship Id=\"rId2\" Type=\"{RelationshipsNamespace}/styles\" Target=\"styles.xml\"/>" : string.Empty)}</Relationships>""");

    /// <summary>
    /// The smallest worksheet that can carry a drawing. The one <c>sheetView</c> is there because
    /// an empty <c>sheetViews</c> is a construct desktop Excel refuses (RE-141).
    /// </summary>
    private static string Worksheet(bool draft) => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="{SpreadsheetMlNamespace}" xmlns:r="{RelationshipsNamespace}"><dimension ref="A1"/><sheetViews><sheetView workbookViewId="0"/></sheetViews><sheetData/>{(draft ? "<pageSetup draft=\"1\"/>" : string.Empty)}<drawing r:id="{DrawingRelationshipId}"/></worksheet>""");

    private static string WorksheetRels() => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="{PackageRelationshipsNamespace}"><Relationship Id="{DrawingRelationshipId}" Type="{RelationshipsNamespace}/drawing" Target="../drawings/drawing1.xml"/></Relationships>""");

    /// <summary>
    /// One <c>oneCellAnchor</c> per frame, each a row further down so no two overlap and none of
    /// them leaves the addressable grid.
    /// </summary>
    private static string Drawing(IReadOnlyList<PictureFrame> frames)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<xdr:wsDr xmlns:xdr="{DrawingNamespace}" xmlns:a="{DrawingMlNamespace}" xmlns:r="{RelationshipsNamespace}">""");

        for (int index = 0; index < frames.Count; index++)
        {
            PictureFrame frame = frames[index];

            // @id is unique and non-zero, numbered from 2 the way Excel numbers a first shape.
            int shapeId = index + 2;
            xml.Append("<xdr:oneCellAnchor>");
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<xdr:from><xdr:col>0</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>{index}</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from>""");
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<xdr:ext cx="{AnchorExtentEmu}" cy="{AnchorExtentEmu}"/>""");

            if (frame.InGroup)
            {
                Group(xml, frame, shapeId, level: 0);
            }
            else
            {
                Picture(xml, frame, shapeId, frame.Name);
            }

            xml.Append(frame.PrintsWithSheet ? "<xdr:clientData/>" : """<xdr:clientData fPrintsWithSheet="0"/>""");
            xml.Append("</xdr:oneCellAnchor>");
        }

        xml.Append("</xdr:wsDr>");
        return xml.ToString();
    }

    /// <summary>
    /// One <c>xdr:grpSp</c> of a grouped frame, and inside it either the next nested group or the
    /// picture: the group's own non-visual properties first, which is what the reader takes as its
    /// name, then its transform, then its one member.
    /// </summary>
    /// <param name="xml">The drawing being written.</param>
    /// <param name="frame">The frame.</param>
    /// <param name="shapeId">The frame's own <c>@id</c>, which the members' ids are offset from.</param>
    /// <param name="level">0 for the frame's own group, then one more for each nested one.</param>
    private static void Group(StringBuilder xml, PictureFrame frame, int shapeId, int level)
    {
        string name = level == 0
            ? frame.Name
            : string.Create(CultureInfo.InvariantCulture, $"{frame.Name} Group {level}");
        int id = level == 0 ? shapeId : shapeId + 2_000 + level;
        string hidden = frame.HiddenGroup == level ? " hidden=\"1\"" : string.Empty;

        xml.Append("<xdr:grpSp><xdr:nvGrpSpPr>");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<xdr:cNvPr id="{id}" name="{name}"{hidden}/><xdr:cNvGrpSpPr/>""");
        xml.Append("</xdr:nvGrpSpPr><xdr:grpSpPr>");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<a:xfrm><a:off x="0" y="0"/><a:ext cx="{AnchorExtentEmu}" cy="{AnchorExtentEmu}"/><a:chOff x="0" y="0"/><a:chExt cx="{AnchorExtentEmu}" cy="{AnchorExtentEmu}"/></a:xfrm>""");
        xml.Append("</xdr:grpSpPr>");

        if (level < frame.NestedGroups)
        {
            Group(xml, frame, shapeId, level + 1);
        }
        else
        {
            Picture(xml, frame, shapeId + 1_000, $"{frame.Name} Member");
        }

        xml.Append("</xdr:grpSp>");
    }

    private static void Picture(StringBuilder xml, PictureFrame frame, int shapeId, string name)
    {
        string hidden = frame.Hidden ? " hidden=\"1\"" : string.Empty;

        xml.Append("<xdr:pic><xdr:nvPicPr>");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<xdr:cNvPr id="{shapeId}" name="{name}"{hidden}/>""");
        xml.Append("""<xdr:cNvPicPr><a:picLocks noChangeAspect="1"/></xdr:cNvPicPr>""");
        xml.Append("</xdr:nvPicPr><xdr:blipFill>");

        if (!frame.NoBlip)
        {
            xml.Append("<a:blip");
            if (frame.EmbedId is { } embed)
            {
                xml.Append(CultureInfo.InvariantCulture, $" r:embed=\"{embed}\"");
            }

            if (frame.LinkTarget is not null && (frame.EmbedId is null || frame.Both))
            {
                xml.Append(CultureInfo.InvariantCulture, $" r:link=\"{LinkIdOf(frame)}\"");
            }

            if (frame.SvgEmbedId is { } svg)
            {
                // FS-01 §2.1.1's file shape: the SVG in the blip's extension list, under the one
                // @uri Office files it by.
                xml.Append(
                    CultureInfo.InvariantCulture,
                    $"""><a:extLst><a:ext uri="{SvgExtensionUri}"><asvg:svgBlip xmlns:asvg="{SvgNamespace}" r:embed="{svg}"/></a:ext></a:extLst></a:blip>""");
            }
            else
            {
                xml.Append("/>");
            }
        }

        string crop = frame.Crop.Length == 0 ? string.Empty : $"<a:srcRect {frame.Crop}/>";
        string turn = frame.Rotation == 0
            ? string.Empty
            : string.Create(CultureInfo.InvariantCulture, $" rot=\"{frame.Rotation}\"");
        xml.Append(CultureInfo.InvariantCulture, $"{crop}<a:stretch><a:fillRect/></a:stretch></xdr:blipFill>");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<xdr:spPr><a:xfrm{turn}><a:off x="0" y="0"/><a:ext cx="{AnchorExtentEmu}" cy="{AnchorExtentEmu}"/></a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom></xdr:spPr>""");
        xml.Append("</xdr:pic>");
    }

    /// <summary>
    /// The relationship id a linked frame states. Derived from the frame's name so two links in one
    /// drawing get two ids without the caller having to number them.
    /// </summary>
    private static string LinkIdOf(PictureFrame frame) => string.Create(
        CultureInfo.InvariantCulture,
        $"rLink{frame.Name.GetHashCode(StringComparison.Ordinal) & 0xFFFF}");

    private static string DrawingRels(IReadOnlyList<MediaPart> parts, IReadOnlyList<PictureFrame> frames)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<Relationships xmlns="{PackageRelationshipsNamespace}">""");

        for (int index = 0; index < parts.Count; index++)
        {
            // Relative to the declaring part's own directory, xl/drawings/, so one step up and back
            // down into xl/media/. That is what makes a media part reachable THROUGH the drawing
            // rather than by its conventional name, and a resolved name is what the graph keys on.
            // A part that is not Committed still gets its relationship: the promise is the fixture.
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<Relationship Id="{MediaPart.EmbedId(index)}" Type="{RelationshipsNamespace}/image" Target="../{Relative(parts[index].PartName)}"/>""");
        }

        var linked = new HashSet<string>(StringComparer.Ordinal);
        foreach (PictureFrame frame in frames.Where(static frame => frame.LinkTarget is not null))
        {
            string id = LinkIdOf(frame);
            if (linked.Add(id))
            {
                xml.Append(
                    CultureInfo.InvariantCulture,
                    $"""<Relationship Id="{id}" Type="{RelationshipsNamespace}/image" Target="{frame.LinkTarget}" TargetMode="External"/>""");
            }
        }

        xml.Append("</Relationships>");
        return xml.ToString();
    }

    /// <summary>A part name relative to <c>xl/</c>, for a relationship declared from <c>xl/drawings/</c>.</summary>
    private static string Relative(string partName) =>
        partName.StartsWith("xl/", StringComparison.Ordinal) ? partName["xl/".Length..] : partName;
}
