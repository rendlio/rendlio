using System.Globalization;
using Rendlio.Model;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §4.16: the notes a sheet prints. The texts come out of its comments part, the boxes out of its legacy drawing,
/// and neither part is opened for a sheet that prints none. What a page shows of them is
/// <c>LAY/notes-at-end</c>'s and <c>LAY/notes-as-displayed</c>'s to say.
/// </summary>
public sealed class NoteReaderTests
{
    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Strict = "http://purl.oclc.org/ooxml/spreadsheetml/main";
    private const string Threads = "http://schemas.microsoft.com/office/spreadsheetml/2018/threadedcomments";
    private const string ThreadRelationship = "http://schemas.microsoft.com/office/2017/10/relationships/threadedComment";
    private const string AtEnd = "atEnd";
    private const string AsDisplayed = "asDisplayed";
    private const string Anchor = "2, 3, 1, 4, 4, 5, 5, 6";

    [Theory]
    [InlineData(null, NotePrinting.None)]
    [InlineData("none", NotePrinting.None)]
    [InlineData("atend", NotePrinting.None)]
    [InlineData(AtEnd, NotePrinting.AtEnd)]
    [InlineData(AsDisplayed, NotePrinting.AsDisplayed)]
    public void Only_a_sheet_that_prints_its_notes_has_them_read(string? mode, NotePrinting expected)
    {
        // A part that nothing is read of is not even opened: its fault says nothing then.
        WorksheetRunResult broken = WorksheetRun.Build(Package(mode, "<comments", Shape()));
        WorksheetRunResult run = WorksheetRun.Build(Package(mode, Comments(Note("A1", "seen")), Shape()));

        run.Only.Sheet.Print.ShouldNotBeNull().PageSetup.ShouldNotBeNull().Notes.ShouldBe(expected);
        run.Only.Sheet.Notes.Count.ShouldBe(expected == NotePrinting.None ? 0 : 1);
        run.Only.Sheet.Notes.Any(static note => note.Box is not null).ShouldBe(expected == NotePrinting.AsDisplayed);
        Codes(broken).ShouldBe(expected == NotePrinting.None ? [] : [ParseWarnings.MalformedOptionalPart]);
    }

    [Fact]
    public void Notes_stand_by_row_and_then_by_column_and_the_first_of_a_cell_counts()
    {
        IReadOnlyList<SheetNote> notes = Read(
            Note("C3", "third"),
            Note("B10", "fourth"),
            Note("C1", "second"),
            Note("$A$1", "first"),
            Note("C1", "too late"),
            Note("nowhere", "lost"),
            Note("A1:B2", "lost"),
            Note("A0", "lost"),
            Note("XFE1", "lost"),
            "<comment><text><t>lost</t></text></comment>");

        notes.Select(static note => $"{note.Cell.ToA1()} {Text(note)}").ShouldBe(["A1 first", "C1 second", "C3 third", "B10 fourth"]);
        notes.ShouldAllBe(static note => !note.IsThreaded && note.Box == null);
    }

    [Theory]
    [InlineData("<t>one&#13;&#10;two</t>", "one\ntwo")]
    [InlineData("<t>one&#13;two&#13;&#13;</t>", "one\ntwo\n\n")]
    [InlineData("<r><t>one&#13;</t></r><r><t>&#10;two</t></r>", "one\ntwo")]
    [InlineData("<r><t>one&#13;</t></r><r><t></t></r><r><t>&#10;&#10;two</t></r>", "one\n\ntwo")]
    [InlineData("<r><t>one&#10;</t></r><r><t>&#13;two</t></r>", "one\n\ntwo")]
    [InlineData("<t>  kept  </t>", "  kept  ")]
    public void Every_end_of_a_line_is_one_sign(string content, string expected)
    {
        string kept = content.Replace("<t>", """<t xml:space="preserve">""", StringComparison.Ordinal);

        Text(Read($"""<comment ref="A1"><text>{kept}</text></comment>""").ShouldHaveSingleItem()).ShouldBe(expected);
    }

    [Fact]
    public void A_note_without_a_text_is_a_note()
    {
        Read("""<comment ref="B2" authorId="0"/>""", """<comment ref="B3"><text/></comment>""")
            .Select(static note => (note.Cell.ToA1(), Text(note))).ShouldBe([("B2", ""), ("B3", "")]);
    }

    /// <summary>
    /// The colour Excel writes for the text of every note is no entry of the palette. On the sheet it is black; at the
    /// end no property of a run counts, so none is read and none is said to be wrong.
    /// </summary>
    [Fact]
    public void The_runs_have_their_properties_only_where_they_are_shown()
    {
        const string Runs = """
            <r><rPr><b/><sz val="9"/><color indexed="81"/><rFont val="Tahoma"/></rPr><t>a</t></r><r><rPr><color indexed="200"/></rPr><t>b</t></r>
            """;
        string note = $"""<comment ref="A1"><text>{Runs}</text></comment>""";

        WorksheetRunResult shown = WorksheetRun.Build(Package(AsDisplayed, Comments(note), Shape()));
        RunProperties first = shown.Only.Sheet.Notes.ShouldHaveSingleItem().Text.Runs[0].Props.ShouldNotBeNull();
        first.Color.ShouldBe(Rgba.Black);
        first.FontName.ShouldBe("Tahoma");
        first.Bold.ShouldBe(true);
        Codes(shown).ShouldBe(["W2005"]);

        WorksheetRunResult listed = WorksheetRun.Build(Package(AtEnd, Comments(note), Shape()));
        listed.Only.Sheet.Notes.ShouldHaveSingleItem().Text.Runs.ShouldAllBe(static run => run.Props == null);
        Codes(listed).ShouldBeEmpty();
    }

    [Fact]
    public void A_threaded_comment_says_so_of_the_note_that_stands_for_it()
    {
        string threads = $"""
            <ThreadedComments xmlns="{Threads}"><threadedComment ref="B2" id="1"/><threadedComment ref="B2" id="2" parentId="1"/><other ref="A1"/></ThreadedComments>
            """;

        WorksheetRunResult run = WorksheetRun.Build(
            Package(AtEnd, Comments(Note("A1", "a note"), Note("B2", "[Threaded comment]")), Shape(), threads));

        run.Only.Sheet.Notes.Select(static note => note.IsThreaded).ShouldBe([false, true]);
    }

    [Theory]
    [InlineData("<comments><commentList>")]
    [InlineData("<?xml version=\"1.0\" encoding=\"windows-1252\"?><comments/>")]
    public void A_part_that_cannot_be_read_costs_the_notes_and_not_the_workbook(string part)
    {
        WorksheetRunResult run = WorksheetRun.Build(Package(AtEnd, part, Shape()));

        run.Fault.ShouldBeNull();
        run.Only.Sheet.Rows.ShouldNotBeEmpty();
        run.Only.Sheet.Notes.ShouldBeEmpty();
        Codes(run).ShouldBe([ParseWarnings.MalformedOptionalPart]);
    }

    /// <summary>Everything else a comments part can hold instead of what is expected gives no note and no fault.</summary>
    [Theory]
    [InlineData("<sst/>")]
    [InlineData($"""<comments xmlns="{Main}"/>""")]
    [InlineData($"""<comments xmlns="{Main}"><authors><author>Rendlio</author></authors><comment ref="A1"/></comments>""")]
    [InlineData("""<comments xmlns="urn:other"><commentList><comment ref="A1"/></commentList></comments>""")]
    public void A_part_without_a_list_has_no_notes(string part)
    {
        WorksheetRunResult run = WorksheetRun.Build(Package(AtEnd, part, Shape()));

        run.Fault.ShouldBeNull();
        run.Only.Sheet.Notes.ShouldBeEmpty();
    }

    [Fact]
    public void The_strict_form_is_read_too()
    {
        string part = $"""<comments xmlns="{Strict}"><commentList>{Note("A1", "strict")}</commentList></comments>""";

        Text(WorksheetRun.Build(Package(AtEnd, part, Shape())).Only.Sheet.Notes.ShouldHaveSingleItem()).ShouldBe("strict");
    }

    /// <summary>A sheet has seventeen thousand million cells that can have a note: the limit of a workbook's cells holds for them too.</summary>
    [Fact]
    public void Notes_count_as_cells_and_end_the_run_at_the_limit()
    {
        string notes = Comments([.. Enumerable.Range(1, 60).Select(static row => Note($"A{row}", "x"))]);
        ResourceLimits limits = ResourceLimits.Defaults with { MaxUsedRangeCells = 50 };

        WorksheetRun.Build(Package(AtEnd, notes, Shape()), limits).Fault.ShouldBeOfType<ResourceLimitException>();
        WorksheetRun.Build(Package("none", notes, Shape()), limits).Fault.ShouldBeNull();
    }

    [Fact]
    public void A_box_belongs_to_the_cell_its_client_data_name()
    {
        const string Hidden = "visibility:hidden";
        string vml = Shape(row: "4", column: "1") + Shape(row: "4", column: "1", style: Hidden)
            + Shape(style: Hidden) + Shape(row: "-1") + Shape(row: "1048576") + Shape(column: "16384") + Shape(row: "x", column: "1");

        IReadOnlyList<SheetNote> notes = WorksheetRun.Build(
            Package(AsDisplayed, Comments(Note("B5", "shown"), Note("A1", "hidden"), Note("C9", "without a box")), vml)).Only.Sheet.Notes;

        notes.Select(static note => (note.Cell.ToA1(), note.Box?.Printed)).ShouldBe([("A1", false), ("B5", true), ("C9", null)]);
        DrawingAnchor place = notes[1].Box.ShouldNotBeNull().Anchor.ShouldNotBeNull();
        place.From.ShouldNotBeNull().ShouldBe(new DrawingAnchorCell(3, 3 * 9525, 2, 4 * 9525));
        place.To.ShouldNotBeNull().ShouldBe(new DrawingAnchorCell(5, 5 * 9525, 6, 6 * 9525));
    }

    [Theory]
    [InlineData("", "", true)]
    [InlineData("visibility:hidden", "", false)]
    [InlineData("position:absolute; visibility : Hidden", "", false)]
    [InlineData("visibility:visible", "<x:PrintObject>False</x:PrintObject>", false)]
    [InlineData("", "<x:PrintObject>True</x:PrintObject>", true)]
    [InlineData("visibility:hidden", "<x:Visible/>", false)]
    public void A_box_prints_when_it_is_shown_and_not_kept_from_it(string style, string client, bool printed)
    {
        Only(Shape(style: style, client: client)).Printed.ShouldBe(printed);
    }

    /// <summary>What a shape states of its box, and the colours Excel prints: black beside the yellow of its own notes.</summary>
    [Theory]
    [InlineData("", "", "#ffffffff", "0.75 #000000ff", "#000000ff")]
    [InlineData("""fillcolor="#ffffe1" strokecolor="blue" strokeweight="3pt" """, "", "#ffffe1ff", "3 #000000ff", "#000000ff")]
    [InlineData("""fillcolor="#FFFFE1" strokecolor="blue" """, "", "#ffffe1ff", "0.75 #000000ff", "#000000ff")]
    [InlineData("""fillcolor="#ffffe1 [80]" strokecolor="blue" """, "", "#ffffe1ff", "0.75 #0000ffff", "#0000ffff")]
    [InlineData("""fillcolor="infoBackground [80]" strokecolor="none [81]" """, "", "#ffffe1ff", "0.75 #000000ff", "#000000ff")]
    [InlineData("""filled="f" strokecolor="red" """, "", null, "0.75 #ff0000ff", "#ff0000ff")]
    [InlineData("""stroked="f" strokecolor="red" """, "", "#ffffffff", null, "#ff0000ff")]
    [InlineData("""strokeweight="0" """, "", "#ffffffff", "0 #000000ff", "#000000ff")]
    [InlineData("""strokeweight="-3pt" """, "", "#ffffffff", "0.75 #000000ff", "#000000ff")]
    [InlineData("""strokeweight="1e300pt" """, "", "#ffffffff", "0.75 #000000ff", "#000000ff")]
    [InlineData("""fillcolor="red" """, """<v:fill opacity=".5"/>""", "#ff000080", "0.75 #000000ff", "#000000ff")]
    [InlineData("", """<v:stroke dashstyle="dash"/>""", "#ffffffff", "0.75 #000000ff 4,3", "#000000ff")]
    [InlineData("", """<v:stroke dashstyle="1 1"/>""", "#ffffffff", "0.75 #000000ff 1,1", "#000000ff")]
    [InlineData("", """<v:stroke dashstyle="solid"/>""", "#ffffffff", "0.75 #000000ff", "#000000ff")]
    public void A_box_has_the_fill_and_the_line_of_its_shape(string attributes, string inner, string? fill, string? line, string arrow)
    {
        NoteBox box = Only(Shape(attributes: attributes, inner: inner));

        (box.Fill is { } colour ? colour.ToString() : null).ShouldBe(fill);
        Written(box.Line).ShouldBe(line);
        box.ArrowColor.ToString().ShouldBe(arrow);
        box.Constructs.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("", "", null)]
    [InlineData("", """<v:shadow color="red"/>""", null)]
    [InlineData("", """<v:shadow on="f" color="red"/>""", null)]
    [InlineData("", """<v:shadow on="t" color="red"/>""", "#ff0000ff 2 2")]
    [InlineData("", """<v:shadow on="t" color="red" offset="-4pt,1pt" opacity="32768f"/>""", "#ff000080 -4 1")]
    [InlineData("", """<v:shadow on="t" offset="NaNpt"/>""", "#808080ff 2 2")]
    [InlineData("", """<v:shadow on="t" color="none [81]" obscured="t"/>""", "#000000ff 2 2 obscured")]
    [InlineData("", """<v:shadow on="t" obscured="t"/>""", "#808080ff 2 2 obscured")]
    [InlineData("", """<v:shadow on="t" obscured="f"/>""", "#808080ff 2 2")]
    [InlineData("""fillcolor="#ffffe1" """, """<v:shadow on="t"/>""", "#000000ff 2 2")]
    [InlineData("""fillcolor="#ffffe1" """, """<v:shadow on="t" color="red"/>""", "#000000ff 2 2")]
    public void A_box_casts_a_shadow_only_when_it_is_told_to(string attributes, string inner, string? expected)
    {
        NoteBoxShadow? shadow = Only(Shape(attributes: attributes, inner: inner)).Shadow;

        (shadow is null
            ? null
            : string.Create(CultureInfo.InvariantCulture, $"{shadow.Color} {shadow.RightPt} {shadow.DownPt}{(shadow.IsObscured ? " obscured" : null)}"))
            .ShouldBe(expected);
    }

    /// <summary>Left, above, right and below. What is not stated, or is no length, is Excel's own margin; "auto" leaves all four to it.</summary>
    [Theory]
    [InlineData("auto", "20pt,10pt,30pt,40pt", null)]
    [InlineData("AUTO", null, null)]
    [InlineData("custom", "20pt,10pt,30pt,40pt", "20 10 30 40")]
    [InlineData(null, "20pt,10pt,30pt,40pt", "20 10 30 40")]
    [InlineData(null, null, "7.2 3.6 7.2 3.6")]
    [InlineData("custom", null, "7.2 3.6 7.2 3.6")]
    [InlineData("custom", "", "7.2 3.6 7.2 3.6")]
    [InlineData("custom", "1in 25.4mm  2.54cm 96px", "72 72 72 72")]
    [InlineData("custom", ",15pt", "7.2 15 7.2 3.6")]
    [InlineData("custom", "1pt,,,4pt", "1 3.6 7.2 4")]
    [InlineData("custom", " 1pt , 2pt , 3pt , 4pt ", "1 2 3 4")]
    [InlineData("custom", "12700,0,-5pt,1e1pt", "1 0 -5 10")]
    [InlineData("custom", "NaNpt,1000000000000000000000pt,wide,2pt,5pt,6pt", "7.2 3.6 7.2 2")]
    public void A_box_keeps_the_margins_that_it_states(string? mode, string? inset, string? expected)
    {
        NoteBoxMargins? margins = Only(Shape(
            attributes: mode is null ? string.Empty : $"""o:insetmode="{mode}" """,
            inner: inset is null ? "<v:textbox/>" : $"""<v:textbox inset="{inset}"/>""")).Margins;

        (margins is null
            ? null
            : string.Create(
                CultureInfo.InvariantCulture,
                $"{margins.LeftPt:0.###} {margins.TopPt:0.###} {margins.RightPt:0.###} {margins.BottomPt:0.###}"))
            .ShouldBe(expected);
    }

    [Theory]
    [InlineData("", HorizontalAlignment.Left, VerticalAlignment.Top)]
    [InlineData("<x:TextHAlign>Center</x:TextHAlign><x:TextVAlign>Bottom</x:TextVAlign>", HorizontalAlignment.Center, VerticalAlignment.Bottom)]
    [InlineData("<x:TextHAlign>Right</x:TextHAlign><x:TextVAlign>Center</x:TextVAlign>", HorizontalAlignment.Right, VerticalAlignment.Center)]
    [InlineData("<x:TextHAlign>Sideways</x:TextHAlign><x:TextVAlign/>", HorizontalAlignment.Left, VerticalAlignment.Top)]
    [InlineData("<x:TextHAlign>center</x:TextHAlign><x:TextVAlign>bottom</x:TextVAlign>", HorizontalAlignment.Center, VerticalAlignment.Bottom)]
    [InlineData("<x:TextHAlign>RIGHT</x:TextHAlign><x:TextVAlign>cEnTeR</x:TextVAlign>", HorizontalAlignment.Right, VerticalAlignment.Center)]
    [InlineData("<x:TextHAlign>justify</x:TextHAlign><x:TextVAlign>justify</x:TextVAlign>", HorizontalAlignment.Justify, VerticalAlignment.Justify)]
    [InlineData("<x:TextHAlign>distributed</x:TextHAlign><x:TextVAlign>distributed</x:TextVAlign>", HorizontalAlignment.Distributed, VerticalAlignment.Distributed)]
    [InlineData("<x:TextHAlign> Right </x:TextHAlign><x:TextVAlign> Bottom </x:TextVAlign>", HorizontalAlignment.Left, VerticalAlignment.Top)]
    public void A_box_aligns_its_text_as_its_client_data_say(string client, HorizontalAlignment across, VerticalAlignment down)
    {
        NoteBox box = Only(Shape(client: client));

        (box.Horizontal, box.Vertical).ShouldBe((across, down));
    }

    [Theory]
    [InlineData("shape", "", """<v:shadow on="t"/><v:stroke dashstyle="1 1"/>""", "", null)]
    [InlineData("roundrect", "", "", "", "roundrect")]
    [InlineData("shape", """type="#_x0000_t62" """, "", "", "v:shape/@type")]
    [InlineData("shape", "", """<v:textbox style="layout-flow:vertical"/>""", "", "v:textbox/@style layout-flow")]
    [InlineData("shape", "", "", "<x:TextHAlign>Justify</x:TextHAlign>", "x:TextHAlign")]
    [InlineData("shape", "", "", "<x:TextHAlign>justify</x:TextHAlign>", "x:TextHAlign")]
    [InlineData("shape", "", """<v:fill type="gradient"/>""", "", "v:fill/@type")]
    [InlineData("shape", "", """<v:stroke linestyle="thinThin"/>""", "", "v:stroke/@linestyle")]
    [InlineData("shape", "", """<v:stroke dashstyle="longDashDot"/>""", "", "v:stroke/@dashstyle")]
    [InlineData("shape", "", """<v:stroke dashstyle="1 2 3"/>""", "", "v:stroke/@dashstyle")]
    [InlineData("shape", "", """<v:stroke dashstyle="1 -1"/>""", "", "v:stroke/@dashstyle")]
    [InlineData("shape", "", """<v:stroke dashstyle="1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1"/>""", "", "v:stroke/@dashstyle")]
    [InlineData("shape", """fillcolor="unheard of" """, "", "", "fillcolor")]
    public void What_a_box_states_and_is_not_drawn_is_named(string element, string attributes, string inner, string client, string? expected)
    {
        Only(Shape(element, attributes: attributes, inner: inner, client: client)).Constructs
            .ShouldBe(expected is null ? [] : [expected]);
    }

    /// <summary>A length with a fraction or a sign is the same one on a computer that writes the point or the minus otherwise.</summary>
    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    [InlineData("fa-IR")]
    public void The_numbers_of_a_box_do_not_go_by_the_culture(string culture)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            NoteBox box = Only(Shape(
                style: "z-index:-3",
                attributes: """strokeweight="2.25pt" """,
                inner: """<v:stroke dashstyle="1.5 .5"/><v:shadow on="t" color="red" offset="-1.5pt,2.5pt" opacity=".5"/><v:textbox inset="-5.5pt,1.5pt"/>"""));

            box.Order.ShouldBe(-3);
            Written(box.Line).ShouldBe("2.25 #000000ff 1.5,0.5");
            box.Shadow.ShouldBe(new NoteBoxShadow(new Rgba(0xFF00_0080u), -1.5, 2.5, IsObscured: false));
            box.Margins.ShouldBe(new NoteBoxMargins(-5.5, 1.5, 7.2, 3.6));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>The numbers of an anchor and of an order are whatever a file states; none of them ends the run.</summary>
    [Theory]
    [InlineData("1, 2, 3")]
    [InlineData("a, b, c, d, e, f, g, h")]
    [InlineData("99999999999999999999, 0, 0, 0, 0, 0, 0, 0")]
    [InlineData("")]
    public void An_anchor_that_is_none_is_no_place(string anchor)
    {
        NoteBox box = Only(Shape(anchor: anchor, style: "z-index:99999999999999999999"));

        box.Anchor.ShouldBeNull();
        box.Order.ShouldBe(0);
    }

    /// <summary>The warnings of a run but the one for a part with notes, which the harness raises for every workbook that has one.</summary>
    private static IEnumerable<string> Codes(WorksheetRunResult run) =>
        run.Warnings.Select(static one => one.Code).Where(static code => code != "W1013");

    private static string Text(SheetNote note) => string.Concat(note.Text.Runs.Select(static run => run.Text));

    private static string? Written(NoteBoxLine? line) => line is null
        ? null
        : string.Create(CultureInfo.InvariantCulture, $"{line.WidthPt} {line.Color}")
            + (line.Dash is { } dash ? " " + string.Join(',', dash.Select(static one => one.ToString(CultureInfo.InvariantCulture))) : string.Empty);

    private static NoteBox Only(string vml) =>
        WorksheetRun.Build(Package(AsDisplayed, Comments(Note("A1", "shown")), vml)).Only.Sheet
            .Notes.ShouldHaveSingleItem().Box.ShouldNotBeNull();

    private static IReadOnlyList<SheetNote> Read(params string[] notes) =>
        WorksheetRun.Build(Package(AtEnd, Comments(notes), Shape())).Only.Sheet.Notes;

    private static string Note(string cell, string text) => $"""<comment ref="{cell}" authorId="0"><text><t>{text}</t></text></comment>""";

    private static string Comments(params string[] notes) =>
        $"""<comments xmlns="{Main}"><authors><author>Rendlio</author></authors><commentList>{string.Concat(notes)}</commentList></comments>""";

    private static string Shape(
        string element = "shape",
        string row = "0",
        string column = "0",
        string style = "",
        string attributes = "",
        string inner = "",
        string client = "",
        string anchor = Anchor)
    {
        string type = attributes.Contains("type=", StringComparison.Ordinal) ? string.Empty : """ type="#_x0000_t202" """;
        return $"""
            <v:{element} id="_x0000_s1"{type} style="{style}" {attributes}>{inner}<x:ClientData ObjectType="Note"><x:Anchor>{anchor}</x:Anchor>{client}<x:Row>{row}</x:Row><x:Column>{column}</x:Column></x:ClientData></v:{element}>
            """;
    }

    private static byte[] Package(string? mode, string comments, string shapes, string? threads = null)
    {
        string setup = mode is null ? "<pageSetup/>" : $"""<pageSetup cellComments="{mode}"/>""";
        return TestPackage.Of(
        [
            (
                "[Content_Types].xml",
                TestPackage.ContentTypes(
                    ("/xl/workbook.xml", TestPackage.WorkbookType),
                    ("/xl/worksheets/sheet1.xml", TestPackage.WorksheetType))),
            ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
            ("xl/workbook.xml", TestPackage.Workbook()),
            ("xl/_rels/workbook.xml.rels", TestPackage.Rels(Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml"))),
            (
                "xl/worksheets/sheet1.xml",
                TestPackage.Worksheet(
                    $"""<sheetData><row r="1"><c r="A1"><v>1</v></c></row></sheetData>{setup}<legacyDrawing r:id="rId1"/>""")),
            (
                "xl/worksheets/_rels/sheet1.xml.rels",
                TestPackage.Rels(
                [
                    Rel.Office("rId1", "vmlDrawing", "../drawings/vmlDrawing1.vml"),
                    Rel.Office("rId2", "comments", "../comments1.xml"),
                    .. threads is null ? [] : new[] { new Rel("rId3", ThreadRelationship, "../threadedComments/threadedComment1.xml") },
                ])),
            ("xl/comments1.xml", comments),
            (
                "xl/drawings/vmlDrawing1.vml",
                $"""<xml xmlns:v="urn:schemas-microsoft-com:vml" xmlns:o="urn:schemas-microsoft-com:office:office" xmlns:x="urn:schemas-microsoft-com:office:excel">{shapes}</xml>"""),
            .. threads is null ? [] : new[] { ("xl/threadedComments/threadedComment1.xml", threads) },
        ]);
    }
}
