using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// One media part of a fixture package: where it sits, what <c>[Content_Types].xml</c> calls it,
/// and the bytes.
/// </summary>
/// <param name="PartName">The part name inside the package.</param>
/// <param name="Extension">The extension <c>[Content_Types].xml</c> defaults on.</param>
/// <param name="ContentType">The content type that default declares.</param>
/// <param name="PictureName">The <c>xdr:cNvPr/@name</c> of the picture that embeds it.</param>
/// <param name="Bytes">The image bytes.</param>
internal sealed record MediaSpec(
    string PartName,
    string Extension,
    string ContentType,
    string PictureName,
    byte[] Bytes)
{
    /// <summary>
    /// Whether the package actually carries the part. <see langword="false"/> writes the anchor and
    /// the <c>image</c> relationship but no ZIP entry — a drawing that promises bytes the container
    /// does not hold, which is the whole subject of <see cref="ImageFixtures.DanglingBlip"/>.
    /// </summary>
    /// <remarks>
    /// An <c>init</c> property rather than a sixth positional parameter, so the three fixtures that
    /// predate it keep reading as five-argument constructions of parts that are obviously there.
    /// <see cref="Bytes"/> is still required and is still real: the phantom part's payload is what
    /// the fixture would have carried, which keeps the generator honest about what is missing.
    /// </remarks>
    internal bool Committed { get; init; } = true;
}

/// <summary>
/// The generator behind <c>spec/fixtures/IMG/*/input.xlsx</c> — FS-01 §2.1's image codec
/// normalisation, whose two feature rows (<c>F-IMG-transcode</c>, <c>F-IMG-metafile</c>) were M1S
/// and OUT when these were written and so needed a fixture by gate G1 before any codec existed
/// (<c>FEATURE-REGISTRY-TOOLING.md</c> §6.3); the transcode row is M1 since RE-1253, and its
/// fixture is the one the codec is held to. Same contract as <see cref="ParseFixtures"/>: the
/// committed bytes are what the tests read, and this type exists so they can be rebuilt and
/// inspected rather than excavated.
/// </summary>
/// <remarks>
/// <para><b>Every image is hand-authored and small enough to audit byte by byte.</b> No encoder
/// runs here — an image produced by a library is an image whose bytes move when the library
/// moves, and FS-00 §3 R4 makes the committed package a pure function of this file. Each builder
/// below states the structure it writes and where the field order comes from.</para>
/// <para><b>The images are real, not stubs.</b> The whole subject matter is what a decoder does
/// with these bytes, so a part carrying a pattern no decoder accepts would pin nothing — only
/// that the transcode failed. Each raster is a valid 2 × 2 image and each metafile a valid empty
/// one, which is also why they are this small: the <em>format</em> is the axis, never the pixel
/// count.</para>
/// </remarks>
internal static partial class ImageFixtures
{
    /// <summary>FS-01 §2.1 — the three raster codecs that are decoded and re-encoded as PNG.</summary>
    internal const string RasterTranscode = "IMG/raster-transcode";

    /// <summary>FS-01 §2.1 — the two vector metafile formats that are never rendered.</summary>
    internal const string VectorMetafile = "IMG/vector-metafile";

    /// <summary>
    /// FS-01 §2.1's pass-through pair, anchored: the fixture <b>OPEN-38 (b)</b> asks for by name —
    /// "one JPEG and one PNG anchored picture" — and the one the §2.1 table's last row changed
    /// with. Its subject is not a codec: a JPEG and a PNG need none, and the two IMG rows beside it
    /// are about one. Its subject is that a picture whose bytes this engine would pass through
    /// verbatim is still not <em>drawn</em> at this milestone, and so still owes the report a
    /// sentence — <c>F-IMG-picture</c>, emitted per frame by <c>DrawingFrames</c>.
    /// </summary>
    internal const string AnchoredPicture = "IMG/anchored-picture-png-jpeg";

    /// <summary>
    /// FS-01 §2.1's byteless picture: two anchored <c>xdr:pic</c> on one sheet, whose
    /// <c>a:blip/@r:embed</c> ids are both declared by <c>drawing1.xml.rels</c> and only one of
    /// which reaches a part the container carries. The fixture RE-220 asked for, and the one
    /// <b>W4106</b> is pinned against.
    /// </summary>
    /// <remarks>
    /// The dangling half is a <em>declared</em> relationship whose target is absent, not an
    /// <c>r:id</c> the rels never mention. Both dangle in the sense FS-01 §2.1 means — the frame
    /// resolves to no part either way — and this is the one a real file reaches: a workbook whose
    /// media part was lost by an editor keeps its relationship. It is also the shape RE-220
    /// measured Excel 16.0.20326 opening with no repair prompt, which is why the second half of
    /// this package is a phantom part rather than a broken id.
    /// </remarks>
    internal const string DanglingBlip = "IMG/dangling-blip";

    /// <summary>
    /// FS-03 §14.1's layer-7 picture arm (RE-1248): every anchor kind FS-03 §14 names and every
    /// disposition §14.1 gives a picture, in one workbook of two sheets — the fixture whose golden
    /// is the IR a product conversion draws.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Not one of <see cref="All"/>.</b> Those four are one-sheet packages of
    /// <c>oneCellAnchor</c> pictures, one per media part, and <c>ImageFixtureTests</c> holds every
    /// one of them to that shape. This one is deliberately not that shape — two sheets, three
    /// anchor kinds, one part embedded three times, frames that draw nothing — so it has its own
    /// census (<c>AnchoredPicturesFixtureTests</c>) and joins the others only in
    /// <see cref="Generated"/>, which is the regeneration list.
    /// </para>
    /// <para>
    /// <b>The grid is stated, not measured</b>, as <c>LAY/drawing-extent</c> states it: columns 1–40
    /// at <c>width="10.7109375"</c> (56.25 pt under the Calibri 11 Normal font's MDW of 7 px) and a
    /// <c>defaultRowHeight</c> of 20 pt with <c>customHeight</c>, so every rectangle in the README is
    /// arithmetic: <c>colX(n) = (n − 1) × 56.25</c>, <c>rowY(n) = (n − 1) × 20</c>.
    /// </para>
    /// </remarks>
    internal const string AnchoredPictures = "IMG/anchored-pictures";

    /// <summary><see cref="AnchoredPictures"/>' first sheet: seven pictures, every disposition.</summary>
    internal const string PicturesSheet = "Pictures";

    /// <summary><see cref="AnchoredPictures"/>' second sheet: one picture across a manual row break.</summary>
    internal const string BreakSheet = "Break";

    /// <summary>
    /// The 8 × 8 grey baseline JPEG <c>spec/fixtures/PDF/image-jpeg-passthrough</c> carries as its
    /// <c>images[0]</c>, byte for byte — 331 bytes, every one of them documented segment by segment
    /// in that fixture's README, and <c>AnchoredPicturesFixtureTests</c> holds the two equal.
    /// </summary>
    internal const string GreyJpegBase64 =
        "/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDABALDA4MChAODQ4SERATGCgaGBYWGDEjJR0oOjM9PDkzODdASFxOQERXRTc4UG1RV19iZ2hnPk1xeXBkeFxlZ2P/"
        + "wAALCAAIAAgBAREA/8QAHwAAAQUBAQEBAQEAAAAAAAAAAAECAwQFBgcICQoL/8QAtRAAAgEDAwIEAwUFBAQAAAF9AQIDAAQRBRIhMUEGE1FhByJxFDKBkaEI"
        + "I0KxwRVS0fAkM2JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRkdISUpTVFVWV1hZWmNkZWZnaGlqc3R1dnd4eXqDhIWGh4iJipKTlJWWl5iZmqKjpKWmp6ip"
        + "qrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uHi4+Tl5ufo6erx8vP09fb3+Pn6/9oACAEBAAA/ACv/2Q==";

    /// <summary>The one sheet of <see cref="RasterTranscode"/>.</summary>
    internal const string RasterSheet = "Rasters";

    /// <summary>The one sheet of <see cref="VectorMetafile"/>.</summary>
    internal const string VectorSheet = "Vectors";

    /// <summary>The one sheet of <see cref="AnchoredPicture"/>.</summary>
    internal const string AnchoredSheet = "Logos";

    /// <summary>The one sheet of <see cref="DanglingBlip"/>.</summary>
    internal const string DanglingSheet = "Broken";

    /// <summary>The worksheet part of both fixtures.</summary>
    internal const string WorksheetPart = "xl/worksheets/sheet1.xml";

    /// <summary>The drawing part of both fixtures — what the sheet's <c>drawing/@r:id</c> resolves to.</summary>
    internal const string DrawingPart = "xl/drawings/drawing1.xml";

    /// <summary>The <c>drawing/@r:id</c> both fixtures' sheets state.</summary>
    internal const string DrawingRelationshipId = "rId1";

    /// <summary>The width and height every picture's anchor states, in EMU (one inch).</summary>
    internal const int AnchorExtentEmu = 914_400;

    /// <summary>The directory every media part of both fixtures sits in.</summary>
    internal const string MediaDirectory = "xl/media/";

    private const string SpreadsheetDrawingNamespace =
        "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";

    /// <summary>
    /// The content type <c>xl/drawings/drawing1.xml</c> declares. Spelled here rather than taken
    /// from a production constant because no reader has one: FS-01 §2.1 classifies a drawing by
    /// its <em>relationship type</em>, and its content type is only what the package must declare
    /// for Excel to open the file.
    /// </summary>
    internal const string DrawingContentType = "application/vnd.openxmlformats-officedocument.drawing+xml";

    /// <summary>
    /// The one-sheet fixtures — every one a single <c>oneCellAnchor</c> picture per media part, the
    /// shape <c>ImageFixtureTests</c> asserts of each.
    /// </summary>
    internal static IReadOnlyList<string> All =>
        [AnchoredPicture, DanglingBlip, RasterTranscode, VectorMetafile];

    /// <summary>
    /// Every fixture this generator can produce: <see cref="All"/>, <see cref="AnchoredPictures"/>
    /// and FS-01 §2.1.1's two SVG fixtures, <see cref="SvgIcons"/> and <see cref="SvgFallback"/>.
    /// </summary>
    internal static IReadOnlyList<string> Generated => [.. All, AnchoredPictures, SvgIcons, SvgFallback];

    /// <summary>
    /// <see cref="AnchoredPicture"/>'s media parts, in the order the drawing embeds them: the two
    /// payloads FS-08 §3's IR admits and §2.1 passes through verbatim, one each.
    /// </summary>
    internal static IReadOnlyList<MediaSpec> AnchoredMedia =>
    [
        new("xl/media/image1.png", "png", "image/png", "Logo PNG", LayoutFixtures.Png()),
        new("xl/media/image2.jpg", "jpg", "image/jpeg", "Logo JPEG", Jpeg()),
    ];

    /// <summary>
    /// <see cref="DanglingBlip"/>'s two media specs, in the order the drawing embeds them: one part
    /// the package carries and one it only promises.
    /// </summary>
    /// <remarks>
    /// The present half is <see cref="LayoutFixtures.Png()"/>, the same eighty-two-byte payload
    /// <see cref="AnchoredMedia"/>'s first part carries — so a report that named the wrong picture
    /// could not hide behind a difference in the bytes. Both specs declare <c>png</c>, which is
    /// what makes the second one's absence the only difference between them.
    /// </remarks>
    internal static IReadOnlyList<MediaSpec> DanglingMedia =>
    [
        new("xl/media/image1.png", "png", "image/png", "Logo", LayoutFixtures.Png()),
        new("xl/media/image2.png", "png", "image/png", "Missing Logo", LayoutFixtures.Png())
        {
            Committed = false,
        },
    ];

    /// <summary>
    /// <see cref="RasterTranscode"/>'s media parts, in the order the drawing embeds them: the
    /// three raster formats FS-01 §2.1 names for transcoding, one each.
    /// </summary>
    internal static IReadOnlyList<MediaSpec> RasterMedia =>
    [
        new("xl/media/image1.bmp", "bmp", "image/bmp", "Bitmap", Bmp()),
        new("xl/media/image2.gif", "gif", "image/gif", "Gif", Gif()),
        new("xl/media/image3.tif", "tif", "image/tiff", "Tiff", Tiff()),
    ];

    /// <summary>
    /// <see cref="VectorMetafile"/>'s media parts, in the order the drawing embeds them: both
    /// metafile formats FS-01 §2.1 names, one each.
    /// </summary>
    internal static IReadOnlyList<MediaSpec> VectorMedia =>
    [
        new("xl/media/image1.emf", "emf", "image/x-emf", "Emf", Emf()),
        new("xl/media/image2.wmf", "wmf", "image/x-wmf", "Wmf", Wmf()),
    ];

    /// <summary>
    /// <see cref="AnchoredPictures"/>' three media parts, in the order the package lists them: the
    /// RGBA PNG and the grey JPEG sheet 1's drawing embeds, then the RGB PNG sheet 2's embeds. Each
    /// names the first picture that embeds it.
    /// </summary>
    internal static IReadOnlyList<MediaSpec> AnchoredPicturesMedia =>
    [
        new("xl/media/image1.png", "png", "image/png", "Alpha PNG", AlphaPng()),
        new("xl/media/image2.jpeg", "jpeg", "image/jpeg", "Grey JPEG", GreyJpeg()),
        new("xl/media/image3.png", "png", "image/png", "Split PNG", LayoutFixtures.Png()),
    ];

    /// <summary>The media parts of one fixture, in drawing order.</summary>
    /// <param name="fixture">One of the constants on this type.</param>
    /// <returns>The media specs.</returns>
    /// <exception cref="ArgumentOutOfRangeException">No such fixture.</exception>
    internal static IReadOnlyList<MediaSpec> Media(string fixture) => fixture switch
    {
        AnchoredPicture => AnchoredMedia,
        AnchoredPictures => AnchoredPicturesMedia,
        DanglingBlip => DanglingMedia,
        RasterTranscode => RasterMedia,
        VectorMetafile => VectorMedia,
        SvgIcons => SvgIconsMedia,
        SvgFallback => SvgFallbackMedia,
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown IMG fixture."),
    };

    /// <summary>The bytes of one fixture's <c>input.xlsx</c>.</summary>
    /// <param name="fixture">One of the constants on this type.</param>
    /// <returns>The file's bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">No such fixture.</exception>
    internal static byte[] Build(string fixture) => fixture switch
    {
        AnchoredPicture => BuildPackage(AnchoredSheet, AnchoredMedia),
        AnchoredPictures => AnchoredPicturesPackage(),
        DanglingBlip => BuildPackage(DanglingSheet, DanglingMedia),
        RasterTranscode => BuildPackage(RasterSheet, RasterMedia),
        VectorMetafile => BuildPackage(VectorSheet, VectorMedia),
        SvgIcons => SvgPackage(SvgIconsSheet, SvgIconsMedia, SvgIconsPictures),
        SvgFallback => SvgPackage(SvgFallbackSheet, SvgFallbackMedia, SvgFallbackPictures),
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown IMG fixture."),
    };

    /// <summary>
    /// The relationship id the drawing gives the media part at <paramref name="index"/>. The
    /// drawing part's own relationships are numbered from 1 independently of the sheet's.
    /// </summary>
    /// <param name="index">Position in the fixture's media list.</param>
    /// <returns>The <c>a:blip/@r:embed</c> value.</returns>
    internal static string EmbedId(int index) =>
        string.Create(CultureInfo.InvariantCulture, $"rId{index + 1}");

    /// <summary>The file name of a media part, without its <see cref="MediaDirectory"/> prefix.</summary>
    /// <param name="spec">The media part.</param>
    /// <returns>The file name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="spec"/> is null.</exception>
    /// <exception cref="ArgumentException">The part is not under <see cref="MediaDirectory"/>.</exception>
    internal static string FileNameOf(MediaSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);

        // Checked rather than sliced blindly: a part moved out of xl/media/ would otherwise get a
        // relationship target made of the wrong half of its name, and a broken r:embed does not
        // fail either the parse or an Excel open — it silently anchors a picture at nothing.
        if (!spec.PartName.StartsWith(MediaDirectory, StringComparison.Ordinal))
        {
            throw new ArgumentException(
                $"Media part '{spec.PartName}' is not under '{MediaDirectory}'.",
                nameof(spec));
        }

        return spec.PartName[MediaDirectory.Length..];
    }

    /// <summary>
    /// One workbook, one worksheet, one drawing, and one picture per media part. Deliberately no
    /// <c>xl/styles.xml</c> and no <c>xl/theme/theme1.xml</c>: neither is needed to anchor a
    /// picture, and four of the tree's five hand-written themes turned out to be packages desktop
    /// Excel refuses (<c>spec/fixtures/README.md</c> §3). The parts that are not the subject are
    /// the ones to leave out.
    /// </summary>
    private static byte[] BuildPackage(string sheetName, IReadOnlyList<MediaSpec> media)
    {
        var entries = new List<ZipEntrySpec>
        {
            ZipEntrySpec.Text("[Content_Types].xml", ContentTypes(media)),
            ZipEntrySpec.Text("_rels/.rels", PackageRels()),
            ZipEntrySpec.Text("xl/workbook.xml", Workbook(sheetName)),
            ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", WorkbookRels()),
            ZipEntrySpec.Text(WorksheetPart, Worksheet()),
            ZipEntrySpec.Text("xl/worksheets/_rels/sheet1.xml.rels", WorksheetRels()),
            ZipEntrySpec.Text(DrawingPart, Drawing(media)),
            ZipEntrySpec.Text("xl/drawings/_rels/drawing1.xml.rels", DrawingRels(media)),
        };

        foreach (MediaSpec spec in media)
        {
            // A spec that is not Committed contributes its anchor and its relationship above and
            // no entry here: the package promises a picture whose bytes it does not carry, which
            // is the construct FS-01 §2.1 reports as W4106 and nothing else in this tree produces.
            if (spec.Committed)
            {
                entries.Add(new ZipEntrySpec(spec.PartName, spec.Bytes));
            }
        }

        return ZipBuilder.BuildStored(entries);
    }

    private static string ContentTypes(IReadOnlyList<MediaSpec> media)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<Types xmlns="{OoxmlNamespaces.ContentTypes}">""");
        xml.Append(
            """<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>""");
        xml.Append("""<Default Extension="xml" ContentType="application/xml"/>""");

        // A Default per media extension rather than an Override per part: that is how Excel
        // declares media, and it puts the extension — the only thing a codec sniffer has before it
        // opens the bytes — into the package's own contract.
        //
        // Per EXTENSION, and the set is what enforces it: two parts of one format is an ordinary
        // package (IMG/dangling-blip carries two .png specs) and two <Default Extension="png">
        // elements is not — ECMA-376 Part 2 §10.1.2.2 makes a Default's @Extension unique, and
        // OpcPartGraph's own duplicate check would refuse the file before any picture was read.
        var declared = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (MediaSpec spec in media)
        {
            if (declared.Add(spec.Extension))
            {
                xml.Append(
                    CultureInfo.InvariantCulture,
                    $"""<Default Extension="{spec.Extension}" ContentType="{spec.ContentType}"/>""");
            }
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
        xml.Append("</Types>");
        return xml.ToString();
    }

    private static string PackageRels() => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="{OoxmlNamespaces.PackageRelationships}"><Relationship Id="rId1" Type="{OoxmlNamespaces.OfficeDocumentRelationships}/officeDocument" Target="xl/workbook.xml"/></Relationships>""");

    private static string Workbook(string sheetName) => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="{OoxmlNamespaces.SpreadsheetMl}" xmlns:r="{OoxmlNamespaces.OfficeDocumentRelationships}"><sheets><sheet name="{sheetName}" sheetId="1" r:id="rId1"/></sheets></workbook>""");

    private static string WorkbookRels() => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="{OoxmlNamespaces.PackageRelationships}"><Relationship Id="rId1" Type="{OoxmlNamespaces.OfficeDocumentRelationships}/worksheet" Target="worksheets/sheet1.xml"/></Relationships>""");

    /// <summary>
    /// The smallest worksheet that can carry a drawing: <c>CT_Worksheet</c> requires
    /// <c>sheetData</c>, <c>drawing</c> sits at the end of its sequence, and the one
    /// <c>sheetView</c> is there because an empty <c>sheetViews</c> is a construct desktop Excel
    /// refuses (RE-141, pinned by <c>ParseFixtureTests</c> over every committed package).
    /// </summary>
    private static string Worksheet() => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="{OoxmlNamespaces.SpreadsheetMl}" xmlns:r="{OoxmlNamespaces.OfficeDocumentRelationships}"><dimension ref="A1"/><sheetViews><sheetView workbookViewId="0"/></sheetViews><sheetData/><drawing r:id="{DrawingRelationshipId}"/></worksheet>""");

    private static string WorksheetRels() => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="{OoxmlNamespaces.PackageRelationships}"><Relationship Id="{DrawingRelationshipId}" Type="{OoxmlNamespaces.OfficeDocumentRelationships}/drawing" Target="../drawings/drawing1.xml"/></Relationships>""");

    /// <summary>
    /// One <c>oneCellAnchor</c> per media part, each two columns further along so no two pictures
    /// overlap. <c>oneCellAnchor</c> rather than <c>twoCellAnchor</c> because it states the extent
    /// outright, which is the geometry FS-03 §14 resolves and the only thing this package asks a
    /// layout stage for.
    /// </summary>
    private static string Drawing(IReadOnlyList<MediaSpec> media)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<xdr:wsDr xmlns:xdr="{SpreadsheetDrawingNamespace}" xmlns:a="{OoxmlNamespaces.DrawingMl}" xmlns:r="{OoxmlNamespaces.OfficeDocumentRelationships}">""");

        for (int index = 0; index < media.Count; index++)
        {
            // @id is unique and non-zero, numbered from 2 the way Excel numbers a first shape.
            int shapeId = index + 2;
            xml.Append("<xdr:oneCellAnchor>");
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<xdr:from><xdr:col>{index * 2}</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>0</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from>""");
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<xdr:ext cx="{AnchorExtentEmu}" cy="{AnchorExtentEmu}"/>""");
            xml.Append("<xdr:pic><xdr:nvPicPr>");
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<xdr:cNvPr id="{shapeId}" name="{media[index].PictureName}"/>""");
            xml.Append("""<xdr:cNvPicPr><a:picLocks noChangeAspect="1"/></xdr:cNvPicPr>""");
            xml.Append("</xdr:nvPicPr>");
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<xdr:blipFill><a:blip r:embed="{EmbedId(index)}"/><a:stretch><a:fillRect/></a:stretch></xdr:blipFill>""");
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<xdr:spPr><a:xfrm><a:off x="0" y="0"/><a:ext cx="{AnchorExtentEmu}" cy="{AnchorExtentEmu}"/></a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom></xdr:spPr>""");
            xml.Append("</xdr:pic><xdr:clientData/></xdr:oneCellAnchor>");
        }

        xml.Append("</xdr:wsDr>");
        return xml.ToString();
    }

    private static string DrawingRels(IReadOnlyList<MediaSpec> media)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<Relationships xmlns="{OoxmlNamespaces.PackageRelationships}">""");

        for (int index = 0; index < media.Count; index++)
        {
            // Relative to the declaring part's own directory, xl/drawings/, so one step up and
            // back down into xl/media/. That is what makes the media parts reachable *through the
            // drawing* rather than by their conventional names, which FS-01 §2 says are
            // illustrative — and a resolved name is what the graph keys the part on.
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<Relationship Id="{EmbedId(index)}" Type="{OoxmlNamespaces.OfficeDocumentRelationships}/image" Target="../media/{FileNameOf(media[index])}"/>""");
        }

        xml.Append("</Relationships>");
        return xml.ToString();
    }

    /// <summary>
    /// A 2 × 2 8-bit RGBA PNG with one fully transparent pixel: top row opaque red then transparent,
    /// bottom row opaque blue then opaque green.
    /// </summary>
    /// <returns>The image bytes.</returns>
    /// <remarks>
    /// <para>
    /// <b>The transparent pixel is the subject.</b> <see cref="AnchoredPictures"/> anchors this
    /// picture over four cells filled solid yellow, so the top-right quarter of its frame shows the
    /// fill through the picture — which is FS-07 §6 row 4's alpha (an <c>SMask</c>) arriving on a page
    /// from a workbook rather than from a hand-written IR. Its stored RGB is black, the value a
    /// premultiplied encoder would write for it, so no renderer can be right by accident.
    /// </para>
    /// <para>
    /// Two scanlines of a filter-type byte (0 = None) and two RGBA quadruples, laid out by hand; the
    /// PNG framing is <see cref="LayoutFixtures.Png(uint, uint, byte, byte[])"/>'s, colour type 6.
    /// Four different pixels, so a decoder that flipped either axis is visibly wrong.
    /// </para>
    /// </remarks>
    internal static byte[] AlphaPng()
    {
        byte[] raw =
        [
            0x00, 0xFF, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00,
            0x00, 0x00, 0x00, 0xFF, 0xFF, 0x00, 0xFF, 0x00, 0xFF,
        ];

        // Colour type 6 = truecolour with alpha, four channels.
        return LayoutFixtures.Png(width: 2, height: 2, colourType: 6, raw);
    }

    /// <summary>
    /// <see cref="GreyJpegBase64"/>'s bytes: the 8 × 8 mid-grey baseline JPEG, every sample 128.
    /// </summary>
    /// <returns>The image bytes.</returns>
    internal static byte[] GreyJpeg() => Convert.FromBase64String(GreyJpegBase64);

    /// <summary>
    /// <see cref="AnchoredPictures"/>' package: two worksheets over one styles part, each with a
    /// drawing, and the three media parts of <see cref="AnchoredPicturesMedia"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>A styles part, and still no theme.</b> The yellow cell fill the RGBA picture's transparent
    /// pixel shows is a <c>patternFill</c>, which needs <c>xl/styles.xml</c>; the theme is left out
    /// for the reason <see cref="BuildPackage"/> gives, and nothing here names a theme colour.
    /// </para>
    /// <para>
    /// <b>Every picture's <c>a:xfrm</c> agrees with its anchor</b>, in sheet EMU, as Excel's writer
    /// leaves it — FS-03 §14 reads the anchor and never this box, so agreeing costs nothing and keeps
    /// the package the shape a real one is. The turned picture's <c>@rot</c> and the cropped one's
    /// <c>a:srcRect</c> are the only attributes that differ from an ordinary picture's.
    /// </para>
    /// </remarks>
    private static byte[] AnchoredPicturesPackage()
    {
        IReadOnlyList<MediaSpec> media = AnchoredPicturesMedia;

        var entries = new List<ZipEntrySpec>
        {
            ZipEntrySpec.Text("[Content_Types].xml", AnchoredPicturesContentTypes()),
            ZipEntrySpec.Text("_rels/.rels", PackageRels()),
            ZipEntrySpec.Text("xl/workbook.xml", AnchoredPicturesWorkbook()),
            ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", AnchoredPicturesWorkbookRels()),
            ZipEntrySpec.Text("xl/styles.xml", FilledStyles()),
            ZipEntrySpec.Text(WorksheetPart, PicturesWorksheet()),
            ZipEntrySpec.Text("xl/worksheets/_rels/sheet1.xml.rels", SheetDrawingRels(1)),
            ZipEntrySpec.Text("xl/worksheets/sheet2.xml", BreakWorksheet()),
            ZipEntrySpec.Text("xl/worksheets/_rels/sheet2.xml.rels", SheetDrawingRels(2)),
            ZipEntrySpec.Text(DrawingPart, PicturesDrawing()),
            ZipEntrySpec.Text("xl/drawings/_rels/drawing1.xml.rels", MediaRels(media[0], media[1])),
            ZipEntrySpec.Text("xl/drawings/drawing2.xml", BreakDrawing()),
            ZipEntrySpec.Text("xl/drawings/_rels/drawing2.xml.rels", MediaRels(media[2])),
        };

        foreach (MediaSpec spec in media)
        {
            entries.Add(new ZipEntrySpec(spec.PartName, spec.Bytes));
        }

        return ZipBuilder.BuildStored(entries);
    }

    private static string AnchoredPicturesContentTypes() => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="{OoxmlNamespaces.ContentTypes}"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Default Extension="png" ContentType="image/png"/><Default Extension="jpeg" ContentType="image/jpeg"/><Override PartName="/xl/workbook.xml" ContentType="{MainPartContentTypes.Workbook}"/><Override PartName="/{WorksheetPart}" ContentType="{SheetPartContentTypes.Worksheet}"/><Override PartName="/xl/worksheets/sheet2.xml" ContentType="{SheetPartContentTypes.Worksheet}"/><Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/><Override PartName="/{DrawingPart}" ContentType="{DrawingContentType}"/><Override PartName="/xl/drawings/drawing2.xml" ContentType="{DrawingContentType}"/></Types>""");

    private static string AnchoredPicturesWorkbook() => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="{OoxmlNamespaces.SpreadsheetMl}" xmlns:r="{OoxmlNamespaces.OfficeDocumentRelationships}"><sheets><sheet name="{PicturesSheet}" sheetId="1" r:id="rId1"/><sheet name="{BreakSheet}" sheetId="2" r:id="rId2"/></sheets></workbook>""");

    private static string AnchoredPicturesWorkbookRels() => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="{OoxmlNamespaces.PackageRelationships}"><Relationship Id="rId1" Type="{OoxmlNamespaces.OfficeDocumentRelationships}/worksheet" Target="worksheets/sheet1.xml"/><Relationship Id="rId2" Type="{OoxmlNamespaces.OfficeDocumentRelationships}/worksheet" Target="worksheets/sheet2.xml"/><Relationship Id="rId3" Type="{OoxmlNamespaces.OfficeDocumentRelationships}/styles" Target="styles.xml"/></Relationships>""");

    /// <summary>
    /// The smallest <c>styles.xml</c> this tree knows desktop Excel opens, plus one solid yellow fill
    /// and the <c>xf</c> that applies it — cell format 1.
    /// </summary>
    private static string FilledStyles() => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="{OoxmlNamespaces.SpreadsheetMl}"><fonts count="1"><font><sz val="11"/><name val="Calibri"/><family val="2"/></font></fonts><fills count="3"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill><fill><patternFill patternType="solid"><fgColor rgb="FFFFFF00"/><bgColor indexed="64"/></patternFill></fill></fills><borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="2"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/><xf numFmtId="0" fontId="0" fillId="2" borderId="0" xfId="0" applyFill="1"/></cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>""");

    /// <summary>
    /// The grid both sheets state — <c>LAY/drawing-extent</c>'s: 56.25 pt columns and 20 pt rows
    /// that §3.2 may not grow.
    /// </summary>
    private const string StatedGrid =
        """<sheetFormatPr defaultRowHeight="20" customHeight="1"/><cols><col min="1" max="40" width="10.7109375" customWidth="1"/></cols>""";

    /// <summary>
    /// Sheet 1: a title in <c>A1</c>, and <c>B2:C3</c> filled yellow with no value — the cells the
    /// RGBA picture is anchored over.
    /// </summary>
    private static string PicturesWorksheet() => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="{OoxmlNamespaces.SpreadsheetMl}" xmlns:r="{OoxmlNamespaces.OfficeDocumentRelationships}"><dimension ref="A1:C3"/><sheetViews><sheetView workbookViewId="0"/></sheetViews>{StatedGrid}<sheetData><row r="1"><c r="A1" t="inlineStr"><is><t>Pictures</t></is></c></row><row r="2"><c r="B2" s="1"/><c r="C2" s="1"/></row><row r="3"><c r="B3" s="1"/><c r="C3" s="1"/></row></sheetData><drawing r:id="{DrawingRelationshipId}"/></worksheet>""");

    /// <summary>
    /// Sheet 2: a title in <c>A1</c> and one manual row break after row 10 — <c>brk/@id</c> 10,
    /// FS-03 §6.2's "last row of page 1".
    /// </summary>
    private static string BreakWorksheet() => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="{OoxmlNamespaces.SpreadsheetMl}" xmlns:r="{OoxmlNamespaces.OfficeDocumentRelationships}"><dimension ref="A1"/><sheetViews><sheetView workbookViewId="0"/></sheetViews>{StatedGrid}<sheetData><row r="1"><c r="A1" t="inlineStr"><is><t>Break</t></is></c></row></sheetData><rowBreaks count="1" manualBreakCount="1"><brk id="10" max="16383" man="1"/></rowBreaks><drawing r:id="{DrawingRelationshipId}"/></worksheet>""");

    private static string SheetDrawingRels(int sheet) => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="{OoxmlNamespaces.PackageRelationships}"><Relationship Id="{DrawingRelationshipId}" Type="{OoxmlNamespaces.OfficeDocumentRelationships}/drawing" Target="../drawings/drawing{sheet}.xml"/></Relationships>""");

    /// <summary>One drawing part's relationships: one <c>image</c> relationship per part, <c>rId1</c> first.</summary>
    private static string MediaRels(params MediaSpec[] parts)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<Relationships xmlns="{OoxmlNamespaces.PackageRelationships}">""");
        for (int index = 0; index < parts.Length; index++)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<Relationship Id="{EmbedId(index)}" Type="{OoxmlNamespaces.OfficeDocumentRelationships}/image" Target="../media/{FileNameOf(parts[index])}"/>""");
        }

        xml.Append("</Relationships>");
        return xml.ToString();
    }

    /// <summary>
    /// Sheet 1's drawing: seven pictures, in this document order — the RGBA PNG over <c>B2:C3</c>
    /// (<c>oneCellAnchor</c>), the JPEG across <c>E2:F3</c> (<c>twoCellAnchor</c>), the RGBA PNG again
    /// at <c>A6:B7</c> (<c>absoluteAnchor</c>), a hidden picture over <c>C6:D7</c>, an unprinted one
    /// over <c>E6:F7</c>, a 30° <c>@rot</c> JPEG over <c>A10:B11</c> and an <c>a:srcRect</c> PNG over
    /// <c>D10:E11</c>.
    /// </summary>
    private static string PicturesDrawing()
    {
        // Sheet EMU: a column is 714 375 (56.25 pt), a row 254 000 (20 pt). Every picture is two
        // columns by two rows — 1 428 750 × 508 000 — so its a:ext is one constant.
        var xml = new StringBuilder();
        xml.Append(DrawingRoot);

        xml.Append(
            """<xdr:oneCellAnchor><xdr:from><xdr:col>1</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>1</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from><xdr:ext cx="1428750" cy="508000"/>""");
        xml.Append(Picture(2, "Alpha PNG", 0, offX: 714_375, offY: 254_000));
        xml.Append("<xdr:clientData/></xdr:oneCellAnchor>");

        xml.Append(TwoCell(fromCol: 4, fromRow: 1, toCol: 6, toRow: 3));
        xml.Append(Picture(3, "Grey JPEG", 1, offX: 2_857_500, offY: 254_000));
        xml.Append("<xdr:clientData/></xdr:twoCellAnchor>");

        xml.Append("""<xdr:absoluteAnchor><xdr:pos x="0" y="1270000"/><xdr:ext cx="1428750" cy="508000"/>""");
        xml.Append(Picture(4, "Alpha PNG again", 0, offX: 0, offY: 1_270_000));
        xml.Append("<xdr:clientData/></xdr:absoluteAnchor>");

        xml.Append(TwoCell(fromCol: 2, fromRow: 5, toCol: 4, toRow: 7));
        xml.Append(Picture(5, "Hidden picture", 0, offX: 1_428_750, offY: 1_270_000, hidden: true));
        xml.Append("<xdr:clientData/></xdr:twoCellAnchor>");

        xml.Append(TwoCell(fromCol: 4, fromRow: 5, toCol: 6, toRow: 7));
        xml.Append(Picture(6, "Unprinted picture", 0, offX: 2_857_500, offY: 1_270_000));
        xml.Append("""<xdr:clientData fPrintsWithSheet="0"/></xdr:twoCellAnchor>""");

        xml.Append(TwoCell(fromCol: 0, fromRow: 9, toCol: 2, toRow: 11));
        xml.Append(Picture(7, "Turned JPEG", 1, offX: 0, offY: 2_286_000, rotation: " rot=\"1800000\""));
        xml.Append("<xdr:clientData/></xdr:twoCellAnchor>");

        xml.Append(TwoCell(fromCol: 3, fromRow: 9, toCol: 5, toRow: 11));
        xml.Append(Picture(8, "Cropped PNG", 0, offX: 2_143_125, offY: 2_286_000, crop: """<a:srcRect l="25000"/>"""));
        xml.Append("<xdr:clientData/></xdr:twoCellAnchor>");

        xml.Append("</xdr:wsDr>");
        return xml.ToString();
    }

    /// <summary>
    /// Sheet 2's drawing: one RGB PNG over <c>B9:C12</c> — rows 9 and 10 above the manual break
    /// after row 10, rows 11 and 12 below it — so each half of the picture is on its own page.
    /// </summary>
    private static string BreakDrawing()
    {
        var xml = new StringBuilder();
        xml.Append(DrawingRoot);
        xml.Append(TwoCell(fromCol: 1, fromRow: 8, toCol: 3, toRow: 12));
        xml.Append(Picture(2, "Split PNG", 0, offX: 714_375, offY: 2_032_000, extY: 1_016_000));
        xml.Append("<xdr:clientData/></xdr:twoCellAnchor>");
        xml.Append("</xdr:wsDr>");
        return xml.ToString();
    }

    private static string DrawingRoot => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><xdr:wsDr xmlns:xdr="{SpreadsheetDrawingNamespace}" xmlns:a="{OoxmlNamespaces.DrawingMl}" xmlns:r="{OoxmlNamespaces.OfficeDocumentRelationships}">""");

    /// <summary>
    /// A <c>twoCellAnchor</c>'s opening and both corners, every offset zero — so the frame stops
    /// where the <c>xdr:to</c> column and row begin (FS-03 OPEN-49's half-open reading).
    /// </summary>
    private static string TwoCell(int fromCol, int fromRow, int toCol, int toRow) => string.Create(
        CultureInfo.InvariantCulture,
        $"""<xdr:twoCellAnchor editAs="oneCell"><xdr:from><xdr:col>{fromCol}</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>{fromRow}</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from><xdr:to><xdr:col>{toCol}</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>{toRow}</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:to>""");

    /// <summary>
    /// One <c>xdr:pic</c> in the element order <c>CT_Picture</c> fixes, embedding the media part at
    /// <paramref name="embed"/> in its drawing's relationships.
    /// </summary>
    private static string Picture(
        int id,
        string name,
        int embed,
        long offX,
        long offY,
        long extY = 508_000,
        bool hidden = false,
        string rotation = "",
        string crop = "") => string.Create(
        CultureInfo.InvariantCulture,
        $"""<xdr:pic><xdr:nvPicPr><xdr:cNvPr id="{id}" name="{name}"{(hidden ? " hidden=\"1\"" : string.Empty)}/><xdr:cNvPicPr><a:picLocks noChangeAspect="1"/></xdr:cNvPicPr></xdr:nvPicPr><xdr:blipFill><a:blip r:embed="{EmbedId(embed)}"/>{crop}<a:stretch><a:fillRect/></a:stretch></xdr:blipFill><xdr:spPr><a:xfrm{rotation}><a:off x="{offX}" y="{offY}"/><a:ext cx="1428750" cy="{extY}"/></a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom></xdr:spPr></xdr:pic>""");

    /// <summary>
    /// A 2 × 2 24-bit uncompressed BMP: 14-byte <c>BITMAPFILEHEADER</c>, 40-byte
    /// <c>BITMAPINFOHEADER</c>, then bottom-up rows of BGR triples padded to a 4-byte boundary.
    /// Bottom row blue, top row red — two rows, so a decoder that ignores the bottom-up order is
    /// visibly wrong rather than merely wrong.
    /// </summary>
    internal static byte[] Bmp()
    {
        const int headerSize = 14 + 40;
        const int rowStride = 8;           // 2 px × 3 B = 6, padded to a 4-byte boundary
        const int pixelBytes = rowStride * 2;
        byte[] bmp = new byte[headerSize + pixelBytes];
        Span<byte> span = bmp;

        span[0] = (byte)'B';
        span[1] = (byte)'M';
        BinaryPrimitives.WriteUInt32LittleEndian(span[2..], (uint)bmp.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(span[10..], headerSize);

        BinaryPrimitives.WriteUInt32LittleEndian(span[14..], 40);   // biSize
        BinaryPrimitives.WriteInt32LittleEndian(span[18..], 2);     // biWidth
        BinaryPrimitives.WriteInt32LittleEndian(span[22..], 2);     // biHeight, positive = bottom-up
        BinaryPrimitives.WriteUInt16LittleEndian(span[26..], 1);    // biPlanes
        BinaryPrimitives.WriteUInt16LittleEndian(span[28..], 24);   // biBitCount
        BinaryPrimitives.WriteUInt32LittleEndian(span[30..], 0);    // biCompression = BI_RGB
        BinaryPrimitives.WriteUInt32LittleEndian(span[34..], pixelBytes);

        // Bottom row first: blue, then the top row: red. BGR, not RGB.
        for (int x = 0; x < 2; x++)
        {
            span[headerSize + (x * 3)] = 0xFF;                    // blue
            span[headerSize + rowStride + (x * 3) + 2] = 0xFF;    // red
        }

        return bmp;
    }

    /// <summary>
    /// A 2 × 2 GIF89a with a two-entry global colour table and a hand-packed LZW stream.
    /// </summary>
    /// <remarks>
    /// The pixel indices are 0, 1, 1, 0 and the code stream is <c>CLEAR(4) 0 1 1 0 EOI(5)</c>,
    /// packed least-significant-bit first at the widths a decoder reads them: three bits until its
    /// next free code reaches 8 — which happens as it adds the entry for the third code — and four
    /// bits after. That boundary is why the packing is not uniform: a stream short enough never to
    /// cross it would not exercise the width change, and one written entirely at four bits would
    /// not decode.
    /// <para>
    /// Twenty bits at widths 3, 3, 3, 3, 4, 4 — CLEAR at bits 0–2, the four indices at 3–5, 6–8,
    /// 9–11 and 12–15, EOI at 16–19 — which packs to 0x44 0x02 0x05. The widening moves the width
    /// the <em>next</em> code is read at; it must not also advance the cursor. Doing both inserts a
    /// zero bit ahead of the fifth code, and because that bit lands inside a run of zeros the four
    /// indices still come out 0, 1, 1, 0 while EOI sits one bit late — so a decoder that reads on
    /// past the pixel count finds an undefined code where the stream should end. This file shipped
    /// that way once: GDI+ and desktop Excel both stop at the pixel count and accepted it, which is
    /// why <c>ImageMediaFormatTests</c> decodes the committed bytes rather than trusting a viewer.
    /// </para>
    /// </remarks>
    private static byte[] Gif() =>
    [
        0x47, 0x49, 0x46, 0x38, 0x39, 0x61,   // "GIF89a"
        0x02, 0x00, 0x02, 0x00,               // logical screen 2 × 2
        0x80,                                 // global colour table present, two entries
        0x00, 0x00,                           // background colour index, pixel aspect ratio
        0x00, 0x00, 0x00,                     // colour 0 — black
        0xFF, 0xFF, 0xFF,                     // colour 1 — white
        0x2C,                                 // image descriptor
        0x00, 0x00, 0x00, 0x00,               // left, top
        0x02, 0x00, 0x02, 0x00,               // width, height
        0x00,                                 // no local colour table, not interlaced
        0x02,                                 // LZW minimum code size
        0x03, 0x44, 0x02, 0x05,               // one sub-block: the packed code stream
        0x00,                                 // block terminator
        0x3B,                                 // trailer
    ];

    /// <summary>
    /// A 2 × 2 8-bit greyscale uncompressed TIFF, little-endian: the 8-byte header, one IFD of
    /// eight entries in ascending tag order (TIFF 6.0 requires the sort), then the single strip.
    /// </summary>
    private static byte[] Tiff()
    {
        const int ifdOffset = 8;
        const int entryCount = 8;
        const int stripOffset = ifdOffset + 2 + (entryCount * 12) + 4;
        const int stripBytes = 4;
        const ushort shortType = 3;
        const ushort longType = 4;

        byte[] tiff = new byte[stripOffset + stripBytes];
        Span<byte> span = tiff;

        span[0] = (byte)'I';
        span[1] = (byte)'I';
        BinaryPrimitives.WriteUInt16LittleEndian(span[2..], 42);
        BinaryPrimitives.WriteUInt32LittleEndian(span[4..], ifdOffset);
        BinaryPrimitives.WriteUInt16LittleEndian(span[ifdOffset..], entryCount);

        int at = ifdOffset + 2;
        at = Entry(span, at, tag: 256, shortType, value: 2);        // ImageWidth
        at = Entry(span, at, tag: 257, shortType, value: 2);        // ImageLength
        at = Entry(span, at, tag: 258, shortType, value: 8);        // BitsPerSample
        at = Entry(span, at, tag: 259, shortType, value: 1);        // Compression = none
        at = Entry(span, at, tag: 262, shortType, value: 1);        // PhotometricInterpretation
        at = Entry(span, at, tag: 273, longType, stripOffset);      // StripOffsets
        at = Entry(span, at, tag: 277, shortType, value: 1);        // SamplesPerPixel
        at = Entry(span, at, tag: 279, longType, stripBytes);       // StripByteCounts
        BinaryPrimitives.WriteUInt32LittleEndian(span[at..], 0);    // no next IFD

        // A grey ramp, so a decoder that transposed the strip would show it.
        span[stripOffset] = 0x00;
        span[stripOffset + 1] = 0x40;
        span[stripOffset + 2] = 0x80;
        span[stripOffset + 3] = 0xFF;

        return tiff;

        static int Entry(Span<byte> target, int at, ushort tag, ushort type, uint value)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(target[at..], tag);
            BinaryPrimitives.WriteUInt16LittleEndian(target[(at + 2)..], type);
            BinaryPrimitives.WriteUInt32LittleEndian(target[(at + 4)..], 1);

            // A SHORT lives in the low half of the 4-byte value field, a LONG fills it. Both are
            // written in place rather than at an offset, which is what keeps the file this small.
            if (type == shortType)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(target[(at + 8)..], (ushort)value);
            }
            else
            {
                BinaryPrimitives.WriteUInt32LittleEndian(target[(at + 8)..], value);
            }

            return at + 12;
        }
    }

    /// <summary>
    /// A 1 × 1 greyscale baseline JPEG, hand-packed: <c>SOI</c>, one quantisation table, an
    /// <c>SOF0</c>, two Huffman tables, an <c>SOS</c>, one byte of entropy-coded data and
    /// <c>EOI</c>.
    /// </summary>
    /// <returns>The image bytes.</returns>
    /// <remarks>
    /// <para><b>A real JPEG, and a decodable one — which an Excel load cannot tell you.</b> Until
    /// RE-1880 this method dropped the component identifier from <c>SOF0</c>, and desktop Excel
    /// still opened the package and still called the anchor <c>msoPicture</c>: neither observation
    /// decodes a pixel. What holds the payload now is a decoder:
    /// <c>Rendlio.Engine.Tests.AnchoredPicturesConversionTests</c> reads the committed part with
    /// <c>Rendlio.Ir.JpegDecoder</c> and with Skia's decoder — one grey sample, 128 — and converts
    /// the package through both back-ends.</para>
    /// <para><b>Both Huffman tables hold one code each</b>, which is what makes the file this
    /// small. The DC table (class 0) and the AC table (class 1) each declare one code of length
    /// two — counts <c>00 01 00…</c> — over the single symbol <c>0x00</c>: for DC that is
    /// "difference category 0", so the coefficient is the predictor and no extra bits follow, and
    /// for AC it is <c>EOB</c>. One MCU therefore codes as four bits, <c>00</c> then <c>00</c>,
    /// padded to a byte with the 1-bits JPEG requires: <c>0x0F</c>. A table with the 162 standard
    /// AC symbols would say nothing this one does not.</para>
    /// <para><b>No JFIF <c>APP0</c> segment.</b> ITU T.81 does not require one, a single-component
    /// baseline image carries no colour transform to declare, and the fixture's axis is the
    /// declared format rather than the density metadata. The content type and the extension are
    /// what FS-01 §2.1 classifies on, and both say <c>jpeg</c>.</para>
    /// </remarks>
    internal static byte[] Jpeg()
    {
        var jpeg = new List<byte> { 0xFF, 0xD8 };

        // DQT: one 8-bit table, id 0, every coefficient 1 — the flattest table there is, and the
        // one that makes the single decoded sample depend on nothing but the DC code below.
        jpeg.AddRange([0xFF, 0xDB, 0x00, 0x43, 0x00]);
        for (int at = 0; at < 64; at++)
        {
            jpeg.Add(0x01);
        }

        // SOF0: 8-bit precision, 1 × 1, one component (id 1, 1 × 1 sampling, quantisation table 0).
        // Eleven bytes after the marker, as the length field says: P, Y, X, Nf, then Ci Hi/Vi Tqi.
        // Until RE-1880 the Ci byte was missing, so a reader took the next marker's FF for Tqi and
        // no conforming decoder read the file — Rendlio.Engine.Tests keeps those 140 bytes as a
        // negative asset.
        jpeg.AddRange([0xFF, 0xC0, 0x00, 0x0B, 0x08, 0x00, 0x01, 0x00, 0x01, 0x01]);
        jpeg.AddRange([0x01, 0x11, 0x00]);

        // DHT ×2 — class/id 0x00 (DC 0) and 0x10 (AC 0), one code of length two apiece.
        foreach (byte classAndId in (byte[])[0x00, 0x10])
        {
            jpeg.AddRange([0xFF, 0xC4, 0x00, 0x14, classAndId, 0x00, 0x01]);
            for (int length = 3; length <= 16; length++)
            {
                jpeg.Add(0x00);
            }

            jpeg.Add(0x00);
        }

        // SOS: one component (id 1, DC table 0, AC table 0), spectral selection 0–63, no
        // successive approximation — the three bytes baseline sequential fixes.
        jpeg.AddRange([0xFF, 0xDA, 0x00, 0x08, 0x01, 0x01, 0x00, 0x00, 0x3F, 0x00]);
        jpeg.Add(0x0F);
        jpeg.AddRange([0xFF, 0xD9]);

        return [.. jpeg];
    }

    /// <summary>
    /// The smallest complete EMF: an 88-byte <c>EMR_HEADER</c> (a bare <c>ENHMETAHEADER</c>, no
    /// extensions) followed by a 20-byte <c>EMR_EOF</c>. It draws nothing, which is the point —
    /// FS-01 §2.1 never renders a metafile, so what the fixture needs is a part a sniffer
    /// identifies as EMF, not a picture.
    /// </summary>
    private static byte[] Emf()
    {
        const int headerBytes = 88;
        const int eofBytes = 20;
        byte[] emf = new byte[headerBytes + eofBytes];
        Span<byte> span = emf;

        BinaryPrimitives.WriteUInt32LittleEndian(span[0..], 1);              // iType = EMR_HEADER
        BinaryPrimitives.WriteUInt32LittleEndian(span[4..], headerBytes);    // nSize
        Rect(span[8..], 0, 0, 1, 1);                                         // rclBounds, device units
        Rect(span[24..], 0, 0, 1000, 1000);                                  // rclFrame, .01 mm
        BinaryPrimitives.WriteUInt32LittleEndian(span[40..], 0x464D_4520);   // dSignature " EMF"
        BinaryPrimitives.WriteUInt32LittleEndian(span[44..], 0x0001_0000);   // nVersion
        BinaryPrimitives.WriteUInt32LittleEndian(span[48..], (uint)emf.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(span[52..], 2);             // nRecords

        // nHandles is 1 and not 0 even though this metafile creates no object: index 0 of the
        // handle table is reserved, so MS-EMF §2.3.4.2 requires the count to be greater than
        // zero. Measured rather than assumed — GDI+ refuses a 0 and loads a 1, with every other
        // byte of the file identical.
        BinaryPrimitives.WriteUInt16LittleEndian(span[56..], 1);             // nHandles
        BinaryPrimitives.WriteUInt16LittleEndian(span[58..], 0);             // sReserved
        BinaryPrimitives.WriteUInt32LittleEndian(span[60..], 0);             // nDescription
        BinaryPrimitives.WriteUInt32LittleEndian(span[64..], 0);             // offDescription
        BinaryPrimitives.WriteUInt32LittleEndian(span[68..], 0);             // nPalEntries
        BinaryPrimitives.WriteInt32LittleEndian(span[72..], 1920);           // szlDevice.cx
        BinaryPrimitives.WriteInt32LittleEndian(span[76..], 1080);           // szlDevice.cy
        BinaryPrimitives.WriteInt32LittleEndian(span[80..], 508);            // szlMillimeters.cx
        BinaryPrimitives.WriteInt32LittleEndian(span[84..], 285);            // szlMillimeters.cy

        BinaryPrimitives.WriteUInt32LittleEndian(span[88..], 14);            // iType = EMR_EOF
        BinaryPrimitives.WriteUInt32LittleEndian(span[92..], eofBytes);      // nSize
        BinaryPrimitives.WriteUInt32LittleEndian(span[96..], 0);             // nPalEntries
        BinaryPrimitives.WriteUInt32LittleEndian(span[100..], 16);           // offPalEntries
        BinaryPrimitives.WriteUInt32LittleEndian(span[104..], eofBytes);     // nSizeLast

        return emf;

        static void Rect(Span<byte> target, int left, int top, int right, int bottom)
        {
            BinaryPrimitives.WriteInt32LittleEndian(target, left);
            BinaryPrimitives.WriteInt32LittleEndian(target[4..], top);
            BinaryPrimitives.WriteInt32LittleEndian(target[8..], right);
            BinaryPrimitives.WriteInt32LittleEndian(target[12..], bottom);
        }
    }

    /// <summary>
    /// The smallest complete placeable WMF: the 22-byte Aldus header (key <c>0x9AC6CDD7</c>, a
    /// bounding box and the checksum), the 18-byte <c>METAHEADER</c>, and one 6-byte
    /// <c>META_EOF</c> record. Placeable rather than bare, because the bounding box is the only
    /// place a WMF states its own aspect and a consumer has nothing else to scale by.
    /// </summary>
    private static byte[] Wmf()
    {
        const int placeableBytes = 22;
        const int metaHeaderBytes = 18;
        const int eofBytes = 6;
        const int metaWords = (metaHeaderBytes + eofBytes) / 2;
        byte[] wmf = new byte[placeableBytes + metaHeaderBytes + eofBytes];
        Span<byte> span = wmf;

        BinaryPrimitives.WriteUInt32LittleEndian(span[0..], 0x9AC6_CDD7);   // key
        BinaryPrimitives.WriteUInt16LittleEndian(span[4..], 0);             // hmf, always zero
        BinaryPrimitives.WriteInt16LittleEndian(span[6..], 0);              // bounding box left
        BinaryPrimitives.WriteInt16LittleEndian(span[8..], 0);              // top
        BinaryPrimitives.WriteInt16LittleEndian(span[10..], 1000);          // right
        BinaryPrimitives.WriteInt16LittleEndian(span[12..], 1000);          // bottom
        BinaryPrimitives.WriteUInt16LittleEndian(span[14..], 1440);         // units per inch
        BinaryPrimitives.WriteUInt32LittleEndian(span[16..], 0);            // reserved

        // The checksum is the XOR of the ten 16-bit words before it. Computed rather than written
        // as a literal: a hand-copied checksum is a number nobody can check by reading.
        ushort checksum = 0;
        for (int word = 0; word < 10; word++)
        {
            checksum ^= BinaryPrimitives.ReadUInt16LittleEndian(span[(word * 2)..]);
        }

        BinaryPrimitives.WriteUInt16LittleEndian(span[20..], checksum);

        BinaryPrimitives.WriteUInt16LittleEndian(span[22..], 1);            // mtType = memory
        BinaryPrimitives.WriteUInt16LittleEndian(span[24..], 9);            // mtHeaderSize, in words
        BinaryPrimitives.WriteUInt16LittleEndian(span[26..], 0x0300);       // mtVersion = Windows 3.0
        BinaryPrimitives.WriteUInt32LittleEndian(span[28..], metaWords);    // mtSize, in words
        BinaryPrimitives.WriteUInt16LittleEndian(span[32..], 0);            // mtNoObjects
        BinaryPrimitives.WriteUInt32LittleEndian(span[34..], eofBytes / 2); // mtMaxRecord, in words
        BinaryPrimitives.WriteUInt16LittleEndian(span[38..], 0);            // mtNoParameters

        BinaryPrimitives.WriteUInt32LittleEndian(span[40..], eofBytes / 2); // rdSize, in words
        BinaryPrimitives.WriteUInt16LittleEndian(span[44..], 0);            // rdFunction = META_EOF

        return wmf;
    }
}
