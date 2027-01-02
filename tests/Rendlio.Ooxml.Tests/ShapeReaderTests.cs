using System.Text;
using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The DrawingML half of <see cref="DrawingReader"/> — FS-19 §1's list, read out of one
/// <c>xl/drawings/drawingN.xml</c>: geometry, transforms, fills, lines, effect flags, the style
/// matrix, text bodies, groups and <c>xdr:clientData/@fPrintsWithSheet</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Through the hardened reader and the §2.3 filter</b>, exactly as <see cref="DrawingReaderTests"/>
/// does and for the same reason: a row measured on a bare <see cref="XmlReader"/> would be measured
/// on markup the engine would have refused.
/// </para>
/// <para>
/// <b>What these rows are and what the fixtures are.</b> The five committed workbooks of
/// <c>spec/fixtures/LAY/</c> carry the constructs a real producer writes, and their frames are
/// asserted against their own declarations on the layout side. These rows are the shapes a fixture
/// cannot carry without becoming a second fixture: markup outside an attribute's lexical space, a
/// body of ten thousand runs, a theme with no <c>a:fmtScheme</c>, a group nested three deep, and
/// every "the element states none" arm that a workbook Excel would open cannot reach.
/// </para>
/// </remarks>
public sealed class ShapeReaderTests
{
    private const string Xdr = "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>
    /// <c>a:prstGeom</c>'s name and its <c>a:avLst</c> entries arrive as written, unevaluated
    /// (FS-19 §2.1).
    /// </summary>
    /// <remarks>
    /// No preset has the name and one adjust names a guide no preset defines:
    /// both are kept. §2.1's table is <c>spec/drawing/preset-geometries.json</c>'s, which RE-1162
    /// phase 3 transcribes, and §2.3 rule 2 makes which overrides survive the evaluator's question
    /// — a reader that pre-judged either would be holding half of a rule it does not own.
    /// </remarks>
    [Fact]
    public void A_preset_geometry_keeps_its_name_and_every_adjust_as_written()
    {
        ReadResult read = Read(Root(Anchor(Shape(
            "Odd",
            spPr: """<a:prstGeom prst="notAPresetAtAll"><a:avLst>"""
                + """<a:gd name="adj1" fmla="val 16667"/>"""
                + """<a:gd name="noSuchGuide" fmla="*/ ss a 100000"/>"""
                + "</a:avLst></a:prstGeom>"))));

        ShapeGeometry.Preset preset = Content<ShapeContent>(read).Geometry.ShouldBeOfType<ShapeGeometry.Preset>();
        preset.Name.ShouldBe("notAPresetAtAll");
        preset.Adjustments.ShouldBe(
        [
            new GeometryGuide("adj1", "val 16667"),
            new GeometryGuide("noSuchGuide", "*/ ss a 100000"),
        ]);
        read.Warnings.ShouldBeEmpty();
    }

    /// <summary>An <c>a:prstGeom</c> with no <c>a:avLst</c> states no adjusts, and does not fail.</summary>
    [Fact]
    public void A_preset_geometry_with_no_adjust_list_states_no_adjusts()
    {
        ReadResult read = Read(Root(Anchor(Shape("Bare", spPr: """<a:prstGeom prst="rect"/>"""))));

        ShapeGeometry.Preset preset = Content<ShapeContent>(read).Geometry.ShouldBeOfType<ShapeGeometry.Preset>();
        preset.Name.ShouldBe("rect");
        preset.Adjustments.ShouldBeEmpty();
    }

    /// <summary>
    /// <c>a:custGeom</c>'s guides, text rectangle and paths arrive unevaluated, with each command's
    /// arguments in the order §2.3 states them (FS-19 §2.1, §2.3 rule 6).
    /// </summary>
    [Fact]
    public void A_custom_geometry_keeps_its_guides_its_rect_and_every_path_command()
    {
        ReadResult read = Read(Root(Anchor(Shape(
            "Custom",
            spPr: "<a:custGeom>"
                + """<a:avLst><a:gd name="adj" fmla="val 50000"/></a:avLst>"""
                + """<a:gdLst><a:gd name="x1" fmla="*/ w adj 100000"/></a:gdLst>"""
                + "<a:ahLst/><a:cxnLst/>"
                + """<a:rect l="l" t="t" r="x1" b="b"/>"""
                + """<a:pathLst><a:path w="200" h="100" fill="darken" stroke="0" extrusionOk="1">"""
                + """<a:moveTo><a:pt x="0" y="0"/></a:moveTo>"""
                + """<a:lnTo><a:pt x="x1" y="0"/></a:lnTo>"""
                + """<a:arcTo wR="10" hR="20" stAng="0" swAng="5400000"/>"""
                + """<a:cubicBezTo><a:pt x="1" y="2"/><a:pt x="3" y="4"/><a:pt x="5" y="6"/></a:cubicBezTo>"""
                + "<a:close/></a:path></a:pathLst></a:custGeom>"))));

        ShapeGeometry.Custom custom = Content<ShapeContent>(read).Geometry.ShouldBeOfType<ShapeGeometry.Custom>();
        custom.Adjustments.ShouldBe([new GeometryGuide("adj", "val 50000")]);
        custom.Guides.ShouldBe([new GeometryGuide("x1", "*/ w adj 100000")]);
        custom.TextRectangle.ShouldBe(new GeometryRectangle("l", "t", "x1", "b"));

        GeometryPath path = custom.Paths.ShouldHaveSingleItem();
        path.Width.ShouldBe(200);
        path.Height.ShouldBe(100);
        path.Fill.ShouldBe(PathFillMode.Darken);
        path.Stroke.ShouldBeFalse();
        path.ExtrusionOk.ShouldBeTrue();

        path.Commands.Select(static command => command.Kind).ShouldBe(
        [
            PathCommandKind.MoveTo,
            PathCommandKind.LineTo,
            PathCommandKind.ArcTo,
            PathCommandKind.CubicBezierTo,
            PathCommandKind.Close,
        ]);

        path.Commands[1].Arguments.ShouldBe(["x1", "0"]);
        path.Commands[2].Arguments.ShouldBe(["10", "20", "0", "5400000"]);
        path.Commands[3].Arguments.ShouldBe(["1", "2", "3", "4", "5", "6"]);
        path.Commands[4].Arguments.ShouldBeEmpty();
    }

    /// <summary>An empty <c>a:pathLst</c> is a custom geometry with no paths, not a failure.</summary>
    [Fact]
    public void A_custom_geometry_with_an_empty_path_list_states_no_paths()
    {
        ReadResult read = Read(Root(Anchor(Shape(
            "Empty",
            spPr: "<a:custGeom><a:avLst/><a:gdLst/><a:pathLst/></a:custGeom>"))));

        ShapeGeometry.Custom custom = Content<ShapeContent>(read).Geometry.ShouldBeOfType<ShapeGeometry.Custom>();
        custom.Paths.ShouldBeEmpty();
        custom.TextRectangle.ShouldBeNull();
        read.Warnings.ShouldBeEmpty();
    }

    /// <summary>
    /// <c>a:xfrm</c>'s offset, extent, rotation and both flips arrive in the markup's own units
    /// (FS-19 §3).
    /// </summary>
    [Fact]
    public void A_transform_carries_its_offset_extent_rotation_and_flips()
    {
        ReadResult read = Read(Root(Anchor(Shape(
            "Turned",
            spPr: """<a:xfrm rot="2700000" flipH="1" flipV="0">"""
                + """<a:off x="-100" y="200"/><a:ext cx="300" cy="400"/></a:xfrm>"""))));

        ShapeTransform transform = Content<ShapeContent>(read).Transform.ShouldNotBeNull();
        transform.Offset.ShouldBe(new EmuVector(-100, 200));
        transform.Extent.ShouldBe(new EmuVector(300, 400));
        transform.Rotation.ShouldBe(2_700_000);
        transform.FlipHorizontal.ShouldBe(true);
        transform.FlipVertical.ShouldBe(false);
        transform.ChildOffset.ShouldBeNull();
        transform.ChildExtent.ShouldBeNull();
    }

    /// <summary>
    /// A rotation the file did not state is <see langword="null"/> rather than zero — the
    /// distinction FS-19 §3's <b>OPEN-2</b> composition rule fires on.
    /// </summary>
    [Fact]
    public void A_transform_that_states_no_rotation_states_null_rather_than_zero()
    {
        ReadResult read = Read(Root(Anchor(Shape(
            "Level",
            spPr: """<a:xfrm><a:off x="0" y="0"/><a:ext cx="1" cy="1"/></a:xfrm>"""))));

        ShapeTransform transform = Content<ShapeContent>(read).Transform.ShouldNotBeNull();
        transform.Rotation.ShouldBeNull();
        transform.FlipHorizontal.ShouldBeNull();
        transform.FlipVertical.ShouldBeNull();
    }

    /// <summary>Each of <c>EG_FillProperties</c>' six elements reaches its own record (FS-19 §4).</summary>
    [Fact]
    public void Every_fill_element_reaches_its_own_record()
    {
        Fill("""<a:noFill/>""").ShouldBeOfType<ShapeFill.NoFill>();
        Fill("""<a:grpFill/>""").ShouldBeOfType<ShapeFill.Group>();
        Fill("""<a:solidFill><a:srgbClr val="4472C4"/></a:solidFill>""")
            .ShouldBeOfType<ShapeFill.Solid>()
            .Color.ShouldNotBeNull().Color.ShouldBe(Rgba.FromRgb(0x44_72C4u));

        ShapeFill.Pattern pattern = Fill(
            """<a:pattFill prst="pct50"><a:fgClr><a:srgbClr val="000000"/></a:fgClr>"""
            + """<a:bgClr><a:srgbClr val="FFFFFF"/></a:bgClr></a:pattFill>""")
            .ShouldBeOfType<ShapeFill.Pattern>();
        pattern.Preset.ShouldBe("pct50");
        pattern.Foreground.ShouldNotBeNull().Color.ShouldBe(Rgba.Black);
        pattern.Background.ShouldNotBeNull().Color.ShouldBe(Rgba.White);

        ShapeFill.Blip blip = Fill(
            $"""<a:blipFill><a:blip xmlns:r="{R}" r:embed="rId1"/><a:tile/></a:blipFill>""")
            .ShouldBeOfType<ShapeFill.Blip>();
        blip.ImagePartName.ShouldBe("xl/media/image1.png");
        blip.Mode.ShouldBe(BlipFillMode.Tile);
    }

    /// <summary>
    /// An <c>a:gradFill</c>'s stops keep document order and their own units, and its
    /// <c>EG_ShadeProperties</c> child arrives as one of the two kinds (FS-19 §4).
    /// </summary>
    [Fact]
    public void A_gradient_fill_keeps_its_stops_in_document_order_with_its_shading()
    {
        ShapeFill.Gradient linear = Fill(
            """<a:gradFill rotWithShape="0"><a:gsLst>"""
            + """<a:gs pos="100000"><a:srgbClr val="4472C4"/></a:gs>"""
            + """<a:gs pos="0"><a:srgbClr val="FFFFFF"/></a:gs>"""
            + """</a:gsLst><a:lin ang="5400000" scaled="1"/>"""
            + """<a:tileRect l="1" t="2" r="3" b="4"/></a:gradFill>""")
            .ShouldBeOfType<ShapeFill.Gradient>();

        // Document order, NOT sorted by position: a producer that wrote them out of order and one
        // that did not are different files, and §4's banding sorts where it interpolates.
        linear.Stops.Select(static stop => stop.Position).ShouldBe([100_000, 0]);
        linear.RotateWithShape.ShouldBeFalse();
        linear.TileRect.ShouldBe(new GradientRectangle(1, 2, 3, 4));

        GradientShading.Linear axis = linear.Shading.ShouldBeOfType<GradientShading.Linear>();
        axis.Angle.ShouldBe(5_400_000);
        axis.Scaled.ShouldBeTrue();

        ShapeFill.Gradient radial = Fill(
            """<a:gradFill><a:gsLst><a:gs pos="0"><a:srgbClr val="000000"/></a:gs></a:gsLst>"""
            + """<a:path path="circle"><a:fillToRect l="50000" t="50000" r="50000" b="50000"/>"""
            + "</a:path></a:gradFill>")
            .ShouldBeOfType<ShapeFill.Gradient>();

        GradientShading.Path outward = radial.Shading.ShouldBeOfType<GradientShading.Path>();
        outward.Kind.ShouldBe("circle");
        outward.FillToRect.ShouldBe(new GradientRectangle(50_000, 50_000, 50_000, 50_000));

        // An absent rotWithShape reads as true (FS-19 OPEN-39 (b)): the schema states no default.
        radial.RotateWithShape.ShouldBeTrue();
    }

    /// <summary>
    /// <c>a:alpha</c> lands in <see cref="Rgba.A"/>, and a transform that states no value is recorded
    /// (FS-19 §4).
    /// </summary>
    [Fact]
    public void An_alpha_transform_lands_in_the_colours_alpha_byte()
    {
        ShapeFill.Solid half = Fill("""<a:solidFill><a:srgbClr val="4472C4"><a:alpha val="50000"/></a:srgbClr></a:solidFill>""")
            .ShouldBeOfType<ShapeFill.Solid>();

        // 255 x 50000 / 100000, rounded half away from zero.
        half.Color.ShouldNotBeNull().Color.A.ShouldBe((byte)128);
        half.Color.ShouldNotBeNull().Color.ToOpaque().ShouldBe(Rgba.FromRgb(0x44_72C4u));
        half.Color.ShouldNotBeNull().DroppedTransforms.ShouldBeEmpty();

        ShapeFill.Solid saturated = Fill(
            """<a:solidFill><a:srgbClr val="4472C4"><a:satMod/><a:lumMod/></a:srgbClr></a:solidFill>""")
            .ShouldBeOfType<ShapeFill.Solid>();

        // The names are recorded so the front that PAINTS this colour records the deviation (FS-00 §3 R2).
        saturated.Color.ShouldNotBeNull().Color.ShouldBe(Rgba.FromRgb(0x44_72C4u));
        saturated.Color.ShouldNotBeNull().DroppedTransforms.ShouldBe(["satMod", "lumMod"]);
    }

    /// <summary>
    /// An <c>a:schemeClr</c> naming a colour-scheme slot resolves through the theme (FS-19 §4).
    /// </summary>
    [Fact]
    public void A_scheme_colour_resolves_through_the_themes_slot_of_the_same_name()
    {
        ReadResult read = Read(
            Root(Anchor(Shape("Themed", spPr: """<a:solidFill><a:schemeClr val="accent1"/></a:solidFill>"""))),
            Theme());

        Content<ShapeContent>(read).Fill
            .ShouldBeOfType<ShapeFill.Solid>()
            .Color.ShouldNotBeNull().Color.ShouldBe(Accent1);
        read.Warnings.ShouldBeEmpty();
    }

    /// <summary>
    /// <c>bg1</c>, <c>tx1</c>, <c>bg2</c> and <c>tx2</c> are the theme's <c>lt1</c>, <c>dk1</c>, <c>lt2</c>
    /// and <c>dk2</c>, and a <c>phClr</c> that no style reference fills is <c>dk1</c> too — as Excel paints
    /// them (FS-19 §4).
    /// </summary>
    [Theory]
    [InlineData("bg1", ThemeColorSlot.Light1)]
    [InlineData("tx1", ThemeColorSlot.Dark1)]
    [InlineData("bg2", ThemeColorSlot.Light2)]
    [InlineData("tx2", ThemeColorSlot.Dark2)]
    [InlineData("phClr", ThemeColorSlot.Dark1)]
    public void Text_and_background_are_the_themes_dark_and_light_colours(string value, ThemeColorSlot slot)
    {
        var slots = new Rgba?[ResolvedTheme.SlotCount];
        for (int at = 0; at < slots.Length; at++)
        {
            slots[at] = Rgba.FromRgb((uint)(0x10_2030 + at));
        }

        ReadResult read = Read(
            Root(Anchor(Shape("Named", spPr: $"""<a:solidFill><a:schemeClr val="{value}"/></a:solidFill>"""))),
            new ResolvedTheme(slots, null, null));

        Content<ShapeContent>(read).Fill.ShouldBeOfType<ShapeFill.Solid>()
            .Color.ShouldNotBeNull().Color.ShouldBe(slots[(int)slot].ShouldNotBeNull());
        read.Warnings.ShouldBeEmpty();
    }

    /// <summary>A name outside <c>ST_SchemeColorVal</c> contributes no colour and says so (FS-19 §4).</summary>
    [Fact]
    public void A_scheme_colour_of_no_known_name_contributes_none_and_reports_it()
    {
        ReadResult read = Read(
            Root(Anchor(Shape("Unknown", spPr: """<a:solidFill><a:schemeClr val="accent7"/></a:solidFill>"""))),
            Theme());

        // The solid fill is still a solid fill — the element WAS there — and it carries NO colour.
        Content<ShapeContent>(read).Fill.ShouldBeOfType<ShapeFill.Solid>().Color.ShouldBeNull();
        read.Warnings.Select(static warning => warning.Code).ShouldBe(["W2002"]);
    }

    /// <summary>
    /// An <c>a:schemeClr</c> naming a slot the theme leaves unset reaches the same answer — the
    /// mapping resolved and the theme had nothing there (FS-19 §4).
    /// </summary>
    [Fact]
    public void A_scheme_colour_naming_an_undeclared_slot_contributes_none_and_reports_it()
    {
        ReadResult read = Read(
            Root(Anchor(Shape("Unset", spPr: """<a:solidFill><a:schemeClr val="accent6"/></a:solidFill>"""))),
            Theme());

        // The fixture theme declares accent1 and lt1 and nothing else, so accent6 is a slot this
        // theme leaves unset — a different route to the same null, and one a real workbook reaches.
        Content<ShapeContent>(read).Fill.ShouldBeOfType<ShapeFill.Solid>().Color.ShouldBeNull();
        read.Warnings.Select(static warning => warning.Code).ShouldBe(["W2002"]);
    }

    /// <summary>
    /// A gradient stop whose colour names nothing keeps its position and carries no colour — the
    /// second site of the same rule (FS-19 §4).
    /// </summary>
    [Fact]
    public void A_gradient_stop_whose_colour_names_nothing_carries_none()
    {
        ShapeFill.Gradient gradient = Fill(
            """<a:gradFill><a:gsLst>"""
            + """<a:gs pos="0"><a:srgbClr val="FFFFFF"/></a:gs>"""
            + """<a:gs pos="100000"><a:prstClr val="nobodysBlue"/></a:gs>"""
            + "</a:gsLst></a:gradFill>")
            .ShouldBeOfType<ShapeFill.Gradient>();

        gradient.Stops.Select(static stop => stop.Position).ShouldBe([0, 100_000]);
        gradient.Stops[0].Color.ShouldNotBeNull().Color.ShouldBe(Rgba.White);

        // A substituted black here would be a band the file never asked for, at a position it did.
        gradient.Stops[1].Color.ShouldBeNull();
    }

    /// <summary>
    /// A frame that states <b>no fill element</b>, one that states <c>a:noFill</c>, and one that
    /// states <c>a:solidFill</c> over an unresolvable colour are three different records.
    /// </summary>
    /// <remarks>
    /// The distinction is what FS-19 §4's table is stated over: the first defers to the style
    /// matrix, the second paints nothing and reports nothing, and only the third owes a W2002. A
    /// model that collapsed any two of them would make one of those three rows unreachable.
    /// </remarks>
    [Fact]
    public void An_absent_fill_a_no_fill_and_an_unresolvable_colour_are_three_records()
    {
        ReadResult read = Read(Root(
            Anchor(Shape("Absent", spPr: """<a:prstGeom prst="rect"/>""")) +
            Anchor(Shape("Nothing", spPr: "<a:noFill/>")) +
            Anchor(Shape("Unresolvable", spPr: """<a:solidFill><a:prstClr val="nobodysBlue"/></a:solidFill>"""))));

        Content<ShapeContent>(read, 0).Fill.ShouldBeNull();
        Content<ShapeContent>(read, 1).Fill.ShouldBeOfType<ShapeFill.NoFill>();
        Content<ShapeContent>(read, 2).Fill.ShouldBeOfType<ShapeFill.Solid>().Color.ShouldBeNull();

        // Exactly one of the three owes a report entry, and it is the third.
        read.Warnings.Select(static warning => warning.Code).ShouldBe(["W2002"]);
    }

    /// <summary>
    /// Shares of light, a hue with its saturation and luminance, and a name are colours like any other, each
    /// the one Excel paints (FS-01 §6.7.2).
    /// </summary>
    [Theory]
    [InlineData("""<a:scrgbClr r="50000" g="50000" b="50000"/>""", "BCBCBC")]
    [InlineData("""<a:hslClr hue="13000000" sat="30000" lum="70000"/>""", "9CADC9")]
    [InlineData("""<a:prstClr val="cornflowerBlue"/>""", "6495ED")]
    [InlineData("""<a:prstClr val="dkSlateGrey"/>""", "2F4F4F")]
    [InlineData("""<a:prstClr val="medVioletRed"/>""", "C71585")]
    [InlineData("""<a:prstClr val="ltGoldenrodYellow"/>""", "FAFAD2")]
    [InlineData("""<a:prstClr val="grey"/>""", "808080")]
    [InlineData("""<a:prstClr val="lime"/>""", "00FF00")]
    public void Every_other_way_to_state_a_colour_is_read(string colour, string expected)
    {
        ReadResult read = Read(Root(Anchor(Shape("Stated", spPr: $"<a:solidFill>{colour}</a:solidFill>"))));

        Rgba.TryParseRgb(expected, out Rgba excel).ShouldBeTrue();
        Content<ShapeContent>(read).Fill.ShouldBeOfType<ShapeFill.Solid>()
            .Color.ShouldNotBeNull().Color.ShouldBe(excel);
        read.Warnings.ShouldBeEmpty();
    }

    /// <summary>A value outside a colour's own type names no colour, and none is made up (FS-01 §6.7 rule 2).</summary>
    [Theory]
    [InlineData("""<a:scrgbClr r="50000" g="50000"/>""")]
    [InlineData("""<a:hslClr hue="blue" sat="50000" lum="50000"/>""")]
    [InlineData("""<a:prstClr val="nobodysBlue"/>""")]
    [InlineData("""<a:prstClr val="ActiveCaption"/>""")]
    [InlineData("<a:prstClr/>")]
    public void A_colour_that_names_nothing_contributes_none_and_reports_it(string colour)
    {
        ReadResult read = Read(Root(Anchor(Shape("Unnamed", spPr: $"<a:solidFill>{colour}</a:solidFill>"))));

        Content<ShapeContent>(read).Fill.ShouldBeOfType<ShapeFill.Solid>().Color.ShouldBeNull();
        read.Warnings.Select(static warning => warning.Code).ShouldBe(["W2002"]);
    }

    /// <summary>
    /// A style reference with <c>@idx</c> 0 addresses no style, so a colour in it that names nothing is no
    /// warning. Excel writes three such references on every text box it inserts.
    /// </summary>
    [Fact]
    public void A_colour_nobody_spends_is_not_reported()
    {
        const string unspent = """<a:prstClr val="nobodysBlue"/>""";
        ReadResult read = Read(Root(Anchor(Shape(
            "Text Box",
            spPr: """<a:prstGeom prst="rect"/>""",
            style: $"""<xdr:style><a:lnRef idx="0">{unspent}</a:lnRef><a:fillRef idx="0">{unspent}</a:fillRef>"""
                + $"""<a:effectRef idx="0">{unspent}</a:effectRef><a:fontRef idx="minor"/></xdr:style>"""))));

        read.Warnings.ShouldBeEmpty();
        Content<ShapeContent>(read).StyleReferences.ShouldNotBeNull().Fill.ShouldBe(new StyleReference(0, null));
    }

    /// <summary>An <c>a:sysClr</c> resolves through FS-01 §6.7.2's pinned table.</summary>
    [Fact]
    public void A_system_colour_resolves_through_the_pinned_table()
    {
        ReadResult read = Read(Root(Anchor(Shape(
            "System",
            spPr: """<a:solidFill><a:sysClr val="windowText" lastClr="FF0000"/></a:solidFill>"""))));

        // @val decides and @lastClr is ignored even when it disagrees (FS-01 OPEN-6, resolved).
        Content<ShapeContent>(read).Fill
            .ShouldBeOfType<ShapeFill.Solid>()
            .Color.ShouldNotBeNull().Color.ShouldBe(Rgba.Black);
        read.Warnings.ShouldBeEmpty();
    }

    /// <summary>Every member of <c>a:ln</c> FS-19 §5's table names reaches its own member.</summary>
    [Fact]
    public void A_line_carries_its_width_cap_compound_alignment_dash_join_and_ends()
    {
        ReadResult read = Read(Root(Anchor(Shape(
            "Stroked",
            spPr: """<a:ln w="19050" cap="rnd" cmpd="dbl" algn="in">"""
                + """<a:solidFill><a:srgbClr val="1F3864"/></a:solidFill>"""
                + """<a:custDash><a:ds d="400000" sp="300000"/><a:ds d="100000" sp="300000"/></a:custDash>"""
                + """<a:miter lim="800000"/>"""
                + """<a:headEnd type="oval" w="sm" len="lg"/>"""
                + """<a:tailEnd type="triangle"/></a:ln>"""))));

        ShapeLine line = Content<ShapeContent>(read).Line.ShouldNotBeNull();
        line.Width.ShouldBe(19_050);
        line.Cap.ShouldBe(LineCap.Round);
        line.Compound.ShouldBe(LineCompound.DoubleLine);
        line.Alignment.ShouldBe(LineAlignment.Inset);
        line.Join.ShouldBe(LineJoinKind.Miter);
        line.MiterLimit.ShouldBe(800_000);

        line.Dash.ShouldBeOfType<LineDash.Custom>().Stops
            .ShouldBe([new DashStop(400_000, 300_000), new DashStop(100_000, 300_000)]);

        // The two sizes are nullable rather than defaulted: OPEN-11's probe measures exactly the
        // difference between a file that stated `med` and one that stated nothing.
        line.Head.ShouldBe(new LineEnd(LineEndType.Oval, LineEndSize.Small, LineEndSize.Large));
        line.Tail.ShouldBe(new LineEnd(LineEndType.Triangle, null, null));

        line.Fill.ShouldBeOfType<ShapeFill.Solid>().Color.ShouldNotBeNull().Color.ShouldBe(Rgba.FromRgb(0x1F_3864u));
    }

    /// <summary>
    /// <c>a:ln</c> present but empty, <c>a:ln</c> holding an <c>a:noFill</c>, and <c>a:ln</c>
    /// absent are three different answers (FS-19 §5, <b>OPEN-12</b>).
    /// </summary>
    [Fact]
    public void An_empty_line_a_no_fill_line_and_an_absent_line_are_three_answers()
    {
        ReadResult read = Read(Root(
            Anchor(Shape("Empty", spPr: "<a:ln/>")) +
            Anchor(Shape("Unstroked", spPr: "<a:ln><a:noFill/></a:ln>")) +
            Anchor(Shape("Absent", spPr: """<a:prstGeom prst="rect"/>"""))));

        ShapeLine empty = Content<ShapeContent>(read, 0).Line.ShouldNotBeNull();
        empty.ShouldBe(ShapeLine.Empty);
        empty.Width.ShouldBeNull();

        Content<ShapeContent>(read, 1).Line.ShouldNotBeNull()
            .Fill.ShouldBeOfType<ShapeFill.NoFill>();

        Content<ShapeContent>(read, 2).Line.ShouldBeNull();
    }

    /// <summary>
    /// A frame that states neither a fill element nor an <c>xdr:style</c> carries neither — which
    /// is a different fact from <c>a:noFill</c> (FS-19 §4's last row).
    /// </summary>
    [Fact]
    public void A_frame_stating_no_fill_and_no_style_carries_a_null_fill_and_null_references()
    {
        ReadResult read = Read(Root(Anchor(Shape("Plain", spPr: """<a:prstGeom prst="rect"/>"""))));

        ShapeContent content = Content<ShapeContent>(read);
        content.Fill.ShouldBeNull();
        content.StyleReferences.ShouldBeNull();
    }

    /// <summary>
    /// A frame whose only visual properties are <c>xdr:style</c> references resolves them against
    /// the theme's <c>a:fmtScheme</c>, with <c>phClr</c> substituted (FS-19 §4, §5).
    /// </summary>
    /// <remarks>
    /// The indices are <c>LAY/shapes-basic</c>'s <c>Styled Only</c> frame: <c>fillRef</c> 3 is
    /// <c>fillStyleLst[2]</c>, <c>lnRef</c> 2 is <c>lnStyleLst[1]</c>, <c>effectRef</c> 0 is no
    /// effect. Each list entry differs from its neighbours here, so an off-by-one on §4's
    /// <c>idx − 1</c> cannot pass.
    /// </remarks>
    [Fact]
    public void A_style_only_frame_resolves_its_references_with_the_placeholder_substituted()
    {
        ReadResult read = Read(
            Root(Anchor(Shape(
                "Styled Only",
                spPr: """<a:prstGeom prst="rect"/>""",
                style: StyleBlock(lineIndex: 2, fillIndex: 3, effectIndex: 0)))),
            Theme());

        ShapeContent content = Content<ShapeContent>(read);

        content.Fill.ShouldBeOfType<ShapeFill.Solid>().Color.ShouldNotBeNull().Color.ShouldBe(Accent1);
        content.Fill.ShouldBeOfType<ShapeFill.Solid>().Color.ShouldNotBeNull().IsPlaceholder.ShouldBeFalse();

        ShapeLine line = content.Line.ShouldNotBeNull();
        line.Width.ShouldBe(SecondLineWidthEmu);
        line.Fill.ShouldBeOfType<ShapeFill.Solid>().Color.ShouldNotBeNull().Color.ShouldBe(Accent1);

        // effectRef 0 resolves to no entry, and the theme's own entries are empty a:effectLst
        // elements — which §6's "non-empty" qualifier is about.
        content.Effects.ShouldBe(ShapeEffects.None);

        // The raw references survive beside the resolution: FS-19 §11's `detail` names the rule
        // that fired, and "styled through fillRef 3" is a sentence only the reference supports.
        StyleMatrixReferences references = content.StyleReferences.ShouldNotBeNull();
        references.Fill.ShouldNotBeNull().Index.ShouldBe(3);
        references.Line.ShouldNotBeNull().Index.ShouldBe(2);
        references.Effect.ShouldNotBeNull().Index.ShouldBe(0);
        references.Font.ShouldNotBeNull().Index.ShouldBe(FontCollectionIndex.Minor);
    }

    /// <summary>
    /// A theme with no <c>a:fmtScheme</c> resolves every reference to nothing, and does not throw
    /// (FS-19 §4).
    /// </summary>
    [Fact]
    public void A_theme_with_no_format_scheme_resolves_every_reference_to_nothing()
    {
        ReadResult read = Read(
            Root(Anchor(Shape(
                "Styled Only",
                spPr: """<a:prstGeom prst="rect"/>""",
                style: StyleBlock(lineIndex: 2, fillIndex: 3, effectIndex: 1)))),
            new ResolvedTheme(new Rgba?[ResolvedTheme.SlotCount], null, null));

        ShapeContent content = Content<ShapeContent>(read);
        content.Fill.ShouldBeNull();
        content.Line.ShouldBeNull();
        content.Effects.ShouldBe(ShapeEffects.None);
        content.StyleReferences.ShouldNotBeNull().Fill.ShouldNotBeNull().Index.ShouldBe(3);
    }

    /// <summary>A workbook with no theme at all parses, and resolves nothing (FS-19 §4).</summary>
    [Fact]
    public void A_workbook_with_no_theme_resolves_every_reference_to_nothing()
    {
        ReadResult read = Read(Root(Anchor(Shape(
            "Styled Only",
            spPr: """<a:prstGeom prst="rect"/>""",
            style: StyleBlock(lineIndex: 2, fillIndex: 3, effectIndex: 1)))));

        ShapeContent content = Content<ShapeContent>(read);
        content.Fill.ShouldBeNull();
        content.Line.ShouldBeNull();
    }

    /// <summary>
    /// A fill of the shape's own replaces the style's, and an <c>a:ln</c> of its own inherits what it leaves
    /// out — here the colour (FS-19 §4, §5).
    /// </summary>
    [Fact]
    public void A_stated_fill_wins_and_a_stated_line_inherits_the_styles_colour()
    {
        ReadResult read = Read(
            Root(Anchor(Shape(
                "Both",
                spPr: """<a:solidFill><a:srgbClr val="FF0000"/></a:solidFill><a:ln w="38100"/>""",
                style: StyleBlock(lineIndex: 2, fillIndex: 3, effectIndex: 0)))),
            Theme());

        ShapeContent content = Content<ShapeContent>(read);
        content.Fill.ShouldBeOfType<ShapeFill.Solid>().Color.ShouldNotBeNull().Color.ShouldBe(Rgba.FromRgb(0xFF_0000u));
        content.Line.ShouldNotBeNull().Width.ShouldBe(38_100);
        content.Line.ShouldNotBeNull().Fill.ShouldBeOfType<ShapeFill.Solid>().Color.ShouldNotBeNull().Color.ShouldBe(Accent1);
    }

    /// <summary>
    /// Every attribute and element of an <c>a:ln</c> is inherited by itself, and an <c>a:headEnd</c> without
    /// a <c>@type</c> states nothing (FS-19 §5).
    /// </summary>
    [Fact]
    public void What_a_line_leaves_out_comes_from_the_style_piece_by_piece()
    {
        var styled = new ShapeLine(
            63_500, LineCap.Square, LineCompound.DoubleLine, LineAlignment.Center, new LineDash.Preset("sysDash"),
            LineJoinKind.Miter, 800_000, null, new LineEnd(LineEndType.Oval, null, null), new ShapeFill.Solid(ShapeColor.Of(Accent1)));

        ReadResult read = Read(Root(
            Anchor(Shape("Ends", spPr: """<a:ln cap="flat"><a:round/><a:headEnd/><a:tailEnd/></a:ln>""")) +
            Anchor(Shape("None", spPr: """<a:ln w="0"><a:noFill/><a:tailEnd type="none"/></a:ln>"""))));

        ShapeLine ends = DrawingMlReader.InheritLine(Content<ShapeContent>(read, 0).Line, styled).ShouldNotBeNull();
        ends.ShouldBe(styled with { Cap = LineCap.Flat, Join = LineJoinKind.Round, MiterLimit = null });

        ShapeLine none = DrawingMlReader.InheritLine(Content<ShapeContent>(read, 1).Line, styled).ShouldNotBeNull();
        none.ShouldBe(styled with { Width = 0, Tail = new LineEnd(LineEndType.None, null, null), Fill = ShapeFill.Nothing });

        ShapeLine headed = styled with { Head = new LineEnd(LineEndType.Arrow, LineEndSize.Small, LineEndSize.Large) };
        DrawingMlReader.InheritLine(ShapeLine.Empty, headed).ShouldBe(headed);
        DrawingMlReader.InheritLine(null, styled).ShouldBe(styled);
        DrawingMlReader.InheritLine(ShapeLine.Empty, null).ShouldBe(ShapeLine.Empty);
    }

    /// <summary>
    /// FS-19 §6.1's flags are set by what has no rule and not by a block's presence: Excel writes the camera
    /// that looks straight on beside every bevel, and a shape under it alone loses nothing. Without an
    /// <c>a:scene3d</c> there is no light, and an <c>a:sp3d</c> shows nothing that could be missing.
    /// </summary>
    /// <param name="markup">The blocks.</param>
    /// <param name="scene">Whether the frame is turned in space.</param>
    /// <param name="depth">Whether its body has a contour, or a material that is drawn as another.</param>
    [Theory]
    [InlineData("""<a:scene3d><a:camera prst="orthographicFront"/><a:lightRig rig="threePt" dir="t"/></a:scene3d><a:sp3d/>""", false, false)]
    [InlineData("""<a:scene3d><a:camera prst="orthographicFront"/></a:scene3d><a:sp3d><a:bevelT w="1" h="1"/></a:sp3d>""", false, false)]
    [InlineData("""<a:scene3d><a:camera prst="orthographicFront"/></a:scene3d><a:sp3d z="12700" extrusionH="12700" prstMaterial="plastic"><a:bevelB/></a:sp3d>""", false, false)]
    [InlineData("""<a:scene3d><a:camera prst="orthographicFront"/></a:scene3d><a:sp3d contourW="12700"/>""", false, true)]
    [InlineData("""<a:scene3d><a:camera prst="orthographicFront"/></a:scene3d><a:sp3d prstMaterial="metal"/>""", false, true)]
    [InlineData("""<a:scene3d><a:camera prst="perspectiveRelaxed"/></a:scene3d>""", true, false)]
    [InlineData("""<a:scene3d><a:camera prst="orthographicFront"><a:rot lat="60000" lon="0" rev="0"/></a:camera></a:scene3d>""", true, false)]
    [InlineData("""<a:scene3d><a:camera prst="orthographicFront"/></a:scene3d><a:sp3d prstMaterial="flat"/>""", false, true)]
    [InlineData("""<a:sp3d extrusionH="12700" contourW="12700" prstMaterial="metal"/>""", false, false)]
    public void The_effect_flags_are_set_by_content_and_not_by_presence(string markup, bool scene, bool depth)
    {
        ReadResult read = Read(Root(Anchor(Shape("Effects", spPr: markup))));

        ShapeEffects effects = Content<ShapeContent>(read).Effects;
        (effects.HasOtherEffect, effects.HasScene3D, effects.HasShape3D).ShouldBe((false, scene, depth));
        (effects.Light is null).ShouldBe(!markup.Contains("scene3d", StringComparison.Ordinal) || markup.Contains("\"flat\"", StringComparison.Ordinal));
        read.Warnings.ShouldBeEmpty();
    }

    /// <summary>
    /// The light of an <c>a:scene3d</c> and the body of an <c>a:sp3d</c> as FS-19 §6.1 takes them: what each leaves out,
    /// an <c>a:rot</c> in the place of <c>@dir</c>, and the three that make a body.
    /// </summary>
    [Fact]
    public void A_light_and_a_body_are_read_with_what_they_leave_out()
    {
        Look("").ShouldBe((null, null));
        Look("<a:scene3d/><a:sp3d/>").ShouldBe((new ShapeLight(LightRig.ThreePoint), new ShapeDepth()));
        Look("""<a:scene3d><a:lightRig rig="sunset" dir="bl"/></a:scene3d>""").Light
            .ShouldBe(new ShapeLight(LightRig.Sunset, Direction: 13_500_000));
        Look("""<a:scene3d><a:lightRig rig="soft" dir="bl"><a:rot lat="0" lon="0" rev="0"/></a:lightRig></a:scene3d>""").Light
            .ShouldBe(new ShapeLight(LightRig.Soft), "a stated turn of the lights takes the place of their direction (measured)");
        Look("""<a:scene3d><a:lightRig rig="soft" dir="t"><a:rot lat="1" lon="2" rev="3"/></a:lightRig></a:scene3d>""").Light
            .ShouldBe(new ShapeLight(LightRig.Soft, 0, 1, 2, 3));

        Body("""<a:sp3d><a:bevelT/></a:sp3d>""")
            .ShouldBe(new ShapeDepth(Bevel: new ShapeBevel(76_200, 76_200, BevelPreset.Circle), Solid: true));
        Body("""<a:sp3d prstMaterial="legacyMatte"><a:bevelT w="2" h="3" prst="coolSlant"/></a:sp3d>""")
            .ShouldBe(new ShapeDepth(ShapeMaterial.Matte, new ShapeBevel(2, 3, BevelPreset.CoolSlant), Solid: true));
        Body("""<a:sp3d><a:bevelT w="0"/></a:sp3d>""").ShouldBe(new ShapeDepth());
        Body("""<a:sp3d><a:bevelB/></a:sp3d>""").ShouldBe(new ShapeDepth(Solid: true));
        Body("""<a:sp3d extrusionH="1"/>""").ShouldBe(new ShapeDepth(Solid: true));
        Body("""<a:sp3d prstMaterial="metal"/>""").ShouldBe(new ShapeDepth(), "another material is drawn as warm matte");

        static ShapeDepth? Body(string markup) => Look("<a:scene3d/>" + markup).Depth;

        static (ShapeLight? Light, ShapeDepth? Depth) Look(string markup)
        {
            ShapeEffects effects = Content<ShapeContent>(Read(Root(Anchor(Shape("Body", spPr: markup))))).Effects;
            return (effects.Light, effects.Depth);
        }
    }

    /// <summary>What a light or a bevel names that the standard does not is the default, and a warning says so.</summary>
    [Fact]
    public void A_light_and_a_bevel_outside_the_standard_are_the_defaults()
    {
        ReadResult read = Read(Root(Anchor(Shape("Body", spPr:
            """<a:scene3d><a:lightRig rig="candle" dir="up"/></a:scene3d><a:sp3d><a:bevelT prst="round"/></a:sp3d>"""))));

        ShapeEffects effects = Content<ShapeContent>(read).Effects;
        effects.Light.ShouldBe(new ShapeLight(LightRig.ThreePoint));
        effects.Depth.ShouldNotBeNull().Bevel.ShouldNotBeNull().Preset.ShouldBe(BevelPreset.Circle);
        read.Warnings.Count.ShouldBe(3);
    }

    /// <summary>
    /// An <c>a:effectLst</c> with <b>no element child</b> sets no flag, whichever of the three
    /// ways a producer writes it (FS-19 §6).
    /// </summary>
    /// <remarks>
    /// <para><see cref="XmlReader.IsEmptyElement"/> separates only the first of these three from
    /// the other two, so a reader that tested the tag form would set the flag for the long form and
    /// for the pretty-printed one — and the pretty-printed one is the likelier producer. The cost
    /// is stated in §6: a flag here is an <c>approximated</c> occurrence and a <b>W4205</b> at paint
    /// time, so a theme whose <c>a:effectStyleLst</c> entries are written long-form would put a
    /// report entry on every themed frame in the workbook for a deviation that did not happen.</para>
    /// <para>The fourth row is the control: the same element with one child really does set it, so
    /// a reader that answered "never" would fail here rather than pass three rows quietly.</para>
    /// </remarks>
    /// <param name="markup">The <c>a:effectLst</c> as the file writes it.</param>
    /// <param name="expected">Whether §6's flag is owed.</param>
    [Theory]
    [InlineData("<a:effectLst/>", false)]
    [InlineData("<a:effectLst></a:effectLst>", false)]
    [InlineData("<a:effectLst>\n  </a:effectLst>", false)]
    [InlineData("""<a:effectLst><a:outerShdw blurRad="50800"/></a:effectLst>""", true)]
    public void An_effect_list_with_no_element_child_sets_no_flag(string markup, bool expected)
    {
        ReadResult read = Read(Root(Anchor(Shape("Effects", spPr: markup))));

        Content<ShapeContent>(read).Effects.HasOtherEffect.ShouldBe(expected);
        read.Warnings.ShouldBeEmpty();
    }

    /// <summary>
    /// A theme whose <c>a:effectStyleLst</c> entries are written long-form gives a frame styled
    /// through an <c>effectRef</c> no flag either — the same rule, reached through the style matrix
    /// (FS-19 §6).
    /// </summary>
    /// <remarks>
    /// This is the shape the rule exists for. A stock theme's three effect styles are empty, and
    /// every themed shape in a real workbook carries an <c>a:effectRef</c> of 1–3; a flag set by
    /// the element's presence would cost each of them a report entry.
    /// </remarks>
    [Fact]
    public void A_long_form_empty_theme_effect_style_gives_a_styled_frame_no_flag()
    {
        ReadResult read = Read(
            Root(Anchor(Shape(
                "Styled",
                spPr: """<a:prstGeom prst="rect"/>""",
                style: StyleBlock(lineIndex: 2, fillIndex: 3, effectIndex: 2)))),
            Theme(longFormEffects: true));

        Content<ShapeContent>(read).Effects.ShouldBe(ShapeEffects.None);
    }

    /// <summary>
    /// A body's four insets stay <see langword="null"/> when the file states none — the ECMA
    /// defaults are the consumer's to apply (FS-19 §7.1).
    /// </summary>
    [Fact]
    public void A_body_that_states_no_attributes_states_no_insets()
    {
        ReadResult read = Read(Root(Anchor(Shape("Bare", text: "<a:bodyPr/><a:p/>"))));

        BodyProperties properties = Content<ShapeContent>(read).Text.ShouldNotBeNull().Properties;
        properties.ShouldBe(BodyProperties.Default);
        properties.LeftInset.ShouldBeNull();
        properties.Wrap.ShouldBeNull();
        properties.Autofit.ShouldBeNull();
    }

    /// <summary>Every <c>a:bodyPr</c> member FS-19 §7 names reaches its own member.</summary>
    [Fact]
    public void A_body_carries_its_insets_wrap_anchor_rotation_and_overflow()
    {
        ReadResult read = Read(Root(Anchor(Shape("Rich", text:
            """<a:bodyPr lIns="0" tIns="182880" rIns="274320" bIns="0" wrap="none" anchor="ctr" """
            + """anchorCtr="1" vert="wordArtVert" rot="5400000" upright="1" vertOverflow="clip" """
            + """horzOverflow="clip"><a:normAutofit fontScale="70000" lnSpcReduction="20000"/>"""
            + "</a:bodyPr><a:p/>"))));

        BodyProperties properties = Content<ShapeContent>(read).Text.ShouldNotBeNull().Properties;
        properties.LeftInset.ShouldBe(0);
        properties.TopInset.ShouldBe(182_880);
        properties.RightInset.ShouldBe(274_320);
        properties.BottomInset.ShouldBe(0);
        properties.Wrap.ShouldBe(TextWrap.None);
        properties.Anchor.ShouldBe(TextAnchor.Center);
        properties.AnchorCenter.ShouldBe(true);
        properties.Vertical.ShouldBe(TextVertical.WordArtVertical);
        properties.Rotation.ShouldBe(5_400_000);
        properties.Upright.ShouldBe(true);
        properties.VerticalOverflow.ShouldBe(TextOverflow.Clip);
        properties.HorizontalOverflow.ShouldBe(TextOverflow.Clip);
        properties.Autofit.ShouldBe(new TextAutofit(TextAutofitKind.Normal, 70_000, 20_000));
    }

    /// <summary>
    /// The <c>a:bodyPr</c> members FS-19 §7.6 grades rather than draws reach their own members —
    /// the warp preset, 3-D text, the column count and the two spacing switches (OPEN-53) — and a
    /// <c>textNoShape</c> warp is carried as written, the one token that states no warp.
    /// </summary>
    /// <remarks>
    /// The first frame's <c>a:scene3d</c> follows its autofit element, as the schema orders them, so
    /// a reader that stopped walking at the first child it recognised would lose the 3-D flag.
    /// </remarks>
    [Fact]
    public void A_body_carries_its_warp_three_d_columns_and_spacing_switches()
    {
        ReadResult read = Read(Root(
            Anchor(Shape("Warped", text:
                """<a:bodyPr numCol="2" compatLnSpc="1" spcFirstLastPara="1">"""
                + """<a:prstTxWarp prst="textWave1"><a:avLst><a:gd name="adj1" fmla="val 20000"/></a:avLst></a:prstTxWarp>"""
                + """<a:normAutofit fontScale="90000"/>"""
                + """<a:scene3d><a:camera prst="orthographicFront"/><a:lightRig rig="threePt" dir="t"/></a:scene3d>"""
                + "</a:bodyPr><a:p/>")) +
            Anchor(Shape("Flat", text:
                """<a:bodyPr><a:prstTxWarp prst="textNoShape"><a:avLst/></a:prstTxWarp><a:spAutoFit/></a:bodyPr><a:p/>""")) +
            Anchor(Shape("Extruded", text: """<a:bodyPr><a:sp3d extrusionH="57150"/></a:bodyPr><a:p/>"""))));

        BodyProperties warped = Content<ShapeContent>(read, 0).Text.ShouldNotBeNull().Properties;
        ShapeGeometry.Preset warp = warped.Warp.ShouldNotBeNull();
        warp.Name.ShouldBe("textWave1");
        warp.Adjustments.ShouldHaveSingleItem().ShouldBe(new GeometryGuide("adj1", "val 20000"));
        warped.HasThreeD.ShouldBeTrue();
        warped.Columns.ShouldBe(2);
        warped.CompatibleLineSpacing.ShouldBe(true);
        warped.SpaceFirstLastParagraph.ShouldBe(true);
        warped.Autofit.ShouldBe(new TextAutofit(TextAutofitKind.Normal, 90_000, null));

        BodyProperties flat = Content<ShapeContent>(read, 1).Text.ShouldNotBeNull().Properties;
        flat.Warp.ShouldNotBeNull().Name.ShouldBe("textNoShape");
        flat.HasThreeD.ShouldBeFalse();
        flat.Columns.ShouldBeNull();
        flat.CompatibleLineSpacing.ShouldBeNull();
        flat.SpaceFirstLastParagraph.ShouldBeNull();
        flat.Autofit.ShouldBe(new TextAutofit(TextAutofitKind.Shape, null, null));

        BodyProperties extruded = Content<ShapeContent>(read, 2).Text.ShouldNotBeNull().Properties;
        extruded.HasThreeD.ShouldBeTrue();
        extruded.Warp.ShouldBeNull();

        read.Warnings.ShouldBeEmpty();
    }

    /// <summary>
    /// The three autofit elements are three kinds, and a <c>a:normAutofit</c> with no attributes
    /// states the kind and no scale (FS-19 §7.4).
    /// </summary>
    [Fact]
    public void Each_autofit_element_reaches_its_own_kind()
    {
        ReadResult read = Read(Root(
            Anchor(Shape("None", text: "<a:bodyPr><a:noAutofit/></a:bodyPr><a:p/>")) +
            Anchor(Shape("Norm", text: "<a:bodyPr><a:normAutofit/></a:bodyPr><a:p/>")) +
            Anchor(Shape("Shape", text: "<a:bodyPr><a:spAutoFit/></a:bodyPr><a:p/>"))));

        Autofit(read, 0).ShouldBe(new TextAutofit(TextAutofitKind.None, null, null));
        Autofit(read, 1).ShouldBe(new TextAutofit(TextAutofitKind.Normal, null, null));
        Autofit(read, 2).ShouldBe(new TextAutofit(TextAutofitKind.Shape, null, null));
    }

    /// <summary>
    /// A paragraph's properties, its runs and each run's own properties arrive in document order
    /// (FS-19 §7.2, §7.3).
    /// </summary>
    [Fact]
    public void A_paragraph_carries_its_properties_and_every_run_in_order()
    {
        ReadResult read = Read(Root(Anchor(Shape("Mixed", text:
            "<a:bodyPr/><a:p>"
            + """<a:pPr algn="ctr" marL="285750" indent="-285750">"""
            + """<a:lnSpc><a:spcPct val="150000"/></a:lnSpc>"""
            + """<a:spcBef><a:spcPts val="600"/></a:spcBef>"""
            + """<a:spcAft><a:spcPts val="300"/></a:spcAft>"""
            + """<a:buFont typeface="Arial"/><a:buChar char="•"/></a:pPr>"""
            + """<a:r><a:rPr lang="en-US" sz="2400" b="1" i="0" u="sng" strike="dblStrike" baseline="30000">"""
            + """<a:solidFill><a:srgbClr val="C00000"/></a:solidFill>"""
            + """<a:latin typeface="Consolas"/></a:rPr><a:t>Alpha</a:t></a:r>"""
            + """<a:br><a:rPr lang="en-US"/></a:br>"""
            + """<a:r><a:t>Beta</a:t></a:r>"""
            + """<a:endParaRPr lang="en-US" sz="900"/></a:p>"""))));

        TextBody body = Content<ShapeContent>(read).Text.ShouldNotBeNull();
        TextParagraph paragraph = body.Paragraphs.ShouldHaveSingleItem();

        ParagraphProperties properties = paragraph.Properties.ShouldNotBeNull();
        properties.Alignment.ShouldBe(TextAlignment.Center);
        properties.MarginLeft.ShouldBe(285_750);
        properties.Indent.ShouldBe(-285_750);
        properties.LineSpacing.ShouldBe(new TextSpacing(TextSpacingUnit.Percent, 150_000));
        properties.SpaceBefore.ShouldBe(new TextSpacing(TextSpacingUnit.Points, 600));
        properties.SpaceAfter.ShouldBe(new TextSpacing(TextSpacingUnit.Points, 300));
        properties.Bullet.ShouldBeOfType<TextBullet.Character>().Glyph.ShouldBe("•");

        paragraph.Runs.Count.ShouldBe(3);

        TextRun.Text first = paragraph.Runs[0].ShouldBeOfType<TextRun.Text>();
        first.Characters.ShouldBe("Alpha");
        TextRunProperties run = first.Properties.ShouldNotBeNull();
        run.SizeHundredths.ShouldBe(2400);
        run.Bold.ShouldBe(true);
        run.Italic.ShouldBe(false);
        run.Underline.ShouldBe("sng");
        run.Strike.ShouldBe("dblStrike");
        run.Baseline.ShouldBe(30_000);
        run.Color.ShouldNotBeNull().Color.ShouldBe(Rgba.FromRgb(0xC0_0000u));
        run.Typeface.ShouldBe("Consolas");
        run.TypefaceScheme.ShouldBeNull();

        // An a:rPr that stated nothing collapses to null, so "the run carries properties" means the
        // file said something.
        paragraph.Runs[1].ShouldBeOfType<TextRun.Break>().Properties.ShouldBeNull();
        paragraph.Runs[2].ShouldBeOfType<TextRun.Text>().Properties.ShouldBeNull();

        paragraph.EndProperties.ShouldNotBeNull().SizeHundredths.ShouldBe(900);
    }

    /// <summary>
    /// A paragraph's <c>@marR</c>, <c>@fontAlgn</c>, <c>@rtl</c>, <c>@eaLnBrk</c> and
    /// <c>@hangingPunct</c> reach their own members — a length §7.6 lays the line out by, and four facts
    /// FS-19 OPEN-53 grades — and a <c>a:pPr</c> stating only those is not collapsed away.
    /// </summary>
    [Fact]
    public void A_paragraph_carries_its_right_margin_font_alignment_direction_and_breaking_flags()
    {
        ReadResult read = Read(Root(Anchor(Shape("Margins", text:
            """<a:bodyPr/><a:p><a:pPr marR="127000" fontAlgn="ctr" rtl="1" eaLnBrk="0" hangingPunct="1"/>"""
            + "<a:r><a:t>Text</a:t></a:r></a:p>"))));

        ParagraphProperties properties = Content<ShapeContent>(read).Text.ShouldNotBeNull()
            .Paragraphs.ShouldHaveSingleItem().Properties.ShouldNotBeNull();
        properties.MarginRight.ShouldBe(127_000);
        properties.FontAlignment.ShouldBe("ctr");
        properties.RightToLeft.ShouldBe(true);
        properties.EastAsianLineBreak.ShouldBe(false);
        properties.HangingPunctuation.ShouldBe(true);
        properties.MarginLeft.ShouldBeNull();
        read.Warnings.ShouldBeEmpty();
    }

    /// <summary>
    /// The run facts FS-19 OPEN-52 grades reach their own members — a fill other than solid, a text
    /// outline that paints, effects with content, a highlight, an underline's own line, a hyperlink,
    /// the four typographic attributes and a right-to-left flag — and the forms of those elements
    /// that state nothing leave the run with no properties at all.
    /// </summary>
    /// <remarks>
    /// The second run is the control for every flag at once: an <c>a:ln</c> whose only fill is
    /// <c>a:noFill</c> paints nothing (§5's reading, which OPEN-52 takes for a text outline), an
    /// empty <c>a:effectLst</c> states no effect, and <c>a:uLnTx</c> is the underline following
    /// the text — so a reader that set a flag on an element's presence would fail here. The third
    /// run's <c>a:rtl</c> states no <c>@val</c>, which DrawingML's <c>CT_Boolean</c> reads as false.
    /// </remarks>
    [Fact]
    public void A_run_carries_the_paint_and_typography_facts_its_report_grades()
    {
        ReadResult read = Read(Root(Anchor(Shape("Styled", text:
            "<a:bodyPr/><a:p>"
            + """<a:r><a:rPr lang="en-US" cap="small" spc="300" kern="1200" normalizeH="1">"""
            + """<a:ln w="9525"><a:solidFill><a:srgbClr val="FF0000"/></a:solidFill></a:ln><a:noFill/>"""
            + """<a:effectLst><a:outerShdw blurRad="38100"><a:srgbClr val="000000"/></a:outerShdw></a:effectLst>"""
            + """<a:highlight><a:srgbClr val="FFFF00"/></a:highlight><a:uLn w="12700"/>"""
            + """<a:hlinkClick r:id="rId1"/><a:rtl val="1"/></a:rPr>"""
            + "<a:t>Styled</a:t></a:r>"
            + """<a:r><a:rPr lang="en-US"><a:ln><a:noFill/></a:ln><a:effectLst/><a:uLnTx/></a:rPr>"""
            + "<a:t>Plain</a:t></a:r>"
            + """<a:r><a:rPr lang="en-US"><a:gradFill><a:gsLst><a:gs pos="0"><a:srgbClr val="000000"/></a:gs>"""
            + """</a:gsLst></a:gradFill><a:rtl/></a:rPr><a:t>Graded</a:t></a:r>"""
            + "</a:p>"))));

        TextParagraph paragraph = Content<ShapeContent>(read).Text.ShouldNotBeNull()
            .Paragraphs.ShouldHaveSingleItem();
        paragraph.Runs.Count.ShouldBe(3);

        TextRunProperties styled = paragraph.Runs[0].RunProperties.ShouldNotBeNull();
        styled.NonSolidFill.ShouldBe("noFill");
        styled.Color.ShouldBeNull();
        styled.HasOutline.ShouldBeTrue();
        ShapeLine outline = styled.Outline.ShouldNotBeNull();
        outline.Width.ShouldBe(9525);
        outline.Fill.ShouldBe(new ShapeFill.Solid(ShapeColor.Of(Rgba.FromRgb(0xFF_0000u))));
        styled.HasEffects.ShouldBeTrue();
        styled.Effects.ShouldNotBeNull().Shadow.ShouldBe(new ShapeShadow(ShapeColor.Of(Rgba.Black), 38_100, 0, 0));
        styled.HasHighlight.ShouldBeTrue();
        styled.HasUnderlineStyle.ShouldBeTrue();
        styled.Capitals.ShouldBe("small");
        styled.CharacterSpacing.ShouldBe(300);
        styled.KerningThreshold.ShouldBe(1200);
        styled.NormalizeHeight.ShouldBe(true);
        styled.HasHyperlink.ShouldBeTrue();
        styled.RightToLeft.ShouldBe(true);

        // An a:ln and a list of effects that state nothing are still there: they take a list style's away.
        TextRunProperties bare = paragraph.Runs[1].RunProperties.ShouldNotBeNull();
        bare.ShouldBe(TextRunProperties.Inherited with
        {
            Outline = ShapeLine.Empty with { Fill = ShapeFill.Nothing },
            Effects = ShapeEffects.None,
        });
        (bare.HasOutline, bare.HasEffects).ShouldBe((false, false));

        TextRunProperties graded = paragraph.Runs[2].RunProperties.ShouldNotBeNull();
        graded.NonSolidFill.ShouldBe("gradFill");
        graded.Fill.ShouldBeOfType<ShapeFill.Gradient>().Stops.ShouldHaveSingleItem();
        graded.Color.ShouldBeNull();
        graded.HasOutline.ShouldBeFalse();
        graded.HasHyperlink.ShouldBeFalse();
        graded.RightToLeft.ShouldBe(false);

        read.Warnings.ShouldBeEmpty();
    }

    /// <summary>
    /// A run and a paragraph arrive with what <c>a:lstStyle</c> and <c>a:pPr/a:defRPr</c> give them: the
    /// run's own properties first, then the paragraph's, then the level's (FS-19 §7.3).
    /// </summary>
    [Fact]
    public void A_list_style_reaches_every_run_that_does_not_say_otherwise()
    {
        const string levels =
            """<a:lstStyle><a:defPPr marL="999"><a:defRPr sz="9900"/></a:defPPr>"""
            + """<a:lvl1pPr marL="12700" algn="ctr"><a:buChar char="*"/><a:defRPr sz="2400" b="1"><a:solidFill><a:srgbClr val="C00000"/></a:solidFill><a:latin typeface="Georgia"/></a:defRPr></a:lvl1pPr>"""
            + """<a:lvl2pPr><a:defRPr sz="1600" i="1"/></a:lvl2pPr></a:lstStyle>""";
        ReadResult read = Read(Root(Anchor(Shape(
            "Listed",
            textBox: true,
            text: "<a:bodyPr/>" + levels
                + "<a:p><a:r><a:t>plain</a:t></a:r><a:br/><a:endParaRPr/></a:p>"
                + """<a:p><a:pPr algn="r"><a:buNone/><a:defRPr sz="1200" u="sng"/></a:pPr><a:r><a:rPr sz="900" b="0"><a:gradFill/></a:rPr><a:t>own</a:t></a:r></a:p>"""
                + """<a:p><a:pPr lvl="1"/><a:r><a:t>second</a:t></a:r></a:p>"""
                + """<a:p><a:pPr lvl="2" indent="-9"/><a:r><a:t>third</a:t></a:r></a:p>"""))));

        IReadOnlyList<TextParagraph> paragraphs = Content<ShapeContent>(read).Text.ShouldNotBeNull().Paragraphs;

        TextRunProperties plain = paragraphs[0].Runs[0].RunProperties.ShouldNotBeNull();
        plain.SizeHundredths.ShouldBe(2400);
        plain.Bold.ShouldBe(true);
        plain.Color.ShouldNotBeNull().Color.ShouldBe(Rgba.FromRgb(0xC0_0000u));
        plain.Typeface.ShouldBe("Georgia");
        paragraphs[0].Runs[1].RunProperties.ShouldBe(plain);
        paragraphs[0].EndProperties.ShouldBe(plain);
        paragraphs[0].Properties.ShouldNotBeNull().Alignment.ShouldBe(TextAlignment.Center);
        paragraphs[0].Properties.ShouldNotBeNull().MarginLeft.ShouldBe(12_700);
        paragraphs[0].Properties.ShouldNotBeNull().Bullet.ShouldBe(new TextBullet.Character("*"));

        TextRunProperties own = paragraphs[1].Runs[0].RunProperties.ShouldNotBeNull();
        own.SizeHundredths.ShouldBe(900);
        own.Bold.ShouldBe(false);
        own.Underline.ShouldBe("sng");
        own.NonSolidFill.ShouldBe("gradFill");
        own.Color.ShouldBeNull("a gradient of its own is the run's fill, and the level's colour is not");
        paragraphs[1].Properties.ShouldNotBeNull().Alignment.ShouldBe(TextAlignment.Right);
        paragraphs[1].Properties.ShouldNotBeNull().Bullet.ShouldBe(TextBullet.Nothing);

        // Level 2 takes its own properties and nothing of level 1's; a level nobody describes is set in by
        // half an inch each.
        paragraphs[2].Runs[0].RunProperties.ShouldNotBeNull().SizeHundredths.ShouldBe(1600);
        paragraphs[2].Runs[0].RunProperties.ShouldNotBeNull().Bold.ShouldBeNull();
        paragraphs[2].Properties.ShouldNotBeNull().MarginLeft.ShouldBe(457_200);
        paragraphs[3].Runs[0].RunProperties.ShouldBeNull();
        paragraphs[3].Properties.ShouldNotBeNull().Level.ShouldBe(2);
        paragraphs[3].Properties.ShouldNotBeNull().MarginLeft.ShouldBe(914_400);
        paragraphs[3].Properties.ShouldNotBeNull().Indent.ShouldBe(-9);
        read.Warnings.ShouldBeEmpty();
    }

    /// <summary>
    /// What a level states is as good as what the paragraph states itself: the same properties in the one place and
    /// in the other give the same paragraph, each attribute and each element of them.
    /// </summary>
    [Fact]
    public void A_level_gives_a_paragraph_all_that_it_could_state_itself()
    {
        const string attributes =
            """marL="12700" marR="25400" indent="-6350" algn="r" fontAlgn="ctr" rtl="1" eaLnBrk="0" hangingPunct="1" """;
        const string elements =
            """<a:lnSpc><a:spcPct val="150000"/></a:lnSpc><a:spcBef><a:spcPts val="600"/></a:spcBef><a:spcAft><a:spcPct val="50000"/></a:spcAft>"""
            + """<a:buClr><a:srgbClr val="C00000"/></a:buClr><a:buChar char="*"/>"""
            + """<a:defRPr sz="1400" b="1" i="1" u="dbl" strike="sngStrike" baseline="30000" cap="all" spc="100" kern="1200" normalizeH="1">"""
            + """<a:ln/><a:solidFill><a:srgbClr val="00B050"/></a:solidFill><a:effectLst/><a:highlight><a:srgbClr val="FFFF00"/></a:highlight>"""
            + """<a:latin typeface="Georgia"/><a:hlinkClick r:id="rId1"/><a:rtl/></a:defRPr>""";
        const string run = "<a:r><a:t>x</a:t></a:r><a:br/><a:endParaRPr/></a:p>";

        ReadResult read = Read(Root(
            Anchor(Shape("Own", text: $"<a:bodyPr/><a:p><a:pPr {attributes}>{elements}</a:pPr>{run}")) +
            Anchor(Shape("Level", text: $"<a:bodyPr/><a:lstStyle><a:lvl1pPr {attributes}>{elements}</a:lvl1pPr></a:lstStyle><a:p>{run}"))));

        TextParagraph own = Content<ShapeContent>(read, 0).Text.ShouldNotBeNull().Paragraphs.ShouldHaveSingleItem();
        TextParagraph level = Content<ShapeContent>(read, 1).Text.ShouldNotBeNull().Paragraphs.ShouldHaveSingleItem();

        level.Properties.ShouldBe(own.Properties);
        level.EndProperties.ShouldBe(own.EndProperties);
        level.Runs.ShouldBe(own.Runs);

        // Neither side is empty: the numbers furthest from any default are there.
        ParagraphProperties stated = level.Properties.ShouldNotBeNull();
        stated.SpaceBefore.ShouldBe(new TextSpacing(TextSpacingUnit.Points, 600));
        stated.SpaceAfter.ShouldBe(new TextSpacing(TextSpacingUnit.Percent, 50_000));
        stated.MarginRight.ShouldBe(25_400);
        stated.BulletHasOwnLook.ShouldBeTrue();
        level.Runs[0].RunProperties.ShouldNotBeNull().KerningThreshold.ShouldBe(1200);
        level.Runs[0].RunProperties.ShouldNotBeNull().CharacterSpacing.ShouldBe(100);
    }

    /// <summary>A level outside 0 to 8 is no level, and is reported (FS-01 OPEN-19's reading).</summary>
    [Fact]
    public void A_level_outside_the_nine_takes_W2010_and_none()
    {
        ReadResult read = Read(Root(Anchor(Shape(
            "Deep", textBox: true, text: """<a:bodyPr/><a:p><a:pPr lvl="9" algn="r"/><a:r><a:t>x</a:t></a:r></a:p>"""))));

        ParagraphProperties properties = Content<ShapeContent>(read).Text.ShouldNotBeNull()
            .Paragraphs.ShouldHaveSingleItem().Properties.ShouldNotBeNull();
        properties.Level.ShouldBe(0);
        properties.MarginLeft.ShouldBeNull();
        read.Warnings.ShouldHaveSingleItem().Code.ShouldBe("W2010");
    }

    /// <summary>
    /// A run that names no face is in the theme's minor face, and in the major one where the shape's
    /// <c>a:fontRef</c> asks for it (FS-19 §7.3).
    /// </summary>
    [Theory]
    [InlineData("""<xdr:style><a:fontRef idx="minor"/></xdr:style>""", "Calibri")]
    [InlineData("""<xdr:style><a:fontRef idx="major"/></xdr:style>""", "Calibri Light")]
    [InlineData("""<xdr:style><a:fontRef idx="none"/></xdr:style>""", "Calibri")]
    [InlineData(null, "Calibri")]
    public void The_face_of_a_body_is_the_one_its_style_points_at(string? style, string expected)
    {
        const string body = "<a:bodyPr/><a:p><a:r><a:t>x</a:t></a:r></a:p>";

        Content<ShapeContent>(Read(Root(Anchor(Shape("Faced", style: style, text: body))), Theme()))
            .Text.ShouldNotBeNull().Typeface.ShouldBe(expected);
        Content<ShapeContent>(Read(Root(Anchor(Shape("Faced", style: style, text: body)))))
            .Text.ShouldNotBeNull().Typeface.ShouldBeNull();
    }

    /// <summary>A chart standing in a group brings the box its <c>xdr:xfrm</c> states (FS-19 §9.3).</summary>
    [Fact]
    public void A_grouped_chart_brings_its_box_and_its_part()
    {
        ReadResult read = Read(Root(Anchor(Group("Holder", members:
            """<xdr:graphicFrame><xdr:nvGraphicFramePr><xdr:cNvPr id="5" name="Chart 1"/></xdr:nvGraphicFramePr>"""
            + """<xdr:xfrm><a:off x="12700" y="25400"/><a:ext cx="38100" cy="50800"/></xdr:xfrm><a:graphic>"""
            + """<a:graphicData uri="http://schemas.openxmlformats.org/drawingml/2006/chart">"""
            + """<c:chart xmlns:c="http://schemas.openxmlformats.org/drawingml/2006/chart" r:id="rId2"/>"""
            + "</a:graphicData></a:graphic></xdr:graphicFrame>"))));

        GroupMember member = Content<GroupContent>(read).Members.ShouldHaveSingleItem();
        member.Transform.ShouldNotBeNull().Offset.ShouldBe(new EmuVector(12_700, 25_400));
        member.Transform.ShouldNotBeNull().Extent.ShouldBe(new EmuVector(38_100, 50_800));

        DrawingFrame chart = member.AsChart(read.Frames[0]).ShouldNotBeNull();
        chart.Name.ShouldBe("Chart 1");
        chart.ChartPartName.ShouldBe("xl/charts/chart1.xml");
        chart.Anchor.ShouldBe(read.Frames[0].Anchor);
        member.AsPicture(read.Frames[0]).ShouldBeNull();
        read.Warnings.ShouldBeEmpty();
    }

    /// <summary>
    /// The text box that stands in the file for a slicer is not a text box: the frame is the slicer's, under
    /// its own name, and hidden where the slicer is (FS-03 §14).
    /// </summary>
    [Theory]
    [InlineData("a14", "http://schemas.microsoft.com/office/drawing/2010/main", "http://schemas.microsoft.com/office/drawing/2010/slicer", GraphicFrameContent.Slicer, false)]
    [InlineData("a14", "http://schemas.microsoft.com/office/drawing/2010/main", "http://schemas.microsoft.com/office/drawing/2010/slicer", GraphicFrameContent.Slicer, true)]
    [InlineData("sle15", "http://schemas.microsoft.com/office/drawing/2012/slicer", "http://schemas.microsoft.com/office/drawing/2010/slicer", GraphicFrameContent.Slicer, false)]
    [InlineData("tsle", "http://schemas.microsoft.com/office/drawing/2012/timeslicer", "http://schemas.microsoft.com/office/drawing/2012/timeslicer", GraphicFrameContent.Timeline, false)]
    [InlineData("cx1", "http://schemas.microsoft.com/office/drawing/2015/9/8/chartex", "http://schemas.microsoft.com/office/drawing/2014/chartex", GraphicFrameContent.NewerChart, false)]
    public void A_notice_for_older_programs_is_read_as_the_graphic_it_stands_for(
        string prefix, string required, string uri, GraphicFrameContent expected, bool hidden)
    {
        const string mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
        ReadResult read = Read(Root(
            Anchor($"""<mc:AlternateContent xmlns:mc="{mc}"><mc:Choice Requires="{prefix}" xmlns:{prefix}="{required}">"""
                + $"""<xdr:graphicFrame><xdr:nvGraphicFramePr><xdr:cNvPr id="7" name="Region"{(hidden ? " hidden=\"1\"" : "")}/></xdr:nvGraphicFramePr>"""
                + $"""<a:graphic><a:graphicData uri="{uri}"/></a:graphic></xdr:graphicFrame></mc:Choice><mc:Fallback>"""
                + Shape(string.Empty, spPr: "<a:noFill/>", text: "<a:bodyPr/><a:p><a:r><a:t>This shape represents a slicer.</a:t></a:r></a:p>")
                + "</mc:Fallback></mc:AlternateContent>")
            + Anchor(Shape("After", text: "<a:bodyPr/><a:p/>"))));

        read.Frames[0].Kind.ShouldBe(DrawingFrameKind.GraphicFrame);
        read.Frames[0].Graphic.ShouldBe(expected);
        read.Frames[0].Name.ShouldBe("Region");
        read.Frames[0].Hidden.ShouldBe(hidden);
        read.Frames[0].Content.ShouldBeNull();
        read.Frames[1].Kind.ShouldBe(DrawingFrameKind.Shape, "the next frame is its own again");
        read.Frames[1].Name.ShouldBe("After");
    }

    /// <summary>
    /// A slicer whose wrapper has no fallback, or an empty one, stands for nothing behind it: the shapes after it
    /// are their own.
    /// </summary>
    [Theory]
    [InlineData("")]
    [InlineData("<mc:Fallback/>")]
    [InlineData("<mc:Fallback></mc:Fallback>")]
    public void The_shapes_behind_a_slicer_without_a_fallback_are_shapes(string fallback)
    {
        ReadResult read = Read(Root(
            Anchor(Wrapped(SlicerFrame, fallback))
            + Anchor(Shape("Note", text: "<a:bodyPr/><a:p/>"))
            + Anchor(Shape("Second note", text: "<a:bodyPr/><a:p/>"))));

        read.Frames.Skip(1).Select(static frame => (frame.Kind, frame.Name))
            .ShouldBe([(DrawingFrameKind.Shape, "Note"), (DrawingFrameKind.Shape, "Second note")]);
    }

    /// <summary>
    /// The fallback of a graphic of any other kind is what the file gives to be drawn instead, and nothing in the
    /// report would say that it was left out.
    /// </summary>
    [Fact]
    public void The_fallback_of_an_unknown_graphic_is_read()
    {
        ReadResult read = Read(Root(Anchor(Wrapped(
            SlicerFrame.Replace("http://schemas.microsoft.com/office/drawing/2010/slicer", "http://schemas.example.com/2030/newthing", StringComparison.Ordinal),
            "<mc:Fallback>" + Shape("Instead", text: "<a:bodyPr/><a:p><a:r><a:t>Read me</a:t></a:r></a:p>") + "</mc:Fallback>"))));

        DrawingFrame frame = read.Frames.ShouldHaveSingleItem();
        (frame.Kind, frame.Name).ShouldBe((DrawingFrameKind.Shape, "Instead"));
        frame.Content.ShouldBeOfType<ShapeContent>().Text.ShouldNotBeNull();
    }

    /// <summary>A wrapper round a whole group stands for the group: what is beside the slicer in it is read.</summary>
    [Fact]
    public void The_shapes_of_a_group_that_holds_a_slicer_are_read_from_the_fallback()
    {
        string Group(string members) =>
            """<xdr:grpSp><xdr:nvGrpSpPr><xdr:cNvPr id="5" name="Group"/><xdr:cNvGrpSpPr/></xdr:nvGrpSpPr><xdr:grpSpPr/>""" + members + "</xdr:grpSp>";

        ReadResult read = Read(Root(Anchor(Wrapped(
            Group(Shape("Title") + SlicerFrame),
            "<mc:Fallback>" + Group(Shape("Title") + Shape(string.Empty)) + "</mc:Fallback>"))));

        read.Frames.ShouldHaveSingleItem().Content.ShouldBeOfType<GroupContent>()
            .Members.Select(static member => member.Kind).ShouldBe([DrawingFrameKind.Shape, DrawingFrameKind.Shape]);
    }

    private const string SlicerFrame =
        """<xdr:graphicFrame><xdr:nvGraphicFramePr><xdr:cNvPr id="7" name="Region"/></xdr:nvGraphicFramePr><a:graphic>"""
        + """<a:graphicData uri="http://schemas.microsoft.com/office/drawing/2010/slicer"/></a:graphic></xdr:graphicFrame>""";

    private static string Wrapped(string choice, string fallback) =>
        """<mc:AlternateContent xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006"><mc:Choice Requires="sle15" """
        + """xmlns:sle15="http://schemas.microsoft.com/office/drawing/2012/slicer">""" + choice + "</mc:Choice>" + fallback + "</mc:AlternateContent>";

    /// <summary>
    /// FS-19 §7.3: the font, the colour and the size of a bullet are each inherited by themselves, also under a
    /// bullet of the paragraph's own; <c>a:buFontTx</c> and its like take the text's again; and a number is never
    /// in the font of an <c>a:buFont</c> (measured).
    /// </summary>
    [Theory]
    [InlineData("""<a:buFont typeface="Wingdings"/><a:buChar char="x"/>""", """<a:buChar char="-"/>""", true)]
    [InlineData("""<a:buFont typeface="Wingdings"/>""", """<a:buChar char="-"/>""", true)]
    [InlineData("""<a:buFont typeface="Wingdings"/><a:buChar char="x"/>""", "", true)]
    [InlineData("""<a:buChar char="x"/>""", """<a:buFont typeface="Wingdings"/>""", true)]
    [InlineData("""<a:buFont typeface="Wingdings"/><a:buChar char="x"/>""", """<a:buFontTx/><a:buChar char="-"/>""", false)]
    [InlineData("""<a:buFont typeface="Wingdings"/>""", """<a:buAutoNum type="arabicPeriod"/>""", false)]
    [InlineData("", """<a:buFont typeface="+mj-lt"/><a:buChar char="-"/>""", true)]
    [InlineData("""<a:buClr><a:srgbClr val="C00000"/></a:buClr>""", """<a:buAutoNum type="arabicPeriod"/>""", true)]
    [InlineData("""<a:buClr><a:srgbClr val="C00000"/></a:buClr><a:buSzPct val="200000"/>""", """<a:buClrTx/><a:buSzTx/><a:buChar char="-"/>""", false)]
    [InlineData("""<a:buSzPct val="200000"/>""", """<a:buChar char="-"/>""", true)]
    [InlineData("""<a:buFont typeface="Wingdings"/>""", "", false)]
    public void A_bullet_inherits_its_font_its_colour_and_its_size_each_by_itself(string level, string own, bool ownLook)
    {
        ReadResult read = Read(Root(Anchor(Shape("List", text:
            $"<a:bodyPr/><a:lstStyle><a:lvl1pPr>{level}</a:lvl1pPr></a:lstStyle><a:p><a:pPr>{own}</a:pPr><a:r><a:t>item</a:t></a:r></a:p>"))));

        (Content<ShapeContent>(read).Text.ShouldNotBeNull().Paragraphs[0].Properties?.BulletHasOwnLook ?? false).ShouldBe(ownLook);
    }

    /// <summary>
    /// A run of nothing but a space keeps two words apart. XML calls such a text insignificant, and Office writes
    /// no <c>xml:space</c> beside it.
    /// </summary>
    [Fact]
    public void A_run_of_spaces_alone_is_text()
    {
        ReadResult read = Read(Root(Anchor(Shape("Words", text:
            "<a:bodyPr/><a:p><a:r><a:rPr b=\"1\"/><a:t>two</a:t></a:r><a:r><a:t> </a:t></a:r><a:r><a:t>words</a:t></a:r></a:p>"))));

        string.Concat(Content<ShapeContent>(read).Text.ShouldNotBeNull().Paragraphs[0].Runs.OfType<TextRun.Text>().Select(static run => run.Characters))
            .ShouldBe("two words");
    }

    /// <summary>A fallback for anything but a graphic frame is the content it has always been.</summary>
    [Fact]
    public void A_fallback_shape_beside_a_declined_shape_is_still_a_shape()
    {
        const string mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
        ReadResult read = Read(Root(Anchor(
            $"""<mc:AlternateContent xmlns:mc="{mc}"><mc:Choice Requires="next" xmlns:next="http://schemas.microsoft.com/office/drawing/2099/main">"""
            + Shape("Newer") + "</mc:Choice><mc:Fallback>" + Shape("Older") + "</mc:Fallback></mc:AlternateContent>")));

        read.Frames.ShouldHaveSingleItem().Name.ShouldBe("Older");
        read.Frames[0].Kind.ShouldBe(DrawingFrameKind.Shape);
    }

    /// <summary>
    /// <c>+mn-lt</c> and <c>+mj-lt</c> resolve to the theme's faces here, so nothing downstream of
    /// MODEL holds a theme reference (FS-00 §6; FS-19 §7.3).
    /// </summary>
    [Fact]
    public void The_two_theme_face_tokens_resolve_to_the_themes_own_faces()
    {
        ReadResult read = Read(
            Root(Anchor(Shape("Faces", text:
                "<a:bodyPr/>"
                + """<a:p><a:r><a:rPr><a:latin typeface="+mn-lt"/></a:rPr><a:t>Minor</a:t></a:r></a:p>"""
                + """<a:p><a:r><a:rPr><a:latin typeface="+mj-lt"/></a:rPr><a:t>Major</a:t></a:r></a:p>"""
                + """<a:p><a:r><a:rPr><a:latin typeface="+mn-ea"/></a:rPr><a:t>East</a:t></a:r></a:p>"""))),
            Theme());

        IReadOnlyList<TextParagraph> paragraphs = Content<ShapeContent>(read).Text.ShouldNotBeNull().Paragraphs;

        Face(paragraphs[0]).ShouldBe(("Calibri", FontScheme.Minor));
        Face(paragraphs[1]).ShouldBe(("Calibri Light", FontScheme.Major));

        // The four east-asian and complex-script tokens are kept as written: §7.3 states no rule
        // for them and ThemeReader reads no face they could resolve against.
        Face(paragraphs[2]).ShouldBe(("+mn-ea", null));
    }

    /// <summary>
    /// A scheme face a workbook without a theme asks for resolves to no name while the scheme
    /// itself is still recorded (FS-19 §7.3).
    /// </summary>
    [Fact]
    public void A_theme_face_asked_for_without_a_theme_keeps_the_scheme_and_no_name()
    {
        ReadResult read = Read(Root(Anchor(Shape("Faces", text:
            """<a:bodyPr/><a:p><a:r><a:rPr><a:latin typeface="+mn-lt"/></a:rPr><a:t>Minor</a:t></a:r></a:p>"""))));

        Face(Content<ShapeContent>(read).Text.ShouldNotBeNull().Paragraphs[0])
            .ShouldBe((null, FontScheme.Minor));
    }

    /// <summary>
    /// The three bullet elements are three kinds, and an absent one is a fourth answer
    /// (FS-19 §7.3).
    /// </summary>
    [Fact]
    public void Each_bullet_element_reaches_its_own_kind()
    {
        ReadResult read = Read(Root(Anchor(Shape("Bullets", text:
            "<a:bodyPr/>"
            + "<a:p><a:pPr><a:buNone/></a:pPr><a:r><a:t>None</a:t></a:r></a:p>"
            + """<a:p><a:pPr><a:buAutoNum type="arabicPeriod" startAt="3"/></a:pPr><a:r><a:t>Num</a:t></a:r></a:p>"""
            + "<a:p><a:r><a:t>Absent</a:t></a:r></a:p>"))));

        IReadOnlyList<TextParagraph> paragraphs = Content<ShapeContent>(read).Text.ShouldNotBeNull().Paragraphs;

        paragraphs[0].Properties.ShouldNotBeNull().Bullet.ShouldBeOfType<TextBullet.NoBullet>();

        TextBullet.AutoNumber numbered = paragraphs[1].Properties.ShouldNotBeNull()
            .Bullet.ShouldBeOfType<TextBullet.AutoNumber>();
        numbered.Scheme.ShouldBe("arabicPeriod");
        numbered.StartAt.ShouldBe(3);

        // A paragraph whose a:pPr said nothing carries no properties at all, which is a different
        // fact from one that stated a:buNone.
        paragraphs[2].Properties.ShouldBeNull();
    }

    /// <summary>
    /// An <c>a:fld</c> draws its cached text and is never evaluated; one with no cached
    /// <c>a:t</c> caches nothing (FS-19 §7.3; ADR-002).
    /// </summary>
    [Fact]
    public void A_field_run_keeps_its_cached_text_and_a_field_without_one_caches_nothing()
    {
        ReadResult read = Read(Root(Anchor(Shape("Fields", text:
            "<a:bodyPr/>"
            + """<a:p><a:fld id="{B7B9}" type="TxLink"><a:t>Cached</a:t></a:fld></a:p>"""
            + """<a:p><a:fld id="{B7BA}" type="slidenum"><a:rPr lang="en-US"/></a:fld></a:p>"""))));

        IReadOnlyList<TextParagraph> paragraphs = Content<ShapeContent>(read).Text.ShouldNotBeNull().Paragraphs;

        TextRun.Field cached = paragraphs[0].Runs.ShouldHaveSingleItem().ShouldBeOfType<TextRun.Field>();
        cached.FieldType.ShouldBe("TxLink");
        cached.Characters.ShouldBe("Cached");

        // Null rather than "": §7.3 draws nothing for a field with no cached text, which is a
        // different fact from a field that cached the empty string.
        TextRun.Field empty = paragraphs[1].Runs.ShouldHaveSingleItem().ShouldBeOfType<TextRun.Field>();
        empty.FieldType.ShouldBe("slidenum");
        empty.Characters.ShouldBeNull();
    }

    /// <summary>
    /// The end of a paragraph has a font of its own where the file states one, and an element that states nothing has the
    /// shape's or the level's. Where the file states none, there is none behind a text, a break or a field, whatever the
    /// level gives the runs (FS-19 §7.6): a paragraph of nothing still takes the level's, and a run without a letter is nothing.
    /// </summary>
    [Theory]
    [InlineData("""<a:r><a:t>x</a:t></a:r><a:endParaRPr lang="en-US"/>""", true)]
    [InlineData("""<a:r><a:t>x</a:t></a:r><a:endParaRPr/>""", true)]
    [InlineData("""<a:r><a:t>x</a:t></a:r>""", false)]
    [InlineData("""<a:r><a:t>x</a:t></a:r><a:br/>""", false)]
    [InlineData("""<a:r><a:t>x&#10;</a:t></a:r>""", false)]
    [InlineData("""<a:r><a:t>x</a:t></a:r><a:r><a:t></a:t></a:r>""", false)]
    [InlineData("""<a:fld id="{B5A2C0D4-0000-4000-8000-000000000001}" type="TxLink"><a:t></a:t></a:fld>""", false)]
    [InlineData("", true)]
    [InlineData("""<a:r><a:t></a:t></a:r>""", true)]
    [InlineData("""<a:r><a:rPr sz="900"/></a:r><a:r><a:rPr sz="1800"/><a:t/></a:r>""", true)]
    public void The_end_of_a_paragraph_is_read_where_the_file_states_it_or_a_line_needs_it(string content, bool ends)
    {
        const string level = """<a:lstStyle><a:lvl1pPr><a:defRPr><a:latin typeface="Georgia"/></a:defRPr></a:lvl1pPr></a:lstStyle>""";

        End(level)?.Typeface.ShouldBe("Georgia");
        (End(level) is not null).ShouldBe(ends);

        // The paragraph's own a:defRPr is before the level's, and no run without a letter gives its size.
        TextRunProperties? own = End(level, """<a:pPr><a:defRPr sz="2400"/></a:pPr>""");
        (own is not null).ShouldBe(ends);
        (own?.SizeHundredths ?? 2400).ShouldBe(2400);

        // Without a level, an element that states nothing says that there is an end, and no more.
        End("<a:lstStyle/>").ShouldBe(content.Contains("endParaRPr", StringComparison.Ordinal) ? TextRunProperties.Inherited : null);

        TextRunProperties? End(string levels, string properties = "") =>
            Content<ShapeContent>(Read(Root(Anchor(Shape("Ended", text: "<a:bodyPr/>" + levels + "<a:p>" + properties + content + "</a:p>")))))
                .Text.ShouldNotBeNull().Paragraphs.ShouldHaveSingleItem().EndProperties;
    }

    /// <summary>
    /// A paragraph whose only content is an <c>a:br</c>, and one whose only content is an
    /// <c>a:endParaRPr</c>, are each read (FS-19 §7.3).
    /// </summary>
    [Fact]
    public void A_break_alone_and_an_end_run_property_alone_are_each_a_paragraph()
    {
        ReadResult read = Read(Root(Anchor(Shape("Sparse", text:
            "<a:bodyPr/>"
            + "<a:p><a:br/></a:p>"
            + """<a:p><a:endParaRPr lang="en-US" sz="1800"/></a:p>"""
            + "<a:p/>"))));

        IReadOnlyList<TextParagraph> paragraphs = Content<ShapeContent>(read).Text.ShouldNotBeNull().Paragraphs;
        paragraphs.Count.ShouldBe(3);

        paragraphs[0].Runs.ShouldHaveSingleItem().ShouldBeOfType<TextRun.Break>();
        paragraphs[0].EndProperties.ShouldBeNull();

        paragraphs[1].Runs.ShouldBeEmpty();
        paragraphs[1].EndProperties.ShouldNotBeNull().SizeHundredths.ShouldBe(1800);

        paragraphs[2].Runs.ShouldBeEmpty();
        paragraphs[2].EndProperties.ShouldBeNull();
    }

    /// <summary>
    /// A body element with no paragraphs at all is still a body — "the frame states no
    /// <c>xdr:txBody</c>" is the null (FS-19 §7).
    /// </summary>
    [Fact]
    public void An_empty_body_is_a_body_and_an_absent_one_is_null()
    {
        ReadResult read = Read(Root(
            Anchor(Shape("Empty", text: "<a:bodyPr/><a:lstStyle/>")) +
            Anchor(Shape("None", spPr: """<a:prstGeom prst="rect"/>"""))));

        Content<ShapeContent>(read, 0).Text.ShouldNotBeNull().Paragraphs.ShouldBeEmpty();
        Content<ShapeContent>(read, 1).Text.ShouldBeNull();
    }

    /// <summary>
    /// <c>xdr:cNvSpPr/@txBox</c> splits <c>xdr:sp</c> into the two kinds FS-03 §14 and FS-19 §1
    /// state, and nothing else does.
    /// </summary>
    [Fact]
    public void The_text_box_attribute_is_what_splits_a_shape_from_a_text_box()
    {
        ReadResult read = Read(Root(
            Anchor(Shape("Box", textBox: true, text: "<a:bodyPr/><a:p><a:r><a:t>In</a:t></a:r></a:p>")) +
            Anchor(Shape("Shape", text: "<a:bodyPr/><a:p><a:r><a:t>In</a:t></a:r></a:p>"))));

        // Both carry a body; only the attribute decides the kind.
        read.Frames[0].Kind.ShouldBe(DrawingFrameKind.TextBox);
        read.Frames[1].Kind.ShouldBe(DrawingFrameKind.Shape);
        Content<ShapeContent>(read, 0).Text.ShouldNotBeNull();
        Content<ShapeContent>(read, 1).Text.ShouldNotBeNull();
    }

    /// <summary>
    /// A connector's <c>a:stCxn</c> and <c>a:endCxn</c> are recorded and place nothing
    /// (FS-19 §8).
    /// </summary>
    [Fact]
    public void A_connector_records_both_attachments_and_carries_no_text_body()
    {
        ReadResult read = Read(Root(Anchor(Connector(
            "Attached",
            connections: """<a:stCxn id="1" idx="0"/><a:endCxn id="2" idx="2"/>""",
            spPr: """<a:prstGeom prst="straightConnector1"/><a:ln w="19050"/>"""))));

        read.Frames.ShouldHaveSingleItem().Kind.ShouldBe(DrawingFrameKind.Connector);

        ConnectorContent content = Content<ConnectorContent>(read);
        content.StartConnection.ShouldBe(new ShapeConnection(1, 0));
        content.EndConnection.ShouldBe(new ShapeConnection(2, 2));
        content.Geometry.ShouldBeOfType<ShapeGeometry.Preset>().Name.ShouldBe("straightConnector1");
        content.Line.ShouldNotBeNull().Width.ShouldBe(19_050);
    }

    /// <summary>A connector that states no attachment states none.</summary>
    [Fact]
    public void A_connector_without_attachments_records_none()
    {
        ReadResult read = Read(Root(Anchor(Connector("Plain", spPr: """<a:ln w="19050"/>"""))));

        ConnectorContent content = Content<ConnectorContent>(read);
        content.StartConnection.ShouldBeNull();
        content.EndConnection.ShouldBeNull();
    }

    /// <summary>
    /// A group is one frame carrying its members recursively, three levels deep, in document order
    /// (FS-19 §9.1, §9.2).
    /// </summary>
    [Fact]
    public void A_group_nested_three_deep_is_one_frame_carrying_every_member()
    {
        ReadResult read = Read(Root(Anchor(Group(
            "Outer",
            grpSpPr: """<a:xfrm><a:off x="0" y="0"/><a:ext cx="800" cy="400"/>"""
                + """<a:chOff x="0" y="0"/><a:chExt cx="400" cy="200"/></a:xfrm>"""
                + """<a:solidFill><a:srgbClr val="D9D9D9"/></a:solidFill>""",
            members: Shape("Leaf One", spPr: """<a:grpFill/>""")
                + Group(
                    "Middle",
                    members: Shape("Leaf Two", hidden: true)
                        + Group("Inner", members: Connector("Leaf Three", spPr: """<a:ln w="1"/>"""))))))); ;

        DrawingFrame frame = read.Frames.ShouldHaveSingleItem();
        frame.Kind.ShouldBe(DrawingFrameKind.GroupShape);
        frame.Name.ShouldBe("Outer");

        GroupContent outer = frame.Content.ShouldBeOfType<GroupContent>();
        ShapeTransform transform = outer.Transform.ShouldNotBeNull();
        transform.Extent.ShouldBe(new EmuVector(800, 400));
        transform.ChildOffset.ShouldBe(new EmuVector(0, 0));
        transform.ChildExtent.ShouldBe(new EmuVector(400, 200));
        outer.Fill.ShouldBeOfType<ShapeFill.Solid>().Color.ShouldNotBeNull().Color.ShouldBe(Rgba.FromRgb(0xD9_D9D9u));

        outer.Members.Select(static member => member.Name).ShouldBe(["Leaf One", "Middle"]);

        // The member that states a:grpFill keeps saying so: §4's inheritance is NOT resolved into
        // it, so a member that inherits stays distinguishable from one that restates.
        outer.Members[0].Content.ShouldBeOfType<ShapeContent>()
            .Fill.ShouldBeOfType<ShapeFill.Group>();

        GroupContent middle = outer.Members[1].Content.ShouldBeOfType<GroupContent>();
        middle.Members.Select(static member => member.Name).ShouldBe(["Leaf Two", "Inner"]);

        // A hidden MEMBER carries its flag on the member rather than on the frame — §3's extension
        // of FS-03 OPEN-50 from a top-level frame to a nested one.
        middle.Members[0].Hidden.ShouldBeTrue();
        frame.Hidden.ShouldBeFalse();

        GroupContent inner = middle.Members[1].Content.ShouldBeOfType<GroupContent>();
        GroupMember deepest = inner.Members.ShouldHaveSingleItem();
        deepest.Kind.ShouldBe(DrawingFrameKind.Connector);
        deepest.Content.ShouldBeOfType<ConnectorContent>().Line.ShouldNotBeNull().Width.ShouldBe(1);
    }

    /// <summary>
    /// A picture member of a group arrives with its part name resolved and a content record even when it
    /// states neither a box nor a construct (FS-19 §9.1).
    /// </summary>
    [Fact]
    public void A_picture_member_carries_its_part_name_and_a_content_record()
    {
        ReadResult read = Read(Root(Anchor(Group(
            "Album",
            members: $"""<xdr:pic><xdr:nvPicPr><xdr:cNvPr id="9" name="Photo"/><xdr:cNvPicPr/>"""
                + $"""</xdr:nvPicPr><xdr:blipFill><a:blip xmlns:r="{R}" r:embed="rId1"/>"""
                + "</xdr:blipFill></xdr:pic>"))));

        GroupMember member = read.Frames.ShouldHaveSingleItem()
            .Content.ShouldBeOfType<GroupContent>()
            .Members.ShouldHaveSingleItem();

        member.Kind.ShouldBe(DrawingFrameKind.Picture);
        member.Name.ShouldBe("Photo");
        member.Content.ShouldBe(new PictureContent(null, null, null, PictureSource.None, null));
        member.ImagePartName.ShouldBe("xl/media/image1.png");
        member.Source.ShouldBe(PictureSource.Embedded);
    }

    /// <summary>
    /// A grouped picture carries the same <see cref="PictureSource"/> a top-level one would — all
    /// three arms, decided by its own first <c>a:blip</c> (FS-19 §9.1).
    /// </summary>
    /// <remarks>
    /// <para>The rule is the one a top-level <c>xdr:pic</c> takes, reached through the group walk:
    /// <c>@r:embed</c> first, <c>@r:link</c> only when there is no embed, and <c>Dangling</c> when
    /// an embed resolves to nothing. The member is read by the same <c>ReadOpaqueContent</c>, so
    /// what this row really holds is that the group walk did not lose the classification on the way
    /// down.</para>
    /// <para><b>Why the dangling arm is worth its own case.</b> It is the arm whose evidence a
    /// warning spends: a picture the package promises and does not carry is W4106's, and a grouped
    /// one that arrived as <see cref="PictureSource.None"/> would be indistinguishable from a
    /// <c>xdr:blipFill</c> carrying no <c>a:blip</c> at all.</para>
    /// </remarks>
    /// <param name="blip">The member's <c>a:blip</c>, as the file writes it.</param>
    /// <param name="expected">The source that blip states.</param>
    /// <param name="part">The part name it resolves to, or null.</param>
    [Theory]
    [InlineData("""<a:blip r:embed="rId1"/>""", PictureSource.Embedded, "xl/media/image1.png")]
    [InlineData("""<a:blip r:link="rId1"/>""", PictureSource.Linked, null)]
    [InlineData("""<a:blip r:embed="rId404"/>""", PictureSource.Dangling, null)]
    [InlineData("<a:blip/>", PictureSource.None, null)]
    public void A_grouped_picture_carries_its_own_source(string blip, PictureSource expected, string? part)
    {
        ReadResult read = Read(Root(Anchor(Group(
            "Album",
            members: """<xdr:pic><xdr:nvPicPr><xdr:cNvPr id="9" name="Photo"/><xdr:cNvPicPr/>"""
                + $"""</xdr:nvPicPr><xdr:blipFill xmlns:r="{R}">{blip}</xdr:blipFill></xdr:pic>"""))));

        GroupMember member = read.Frames.ShouldHaveSingleItem()
            .Content.ShouldBeOfType<GroupContent>()
            .Members.ShouldHaveSingleItem();

        member.Kind.ShouldBe(DrawingFrameKind.Picture);
        member.Source.ShouldBe(expected);
        member.ImagePartName.ShouldBe(part);
    }

    /// <summary>
    /// A grouped picture is charged against FS-12 §11 item 1's per-sheet image cap as an anchored one
    /// is, at every depth and as it arrives (~~OPEN-18~~).
    /// </summary>
    [Fact]
    public void A_grouped_picture_is_charged_against_the_per_sheet_image_cap()
    {
        string picture(string name) =>
            $"""<xdr:pic><xdr:nvPicPr><xdr:cNvPr id="9" name="{name}"/><xdr:cNvPicPr/></xdr:nvPicPr>"""
            + $"""<xdr:blipFill xmlns:r="{R}"><a:blip r:embed="rId1"/></xdr:blipFill></xdr:pic>""";

        Read(Root(Anchor(Group("A", members: picture("One")))), limits: OneImagePerSheet).Frames.Count.ShouldBe(1);

        string[] overTheCap =
        [
            Anchor(Group("A", members: picture("One") + picture("Two"))),
            Anchor(Group("A", members: Group("Inner", members: picture("One")) + picture("Two"))),
            Anchor(Group("A", members: picture("One"))) + Anchor(picture("Two")),
        ];
        foreach (string anchors in overTheCap)
        {
            Should.Throw<ResourceLimitException>(() => Read(Root(anchors), limits: OneImagePerSheet))
                .Kind.ShouldBe(LimitKind.ImagesPerSheet);
        }
    }

    /// <summary>
    /// A grouped picture brings FS-03 §14.1's facts and its box in the group's child space (FS-19
    /// §9.1), and as a frame it stands on its group's anchor under its own name; hidden is hidden
    /// whichever of the two says so.
    /// </summary>
    [Fact]
    public void A_grouped_picture_brings_its_box_its_turn_and_its_crop()
    {
        const string Picture =
            """<xdr:pic><xdr:nvPicPr><xdr:cNvPr id="9" name="Photo"/><xdr:cNvPicPr/></xdr:nvPicPr>"""
            + """<xdr:blipFill><a:blip><a:grayscl/></a:blip><a:srcRect l="25000"/><a:stretch><a:fillRect/></a:stretch></xdr:blipFill>"""
            + """<xdr:spPr><a:xfrm rot="5400000" flipH="1"><a:off x="-12700" y="25400"/><a:ext cx="127000" cy="63500"/></a:xfrm>"""
            + """<a:prstGeom prst="rect"/></xdr:spPr>"""
            + """<xdr:style><a:lnRef idx="2"/><a:fillRef idx="0"/><a:effectRef idx="0"/><a:fontRef idx="minor"/></xdr:style></xdr:pic>""";

        DrawingFrame group = Read(Root(Anchor(Group("Album", members: Group("Inner", members: Picture)))))
            .Frames.ShouldHaveSingleItem();

        DrawingFrame photo = DrawingFrames.Pictures(group).ShouldHaveSingleItem();
        (photo.Kind, photo.Name, photo.Anchor, photo.Hidden).ShouldBe((DrawingFrameKind.Picture, "Photo", group.Anchor, false));
        photo.Transform.ShouldBe(new PictureTransform(
            5_400_000, true, false, new EmuVector(127_000, 63_500), new EmuVector(-12_700, 25_400)));
        photo.Crop.ShouldBe(new PictureCrop(25_000, 0, 0, 0));
        photo.Constructs.ShouldBe(new PictureConstructs([], new PictureRecolour(Greyscale: true)));

        // An anchored picture's a:off places nothing and is not carried (FS-03 §14).
        DrawingFrame anchored = Read(Root(Anchor(Picture))).Frames.ShouldHaveSingleItem();
        anchored.Transform.ShouldNotBeNull().Offset.ShouldBeNull();
        DrawingFrames.Pictures(anchored).ShouldHaveSingleItem().ShouldBeSameAs(anchored);

        DrawingFrames.Pictures(group with { Hidden = true }).ShouldHaveSingleItem().Hidden.ShouldBeTrue();
        DrawingFrames.Pictures(group with { Content = null }).ShouldBeEmpty();
        Should.Throw<ArgumentNullException>(() => DrawingFrames.Pictures(null!));
    }

    /// <summary>
    /// A group's own <c>xdr:cNvPr</c> is the group's, never its first member's (FS-19 §9.1).
    /// </summary>
    [Fact]
    public void A_groups_name_is_its_own_and_not_its_first_members()
    {
        ReadResult read = Read(Root(Anchor(Group("Outer", members: Shape("Leaf")))));

        read.Frames.ShouldHaveSingleItem().Name.ShouldBe("Outer");
        read.Frames[0].Content.ShouldBeOfType<GroupContent>()
            .Members.ShouldHaveSingleItem().Name.ShouldBe("Leaf");
    }

    /// <summary>
    /// <c>xdr:clientData/@fPrintsWithSheet</c> is read, and an absent attribute or element leaves
    /// the frame printing (FS-19 §10.2).
    /// </summary>
    [Fact]
    public void The_prints_with_sheet_flag_is_read_and_defaults_to_true()
    {
        ReadResult read = Read(Root(
            Anchor(Shape("Printed")) +
            Anchor(Shape("Unprinted"), clientData: """<xdr:clientData fPrintsWithSheet="0"/>""") +
            Anchor(Shape("Stated"), clientData: """<xdr:clientData fPrintsWithSheet="1"/>""") +
            Anchor(Shape("NoElement"), clientData: string.Empty)));

        read.Frames.Select(static frame => frame.PrintsWithSheet).ShouldBe([true, false, true, true]);
    }

    /// <summary>
    /// A frame kind FS-19 does not model carries no content record — the picture, the graphic frame
    /// and the content part its scope table gives to other modules.
    /// </summary>
    [Fact]
    public void A_frame_kind_this_module_does_not_model_carries_no_content_record()
    {
        ReadResult read = Read(Root(
            Anchor($"""<xdr:pic><xdr:nvPicPr><xdr:cNvPr id="1" name="Photo"/></xdr:nvPicPr>"""
                + $"""<xdr:blipFill><a:blip xmlns:r="{R}" r:embed="rId1"/></xdr:blipFill></xdr:pic>""") +
            Anchor("""<xdr:contentPart xmlns:r="%R%" r:id="rId9"/>""".Replace("%R%", R, StringComparison.Ordinal))));

        read.Frames[0].Kind.ShouldBe(DrawingFrameKind.Picture);
        read.Frames[0].Content.ShouldBeNull();
        read.Frames[0].ImagePartName.ShouldBe("xl/media/image1.png");

        read.Frames[1].Kind.ShouldBe(DrawingFrameKind.ContentPart);
        read.Frames[1].Content.ShouldBeNull();
    }

    /// <summary>
    /// Two content elements under one anchor: the first wins, as it did before FS-19 read any of
    /// them.
    /// </summary>
    [Fact]
    public void Two_content_elements_under_one_anchor_keep_the_first()
    {
        ReadResult read = Read(Root(Anchor(
            Shape("First", spPr: """<a:solidFill><a:srgbClr val="FF0000"/></a:solidFill>""")
            + Connector("Second", spPr: """<a:ln w="99"/>"""))));

        DrawingFrame frame = read.Frames.ShouldHaveSingleItem();
        frame.Kind.ShouldBe(DrawingFrameKind.Shape);
        frame.Name.ShouldBe("First");
        Content<ShapeContent>(read).Fill.ShouldBeOfType<ShapeFill.Solid>();
    }

    /// <summary>
    /// A value outside an attribute's stated set takes W2010 and the attribute's default, and the
    /// frame still parses (FS-01 OPEN-19's reading, applied to FS-19's attributes).
    /// </summary>
    [Theory]
    [InlineData("""<a:ln cap="slanted" w="1"/>""", "slanted")]
    [InlineData("""<a:ln cmpd="quad" w="1"/>""", "quad")]
    [InlineData("""<a:ln algn="out" w="1"/>""", "out")]
    [InlineData("""<a:ln w="1"><a:headEnd type="chevron"/></a:ln>""", "chevron")]
    [InlineData("""<a:ln w="1"><a:headEnd type="oval" w="huge"/></a:ln>""", "huge")]
    public void An_enumerated_value_outside_its_set_takes_W2010_and_the_default(string spPr, string value)
    {
        ReadResult read = Read(Root(Anchor(Shape("Odd", spPr: spPr))));

        ReportWarning warning = read.Warnings.ShouldHaveSingleItem();
        warning.Code.ShouldBe("W2010");
        warning.Message.ShouldContain(value);

        // The line is still read: the attribute took its default and nothing else was lost.
        Content<ShapeContent>(read).Line.ShouldNotBeNull().Width.ShouldBe(1);
    }

    /// <summary>
    /// A length outside its lexical space takes W2010 and leaves the member <see langword="null"/>
    /// — a negative extent and one past <see cref="long"/> alike.
    /// </summary>
    [Fact]
    public void A_length_outside_its_lexical_space_takes_W2010_and_states_nothing()
    {
        ReadResult read = Read(Root(Anchor(Shape(
            "Oversized",
            spPr: """<a:xfrm><a:off x="1" y="2"/><a:ext cx="-5" cy="99999999999999999999"/></a:xfrm>"""
                + """<a:ln w="-1"/>"""))));

        read.Warnings.Select(static warning => warning.Code).ShouldBe(["W2010", "W2010", "W2010"]);

        ShapeContent content = Content<ShapeContent>(read);

        // The frame is still a frame: a length the reader refused contributes 0 to the vector it
        // is part of, and the offset beside it is untouched.
        content.Transform.ShouldNotBeNull().Offset.ShouldBe(new EmuVector(1, 2));
        content.Transform.ShouldNotBeNull().Extent.ShouldBe(new EmuVector(0, 0));

        // A width the reader refused stays null, so §5's OPEN-12 arm still sees "no width stated".
        content.Line.ShouldNotBeNull().Width.ShouldBeNull();
    }

    /// <summary>
    /// A NEGATIVE offset is legal and takes no warning — a group member's <c>a:off</c> and a
    /// paragraph's <c>@indent</c> are routinely negative.
    /// </summary>
    [Fact]
    public void A_negative_offset_and_indent_are_read_without_a_warning()
    {
        ReadResult read = Read(Root(Anchor(Shape(
            "Negative",
            spPr: """<a:xfrm><a:off x="-100" y="-200"/></a:xfrm>""",
            text: """<a:bodyPr/><a:p><a:pPr marL="285750" indent="-285750"/><a:r><a:t>x</a:t></a:r></a:p>"""))));

        read.Warnings.ShouldBeEmpty();

        ShapeContent content = Content<ShapeContent>(read);
        content.Transform.ShouldNotBeNull().Offset.ShouldBe(new EmuVector(-100, -200));
        content.Text.ShouldNotBeNull().Paragraphs[0].Properties.ShouldNotBeNull().Indent.ShouldBe(-285_750);
    }

    /// <summary>
    /// Two independent parses of the same bytes produce <b>equal records</b> — model equality, not
    /// a projection of it (FS-00 §3 R4; FS-19 §12).
    /// </summary>
    /// <remarks>
    /// This is what the list-valued records' hand-written <c>Equals</c> exists for: the compiler's
    /// generated one compares an <c>IReadOnlyList</c> by reference, so two parses of one file would
    /// be unequal while reading as value types, and a consumer asking "did these two parses agree?"
    /// would get the wrong answer with <c>==</c>.
    /// </remarks>
    [Fact]
    public void Two_parses_of_the_same_bytes_produce_equal_records()
    {
        string markup = Root(
            Anchor(Shape(
                "Rich",
                spPr: """<a:xfrm rot="900000"><a:off x="1" y="2"/><a:ext cx="3" cy="4"/></a:xfrm>"""
                    + """<a:custGeom><a:gdLst><a:gd name="x" fmla="val 1"/></a:gdLst>"""
                    + """<a:pathLst><a:path w="1" h="1"><a:moveTo><a:pt x="0" y="0"/></a:moveTo>"""
                    + "<a:close/></a:path></a:pathLst></a:custGeom>"
                    + """<a:gradFill><a:gsLst><a:gs pos="0"><a:srgbClr val="FFFFFF"/></a:gs>"""
                    + """<a:gs pos="100000"><a:srgbClr val="000000"><a:alpha val="40000"/></a:srgbClr>"""
                    + """</a:gs></a:gsLst><a:lin ang="5400000"/></a:gradFill>"""
                    + """<a:ln w="9525"><a:custDash><a:ds d="1" sp="2"/></a:custDash></a:ln>""",
                style: StyleBlock(2, 3, 1),
                text: "<a:bodyPr/><a:p><a:r><a:t>One</a:t></a:r></a:p><a:p><a:r><a:t>Two</a:t></a:r></a:p>")) +
            Anchor(Group("Grouped", members: Shape("Leaf") + Shape("Leaf Two"))));

        ReadResult first = Read(markup, Theme());
        ReadResult second = Read(markup, Theme());

        first.Frames.Count.ShouldBe(second.Frames.Count);
        for (int at = 0; at < first.Frames.Count; at++)
        {
            first.Frames[at].ShouldBe(second.Frames[at]);
            first.Frames[at].GetHashCode().ShouldBe(second.Frames[at].GetHashCode());
        }
    }

    /// <summary>
    /// A body of ten thousand runs parses whole, under FS-12 §5's caps and inside FS-12 §6's
    /// cadence.
    /// </summary>
    [Fact]
    public void A_body_of_ten_thousand_runs_parses_whole()
    {
        var runs = new StringBuilder("<a:bodyPr/><a:p>");
        for (int at = 0; at < 10_000; at++)
        {
            runs.Append("<a:r><a:t>x</a:t></a:r>");
        }

        runs.Append("</a:p>");

        ReadResult read = Read(Root(Anchor(Shape("Wall", text: runs.ToString()))));

        Content<ShapeContent>(read).Text.ShouldNotBeNull()
            .Paragraphs.ShouldHaveSingleItem()
            .Runs.Count.ShouldBe(10_000);
        read.Warnings.ShouldBeEmpty();
    }

    /// <summary>
    /// A cancelled run stops inside a body of ten thousand runs rather than reading it whole
    /// (FS-12 §9).
    /// </summary>
    /// <remarks>
    /// The token is cancelled before the read begins, so what is measured is that the walk reaches
    /// a checkpoint at all — the guarded reader's own XML-node cadence inside one very long
    /// paragraph, which is the cadence that covers a single shape whose content is unbounded. The
    /// per-shape counter FS-19 §12 adds covers the other shape of the same problem, a part that is
    /// one deeply nested group.
    /// </remarks>
    [Fact]
    public void A_cancelled_run_stops_inside_a_very_long_body()
    {
        var runs = new StringBuilder("<a:bodyPr/><a:p>");
        for (int at = 0; at < 10_000; at++)
        {
            runs.Append("<a:r><a:t>x</a:t></a:r>");
        }

        runs.Append("</a:p>");
        string markup = Root(Anchor(Shape("Wall", text: runs.ToString())));

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Should.Throw<OperationCanceledException>(
            () => Read(markup, theme: null, cancellation: cancellation.Token));
    }

    /// <summary>
    /// The deepest group nest FS-12 §4.2's guard admits is read whole, and every level of it
    /// reaches the model (FS-19 §9.1, §9.2).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Why this row and the one below it exist.</b> Reading a group is the only walk in this
    /// reader that calls itself — <c>ReadFrameContent</c> → <c>ReadGroup</c> →
    /// <c>ReadFrameContent</c>, once per <c>xdr:grpSp</c> level — and it carries no depth cap of
    /// its own. The only thing that bounds it is <see cref="ResourceLimits.MaxXmlDepth"/>, counted
    /// by the hardened reader this part is read through. That is the right arrangement: FS-12 §5
    /// owns the limit registry and a second cap inside one reader would be a second answer. It was
    /// also undefended, and the failure if it ever stopped holding is not a red test — a
    /// <c>StackOverflowException</c> is uncatchable and takes the process with it, which on this
    /// suite means a test host that dies mid-run.
    /// </para>
    /// <para>
    /// <b>The two rows are the whole argument:</b> what the guard admits, the recursion survives;
    /// what it refuses never reaches the recursion. They straddle the boundary exactly, one level
    /// apart, so a change to either side moves one of them.
    /// </para>
    /// <para>
    /// <b>The arithmetic behind <c>DeepestAdmittedNest</c>.</b> Depth is the ancestor count:
    /// <c>xdr:wsDr</c> is 0, <c>xdr:twoCellAnchor</c> 1, and the <em>n</em>th nested
    /// <c>xdr:grpSp</c> is <c>n+1</c>. The deepest element in the part is the innermost group's
    /// <c>xdr:cNvPr</c>, two below its own group, at <c>n+3</c> — so <c>n</c> nests reach
    /// <c>n+3</c> and the guard admits every one of them up to
    /// <see cref="ResourceLimits.MaxXmlDepth"/>.
    /// </para>
    /// </remarks>
    [Fact]
    public void The_deepest_group_nest_the_guard_admits_is_read_whole()
    {
        ReadResult read = Read(Root(Anchor(NestedGroups(DeepestAdmittedNest))));

        GroupContent group = read.Frames.ShouldHaveSingleItem().Content.ShouldBeOfType<GroupContent>();

        int measured = 1;
        while (group.Members.Count == 1 && group.Members[0].Content is GroupContent inner)
        {
            group = inner;
            measured++;
        }

        // Not a tautology against the markup: a reader that stopped descending at some depth of its
        // own, or that dropped a level, lands here with a smaller number and no other symptom.
        measured.ShouldBe(DeepestAdmittedNest);
        group.Members.ShouldBeEmpty();
        read.Warnings.ShouldBeEmpty();
    }

    /// <summary>
    /// One level deeper is refused by FS-12 §4.2's guard rather than by the stack — the shape walk
    /// is reached by the depth counter like every other part's (FS-12 §4.2, §5).
    /// </summary>
    [Fact]
    public void A_group_nested_past_the_depth_limit_is_refused_by_the_guard()
    {
        ResourceLimitException fault = Should.Throw<ResourceLimitException>(
            () => Read(Root(Anchor(NestedGroups(DeepestAdmittedNest + 1)))));

        fault.Kind.ShouldBe(LimitKind.XmlDepth);
        fault.Fault.Code.ShouldBe(SecurityWarnings.XmlDepthExceeded);

        // The part the guard names is this drawing, so the row cannot be satisfied by a depth
        // breach raised anywhere else on the way in.
        fault.Message.ShouldContain(DrawingPartName);
    }

    // ---- markup helpers ------------------------------------------------------------------

    private const string DrawingPartName = "xl/drawings/drawing1.xml";

    /// <summary>The sheet this part hangs off, for the one message that names one.</summary>
    private const string SheetName = "Sheet1";

    /// <summary><c>xdr:cNvPr/@hidden</c>, written out where a frame declares itself hidden.</summary>
    private const string HiddenMarkup = " hidden=\"1\"";

    /// <summary>The theme's <c>accent1</c>, distinct from every other slot these rows use.</summary>
    private static readonly Rgba Accent1 = Rgba.FromRgb(0x44_72C4u);

    /// <summary>The width of <c>a:lnStyleLst</c>'s SECOND entry, which <c>lnRef idx="2"</c> takes.</summary>
    private const long SecondLineWidthEmu = 12_700;

    private static ReportLocation Where => ReportLocation.ForObject(null, DrawingPartName);

    private static string Root(string body) =>
        $"""<xdr:wsDr xmlns:xdr="{Xdr}" xmlns:a="{A}" xmlns:r="{R}">{body}</xdr:wsDr>""";

    private static string Anchor(string content, string clientData = "<xdr:clientData/>") =>
        "<xdr:twoCellAnchor>"
        + "<xdr:from><xdr:col>1</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>1</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from>"
        + "<xdr:to><xdr:col>4</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>5</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:to>"
        + content
        + clientData
        + "</xdr:twoCellAnchor>";

    private static string Shape(
        string name,
        string? spPr = null,
        string? style = null,
        string? text = null,
        bool textBox = false,
        bool hidden = false) =>
        "<xdr:sp>"
        + $"""<xdr:nvSpPr><xdr:cNvPr id="2" name="{name}"{(hidden ? HiddenMarkup : string.Empty)}/>"""
        + (textBox ? """<xdr:cNvSpPr txBox="1"/>""" : "<xdr:cNvSpPr/>")
        + "</xdr:nvSpPr>"
        + $"<xdr:spPr>{spPr}</xdr:spPr>"
        + (style ?? string.Empty)
        + (text is null ? string.Empty : $"<xdr:txBody>{text}</xdr:txBody>")
        + "</xdr:sp>";

    private static string Connector(string name, string? connections = null, string? spPr = null) =>
        "<xdr:cxnSp>"
        + $"""<xdr:nvCxnSpPr><xdr:cNvPr id="3" name="{name}"/>"""
        + $"<xdr:cNvCxnSpPr>{connections}</xdr:cNvCxnSpPr></xdr:nvCxnSpPr>"
        + $"<xdr:spPr>{spPr}</xdr:spPr>"
        + "</xdr:cxnSp>";

    private static string Group(string name, string? grpSpPr = null, string? members = null) =>
        "<xdr:grpSp>"
        + $"""<xdr:nvGrpSpPr><xdr:cNvPr id="4" name="{name}"/><xdr:cNvGrpSpPr/></xdr:nvGrpSpPr>"""
        + $"<xdr:grpSpPr>{grpSpPr}</xdr:grpSpPr>"
        + (members ?? string.Empty)
        + "</xdr:grpSp>";

    /// <summary>
    /// The deepest <c>xdr:grpSp</c> nest FS-12 §4.2's depth guard admits under
    /// <see cref="ResourceLimits.Defaults"/> — the two rows above straddle it. The three is the
    /// distance from the innermost group to the deepest element inside it, derived in their
    /// remarks; a nest one deeper puts that element past the cap.
    /// </summary>
    private static int DeepestAdmittedNest => ResourceLimits.Defaults.MaxXmlDepth - 3;

    /// <summary>Builds <paramref name="levels"/> groups, each the sole member of the one above.</summary>
    /// <param name="levels">How many <c>xdr:grpSp</c> elements to nest.</param>
    /// <returns>The markup, outermost group first.</returns>
    private static string NestedGroups(int levels)
    {
        string markup = Group($"Level {levels - 1}");
        for (int level = levels - 2; level >= 0; level--)
        {
            markup = Group($"Level {level}", members: markup);
        }

        return markup;
    }

    private static string StyleBlock(int lineIndex, int fillIndex, int effectIndex) =>
        $"""<xdr:style><a:lnRef idx="{lineIndex}"><a:schemeClr val="accent1"/></a:lnRef>"""
        + $"""<a:fillRef idx="{fillIndex}"><a:schemeClr val="accent1"/></a:fillRef>"""
        + $"""<a:effectRef idx="{effectIndex}"><a:schemeClr val="accent1"/></a:effectRef>"""
        + """<a:fontRef idx="minor"><a:schemeClr val="lt1"/></a:fontRef></xdr:style>""";

    // ---- reading -------------------------------------------------------------------------

    /// <summary>
    /// A theme whose <c>a:fmtScheme</c> is read through the real <c>a:fmtScheme</c> walk, so these
    /// rows exercise the reader rather than a hand-built record.
    /// </summary>
    /// <param name="longFormEffects">
    /// Write the three <c>a:effectStyle</c> entries' empty <c>a:effectLst</c> in long form
    /// (<c>&lt;a:effectLst&gt;\n&lt;/a:effectLst&gt;</c>) rather than self-closing — the shape a
    /// pretty-printing producer writes, and the one FS-19 §6's flag must still read as empty.
    /// </param>
    private static ResolvedTheme Theme(bool longFormEffects = false)
    {
        string empty = longFormEffects ? "<a:effectLst>\n  </a:effectLst>" : "<a:effectLst/>";
        string scheme =
            """<a:fmtScheme xmlns:a="%A%" name="Probe"><a:fillStyleLst>"""
            + """<a:solidFill><a:srgbClr val="111111"/></a:solidFill>"""
            + """<a:solidFill><a:srgbClr val="222222"/></a:solidFill>"""
            + """<a:solidFill><a:schemeClr val="phClr"/></a:solidFill></a:fillStyleLst>"""
            + """<a:lnStyleLst><a:ln w="6350"><a:solidFill><a:srgbClr val="333333"/></a:solidFill></a:ln>"""
            + """<a:ln w="12700"><a:solidFill><a:schemeClr val="phClr"/></a:solidFill></a:ln>"""
            + """<a:ln w="28575"><a:solidFill><a:srgbClr val="444444"/></a:solidFill></a:ln></a:lnStyleLst>"""
            + $"<a:effectStyleLst><a:effectStyle>{empty}</a:effectStyle>"
            + $"<a:effectStyle>{empty}</a:effectStyle>"
            + $"<a:effectStyle>{empty}</a:effectStyle></a:effectStyleLst>"
            + """<a:bgFillStyleLst><a:solidFill><a:schemeClr val="phClr"/></a:solidFill>"""
            + """<a:solidFill><a:srgbClr val="555555"/></a:solidFill>"""
            + """<a:solidFill><a:srgbClr val="666666"/></a:solidFill></a:bgFillStyleLst></a:fmtScheme>""";

        var slots = new Rgba?[ResolvedTheme.SlotCount];
        slots[(int)ThemeColorSlot.Accent1] = Accent1;
        slots[(int)ThemeColorSlot.Light1] = Rgba.White;

        using var bytes = new MemoryStream(
            Encoding.UTF8.GetBytes(scheme.Replace("%A%", A, StringComparison.Ordinal)));
        using var reader = XmlReader.Create(bytes);
        reader.MoveToContent();

        FormatScheme matrix = DrawingMlReader
            .ForTheme(
                new ReportBuilder(ParseWarnings.Messages),
                ReportLocation.ForObject(null, "xl/theme/theme1.xml"),
                slot => slots[(int)slot])
            .ReadFormatScheme(reader);

        return new ResolvedTheme(slots, "Calibri Light", "Calibri", matrix);
    }

    private static ShapeFill? Fill(string fill)
    {
        ReadResult read = Read(Root(Anchor(Shape("Filled", spPr: fill))));
        return Content<ShapeContent>(read).Fill;
    }

    private static TextAutofit? Autofit(ReadResult read, int at) =>
        Content<ShapeContent>(read, at).Text.ShouldNotBeNull().Properties.Autofit;

    private static (string? Typeface, FontScheme? Scheme) Face(TextParagraph paragraph)
    {
        TextRunProperties properties = paragraph.Runs.ShouldHaveSingleItem()
            .RunProperties.ShouldNotBeNull();
        return (properties.Typeface, properties.TypefaceScheme);
    }

    private static T Content<T>(ReadResult read, int at = 0)
        where T : DrawingContent =>
        read.Frames[at].Content.ShouldBeOfType<T>();

    private static string? Resolve(string relationship) => relationship switch
    {
        "rId1" => "xl/media/image1.png",
        "rId2" => "xl/charts/chart1.xml",
        _ => null,
    };

    /// <summary>
    /// FS-12 §5's registry with <c>MaxImagesPerSheet</c> at one, for the cap rows above. One rather
    /// than zero so the cap has a value to be *under*: a zero cap refuses the first picture and
    /// cannot tell "not charged" from "charged and refused".
    /// </summary>
    private static ResourceLimits OneImagePerSheet { get; } =
        ResourceLimits.Defaults with { MaxImagesPerSheet = 1 };

    /// <summary>
    /// Reads one part's markup through the hardened reader and the §2.3 filter — the two the stage
    /// really applies.
    /// </summary>
    /// <param name="body">The part's markup.</param>
    /// <param name="theme">The workbook's theme, or null when the rows under test need none.</param>
    /// <param name="limits">The FS-12 §5 registry, or null for <c>ResourceLimits.Defaults</c>.</param>
    /// <param name="cancellation">The host's token, for the rows that assert §9's cancellation.</param>
    /// <returns>The frames and the warnings the read produced.</returns>
    private static ReadResult Read(
        string body,
        ResolvedTheme? theme = null,
        ResourceLimits? limits = null,
        CancellationToken cancellation = default)
    {
        using var governor = new ResourceGovernor(limits ?? ResourceLimits.Defaults, cancellation);
        using var bytes = new MemoryStream(Encoding.UTF8.GetBytes(body));

        var report = new ReportBuilder(ParseWarnings.Messages);
        using XmlReader hardened = GuardedXml.CreateReader(bytes, governor, DrawingPartName);
        using XmlReader reader = AlternateContent.CreateReader(hardened, report, DrawingPartName);

        IReadOnlyList<DrawingFrame> frames =
            DrawingReader.Parse(reader, report, Where, SheetName, governor, Resolve, theme);

        return new ReadResult(frames, GraphRun.Seal(report).Warnings);
    }

    private sealed record ReadResult(
        IReadOnlyList<DrawingFrame> Frames,
        IReadOnlyList<ReportWarning> Warnings);
}
