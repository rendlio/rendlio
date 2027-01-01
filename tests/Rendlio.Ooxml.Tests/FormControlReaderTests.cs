using System.Globalization;
using Rendlio.Model;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §4.15: what a sheet has of its form controls, and which of the four places that say it counts. What a page
/// shows of them is <c>FormControlConversionTests</c>' to say, over workbooks that Excel printed as well.
/// </summary>
public sealed class FormControlReaderTests
{
    private const string Id = "_x0000_s1025";
    private const string NotPrinted = "<x:PrintObject>False</x:PrintObject>";

    /// <summary>The attributes of <c>formControlPr</c>, and how they arrive.</summary>
    [Theory]
    [InlineData("""objectType="CheckBox" """, "CheckBox Off")]
    [InlineData("""objectType="CheckBox" checked="Checked" fmlaLink="$D$4" """, "CheckBox On link=$D$4")]
    [InlineData("""objectType="CheckBox" checked="Mixed" """, "CheckBox Mixed")]
    [InlineData("""objectType="Radio" checked="Checked" """, "OptionButton On")]
    [InlineData("""objectType="GBox" """, "GroupBox Off")]
    [InlineData("""objectType="Label" """, "Label Off")]
    [InlineData("""objectType="Button" """, "Button Off")]
    [InlineData("""objectType="Drop" sel="2" val="1" fmlaRange=" Lists!$A$1:$A$9 " """, "DropDown Off entries=Lists!$A$1:$A$9 sel=2 val=1")]
    [InlineData("""objectType="List" sel="3" """, "ListBox Off sel=3")]
    [InlineData("""objectType="List" sel="3" seltype="multi" multiSel="2, 4" """, "ListBox Off sel=3 all=2/4")]
    [InlineData("""objectType="List" seltype="extended" multiSel="1 5 x 0 -3" """, "ListBox Off all=1/5")]
    [InlineData("""objectType="List" seltype="extended" """, "ListBox Off all=")]
    [InlineData("""objectType="Scroll" val="7" min="1" max="9" horiz="1" """, "ScrollBar Off val=7 1..9 across")]
    [InlineData("""objectType="Spin" """, "Spinner Off")]

    // Numbers that are none.
    [InlineData("""objectType="Scroll" val="-4" min="1e9" max="99999999999999999999" """, "ScrollBar Off")]

    // A field to write in, a dialog and what nobody knows are named, and not drawn.
    [InlineData("""objectType="EditBox" """, null)]
    [InlineData("""objectType="Dialog" """, null)]
    [InlineData("", null)]
    public void The_part_of_a_control_says_what_it_is_and_shows(string attributes, string? expected)
    {
        DrawingFrame frame = Only(properties: $"""<formControlPr xmlns="{X14}" {attributes}/>""");

        frame.Kind.ShouldBe(DrawingFrameKind.FormControl);
        Describe(frame.Control).ShouldBe(expected);
    }

    /// <summary>
    /// The entries that a macro put into a list stand in the part itself, each as it is written, and only an <c>item</c>
    /// of the <c>itemLst</c> is one. What the legacy drawing says of them counts only without a part.
    /// </summary>
    [Theory]
    [InlineData("""<itemLst><item val="Oak"/><item val=""/><item val="  A &amp; B&#xA;"/></itemLst>""", "ListBox Off own=Oak||  A & B\n sel=1")]
    [InlineData("""<itemLst><item/><item val="Oak"><item val="inside"/></item><other val="x"/></itemLst>""", "ListBox Off own=|Oak sel=1")]
    [InlineData("""<item val="outside"/><extLst><itemLst><item val="deeper"/></itemLst></extLst>""", "ListBox Off sel=1")]
    [InlineData("""<itemLst xmlns="urn:another"><item val="x"/></itemLst>""", "ListBox Off sel=1")]
    [InlineData("<itemLst/>", "ListBox Off sel=1")]
    public void The_entries_of_the_file_itself_are_read(string inner, string expected) =>
        Describe(Only(
            shape: Shape(kind: "List", client: "<x:Sel>9</x:Sel><x:ListItem>of the legacy drawing</x:ListItem>"),
            properties: $"""<formControlPr xmlns="{X14}" objectType="List" sel="1">{inner}</formControlPr>""").Control).ShouldBe(expected);

    /// <summary>
    /// How many rows a list has is written in the legacy drawing alone, also where there is a part, and is 32,767 at most.
    /// Of several numbers the last one counts (Excel 16.0, 31 December 2026).
    /// </summary>
    [Theory]
    [InlineData("<x:Page>12</x:Page>", 12)]
    [InlineData("<x:Page>8</x:Page><x:Page>5</x:Page>", 5)]
    [InlineData("<x:Page> 5 </x:Page>", 5)]
    [InlineData("<x:Page>05</x:Page>", 5)]
    [InlineData("<x:Page>32767</x:Page>", 32767)]
    [InlineData("<x:Page>32768</x:Page>", 0)]
    [InlineData("<x:Page>2147483647</x:Page>", 0)]
    [InlineData("<x:Page>2147483648</x:Page>", 0)]
    [InlineData("<x:Page>0</x:Page>", 0)]
    [InlineData("<x:Page>-1</x:Page>", 0)]
    [InlineData("<x:Page>+5</x:Page>", 0)]
    [InlineData("<x:Page>8.5</x:Page>", 0)]
    [InlineData("<x:Page>abc</x:Page>", 0)]
    [InlineData("<x:Page/>", 0)]
    [InlineData("", 0)]
    public void The_rows_of_a_list_are_those_of_the_legacy_drawing(string client, int rows)
    {
        string shape = Shape(kind: "List", client: client);

        Only(controls: string.Empty, shape: shape).Control.ShouldNotBeNull().Rows.ShouldBe(rows, "no part");
        Only(shape: shape, properties: $"""<formControlPr xmlns="{X14}" objectType="List" page="7"/>""").Control.ShouldNotBeNull().Rows.ShouldBe(rows, "a part");
    }

    /// <summary>In a scroll bar the same number is the step of a click beside its thumb, and nobody sees it.</summary>
    [Fact]
    public void Only_a_list_has_rows() =>
        Only(controls: string.Empty, shape: Shape(kind: "Scroll", client: "<x:Max>9</x:Max><x:Page>12</x:Page>")).Control.ShouldNotBeNull().Rows.ShouldBe(0);

    /// <summary>One entry is a string like any other, and one that is too long stops the run.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_entry_longer_than_a_string_may_be_stops_the_run(bool part)
    {
        ResourceLimits limits = ResourceLimits.Defaults with { MaxStringLength = 200 };

        Of(200).Only.Sheet.Drawings.ShouldHaveSingleItem().Control.ShouldNotBeNull().OwnEntries.ShouldHaveSingleItem().Length.ShouldBe(200);
        Of(201).FaultCode.ShouldBe("W8102");

        WorksheetRunResult Of(int length) => part
            ? Run(properties: $"""<formControlPr xmlns="{X14}" objectType="List"><itemLst><item val="{new string('x', length)}"/></itemLst></formControlPr>""", limits: limits)
            : Run(controls: string.Empty, vml: Part(Shape(kind: "List", client: $"<x:ListItem>{new string('x', length)}</x:ListItem>")), limits: limits);
    }

    /// <summary>What another program wrote in the place of the part is none, and the legacy drawing speaks for it.</summary>
    [Theory]
    [InlineData("""<formControlPr objectType="Radio"/>""")]
    [InlineData("""<other xmlns="http://schemas.microsoft.com/office/spreadsheetml/2009/9/main" objectType="Radio"/>""")]
    [InlineData("<formControlPr")]
    [InlineData("")]
    public void A_part_that_is_none_leaves_the_control_to_the_legacy_drawing(string part)
    {
        WorksheetRunResult run = Run(properties: part);

        Describe(run.Only.Sheet.Drawings.ShouldHaveSingleItem().Control).ShouldBe("CheckBox Off");
        run.Count(ParseWarnings.MalformedOptionalPart).ShouldBe(1);
    }

    /// <summary>A workbook of Excel 2007 has no <c>controls</c> element, and the legacy drawing says it all.</summary>
    [Theory]
    [InlineData("Checkbox", "<x:Checked>1</x:Checked><x:FmlaLink>$D$4</x:FmlaLink>", "CheckBox On link=$D$4")]
    [InlineData("Checkbox", "<x:Checked>2</x:Checked>", "CheckBox Mixed")]
    [InlineData("Radio", "<x:Checked>1</x:Checked>", "OptionButton On")]
    [InlineData("Drop", "<x:FmlaRange>$A$1:$A$3</x:FmlaRange><x:Sel>2</x:Sel><x:Val>1</x:Val>", "DropDown Off entries=$A$1:$A$3 sel=2 val=1")]
    [InlineData("List", "<x:SelType>Multi</x:SelType><x:MultiSel>2, 3</x:MultiSel>", "ListBox Off all=2/3")]
    [InlineData("List", "<x:SelType>Extend</x:SelType>", "ListBox Off all=")]
    [InlineData("Drop", "<x:Sel>2</x:Sel><x:ListItem>Oak</x:ListItem><x:ListItem/><x:ListItem>  A &amp; B\n</x:ListItem>", "DropDown Off own=Oak||  A & B\n sel=2")]
    [InlineData("Scroll", "<x:Val>5</x:Val><x:Min>2</x:Min><x:Max>8</x:Max><x:Horiz/>", "ScrollBar Off val=5 2..8 across")]
    [InlineData("Scroll", "<x:Horiz>False</x:Horiz><x:Val>-1</x:Val><x:Max>many</x:Max>", "ScrollBar Off")]
    [InlineData("Button", "", "Button Off")]
    [InlineData("GBox", "", "GroupBox Off")]
    [InlineData("Label", "", "Label Off")]
    [InlineData("Spin", "", "Spinner Off")]
    [InlineData("Edit", "", null)]
    public void The_legacy_drawing_says_it_where_there_is_no_part(string kind, string client, string? expected)
    {
        DrawingFrame frame = Only(controls: string.Empty, shape: Shape(kind: kind, client: client));

        Describe(frame.Control).ShouldBe(expected);
        frame.Name.ShouldBe(Id);
        frame.Anchor.From.ShouldBe(new DrawingAnchorCell(4, 0, 5, 0), "x:Anchor");
    }

    /// <summary>
    /// The place is the worksheet's, else the stand-in's in the drawing part, else the legacy drawing's (Excel 16.0,
    /// 31 December 2026).
    /// </summary>
    [Theory]
    [InlineData(true, true, 7)]
    [InlineData(false, true, 1)]
    [InlineData(false, false, 3)]
    public void The_place_of_a_control_is_the_worksheets_before_the_others(bool sheet, bool standIn, int column) =>
        Only(
            controls: Listed(sheet ? "<controlPr>" + Placed + "</controlPr>" : "<controlPr/>"),
            drawing: standIn ? StandIn() : string.Empty).Anchor.From.ShouldNotBeNull().Col1.ShouldBe(column + 1);

    /// <summary>
    /// What the worksheet says of the print counts before the legacy drawing, and a <c>control</c> that says nothing more
    /// prints nothing. That the stand-in is hidden means nothing: Excel hides them all.
    /// </summary>
    [Theory]
    [InlineData("<controlPr/>", "", true, false)]
    [InlineData("<controlPr/>", NotPrinted, true, false)]
    [InlineData("""<controlPr print="0"/>""", "", false, false)]
    [InlineData("""<controlPr print="1"/>""", NotPrinted, true, false)]
    [InlineData("", "", true, true)]
    [InlineData(null, "", true, false)]
    [InlineData(null, NotPrinted, false, false)]
    public void What_the_worksheet_says_of_the_print_counts_first(string? inner, string client, bool prints, bool hidden)
    {
        DrawingFrame frame = Only(
            controls: inner is null ? string.Empty : Listed(inner), shape: Shape(client: client), drawing: StandIn());

        frame.PrintsWithSheet.ShouldBe(prints);
        frame.Hidden.ShouldBe(hidden);
    }

    /// <summary>Excel prints nothing of a control whose shape is not in the legacy drawing, or is hidden there.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_control_without_a_visible_shape_in_the_legacy_drawing_is_hidden(bool there) =>
        Only(shape: there ? Shape(style: "visibility:hidden") : Shape(kind: "Note"), drawing: StandIn()).Hidden.ShouldBeTrue();

    /// <summary>Of a legacy drawing that cannot be read nobody can say whether Excel prints the control.</summary>
    [Fact]
    public void A_control_whose_legacy_drawing_cannot_be_read_is_not_silent()
    {
        WorksheetRunResult run = Run(vml: "<xml><v:shape></xml>");

        DrawingFrame frame = run.Only.Sheet.Drawings.ShouldHaveSingleItem();
        frame.Hidden.ShouldBeFalse();
        frame.Control.ShouldBeNull("it is named, and not drawn");
        run.Count(ParseWarnings.MalformedOptionalPart).ShouldBe(1);
    }

    /// <summary>The words are the stand-in's, and those of the legacy drawing only without one.</summary>
    [Fact]
    public void The_words_of_a_control_are_the_stand_ins()
    {
        string shape = Shape(inner: "<v:textbox><div>Old</div></v:textbox>");

        Words(Only(shape: shape, drawing: StandIn(words: "New"))).ShouldBe("New");
        Words(Only(shape: shape)).ShouldBe("Old");
        Words(Only()).ShouldBeNull();
    }

    /// <summary>
    /// A legacy drawing writes its words as HTML: a <c>div</c> is a paragraph, blanks in a row are one, and the elements
    /// say the look. Excel writes its <c>&lt;br&gt;</c> without an end.
    /// </summary>
    [Fact]
    public void The_words_of_a_legacy_drawing_are_read_with_their_look()
    {
        DrawingFrame frame = Only(controls: string.Empty, shape: Shape(
            inner: """
                <v:textbox><div style='text-align:left'> <font face="Arial" size="240" color="#ff0000">Red
                  <b>and
                bold </b></font></div><div><i><u>One</u><br>two</i> <s>3</s></div><div></div></v:textbox>
                """,
            client: "<x:TextHAlign>Center</x:TextHAlign><x:TextVAlign>Bottom</x:TextVAlign>"));

        TextBody text = frame.Control.ShouldNotBeNull().Text.ShouldNotBeNull();
        text.Paragraphs.Select(Line).ShouldBe(["Red |and bold", "One|/|two| |3"]);
        text.Properties.Anchor.ShouldBe(TextAnchor.Bottom);
        text.Paragraphs[0].Properties.ShouldNotBeNull().Alignment.ShouldBe(TextAlignment.Center);

        TextRunProperties[] looks = [.. text.Paragraphs.SelectMany(static one => one.Runs).Select(static run => run.RunProperties.ShouldNotBeNull())];
        looks[0].ShouldSatisfyAllConditions(
            one => one.Typeface.ShouldBe("Arial"),
            one => one.SizeHundredths.ShouldBe(1200),
            one => one.Color.ShouldBe(ShapeColor.Of(new Rgba(0xFF0000FF))),
            one => one.Bold.ShouldBe(false));
        looks[1].Bold.ShouldBe(true);
        looks[2].ShouldSatisfyAllConditions(
            one => one.Italic.ShouldBe(true),
            one => one.Underline.ShouldBe("sng"),
            one => one.Typeface.ShouldBe("Segoe UI", "what Excel gives a control"),
            one => one.SizeHundredths.ShouldBe(800));
        looks[^1].Strike.ShouldBe("sngStrike");
    }

    /// <summary>
    /// A check box and an option button have the fill and the line of the legacy drawing, which are on unless it says
    /// <c>f</c>; a label has the fill alone, and what else is stated there Excel does not print.
    /// </summary>
    [Theory]
    [InlineData("CheckBox", "", "#ffffffff", "#000000ff", 2)]
    [InlineData("CheckBox", """filled="f" stroked="f" """, null, null, 0)]
    [InlineData("Radio", """fillcolor="red" stroked="f" """, "#ff0000ff", null, 2)]
    [InlineData("Label", """fillcolor="red" """, "#ff0000ff", null, 1)]
    [InlineData("Label", """filled="f" """, null, null, 0)]
    [InlineData("GBox", """fillcolor="red" """, null, null, 0)]
    [InlineData("Button", """fillcolor="red" """, null, null, 0)]
    [InlineData("List", "", null, null, 0)]
    public void A_box_is_drawn_behind_the_controls_that_have_one(string kind, string look, string? fill, string? line, int constructs)
    {
        DrawingFrame frame = Only(
            shape: Shape(look: look, inner: look.Contains("""filled="f" """, StringComparison.Ordinal)
                ? string.Empty
                : """<v:fill type="gradient"/><v:stroke dashstyle="dash"/>"""),
            properties: $"""<formControlPr xmlns="{X14}" objectType="{kind}"/>""");

        (frame.Box?.Fill?.ToString()).ShouldBe(fill);
        (frame.Box?.Line?.ToString()).ShouldBe(line);
        (frame.Constructs?.Elements.Count ?? 0).ShouldBe(constructs);
    }

    /// <summary>
    /// What shows through a fill and a line, a weight with an exponent, as Excel writes a line that was given none, and
    /// a line of a pattern, of which Excel prints nothing.
    /// </summary>
    [Theory]
    [InlineData("""fillcolor="red" """, """<v:fill opacity=".5"/>""", "#ff000080", "#000000ff", 0.75)]
    [InlineData("""filled="f" """, """<v:stroke opacity="32768f"/>""", null, "#00000080", 0.75)]
    [InlineData("""strokecolor="red" """, """<v:fill opacity="25%"/><v:stroke opacity="0"/>""", "#ffffff40", "#ff000000", 0.75)]
    [InlineData("""strokeweight="3e-5mm" """, "", "#ffffffff", "#000000ff", 8.504e-5)]
    [InlineData("""strokeweight="1.5E1px" """, "", "#ffffffff", "#000000ff", 11.25)]
    [InlineData("""strokeweight="1e400pt" """, "", "#ffffffff", "#000000ff", 0.75)]
    [InlineData("""strokeweight="4pt" """, """<v:stroke o:relid="rId1" filltype="pattern"/>""", "#ffffffff", null, 4.0)]
    [InlineData("""strokeweight="4pt" """, """<v:stroke filltype="pattern"/>""", "#ffffffff", "#000000ff", 4.0)]
    [InlineData("""strokeweight="4pt" """, """<v:stroke filltype="solid"/>""", "#ffffffff", "#000000ff", 4.0)]
    public void A_box_lets_through_what_its_opacity_says(string look, string inner, string? fill, string? line, double width)
    {
        DrawingFrame frame = Only(shape: Shape(look: look, inner: inner));

        LegacyBox box = frame.Box.ShouldNotBeNull();
        (box.Fill?.ToString()).ShouldBe(fill);
        (box.Line?.ToString()).ShouldBe(line);
        box.LineWidthPt.ShouldBe(width, 1e-8);
        frame.Constructs.ShouldBeNull("nothing of it is lost");
    }

    /// <summary>Excel prints the fill of a label as if nothing were seen through it.</summary>
    [Fact]
    public void Nothing_is_seen_through_a_label()
    {
        DrawingFrame frame = Only(
            shape: Shape(look: """fillcolor="red" """, inner: """<v:fill opacity=".5"/>"""),
            properties: $"""<formControlPr xmlns="{X14}" objectType="Label"/>""");

        (frame.Box?.Fill?.ToString()).ShouldBe("#ff0000ff");
    }

    /// <summary>A control in a group is a member of it, and is not there a second time.</summary>
    [Fact]
    public void A_control_in_a_group_is_a_member_of_it()
    {
        string standIn = StandIn(words: "Week 1");
        string shape = standIn[standIn.IndexOf("<xdr:sp>", StringComparison.Ordinal)..standIn.IndexOf("<xdr:clientData", StringComparison.Ordinal)];
        DrawingFrame frame = Only(drawing:
            $"""<xdr:twoCellAnchor>{Corners}<xdr:grpSp><xdr:nvGrpSpPr><xdr:cNvPr id="9" name="Weeks"/><xdr:cNvGrpSpPr/></xdr:nvGrpSpPr><xdr:grpSpPr/>{shape}</xdr:grpSp><xdr:clientData/></xdr:twoCellAnchor>""");

        frame.Kind.ShouldBe(DrawingFrameKind.GroupShape);
        DrawingFrame member = frame.Content.ShouldBeOfType<GroupContent>().Members.ShouldHaveSingleItem().Embedded.ShouldNotBeNull();
        member.Control.ShouldNotBeNull().Kind.ShouldBe(FormControlKind.CheckBox);
        Words(member).ShouldBe("Week 1");
    }

    /// <summary>
    /// Controls stand in the order of the drawing part, among the shapes, and those without a stand-in above them. Two
    /// that name one shape are one.
    /// </summary>
    [Fact]
    public void Controls_stand_in_the_order_of_the_drawing()
    {
        WorksheetRunResult run = Run(
            controls: Listed("<controlPr/>", 1025) + Listed("<controlPr/>", 1026) + Listed("<controlPr/>", 1026),
            vml: Part(Shape(id: 1025) + Shape(id: 1026) + Shape(id: 1027)),
            drawing: StandIn(name: "Second", id: 1026) + StandIn(name: "First", id: 1025));

        run.Only.Sheet.Drawings.Select(static frame => frame.Name).ShouldBe(["Second", "First", "_x0000_s1027"]);
    }

    /// <summary>Those that only the legacy drawing states stand in the order of their <c>z-index</c>, and two with the same one as they are written.</summary>
    [Fact]
    public void Controls_of_the_legacy_drawing_alone_stand_by_their_z_index() =>
        Run(
            controls: string.Empty,
            vml: Part(Shape(style: "z-index:5", id: 1025) + Shape(style: "z-index:2", id: 1026) + Shape(style: "z-index:2", id: 1027)))
            .Only.Sheet.Drawings.Select(static frame => frame.Name).ShouldBe(["_x0000_s1026", "_x0000_s1027", "_x0000_s1025"]);

    /// <summary>A part is read once, however many controls name it and by however many relationships.</summary>
    [Fact]
    public void A_part_that_several_controls_share_is_read_once()
    {
        WorksheetRunResult run = Run(
            controls: Listed("<controlPr/>", 1025) + Listed("<controlPr/>", 1026).Replace("rId3", "rId4", StringComparison.Ordinal),
            vml: Part(Shape(id: 1025) + Shape(id: 1026)),
            properties: $"""<formControlPr xmlns="{X14}" objectType="List" seltype="multi" multiSel="1, 2"/>""");

        IReadOnlyList<DrawingFrame> frames = run.Only.Sheet.Drawings;
        frames.Count.ShouldBe(2);
        frames[1].Control!.AllChosen.ShouldBeSameAs(frames[0].Control!.AllChosen);
    }

    /// <summary>A control holds no picture, and does not count against the limit of pictures.</summary>
    [Fact]
    public void Controls_do_not_count_as_pictures() =>
        Run(vml: Part(Shape(id: 1025) + Shape(id: 1026)), limits: ResourceLimits.Defaults with { MaxImagesPerSheet = 1 })
            .Only.Sheet.Drawings.Count.ShouldBe(2);

    private const string X14 = "http://schemas.microsoft.com/office/spreadsheetml/2009/9/main";

    private const string Corners =
        "<xdr:from><xdr:col>1</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>1</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from>"
        + "<xdr:to><xdr:col>4</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>5</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:to>";

    private const string Placed =
        """<anchor xmlns:xdr="http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing"><from><xdr:col>7</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>1</xdr:row><xdr:rowOff>0</xdr:rowOff></from><to><xdr:col>9</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>4</xdr:row><xdr:rowOff>0</xdr:rowOff></to></anchor>""";

    /// <summary>One <c>control</c> of the worksheet.</summary>
    private static string Listed(string inner, int id = 1025) =>
        Invariant($"""<control shapeId="{id}" r:id="rId3" name="Check Box {id}">{inner}</control>""");

    /// <summary>The hidden shape that stands for a control in the drawing part.</summary>
    private static string StandIn(string words = "", string name = "Check Box 1", int id = 1025) => Invariant(
        $$"""<xdr:twoCellAnchor>{{Corners}}<xdr:sp><xdr:nvSpPr><xdr:cNvPr id="{{id}}" name="{{name}}" hidden="1"><a:extLst><a:ext uri="{63B3BB69-23CF-44E3-9099-C40C66FF867C}"><a14:compatExt spid="_x0000_s{{id}}" xmlns:a14="http://schemas.microsoft.com/office/drawing/2010/main"/></a:ext></a:extLst></xdr:cNvPr><xdr:cNvSpPr/></xdr:nvSpPr><xdr:spPr/><xdr:txBody><a:bodyPr/><a:p><a:r><a:t>{{words}}</a:t></a:r></a:p></xdr:txBody></xdr:sp><xdr:clientData/></xdr:twoCellAnchor>""");

    /// <summary>The shape of a control in the legacy drawing.</summary>
    private static string Shape(
        string kind = "Checkbox", string client = "", string inner = "", string style = "z-index:1", string look = "", int id = 1025) => Invariant(
        $"""<v:shape id="_x0000_s{id}" style='{style}' {look}>{inner}<x:ClientData ObjectType="{kind}"><x:Anchor>3, 0, 4, 0, 5, 0, 6, 0</x:Anchor>{client}</x:ClientData></v:shape>""");

    private static string Part(string shapes) =>
        $"""<xml xmlns:v="urn:schemas-microsoft-com:vml" xmlns:o="urn:schemas-microsoft-com:office:office" xmlns:x="urn:schemas-microsoft-com:office:excel">{shapes}</xml>""";

    private static DrawingFrame Only(string? controls = null, string? shape = null, string? properties = null, string drawing = "") =>
        Run(controls, Part(shape ?? Shape()), properties, drawing).Only.Sheet.Drawings.ShouldHaveSingleItem();

    private static WorksheetRunResult Run(
        string? controls = null, string? vml = null, string? properties = null, string drawing = "", ResourceLimits? limits = null) =>
        WorksheetRun.Build(
            TestPackage.WithWorksheetBody(
                $"""<sheetData/><drawing r:id="rId1"/><legacyDrawing r:id="rId2"/><controls>{controls ?? Listed("<controlPr/>")}</controls>""",
                [
                    Rel.Office("rId1", "drawing", "../drawings/drawing1.xml"),
                    Rel.Office("rId2", "vmlDrawing", "../drawings/vmlDrawing1.vml"),
                    Rel.Office("rId3", "ctrlProp", "../ctrlProps/ctrlProp1.xml"),
                    Rel.Office("rId4", "ctrlProp", "../ctrlProps/ctrlProp1.xml"),
                ],
                ("xl/drawings/drawing1.xml", $"""<xdr:wsDr xmlns:xdr="http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main">{drawing}</xdr:wsDr>"""),
                ("xl/drawings/vmlDrawing1.vml", vml ?? Part(Shape())),
                ("xl/ctrlProps/ctrlProp1.xml", properties ?? $"""<formControlPr xmlns="{X14}" objectType="CheckBox"/>""")),
            limits);

    /// <summary>A control in one line, without what is nought or absent.</summary>
    private static string? Describe(FormControl? control)
    {
        if (control is null)
        {
            return null;
        }

        string?[] parts =
        [
            Invariant($"{control.Kind} {control.State}"),
            control.LinkedCell is { } link ? "link=" + link : null,
            control.Entries is { } entries ? "entries=" + entries : null,
            control.OwnEntries is { } own ? "own=" + string.Join('|', own) : null,
            control.Chosen == 0 ? null : Invariant($"sel={control.Chosen}"),
            control.AllChosen is { } all ? "all=" + string.Join('/', all) : null,
            control.Value == 0 ? null : Invariant($"val={control.Value}"),
            (control.Minimum, control.Maximum) == (0, 0) ? null : Invariant($"{control.Minimum}..{control.Maximum}"),
            control.Horizontal ? "across" : null,
        ];
        return string.Join(' ', parts.Where(static part => part is not null));
    }

    private static string? Words(DrawingFrame frame) =>
        frame.Control?.Text is { } text ? string.Join('\n', text.Paragraphs.Select(Line)) : null;

    private static string Line(TextParagraph paragraph) =>
        string.Join('|', paragraph.Runs.Select(static run => run is TextRun.Text text ? text.Characters : "/"));

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
