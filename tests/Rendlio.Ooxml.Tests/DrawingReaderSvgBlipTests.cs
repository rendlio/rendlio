using System.Text;
using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <see cref="DrawingReader"/> over FS-01 §2.1.1's file shape (RE-1254): an anchored picture's
/// <c>asvg:svgBlip</c>, read off its own <c>a:blip</c>'s extension list onto
/// <see cref="DrawingFrame.SvgSource"/> and <see cref="DrawingFrame.SvgPartName"/>.
/// </summary>
/// <remarks>
/// Every blip here is spelled the way a desktop Excel save of a real template spells one — the PNG
/// fallback as <c>@r:embed</c>, then an <c>a:extLst</c> holding <c>a14:useLocalDpi</c> and the
/// <c>asvg:svgBlip</c> — unless the case is precisely a departure from that shape.
/// </remarks>
public sealed class DrawingReaderSvgBlipTests
{
    private const string Xdr = "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string A14 = "http://schemas.microsoft.com/office/drawing/2010/main";
    private const string Asvg = "http://schemas.microsoft.com/office/drawing/2016/SVG/main";
    private const string SvgUri = "{96DAC541-7B7A-43D3-8B79-37D633B846F1}";
    private const string LocalDpiUri = "{28A0092B-C50C-407E-A947-70E740481C1C}";
    private const string PngPart = "xl/media/image1.png";
    private const string SvgPart = "xl/media/image2.svg";
    private const string DrawingPartName = "xl/drawings/drawing1.xml";
    private const string SheetName = "Sheet1";

    /// <summary>
    /// The shape Excel writes: the PNG fallback resolves through <c>@r:embed</c>, the SVG through the
    /// <c>asvg:svgBlip</c> beside it, and the extension list is no construct of FS-03 §14.1's.
    /// </summary>
    [Fact]
    public void An_svg_blip_resolves_beside_the_fallback_blip()
    {
        DrawingFrame frame = Picture(ExcelBlip("rId1", SvgBlip("rId3")));

        frame.Source.ShouldBe(PictureSource.Embedded);
        frame.ImagePartName.ShouldBe(PngPart);
        frame.SvgSource.ShouldBe(PictureSource.Embedded);
        frame.SvgPartName.ShouldBe(SvgPart);

        // a14:useLocalDpi and asvg:svgBlip are extensions of the blip that paint nothing beyond it:
        // the picture carries no construct for the documented fallback to report.
        frame.Constructs.ShouldBeNull();
    }

    /// <summary>
    /// The SVG relationship reads the way the blip's own does, and a dangling or linked SVG leaves
    /// the PNG fallback exactly where it was.
    /// </summary>
    /// <param name="svgBlip">The <c>asvg:svgBlip</c> element, or nothing.</param>
    /// <param name="part">The SVG part it should resolve to.</param>
    /// <param name="source">How it should reach it.</param>
    [Theory]
    [InlineData("""<asvg:svgBlip r:embed="rId3"/>""", SvgPart, PictureSource.Embedded)]
    [InlineData("""<asvg:svgBlip r:embed="rIdMissing"/>""", null, PictureSource.Dangling)]
    [InlineData("""<asvg:svgBlip r:link="rIdExternal"/>""", null, PictureSource.Linked)]
    [InlineData("""<asvg:svgBlip r:embed="rId3" r:link="rIdExternal"/>""", SvgPart, PictureSource.Embedded)]
    [InlineData("""<asvg:svgBlip/>""", null, PictureSource.None)]
    public void The_svg_relationship_reads_the_way_the_blips_own_does(string svgBlip, string? part, PictureSource source)
    {
        DrawingFrame frame = Picture(ExcelBlip("rId1", $"""<a:ext uri="{SvgUri}">{svgBlip}</a:ext>"""));

        frame.SvgPartName.ShouldBe(part);
        frame.SvgSource.ShouldBe(source);

        // Whatever became of the SVG, the blip beside it is read unchanged.
        frame.Source.ShouldBe(PictureSource.Embedded);
        frame.ImagePartName.ShouldBe(PngPart);
    }

    /// <summary>A picture whose blip carries no <c>asvg:svgBlip</c> is not an SVG picture.</summary>
    [Fact]
    public void A_picture_with_no_svg_blip_is_not_an_svg_picture()
    {
        DrawingFrame plain = Picture("""<a:blip r:embed="rId1"/>""");
        plain.SvgSource.ShouldBe(PictureSource.None);
        plain.SvgPartName.ShouldBeNull();

        DrawingFrame localDpiOnly = Picture(ExcelBlip("rId1", string.Empty));
        localDpiOnly.SvgSource.ShouldBe(PictureSource.None);
        localDpiOnly.SvgPartName.ShouldBeNull();
    }

    /// <summary>
    /// The blip may name no PNG at all — FS-01 §2.1.1's picture with "no PNG fallback blip" — and
    /// its SVG is still read, because the extension list is the blip's whether or not it embeds.
    /// </summary>
    [Fact]
    public void A_blip_naming_no_png_still_carries_its_svg()
    {
        DrawingFrame frame = Picture(ExcelBlip(embed: null, SvgBlip("rId3")));

        frame.Source.ShouldBe(PictureSource.None);
        frame.ImagePartName.ShouldBeNull();
        frame.SvgSource.ShouldBe(PictureSource.Embedded);
        frame.SvgPartName.ShouldBe(SvgPart);
    }

    /// <summary>
    /// The path FS-01 §2.1.1 states is the only one read: an <c>asvg:svgBlip</c> in an extension
    /// whose <c>@uri</c> is not the SVG one, one sitting directly in the extension list, and one in an
    /// extension list of some other element are none of them this picture's SVG.
    /// </summary>
    /// <param name="blipFill">The picture's <c>xdr:blipFill</c> content.</param>
    [Theory]
    [InlineData("""<a:blip r:embed="rId1"><a:extLst><a:ext uri="http://example.invalid/another-extension"><asvg:svgBlip r:embed="rId3"/></a:ext></a:extLst></a:blip>""")]
    [InlineData("""<a:blip r:embed="rId1"><a:extLst><asvg:svgBlip r:embed="rId3"/></a:extLst></a:blip>""")]
    [InlineData($"""<a:blip r:embed="rId1"><a:ext uri="{SvgUri}"><asvg:svgBlip r:embed="rId3"/></a:ext></a:blip>""")]
    [InlineData($"""<a:blip r:embed="rId1"><a:alphaModFix amt="50000"><a:extLst><a:ext uri="{SvgUri}"><asvg:svgBlip r:embed="rId3"/></a:ext></a:extLst></a:alphaModFix></a:blip>""")]
    public void An_svg_blip_off_the_stated_path_is_not_the_pictures(string blipFill)
    {
        DrawingFrame frame = Picture(blipFill);

        frame.SvgSource.ShouldBe(PictureSource.None);
        frame.SvgPartName.ShouldBeNull();
        frame.ImagePartName.ShouldBe(PngPart);
    }

    /// <summary>
    /// The frame's <b>first</b> blip is the one whose SVG counts — the rule the blip's own bytes take:
    /// a second blip deeper in the picture, a picture fill on its <c>xdr:spPr</c>, does not supply one.
    /// </summary>
    [Fact]
    public void Only_the_first_blip_supplies_the_svg()
    {
        DrawingFrame frame = Picture(
            """<a:blip r:embed="rId1"/>""",
            $"""<a:blipFill><a:blip r:embed="rId1"><a:extLst><a:ext uri="{SvgUri}"><asvg:svgBlip r:embed="rId3"/></a:ext></a:extLst></a:blip></a:blipFill>""");

        frame.SvgSource.ShouldBe(PictureSource.None);
        frame.SvgPartName.ShouldBeNull();
    }

    /// <summary>
    /// A shape's picture fill is FS-19 §4's and reads no SVG; a picture inside a group is a picture,
    /// and its member carries what an anchored one's frame does (RE-1857).
    /// </summary>
    [Fact]
    public void A_grouped_picture_reads_its_svg_and_a_shapes_fill_does_not()
    {
        DrawingFrame shape = Single(Anchor(
            """<xdr:sp><xdr:nvSpPr><xdr:cNvPr id="2" name="S"/><xdr:cNvSpPr/></xdr:nvSpPr>"""
            + $"<xdr:spPr><a:blipFill>{ExcelBlip("rId1", SvgBlip("rId3"))}</a:blipFill></xdr:spPr></xdr:sp>"));
        shape.Kind.ShouldBe(DrawingFrameKind.Shape);
        shape.SvgSource.ShouldBe(PictureSource.None);
        shape.SvgPartName.ShouldBeNull();

        DrawingFrame group = Single(Anchor(
            """<xdr:grpSp><xdr:nvGrpSpPr><xdr:cNvPr id="2" name="G"/><xdr:cNvGrpSpPr/></xdr:nvGrpSpPr><xdr:grpSpPr/>"""
            + PictureElement(ExcelBlip("rId1", SvgBlip("rId3")), string.Empty)
            + "</xdr:grpSp>"));
        group.Kind.ShouldBe(DrawingFrameKind.GroupShape);
        group.SvgSource.ShouldBe(PictureSource.None);

        DrawingFrame picture = DrawingFrames.Pictures(group).ShouldHaveSingleItem();
        DrawingFrame anchored = Single(Anchor(PictureElement(ExcelBlip("rId1", SvgBlip("rId3")), string.Empty)));
        (picture.SvgSource, picture.SvgPartName, picture.ImagePartName)
            .ShouldBe((PictureSource.Embedded, anchored.SvgPartName, anchored.ImagePartName));
    }

    /// <summary>
    /// FS-01 §2.3's markup compatibility is resolved before this reader sees an element, at any
    /// depth: an SVG picture whose anchor stands in an <c>mc:Choice Requires="aink"</c> is read from its
    /// <c>mc:Fallback</c>, SVG and all.
    /// </summary>
    /// <remarks>
    /// <c>aink</c> is outside §2.3's understood set, so the Choice is skipped. The Choice's picture is
    /// anchored a column to the right of the Fallback's and names a different SVG, so which branch was
    /// read is in the answer rather than only in the frame count.
    /// </remarks>
    [Fact]
    public void An_svg_picture_inside_an_alternate_content_wrapper_is_read_from_the_branch_taken()
    {
        string choice = AnchorAt(column0: 5, PictureElement(ExcelBlip("rId1", SvgBlip("rIdChoice")), string.Empty));
        string fallback = AnchorAt(column0: 1, PictureElement(ExcelBlip("rId1", SvgBlip("rId3")), string.Empty));

        IReadOnlyList<DrawingFrame> frames = Read(
            $"""<xdr:wsDr xmlns:xdr="{Xdr}" xmlns:a="{A}" xmlns:r="{R}" xmlns:mc="{Mc}" xmlns:a14="{A14}" xmlns:aink="http://schemas.microsoft.com/office/drawing/2016/ink" xmlns:asvg="{Asvg}">"""
            + $"""<mc:AlternateContent><mc:Choice Requires="aink">{choice}</mc:Choice><mc:Fallback>{fallback}</mc:Fallback></mc:AlternateContent>"""
            + "</xdr:wsDr>");

        DrawingFrame frame = frames.ShouldHaveSingleItem();
        frame.Anchor.From.ShouldNotBeNull().Col1.ShouldBe(2);
        frame.SvgSource.ShouldBe(PictureSource.Embedded);
        frame.SvgPartName.ShouldBe(SvgPart);
    }

    /// <summary>
    /// The same resolution reaches inside the blip itself: an extension wrapped in
    /// <c>mc:AlternateContent</c> contributes the branch §2.3 takes — the Fallback's
    /// <c>asvg:svgBlip</c> when it carries one, and nothing when only the skipped Choice does.
    /// </summary>
    /// <param name="choice">The Choice's content.</param>
    /// <param name="fallback">The Fallback's content.</param>
    /// <param name="source">What the picture's SVG reads as.</param>
    [Theory]
    [InlineData($"""<a:ext uri="{SvgUri}"><asvg:svgBlip r:embed="rIdChoice"/></a:ext>""", $"""<a:ext uri="{SvgUri}"><asvg:svgBlip r:embed="rId3"/></a:ext>""", PictureSource.Embedded)]
    [InlineData($"""<a:ext uri="{SvgUri}"><asvg:svgBlip r:embed="rId3"/></a:ext>""", "", PictureSource.None)]
    public void Alternate_content_inside_the_blip_contributes_the_branch_taken(string choice, string fallback, PictureSource source)
    {
        DrawingFrame frame = Picture(
            """<a:blip r:embed="rId1"><a:extLst>"""
            + $"""<mc:AlternateContent><mc:Choice Requires="asvg">{choice}</mc:Choice><mc:Fallback>{fallback}</mc:Fallback></mc:AlternateContent>"""
            + "</a:extLst></a:blip>");

        frame.SvgSource.ShouldBe(source);
        frame.SvgPartName.ShouldBe(source == PictureSource.Embedded ? SvgPart : null);
    }

    /// <summary>The first <c>asvg:svgBlip</c> wins, as the first blip does.</summary>
    [Fact]
    public void The_first_svg_blip_wins()
    {
        DrawingFrame frame = Picture(ExcelBlip(
            "rId1",
            $"""<a:ext uri="{SvgUri}"><asvg:svgBlip r:embed="rIdMissing"/></a:ext><a:ext uri="{SvgUri}"><asvg:svgBlip r:embed="rId3"/></a:ext>"""));

        frame.SvgSource.ShouldBe(PictureSource.Dangling);
        frame.SvgPartName.ShouldBeNull();
    }

    /// <summary>
    /// A two-cell SVG picture — the anchor Office gives every one it saves — carries the extent it was
    /// authored at, its own <c>xdr:spPr/a:xfrm/a:ext</c>: the box FS-09 §5's diagnose grades it in,
    /// because its anchor states no size a run without a grid can read.
    /// </summary>
    [Fact]
    public void A_two_cell_svg_picture_carries_the_extent_it_was_authored_at()
    {
        DrawingFrame frame = Single(TwoCellAnchor(PictureElement(
            ExcelBlip("rId1", SvgBlip("rId3")),
            """<a:xfrm><a:off x="0" y="0"/><a:ext cx="1219200" cy="952500"/></a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom>""")));

        frame.Anchor.Kind.ShouldBe(DrawingAnchorKind.TwoCell);
        frame.Anchor.Extent.ShouldBeNull();
        frame.SvgPartName.ShouldBe(SvgPart);
        frame.Transform.ShouldBe(new PictureTransform(0, FlipHorizontal: false, FlipVertical: false, new EmuVector(1_219_200, 952_500)));
    }

    /// <summary>
    /// The extent is the first <c>a:ext</c> of the first <c>a:xfrm</c> and nothing else: an
    /// <c>a:xfrm</c> that states none carries none, and neither the <c>a:ext</c> of Office's hidden
    /// fill under <c>xdr:spPr</c>'s own extension list nor one under a second <c>a:xfrm</c> is it.
    /// </summary>
    /// <param name="shapeProperties">The picture's <c>xdr:spPr</c> content.</param>
    /// <param name="cx">The extent's <c>@cx</c>, or <see langword="null"/> when there is none.</param>
    /// <param name="cy">Its <c>@cy</c>.</param>
    [Theory]
    [InlineData("""<a:xfrm><a:off x="0" y="0"/></a:xfrm>""", null, null)]
    [InlineData("""<a:xfrm><a:off x="0" y="0"/></a:xfrm><a:extLst><a:ext uri="{909E8E84-426E-40DD-AFC4-6F175D3DCCD1}"><a14:hiddenFill><a:noFill/></a14:hiddenFill></a:ext></a:extLst>""", null, null)]
    [InlineData("""<a:xfrm><a:off x="0" y="0"/></a:xfrm><a:xfrm><a:ext cx="30" cy="40"/></a:xfrm>""", null, null)]
    [InlineData("""<a:xfrm><a:ext cx="10" cy="20"/><a:ext cx="30" cy="40"/></a:xfrm>""", 10L, 20L)]
    public void Only_the_first_transforms_extent_is_the_pictures(string shapeProperties, long? cx, long? cy)
    {
        DrawingFrame frame = Single(TwoCellAnchor(PictureElement(ExcelBlip("rId1", SvgBlip("rId3")), shapeProperties)));
        EmuVector? extent = cx is { } x && cy is { } y ? new EmuVector(x, y) : null;

        frame.Transform.ShouldNotBeNull().Extent.ShouldBe(extent);
    }

    /// <summary>The blip in the shape Excel writes: the fallback, then the two extensions.</summary>
    private static string ExcelBlip(string? embed, string extensions) =>
        (embed is null ? "<a:blip>" : $"""<a:blip r:embed="{embed}">""")
        + $"""<a:extLst><a:ext uri="{LocalDpiUri}"><a14:useLocalDpi val="0"/></a:ext>{extensions}</a:extLst></a:blip>""";

    /// <summary>The SVG extension naming one relationship.</summary>
    private static string SvgBlip(string embed) =>
        $"""<a:ext uri="{SvgUri}"><asvg:svgBlip r:embed="{embed}"/></a:ext>""";

    private static string PictureElement(string blipFill, string shapeProperties) =>
        """<xdr:pic><xdr:nvPicPr><xdr:cNvPr id="2" name="P"/><xdr:cNvPicPr/></xdr:nvPicPr>"""
        + $"<xdr:blipFill>{blipFill}<a:stretch><a:fillRect/></a:stretch></xdr:blipFill><xdr:spPr>{shapeProperties}</xdr:spPr></xdr:pic>";

    private static string Anchor(string content) => AnchorAt(column0: 0, content);

    private static string AnchorAt(int column0, string content) =>
        $"""<xdr:oneCellAnchor><xdr:from><xdr:col>{column0}</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>0</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from><xdr:ext cx="914400" cy="914400"/>{content}<xdr:clientData/></xdr:oneCellAnchor>""";

    /// <summary>A two-cell anchor over A1:C6, the shape Office writes an SVG picture's in.</summary>
    private static string TwoCellAnchor(string content) =>
        $"""<xdr:twoCellAnchor><xdr:from><xdr:col>0</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>0</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from><xdr:to><xdr:col>2</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>5</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:to>{content}<xdr:clientData/></xdr:twoCellAnchor>""";

    private static DrawingFrame Picture(string blipFill, string shapeProperties = "") =>
        Single(Anchor(PictureElement(blipFill, shapeProperties)));

    private static DrawingFrame Single(string anchor) =>
        Read($"""<xdr:wsDr xmlns:xdr="{Xdr}" xmlns:a="{A}" xmlns:r="{R}" xmlns:mc="{Mc}" xmlns:a14="{A14}" xmlns:asvg="{Asvg}">{anchor}</xdr:wsDr>""")
            .ShouldHaveSingleItem();

    private static string? Resolve(string relationshipId) => relationshipId switch
    {
        "rId1" => PngPart,
        "rId3" => SvgPart,
        "rIdChoice" => "xl/media/image9.svg",
        _ => null,
    };

    /// <summary>
    /// Reads one part's markup through the hardened reader and the §2.3 filter — the two the stage
    /// really applies, exactly as <c>DrawingReaderTests</c> reads its own.
    /// </summary>
    private static IReadOnlyList<DrawingFrame> Read(string body)
    {
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var bytes = new MemoryStream(Encoding.UTF8.GetBytes(body));

        var report = new ReportBuilder(ParseWarnings.Messages);
        using XmlReader hardened = GuardedXml.CreateReader(bytes, governor, DrawingPartName);
        using XmlReader reader = AlternateContent.CreateReader(hardened, report, DrawingPartName);

        return DrawingReader.Parse(
            reader,
            report,
            ReportLocation.ForObject(null, DrawingPartName),
            SheetName,
            governor,
            Resolve);
    }
}
