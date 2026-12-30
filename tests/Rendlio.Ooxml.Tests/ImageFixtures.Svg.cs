using System.Globalization;
using System.Text;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// One anchored SVG picture of an SVG fixture: its name, and which of the fixture's media parts its
/// two relationships name.
/// </summary>
/// <param name="Name">The picture's <c>xdr:cNvPr/@name</c>.</param>
/// <param name="Fallback">
/// The index, in the fixture's media list, of the PNG its <c>a:blip/@r:embed</c> names — or
/// <see langword="null"/> for a blip that names none, which is FS-01 §2.1.1's picture with "no PNG
/// fallback blip".
/// </param>
/// <param name="Svg">The index of the SVG part its <c>asvg:svgBlip/@r:embed</c> names.</param>
internal sealed record SvgPictureSpec(string Name, int? Fallback, int Svg);

/// <summary>
/// FS-01 §2.1.1's two fixtures (RE-1254): an SVG picture in the shape desktop Excel writes one —
/// the PNG fallback as the ordinary <c>a:blip/@r:embed</c>, and the SVG as
/// <c>asvg:svgBlip/@r:embed</c> in the blip's extension list.
/// </summary>
/// <remarks>
/// <para>
/// <b>The markup is Excel's; the artwork is ours.</b> The blip, its two extensions in the order Excel
/// writes them (<c>a14:useLocalDpi</c>, then <c>asvg:svgBlip</c>), the <c>Default</c> content type for
/// the <c>svg</c> extension and the drawing's relationships are the shape a desktop Excel save of a
/// real template carries, read off one on the confidential store. Every SVG part here was written
/// for this fixture — simple geometric icons, each named in its fixture's README — and none is an
/// extract from Microsoft's icon set or anybody else's: the same clean-room line ADR-020 draws for
/// the translator.
/// </para>
/// <para>
/// <b>Each SVG reproduces one construct of FS-01 §2.1.1's census</b> rather than an icon's worth of
/// them, so a reader can tell from a failing frame which construct it was: the
/// <c>MsftOfcThm_*</c> theme hooks a <c>&lt;style&gt;</c> block declares; a <c>g</c> carrying a
/// <c>transform</c>; <c>rect</c> with <c>rx</c>, <c>circle</c> and <c>ellipse</c>; a dash array with a
/// <c>stroke-dashoffset</c>; and <c>fill-opacity</c> with <c>fill-rule="evenodd"</c>. The roots carry
/// <c>overflow="hidden"</c> and the inert stroke attributes Office writes on a picture that strokes
/// nothing, because those are what a real part looks like to the translator.
/// </para>
/// <para>
/// <b>A theme part, unlike the other IMG packages.</b> §2.1.1's theme-hook rule resolves a hook
/// against the workbook's colour scheme and ignores the colour the file declares, and with no theme
/// there is no scheme to resolve against — the graded fall-through §2.1.1 gives that case would
/// make the icon <c>approximated</c>. So the package carries <c>CHT/</c>'s render theme
/// (<see cref="ChartFixtures.RenderTheme"/>), whose schema-complete shape desktop Excel opens, and a
/// minimal style part beside it.
/// </para>
/// </remarks>
internal static partial class ImageFixtures
{
    /// <summary>
    /// FS-01 §2.1.1's vector path: five SVG pictures, every one of them carried exactly — so the
    /// golden holds path operators in all five frames and an empty <c>images[]</c>, the pin that the
    /// vector path won over the PNG fallback each picture also carries.
    /// </summary>
    internal const string SvgIcons = "IMG/svg-icons";

    /// <summary>
    /// FS-01 §2.1.1's not-carried path: a picture whose SVG uses a gradient (the PNG fallback drawn),
    /// one whose SVG holds text and whose blip names no PNG (nothing drawn, exit 2), and one whose
    /// <c>asvg:svgBlip</c> names a part the package does not hold (the PNG fallback drawn).
    /// </summary>
    internal const string SvgFallback = "IMG/svg-fallback";

    /// <summary>The one sheet of <see cref="SvgIcons"/>.</summary>
    internal const string SvgIconsSheet = "Icons";

    /// <summary>The one sheet of <see cref="SvgFallback"/>.</summary>
    internal const string SvgFallbackSheet = "Fallbacks";

    /// <summary>The <c>a:ext/@uri</c> Excel files an SVG picture's <c>asvg:svgBlip</c> under (FS-01 §2.1.1).</summary>
    internal const string SvgBlipExtensionUri = "{96DAC541-7B7A-43D3-8B79-37D633B846F1}";

    /// <summary>The content type the <c>svg</c> extension's <c>Default</c> declares.</summary>
    internal const string SvgContentType = "image/svg+xml";

    /// <summary>
    /// The colour <see cref="SvgIcons"/>' PNG fallback is, and the colour every theme hook in it
    /// declares: magenta, which no icon is drawn in — so a page showing it anywhere in an icon's
    /// frame has drawn a fallback, or painted a hook the colour its file declares.
    /// </summary>
    internal const uint DeclaredSentinelRgb = 0xFF00FF;

    /// <summary>The colour <see cref="SvgFallback"/>'s gradient picture's PNG fallback is: teal.</summary>
    internal const uint GradientFallbackRgb = 0x008080;

    /// <summary>The colour <see cref="SvgFallback"/>'s dangling picture's PNG fallback is: orange.</summary>
    internal const uint DanglingFallbackRgb = 0xFF8000;

    private const string Office2010DrawingNamespace = "http://schemas.microsoft.com/office/drawing/2010/main";

    private const string LocalDpiExtensionUri = "{28A0092B-C50C-407E-A947-70E740481C1C}";

    private const string StylesContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml";

    private const string ThemeContentType = "application/vnd.openxmlformats-officedocument.theme+xml";

    /// <summary>
    /// One column of the SVG packages in sheet EMU: the default 8.43-character column under the
    /// Calibri 11 Normal font, 64 px, 48 pt. Every picture's own <c>a:xfrm/a:off</c> is stated against
    /// it, as Excel's writer leaves the box — FS-03 §14 reads the anchor and never the box, so agreeing
    /// costs nothing and keeps the package the shape a real one is.
    /// </summary>
    private const long DefaultColumnEmu = 609_600;

    /// <summary>
    /// <see cref="SvgIcons"/>' media parts, in the order the package lists them: the one PNG fallback
    /// all five pictures share — two pictures whose rasterisations coincide share one part, which is
    /// what Office writes — then the five SVG parts.
    /// </summary>
    internal static IReadOnlyList<MediaSpec> SvgIconsMedia =>
    [
        new("xl/media/image1.png", "png", "image/png", "Theme Leaf", SolidPng(DeclaredSentinelRgb)),
        new("xl/media/image2.svg", "svg", SvgContentType, "Theme Leaf", Utf8(ThemeLeafSvg)),
        new("xl/media/image3.svg", "svg", SvgContentType, "Group Steps", Utf8(GroupStepsSvg)),
        new("xl/media/image4.svg", "svg", SvgContentType, "Badge Shapes", Utf8(BadgeShapesSvg)),
        new("xl/media/image5.svg", "svg", SvgContentType, "Dashed Frame", Utf8(DashedFrameSvg)),
        new("xl/media/image6.svg", "svg", SvgContentType, "Even-Odd Ring", Utf8(EvenOddRingSvg)),
    ];

    /// <summary><see cref="SvgIcons"/>' pictures, in drawing order: each its own SVG over the shared PNG.</summary>
    internal static IReadOnlyList<SvgPictureSpec> SvgIconsPictures =>
    [
        new("Theme Leaf", Fallback: 0, Svg: 1),
        new("Group Steps", Fallback: 0, Svg: 2),
        new("Badge Shapes", Fallback: 0, Svg: 3),
        new("Dashed Frame", Fallback: 0, Svg: 4),
        new("Even-Odd Ring", Fallback: 0, Svg: 5),
    ];

    /// <summary>
    /// <see cref="SvgFallback"/>'s media parts: the gradient picture's teal PNG and its SVG, the text
    /// picture's SVG, the dangling picture's orange PNG, and the SVG part that picture's
    /// <c>asvg:svgBlip</c> names and the package does not carry.
    /// </summary>
    internal static IReadOnlyList<MediaSpec> SvgFallbackMedia =>
    [
        new("xl/media/image1.png", "png", "image/png", "Gradient Sunrise", SolidPng(GradientFallbackRgb)),
        new("xl/media/image2.svg", "svg", SvgContentType, "Gradient Sunrise", Utf8(GradientSunriseSvg)),
        new("xl/media/image3.svg", "svg", SvgContentType, "Text Label", Utf8(TextLabelSvg)),
        new("xl/media/image4.png", "png", "image/png", "Dangling Icon", SolidPng(DanglingFallbackRgb)),
        new("xl/media/image5.svg", "svg", SvgContentType, "Dangling Icon", Utf8(GroupStepsSvg))
        {
            Committed = false,
        },
    ];

    /// <summary><see cref="SvgFallback"/>'s pictures, in drawing order.</summary>
    internal static IReadOnlyList<SvgPictureSpec> SvgFallbackPictures =>
    [
        new("Gradient Sunrise", Fallback: 0, Svg: 1),
        new("Text Label", Fallback: null, Svg: 2),
        new("Dangling Icon", Fallback: 3, Svg: 4),
    ];

    /// <summary>
    /// Two <c>MsftOfcThm_*</c> hooks a <c>&lt;style&gt;</c> block declares, each declaring magenta:
    /// the leaf resolves to the theme's <c>accent1</c> and its vein to <c>accent2</c> under
    /// <c>lumMod 60</c> / <c>lumOff 40</c>, and neither is painted the colour the file declares.
    /// </summary>
    internal static string ThemeLeafSvg =>
        """<svg viewBox="0 0 96 96" xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" id="Icons_ThemeLeaf" overflow="hidden"><style>"""
        + "\n.MsftOfcThm_Accent1_Fill_v2 {\n fill:#FF00FF; \n}\n.MsftOfcThm_Accent2_lumMod_60_lumOff_40_Fill {\n fill:#FF00FF; \n}\n"
        + """</style><g id="Icons">"""
        + """<path d="M48 8C68 20 82 38 82 58 82 76 67 88 48 88 29 88 14 76 14 58 14 38 28 20 48 8Z" class="MsftOfcThm_Accent1_Fill_v2" stroke="none" stroke-width="1" stroke-linecap="butt" stroke-linejoin="miter" stroke-miterlimit="4" stroke-dasharray="" stroke-dashoffset="1" fill="#FF00FF" fill-opacity="1"/>"""
        + """<path d="M46 26L50 26 50 84 46 84Z" class="MsftOfcThm_Accent2_lumMod_60_lumOff_40_Fill" stroke="none" stroke-width="1" stroke-linecap="butt" stroke-linejoin="miter" stroke-miterlimit="4" stroke-dasharray="" stroke-dashoffset="1" fill="#FF00FF" fill-opacity="1"/>"""
        + "</g></svg>";

    /// <summary>A staircase inside two nested <c>g</c>s, one <c>translate</c> and one <c>matrix</c>.</summary>
    internal static string GroupStepsSvg =>
        """<svg viewBox="0 0 96 96" xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" id="Icons_GroupSteps" overflow="hidden"><g id="Icons">"""
        + """<g transform="translate(8 8)"><g transform="matrix(0.8 0 0 0.8 0 0)">"""
        + """<path d="M0 90L0 70 25 70 25 45 50 45 50 20 75 20 75 0 100 0 100 90Z" fill="#2E7D32"/>"""
        + "</g></g>"
        + """<path d="M8 84L88 84 88 92 8 92Z" fill="#1B5E20"/>"""
        + "</g></svg>";

    /// <summary>A rounded <c>rect</c> (<c>rx</c>), a <c>circle</c> and an <c>ellipse</c>.</summary>
    internal static string BadgeShapesSvg =>
        """<svg viewBox="0 0 96 96" xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" id="Icons_BadgeShapes" overflow="hidden">"""
        + """<rect x="8" y="8" width="80" height="80" rx="12" fill="#FFC107"/>"""
        + """<circle cx="48" cy="38" r="16" fill="#6D4C41"/>"""
        + """<ellipse cx="48" cy="72" rx="26" ry="10" fill="#6D4C41"/>"""
        + "</svg>";

    /// <summary>
    /// A stroked square whose <c>stroke-dashoffset</c> lands on the dash array's second entry
    /// boundary — an even-indexed one, so the array rotates and the dash stays exact — with the one
    /// miter limit the emitter writes.
    /// </summary>
    internal static string DashedFrameSvg =>
        """<svg viewBox="0 0 96 96" xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" id="Icons_DashedFrame" overflow="hidden">"""
        + """<rect x="14" y="14" width="68" height="68" fill="none" stroke="#C62828" stroke-width="6" stroke-linecap="butt" stroke-linejoin="miter" stroke-miterlimit="10" stroke-dasharray="12 4 4 4" stroke-dashoffset="16"/>"""
        + "</svg>";

    /// <summary>A ring: one path, two concentric subpaths, <c>fill-rule="evenodd"</c> at half opacity.</summary>
    internal static string EvenOddRingSvg =>
        """<svg viewBox="0 0 96 96" xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" id="Icons_EvenOddRing" overflow="hidden">"""
        + """<path d="M48 8C70.09 8 88 25.91 88 48 88 70.09 70.09 88 48 88 25.91 88 8 70.09 8 48 8 25.91 25.91 8 48 8ZM48 28C36.95 28 28 36.95 28 48 28 59.05 36.95 68 48 68 59.05 68 68 59.05 68 48 68 36.95 59.05 28 48 28Z" fill="#1565C0" fill-opacity="0.5" fill-rule="evenodd"/>"""
        + "</svg>";

    /// <summary>A disc painted with a <c>linearGradient</c> — §2.1.1's first not-carried row.</summary>
    internal static string GradientSunriseSvg =>
        """<svg viewBox="0 0 96 96" xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" id="Icons_GradientSunrise" overflow="hidden">"""
        + """<defs><linearGradient id="sunrise" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#FFB300"/><stop offset="1" stop-color="#E65100"/></linearGradient></defs>"""
        + """<circle cx="48" cy="48" r="40" fill="url(#sunrise)"/>"""
        + "</svg>";

    /// <summary>A label: a filled bar and a <c>text</c> element — §2.1.1's text row.</summary>
    internal static string TextLabelSvg =>
        """<svg viewBox="0 0 96 96" xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" id="Icons_TextLabel" overflow="hidden">"""
        + """<rect x="8" y="30" width="80" height="36" fill="#455A64"/>"""
        + """<text x="48" y="56" fill="#FFFFFF">SVG</text>"""
        + "</svg>";

    /// <summary>
    /// A 1 × 1 8-bit truecolour PNG of one colour — every fallback blip of the SVG fixtures. One
    /// pixel is enough: the fallback is a colour a page either shows in a frame or does not.
    /// </summary>
    /// <param name="rgb">The pixel, <c>0xRRGGBB</c>.</param>
    /// <returns>The image bytes.</returns>
    internal static byte[] SolidPng(uint rgb)
    {
        // One scanline: filter type 0 (None), then the pixel's three samples.
        byte[] raw = [0x00, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb];
        return LayoutFixtures.Png(width: 1, height: 1, colourType: 2, raw);
    }

    private static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);

    /// <summary>
    /// One workbook, one worksheet, a theme, a style part, one drawing, and one SVG picture per
    /// <paramref name="pictures"/> entry, each in its own <c>oneCellAnchor</c> one inch square, two
    /// columns along from the last.
    /// </summary>
    private static byte[] SvgPackage(
        string sheetName,
        IReadOnlyList<MediaSpec> media,
        IReadOnlyList<SvgPictureSpec> pictures)
    {
        var entries = new List<ZipEntrySpec>
        {
            ZipEntrySpec.Text("[Content_Types].xml", SvgContentTypes()),
            ZipEntrySpec.Text("_rels/.rels", PackageRels()),
            ZipEntrySpec.Text("xl/workbook.xml", Workbook(sheetName)),
            ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", SvgWorkbookRels()),
            ZipEntrySpec.Text("xl/styles.xml", SvgStyles()),
            ZipEntrySpec.Text("xl/theme/theme1.xml", ChartFixtures.RenderTheme()),
            ZipEntrySpec.Text(WorksheetPart, Worksheet()),
            ZipEntrySpec.Text("xl/worksheets/_rels/sheet1.xml.rels", WorksheetRels()),
            ZipEntrySpec.Text(DrawingPart, SvgDrawing(pictures)),
            ZipEntrySpec.Text("xl/drawings/_rels/drawing1.xml.rels", DrawingRels(media)),
        };

        foreach (MediaSpec spec in media)
        {
            // A spec that is not Committed keeps its relationship and loses its entry: the package
            // names an SVG part it does not carry, which is the dangling svgBlip FS-01 OPEN-43 (f)
            // records and nothing else in this tree produces.
            if (spec.Committed)
            {
                entries.Add(new ZipEntrySpec(spec.PartName, spec.Bytes));
            }
        }

        return ZipBuilder.BuildStored(entries);
    }

    private static string SvgContentTypes() => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="{OoxmlNamespaces.ContentTypes}"><Default Extension="png" ContentType="image/png"/><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="svg" ContentType="{SvgContentType}"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="{MainPartContentTypes.Workbook}"/><Override PartName="/{WorksheetPart}" ContentType="{SheetPartContentTypes.Worksheet}"/><Override PartName="/xl/theme/theme1.xml" ContentType="{ThemeContentType}"/><Override PartName="/xl/styles.xml" ContentType="{StylesContentType}"/><Override PartName="/{DrawingPart}" ContentType="{DrawingContentType}"/></Types>""");

    private static string SvgWorkbookRels() => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="{OoxmlNamespaces.PackageRelationships}"><Relationship Id="rId1" Type="{OoxmlNamespaces.OfficeDocumentRelationships}/worksheet" Target="worksheets/sheet1.xml"/><Relationship Id="rId2" Type="{OoxmlNamespaces.OfficeDocumentRelationships}/theme" Target="theme/theme1.xml"/><Relationship Id="rId3" Type="{OoxmlNamespaces.OfficeDocumentRelationships}/styles" Target="styles.xml"/></Relationships>""");

    /// <summary>
    /// The style table, deliberately minimal — <c>CHT/</c>'s render shape: Calibri 11 so the Normal
    /// face, and with it the default column width the pictures' boxes are stated against, is the one
    /// every other fixture resolves.
    /// </summary>
    private static string SvgStyles() => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="{OoxmlNamespaces.SpreadsheetMl}"><fonts count="1"><font><sz val="11"/><name val="Calibri"/><family val="2"/><scheme val="minor"/></font></fonts><fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills><borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/></cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles><dxfs count="0"/><tableStyles count="0"/></styleSheet>""");

    /// <summary>
    /// One <c>oneCellAnchor</c> per picture, each two columns along from the last, its blip in the
    /// shape Excel writes: <c>@r:embed</c> naming the PNG fallback (or nothing), then an extension list
    /// holding <c>a14:useLocalDpi</c> and the <c>asvg:svgBlip</c> naming the SVG part.
    /// </summary>
    private static string SvgDrawing(IReadOnlyList<SvgPictureSpec> pictures)
    {
        var xml = new StringBuilder();
        xml.Append(DrawingRoot);

        for (int index = 0; index < pictures.Count; index++)
        {
            SvgPictureSpec picture = pictures[index];
            int column = index * 2;
            string embed = picture.Fallback is { } fallback
                ? string.Create(CultureInfo.InvariantCulture, $" r:embed=\"{EmbedId(fallback)}\"")
                : string.Empty;

            xml.Append("<xdr:oneCellAnchor>");
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<xdr:from><xdr:col>{column}</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>0</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from><xdr:ext cx="{AnchorExtentEmu}" cy="{AnchorExtentEmu}"/>""");
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<xdr:pic><xdr:nvPicPr><xdr:cNvPr id="{index + 2}" name="{picture.Name}"/><xdr:cNvPicPr><a:picLocks noChangeAspect="1"/></xdr:cNvPicPr></xdr:nvPicPr>""");
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<xdr:blipFill><a:blip{embed}><a:extLst><a:ext uri="{LocalDpiExtensionUri}"><a14:useLocalDpi xmlns:a14="{Office2010DrawingNamespace}" val="0"/></a:ext><a:ext uri="{SvgBlipExtensionUri}"><asvg:svgBlip xmlns:asvg="{OoxmlNamespaces.DrawingMlSvg}" r:embed="{EmbedId(picture.Svg)}"/></a:ext></a:extLst></a:blip><a:stretch><a:fillRect/></a:stretch></xdr:blipFill>""");
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<xdr:spPr><a:xfrm><a:off x="{column * DefaultColumnEmu}" y="0"/><a:ext cx="{AnchorExtentEmu}" cy="{AnchorExtentEmu}"/></a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom></xdr:spPr></xdr:pic><xdr:clientData/></xdr:oneCellAnchor>""");
        }

        xml.Append("</xdr:wsDr>");
        return xml.ToString();
    }
}
