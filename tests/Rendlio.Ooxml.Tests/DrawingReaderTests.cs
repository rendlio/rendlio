using System.Globalization;
using System.Text;
using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <see cref="DrawingReader"/> — one forward pass over <c>xl/drawings/drawingN.xml</c> for the
/// anchors FS-03 §4.2(e) and §14 consume.
/// </summary>
/// <remarks>
/// <para>
/// <b>Through the hardened reader, and through the §2.3 filter.</b> Both are what the stage really
/// sees, so a row measured here is measured through FS-12 §4's settings (DTD prohibited, no
/// resolver, depth and length capped) and through the Markup Compatibility decorator. A bare
/// <see cref="XmlReader"/> would let these rows pass markup the engine would have refused.
/// </para>
/// <para>
/// <b>What the rows are for.</b> The end-to-end claim is <c>LAY/drawing-extent</c>'s; these are the
/// shapes a fixture cannot carry without becoming a second fixture — a group, an anchor whose
/// content element is one this pass does not know, a coordinate outside its lexical space, an
/// <c>mc:AlternateContent</c> branch, a picture that links rather than embeds.
/// </para>
/// </remarks>
public sealed class DrawingReaderTests
{
    private const string Xdr = "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string Chart = "http://schemas.openxmlformats.org/drawingml/2006/chart";
    private const string Diagram = "http://schemas.openxmlformats.org/drawingml/2006/diagram";

    /// <summary>A part with no anchors yields no frames, and says nothing about it.</summary>
    [Fact]
    public void An_empty_drawing_yields_no_frames()
    {
        ReadResult read = Read(Root(string.Empty));

        read.Frames.ShouldBeEmpty();
        read.Warnings.ShouldBeEmpty();
    }

    /// <summary>
    /// The three anchor elements, their corners, and the 0-based → 1-based conversion.
    /// </summary>
    /// <remarks>
    /// The indices chosen are all non-zero and all different, so a reader that swapped the column
    /// and the row, or that forgot the <c>+ 1</c> on one axis only, cannot pass.
    /// </remarks>
    [Fact]
    public void The_three_anchor_kinds_are_read_with_their_own_elements()
    {
        ReadResult read = Read(Root(
            Anchor("twoCellAnchor", From(2, 100, 5, 200) + To(7, 300, 11, 400) + Shape("Two")) +
            Anchor("oneCellAnchor", From(3, 0, 4, 0) + Ext(9_000, 8_000) + Shape("One")) +
            Anchor("absoluteAnchor", Pos(1_000, 2_000) + Ext(3_000, 4_000) + Shape("Abs"))));

        read.Frames.Count.ShouldBe(3);

        DrawingAnchor two = read.Frames[0].Anchor;
        two.Kind.ShouldBe(DrawingAnchorKind.TwoCell);
        two.From.ShouldBe(new DrawingAnchorCell(Col1: 3, ColOffsetEmu: 100, Row1: 6, RowOffsetEmu: 200));
        two.To.ShouldBe(new DrawingAnchorCell(Col1: 8, ColOffsetEmu: 300, Row1: 12, RowOffsetEmu: 400));
        two.Position.ShouldBeNull();
        two.Extent.ShouldBeNull();

        DrawingAnchor one = read.Frames[1].Anchor;
        one.Kind.ShouldBe(DrawingAnchorKind.OneCell);
        one.From.ShouldBe(new DrawingAnchorCell(Col1: 4, ColOffsetEmu: 0, Row1: 5, RowOffsetEmu: 0));
        one.To.ShouldBeNull();
        one.Extent.ShouldBe(new EmuVector(9_000, 8_000));

        DrawingAnchor absolute = read.Frames[2].Anchor;
        absolute.Kind.ShouldBe(DrawingAnchorKind.Absolute);
        absolute.From.ShouldBeNull();
        absolute.Position.ShouldBe(new EmuVector(1_000, 2_000));
        absolute.Extent.ShouldBe(new EmuVector(3_000, 4_000));

        read.Frames.Select(static frame => frame.Name).ShouldBe(["Two", "One", "Abs"]);
    }

    /// <summary>Every content element §20.5.2 admits, mapped to its kind.</summary>
    [Theory]
    [InlineData("sp", DrawingFrameKind.Shape)]
    [InlineData("pic", DrawingFrameKind.Picture)]
    [InlineData("cxnSp", DrawingFrameKind.Connector)]
    [InlineData("grpSp", DrawingFrameKind.GroupShape)]
    [InlineData("graphicFrame", DrawingFrameKind.GraphicFrame)]
    [InlineData("contentPart", DrawingFrameKind.ContentPart)]
    public void Each_content_element_names_its_kind(string element, DrawingFrameKind kind) =>
        Read(Root(Anchor("oneCellAnchor", From(0, 0, 0, 0) + Ext(1, 1) + $"<xdr:{element}/>")))
            .Frames.ShouldHaveSingleItem()
            .Kind.ShouldBe(kind);

    /// <summary>
    /// FS-03 §14's table splits <c>xdr:sp</c> into <c>F-LAY-shape</c> and <c>F-LAY-textbox</c> on
    /// <c>cNvSpPr/@txBox</c> and on nothing else, so the reader does too.
    /// </summary>
    /// <remarks>
    /// All four spellings, because the attribute is <c>xsd:boolean</c> and a reader that tested for
    /// the string <c>"1"</c> would call a <c>txBox="true"</c> text box a shape. The absent case is
    /// the control arm and is what every autoshape in the tree writes — <c>LAY/drawing-extent</c>'s
    /// two <c>xdr:sp</c> carry a bare <c>&lt;xdr:cNvSpPr/&gt;</c>, so a reader that defaulted the
    /// other way would move that fixture's kinds.
    /// </remarks>
    [Theory]
    [InlineData("""<xdr:cNvSpPr txBox="1"/>""", DrawingFrameKind.TextBox)]
    [InlineData("""<xdr:cNvSpPr txBox="true"/>""", DrawingFrameKind.TextBox)]
    [InlineData("""<xdr:cNvSpPr txBox="0"/>""", DrawingFrameKind.Shape)]
    [InlineData("<xdr:cNvSpPr/>", DrawingFrameKind.Shape)]
    public void A_shapes_kind_is_decided_by_its_txBox_attribute(string properties, DrawingFrameKind kind) =>
        Read(Root(Anchor(
                "oneCellAnchor",
                From(0, 0, 0, 0) + Ext(1, 1)
                + $"""<xdr:sp><xdr:nvSpPr><xdr:cNvPr id="2" name="Shape"/>{properties}</xdr:nvSpPr></xdr:sp>""")))
            .Frames.ShouldHaveSingleItem()
            .Kind.ShouldBe(kind);

    /// <summary>
    /// A group holding a text box is a group, and the <c>txBox</c> inside it decides nothing.
    /// </summary>
    /// <remarks>
    /// The attribute is read at the frame's own depth and only for an <c>xdr:sp</c>, which is the
    /// same rule that keeps a member's <c>cNvPr</c> from naming the group. Without it, every group
    /// whose first member happens to be a text box would report <c>F-LAY-textbox</c> and the group
    /// itself would go unreported.
    /// </remarks>
    [Fact]
    public void A_group_holding_a_text_box_is_still_a_group()
    {
        string member =
            """<xdr:sp><xdr:nvSpPr><xdr:cNvPr id="3" name="Inner"/><xdr:cNvSpPr txBox="1"/></xdr:nvSpPr></xdr:sp>""";

        DrawingFrame frame = Read(Root(Anchor(
                "twoCellAnchor",
                From(0, 0, 0, 0) + To(4, 0, 4, 0)
                + $"""<xdr:grpSp><xdr:nvGrpSpPr><xdr:cNvPr id="2" name="Group 1"/><xdr:cNvGrpSpPr/></xdr:nvGrpSpPr>{member}</xdr:grpSp>""")))
            .Frames.ShouldHaveSingleItem();

        frame.Kind.ShouldBe(DrawingFrameKind.GroupShape);
        frame.Name.ShouldBe("Group 1");
    }

    /// <summary>
    /// An anchor whose content element is none of the six — including one with no content child at
    /// all — is still a frame, and still occupies its rectangle.
    /// </summary>
    /// <remarks>
    /// Dropping it would make "the file anchors something here" unanswerable, and §4.2(e) asks
    /// about a rectangle rather than about what is drawn in it.
    /// </remarks>
    [Fact]
    public void An_anchor_with_no_content_element_is_still_a_frame()
    {
        DrawingFrame frame = Read(Root(Anchor("oneCellAnchor", From(1, 0, 1, 0) + Ext(5, 5))))
            .Frames.ShouldHaveSingleItem();

        frame.Kind.ShouldBe(DrawingFrameKind.Unknown);
        frame.Anchor.Extent.ShouldBe(new EmuVector(5, 5));
        frame.Name.ShouldBeNull();
        frame.Hidden.ShouldBeFalse();
    }

    /// <summary>
    /// A group is <b>one</b> frame, and takes the group's own name rather than a member's.
    /// </summary>
    /// <remarks>
    /// The group here holds two pictures, each with its own <c>cNvPr</c> and its own <c>a:blip</c>.
    /// A reader that walked the anchor's subtree looking for content elements would report three
    /// frames on one anchor; one that took the last <c>cNvPr</c> would name the frame after the
    /// second member. Both are ruled out here and by nothing in the fixture.
    /// </remarks>
    [Fact]
    public void A_group_shape_is_one_frame_named_for_the_group()
    {
        string members =
            $"""<xdr:pic><xdr:nvPicPr><xdr:cNvPr id="3" name="Member A"/></xdr:nvPicPr>"""
            + $"""<xdr:blipFill><a:blip r:embed="rIdA"/></xdr:blipFill></xdr:pic>"""
            + $"""<xdr:pic><xdr:nvPicPr><xdr:cNvPr id="4" name="Member B"/></xdr:nvPicPr>"""
            + $"""<xdr:blipFill><a:blip r:embed="rIdB"/></xdr:blipFill></xdr:pic>""";

        DrawingFrame frame = Read(Root(Anchor(
                "twoCellAnchor",
                From(0, 0, 0, 0) + To(4, 0, 4, 0)
                + $"""<xdr:grpSp><xdr:nvGrpSpPr><xdr:cNvPr id="2" name="Group 1"/></xdr:nvGrpSpPr>{members}</xdr:grpSp>""")))
            .Frames.ShouldHaveSingleItem();

        frame.Kind.ShouldBe(DrawingFrameKind.GroupShape);
        frame.Name.ShouldBe("Group 1");

        // A group is not a picture, so its members' blips are not the group's bytes either.
        frame.ImagePartName.ShouldBeNull();
    }

    /// <summary>
    /// <c>cNvPr/@hidden</c>, in both of <c>xsd:boolean</c>'s spellings and absent.
    /// </summary>
    [Theory]
    [InlineData("""<xdr:cNvPr id="2" name="F" hidden="1"/>""", true)]
    [InlineData("""<xdr:cNvPr id="2" name="F" hidden="true"/>""", true)]
    [InlineData("""<xdr:cNvPr id="2" name="F" hidden="0"/>""", false)]
    [InlineData("""<xdr:cNvPr id="2" name="F"/>""", false)]
    public void The_hidden_flag_is_read_off_the_frames_own_non_visual_properties(
        string properties,
        bool hidden) =>
        Read(Root(Anchor(
                "oneCellAnchor",
                From(0, 0, 0, 0) + Ext(1, 1) + $"<xdr:sp><xdr:nvSpPr>{properties}</xdr:nvSpPr></xdr:sp>")))
            .Frames.ShouldHaveSingleItem()
            .Hidden.ShouldBe(hidden);

    /// <summary>
    /// A picture's <c>a:blip/@r:embed</c> is resolved through the resolver; a linked picture
    /// (<c>@r:link</c>, no <c>@r:embed</c>) and a dangling id resolve to nothing — and the frame
    /// records <em>which</em> of those three a null part name came from, because FS-01 §2.1 owes
    /// each of them a different sentence.
    /// </summary>
    /// <remarks>
    /// The two-attribute rows are the precedence: the schema admits both on one <c>a:blip</c> and
    /// no FS section says which wins, so <c>@r:embed</c> is read first and <c>@r:link</c> only when
    /// there is none. FS-01 <b>OPEN-43</b> records that reading.
    /// </remarks>
    [Theory]
    [InlineData("""<a:blip r:embed="rId1"/>""", "xl/media/image1.png", PictureSource.Embedded)]
    [InlineData("""<a:blip r:embed="rIdMissing"/>""", null, PictureSource.Dangling)]
    [InlineData("""<a:blip r:link="rId1"/>""", null, PictureSource.Linked)]
    [InlineData("""<a:blip r:embed="rId1" r:link="rIdExt"/>""", "xl/media/image1.png", PictureSource.Embedded)]
    [InlineData("""<a:blip r:embed="rIdMissing" r:link="rId1"/>""", null, PictureSource.Dangling)]
    [InlineData("", null, PictureSource.None)]
    public void A_pictures_bytes_come_from_its_embed_relationship(
        string blip,
        string? expected,
        PictureSource source)
    {
        DrawingFrame frame = Read(Root(Anchor(
                "oneCellAnchor",
                From(0, 0, 0, 0) + Ext(1, 1)
                + $"""<xdr:pic><xdr:nvPicPr><xdr:cNvPr id="2" name="P"/></xdr:nvPicPr><xdr:blipFill>{blip}</xdr:blipFill></xdr:pic>""")))
            .Frames.ShouldHaveSingleItem();

        frame.ImagePartName.ShouldBe(expected);
        frame.Source.ShouldBe(source);
    }

    /// <summary>
    /// The <b>first</b> <c>a:blip</c> of a picture settles where its bytes come from, which is the
    /// rule the first <c>xdr:cNvPr</c> already takes.
    /// </summary>
    /// <remarks>
    /// It used to be the first one that <em>resolved</em>, so a picture whose own
    /// <c>xdr:blipFill</c> promised a part the package does not hold would silently take a second
    /// blip's bytes — and would be indistinguishable from one that promised nothing. That
    /// distinction is FS-01 §2.1's to report (W4106), so the frame's own blip decides.
    /// </remarks>
    [Fact]
    public void The_first_blip_settles_a_pictures_source_even_when_it_dangles()
    {
        DrawingFrame frame = Read(Root(Anchor(
                "oneCellAnchor",
                From(0, 0, 0, 0) + Ext(1, 1)
                + """<xdr:pic><xdr:nvPicPr><xdr:cNvPr id="2" name="P"/></xdr:nvPicPr>"""
                + """<xdr:blipFill><a:blip r:embed="rIdMissing"/></xdr:blipFill>"""
                + """<xdr:spPr><a:blipFill><a:blip r:embed="rId1"/></a:blipFill></xdr:spPr></xdr:pic>""")))
            .Frames.ShouldHaveSingleItem();

        frame.Source.ShouldBe(PictureSource.Dangling);
        frame.ImagePartName.ShouldBeNull();
    }

    /// <summary>
    /// Only a picture's blip is read: a shape carrying an <c>a:blip</c> in its fill is not a
    /// picture and states no picture source.
    /// </summary>
    [Fact]
    public void A_shapes_blip_is_not_a_picture_source()
    {
        DrawingFrame frame = Read(Root(Anchor(
                "oneCellAnchor",
                From(0, 0, 0, 0) + Ext(1, 1)
                + """<xdr:sp><xdr:nvSpPr><xdr:cNvPr id="2" name="S"/><xdr:cNvSpPr/></xdr:nvSpPr>"""
                + """<xdr:spPr><a:blipFill><a:blip r:embed="rId1"/></a:blipFill></xdr:spPr></xdr:sp>""")))
            .Frames.ShouldHaveSingleItem();

        frame.Kind.ShouldBe(DrawingFrameKind.Shape);
        frame.Source.ShouldBe(PictureSource.None);
        frame.ImagePartName.ShouldBeNull();
    }

    /// <summary>
    /// FS-03 §14.1's turn and mirrors are read off the picture's own <c>a:xfrm</c>, each at its
    /// default where the element does not state it, and FS-09 §5's authored extent off its
    /// <c>a:ext</c> — and a picture with no <c>a:xfrm</c> carries no transform at all.
    /// </summary>
    /// <remarks>
    /// The rotation is carried raw, in 60000ths of a degree and with its sign, because whether a
    /// turn is a whole number of turns is the painter's question; the reader only records it.
    /// </remarks>
    [Theory]
    [InlineData("""<a:xfrm rot="1800000">""", 1_800_000, false, false)]
    [InlineData("""<a:xfrm flipH="1">""", 0, true, false)]
    [InlineData("""<a:xfrm flipV="true" rot="-5400000">""", -5_400_000, false, true)]
    [InlineData("<a:xfrm>", 0, false, false)]
    public void A_pictures_turn_and_mirrors_are_read_off_its_own_xfrm(
        string xfrm,
        int rotation,
        bool flipH,
        bool flipV)
    {
        DrawingFrame frame = Picture(
            Blip,
            $"""{xfrm}<a:off x="1" y="2"/><a:ext cx="3" cy="4"/></a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom>""");

        frame.Transform.ShouldBe(new PictureTransform(rotation, flipH, flipV, new EmuVector(3, 4)));
        frame.Crop.ShouldBeNull();
        frame.Constructs.ShouldBeNull();

        Picture(Blip).Transform.ShouldBeNull("no a:xfrm, no transform");
    }

    /// <summary>
    /// A crop is the <c>a:srcRect</c> under the picture's own <c>xdr:blipFill</c>, each side as
    /// written; a tile is that fill's <c>a:tile</c>; and the empty <c>a:stretch/a:fillRect</c>
    /// every ordinary picture carries is neither.
    /// </summary>
    [Fact]
    public void A_pictures_crop_tile_and_inset_are_read_off_its_blip_fill()
    {
        DrawingFrame cropped = Picture(Blip + """<a:srcRect l="25000" t="-1000" b="12"/><a:stretch><a:fillRect/></a:stretch>""");
        cropped.Crop.ShouldBe(new PictureCrop(25_000, -1_000, 0, 12));
        cropped.Constructs.ShouldBeNull();

        DrawingFrame tiled = Picture(Blip + """<a:tile tx="12700" ty="-1" sx="50000" sy="200000" flip="none" algn="ctr"/>""");
        tiled.Crop.ShouldBeNull();
        Look(tiled).ShouldBe(new PictureLook(Tile: new BlipTile(12_700, -1, 50_000, 200_000, RectangleAlignment.Center)));

        DrawingFrame inset = Picture(Blip + """<a:stretch><a:fillRect l="1000" b="-2000"/></a:stretch>""");
        Look(inset).ShouldBe(new PictureLook(FillRect: new PictureCrop(1_000, 0, 0, -2_000)));

        // An empty srcRect is a crop of nothing, read as written; the painter decides it is none.
        Picture(Blip + "<a:srcRect/>").Crop.ShouldBe(new PictureCrop(0, 0, 0, 0));
    }

    private static PictureLook Look(DrawingFrame picture)
    {
        PictureConstructs constructs = picture.Constructs.ShouldNotBeNull();
        constructs.Elements.ShouldBeEmpty();
        return constructs.Look.ShouldNotBeNull();
    }

    /// <summary>
    /// A picture's own <c>xdr:spPr</c> is a shape's (FS-03 §14.5): its outline, its fill, its line and its effects
    /// are read as values. What of its blip no rule covers — an effect without one or stated twice, Office's
    /// artistic effects — is named once, in the order the markup states it.
    /// </summary>
    [Fact]
    public void A_pictures_frame_is_read_as_a_shapes_and_a_blip_effect_without_a_rule_is_named()
    {
        DrawingFrame frame = Picture(
            """<a:blip r:embed="rId1"><a:alphaRepl a="50000"/><a:lum bright="20000"/><a:lum contrast="10000"/>"""
            + """<a:extLst><a:ext uri="{BEBA8EAE-BF5A-486C-A8C5-ECC9F3942E4B}">"""
            + $"""<a14:imgProps xmlns:a14="{A14}"><a14:imgLayer r:embed="rId9"/></a14:imgProps></a:ext></a:extLst></a:blip>"""
            + """<a:stretch><a:fillRect l="1000"/></a:stretch>""",
            """<a:xfrm><a:off x="0" y="0"/><a:ext cx="1" cy="1"/></a:xfrm><a:prstGeom prst="ellipse"><a:avLst/></a:prstGeom>"""
            + """<a:solidFill><a:srgbClr val="FF0000"/></a:solidFill>"""
            + """<a:ln w="12700"><a:solidFill><a:srgbClr val="000000"/></a:solidFill></a:ln>"""
            + """<a:effectLst><a:outerShdw blurRad="40000"><a:srgbClr val="000000"/></a:outerShdw></a:effectLst>"""
            + "<a:scene3d><a:camera prst=\"orthographicFront\"/><a:lightRig rig=\"threePt\" dir=\"t\"/></a:scene3d><a:sp3d/>");

        PictureConstructs constructs = frame.Constructs.ShouldNotBeNull();
        constructs.Elements.ShouldBe(["a:alphaRepl", "a:lum", "a14:imgProps"]);

        // The outline's and the shadow's own colours are not fills of the picture's: each is recognised on its own
        // path and nowhere else. A camera that looks straight on and an empty a:sp3d lose nothing.
        PictureLook look = constructs.Look.ShouldNotBeNull();
        look.Geometry.ShouldBe(new ShapeGeometry.Preset("ellipse", []));
        look.Fill.ShouldBe(new ShapeFill.Solid(ShapeColor.Of(new Rgba(0xFF00_00FFu))));
        look.Line.ShouldNotBeNull().Width.ShouldBe(12_700);
        look.Line!.Fill.ShouldBe(new ShapeFill.Solid(ShapeColor.Of(Rgba.Black)));
        look.Effects.ShouldBe(ShapeEffects.None with
        {
            Shadow = new ShapeShadow(ShapeColor.Of(Rgba.Black), BlurRadius: 40_000, Distance: 0, Direction: 0),
            Light = new ShapeLight(LightRig.ThreePoint),
            Depth = new ShapeDepth(),
        });
        look.FillRect.ShouldBe(new PictureCrop(1_000, 0, 0, 0));
        look.Tile.ShouldBeNull();
        frame.Transform.ShouldBe(new PictureTransform(0, false, false, new EmuVector(1, 1)));
    }

    /// <summary>
    /// A picture takes from its <c>xdr:style</c> what its <c>xdr:spPr</c> leaves out, as a shape does (FS-03
    /// §14.5, measured): and its own empty <c>a:effectLst</c> takes the style's shadow away.
    /// </summary>
    [Fact]
    public void A_picture_takes_its_line_from_its_style()
    {
        DrawingFrame Styled(string own) => Read(
                Root(Anchor(
                    "oneCellAnchor",
                    From(0, 0, 0, 0) + Ext(1, 1)
                    + """<xdr:pic><xdr:nvPicPr><xdr:cNvPr id="2" name="P"/><xdr:cNvPicPr/></xdr:nvPicPr>"""
                    + $"<xdr:blipFill>{Blip}</xdr:blipFill><xdr:spPr>{own}</xdr:spPr>"
                    + """<xdr:style><a:lnRef idx="1"><a:srgbClr val="FF0000"/></a:lnRef><a:fillRef idx="0"/>"""
                    + """<a:effectRef idx="1"/><a:fontRef idx="minor"/></xdr:style></xdr:pic>""")),
                theme: Styles())
            .Frames.ShouldHaveSingleItem();

        PictureLook styled = Look(Styled(string.Empty));
        styled.Line.ShouldNotBeNull().Fill.ShouldBe(new ShapeFill.Solid(ShapeColor.Of(new Rgba(0xFF00_00FFu))));
        styled.Line!.Width.ShouldBe(25_400);
        styled.Fill.ShouldBeNull();
        styled.Effects.HasDrawn.ShouldBeTrue();

        Look(Styled("<a:effectLst/>")).Effects.ShouldBe(ShapeEffects.None);

        // The other form of the same element takes it away too, and nothing is drawn of its own.
        Look(Styled("<a:effectDag/>")).Effects.ShouldBe(ShapeEffects.None with { HasOtherEffect = true });
        Styled("<a:ln><a:noFill/></a:ln><a:effectLst/>").Constructs.ShouldBeNull();
    }

    /// <summary>The effects of a style are in the colour of the reference to it, where they name none of their own.</summary>
    [Fact]
    public void The_effects_of_a_style_take_the_colour_of_the_reference()
    {
        var supplied = ShapeColor.Placeholder([]);
        var red = ShapeColor.Of(new Rgba(0xFF00_00FFu));
        var scheme = new FormatScheme(
            [],
            [],
            [
                ShapeEffects.None with
                {
                    Shadow = new ShapeShadow(supplied, 0, 12_700, 0),
                    InnerShadow = new ShapeShadow(supplied, 1, 2, 3),
                    Glow = new ShapeGlow(supplied, 4),
                },
            ],
            []);

        ShapeEffects effects = DrawingMlReader.ResolveEffects(new StyleReference(1, red), scheme);

        effects.Shadow.ShouldNotBeNull().Color.ShouldBe(red);
        effects.InnerShadow.ShouldNotBeNull().Color.ShouldBe(red);
        effects.Glow.ShouldNotBeNull().Color.ShouldBe(red);
        DrawingMlReader.ResolveEffects(new StyleReference(2, red), scheme).ShouldBe(ShapeEffects.None);

        // A list of the frame's own stands in the place of the style's. The light and the body of the style are no part of
        // the list and stay, each until the frame states one of its own; a body without a light shows nothing (measured).
        var lit = new ShapeLight(LightRig.Soft);
        var raised = new ShapeDepth(Bevel: new ShapeBevel(1, 2, BevelPreset.Angle), Solid: true);
        ShapeEffects style = effects with { Light = lit, Depth = raised, HasScene3D = true, HasShape3D = true };
        new StatedEffects(ShapeEffects.None, Listed: true).Over(style)
            .ShouldBe(ShapeEffects.None with { Light = lit, Depth = raised, HasScene3D = true, HasShape3D = true });
        var flood = new ShapeLight(LightRig.Flood);
        default(StatedEffects).Over(style).ShouldBe(style);
        new StatedEffects(ShapeEffects.None with { Light = flood }, Listed: false).Over(style)
            .ShouldBe(style with { Light = flood, HasScene3D = false });
        new StatedEffects(ShapeEffects.None with { Depth = new ShapeDepth() }, Listed: false).Over(style)
            .ShouldBe(style with { Depth = new ShapeDepth(), HasShape3D = false });
        new StatedEffects(ShapeEffects.None with { Depth = raised, HasShape3D = true }, Listed: false).Over(ShapeEffects.None)
            .ShouldBe(ShapeEffects.None);

        // Where a scene may stand that the frame does not name, as in a diagram, the body is undrawn and not nothing.
        new StatedEffects(ShapeEffects.None with { Depth = raised }, Listed: false, Staged: true).Over(ShapeEffects.None)
            .ShouldBe(ShapeEffects.None with { HasShape3D = true });
        new StatedEffects(ShapeEffects.None with { Depth = raised, Light = lit }, Listed: false, Staged: true).Over(ShapeEffects.None)
            .ShouldBe(ShapeEffects.None with { Depth = raised, Light = lit });

        // The material flat is farther from Excel's page under any light here than without one (measured): the frame has neither
        // light nor bevel, whether it states the material or its style does.
        ShapeDepth level = raised with { Material = ShapeMaterial.Flat };
        ShapeEffects unlit = effects with { HasScene3D = true, HasShape3D = true };
        default(StatedEffects).Over(style with { Depth = level }).ShouldBe(unlit);
        new StatedEffects(ShapeEffects.None with { Depth = level, HasShape3D = true }, Listed: false).Over(style).ShouldBe(unlit);
        new StatedEffects(ShapeEffects.None with { Depth = raised }, Listed: false).Over(style with { Depth = level })
            .ShouldBe(style with { HasShape3D = false });
        DrawingMlReader.ResolveEffects(new StyleReference(0, red), scheme).ShouldBe(ShapeEffects.None);
    }

    private static ResolvedTheme Styles() => new(
        new Rgba?[ResolvedTheme.SlotCount],
        null,
        null,
        new FormatScheme(
            [ShapeFill.Nothing],
            [ShapeLine.Empty with { Width = 25_400, Fill = new ShapeFill.Solid(ShapeColor.Placeholder([])) }],
            [ShapeEffects.None with { Shadow = new ShapeShadow(ShapeColor.Of(Rgba.Black), 0, 12_700, 0) }],
            [ShapeFill.Nothing]));

    /// <summary>
    /// The effects of FS-19 §6 are read as values, each once; what no rule covers is a flag, and so is an effect
    /// that names no colour.
    /// </summary>
    [Fact]
    public void Effects_are_read_as_their_values()
    {
        ShapeEffects effects = Look(Picture(Blip, """
            <a:effectLst>
              <a:glow rad="101600"><a:srgbClr val="FF0000"/></a:glow>
              <a:innerShdw blurRad="63500" dist="50800" dir="2700000"><a:srgbClr val="000000"/></a:innerShdw>
              <a:outerShdw blurRad="1" dist="2" dir="3" sx="90000" sy="-23000" kx="1200000" ky="4" algn="bl" rotWithShape="0"><a:srgbClr val="000000"/></a:outerShdw>
              <a:reflection blurRad="6350" stA="50000" endA="300" endPos="55500" dist="50800" dir="5400000" sy="-100000" algn="bl" rotWithShape="0"/>
              <a:softEdge rad="12700"/>
            </a:effectLst>
            """)).Effects;

        var black = ShapeColor.Of(Rgba.Black);
        effects.ShouldBe(ShapeEffects.None with
        {
            Glow = new ShapeGlow(ShapeColor.Of(new Rgba(0xFF00_00FFu)), 101_600),
            InnerShadow = new ShapeShadow(black, 63_500, 50_800, 2_700_000),
            Shadow = new ShapeShadow(
                black, 1, 2, 3, 90_000, -23_000, 1_200_000, 4, RectangleAlignment.BottomLeft, RotatesWithShape: false),
            Reflection = new ShapeReflection(
                6_350, 50_000, 0, 300, 55_500, 50_800, 5_400_000, -100_000, RectangleAlignment.BottomLeft, RotatesWithShape: false),
            SoftEdge = 12_700,
        });
    }

    /// <summary>
    /// The percentages of a picture's look mean the same with their sign, <c>60%</c> for <c>60000</c>, as a strict
    /// workbook writes them: in a tile, a fill rectangle, a blip's effects, a shadow and a reflection.
    /// </summary>
    [Fact]
    public void Percentages_with_a_sign_are_the_same_look()
    {
        DrawingFrame Written(Func<int, string> share) => Picture(
            $"""<a:blip r:embed="rId1"><a:lum bright="{share(-6_000)}" contrast="{share(18_500)}"/><a:biLevel thresh="{share(50_000)}"/><a:alphaModFix amt="{share(25_000)}"/></a:blip>"""
            + $"""<a:srcRect l="{share(4_444)}" b="{share(-2_333)}"/>"""
            + $"""<a:tile tx="1" ty="2" sx="{share(40_000)}" sy="{share(150_000)}" algn="ctr"/><a:stretch><a:fillRect l="{share(1_000)}" t="{share(-2_500)}"/></a:stretch>""",
            $"""<a:effectLst><a:outerShdw dist="2" sx="{share(90_000)}" sy="{share(-23_000)}"><a:srgbClr val="000000"><a:alpha val="{share(40_000)}"/></a:srgbClr></a:outerShdw>"""
            + $"""<a:reflection stA="{share(52_000)}" stPos="{share(5_000)}" endA="{share(300)}" endPos="{share(35_000)}" sx="{share(100_000)}" sy="{share(-100_000)}"/></a:effectLst>""");

        DrawingFrame plain = Written(static share => share.ToString(CultureInfo.InvariantCulture));
        DrawingFrame signed = Written(static share => (share / 1000m).ToString(CultureInfo.InvariantCulture) + "%");

        PictureLook look = Look(plain);
        look.Tile.ShouldBe(new BlipTile(1, 2, 40_000, 150_000, RectangleAlignment.Center));
        look.Effects.Shadow.ShouldNotBeNull().ScaleX.ShouldBe(90_000);
        look.Effects.Reflection.ShouldNotBeNull().EndPosition.ShouldBe(35_000);

        Look(signed).ShouldBe(look);
        signed.Crop.ShouldBe(plain.Crop.ShouldNotBeNull());
        signed.Constructs!.Recolour.ShouldBe(plain.Constructs!.Recolour.ShouldNotBeNull());
    }

    /// <summary>What FS-19 §6 has no rule for is not read as something it is not.</summary>
    /// <param name="effect">The child of <c>a:effectLst</c>.</param>
    [Theory]
    [InlineData("<a:blur rad=\"1\"/>")]
    [InlineData("""<a:fillOverlay blend="over"><a:solidFill><a:srgbClr val="FF0000"/></a:solidFill></a:fillOverlay>""")]
    [InlineData("""<a:prstShdw prst="shdw7" dist="1"><a:srgbClr val="000000"/></a:prstShdw>""")]
    [InlineData("<a:outerShdw dist=\"1\"/>")]
    [InlineData("<a:reflection/>")]
    [InlineData("""<a:reflection sy="-100000" sx="50000"/>""")]
    [InlineData("""<a:reflection sy="-100000" kx="1"/>""")]
    [InlineData("""<a:reflection sy="-100000" fadeDir="0"/>""")]
    public void An_effect_without_a_rule_is_a_flag(string effect) =>
        Look(Picture(Blip, $"<a:effectLst>{effect}</a:effectLst>")).Effects.ShouldBe(new ShapeEffects(true, false, false));

    /// <summary><c>shdw1</c> is a shadow moved by a distance and nothing else (FS-19 §6, measured).</summary>
    [Fact]
    public void The_first_preset_shadow_is_a_plain_one()
    {
        Look(Picture(Blip, """<a:effectLst><a:prstShdw prst="shdw1" dist="9" dir="8"><a:srgbClr val="000000"/></a:prstShdw></a:effectLst>"""))
            .Effects.ShouldBe(ShapeEffects.None with { Shadow = new ShapeShadow(ShapeColor.Of(Rgba.Black), 0, 9, 8) });
    }

    /// <summary>
    /// The blip effects FS-03 §14.1 has a rule for are read as values, whatever order the markup states
    /// them in; and one whose value no rule covers, or whose colour is not a plain one, is a name.
    /// </summary>
    /// <param name="effects">The children of <c>a:blip</c>.</param>
    /// <param name="named">The names left over, comma-separated.</param>
    [Theory]
    [InlineData(
        """<a:clrChange><a:clrFrom><a:srgbClr val="D5CCBB"/></a:clrFrom><a:clrTo><a:srgbClr val="D5CCBB"><a:alpha val="0"/></a:srgbClr></a:clrTo></a:clrChange><a:lum bright="6000" contrast="18000"/><a:grayscl/><a:biLevel thresh="50000"/><a:alphaModFix amt="25000"/>""",
        "")]
    [InlineData(
        """<a:alphaModFix amt="25000"/><a:biLevel thresh="50000"/><a:grayscl/><a:lum contrast="18000" bright="6000"/><a:clrChange><a:clrFrom><a:srgbClr val="D5CCBB"/></a:clrFrom><a:clrTo><a:srgbClr val="D5CCBB"><a:alpha val="0"/></a:srgbClr></a:clrTo></a:clrChange>""",
        "")]
    [InlineData("""<a:lum contrast="100000"/>""", "a:lum")]
    [InlineData("""<a:lum bright="100001"/>""", "a:lum")]
    [InlineData("<a:biLevel/>", "a:biLevel")]
    [InlineData("""<a:alphaModFix amt="150000"/>""", "a:alphaModFix")]
    [InlineData("""<a:duotone><a:srgbClr val="203040"/><a:srgbClr val="F0E0A0"/></a:duotone>""", "a:duotone")]
    [InlineData("<a:clrChange/>", "a:clrChange")]
    [InlineData("""<a:clrChange useA="0"><a:clrFrom><a:srgbClr val="D5CCBB"/></a:clrFrom><a:clrTo><a:srgbClr val="D5CCBB"/></a:clrTo></a:clrChange>""", "a:clrChange")]
    [InlineData("""<a:clrChange><a:clrFrom><a:schemeClr val="accent1"/></a:clrFrom><a:clrTo><a:srgbClr val="D5CCBB"/></a:clrTo></a:clrChange>""", "a:clrChange")]
    [InlineData("""<a:clrChange><a:clrFrom><a:srgbClr val="D5CCBB"/></a:clrFrom><a:clrTo><a:srgbClr val="D5CCBB"><a:lumMod val="5"/></a:srgbClr></a:clrTo></a:clrChange>""", "a:clrChange")]
    public void An_effect_with_a_rule_is_read_as_its_values(string effects, string named)
    {
        PictureConstructs constructs = Picture($"""<a:blip r:embed="rId1">{effects}</a:blip><a:stretch><a:fillRect/></a:stretch>""")
            .Constructs.ShouldNotBeNull();

        string.Join(",", constructs.Elements).ShouldBe(named);
        constructs.Recolour.ShouldBe(named.Length > 0
            ? null
            : new PictureRecolour(
                new PictureColourKey(Rgba.FromRgb(0xD5, 0xCC, 0xBB), new Rgba(0xD5CC_BB00u)),
                Greyscale: true,
                Threshold: 50_000,
                new PictureLuminance(6_000, 18_000),
                Alpha: 25_000));
    }

    /// <summary>
    /// A blip effect that changes no sample is no effect: an <c>a:lum</c> of nothing and the whole
    /// alpha. A photograph under one keeps the form it came in.
    /// </summary>
    /// <param name="effects">The children of <c>a:blip</c>.</param>
    [Theory]
    [InlineData("<a:lum/>")]
    [InlineData("""<a:lum bright="0" contrast="0"/>""")]
    [InlineData("<a:alphaModFix/>")]
    [InlineData("""<a:lum/><a:alphaModFix amt="100000"/>""")]
    public void An_effect_that_changes_nothing_is_not_an_effect(string effects) =>
        Picture($"""<a:blip r:embed="rId1">{effects}</a:blip><a:stretch><a:fillRect/></a:stretch>""").Constructs.ShouldBeNull();

    /// <summary>
    /// What paints nothing beyond the blip in its rectangle is not a construct: an empty or all-zero
    /// <c>a:fillRect</c>, the <c>rect</c> preset, <c>a:noFill</c>, an outline with no fill or a
    /// <c>a:noFill</c> one, an empty <c>a:effectLst</c>, and every extension list — Office's hidden
    /// fill under <c>xdr:spPr</c>, its local-DPI flag under the blip.
    /// </summary>
    /// <param name="blipFill">The picture's <c>xdr:blipFill</c> content.</param>
    /// <param name="shapeProperties">Its <c>xdr:spPr</c> content.</param>
    [Theory]
    [InlineData("""<a:stretch><a:fillRect/></a:stretch>""", """<a:prstGeom prst="rect"><a:avLst/></a:prstGeom>""")]
    [InlineData("""<a:stretch><a:fillRect l="0" t="0" r="0" b="0"/></a:stretch>""", "<a:noFill/>")]
    [InlineData("<a:stretch/>", """<a:ln w="9525"/>""")]
    [InlineData("", """<a:ln><a:noFill/></a:ln><a:effectLst/>""")]
    [InlineData(
        "",
        """<a:extLst><a:ext uri="{909E8E84-426E-40DD-AFC4-6F175D3DCCD1}"><a14:hiddenFill xmlns:a14="http://schemas.microsoft.com/office/drawing/2010/main"><a:solidFill><a:srgbClr val="FFFFFF"/></a:solidFill></a14:hiddenFill></a:ext></a:extLst>""")]
    public void What_paints_nothing_beyond_the_blip_is_not_a_construct(string blipFill, string shapeProperties)
    {
        DrawingFrame frame = Picture(
            """<a:blip r:embed="rId1"><a:extLst><a:ext uri="{28A0092B-C50C-407E-A947-70E740481C1C}">"""
            + """<a14:useLocalDpi xmlns:a14="http://schemas.microsoft.com/office/drawing/2010/main" val="0"/></a:ext></a:extLst></a:blip>"""
            + blipFill,
            shapeProperties);

        frame.Constructs.ShouldBeNull();
        frame.Crop.ShouldBeNull();
    }

    /// <summary>
    /// A name recognised on one path is not recognised on another: <c>xdr:spPr</c>'s own
    /// <c>a:blipFill</c> is what the picture stands on, and the <c>a:srcRect</c> and <c>a:tile</c> inside it are
    /// that fill's and not the picture's crop and tile.
    /// </summary>
    [Fact]
    public void A_construct_off_its_path_is_not_the_pictures()
    {
        DrawingFrame frame = Picture(
            Blip,
            """<a:blipFill><a:blip r:embed="rId1"/><a:srcRect l="50000"/><a:tile/></a:blipFill>""");

        PictureLook look = Look(frame);
        ShapeFill.Blip fill = look.Fill.ShouldBeOfType<ShapeFill.Blip>();
        fill.Crop.ShouldBe(new PictureCrop(50_000, 0, 0, 0));
        fill.Tile.ShouldBe(new BlipTile());
        fill.ImagePartName.ShouldBe(frame.ImagePartName);
        look.Tile.ShouldBeNull();
        frame.Crop.ShouldBeNull();
    }

    /// <summary>
    /// Only an anchored picture carries §14.1's facts: a shape stating the same elements carries none,
    /// and neither does a group whose member picture does.
    /// </summary>
    [Fact]
    public void Only_an_anchored_picture_carries_picture_facts()
    {
        const string facts =
            """<a:xfrm rot="1800000"><a:off x="0" y="0"/><a:ext cx="1" cy="1"/></a:xfrm><a:custGeom/>""";

        DrawingFrame shape = Read(Root(Anchor(
                "oneCellAnchor",
                From(0, 0, 0, 0) + Ext(1, 1)
                + """<xdr:sp><xdr:nvSpPr><xdr:cNvPr id="2" name="S"/><xdr:cNvSpPr/></xdr:nvSpPr>"""
                + $"""<xdr:spPr>{facts}</xdr:spPr></xdr:sp>""")))
            .Frames.ShouldHaveSingleItem();

        DrawingFrame group = Read(Root(Anchor(
                "twoCellAnchor",
                From(0, 0, 0, 0) + To(4, 0, 4, 0)
                + """<xdr:grpSp><xdr:nvGrpSpPr><xdr:cNvPr id="2" name="G"/><xdr:cNvGrpSpPr/></xdr:nvGrpSpPr>"""
                + """<xdr:pic><xdr:nvPicPr><xdr:cNvPr id="3" name="Member"/><xdr:cNvPicPr/></xdr:nvPicPr>"""
                + """<xdr:blipFill><a:blip r:embed="rId1"/><a:srcRect l="1"/><a:tile/></xdr:blipFill>"""
                + $"""<xdr:spPr>{facts}</xdr:spPr></xdr:pic></xdr:grpSp>""")))
            .Frames.ShouldHaveSingleItem();

        foreach (DrawingFrame frame in new[] { shape, group })
        {
            frame.Transform.ShouldBeNull(frame.Name);
            frame.Crop.ShouldBeNull(frame.Name);
            frame.Constructs.ShouldBeNull(frame.Name);
        }

        // The control: the same elements on an anchored picture are read.
        DrawingFrame picture = Picture(Blip + """<a:srcRect l="1"/>""", facts);
        picture.Transform.ShouldBe(new PictureTransform(1_800_000, false, false, new EmuVector(1, 1)));
        picture.Crop.ShouldBe(new PictureCrop(1, 0, 0, 0));
        Look(picture).Geometry.ShouldBeOfType<ShapeGeometry.Custom>();
    }

    /// <summary>
    /// A turn or a crop side outside its lexical space is W2010 and the default — no turn, no inset —
    /// as the shape path's own transform reader reports it.
    /// </summary>
    [Fact]
    public void A_malformed_turn_or_crop_side_is_W2010_and_the_default()
    {
        ReadResult read = Read(Root(Anchor(
            "oneCellAnchor",
            From(0, 0, 0, 0) + Ext(1, 1)
            + """<xdr:pic><xdr:nvPicPr><xdr:cNvPr id="2" name="P"/><xdr:cNvPicPr/></xdr:nvPicPr>"""
            + """<xdr:blipFill><a:blip r:embed="rId1"/><a:srcRect l="a quarter" t="7"/></xdr:blipFill>"""
            + """<xdr:spPr><a:xfrm rot="thirty degrees" flipH="1"/></xdr:spPr></xdr:pic>""")));

        DrawingFrame frame = read.Frames.ShouldHaveSingleItem();
        frame.Transform.ShouldBe(new PictureTransform(0, true, false));
        frame.Crop.ShouldBe(new PictureCrop(0, 7, 0, 0));

        read.Warnings.Count(static warning => warning.Code == ParseWarnings.UnknownEnumValue).ShouldBe(2);
    }

    /// <summary>Office 2010's drawing namespace, where <c>a14:imgProps</c> lives.</summary>
    private const string A14 = "http://schemas.microsoft.com/office/drawing/2010/main";

    /// <summary>A blip embedding the one resolvable picture relationship.</summary>
    private const string Blip = """<a:blip r:embed="rId1"/>""";

    /// <summary>One anchored picture with the blip fill and shape properties given.</summary>
    private static DrawingFrame Picture(string blipFill, string shapeProperties = "") =>
        Read(Root(Anchor(
                "oneCellAnchor",
                From(0, 0, 0, 0) + Ext(1, 1)
                + """<xdr:pic><xdr:nvPicPr><xdr:cNvPr id="2" name="P"/><xdr:cNvPicPr/></xdr:nvPicPr>"""
                + $"<xdr:blipFill>{blipFill}</xdr:blipFill><xdr:spPr>{shapeProperties}</xdr:spPr></xdr:pic>")))
            .Frames.ShouldHaveSingleItem();

    /// <summary>
    /// FS-12 §11 item 1's per-sheet image cap, charged where §11 says it is — during the drawing
    /// parse, as each anchor resolves.
    /// </summary>
    /// <remarks>
    /// The cap is read from the governor's own limits rather than written down here, and the sheet
    /// name reaches W8105's template from this reader's argument: a part name cannot stand in for
    /// it, because the operator who has to raise the cap reads the sheet.
    /// </remarks>
    [Fact]
    public void More_pictures_than_the_cap_allows_is_W8105_at_exit_4()
    {
        const int cap = 2;
        string body = string.Concat(Enumerable.Repeat(PictureAnchor(), cap + 1));

        ResourceLimitException breach = Should.Throw<ResourceLimitException>(
            () => Read(Root(body), ResourceLimits.Defaults with { MaxImagesPerSheet = cap }));

        breach.Kind.ShouldBe(LimitKind.ImagesPerSheet);
        breach.Fault.Code.ShouldBe(SecurityWarnings.ImagesPerSheetExceeded);
        breach.Fault.Terminal.ShouldBe(TerminalCondition.ResourceLimit);
        breach.Message.ShouldContain(SheetName);
    }

    /// <summary>A sheet exactly at the cap is accepted: the guard is "more than".</summary>
    [Fact]
    public void A_sheet_exactly_at_the_image_cap_is_accepted()
    {
        const int cap = 3;
        Read(Root(string.Concat(Enumerable.Repeat(PictureAnchor(), cap))),
                ResourceLimits.Defaults with { MaxImagesPerSheet = cap })
            .Frames.Count.ShouldBe(cap);
    }

    /// <summary>
    /// The cap counts <em>pictures</em>, wherever they stand: a sheet of shapes costs no decode, and a
    /// picture inside an <c>xdr:grpSp</c> costs the one an anchored picture does (RE-1857).
    /// </summary>
    [Fact]
    public void The_image_cap_counts_pictures_and_not_every_anchor()
    {
        string shape = Anchor(
            "oneCellAnchor",
            From(0, 0, 0, 0) + Ext(1, 1)
            + """<xdr:sp><xdr:nvSpPr><xdr:cNvPr id="2" name="S"/><xdr:cNvSpPr/></xdr:nvSpPr></xdr:sp>""");
        string group = Anchor(
            "oneCellAnchor",
            From(0, 0, 0, 0) + Ext(1, 1)
            + """<xdr:grpSp><xdr:nvGrpSpPr><xdr:cNvPr id="3" name="G"/></xdr:nvGrpSpPr>"""
            + """<xdr:pic><xdr:nvPicPr><xdr:cNvPr id="4" name="M"/></xdr:nvPicPr>"""
            + """<xdr:blipFill><a:blip r:embed="rId1"/></xdr:blipFill></xdr:pic></xdr:grpSp>""");
        string sheet = Root(shape + group + PictureAnchor());

        Read(sheet, ResourceLimits.Defaults with { MaxImagesPerSheet = 2 }).Frames.Count.ShouldBe(3);
        Should.Throw<ResourceLimitException>(() => Read(sheet, ResourceLimits.Defaults with { MaxImagesPerSheet = 1 }))
            .Kind.ShouldBe(LimitKind.ImagesPerSheet);
    }

    /// <summary>A hidden picture still counts: @hidden is a display property, not a decode saved.</summary>
    [Fact]
    public void A_hidden_picture_counts_against_the_image_cap()
    {
        string hidden = Anchor(
            "oneCellAnchor",
            From(0, 0, 0, 0) + Ext(1, 1)
            + """<xdr:pic><xdr:nvPicPr><xdr:cNvPr id="2" name="P" hidden="1"/></xdr:nvPicPr>"""
            + """<xdr:blipFill><a:blip r:embed="rId1"/></xdr:blipFill></xdr:pic>""");

        Should.Throw<ResourceLimitException>(
                () => Read(Root(hidden + hidden), ResourceLimits.Defaults with { MaxImagesPerSheet = 1 }))
            .Kind.ShouldBe(LimitKind.ImagesPerSheet);
    }

    /// <summary>What an <c>xdr:cNvPr</c> holds, and whether the frame is a link by it (FS-03 §15.3).</summary>
    [Theory]
    [InlineData("""<a:hlinkClick r:id="rId9"/>""", true)]
    [InlineData("""<a:extLst/><a:hlinkClick r:id="rId9" tooltip="x"/>""", true)]
    [InlineData("""<a:hlinkClick r:id=""/>""", false)]
    [InlineData("<a:hlinkClick/>", false)]
    [InlineData("""<a:hlinkHover r:id="rId9"/>""", false)]
    [InlineData("""<a:extLst><a:ext><a:hlinkClick r:id="rId9"/></a:ext></a:extLst>""", false)]
    [InlineData("", false)]
    public void A_picture_and_every_kind_of_shape_say_whether_they_are_a_link(string properties, bool linked)
    {
        string own = $"""<xdr:cNvPr id="2" name="N">{properties}</xdr:cNvPr>""";
        string[] contents =
        [
            $"<xdr:pic><xdr:nvPicPr>{own}<xdr:cNvPicPr/></xdr:nvPicPr><xdr:blipFill><a:blip/></xdr:blipFill></xdr:pic>",
            $"<xdr:sp><xdr:nvSpPr>{own}<xdr:cNvSpPr/></xdr:nvSpPr></xdr:sp>",
            $"""<xdr:sp><xdr:nvSpPr>{own}<xdr:cNvSpPr txBox="1"/></xdr:nvSpPr></xdr:sp>""",
            $"<xdr:cxnSp><xdr:nvCxnSpPr>{own}<xdr:cNvCxnSpPr/></xdr:nvCxnSpPr></xdr:cxnSp>",
            $"<xdr:grpSp><xdr:nvGrpSpPr>{own}<xdr:cNvGrpSpPr/></xdr:nvGrpSpPr></xdr:grpSp>",
        ];

        foreach (string content in contents)
        {
            Read(Root(Anchor("oneCellAnchor", From(0, 0, 0, 0) + Ext(1, 1) + content)))
                .Frames.ShouldHaveSingleItem().Linked.ShouldBe(linked, content);

            // The same content in a group: the member is the link, and the group is not.
            DrawingFrame group = Read(Root(Anchor(
                    "oneCellAnchor",
                    From(0, 0, 0, 0) + Ext(1, 1)
                    + $"""<xdr:grpSp><xdr:nvGrpSpPr><xdr:cNvPr id="9" name="G"/></xdr:nvGrpSpPr>{content}</xdr:grpSp>""")))
                .Frames.ShouldHaveSingleItem();
            group.Linked.ShouldBeFalse(content);
            group.Content.ShouldBeOfType<GroupContent>().Members.ShouldHaveSingleItem().Linked.ShouldBe(linked, content);
        }
    }

    [Fact]
    public void A_link_in_the_text_of_a_shape_does_not_make_the_shape_one()
    {
        // FS-19 OPEN-52 has that one.
        Read(Root(Anchor(
                "oneCellAnchor",
                From(0, 0, 0, 0) + Ext(1, 1)
                + """<xdr:sp><xdr:nvSpPr><xdr:cNvPr id="2" name="N"/><xdr:cNvSpPr/></xdr:nvSpPr><xdr:txBody><a:bodyPr/><a:p><a:r>"""
                + """<a:rPr><a:hlinkClick r:id="rId9"/></a:rPr><a:t>x</a:t></a:r></a:p></xdr:txBody></xdr:sp>""")))
            .Frames.ShouldHaveSingleItem().Linked.ShouldBeFalse();
    }

    /// <summary>One anchored picture over the resolvable relationship, for the cap assertions.</summary>
    private static string PictureAnchor() => Anchor(
        "oneCellAnchor",
        From(0, 0, 0, 0) + Ext(1, 1)
        + """<xdr:pic><xdr:nvPicPr><xdr:cNvPr id="2" name="P"/></xdr:nvPicPr>"""
        + """<xdr:blipFill><a:blip r:embed="rId1"/></xdr:blipFill></xdr:pic>""");

    /// <summary>
    /// A graphic frame's <c>a:graphicData/@uri</c> decides what it holds, and only a chart's
    /// relationship is followed.
    /// </summary>
    /// <remarks>
    /// The SmartArt row carries an <c>r:id</c> too, and it must not become a chart part name: the
    /// <c>@uri</c> is the discriminator and the relationship is read only after it has answered.
    /// </remarks>
    [Theory]
    [InlineData(Chart, GraphicFrameContent.Chart, "xl/charts/chart1.xml")]
    [InlineData(Diagram, GraphicFrameContent.SmartArt, null)]
    [InlineData("http://example.invalid/table", GraphicFrameContent.Other, null)]
    public void A_graphic_frames_uri_decides_what_it_holds(
        string uri,
        GraphicFrameContent content,
        string? chartPart)
    {
        DrawingFrame frame = Read(Root(Anchor(
                "oneCellAnchor",
                From(0, 0, 0, 0) + Ext(1, 1)
                + """<xdr:graphicFrame><xdr:nvGraphicFramePr><xdr:cNvPr id="2" name="G"/></xdr:nvGraphicFramePr>"""
                + $"""<a:graphic><a:graphicData uri="{uri}"><c:chart xmlns:c="{Chart}" r:id="rId2"/></a:graphicData></a:graphic></xdr:graphicFrame>""")))
            .Frames.ShouldHaveSingleItem();

        frame.Kind.ShouldBe(DrawingFrameKind.GraphicFrame);
        frame.Graphic.ShouldBe(content);
        frame.ChartPartName.ShouldBe(chartPart);
    }

    /// <summary>
    /// The <c>a:ext</c> a shape's own <c>a:xfrm</c> carries is not the anchor's <c>xdr:ext</c>,
    /// and neither is a nested one.
    /// </summary>
    /// <remarks>
    /// This is the mistake a name-only dispatch makes: <c>ext</c>, <c>off</c>, <c>col</c> and
    /// <c>row</c> all exist in the DrawingML namespace too, and a shape transform is present in
    /// every real drawing. The anchor below states <b>no</b> <c>xdr:ext</c> at all, so a reader
    /// that read the <c>a:ext</c> would produce a rectangle instead of none.
    /// </remarks>
    [Fact]
    public void A_shapes_own_transform_is_not_the_anchors_extent()
    {
        DrawingFrame frame = Read(Root(Anchor(
                "oneCellAnchor",
                From(1, 0, 1, 0)
                + """<xdr:sp><xdr:nvSpPr><xdr:cNvPr id="2" name="S"/></xdr:nvSpPr>"""
                + """<xdr:spPr><a:xfrm><a:off x="111111" y="222222"/><a:ext cx="333333" cy="444444"/></a:xfrm>"""
                + """<a:prstGeom prst="rect"><a:avLst/></a:prstGeom></xdr:spPr></xdr:sp>""")))
            .Frames.ShouldHaveSingleItem();

        frame.Anchor.Extent.ShouldBeNull();
        frame.Anchor.Position.ShouldBeNull();
        frame.Anchor.From.ShouldBe(new DrawingAnchorCell(Col1: 2, ColOffsetEmu: 0, Row1: 2, RowOffsetEmu: 0));
    }

    /// <summary>
    /// A coordinate outside its lexical space is W2010 and the schema default, not a dropped frame.
    /// </summary>
    /// <remarks>
    /// Three of them in one anchor, each a different shape of wrong: a <c>col</c> that is not a
    /// number, a <c>colOff</c> past <see cref="long"/>, and a <c>cx</c> with a sign the type does
    /// not admit. The frame survives all three with the rest of its anchor intact, which is what
    /// "default used" means here.
    /// </remarks>
    [Fact]
    public void A_coordinate_outside_its_lexical_space_is_reported_and_defaulted()
    {
        ReadResult read = Read(Root(Anchor(
            "oneCellAnchor",
            """<xdr:from><xdr:col>two</xdr:col><xdr:colOff>99999999999999999999</xdr:colOff>"""
            + """<xdr:row>6</xdr:row><xdr:rowOff>50</xdr:rowOff></xdr:from>"""
            + """<xdr:ext cx="1 000" cy="7000"/><xdr:sp/>""")));

        DrawingFrame frame = read.Frames.ShouldHaveSingleItem();
        frame.Anchor.From.ShouldBe(new DrawingAnchorCell(Col1: 1, ColOffsetEmu: 0, Row1: 7, RowOffsetEmu: 50));
        frame.Anchor.Extent.ShouldBe(new EmuVector(0, 7_000));

        IReadOnlyList<ReportWarning> raised = [.. read.Warnings.Where(static warning =>
            string.Equals(warning.Code, ParseWarnings.UnknownEnumValue, StringComparison.Ordinal))];

        raised.Count.ShouldBe(3);

        // And WHERE each points. Counting them alone would pass just as happily with a null
        // location, which FS-09 section 6 sorts ahead of every located entry in the run — so a
        // reader that knows which part it is reading and does not say so publishes an unplaceable
        // warning at the top of the report. Every other part reader in this assembly locates at
        // ForObject(null, partName); this asserts that this one is not the exception.
        foreach (ReportWarning warning in raised)
        {
            warning.Location.ShouldNotBeNull().ShouldBe(Where);
        }
    }

    /// <summary>
    /// A negative <c>xdr:colOff</c> is inside <c>ST_Coordinate</c>'s lexical space and is carried
    /// as written, unreported.
    /// </summary>
    [Fact]
    public void A_negative_offset_is_carried_rather_than_refused()
    {
        ReadResult read = Read(Root(Anchor(
            "oneCellAnchor",
            From(2, -9_525, 2, -19_050) + Ext(1, 1) + "<xdr:sp/>")));

        read.Frames.ShouldHaveSingleItem()
            .Anchor.From.ShouldBe(new DrawingAnchorCell(Col1: 3, ColOffsetEmu: -9_525, Row1: 3, RowOffsetEmu: -19_050));
        read.Warnings.ShouldBeEmpty();
    }

    /// <summary>
    /// An index whose 1-based numeral an <see cref="int"/> cannot hold saturates rather than
    /// wrapping to a negative one.
    /// </summary>
    /// <remarks>
    /// <c>ST_ColID</c> is an <c>xsd:int</c>, so <c>2147483647</c> is inside its lexical space and is
    /// read without a W2010 — and the model's indices are 1-based, so the value carried is that plus
    /// one, which an <see cref="int"/> does not hold. The corner is far past the addressable grid
    /// either way and FS-03 §14's clamp is what answers it; what this holds is
    /// <see cref="DrawingAnchorCell"/>'s own contract, which a wrapped
    /// <see cref="int.MinValue"/> would publish a value outside of.
    /// </remarks>
    [Fact]
    public void An_index_at_the_top_of_its_type_saturates_rather_than_wrapping()
    {
        ReadResult read = Read(Root(Anchor(
            "oneCellAnchor",
            """<xdr:from><xdr:col>2147483647</xdr:col><xdr:colOff>0</xdr:colOff>"""
            + """<xdr:row>2147483647</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from>"""
            + Ext(1, 1)
            + "<xdr:sp/>")));

        DrawingAnchorCell from = read.Frames.ShouldHaveSingleItem().Anchor.From!.Value;
        from.Col1.ShouldBe(int.MaxValue);
        from.Row1.ShouldBe(int.MaxValue);
        read.Warnings.ShouldBeEmpty();
    }

    /// <summary>
    /// FS-01 §2.3's filter reaches this part too: an <c>mc:AlternateContent</c> whose
    /// <c>mc:Choice</c> requires a namespace outside §2.3's set falls to the <c>mc:Fallback</c>.
    /// </summary>
    /// <remarks>
    /// The two branches anchor the frame in different columns, so which one was taken is visible in
    /// the answer rather than only in the frame count.
    /// </remarks>
    [Fact]
    public void Markup_compatibility_is_resolved_before_this_pass_sees_the_part()
    {
        ReadResult read = Read(
            $"""<xdr:wsDr xmlns:xdr="{Xdr}" xmlns:a="{A}" xmlns:r="{R}" xmlns:mc="{Mc}" xmlns:x="http://example.invalid/future">"""
            + """<mc:AlternateContent><mc:Choice Requires="x">"""
            + Anchor("oneCellAnchor", From(20, 0, 20, 0) + Ext(1, 1) + Shape("Choice"))
            + """</mc:Choice><mc:Fallback>"""
            + Anchor("oneCellAnchor", From(3, 0, 3, 0) + Ext(1, 1) + Shape("Fallback"))
            + """</mc:Fallback></mc:AlternateContent></xdr:wsDr>""");

        DrawingFrame frame = read.Frames.ShouldHaveSingleItem();
        frame.Name.ShouldBe("Fallback");
        frame.Anchor.From!.Value.Col1.ShouldBe(4);
    }

    /// <summary>
    /// Elements this pass does not know are consumed whole rather than stepped into — an anchor
    /// nested inside one is not read as a frame.
    /// </summary>
    /// <remarks>
    /// The wrapper is in a namespace §2.3 says to ignore, and it holds an anchor that would move
    /// the answer if it were read. The sibling anchor outside it is what proves the pass did not
    /// simply stop.
    /// </remarks>
    [Fact]
    public void An_anchor_inside_markup_this_pass_does_not_read_is_not_a_frame()
    {
        ReadResult read = Read(
            $"""<xdr:wsDr xmlns:xdr="{Xdr}" xmlns:a="{A}" xmlns:r="{R}" xmlns:z="http://example.invalid/ext">"""
            + "<z:wrapper>"
            + Anchor("oneCellAnchor", From(30, 0, 30, 0) + Ext(1, 1) + Shape("Buried"))
            + "</z:wrapper>"
            + Anchor("oneCellAnchor", From(1, 0, 1, 0) + Ext(1, 1) + Shape("Real"))
            + "</xdr:wsDr>");

        read.Frames.ShouldHaveSingleItem().Name.ShouldBe("Real");
    }

    /// <summary>Document order is the output order.</summary>
    [Fact]
    public void The_frames_come_out_in_the_order_the_part_writes_them()
    {
        ReadResult read = Read(Root(string.Concat(
            Enumerable.Range(0, 5).Select(index =>
                Anchor("oneCellAnchor", From(index, 0, index, 0) + Ext(1, 1) + Shape($"F{index}"))))));

        read.Frames.Select(static frame => frame.Name).ShouldBe(["F0", "F1", "F2", "F3", "F4"]);
        read.Frames.Select(static frame => frame.Anchor.From!.Value.Col1).ShouldBe([1, 2, 3, 4, 5]);
    }

    /// <summary>Every argument is guarded, and a sheet with no drawing relationship reads nothing.</summary>
    [Fact]
    public void Every_argument_is_guarded()
    {
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        ReportBuilder report = Builder();
        using var reader = XmlReader.Create(new MemoryStream(Encoding.UTF8.GetBytes(Root(string.Empty))));

        Should.Throw<ArgumentNullException>(() => DrawingReader.Parse(null!, report, Where, SheetName, governor, Resolve));
        Should.Throw<ArgumentNullException>(() => DrawingReader.Parse(reader, null!, Where, SheetName, governor, Resolve));
        Should.Throw<ArgumentNullException>(() => DrawingReader.Parse(reader, report, null!, SheetName, governor, Resolve));
        Should.Throw<ArgumentNullException>(() => DrawingReader.Parse(reader, report, Where, null!, governor, Resolve));
        Should.Throw<ArgumentException>(() => DrawingReader.Parse(reader, report, Where, string.Empty, governor, Resolve));
        Should.Throw<ArgumentNullException>(() => DrawingReader.Parse(reader, report, Where, SheetName, null!, Resolve));
        Should.Throw<ArgumentNullException>(() => DrawingReader.Parse(reader, report, Where, SheetName, governor, null!));
    }

    private static string? Resolve(string relationshipId) => relationshipId switch
    {
        "rId1" => "xl/media/image1.png",
        "rId2" => "xl/charts/chart1.xml",
        _ => null,
    };

    private static ReportBuilder Builder() => new(ParseWarnings.Messages);

    /// <summary>The part these tests read, named once so the reader and the location agree.</summary>
    private const string DrawingPartName = "xl/drawings/drawing1.xml";

    /// <summary>
    /// The sheet the drawing hangs off. Read by exactly one thing in this reader — W8105's
    /// message, FS-12 §11 item 1 — so every other assertion here is blind to its value, and it is
    /// spelled once rather than repeated per call.
    /// </summary>
    private const string SheetName = "Sheet1";

    /// <summary>
    /// Where this reader's warnings point: the drawing part itself, built the way the eight other
    /// part readers in the assembly build theirs (<c>ForObject(null, partName)</c>).
    /// </summary>
    private static ReportLocation Where => ReportLocation.ForObject(null, DrawingPartName);

    private static string Root(string body) =>
        $"""<xdr:wsDr xmlns:xdr="{Xdr}" xmlns:a="{A}" xmlns:r="{R}">{body}</xdr:wsDr>""";

    private static string Anchor(string element, string body) =>
        $"<xdr:{element}>{body}<xdr:clientData/></xdr:{element}>";

    private static string From(int column0, long columnOffset, int row0, long rowOffset) =>
        Corner("from", column0, columnOffset, row0, rowOffset);

    private static string To(int column0, long columnOffset, int row0, long rowOffset) =>
        Corner("to", column0, columnOffset, row0, rowOffset);

    private static string Corner(string element, int column0, long columnOffset, int row0, long rowOffset) =>
        $"<xdr:{element}><xdr:col>{column0}</xdr:col><xdr:colOff>{columnOffset}</xdr:colOff>"
        + $"<xdr:row>{row0}</xdr:row><xdr:rowOff>{rowOffset}</xdr:rowOff></xdr:{element}>";

    private static string Ext(long cx, long cy) => $"""<xdr:ext cx="{cx}" cy="{cy}"/>""";

    private static string Pos(long x, long y) => $"""<xdr:pos x="{x}" y="{y}"/>""";

    private static string Shape(string name) =>
        $"""<xdr:sp><xdr:nvSpPr><xdr:cNvPr id="2" name="{name}"/><xdr:cNvSpPr/></xdr:nvSpPr></xdr:sp>""";

    /// <summary>
    /// Reads one part's markup through the hardened reader and the §2.3 filter — the two the stage
    /// really applies.
    /// </summary>
    private static ReadResult Read(string body, ResourceLimits? limits = null, ResolvedTheme? theme = null)
    {
        using var governor = new ResourceGovernor(limits ?? ResourceLimits.Defaults, CancellationToken.None);
        using var bytes = new MemoryStream(Encoding.UTF8.GetBytes(body));

        ReportBuilder report = Builder();
        using XmlReader hardened = GuardedXml.CreateReader(bytes, governor, DrawingPartName);
        using XmlReader reader = AlternateContent.CreateReader(hardened, report, DrawingPartName);

        IReadOnlyList<DrawingFrame> frames = DrawingReader.Parse(reader, report, Where, SheetName, governor, Resolve, theme);
        return new ReadResult(frames, GraphRun.Seal(report).Warnings);
    }

    private sealed record ReadResult(
        IReadOnlyList<DrawingFrame> Frames,
        IReadOnlyList<ReportWarning> Warnings);
}
