using System.Globalization;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §4.13: the frames a sheet has of its legacy drawing, its <c>oleObjects</c> and <c>controls</c>, and the
/// stand-ins of its drawing part. What a page shows of them is
/// <c>EmbeddedObjectsConversionTests</c>' to say, over a workbook that Excel printed as well.
/// </summary>
public sealed class LegacyDrawingReaderTests
{
    private const string Vml = "urn:schemas-microsoft-com:vml";
    private const string Office = "urn:schemas-microsoft-com:office:office";
    private const string Excel = "urn:schemas-microsoft-com:office:excel";
    private const string Drawing2010 = "http://schemas.microsoft.com/office/drawing/2010/main";
    private const string Kind = """<v:shapetype id="_x0000_t75" filled="f" stroked="f"/>""";
    private const string Anchor = "1, 0, 2, 0, 3, 0, 6, 0";

    private const string Boxed = """filled="t" stroked="t" """;

    /// <summary>A fill and a line as VML writes them, and how they arrive: Excel's own reading of each.</summary>
    [Theory]
    [InlineData("""filled="t" """, "", "#ffffffff", null, 0.75)]
    [InlineData("""stroked="t" """, "", null, "#000000ff", 0.75)]
    [InlineData("""filled="true" fillcolor="#12AB9f" """, "", "#12ab9fff", null, 0.75)]
    [InlineData("""filled="t" fillcolor="#0f0 [17]" """, "", "#00ff00ff", null, 0.75)]
    [InlineData("""filled="t" fillcolor="Teal" """, "", "#008080ff", null, 0.75)]
    [InlineData("""filled="t" fillcolor="buttonFace [67]" """, "", "#f0f0f0ff", null, 0.75)]
    [InlineData("""filled="t" """, """<v:fill on="f"/>""", null, null, 0.0)]
    [InlineData("""fillcolor="red" """, """<v:fill on="t" opacity="32768f"/>""", "#ff000080", null, 0.75)]
    [InlineData("""filled="t" """, """<v:fill color="lime" opacity="25%"/>""", "#00ff0040", null, 0.75)]
    [InlineData("""filled="t" """, """<v:fill opacity="7"/>""", "#ffffffff", null, 0.75)]
    [InlineData("""stroked="t" strokecolor="red" strokeweight="1.5pt" """, "", null, "#ff0000ff", 1.5)]
    [InlineData("""stroked="t" strokeweight="2px" """, "", null, "#000000ff", 1.5)]
    [InlineData("""stroked="t" strokeweight="1mm" """, "", null, "#000000ff", 2.8346)]
    [InlineData("""stroked="t" strokeweight=".1in" """, "", null, "#000000ff", 7.2)]
    [InlineData("""stroked="t" strokeweight="12700" """, "", null, "#000000ff", 1.0)]
    [InlineData("""stroked="t" strokeweight="1pt" """, """<v:stroke color="blue" weight="3pt"/>""", null, "#0000ffff", 3.0)]
    [InlineData("""stroked="t" """, """<v:stroke on="false"/>""", null, null, 0.0)]
    [InlineData(Boxed, """<v:path fillok="f" strokeok="f"/>""", null, null, 0.0)]

    // Widths that are none.
    [InlineData("""stroked="t" strokeweight="1e99pt" """, "", null, "#000000ff", 0.75)]
    [InlineData("""stroked="t" strokeweight="-2pt" """, "", null, "#000000ff", 0.75)]
    [InlineData("""stroked="t" strokeweight="NaNpt" """, "", null, "#000000ff", 0.75)]
    [InlineData("""stroked="t" strokeweight="99999999999999999999pt" """, "", null, "#000000ff", 0.75)]
    [InlineData("""stroked="t" strokeweight="wide" """, "", null, "#000000ff", 0.75)]
    public void A_box_is_the_fill_and_the_line_of_the_shape(string attributes, string inner, string? fill, string? line, double width)
    {
        LegacyBox? box = Only(Shape(attributes, inner)).Box;

        box?.Fill?.ToString().ShouldBe(fill);
        box?.Line?.ToString().ShouldBe(line);
        (box?.LineWidthPt ?? 0.0).ShouldBe(width, 1e-4);
        (box is null).ShouldBe(fill is null && line is null);
    }

    /// <summary>What the shape does not state its type does, and a type may stand behind its shapes.</summary>
    [Theory]
    [InlineData("""<v:shapetype id="_x0000_t75"/>""", "", true, true)]
    [InlineData("""<v:shapetype id="_x0000_t75" filled="f"/>""", "", false, true)]
    [InlineData("""<v:shapetype id="_x0000_t75" filled="f" stroked="f"/>""", Boxed, true, true)]
    [InlineData("""<v:shapetype id="_x0000_t75"><v:path fillok="f" strokeok="f"/></v:shapetype>""", Boxed, false, false)]
    public void A_shape_takes_from_its_type_what_it_does_not_state(string type, string attributes, bool filled, bool lined)
    {
        LegacyBox? box = Read(Part(Shape(attributes) + type)).ShouldHaveSingleItem().Box;

        (box?.Fill is not null).ShouldBe(filled);
        (box?.Line is not null).ShouldBe(lined);
    }

    /// <summary>What is stated and not drawn is named, once however often it stands there.</summary>
    [Fact]
    public void A_detail_that_is_not_drawn_is_named_once()
    {
        string inner = string.Concat(Enumerable.Repeat("""<v:fill type="pattern"/><v:stroke dashstyle="dash" linestyle="thinThin"/>""", 3))
            + """<v:shadow on="t"/><v:imagedata o:relid="rId1" grayscale="t" gain="1.5"/>""";

        Only(Shape("""filled="t" fillcolor="no such colour" """, inner)).Constructs.ShouldNotBeNull().Elements.ShouldBe(
        [
            "v:fill/@type", "v:stroke/@dashstyle", "v:stroke/@linestyle", "v:shadow",
            "v:imagedata/@gain", "v:imagedata/@grayscale", "fillcolor",
        ]);
        Only(Shape(Boxed, """<v:fill type="solid"/><v:stroke dashstyle="solid" linestyle="single"/><v:shadow on="f"/>""")).Constructs.ShouldBeNull();
    }

    /// <summary>A pixel of an anchor is a 96th of an inch, and eight numbers make one.</summary>
    [Theory]
    [InlineData(" 1, 10, 2, 0, 3, 5, 6, 7", 2, 95250, 7, 66675)]
    [InlineData("0,0,0,0,2147483647,2147483647,2147483647,2147483647", 1, 0, int.MaxValue, 2147483647L * 9525)]
    [InlineData("1, 0, 2, 0, 3, 0, 6", 0, 0, 0, 0)]
    [InlineData("1, 0, 2, 0, 3, 0, 6, 0, 0", 0, 0, 0, 0)]
    [InlineData("-1, 0, 2, 0, 3, 0, 6, 0", 0, 0, 0, 0)]
    [InlineData("1, 0, 2, 0, 3, 0, 99999999999, 0", 0, 0, 0, 0)]
    [InlineData("", 0, 0, 0, 0)]
    public void An_anchor_is_eight_whole_numbers(string text, int column, long offset, int lastRow, long lastOffset)
    {
        DrawingAnchor anchor = Only(Shape(Boxed, anchor: text)).Anchor;

        (anchor.From?.Col1 ?? 0).ShouldBe(column);
        (anchor.From?.ColOffsetEmu ?? 0).ShouldBe(offset);
        (anchor.To?.Row1 ?? 0).ShouldBe(lastRow);
        (anchor.To?.RowOffsetEmu ?? 0).ShouldBe(lastOffset);
    }

    /// <summary>Which of the two pictures, which place and which flag counts.</summary>
    [Fact]
    public void The_worksheet_names_the_picture_the_place_and_the_flag_before_the_legacy_drawing()
    {
        const string There = """<objectPr r:id="rId4" print="0"><anchor><from><xdr:col xmlns:xdr="x">7</xdr:col></from></anchor></objectPr>""";
        string shape = Shape(Boxed, """<v:imagedata o:relid="rId1" cropleft="16384f"/>""", client: "<x:PrintObject>False</x:PrintObject>");

        DrawingFrame by = Only(shape, Object(""));
        by.ImagePartName.ShouldBe("xl/media/legacy.png");
        by.PrintsWithSheet.ShouldBeFalse();
        by.Crop.ShouldBe(new PictureCrop(25_000, 0, 0, 0));

        // An objectPr that names no picture does not count, whatever else it says.
        Only(shape, Object("""<objectPr print="1"/>""")).ShouldBe(by);

        DrawingFrame stated = Only(shape, Object("""<objectPr r:id="rId4"/>"""));
        stated.ImagePartName.ShouldBe("xl/media/sheet.png");
        stated.PrintsWithSheet.ShouldBeTrue();
        stated.Crop.ShouldBe(by.Crop);
        stated.Anchor.ShouldBe(by.Anchor);

        // Half an anchor is none.
        DrawingFrame half = Only(shape, Object(There));
        half.PrintsWithSheet.ShouldBeFalse();
        half.Anchor.ShouldBe(by.Anchor);

        Only(shape, Object("""<objectPr r:id="rId9"/>""")).Source.ShouldBe(PictureSource.Dangling);
        Only(shape, Object("""<objectPr r:id="rId5"/>""")).Source.ShouldBe(PictureSource.Linked);
        Only(Shape(Boxed)).Source.ShouldBe(PictureSource.None);
    }

    /// <summary>The report names a control by its name, an object by its stand-in's, and else the shape.</summary>
    [Fact]
    public void An_object_is_named_by_what_the_workbook_calls_it()
    {
        Only(Shape(Boxed)).Name.ShouldBe("_x0000_s1025");
        Only(Shape(Boxed, id: """id="CheckBox1" o:spid="_x0000_s1025" """)).Name.ShouldBe("_x0000_s1025");
        Only(Shape(Boxed, id: """id="CheckBox1" o:spid="_x0000_s1025" """), Control("Agree")).Name.ShouldBe("Agree");
        Only(Shape(Boxed), Object("""<objectPr r:id="rId4"/>"""), StandIn("Object 1", hidden: true)).Name.ShouldBe("Object 1");
    }

    /// <summary>
    /// A button does not print, as Excel makes it, and a check box does: each has its own entry, and a
    /// workbook of Excel 2007, which has no <c>ctrlProp</c> part, has them too.
    /// </summary>
    [Fact]
    public void A_form_control_is_reported_by_whether_it_prints()
    {
        const string Off = "<x:PrintObject>False</x:PrintObject>";
        WorksheetRunResult run = Run(Part(
            Shape(Boxed, client: Off, kind: "Button", id: """id="b1" """)
            + Shape(Boxed, client: Off, kind: "Button", id: """id="b2" """)
            + Shape(Boxed, kind: "Checkbox", id: """id="c1" """)
            + Shape(Boxed, kind: "Drop", id: """id="d1" """, style: "visibility:hidden")
            + Shape(Boxed, kind: "Note", id: """id="n1" """)));

        run.Only.Sheet.Drawings.ShouldBeEmpty();
        Ids(run, Features.F_LAY_FormControl, FeatureStatus.Skipped).ShouldBe(["b1", "b2", "d1"]);
        Ids(run, Features.F_LAY_FormControl, FeatureStatus.Unsupported).ShouldBe(["c1"]);
        run.Features.ShouldNotContain(static entry => entry.Id == Features.F_PARSE_EmbeddedObjects);
    }

    /// <summary>
    /// The picture of Excel's camera is drawn once, where the drawing part has it, and named as one whose
    /// cells are not painted anew.
    /// </summary>
    [Fact]
    public void A_picture_of_cells_is_drawn_once()
    {
        DrawingFrame frame = Only(Shape(Boxed), drawing: $"<xdr:twoCellAnchor>{Corners}{Cells}<xdr:clientData/></xdr:twoCellAnchor>");

        frame.Kind.ShouldBe(DrawingFrameKind.Picture);
        frame.Constructs.ShouldNotBeNull().Elements.ShouldBe(["a14:cameraTool"]);
    }

    /// <summary>A stand-in shows nothing while the shape it stands for is there, unless it is not hidden.</summary>
    [Theory]
    [InlineData(true, "_x0000_s1025", new[] { DrawingFrameKind.EmbeddedObject })]
    [InlineData(false, "_x0000_s1025", new[] { DrawingFrameKind.Shape, DrawingFrameKind.EmbeddedObject })]
    [InlineData(true, "_x0000_s1026", new[] { DrawingFrameKind.Shape, DrawingFrameKind.EmbeddedObject })]
    public void A_stand_in_is_a_shape_of_its_own_where_nothing_takes_its_place(bool hidden, string standsFor, DrawingFrameKind[] kinds) =>
        Read(Part(Kind + Shape(Boxed)), drawing: StandIn("One", hidden, standsFor)).Select(static frame => frame.Kind).ShouldBe(kinds);

    /// <summary>
    /// An object that no legacy shape shows, as Apache POI writes it: the picture, the place and the flag are the
    /// worksheet's, the fill and the line are the stand-in's, and it lies where the stand-in lies.
    /// </summary>
    [Fact]
    public void An_object_without_a_legacy_shape_is_its_picture_in_the_box_of_its_stand_in()
    {
        const string Look = """<xdr:spPr><a:prstGeom prst="ellipse"/><a:solidFill><a:srgbClr val="00FF00"/></a:solidFill><a:ln w="25400"><a:solidFill><a:srgbClr val="FF0000"/></a:solidFill></a:ln></xdr:spPr>""";
        string drawing = StandIn("One", hidden: false, look: Look) + StandIn("Over it", hidden: false, "_x0000_s1026");

        IReadOnlyList<DrawingFrame> frames = Read(Part(string.Empty), Object(Placed("")), drawing);

        frames.Select(static frame => frame.Name).ShouldBe(["One", "Over it"]);
        frames.Select(static frame => frame.Kind).ShouldBe([DrawingFrameKind.EmbeddedObject, DrawingFrameKind.Shape]);
        frames[0].ImagePartName.ShouldBe("xl/media/sheet.png");
        frames[0].Anchor.From.ShouldNotBeNull().Col1.ShouldBe(8);
        frames[0].Hidden.ShouldBeFalse();
        frames[0].PrintsWithSheet.ShouldBeTrue();
        frames[0].Constructs.ShouldBeNull();
        LegacyBox box = frames[0].Box.ShouldNotBeNull();
        (box.Fill?.ToString(), box.Line?.ToString(), box.LineWidthPt).ShouldBe(("#00ff00ff", "#ff0000ff", 2.0));

        Read(Part(string.Empty), Object(Placed("print=\"0\"")), drawing)[0].PrintsWithSheet.ShouldBeFalse();
        Read(Part(string.Empty), Object(Placed("")), StandIn("One", hidden: true, look: Look))
            .ShouldHaveSingleItem().Hidden.ShouldBeTrue("a hidden stand-in hides the object that has no other shape");
    }

    /// <summary>What a stand-in states beyond a plain fill and a plain line is named: only those two are drawn.</summary>
    [Theory]
    [InlineData("""<a:gradFill/>""", "a:gradFill")]
    [InlineData("""<a:pattFill prst="pct5"/>""", "a:pattFill")]
    [InlineData("""<a:blipFill><a:blip r:embed="rId2"/></a:blipFill>""", "a:blipFill")]
    [InlineData("""<a:blipFill><a:blip r:embed="rId1"/></a:blipFill>""", null)]
    [InlineData("""<a:ln><a:solidFill><a:srgbClr val="FF0000"/></a:solidFill><a:prstDash val="dash"/></a:ln>""", "a:prstDash")]
    [InlineData("""<a:ln cmpd="dbl"><a:solidFill><a:srgbClr val="FF0000"/></a:solidFill><a:prstDash val="solid"/></a:ln>""", "a:ln/@cmpd")]
    [InlineData("""<a:ln cmpd="dbl"><a:prstDash val="dash"/></a:ln>""", null)]
    [InlineData("""<a:effectLst><a:outerShdw/></a:effectLst>""", "a:effectLst")]
    public void What_the_box_of_a_stand_in_loses_is_named(string look, string? construct)
    {
        DrawingFrame frame = Read(Part(string.Empty), Object(Placed("")), StandIn("One", hidden: false, look: $"<xdr:spPr>{look}</xdr:spPr>"))
            .ShouldHaveSingleItem();

        (frame.Constructs?.Elements ?? []).ShouldBe(construct is null ? [] : [construct]);
    }

    /// <summary>
    /// Without a stand-in the object is above everything else. Without a picture of the worksheet the stand-in is
    /// a shape and all there is, and without that nothing prints.
    /// </summary>
    [Fact]
    public void An_object_that_only_the_worksheet_knows_is_on_top()
    {
        string other = StandIn("Other", hidden: false, "_x0000_s1026");

        IReadOnlyList<DrawingFrame> frames = Read(Part(string.Empty), Object(Placed("")), other);
        frames.Select(static frame => frame.Name).ShouldBe(["Other", "_x0000_s1025"]);
        frames[1].Hidden.ShouldBeFalse();
        frames[1].Box.ShouldBeNull();
        frames[1].Anchor.From.ShouldNotBeNull().Col1.ShouldBe(8);

        DrawingFrame shape = Read(Part(string.Empty), Object(""), StandIn("One", hidden: false)).ShouldHaveSingleItem();
        (shape.Kind, shape.Name, shape.Hidden).ShouldBe((DrawingFrameKind.Shape, "One", false));

        Read(Part(string.Empty), Object(""), StandIn("One", hidden: true)).ShouldHaveSingleItem().Hidden.ShouldBeTrue();
        Read(Part(string.Empty), Object("")).ShouldHaveSingleItem().Hidden.ShouldBeTrue();
    }

    /// <summary>Of two shapes with one id the first is the object's. The second is a picture of its own.</summary>
    [Fact]
    public void Two_shapes_with_one_id_are_both_there()
    {
        const string Picture = """<v:imagedata o:relid="rId1"/>""";
        string twice = Shape(Boxed, Picture) + Shape(Boxed, Picture, anchor: "5, 0, 2, 0, 7, 0, 6, 0", client: "<x:PrintObject>False</x:PrintObject>");

        IReadOnlyList<DrawingFrame> frames = Read(Part(Kind + twice), Object("""<objectPr r:id="rId4"/>"""), StandIn("One", hidden: true));

        frames.Select(static frame => frame.Name).ShouldBe(["One", "_x0000_s1025"]);
        frames.Select(static frame => frame.ImagePartName).ShouldBe(["xl/media/sheet.png", "xl/media/legacy.png"]);
        frames.Select(static frame => frame.Anchor.From?.Col1).ShouldBe([2, 6]);
        frames.Select(static frame => frame.PrintsWithSheet).ShouldBe([true, false]);

        // Two that state no id at all.
        Read(Part(Kind + Shape(Boxed, id: string.Empty) + Shape(Boxed, id: string.Empty))).Count.ShouldBe(2);
    }

    /// <summary>
    /// A group is written into the drawing part alone. The object takes the place of its stand-in among the
    /// members, at every depth, and stands where the group puts the stand-in.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_object_in_a_group_is_a_member_of_it(bool nested)
    {
        const string Place = """<xdr:spPr><a:xfrm><a:off x="10" y="20"/><a:ext cx="30" cy="40"/></a:xfrm></xdr:spPr>""";
        string members = ShapeOf(StandIn("Below", hidden: false, "_x0000_s1027")) + ShapeOf(StandIn("One", hidden: true, look: Place))
            + ShapeOf(StandIn("Above", hidden: false, "_x0000_s1028"));

        DrawingFrame frame = Only(Shape(Boxed), Object("""<objectPr r:id="rId4"/>"""), Grouped(nested ? GroupOf("Inner", members) : members));

        GroupContent group = frame.Content.ShouldBeOfType<GroupContent>();
        group = nested ? group.Members.ShouldHaveSingleItem().Content.ShouldBeOfType<GroupContent>() : group;
        group.Members.Select(static member => member.Name).ShouldBe(["Below", "One", "Above"]);
        group.Members.Select(static member => member.Embedded is not null).ShouldBe([false, true, false]);
        DrawingFrame held = group.Members[1].Embedded.ShouldNotBeNull();
        held.Hidden.ShouldBeFalse();
        held.ImagePartName.ShouldBe("xl/media/sheet.png");
        held.Box.ShouldNotBeNull();
        held.Transform.ShouldBe(new PictureTransform(0, false, false, new EmuVector(30, 40), new EmuVector(10, 20)));
    }

    /// <summary>
    /// An object whose picture the worksheet does not name prints above everything, also when its stand-in lies
    /// in a group: the group has the stand-in only when that is not hidden.
    /// </summary>
    [Theory]
    [InlineData(true, new[] { "Other" })]
    [InlineData(false, new[] { "One", "Other" })]
    public void A_hidden_stand_in_is_no_member_of_its_group(bool hidden, string[] members)
    {
        string group = Grouped(ShapeOf(StandIn("One", hidden)) + ShapeOf(StandIn("Other", hidden: true, "_x0000_s1026")));

        IReadOnlyList<DrawingFrame> frames = Read(Part(Kind + Shape(Boxed)), drawing: group);

        frames.Select(static frame => frame.Kind).ShouldBe([DrawingFrameKind.GroupShape, DrawingFrameKind.EmbeddedObject]);
        frames[0].Content.ShouldBeOfType<GroupContent>().Members.Select(static member => member.Name).ShouldBe(members);
    }

    /// <summary>The camera's picture in a group: once, and named.</summary>
    [Fact]
    public void A_picture_of_cells_in_a_group_is_drawn_once()
    {
        DrawingFrame frame = Only(Shape(Boxed), drawing: Grouped(Cells));

        GroupMember member = frame.Content.ShouldBeOfType<GroupContent>().Members.ShouldHaveSingleItem();
        member.Content.ShouldBeOfType<PictureContent>().Constructs.ShouldNotBeNull().Elements.ShouldBe(["a14:cameraTool"]);
    }

    /// <summary>Excel 2007 has the camera's picture in the legacy drawing alone.</summary>
    [Fact]
    public void A_picture_of_cells_of_the_legacy_drawing_is_named() =>
        Only(Shape(Boxed, client: "<x:Camera/>")).Constructs.ShouldNotBeNull().Elements.ShouldBe(["x:Camera"]);

    /// <summary>Excel prints nothing of a shape whose type is not in the part, not even its picture.</summary>
    [Theory]
    [InlineData("type=\"#_x0000_t75\" ", false)]
    [InlineData("", true)]
    [InlineData("type=\"#_x0000_t999\" ", true)]
    public void A_shape_without_a_type_shows_nothing(string type, bool hidden)
    {
        string shape = Shape(Boxed, """<v:imagedata o:relid="rId1"/>""").Replace("type=\"#_x0000_t75\" ", type, StringComparison.Ordinal);

        Only(shape).Hidden.ShouldBe(hidden);
    }

    /// <summary>
    /// Excel writes the lines of a button's text with <c>&lt;br&gt;</c>, which no XML reader takes. The part
    /// is read all the same, and one that is broken otherwise is refused with a warning.
    /// </summary>
    [Fact]
    public void A_break_in_the_text_of_a_button_does_not_hide_the_objects()
    {
        const string Text = "<v:textbox><div>one<br>two<br>über</div></v:textbox>";

        Read(Part(Kind + Shape(Boxed, kind: "Button", inner: Text, id: """id="b" """) + Shape(Boxed, Text)))
            .ShouldHaveSingleItem().Box.ShouldNotBeNull();
    }

    [Theory]
    [InlineData("<xml><v:shape></xml>")]
    [InlineData("")]
    public void An_object_whose_legacy_drawing_cannot_be_read_is_not_silent(string part)
    {
        WorksheetRunResult run = Run(part, Object("""<objectPr r:id="rId4"/>"""));

        DrawingFrame frame = run.Only.Sheet.Drawings.ShouldHaveSingleItem();
        frame.Hidden.ShouldBeFalse();
        frame.Anchor.From.ShouldBeNull("nobody can say where it stands, and so it is reported as missing");
        run.Count(ParseWarnings.MalformedOptionalPart).ShouldBe(1);
    }

    /// <summary>FS-12 §4 item 1 holds for this part too: a DOCTYPE refuses the workbook.</summary>
    [Fact]
    public void A_legacy_drawing_with_a_doctype_refuses_the_workbook() =>
        Run("<!DOCTYPE xml [<!ENTITY a \"b\">]><xml>&a;</xml>", Object("""<objectPr r:id="rId4"/>"""))
            .FaultCode.ShouldBe("W8009");

    /// <summary>The pictures of a legacy drawing count against the limit of pictures, before they are kept.</summary>
    [Fact]
    public void More_pictures_than_a_sheet_may_hold_stop_the_run()
    {
        ResourceLimits limits = ResourceLimits.Defaults with { MaxImagesPerSheet = 2 };
        string shapes = string.Concat(Enumerable.Range(1025, 2).Select(static at => Shape(Boxed, id: Invariant($"id=\"_x0000_s{at}\" "))));

        Run(Part(Kind + shapes), limits: limits).Only.Sheet.Drawings.Count.ShouldBe(2);
        Run(Part(Kind + shapes + Shape(Boxed)), limits: limits).FaultCode.ShouldNotBeNull();

        // The pictures that the worksheet names for its objects count by themselves.
        Run(Part(string.Empty), Objects(3, "<objectPr/>"), limits: limits).Only.Sheet.Drawings.Count.ShouldBe(3);
        Run(Part(string.Empty), Objects(2, Placed("")), limits: limits).Only.Sheet.Drawings.Count.ShouldBe(2);
        Run(Part(string.Empty), Objects(3, Placed("")), limits: limits).FaultCode.ShouldBe("W8105");

        static string Objects(int count, string properties) => "<oleObjects>" + string.Concat(Enumerable.Range(1025, count)
            .Select(at => Invariant($"<oleObject shapeId=\"{at}\" r:id=\"rId3\">{properties}</oleObject>"))) + "</oleObjects>";
    }

    private const string Corners =
        "<xdr:from><xdr:col>1</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>1</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from>"
        + "<xdr:to><xdr:col>4</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>5</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:to>";

    private const string Cells =
        $"""<xdr:pic><xdr:nvPicPr><xdr:cNvPr id="2" name="Camera"/><xdr:cNvPicPr><a:extLst><a:ext uri="x"><a14:cameraTool cellRange="$A$1" spid="_x0000_s1025" xmlns:a14="{Drawing2010}"/></a:ext></a:extLst></xdr:cNvPicPr></xdr:nvPicPr><xdr:blipFill><a:blip r:embed="rId1"/></xdr:blipFill><xdr:spPr/></xdr:pic>""";

    private static string Placed(string flag) =>
        $"""<objectPr r:id="rId4" {flag}><anchor xmlns:xdr="http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing"><from><xdr:col>7</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>1</xdr:row><xdr:rowOff>0</xdr:rowOff></from><to><xdr:col>9</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>4</xdr:row><xdr:rowOff>0</xdr:rowOff></to></anchor></objectPr>""";

    private static string Grouped(string members) =>
        $"<xdr:twoCellAnchor>{Corners}{GroupOf("Group", members)}<xdr:clientData/></xdr:twoCellAnchor>";

    private static string GroupOf(string name, string members) =>
        $"""<xdr:grpSp><xdr:nvGrpSpPr><xdr:cNvPr id="9" name="{name}"/><xdr:cNvGrpSpPr/></xdr:nvGrpSpPr><xdr:grpSpPr/>{members}</xdr:grpSp>""";

    private static string ShapeOf(string anchor) =>
        anchor[anchor.IndexOf("<xdr:sp>", StringComparison.Ordinal)..(anchor.IndexOf("</xdr:sp>", StringComparison.Ordinal) + "</xdr:sp>".Length)];

    private static string[] Ids(WorksheetRunResult run, string id, FeatureStatus status) =>
        [.. run.Feature(id, status).Locations.Select(static location => location.ObjectId ?? string.Empty)];

    private static DrawingFrame Only(string shape, string objects = "", string drawing = "") =>
        Read(Part(Kind + shape), objects, drawing).ShouldHaveSingleItem();

    private static IReadOnlyList<DrawingFrame> Read(string part, string objects = "", string drawing = "") =>
        Run(part, objects, drawing).Only.Sheet.Drawings;

    private static string Part(string shapes) =>
        $"""<xml xmlns:v="{Vml}" xmlns:o="{Office}" xmlns:x="{Excel}">{shapes}</xml>""";

    private static string Shape(
        string attributes,
        string inner = "",
        string anchor = Anchor,
        string client = "",
        string kind = "Pict",
        string id = "id=\"_x0000_s1025\" ",
        string style = "z-index:1") =>
        $"""<v:shape {id}type="#_x0000_t75" style='{style}' {attributes}>{inner}<x:ClientData ObjectType="{kind}"><x:Anchor>{anchor}</x:Anchor>{client}</x:ClientData></v:shape>""";

    private static string Object(string properties) =>
        $"""<oleObjects><oleObject progId="Excel.Sheet.12" shapeId="1025" r:id="rId3">{properties}</oleObject></oleObjects>""";

    private static string Control(string name) =>
        $"""<controls><control shapeId="1025" r:id="rId3" name="{name}"/></controls>""";

    private static string StandIn(string name, bool hidden, string standsFor = "_x0000_s1025", string look = "<xdr:spPr/>") =>
        $$"""<xdr:twoCellAnchor>{{Corners}}<xdr:sp><xdr:nvSpPr><xdr:cNvPr id="2" name="{{name}}"{{(hidden ? " hidden=\"1\"" : string.Empty)}}><a:extLst><a:ext uri="{63B3BB69-23CF-44E3-9099-C40C66FF867C}"><a14:compatExt spid="{{standsFor}}" xmlns:a14="{{Drawing2010}}"/></a:ext></a:extLst></xdr:cNvPr><xdr:cNvSpPr/></xdr:nvSpPr>{{look}}</xdr:sp><xdr:clientData/></xdr:twoCellAnchor>""";

    private static WorksheetRunResult Run(string part, string objects = "", string drawing = "", ResourceLimits? limits = null) =>
        WorksheetRun.Build(
            TestPackage.WithWorksheetBody(
                $"""<sheetData/><drawing r:id="rId1"/><legacyDrawing r:id="rId2"/>{objects}""",
                [
                    Rel.Office("rId1", "drawing", "../drawings/drawing1.xml"),
                    Rel.Office("rId2", "vmlDrawing", "../drawings/vmlDrawing1.vml"),
                    Rel.Office("rId3", "oleObject", "../embeddings/oleObject1.bin"),
                    Rel.Office("rId4", "image", "../media/sheet.png"),
                    Rel.Office("rId5", "image", "https://pictures.example/one.png") with { External = true },
                ],
                ("xl/drawings/drawing1.xml", $"""<xdr:wsDr xmlns:xdr="http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">{drawing}</xdr:wsDr>"""),
                ("xl/drawings/_rels/drawing1.xml.rels", TestPackage.Rels(Rel.Office("rId1", "image", "../media/sheet.png"), Rel.Office("rId2", "image", "../media/legacy.png"))),
                ("xl/drawings/vmlDrawing1.vml", part),
                ("xl/drawings/_rels/vmlDrawing1.vml.rels", TestPackage.Rels(Rel.Office("rId1", "image", "../media/legacy.png"))),
                ("xl/embeddings/oleObject1.bin", "x"),
                ("xl/media/sheet.png", "x"),
                ("xl/media/legacy.png", "x")),
            limits);

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
